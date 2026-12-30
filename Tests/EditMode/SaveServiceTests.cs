using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.Events;
using Core.Inventory;
using Core.Resources;
using Core.Rewards;
using Core.Saves;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using InventoryStore = Core.Inventory.Inventory;
using Zenject;

namespace Core.Tests.EditMode
{
    public sealed class SaveServiceTests
    {
        public enum StoreKind
        {
            Memory,
            Json,
            Unity
        }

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

        [Test]
        public void UnitySaveTransactionUsesWrapperAndUpdatesEveryBalanceBeforeNotifying()
        {
            using var saves = new SaveService(_file);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            saves.Set("save.gold", 10f);
            saves.Set("save.gems", 8f);
            var gold = currencies.GetCurrency("gold");
            var gems = currencies.GetCurrency("gems");
            ISaveTransaction captured = null;
            var observed = new List<(string Name, float Gold, float Gems, int Reward, bool TokenActive)>();

            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
                observed.Add((change.CurrencyId, gold.Balance, gems.Balance,
                    saves.Get<int>("reward"), captured?.IsActiveFor(saves) ?? false)));
            Assert.That(saves.TryStage(token =>
            {
                captured = token;
                Assert.That(token.IsActiveFor(saves), Is.True);
                Assert.That(currencies.TrySpend("gold", 3f, token), Is.True);
                Assert.That(currencies.TrySpend("gems", 2f, token), Is.True);
                saves.Set("reward", 1);
                Assert.That(gold.Balance, Is.EqualTo(10f));
                Assert.That(gems.Balance, Is.EqualTo(8f));
                Assert.That(observed, Is.Empty);
                return true;
            }), Is.True);

            Assert.That(captured.IsActiveFor(saves), Is.False);
            Assert.That(observed, Is.EquivalentTo(new[]
            {
                ("gold", 7f, 6f, 1, false),
                ("gems", 7f, 6f, 1, false)
            }));
            saves.Flush();
            saves.Flush();
            Assert.That(observed, Has.Count.EqualTo(2));

            using var reopened = new SaveService(_file);
            Assert.That(reopened.Get<float>("save.gold"), Is.EqualTo(7f));
            Assert.That(reopened.Get<float>("save.gems"), Is.EqualTo(6f));
            Assert.That(reopened.Get<int>("reward"), Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RejectedOrThrowingPreparationClosesTokenAndRestoresPendingValues(bool throws)
        {
            var saves = new MemorySaveService();
            saves.Set("save.gold", 10f);
            saves.Set("reward", 1);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency("gold");
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
            ISaveTransaction captured = null;

            bool Prepare(ISaveTransaction token)
            {
                captured = token;
                Assert.That(currencies.TrySpend("gold", 3f, token), Is.True);
                saves.Set("reward", 2);
                if (throws)
                    throw new InvalidOperationException("Preparation failed.");
                return false;
            }

            if (throws)
                Assert.Throws<InvalidOperationException>(() => saves.TryStage(Prepare));
            else
                Assert.That(saves.TryStage(Prepare), Is.False);

            Assert.That(captured.IsActiveFor(saves), Is.False);
            Assert.That(saves.IsPreparingChanges, Is.False);
            Assert.That(saves.Get<int>("reward"), Is.EqualTo(1));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(saves.Writes, Has.Count.EqualTo(2));
            Assert.That(observed, Is.Empty);

            Assert.That(saves.TryStage(token =>
            {
                Assert.That(currencies.TrySpend("gold", 3f, captured), Is.False);
                return currencies.TrySpend("gold", 2f, token);
            }), Is.True);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(8f));
            Assert.That(observed, Is.EqualTo(new[] { 8f }));
        }

