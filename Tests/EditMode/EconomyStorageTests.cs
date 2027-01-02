using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Core.Currencies;
using Core.Events;
using Core.Inventory;
using Core.Inventory.Interfaces;
using Core.Saves;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using InventoryStore = Core.Inventory.Inventory;

namespace Core.Tests.EditMode
{
    public sealed class EconomyStorageTests
    {
        [Test]
        public void CurrencyModelsReuseSavedBalancesAndWriteWithoutSubscribers()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 5f);
            saves.Seed("save.gems", 11f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency("gold");
            Assert.That(currencies.GetCurrency("gold"), Is.SameAs(gold));
            Assert.That(gold.Balance, Is.EqualTo(5f));
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(currencies.TryAddCurrency("gold", 2f), Is.True);

            Assert.That(gold.Balance, Is.EqualTo(7f));
            Assert.That(currencies.IsEnough("gold", 7f), Is.True);
            Assert.That(saves.Writes.Single(), Is.EqualTo(("save.gold", (object)7f)));

            currencies.RemoveCurrency("gold", 9f);

            Assert.That(gold.Balance, Is.Zero);
            Assert.That(saves.Writes[1], Is.EqualTo(("save.gold", (object)0f)));
            Assert.That(saves.Writes.Count, Is.EqualTo(2));

            var gems = currencies.GetCurrency("gems");
            Assert.That(gems.Balance, Is.EqualTo(11f));
            currencies.Dispose();

            var notifications = 0;
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(_ => notifications++);
            saves.OnRead = key => Assert.Fail($"Unexpected save read: '{key}'.");
            Assert.Throws<ObjectDisposedException>(() => gems.TrySpend(1f));
            Assert.Throws<ObjectDisposedException>(() => gems.TryAdd(1f));
            Assert.Throws<ObjectDisposedException>(() => currencies.GetCurrency("gems"));
            Assert.Throws<ObjectDisposedException>(() => currencies.GetCurrency("cold"));
            Assert.Throws<ObjectDisposedException>(() => currencies.TryAddCurrency("gems", 1f));
            Assert.Throws<ObjectDisposedException>(() => currencies.RemoveCurrency("gems", 1f));
            Assert.Throws<ObjectDisposedException>(() => currencies.IsEnough("gems", 1f));
            saves.OnRead = null;

            Assert.That(gems.Balance, Is.EqualTo(11f));
            Assert.That(saves.Get<float>("save.gems"), Is.EqualTo(11f));
            Assert.That(saves.Writes.Count, Is.EqualTo(2));
            Assert.That(notifications, Is.Zero);
        }

        [Test]
        public void AllControllerEntryPointsRejectReservedCurrencyBeforeReadingOrWriting()
        {
            var saves = new MemorySaveService
            {
                OnRead = key => Assert.Fail($"Unexpected save read: '{key}'.")
            };
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            const string id = "inventory";
            TestDelegate[] operations =
            {
                () => currencies.GetCurrency(id),
                () => currencies.TryAddCurrency(id, 1f),
                () => currencies.RemoveCurrency(id, 1f),
                () => currencies.IsEnough(id, 1f)
            };

            foreach (var operation in operations)
            {
                var error = Assert.Throws<ArgumentException>(operation);
                Assert.That(error.ParamName, Is.EqualTo("id"));
                Assert.That(error.Message, Does.Contain($"'{id}'"));
            }

            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void InventoryOnlyConsumesTheRequestedPositiveQuantity()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            inventory.Set(new TestBook("book"));
            inventory.Set(new TestBooster("boost", 3));
            saves.Flush();
            var reopened = new InventoryStore(saves);
            saves.Writes.Clear();

            Assert.That(reopened.TryConsume("book"), Is.False);
            Assert.That(reopened.TryConsume("boost", 0), Is.False);
            Assert.That(reopened.TryConsume("boost", -1), Is.False);
            Assert.That(reopened.TryConsume("boost", 4), Is.False);
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(reopened.TryConsume("boost", 2), Is.True);
            Assert.That(reopened.TryGet<TestBooster>("boost", out var booster), Is.True);
            Assert.That(booster.Amount, Is.EqualTo(1));
            Assert.That(reopened.TryConsume("boost"), Is.True);
            Assert.That(reopened.Items.Keys, Is.EqualTo(new[] { "book" }));
            Assert.That(reopened.TryConsume("boost"), Is.False);
            Assert.That(reopened.TryConsume("unknown"), Is.False);
            Assert.That(reopened.TryConsume(string.Empty), Is.False);
            Assert.That(reopened.TryConsume(null), Is.False);
            Assert.That(saves.Writes.Count, Is.EqualTo(2));
        }

