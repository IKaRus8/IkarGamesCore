using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.Events;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using InventoryStore = Core.Inventory.Inventory;

namespace Core.Tests.EditMode
{
    public sealed class AtomicPurchaseTests
    {
        private const string Gold = "gold";
        private const string Gems = "gems";
        private const string OfferId = "offer";

        [Test]
        public void DifferentCostTypesCannotOverdrawTheSameWallet()
        {
            AssertOverdrawIsRejected(10, 6, 6);
            AssertOverdrawIsRejected(79, 30, 50);
        }

        private static void AssertOverdrawIsRejected(float balance, float first, float second)
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", balance);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var probe = new PurchaseWalletProbe(currencies);
            var gold = currencies.GetCurrency(Gold);
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
            var fixture = CreatePurchase(saves, Wallet(probe, "coins"), Wallet(probe, "tokens"));
            var product = Offer(Cost("coins", Gold, first), Cost("tokens", Gold, second));

            Assert.That(fixture.Purchase.Check(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(fixture.Purchase.Buy(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            var total = first + second;
            Assert.That(probe.Checks, Is.EqualTo(new[] { (Gold, total), (Gold, total) }));
            Assert.That(probe.Spends, Is.Empty);
            Assert.That(gold.Balance, Is.EqualTo(balance));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(balance));
            Assert.That(observed, Is.Empty);
            Assert.That(fixture.Pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
        }

        [Test]
        public void AliasesChargeOneWalletAndKeepTheItemWithTheSameIdSeparate()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 81f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var probe = new PurchaseWalletProbe(currencies);
            var inventory = new InventoryStore(saves);
            inventory.Set(new Pass(3, Gold));
            var fixture = CreatePurchase(saves, Wallet(probe, "coins"),
                new Handler("tokens", (_, _) => PurchaseSource.Currency(probe, Gold)),
                new Handler("pass", (_, id) => PurchaseSource.Item<Pass>(inventory, id, "pass")));
            var product = Offer(Cost("coins", Gold, 30), Cost("tokens", "gold-alias", 50), Cost("pass", Gold, 2));

            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(probe.Checks, Is.EqualTo(new[] { (Gold, 80f) }));
            Assert.That(probe.Spends, Is.Empty);
            Assert.That(inventory.TryGet<Pass>(Gold, out var before), Is.True);
            Assert.That(before.Amount, Is.EqualTo(3));
            Assert.That(saves.Writes, Has.Count.EqualTo(1));

            Assert.That(fixture.Purchase.Buy(product).IsSuccess, Is.True);
            Assert.That(probe.Checks, Is.EqualTo(new[] { (Gold, 80f), (Gold, 80f) }));
            Assert.That(probe.Spends, Is.EqualTo(new[] { (Gold, 80f) }));
            Assert.That(currencies.GetCurrency(Gold).Balance, Is.EqualTo(1f));
            Assert.That(inventory.TryGet<Pass>(Gold, out var after), Is.True);
            Assert.That(after.Amount, Is.EqualTo(1));
        }

        [Test]
        public void RefusalAndExceptionFromTheSecondOwnerLeaveFileAndBalanceUntouched()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            try
            {
                var path = Path.Combine(directory.FullName, "save.json");
                var saves = new JsonSaveStore(path);
                saves.Set("save.gold", 10f);
                saves.Flush();
                var before = File.ReadAllText(path);

                using var bus = new EventBus();
                using var currencies = new CurrenciesController(saves, bus);
                var gold = currencies.GetCurrency(Gold);
                var observed = new List<float>();
                using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"),
                    new Handler("refuse", (_, _) => PurchaseSource.Project<int>("project.refuse", (_, _) => (false, 0))),
                    new Handler("fail", (_, _) => PurchaseSource.Project<int>("project.fail", (_, _) =>
                        throw new InvalidOperationException("second owner failed"))));

                var rejected = Offer(Cost("coins", Gold, 6), Cost("refuse", "second", 1));
                Assert.That(fixture.Purchase.Check(rejected).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
                Assert.That(fixture.Purchase.Buy(rejected).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
                var interrupted = Offer(Cost("coins", Gold, 6), Cost("fail", "second", 1));
                Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Check(interrupted));
                Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(interrupted));

                saves.Flush();
                var reopened = new JsonSaveStore(path);
                Assert.That(reopened.Get<float>("save.gold"), Is.EqualTo(10f));
                Assert.That(File.ReadAllText(path), Is.EqualTo(before));
                Assert.That(gold.Balance, Is.EqualTo(10f));
                Assert.That(observed, Is.Empty);
                Assert.That(fixture.Pending.GetPendingRewards(), Is.Empty);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void RefusalPreservesAStackThatWasStagedBeforeThePurchase()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var item = new Pass(5);
            inventory.Set(item);
            var fixture = CreatePurchase(saves,
                new Handler("pass", (_, id) => PurchaseSource.Item<Pass>(inventory, id)),
                new Handler("refuse", (_, _) => PurchaseSource.Project<int>("project.refuse", (_, _) =>
                {
                    Assert.That(inventory.Items[item.Id], Is.SameAs(item));
                    Assert.That(saves.Writes, Has.Count.EqualTo(1));
                    return (false, 0);
                })));
            var firstCost = Cost("pass", item.Id, 3);
            var rejected = Offer(firstCost, Cost("refuse", "second", 1));

            Assert.That(fixture.Purchase.Check(rejected).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(fixture.Purchase.Buy(rejected).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(inventory.Items[item.Id], Is.SameAs(item));
            Assert.That(item.Amount, Is.EqualTo(5));
            Assert.That(saves.Writes, Has.Count.EqualTo(1));

            var accepted = fixture.Purchase.Buy(Offer(firstCost));
            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(inventory.Items[item.Id], Is.TypeOf<Pass>());
            Assert.That(((Pass)inventory.Items[item.Id]).Amount, Is.EqualTo(2));
            Assert.That(item.Amount, Is.EqualTo(5));
        }

        [Test]
        public void FirstNotificationSeesBothUpdatedWalletsAndThePendingReward()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 20f);
            saves.Seed("save.gems", 20f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"), Wallet(currencies, "tokens"));
            var product = Offer(Cost("coins", Gold, 2), Cost("coins", Gems, 3), Cost("tokens", Gold, 4));
            var gold = currencies.GetCurrency(Gold);
            var gems = currencies.GetCurrency(Gems);
            var snapshots = new List<(string Id, float Published, float Gold, float Gems, float SavedGold,
                float SavedGems, string Source)>();
            var nested = new List<PurchaseResultReason>();

            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
            {
                snapshots.Add((change.CurrencyId, change.Balance, gold.Balance, gems.Balance,
                    saves.Get<float>("save.gold"), saves.Get<float>("save.gems"),
                    fixture.Pending.GetPendingRewards().SingleOrDefault()?.Source));
                if (change.CurrencyId == Gold)
                {
                    nested.Add(fixture.Purchase.Check(product).Reason);
                    nested.Add(fixture.Purchase.Buy(product).Reason);
                }
            });

            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(snapshots, Is.Empty);
            var result = fixture.Purchase.Buy(product);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TransactionId, Is.Not.Empty);
            Assert.That(snapshots, Is.EquivalentTo(new[]
            {
                (Gold, 14f, 14f, 17f, 14f, 17f, result.TransactionId),
                (Gems, 17f, 14f, 17f, 14f, 17f, result.TransactionId)
            }));
            Assert.That(nested, Is.EqualTo(new[]
            {
                PurchaseResultReason.PurchaseInProgress,
                PurchaseResultReason.PurchaseInProgress
            }));
            Assert.That(fixture.Pending.GetPendingRewards().Count, Is.EqualTo(1));
        }