        [TestCase(StoreKind.Memory, false,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Memory,False)")]
        [TestCase(StoreKind.Memory, true,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Memory,True)")]
        [TestCase(StoreKind.Json, false,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Json,False)")]
        [TestCase(StoreKind.Json, true,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Json,True)")]
        [TestCase(StoreKind.Unity, false,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Unity,False)")]
        [TestCase(StoreKind.Unity, true,
            TestName = nameof(LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance) + "(Unity,True)")]
        public void LateStageRefusalOrExceptionKeepsBothColdWalletsAtAcceptedBalance(StoreKind store, bool throws)
        {
            var saves = OpenSaveService(store);
            using var disposal = saves as IDisposable;
            saves.Set("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            using var otherCurrencies = new CurrenciesController(saves, bus);
            ICurrency wallet = null;
            ICurrency otherWallet = null;

            bool ReadWalletsThenReject()
            {
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(4f));
                wallet = currencies.GetCurrency("gold");
                otherWallet = otherCurrencies.GetCurrency("gold");
                Assert.That(wallet.Balance, Is.EqualTo(10f));
                Assert.That(otherWallet.Balance, Is.EqualTo(10f));
                if (throws)
                    throw new InvalidOperationException("The last change failed.");

                return false;
            }

            bool Prepare(ISaveTransaction token)
            {
                Assert.That(currencies.TrySpend("gold", 6f, token), Is.True);
                return token.TryStage("late", ReadWalletsThenReject, () => { }, _ => { });
            }

            if (throws)
                Assert.Throws<InvalidOperationException>(() => saves.TryStage(Prepare));
            else
                Assert.That(saves.TryStage(Prepare), Is.False);

            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(currencies.GetCurrency("gold"), Is.SameAs(wallet));
            Assert.That(otherCurrencies.GetCurrency("gold"), Is.SameAs(otherWallet));
            Assert.That(wallet.Balance, Is.EqualTo(10f));
            Assert.That(otherWallet.Balance, Is.EqualTo(10f));
            Assert.That(wallet.TryAdd(2f), Is.True);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(12f));
        }

        [TestCase(StoreKind.Memory,
            TestName = nameof(AcceptedStageUpdatesWalletFirstReadDuringPreparationAndAllowsTopUp) + "(Memory)")]
        [TestCase(StoreKind.Json,
            TestName = nameof(AcceptedStageUpdatesWalletFirstReadDuringPreparationAndAllowsTopUp) + "(Json)")]
        [TestCase(StoreKind.Unity,
            TestName = nameof(AcceptedStageUpdatesWalletFirstReadDuringPreparationAndAllowsTopUp) + "(Unity)")]
        public void AcceptedStageUpdatesWalletFirstReadDuringPreparationAndAllowsTopUp(StoreKind store)
        {
            var saves = OpenSaveService(store);
            using var disposal = saves as IDisposable;
            saves.Set("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            ICurrency wallet = null;
            var observed = new List<(string CurrencyId, float Balance)>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
                observed.Add((change.CurrencyId, change.Balance)));

            bool ReadWallet()
            {
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(4f));
                wallet = currencies.GetCurrency("gold");
                Assert.That(wallet.Balance, Is.EqualTo(10f));
                return true;
            }

            Assert.That(saves.TryStage(token =>
            {
                Assert.That(currencies.TrySpend("gold", 6f, token), Is.True);
                return token.TryStage("late", ReadWallet, () => { }, _ => { });
            }), Is.True);

            Assert.That(currencies.GetCurrency("gold"), Is.SameAs(wallet));
            Assert.That(wallet.Balance, Is.EqualTo(4f));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(4f));
            Assert.That(wallet.TryAdd(2f), Is.True);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(6f));
            Assert.That(observed, Is.EqualTo(new[] { ("gold", 4f), ("gold", 6f) }));
        }

        private ISaveService OpenSaveService(StoreKind store) => store switch
        {
            StoreKind.Memory => new MemorySaveService(),
            StoreKind.Json => new JsonSaveStore(_file),
            StoreKind.Unity => new SaveService(_file),
            _ => throw new ArgumentOutOfRangeException(nameof(store), store, null)
        };

        [Test]
        public void OpenTransactionRejectsForeignTokenAndDuplicateWalletSpend()
        {
            var saves = new MemorySaveService();
            var foreign = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            foreign.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            using var secondController = new CurrenciesController(saves, bus);
            using var foreignCurrencies = new CurrenciesController(foreign, bus);

            Assert.That(saves.TryStage(token =>
            {
                Assert.That(foreign.TryStage(otherToken =>
                {
                    Assert.That(currencies.TrySpend("gold", 4f, otherToken), Is.False);
                    Assert.That(foreignCurrencies.TrySpend("gold", 4f, token), Is.False);
                    return false;
                }), Is.False);

                Assert.That(currencies.TrySpend("gold", 4f, token), Is.True);
                Assert.That(currencies.TrySpend("gold", 2f, token), Is.False);
                Assert.That(secondController.TrySpend("gold", 2f, token), Is.False);
                return true;
            }), Is.True);

            Assert.That(saves.Writes, Is.EqualTo(new[] { ("save.gold", (object)6f) }));
            Assert.That(foreign.Writes, Is.Empty);
            Assert.That(currencies.GetCurrency("gold").Balance, Is.EqualTo(6f));
            Assert.That(foreignCurrencies.GetCurrency("gold").Balance, Is.EqualTo(10f));
        }

        [Test]
        public void PreparationAndDeliveryBlockReentryAndDirectWalletChanges()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency("gold");
            var nestedRejected = false;
            var directRejected = false;
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(_ =>
            {
                try { saves.TryStage(_ => true); }
                catch (InvalidOperationException) { nestedRejected = true; }
                try { gold.TrySpend(1f); }
                catch (InvalidOperationException) { directRejected = true; }
            });

            Assert.That(saves.TryStage(token =>
            {
                Assert.Throws<InvalidOperationException>(() => saves.TryStage(_ => true));
                Assert.Throws<InvalidOperationException>(() => gold.TryAdd(1f));
                Assert.Throws<InvalidOperationException>(() => gold.TrySpend(1f));
                return currencies.TrySpend("gold", 3f, token);
            }), Is.True);

            Assert.That(nestedRejected, Is.True);
            Assert.That(directRejected, Is.True);
            Assert.That(gold.Balance, Is.EqualTo(7f));
            Assert.That(saves.Writes, Is.EqualTo(new[] { ("save.gold", (object)7f) }));
            subscription.Dispose();

            Assert.That(gold.TrySpend(1f), Is.True);
            Assert.That(saves.TryStage(_ => true), Is.True);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(6f));
        }