        [Test]
        public void InventoryTrySetReportsNullItemWithoutSaving()
        {
            var saves = new MemorySaveService();
            IInventoryWithTrySet inventory = new InventoryStore(saves);

            Assert.That(inventory.TrySet(null, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(InventorySetFailure.NullItem));
            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [TestCase(null, "book", InventorySetFailure.EmptyId)]
        [TestCase("", "book", InventorySetFailure.EmptyId)]
        [TestCase("book", null, InventorySetFailure.EmptyType)]
        [TestCase("book", "", InventorySetFailure.EmptyType)]
        [TestCase("book", " \t", InventorySetFailure.EmptyType)]
        public void InventoryTrySetReportsInvalidIdOrTypeWithoutSaving(string id, string type,
            InventorySetFailure expectedReason)
        {
            var saves = new MemorySaveService();
            IInventoryWithTrySet inventory = new InventoryStore(saves);

            Assert.That(inventory.TrySet(new TestBook(id, type), out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(expectedReason));
            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InventoryTrySetReportsTypeConflictAndPreservesTheOwnedItem()
        {
            var saves = new MemorySaveService();
            IInventoryWithTrySet inventory = new InventoryStore(saves);
            var book = new TestBook("shared");
            inventory.Set(book);
            saves.Writes.Clear();

            Assert.That(inventory.TrySet(new TestBooster(book.Id, 1), out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(InventorySetFailure.TypeConflict));
            Assert.That(inventory.Items.Values.Single(), Is.SameAs(book));
            Assert.That(saves.Writes, Is.Empty);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InventoryTrySetInsertsAndReplacesAnItemOfTheSameType()
        {
            var saves = new MemorySaveService();
            IInventoryWithTrySet inventory = new InventoryStore(saves);
            var initial = new TestBooster("boost", 1);
            var updated = new TestBooster(initial.Id, 3);

            Assert.That(inventory.TrySet(initial, out var reason), Is.True);
            Assert.That(reason, Is.EqualTo(InventorySetFailure.None));
            Assert.That(inventory.Items[initial.Id], Is.SameAs(initial));

            Assert.That(inventory.TrySet(updated, out reason), Is.True);
            Assert.That(reason, Is.EqualTo(InventorySetFailure.None));
            Assert.That(inventory.Items.Values.Single(), Is.SameAs(updated));
            Assert.That(saves.Writes, Has.Count.EqualTo(2));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void InventoryCannotReplaceAnOwnedItemWithAnotherResourceType()
        {
            var inventory = new InventoryStore(new MemorySaveService());
            var book = new TestBook("shared");
            inventory.Set(book);
            LogAssert.Expect(LogType.Error, new Regex("Cannot replace 'shared' with a different item type"));
            inventory.Set(new TestBooster("shared", 1));
            Assert.That(inventory.TryGet<InventoryItem>("shared", out var owned), Is.True);
            Assert.That(owned, Is.SameAs(book));
        }

        [Test]
        public void InventoryRejectsMissingResourceTypesWithoutSaving()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);

            foreach (var type in new[] { null, string.Empty, " \t" })
            {
                LogAssert.Expect(LogType.Error, new Regex("Inventory item 'book' was not saved: resource type"));
                inventory.Set(new TestBook("book", type));
            }

            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("unknown")]
        public void InventoryTryGetReturnsFalseAndNullForMissingOrEmptyId(string id)
        {
            var inventory = new InventoryStore(new MemorySaveService());
            inventory.Set(new TestBook("book"));

            Assert.That(inventory.TryGet<InventoryItem>(id, out var item), Is.False);
            Assert.That(item, Is.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        public void SaveServiceRejectsEmptyKeysBeforeReadingOrStaging(string key)
        {
            using var saves = new SaveService(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
            LogAssert.Expect(LogType.Error, InvalidKeyLog("Get"));
            Assert.That(saves.Get(key, 13), Is.EqualTo(13));
            LogAssert.Expect(LogType.Error, InvalidKeyLog("Exists"));
            Assert.That(saves.Exists(key), Is.False);
            LogAssert.Expect(LogType.Error, InvalidKeyLog("Set"));
            saves.Set(key, 25);
            LogAssert.Expect(LogType.Error, InvalidKeyLog("Delete"));
            saves.Delete(key);
        }

        private static Regex InvalidKeyLog(string operation) =>
            new($@"SaveService\.{operation} ignored: key is null or empty");

        private sealed class TestBook : InventoryItem
        {
            public override string Type { get; }
            public TestBook(string id, string type = "book") : base(id) => Type = type;
        }

        private sealed class TestBooster : ConsumableInventoryItem
        {
            public override string Type => "Book";
            public TestBooster(string id, int amount) : base(id, amount) { }
        }
    }
}
