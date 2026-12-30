using System;
using System.Collections.Generic;
using System.IO;
using Core.Saves;
using Core.Saves.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Zenject;

namespace Core.Tests.EditMode
{
    public sealed class SaveServiceTests
    {
        private string _directory;
        private string _file;

        [SetUp]
        public void SetUp()
        {
            _directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            _file = Path.Combine(_directory, "save.json");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        [Test]
        public void ProjectBindingUsesConfiguredPathAndConvertersOnReadAndWrite()
        {
            const string previousJson = "{\"version\":1,\"values\":{\"item\":\"stone\"}}";
            File.WriteAllText(_file, previousJson);
            var project = new DiContainer();
            project.BindInstance(_file).WithId(SaveService.FilePathId);
            project.Bind<JsonConverter>().To<ItemConverter>().AsSingle();
            SavesInstaller.Install(project);

            using (project.Resolve<IDisposable>())
            {
                var saves = project.Resolve<ISaveService>();
                Assert.That(saves.Get<StoredItem>("item").Id, Is.EqualTo("stone"));
                saves.Set("item", new StoredItem("wood"));
            }

            var persisted = JObject.Parse(File.ReadAllText(_file));
            Assert.That((int)persisted["version"], Is.EqualTo(1));
            Assert.That((string)persisted["values"]["item"], Is.EqualTo("wood"));
            using var reopened = new SaveService(_file, new ItemConverter());
            Assert.That(reopened.Get<StoredItem>("item").Id, Is.EqualTo("wood"));
        }

        [Test]
        public void CleanStartIgnoresLegacyFileAndDisposePersistsOnlyNewValues()
        {
            var legacy = Path.Combine(_directory, "SaveFile.es3");
            File.WriteAllText(legacy, "legacy");
            using (var saves = new SaveService(_file))
            {
                Assert.That(saves.Get("level", 1), Is.EqualTo(1));
                Assert.That(saves.Exists("level"), Is.False);
                saves.Set("level", 2);
                Assert.That(saves.Exists("level"), Is.True);
                Assert.That(saves.Get<int>("level"), Is.EqualTo(2));
                Assert.That(File.Exists(_file), Is.False);
            }

            using var reopened = new SaveService(_file);
            Assert.That(reopened.Get<int>("level"), Is.EqualTo(2));
            Assert.That(File.ReadAllText(legacy), Is.EqualTo("legacy"));
        }

        [Test]
        public void FlushInsideNestedBatchCannotPersistHalfOfPurchase()
        {
            using var saves = new SaveService(_file);
            saves.Set("gold", 10f);
            saves.Flush();
            saves.StageBatch(() =>
            {
                saves.StageBatch(() => saves.Set("gold", 3f));
                saves.Flush();
                using var before = new SaveService(_file);
                Assert.That(before.Get<float>("gold"), Is.EqualTo(10f));
                saves.Set("owned", true);
            });
            saves.Flush();

            using var after = new SaveService(_file);
            Assert.That(after.Get<float>("gold"), Is.EqualTo(3f));
            Assert.That(after.Get<bool>("owned"), Is.True);
        }

        [Test]
        public void DeletingStoredAndPendingValuesPreservesUnrelatedKeys()
        {
            using (var saves = new SaveService(_file))
            {
                saves.Set("books", new List<IdLevelSave> { new() { Id = "книга", Level = 7 } });
                saves.Set("removed", 1);
                saves.Flush();
                saves.Set("removed", 2);
                saves.Delete("removed");
                saves.Set("pending", 3);
                saves.Delete("pending");
                Assert.That(saves.Exists("removed"), Is.False);
                Assert.That(saves.Exists("pending"), Is.False);
            }

            using var reopened = new SaveService(_file);
            Assert.That(reopened.Exists("removed"), Is.False);
            Assert.That(reopened.Exists("pending"), Is.False);
            var books = reopened.Get<List<IdLevelSave>>("books");
            Assert.That(books[0].Id, Is.EqualTo("книга"));
            Assert.That(books[0].Level, Is.EqualTo(7));
        }

        [Test]
        public void DeleteAllDoesNotRestoreOldProgressFromBackupOrBuffer()
        {
            using (var saves = new SaveService(_file))
            {
                saves.Set("level", 1);
                saves.Flush();
                saves.Set("level", 2);
                saves.Flush();
                saves.Set("pending", 3);
                saves.DeleteAll();
            }

            using var reopened = new SaveService(_file);
            Assert.That(reopened.Exists("level"), Is.False);
            Assert.That(reopened.Exists("pending"), Is.False);
        }

        [Test]
        public void FailedWritePreservesPreviousFileAndRetriesPendingChanges()
        {
            using var saves = new SaveService(_file);
            saves.Set("gold", 10);
            saves.Flush();
            saves.Set("gold", 4);
            saves.Set("owned", true);

            var obstacle = Directory.CreateDirectory(_file + ".tmp");
            try
            {
                Assert.That(saves.Flush, Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
                Assert.That(saves.Get<int>("gold"), Is.EqualTo(4));
                using var previous = new SaveService(_file);
                Assert.That(previous.Get<int>("gold"), Is.EqualTo(10));
                Assert.That(previous.Exists("owned"), Is.False);
            }
            finally
            {
                obstacle.Delete();
            }

            saves.Set("gold", 5);
            saves.Flush();
            using var reopened = new SaveService(_file);
            Assert.That(reopened.Get<int>("gold"), Is.EqualTo(5));
            Assert.That(reopened.Get<bool>("owned"), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DamagedOrMissingFileRecoversPreviousSaveAndAcceptsNewChanges(bool missing)
        {
            using (var saves = new SaveService(_file))
            {
                saves.Set("level", 2);
                saves.Flush();
                saves.Set("level", 3);
                saves.Flush();
            }

            if (missing)
                File.Delete(_file);
            else
                File.WriteAllText(_file, "{");

            using (var recovered = new SaveService(_file))
            {
                Assert.That(recovered.Get<int>("level"), Is.EqualTo(2));
                recovered.Set("gold", 7);
            }

            using var reopened = new SaveService(_file);
            Assert.That(reopened.Get<int>("level"), Is.EqualTo(2));
            Assert.That(reopened.Get<int>("gold"), Is.EqualTo(7));
        }

        private sealed class StoredItem
        {
            public StoredItem(string id) => Id = id;

            public string Id { get; }
        }

        private sealed class ItemConverter : JsonConverter<StoredItem>
        {
            public override StoredItem ReadJson(JsonReader reader, Type objectType, StoredItem existingValue,
                bool hasExistingValue, JsonSerializer serializer) => new((string)reader.Value);

            public override void WriteJson(JsonWriter writer, StoredItem value, JsonSerializer serializer) =>
                writer.WriteValue(value.Id);
        }

        [TestCase("{", "{")]
        [TestCase("{\"version\":999,\"values\":{}}", "{\"version\":1,\"values\":{}}")]
        public void UnreadableOrNewerSaveCannotBeSilentlyOverwritten(string main, string backup)
        {
            File.WriteAllText(_file, main);
            File.WriteAllText(_file + ".bak", backup);
            Assert.Throws<InvalidDataException>(() => new SaveService(_file).Dispose());
            Assert.That(File.ReadAllText(_file), Is.EqualTo(main));
            Assert.That(File.ReadAllText(_file + ".bak"), Is.EqualTo(backup));
        }
    }
}