        [Test]
        public void DisposingControllerDuringPreparationRejectsAllTransactionChanges()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency("gold");
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

            Assert.That(saves.TryStage(token =>
            {
                Assert.That(currencies.TrySpend("gold", 3f, token), Is.True);
                saves.Set("reward", 1);
                currencies.Dispose();
                return true;
            }), Is.False);

            Assert.That(saves.Exists("reward"), Is.False);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(observed, Is.Empty);
            Assert.That(saves.TryStage(token =>
            {
                Assert.Throws<ObjectDisposedException>(() => currencies.TrySpend("gold", 1f, token));
                return false;
            }), Is.False);
        }

        [Test]
        public void FailedAcceptedUpdateAndLoggerDoNotInterruptOtherWalletUpdates()
        {
            var loggerField = typeof(CustomLogger).GetField("_service", BindingFlags.Static | BindingFlags.NonPublic);
            var previousLogger = loggerField.GetValue(null);
            var logger = new FailingLogger();
            try
            {
                CustomLogger.SetService(logger);
                var saves = new MemorySaveService();
                saves.Seed("save.gold", 10f);
                saves.Seed("save.gems", 8f);
                using var bus = new EventBus();
                using var currencies = new CurrenciesController(saves, bus);
                var gold = currencies.GetCurrency("gold");
                var gems = currencies.GetCurrency("gems");
                var observed = new List<(float Gold, float Gems)>();
                using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
                {
                    if (change.CurrencyId == "gold")
                        observed.Add((change.Balance, gems.Balance));
                });
                var failedParticipantNotifications = 0;

                Assert.That(saves.TryStage(token =>
                {
                    Assert.That(token.TryStage("stored", () =>
                    {
                        saves.Set("stored", 1);
                        return true;
                    }, () => throw new InvalidOperationException("Test in-memory update failed."),
                        _ => failedParticipantNotifications++), Is.True);
                    Assert.That(currencies.TrySpend("gold", 3f, token), Is.True);
                    return currencies.TrySpend("gems", 2f, token);
                }), Is.True);

                Assert.That(saves.Get<int>("stored"), Is.EqualTo(1));
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(7f));
                Assert.That(saves.Get<float>("save.gems"), Is.EqualTo(6f));
                Assert.That(gold.Balance, Is.EqualTo(7f));
                Assert.That(failedParticipantNotifications, Is.Zero);
                Assert.That(observed, Is.EqualTo(new[] { (7f, 6f) }));
                Assert.That(logger.Errors, Has.Count.EqualTo(1));
                Assert.That(logger.Errors[0], Does.Contain("an in-memory update failed"));
            }
            finally
            {
                loggerField.SetValue(null, previousLogger);
            }
        }

        private sealed class FailingLogger : ILoggerService
        {
            public List<string> Errors { get; } = new();

            public void Log(string message, object sender = null) { }
            public void LogWarning(string message, object sender = null) { }

            public void LogError(string message, object sender = null)
            {
                Errors.Add(message);
                throw new InvalidOperationException("Test logger failed.");
            }

            public void LogException(Exception exception) => throw exception;
        }

        [Test]
        public void InventoryCanConsumeUsesTheSameStackRulesAsConsumption()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            inventory.Set(new StackItem("pass", 2));
            inventory.Set(new FixedItem("badge"));
            foreach (var (id, amount) in new[] { ("pass", 0), ("pass", 3), ("badge", 1), ("missing", 1) })
            {
                Assert.That(inventory.CanConsume(id, amount), Is.False);
                Assert.That(inventory.TryConsume(id, amount), Is.False);
            }

            Assert.That(inventory.CanConsume("pass", 2), Is.True);
            Assert.That(saves.Writes, Has.Count.EqualTo(2));
            Assert.That(inventory.TryConsume("pass", 2), Is.True);
            Assert.That(inventory.CanConsume("pass", 1), Is.False);
        }

        [Test]
        public void PendingRewardsRequireTheirStoreAndTheInventoryStoreToMatch()
        {
            var saves = new MemorySaveService();
            var foreign = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var mismatched = new PendingRewardService(new InventoryStore(foreign), saves);

            Assert.That(inventory.Uses(saves), Is.True);
            Assert.That(inventory.Uses(foreign), Is.False);
            Assert.That(pending.Uses(saves), Is.True);
            Assert.That(pending.Uses(foreign), Is.False);
            Assert.That(mismatched.Uses(saves), Is.False);
            Assert.That(mismatched.Uses(foreign), Is.False);
        }

        private sealed class StackItem : ConsumableInventoryItem
        {
            public override string Type => "stack";
            public StackItem(string id, int amount) : base(id, amount) { }
        }

        private sealed class FixedItem : InventoryItem
        {
            public override string Type => "fixed";
            public FixedItem(string id) : base(id) { }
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
