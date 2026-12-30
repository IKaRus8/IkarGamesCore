using System.IO;
using System.Text;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Core.Saves
{
    internal sealed class JsonSaveFile
    {
        private const int Version = 1;
        private readonly string _path;
        private readonly string _temporary;
        private readonly string _backup;

        public JObject Values { get; private set; }

        public JsonSaveFile(string path)
        {
            _path = Path.GetFullPath(path);
            _temporary = _path + ".tmp";
            _backup = _path + ".bak";

            if (!File.Exists(_path) && !File.Exists(_backup))
            {
                Values = new JObject();
                return;
            }

            if (File.Exists(_path))
            {
                try
                {
                    Values = Read(_path);
                    return;
                }
                catch (JsonException error)
                {
                    if (!File.Exists(_backup))
                        throw new InvalidDataException("Save file is damaged and no backup exists.", error);
                }
            }

            try
            {
                var recovered = Read(_backup);
                // Не подменяем исправный резерв повреждённым основным файлом.
                Commit(recovered, keepBackup: true);
                CustomLogger.LogWarning("Restored save from backup.", this);
            }
            catch (JsonException error)
            {
                throw new InvalidDataException("No valid save file or backup.", error);
            }
        }

        private static JObject Read(string path)
        {
            using var input = File.OpenText(path);
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            if (reader.Read() || root["version"]?.Type != JTokenType.Integer)
                throw new JsonSerializationException("Invalid save header.");

            // Новую версию нельзя затирать даже при наличии старой резервной копии.
            if (root["version"].ToString() != Version.ToString())
                throw new InvalidDataException("Unsupported save version.");

            return root["values"] as JObject ?? throw new JsonSerializationException("Missing save values.");
        }

        public void Commit(JObject next, bool keepBackup = false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            using (var stream = new FileStream(_temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var output = new StreamWriter(stream, new UTF8Encoding(false)))
            using (var writer = new JsonTextWriter(output))
            {
                new JObject { ["version"] = Version, ["values"] = next }.WriteTo(writer);
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(_path))
                File.Replace(_temporary, _path, keepBackup ? null : _backup);
            else
                File.Move(_temporary, _path);

            Values = next;
        }

        public void Clear()
        {
            File.Delete(_temporary);
            File.Delete(_backup);
            File.Delete(_path);
            Values = new JObject();
        }
    }
}
