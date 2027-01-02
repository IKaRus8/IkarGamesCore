using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Core.Utilities.Tools.Logger
{
    /// <summary>Перенаправляет сообщения в основной журнал и сохраняет выбранные проектом поля в ограниченный набор файлов.</summary>
    public sealed class RotatingFileLogger : ILoggerService
    {
        private const string FilePrefix = "core-diagnostics-";
        private const string FileExtension = ".jsonl";
        private const int NumberWidth = 19;

        private static readonly object FileGate = new();

        private readonly ILoggerService _console;
        private readonly string _directory;
        private readonly long _maxFileBytes;
        private readonly int _maxFileCount;
        private readonly Func<FileLogEntry, IReadOnlyDictionary<string, string>> _selectFields;

        /// <summary>Настраивает запись и экспорт диагностики. Файлы создаются при первой принятой записи.</summary>
        /// <param name="console">Основной журнал, который получает исходные вызовы.</param>
        /// <param name="directory">Каталог для файлов диагностики с зарезервированными именами core-diagnostics-*.jsonl.</param>
        /// <param name="maxFileBytes">Предельный размер одного файла в байтах UTF-8. Более крупные записи пропускаются.</param>
        /// <param name="maxFileCount">
        /// Максимальное число файлов, включая текущий. При блокировке очистки новая запись может быть пропущена.
        /// </param>
        /// <param name="selectFields">
        /// Проекция разрешённых полей в строковые значения. Пустой результат пропускает запись.
        /// Фильтр вызывается в потоке отправителя и должен поддерживать одновременные вызовы.
        /// </param>
        public RotatingFileLogger(
            ILoggerService console,
            string directory,
            long maxFileBytes,
            int maxFileCount,
            Func<FileLogEntry, IReadOnlyDictionary<string, string>> selectFields)
        {
            _console = console ?? throw new ArgumentNullException(nameof(console));
            _selectFields = selectFields ?? throw new ArgumentNullException(nameof(selectFields));
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A directory is required.", nameof(directory));

            if (maxFileBytes <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxFileBytes));

            if (maxFileCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxFileCount));

            _directory = Path.GetFullPath(directory);
            _maxFileBytes = maxFileBytes;
            _maxFileCount = maxFileCount;
        }

        /// <inheritdoc />
        public void Log(string message, object sender = null)
        {
            _console.Log(message, sender);
            Write(new FileLogEntry(FileLogLevel.Info, message, sender, null));
        }

        /// <inheritdoc />
        public void LogWarning(string message, object sender = null)
        {
            _console.LogWarning(message, sender);
            Write(new FileLogEntry(FileLogLevel.Warning, message, sender, null));
        }

        /// <inheritdoc />
        public void LogError(string message, object sender = null)
        {
            _console.LogError(message, sender);
            Write(new FileLogEntry(FileLogLevel.Error, message, sender, null));
        }

        /// <inheritdoc />
        public void LogException(Exception exception)
        {
            _console.LogException(exception);
            Write(new FileLogEntry(FileLogLevel.Exception, null, null, exception));
        }

        /// <summary>Создаёт ZIP с файлами диагностики по указанному пути. Имеющийся файл сохраняется.</summary>
        /// <param name="destinationPath">Путь нового файла .zip в существующем каталоге.</param>
        /// <returns>true при успешном экспорте. false при отсутствии записей, неверном пути, коллизии или ошибке ввода-вывода.</returns>
        public bool TryExportZip(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                return false;

            lock (FileGate)
            {
                string temporaryPath = null;
                try
                {
                    var destination = Path.GetFullPath(destinationPath);
                    if (!string.Equals(Path.GetExtension(destination), ".zip", StringComparison.OrdinalIgnoreCase) ||
                        File.Exists(destination) || !Directory.Exists(_directory))
                        return false;

                    var files = GetLogFiles();
                    if (files.Count == 0)
                        return false;

                    var temp = Path.Combine(Path.GetDirectoryName(destination), $".core-diagnostics-{Guid.NewGuid():N}.tmp");
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        temporaryPath = temp;
                        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
                        foreach (var file in files)
                        {
                            using var source = File.OpenRead(file.Path);
                            using var entry = archive.CreateEntry(Path.GetFileName(file.Path)).Open();
                            source.CopyTo(entry);
                        }
                    }

                    File.Move(temporaryPath, destination);
                    temporaryPath = null;
                    return true;
                }
                catch (Exception error) when (IsPathError(error))
                {
                    return false;
                }
                finally
                {
                    if (temporaryPath != null)
                        TryDeleteFile(temporaryPath);
                }
            }
        }

        private void Write(FileLogEntry entry)
        {
            byte[] record;
            try
            {
                var fields = _selectFields(entry);
                if (fields == null || fields.Count == 0)
                    return;

                var payload = new JObject();
                foreach (var field in fields)
                    payload[field.Key] = new JValue(field.Value);

                var line = new JObject
                {
                    ["utc"] = DateTime.UtcNow,
                    ["level"] = entry.Level.ToString(),
                    ["fields"] = payload
                };
                record = Encoding.UTF8.GetBytes(line.ToString(Formatting.None) + "\n");
            }
            catch (Exception)
            {
                // Если фильтр не сформировал запись, исходные данные остаются только в основном журнале.
                return;
            }

            if (record.LongLength > _maxFileBytes)
                return;

            lock (FileGate)
            {
                try
                {
                    Directory.CreateDirectory(_directory);
                    Append(record);
                }
                catch (Exception error) when (IsPathError(error))
                {
                    // Файловая запись необязательна для работы потребителя.
                }
            }
        }

        private void Append(byte[] record)
        {
            var files = GetLogFiles();
            var latest = files.FindLastIndex(file => file.Length <= _maxFileBytes);
            var append = latest >= 0 && files[latest].Length <= _maxFileBytes - record.LongLength;
            var number = files.Count == 0 ? 1L : files[files.Count - 1].Number + 1L;
            var path = append
                ? files[latest].Path
                : Path.Combine(_directory, FilePrefix + number.ToString("D19", CultureInfo.InvariantCulture) + FileExtension);
            if (append)
            {
                using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                file.Write(record, 0, record.Length);
            }
            else
            {
                WriteNewFile(path, record);
            }

            for (var i = files.Count - 1; i >= 0; i--)
            {
                if (files[i].Length > _maxFileBytes && TryDeleteFile(files[i].Path))
                    files.RemoveAt(i);
            }

            var count = files.Count + (append ? 0 : 1);
            foreach (var file in files)
            {
                if (count <= _maxFileCount)
                    break;

                if (file.Path != path && TryDeleteFile(file.Path))
                    count--;
            }

            if (!append && count > _maxFileCount)
                TryDeleteFile(path);
        }

        private void WriteNewFile(string path, byte[] record)
        {
            var temp = Path.Combine(_directory, $".core-diagnostics-{Guid.NewGuid():N}.tmp");
            var created = false;
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    file.Write(record, 0, record.Length);
                }

                File.Move(temp, path);
                created = false;
            }
            finally
            {
                if (created)
                    TryDeleteFile(temp);
            }
        }

        private static bool TryDeleteFile(string path)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception error) when (IsPathError(error))
            {
                return false;
            }
        }

        private List<(long Number, string Path, long Length)> GetLogFiles()
        {
            var files = new List<(long Number, string Path, long Length)>();
            foreach (var path in Directory.EnumerateFiles(_directory, FilePrefix + "*" + FileExtension))
            {
                var name = Path.GetFileName(path);
                if (name.Length != FilePrefix.Length + NumberWidth + FileExtension.Length ||
                    !name.StartsWith(FilePrefix, StringComparison.Ordinal) ||
                    !name.EndsWith(FileExtension, StringComparison.Ordinal) ||
                    !long.TryParse(name.Substring(FilePrefix.Length, NumberWidth), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var number) ||
                    number <= 0 || number == long.MaxValue)
                    continue;

                var info = new FileInfo(path);
                if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
                    files.Add((number, path, info.Length));
            }

            files.Sort((left, right) => left.Number.CompareTo(right.Number));
            return files;
        }

        private static bool IsPathError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
            error is ArgumentException || error is NotSupportedException;
    }
}
