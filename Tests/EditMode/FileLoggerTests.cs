using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class FileLoggerTests
    {
        private string _directory;
        private ConsoleRecorder _console;

        [SetUp]
        public void SetUp()
        {
            _directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            _console = new ConsoleRecorder();
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, recursive: true);

        [Test]
        public void PersistsOnlySelectedFieldsAndForwardsOriginalCalls()
        {
            var logger = new RotatingFileLogger(_console, _directory, 1024, 3,
                entry => entry.Level == FileLogLevel.Info ? Fields("safe") : null);
            var error = new InvalidOperationException("private exception");

            logger.Log("private message", "private sender");
            logger.LogWarning("private warning");
            logger.LogError("private error");
            logger.LogException(error);

            Assert.That(_console.Calls, Is.EqualTo(new object[]
                { "private message", "private warning", "private error", error }));
            var record = JObject.Parse(File.ReadAllText(LogFiles().Single()));
            Assert.That((string)record["fields"]["code"], Is.EqualTo("safe"));
            Assert.That(record.ToString(), Does.Not.Contain("private"));
        }

        [Test]
        public void RotatesByUtf8BytesAndKeepsTheNewestFiles()
        {
            var logger = new RotatingFileLogger(_console, _directory, 190, 2, entry => Fields(entry.Message));
            var suffix = new string('я', 32);
            for (var i = 0; i < 4; i++)
                logger.Log($"{i}{suffix}");

            logger.Log(new string('я', 200));

            var files = LogFiles().Select(path => new FileInfo(path)).ToArray();
            Assert.That(files.Length, Is.EqualTo(2));
            Assert.That(files.All(file => file.Length <= 190), Is.True);
            var records = files.Select(file => JObject.Parse(File.ReadAllText(file.FullName))).ToArray();
            Assert.That(records.Select(record => (string)record["fields"]["code"]),
                Is.EqualTo(new[] { "2" + suffix, "3" + suffix }));
            Assert.That(_console.Calls, Has.Count.EqualTo(5));
        }

        [Test]
        public void FailedRotationKeepsPreviousLogAndSucceedsAfterCollisionClears()
        {
            var logger = new RotatingFileLogger(_console, _directory, 190, 1, entry => Fields(entry.Message));
            var first = "first" + new string('x', 64);
            var second = "second" + new string('x', 64);
            logger.Log(first);
            var originalPath = LogFiles().Single();
            var original = File.ReadAllBytes(originalPath);
            var collision = Directory.CreateDirectory(
                Path.Combine(_directory, "core-diagnostics-0000000000000000002.jsonl"));

            Assert.DoesNotThrow(() => logger.Log(second));
            Assert.That(_console.Calls, Is.EqualTo(new[] { first, second }));
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { originalPath }));
            Assert.That(File.ReadAllBytes(originalPath), Is.EqualTo(original));
            Assert.That(collision.Exists, Is.True);

            collision.Delete();
            logger.Log(second);

            var rotatedPath = Directory.GetFiles(_directory).Single();
            Assert.That(rotatedPath, Is.EqualTo(collision.FullName));
            Assert.That((string)JObject.Parse(File.ReadAllText(rotatedPath))["fields"]["code"], Is.EqualTo(second));
            Assert.That(_console.Calls, Is.EqualTo(new[] { first, second, second }));
        }

        [Test]
        public void FileAndSelectionFailuresKeepTheConsoleUsable()
        {
            var blocked = Path.Combine(_directory, "blocked");
            File.WriteAllText(blocked, "existing data");
            var logger = new RotatingFileLogger(_console, blocked, 1024, 2, entry =>
                entry.Level == FileLogLevel.Warning
                    ? throw new InvalidOperationException("selector failed")
                    : Fields("safe"));

            Assert.DoesNotThrow(() => logger.LogWarning("first"));
            Assert.DoesNotThrow(() => logger.Log("second"));
            Assert.That(logger.TryExportZip(Path.Combine(_directory, "logs.zip")), Is.False);
            Assert.That(_console.Calls, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(File.ReadAllText(blocked), Is.EqualTo("existing data"));
        }

        [Test]
        public void ExportsOnlyLogFilesAndPreservesAnExistingDestination()
        {
            var logger = new RotatingFileLogger(_console, _directory, 1024, 2, _ => Fields("safe"));
            var target = Path.Combine(_directory, "export.zip");
            File.WriteAllText(Path.Combine(_directory, "profile.json"), "private profile");
            File.WriteAllText(Path.Combine(_directory, "core-diagnostics-manual.jsonl"), "foreign log");

            Assert.That(logger.TryExportZip(target), Is.False);
            logger.Log("event");
            Assert.That(logger.TryExportZip(target), Is.True);
            var original = File.ReadAllBytes(target);
            using (var archive = new ZipArchive(File.OpenRead(target), ZipArchiveMode.Read))
            {
                var entry = archive.Entries.Single();
                Assert.That(entry.FullName, Is.EqualTo(Path.GetFileName(LogFiles().First())));
                using var reader = new StreamReader(entry.Open());
                Assert.That(reader.ReadToEnd(), Does.Contain("safe").And.Not.Contain("private"));
            }

            logger.Log("event after export");
            Assert.That(logger.TryExportZip(target), Is.False);
            Assert.That(File.ReadAllBytes(target), Is.EqualTo(original));
        }

        [Test]
        public void SerializesConcurrentFileWritesWithoutLosingRecords()
        {
            var logger = new RotatingFileLogger(_console, _directory, 100000, 1, entry => Fields(entry.Message));

            Parallel.For(0, 40, index => logger.Log(index.ToString()));

            var records = File.ReadLines(LogFiles().Single())
                .Select(line => (string)JObject.Parse(line)["fields"]["code"]);
            Assert.That(records, Is.EquivalentTo(Enumerable.Range(0, 40).Select(index => index.ToString())));
        }

        private string[] LogFiles() =>
            Directory.GetFiles(_directory, "core-diagnostics-*.jsonl").OrderBy(path => path, StringComparer.Ordinal).ToArray();

        private static IReadOnlyDictionary<string, string> Fields(string code) =>
            new Dictionary<string, string> { ["code"] = code };

        private sealed class ConsoleRecorder : ILoggerService
        {
            public ConcurrentQueue<object> Calls { get; } = new();

            public void Log(string message, object sender = null) => Calls.Enqueue(message);
            public void LogWarning(string message, object sender = null) => Calls.Enqueue(message);
            public void LogError(string message, object sender = null) => Calls.Enqueue(message);
            public void LogException(Exception exception) => Calls.Enqueue(exception);
        }
    }
}