        [Test]
        public void ObserverAndDiskFailuresLeaveThePurchaseAcceptedForAFlushRetry()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            try
            {
                var path = Path.Combine(directory.FullName, "save.json");
                var saves = new JsonSaveStore(path);
                saves.Set("save.gold", 10f);
                saves.Set("save.gems", 10f);
                saves.Flush();

                using var bus = new EventBus();
                using var currencies = new CurrenciesController(saves, bus);
                var gold = currencies.GetCurrency(Gold);
                var gems = currencies.GetCurrency(Gems);
                using var failingObserver = bus.Subscribe<CurrencyBalanceChanged>(change =>
                {
                    if (change.CurrencyId == Gold)
                        throw new InvalidOperationException("test observer failed");
                });
                var observed = new List<(string CurrencyId, float Balance)>();
                using var observer = bus.Subscribe<CurrencyBalanceChanged>(change =>
                    observed.Add((change.CurrencyId, change.Balance)));
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));
                var temporaryPath = Directory.CreateDirectory(path + ".tmp");
                LogAssert.Expect(LogType.Exception, new Regex("test observer failed"));
                LogAssert.Expect(LogType.Error, new Regex("is pending save"));
                var result = fixture.Purchase.Buy(Offer(Cost("coins", Gold, 4), Cost("coins", Gems, 3)));

                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);
                Assert.That((gold.Balance, gems.Balance), Is.EqualTo((6f, 7f)));
                Assert.That(observed, Is.EquivalentTo(new[] { (Gold, 6f), (Gems, 7f) }));
                Assert.That(new JsonSaveStore(path).Get<float>("save.gold"), Is.EqualTo(10f));
                var pending = fixture.Pending.GetPendingRewards().Single();
                Assert.That(pending.Source, Is.EqualTo(result.TransactionId));

                temporaryPath.Delete();
                saves.Flush();
                saves.Flush();
                var reopened = new JsonSaveStore(path);
                var restored = new PendingRewardService(new InventoryStore(reopened), reopened).GetPendingRewards().Single();
                Assert.That((restored.Id, restored.Source), Is.EqualTo((pending.Id, result.TransactionId)));
                Assert.That(reopened.Get<float>("save.gold"), Is.EqualTo(6f));
                Assert.That(reopened.Get<float>("save.gems"), Is.EqualTo(7f));
                Assert.That(observed, Is.EquivalentTo(new[] { (Gold, 6f), (Gems, 7f) }));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void AnOuterStageBatchCanAddUpgradeStateBeforeFlushingThePayment()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));
            var product = new Product("upgrade", Array.Empty<IResourceModel>(),
                new ResourcePrice(new[] { Cost("coins", Gold, 4) }));

            saves.StageBatch(() =>
            {
                var result = fixture.Purchase.Buy(product);
                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(6f));
                Assert.That(saves.FlushCount, Is.Zero);
                saves.Set("upgrade.level", 2);
            });

            saves.Flush();
            Assert.That(saves.FlushCount, Is.EqualTo(1));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(6f));
            Assert.That(saves.Get<int>("upgrade.level"), Is.EqualTo(2));
        }

        [Test]
        public void InvalidWholeGroupIsRejectedBeforeCurrencyBalanceCheck()
        {
            var saves = new MemorySaveService();
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var probe = new PurchaseWalletProbe(currencies);
            var fixture = CreatePurchase(saves, Wallet(probe, "coins"));
            var product = Offer(Cost("coins", Gold, 16_777_216), Cost("coins", Gold, 1));

            var check = fixture.Purchase.Check(product);
            var buy = fixture.Purchase.Buy(product);

            Assert.That((check.Reason, check.ResourceId), Is.EqualTo((PurchaseResultReason.InvalidCost, Gold)));
            Assert.That((buy.Reason, buy.ResourceId), Is.EqualTo((PurchaseResultReason.InvalidCost, Gold)));
            Assert.That(probe.Checks, Is.Empty);
            Assert.That(probe.Spends, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void WholeGroupKeepsSmallRowsWhenTheExactTotalIsRepresentable()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 16_777_218f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"), Wallet(currencies, "tokens"));
            var product = Offer(Cost("coins", Gold, 16_777_216), Cost("coins", Gold, 1), Cost("tokens", Gold, 1));
            var sameType = new ResourcePrice(new[] { Cost("coins", Gold, 16_777_216), Cost("coins", Gold, 1),
                Cost("coins", Gold, 1) });

            Assert.That(sameType.Cost.Single().Amount, Is.EqualTo(16_777_218f));
            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(fixture.Purchase.Buy(product).IsSuccess, Is.True);
            Assert.That(currencies.GetCurrency(Gold).Balance, Is.Zero);
        }

        [Test]
        public void PublicPriceKeepsOriginalRowsAndBuyPersistsTheExactAliasedDebit()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            try
            {
                var path = Path.Combine(directory.FullName, "save.json");
                var saves = new JsonSaveStore(path);
                saves.Set("save.gold", 16_777_218f);
                saves.Set("save.gems", 5f);
                saves.Flush();

                using var bus = new EventBus();
                using var currencies = new CurrenciesController(saves, bus);
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"), Wallet(currencies, "tokens"));
                var product = Offer(Cost("coins", Gold, 16_777_216), Cost("coins", Gems, 2), Cost("tokens", Gold, 1),
                    Cost("coins", Gold, 1), Cost("coins", Gems, 3));
                var price = (ResourcePrice)product.Price;

                Assert.That(price.Cost.Select(row => (row.Type, row.Id, row.Amount)), Is.EqualTo(new[]
                {
                    ("coins", Gold, 16_777_216f), ("coins", Gems, 2f), ("tokens", Gold, 1f),
                    ("coins", Gold, 1f), ("coins", Gems, 3f)
                }));
                Assert.That(price.Cost.Where(row => row.Id == Gold).Sum(row => (double)row.Amount), Is.EqualTo(16_777_218d));
                Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
                var result = fixture.Purchase.Buy(product);
                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);

                var reopened = new JsonSaveStore(path);
                Assert.That(reopened.Get("save.gold", -1f), Is.Zero);
                Assert.That(reopened.Get("save.gems", -1f), Is.Zero);
                var restored = new PendingRewardService(new InventoryStore(reopened), reopened).GetPendingRewards().Single();
                Assert.That(restored.Source, Is.EqualTo(result.TransactionId));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void SingleCostValidatesItsFormatOncePerOperation()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var validatedAmounts = new List<float>();
            var handler = new Handler("coins", (_, id) => PurchaseSource.Currency(currencies, id), cost =>
            {
                validatedAmounts.Add(cost.Amount);
                return true;
            });
            var fixture = CreatePurchase(saves, handler);
            var product = Offer(Cost("coins", Gold, 4));

            Assert.That(new PurchaseCostHandlers(new[] { handler }).CheckFormat(product.Price, OfferId).IsSuccess, Is.True);
            Assert.That(validatedAmounts, Is.EqualTo(new[] { 4f }));

            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(validatedAmounts, Is.EqualTo(new[] { 4f, 4f }));
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(fixture.Purchase.Buy(product).IsSuccess, Is.True);
            Assert.That(validatedAmounts, Is.EqualTo(new[] { 4f, 4f, 4f }));
            Assert.That(currencies.GetCurrency(Gold).Balance, Is.EqualTo(6f));
        }

        [Test]
        public void RegisteredCouponPaysWithResourcePriceAndRejectsAnUnsupportedPrice()
        {
            const string key = "project.coupons";
            var saves = new MemorySaveService();
            saves.Seed(key, 3);
            var fixture = CreatePurchase(saves,
                new Handler("coupon", (_, _) => PurchaseSource.Project<int>(key, (balance, amount) =>
                    (balance >= amount, balance - (int)amount))));
            var supported = Offer(Cost("coupon", "print", 2));
            var unsupported = new Product(supported.Id, supported.Rewards, new UnsupportedPrice());

            Assert.That(fixture.Purchase.Check(unsupported).Reason, Is.EqualTo(PurchaseResultReason.UnsupportedCostType));
            Assert.That(fixture.Purchase.Buy(unsupported).Reason, Is.EqualTo(PurchaseResultReason.UnsupportedCostType));
            Assert.That(fixture.Purchase.Check(supported).IsSuccess, Is.True);
            Assert.That(saves.Get<int>(key), Is.EqualTo(3));
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
            Assert.That(fixture.Pending.GetPendingRewards(), Is.Empty);

            var purchase = fixture.Purchase.Buy(supported);

            Assert.That(purchase.IsSuccess, Is.True);
            Assert.That(saves.Get<int>(key), Is.EqualTo(1));
            Assert.That(fixture.Pending.GetPendingRewards().Single().Source, Is.EqualTo(purchase.TransactionId));
        }

        [Test]
        public void ProjectAliasesCalculateTheTotalOnceAgainstTheOriginalValue()
        {
            const string key = "project.coupons";
            var saves = new MemorySaveService();
            saves.Seed(key, 10);
            var calculations = new List<(int Balance, float Amount)>();
            (bool, int) SpendCoupons(int balance, float amount)
            {
                calculations.Add((balance, amount));
                return (balance >= amount, balance - (int)amount);
            }

            var fixture = CreatePurchase(saves,
                new Handler("coupon", (_, _) => PurchaseSource.Project<int>(key, SpendCoupons)),
                new Handler("voucher", (_, _) => PurchaseSource.Project<int>(key, SpendCoupons)));
            var tooExpensive = Offer(Cost("coupon", "print", 6), Cost("voucher", "email", 6));
            Assert.That(fixture.Purchase.Check(tooExpensive).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(fixture.Purchase.Buy(tooExpensive).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(saves.Get<int>(key), Is.EqualTo(10));
            Assert.That(saves.Writes, Is.Empty);

            var accepted = fixture.Purchase.Buy(Offer(Cost("coupon", "print", 4), Cost("voucher", "email", 5)));

            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(saves.Get<int>(key), Is.EqualTo(1));
            Assert.That(calculations, Is.EqualTo(new[] { (10, 12f), (10, 12f), (10, 9f) }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProjectAliasesWithIncompatibleRulesOrDefaultsAreRejectedInEitherOrder(bool differentDefault)
        {
            const string key = "project.coupons";
            var saves = new MemorySaveService();
            static (bool, int) Spend(int balance, float amount) => (balance >= amount, balance - (int)amount);
            static (bool, int) SpendTwice(int balance, float amount) => Spend(balance, 2 * amount);
            var first = PurchaseSource.Project<int>(key, Spend, 5);
            var second = differentDefault
                ? PurchaseSource.Project<int>(key, Spend, 10)
                : PurchaseSource.Project<int>(key, SpendTwice, 5);
            var fixture = CreatePurchase(saves, new Handler("first", (_, _) => first), new Handler("second", (_, _) => second));
            var a = Cost("first", "print", 1);
            var b = Cost("second", "email", 1);

            foreach (var offer in new[] { Offer(a, b), Offer(b, a) })
            {
                Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Check(offer));
                Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(offer));
            }

            Assert.That(saves.Exists(key), Is.False);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(fixture.Pending.GetPendingRewards(), Is.Empty);
        }

        [Test]
        public void InventoryFromAnotherSaveCannotBeConsumedDuringCheck()
        {
            var purchaseSaves = new MemorySaveService();
            var otherSaves = new MemorySaveService();
            var otherInventory = new InventoryStore(otherSaves);
            var item = new Pass(5);
            otherInventory.Set(item);
            var fixture = CreatePurchase(purchaseSaves,
                new Handler("pass", (_, id) => PurchaseSource.Item<Pass>(otherInventory, id)));

            Assert.Throws<ArgumentException>(() => fixture.Purchase.Check(Offer(Cost("pass", item.Id, 1))));
            Assert.That(otherInventory.Items[item.Id], Is.SameAs(item));
            Assert.That(item.Amount, Is.EqualTo(5));
            Assert.That(otherSaves.Writes, Has.Count.EqualTo(1));
            Assert.That(purchaseSaves.Writes, Is.Empty);
        }

        [Test]
        public void DirectWalletMutationDuringPreparationCannotEscapeTheRollback()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            saves.Seed("save.gems", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency(Gold);
            var gems = currencies.GetCurrency(Gems);
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"),
                new Handler("direct", (_, _) => PurchaseSource.Project<int>("project.direct", (balance, amount) =>
                    (gems.TrySpend(amount), balance))));

            var product = Offer(Cost("coins", Gold, 2), Cost("direct", Gems, 1));
            Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Check(product));
            Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(product));
            Assert.That(gold.Balance, Is.EqualTo(10f));
            Assert.That(gems.Balance, Is.EqualTo(10f));
            Assert.That(observed, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(gems.TrySpend(1), Is.True);
            Assert.That(saves.Get<float>("save.gems"), Is.EqualTo(9f));
            Assert.That(observed, Is.EqualTo(new[] { 9f }));
        }

        [Test]
        public void CustomResourceKeysCannotReplaceTheInventoryDuringPurchase()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var item = new Pass(5);
            inventory.Set(item);
            var fixture = CreatePurchase(saves, new Handler("custom", (_, _) =>
                PurchaseSource.Project<int>("save.inventory", (balance, _) => (true, balance))));

            Assert.Throws<ArgumentException>(() => fixture.Purchase.Check(Offer(Cost("custom", "item", 1))));
            Assert.Throws<ArgumentException>(() => fixture.Purchase.Buy(Offer(Cost("custom", "item", 1))));
            Assert.That(inventory.Items[item.Id], Is.SameAs(item));
            Assert.That(saves.Writes, Has.Count.EqualTo(1));
        }

        [Test]
        public void MixedCostGroupCannotLoseAFractionalRowInEitherOrder()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 16_777_216f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var probe = new PurchaseWalletProbe(currencies);
            var fixture = CreatePurchase(saves, Wallet(probe, "coins"), Wallet(probe, "tokens"));
            var whole = Cost("coins", Gold, 16_777_216);
            var fraction = Cost("tokens", Gold, 0.5f);

            foreach (var offer in new[] { Offer(whole, fraction), Offer(fraction, whole) })
            {
                Assert.That(fixture.Purchase.Check(offer).Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
                Assert.That(fixture.Purchase.Buy(offer).Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
            }

            Assert.That(probe.Checks, Is.Empty);
            Assert.That(probe.Spends, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(currencies.GetCurrency(Gold).Balance, Is.EqualTo(16_777_216f));

            var fractionalPrice = new ResourcePrice(new[] { Cost("coins", Gold, 0.1f), Cost("coins", Gold, 0.2f) });
            Assert.That(new PurchaseCostHandlers(new[] { Wallet(currencies, "coins") })
                .CheckFormat(fractionalPrice, OfferId).IsSuccess, Is.True);
            Assert.That(fractionalPrice.Cost.Single().Amount, Is.EqualTo(0.3f));
        }

        [Test]
        public void TwoControllersCannotCacheACancelledSpendDuringCheckOrBuy()
        {
            foreach (var buy in new[] { false, true })
            {
                var saves = new MemorySaveService();
                saves.Seed("save.gold", 10f);
                using var bus = new EventBus();
                using var first = new CurrenciesController(saves, bus);
                using var second = new CurrenciesController(saves, bus);
                var fixture = CreatePurchase(saves, Wallet(first, "coins"), Wallet(second, "tokens"));
                var product = Offer(Cost("coins", Gold, 6), Cost("tokens", Gold, 6));

                if (buy)
                    Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(product));
                else
                    Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Check(product));

                Assert.That(first.GetCurrency(Gold).Balance, Is.EqualTo(10f));
                Assert.That(second.GetCurrency(Gold).Balance, Is.EqualTo(10f));
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
                Assert.That(saves.Writes, Is.Empty);
            }
        }

        [Test]
        public void PurchaseRejectsAStandardRewardOwnerUsingAnotherSave()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            var foreign = new MemorySaveService();
            var inventory = new InventoryStore(foreign);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var product = Offer(Cost("coins", Gold, 6));

            foreach (var pending in new[]
                     {
                         new PendingRewardService(inventory, saves),
                         new PendingRewardService(inventory, foreign)
                     })
            {
                var purchases = ForRewards(saves, pending, currencies);
                Assert.Throws<ArgumentException>(() => purchases.Check(product));
                Assert.Throws<ArgumentException>(() => purchases.Buy(product));
            }

            Assert.That(currencies.GetCurrency(Gold).Balance, Is.EqualTo(10f));
            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(foreign.Writes, Is.Empty);
        }

        [Test]
        public void RefusingTheSecondRewardRollsBackTheFirstRewardAndThePrice()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var pending = new PendingRewardService(new InventoryStore(saves), saves);
            var pendingWithRefusal = new RefusingPendingRewards(pending);
            var purchases = ForRewards(saves, pendingWithRefusal, currencies);
            var product = new Product(OfferId, new[] { Cost("reward", "gift", 2), Cost("reward", "second", 1) },
                new ResourcePrice(new[] { Cost("coins", Gold, 6) }));

            var result = purchases.Buy(product);

            Assert.That((result.Reason, result.ResourceId), Is.EqualTo((PurchaseResultReason.UnsupportedReward, "second")));
            Assert.That(result.TransactionId, Is.Null);
            Assert.That(pendingWithRefusal.CountBeforeRefusal, Is.EqualTo(1));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(currencies.GetCurrency(Gold).Balance, Is.EqualTo(10f));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LateStageFailureRollsBackPreviouslyStagedWalletProjectAndReward(bool throws)
        {
            const string projectKey = "project.coupons";
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            saves.Seed("save.gems", 10f);
            saves.Seed(projectKey, 3);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var gold = currencies.GetCurrency(Gold);
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
            var pending = new PendingRewardService(new InventoryStore(saves), saves);
            var stageCalls = 0;
            var accepted = false;
            var published = false;
            var failing = new PurchaseWalletProbe(currencies)
            {
                StageSpend = (id, _, transaction) => transaction.TryStage(id, () =>
                {
                    stageCalls++;
                    Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(4f));
                    Assert.That(saves.Get<int>(projectKey), Is.EqualTo(2));
                    Assert.That(pending.GetPendingRewards().Count, Is.EqualTo(1));
                    Assert.That(gold.Balance, Is.EqualTo(10f));
                    if (throws)
                        throw new InvalidOperationException("late stage failed");

                    return false;
                }, () => accepted = true, _ => published = true)
            };
            var rewards = new RewardService(new List<IRewardHandler> { new Handler("reward", null) }, pending, saves);
            var handlers = new[] { Wallet(currencies, "coins"), Wallet(failing, "gems"),
                new Handler("coupon", (_, _) => PurchaseSource.Project<int>(projectKey, (balance, amount) =>
                    (balance >= amount, balance - (int)amount))) };
            var purchase = new PurchaseService(new PurchaseCostHandlers(handlers), rewards, pending, saves);
            var product = Offer(Cost("coins", Gold, 6), Cost("gems", Gems, 4), Cost("coupon", "print", 1));

            Assert.That(purchase.Check(product).IsSuccess, Is.True);
            Assert.That(failing.Spends, Is.Empty);
            Assert.That(stageCalls, Is.Zero);
            if (throws)
                Assert.That(Assert.Throws<InvalidOperationException>(() => purchase.Buy(product)).Message, Is.EqualTo("late stage failed"));
            else
            {
                var result = purchase.Buy(product);
                Assert.That(result.Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
                Assert.That(result.TransactionId, Is.Null);
            }

            Assert.That(stageCalls, Is.EqualTo(1));
            Assert.That(accepted, Is.False);
            Assert.That(published, Is.False);
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(saves.Get<int>(projectKey), Is.EqualTo(3));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(observed, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
        }

        [Test]
        public void ThrowingLoggerCannotInterruptConfirmedDeliveryOrFlush()
        {
            var loggerField = typeof(CustomLogger).GetField("_service", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(loggerField, Is.Not.Null);
            var previousLogger = loggerField.GetValue(null);
            var failingLogger = new FailingLogger();
            try
            {
                CustomLogger.SetService(failingLogger);
                var saves = new MemorySaveService { BeforeFlush = _ => throw new IOException("test flush failure") };
                saves.Seed("save.gold", 10f);
                using var bus = new EventBus();
                using var currencies = new CurrenciesController(saves, bus);
                using var failingObserver = bus.Subscribe<CurrencyBalanceChanged>(_ =>
                    throw new InvalidOperationException("test delivery failure"));
                var observed = new List<float>();
                using var observer = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));

                var result = fixture.Purchase.Buy(Offer(Cost("coins", Gold, 4)));

                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);
                Assert.That(fixture.Pending.GetPendingRewards().Single().Source, Is.EqualTo(result.TransactionId));
                Assert.That(failingLogger.Exceptions.Select(error => error.Message),
                    Is.EqualTo(new[] { "test delivery failure" }));
                Assert.That(failingLogger.Errors, Has.Count.EqualTo(1));
                Assert.That(failingLogger.Errors[0], Does.Contain("test flush failure"));
                Assert.That(observed, Is.EqualTo(new[] { 6f }));
                Assert.That(saves.FlushCount, Is.EqualTo(1));

                saves.BeforeFlush = null;
                saves.Flush();
                Assert.That(saves.FlushCount, Is.EqualTo(2));
                Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(6f));
            }
            finally
            {
                loggerField.SetValue(null, previousLogger);
            }
        }

        private static PurchaseService ForRewards(ISaveService saves, IPendingRewardService pending,
            CurrenciesController currencies)
        {
            var rewards = new RewardService(new List<IRewardHandler> { new Handler("reward", null) }, pending, saves);
            return new PurchaseService(new PurchaseCostHandlers(new[] { Wallet(currencies, "coins") }), rewards, pending, saves);
        }

        private static (PurchaseService Purchase, PendingRewardService Pending) CreatePurchase(ISaveService saves,
            params Handler[] handlers)
        {
            var pending = new PendingRewardService(new InventoryStore(saves), saves);
            var rewards = new RewardService(new List<IRewardHandler> { new Handler("reward", null) }, pending, saves);
            return (new PurchaseService(new PurchaseCostHandlers(handlers), rewards, pending, saves), pending);
        }

        private static Handler Wallet(ICurrenciesController currencies, string type) => new(type,
            (_, id) => PurchaseSource.Currency(currencies, id));

        private static Product Offer(params IResourceModel[] costs) =>
            new(OfferId, new[] { Cost("reward", "gift", 2) }, new ResourcePrice(costs));

        private static ResourceModel Cost(string type, string id, float amount) => new(type, id, amount);

        private sealed class UnsupportedPrice : IPrice { }

        private sealed class Handler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly Func<string, string, PurchaseSource> _resolve;
            private readonly Func<IResourceModel, bool> _validateCost;
            public IEnumerable<string> SupportedTypes { get; }

            public Handler(string type, Func<string, string, PurchaseSource> resolve, Func<IResourceModel, bool> validateCost = null)
            {
                SupportedTypes = new[] { type };
                _resolve = resolve;
                _validateCost = validateCost;
            }

            public bool IsValidCost(IResourceModel cost) => _validateCost?.Invoke(cost) ?? true;

            public PurchaseSource Resolve(string type, string id) => _resolve(type, id);

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                RewardAvailability.Available;

            public bool TryApplyReward(IResourceModel reward) => true;
        }

        private sealed class RefusingPendingRewards : IPendingRewardService
        {
            private readonly IPendingRewardService _pending;
            public int CountBeforeRefusal { get; private set; }

            public RefusingPendingRewards(IPendingRewardService pending) => _pending = pending;

            public bool Uses(ISaveService saves) => _pending.Uses(saves);

            public string Add(IResourceModel reward, string source = null)
            {
                if (reward.Id != "second")
                    return _pending.Add(reward, source);

                CountBeforeRefusal = _pending.GetPendingRewards().Count;
                return null;
            }

            public bool Contains(string resourceId) => _pending.Contains(resourceId);

            public bool TryGet(string id, out PendingReward entry) => _pending.TryGet(id, out entry);

            public IReadOnlyList<PendingReward> GetPendingRewards() => _pending.GetPendingRewards();

            public bool Remove(string id) => _pending.Remove(id);
        }

        private sealed class FailingLogger : ILoggerService
        {
            public List<string> Errors { get; } = new();
            public List<Exception> Exceptions { get; } = new();

            public void Log(string message, object sender = null) { }

            public void LogWarning(string message, object sender = null) { }

            public void LogError(string message, object sender = null)
            {
                Errors.Add(message);
                throw new InvalidOperationException("test logger failure");
            }

            public void LogException(Exception exception)
            {
                Exceptions.Add(exception);
                throw new InvalidOperationException("test logger failure");
            }
        }

        private sealed class Pass : Core.Inventory.ConsumableInventoryItem
        {
            public override string Type => "pass";
            public Pass(int amount, string id = "pass") : base(id, amount) { }
        }
    }

    internal sealed class PurchaseWalletProbe : ICurrenciesController
    {
        private readonly ICurrenciesController _wallets;
        public List<(string Id, float Amount)> Checks { get; } = new();
        public List<(string Id, float Amount)> Spends { get; } = new();
        public Func<string, float, ISaveTransaction, bool> StageSpend { get; set; }

        public PurchaseWalletProbe(ICurrenciesController wallets) => _wallets = wallets;

        public bool Uses(ISaveService saves) => _wallets.Uses(saves);
        public ICurrency GetCurrency(string id) => _wallets.GetCurrency(id);
        public bool TryAddCurrency(string id, float amount) => _wallets.TryAddCurrency(id, amount);
        public void RemoveCurrency(string id, float amount) => _wallets.RemoveCurrency(id, amount);

        public bool IsEnough(string id, float amount)
        {
            Checks.Add((id, amount));
            return _wallets.IsEnough(id, amount);
        }

        public bool TrySpend(string id, float amount, ISaveTransaction transaction)
        {
            Spends.Add((id, amount));
            return StageSpend == null ? _wallets.TrySpend(id, amount, transaction) : StageSpend(id, amount, transaction);
        }
    }
}
