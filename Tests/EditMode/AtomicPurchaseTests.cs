using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Core.Currencies;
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
using UniRx;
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
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var currencies = new CurrenciesController(saves);
            var gold = currencies.GetCurrency(Gold);
            var observed = new List<float>();
            using var subscription = gold.ValueRx.Subscribe(observed.Add);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"), Wallet(currencies, "tokens"));
            var product = Offer(Cost("coins", Gold, 6), Cost("tokens", Gold, 6));

            Assert.That(fixture.Purchase.Check(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(fixture.Purchase.Buy(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(gold.ValueRx.Value, Is.EqualTo(10f));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
            Assert.That(observed, Is.EqualTo(new[] { 10f }));
            Assert.That(fixture.Pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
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

                using var currencies = new CurrenciesController(saves);
                var gold = currencies.GetCurrency(Gold);
                var observed = new List<float>();
                using var subscription = gold.ValueRx.Subscribe(observed.Add);
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"),
                    new Handler("refuse", (_, _) => false),
                    new Handler("fail", (_, _) => throw new InvalidOperationException("second owner failed")));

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
                Assert.That(gold.ValueRx.Value, Is.EqualTo(10f));
                Assert.That(observed, Is.EqualTo(new[] { 10f }));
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
                new Handler("pass", (cost, reservation) => reservation.TryConsume(inventory, cost.Id, (int)cost.Amount)),
                new Handler("refuse", (_, _) => false));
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
            saves.Seed("save.gold", 10f);
            saves.Seed("save.gems", 10f);
            using var currencies = new CurrenciesController(saves);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"), Wallet(currencies, "tokens"));
            var product = Offer(Cost("coins", Gold, 2), Cost("coins", Gems, 3), Cost("tokens", Gold, 4));
            var gold = currencies.GetCurrency(Gold);
            var gems = currencies.GetCurrency(Gems);
            var snapshots = new List<(float Gold, float Gems, float SavedGold, float SavedGems, string Source)>();
            var nested = new List<PurchaseResultReason>();

            void Record()
            {
                snapshots.Add((gold.ValueRx.Value, gems.ValueRx.Value,
                    saves.Get<float>("save.gold"), saves.Get<float>("save.gems"),
                    fixture.Pending.GetPendingRewards().SingleOrDefault()?.Source));
            }

            using var goldSubscription = gold.ValueRx.Subscribe(value =>
            {
                if (value == 10f)
                    return;
                Record();
                nested.Add(fixture.Purchase.Check(product).Reason);
                nested.Add(fixture.Purchase.Buy(product).Reason);
            });
            using var gemsSubscription = gems.ValueRx.Subscribe(value =>
            {
                if (value != 10f)
                    Record();
            });

            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(snapshots, Is.Empty);
            var result = fixture.Purchase.Buy(product);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.TransactionId, Is.Not.Empty);
            Assert.That(snapshots, Is.EqualTo(new[]
            {
                (4f, 7f, 4f, 7f, result.TransactionId),
                (4f, 7f, 4f, 7f, result.TransactionId)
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

                using var currencies = new CurrenciesController(saves);
                using var failingObserver = currencies.GetCurrency(Gold).ValueRx.Subscribe(value =>
                {
                    if (value != 10f)
                        throw new InvalidOperationException("test observer failed");
                });
                var goldObserved = new List<float>();
                using var goldObserver = currencies.GetCurrency(Gold).ValueRx.Subscribe(goldObserved.Add);
                var observed = new List<float>();
                using var gemsObserver = currencies.GetCurrency(Gems).ValueRx.Subscribe(observed.Add);
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));
                var temporaryPath = Directory.CreateDirectory(path + ".tmp");
                LogAssert.Expect(LogType.Error, new Regex("accepted but a notification failed"));
                LogAssert.Expect(LogType.Error, new Regex("is pending save"));
                var result = fixture.Purchase.Buy(Offer(Cost("coins", Gold, 4), Cost("coins", Gems, 3)));

                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);
                Assert.That(goldObserved, Is.EqualTo(new[] { 10f, 6f }));
                Assert.That(observed, Is.EqualTo(new[] { 10f, 7f }));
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
                Assert.That(goldObserved, Is.EqualTo(new[] { 10f, 6f }));
                Assert.That(observed, Is.EqualTo(new[] { 10f, 7f }));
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
            using var currencies = new CurrenciesController(saves);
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
        public void InvalidWholeGroupIsRejectedBeforeCurrencyReservation()
        {
            var saves = new MemorySaveService();
            var calls = 0;
            var fixture = CreatePurchase(saves, new Handler("coins", (_, _) => { calls++; return true; }));
            var product = Offer(Cost("coins", Gold, 16_777_216), Cost("coins", Gold, 1));

            var check = fixture.Purchase.Check(product);
            var buy = fixture.Purchase.Buy(product);

            Assert.That((check.Reason, check.ResourceId), Is.EqualTo((PurchaseResultReason.InvalidCost, Gold)));
            Assert.That((buy.Reason, buy.ResourceId), Is.EqualTo((PurchaseResultReason.InvalidCost, Gold)));
            Assert.That(calls, Is.Zero);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void WholeGroupKeepsSmallRowsWhenTheExactTotalIsRepresentable()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 16_777_218f);
            using var currencies = new CurrenciesController(saves);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));
            var product = Offer(Cost("coins", Gold, 16_777_216), Cost("coins", Gold, 1), Cost("coins", Gold, 1));

            Assert.That(((ResourcePrice)product.Price).Cost.Single().Amount, Is.EqualTo(16_777_218f));
            Assert.That(fixture.Purchase.Check(product).IsSuccess, Is.True);
            Assert.That(fixture.Purchase.Buy(product).IsSuccess, Is.True);
            Assert.That(currencies.GetCurrency(Gold).ValueRx.Value, Is.Zero);
        }

        [Test]
        public void CustomOwnerSharesItsPreparedBalanceAndCannotReuseTheReservation()
        {
            const string key = "project.coupons";
            var saves = new MemorySaveService();
            saves.Seed(key, 10);
            PurchaseReservation captured = null;
            bool ReserveCoupons(IResourceModel cost, PurchaseReservation reservation)
            {
                captured = reservation;
                var balance = reservation.Get<int>(key);
                if (balance < cost.Amount)
                    return false;

                reservation.Set(key, balance - (int)cost.Amount);
                return true;
            }

            var fixture = CreatePurchase(saves, new Handler("coupon", ReserveCoupons), new Handler("voucher", ReserveCoupons));
            var tooExpensive = Offer(Cost("coupon", "print", 6), Cost("voucher", "email", 6));
            Assert.That(fixture.Purchase.Check(tooExpensive).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(fixture.Purchase.Buy(tooExpensive).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(saves.Get<int>(key), Is.EqualTo(10));
            Assert.That(saves.Writes, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => captured.Set(key, 0));
            Assert.Throws<InvalidOperationException>(() => captured.Get<int>(key));

            var accepted = fixture.Purchase.Buy(Offer(Cost("coupon", "print", 4), Cost("voucher", "email", 5)));

            Assert.That(accepted.IsSuccess, Is.True);
            Assert.That(saves.Get<int>(key), Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => captured.Set(key, 0));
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
                new Handler("pass", (cost, reservation) => reservation.TryConsume(otherInventory, cost.Id, (int)cost.Amount)));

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
            using var currencies = new CurrenciesController(saves);
            var gold = currencies.GetCurrency(Gold);
            var gems = currencies.GetCurrency(Gems);
            var observed = new List<float>();
            using var subscription = gems.ValueRx.Subscribe(observed.Add);
            var fixture = CreatePurchase(saves, Wallet(currencies, "coins"),
                new Handler("direct", (_, _) => gems.TrySpend(1)));

            var product = Offer(Cost("coins", Gold, 2), Cost("direct", Gems, 1));
            Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(product));
            Assert.That(gold.ValueRx.Value, Is.EqualTo(10f));
            Assert.That(gems.ValueRx.Value, Is.EqualTo(10f));
            Assert.That(observed, Is.EqualTo(new[] { 10f }));
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(gems.TrySpend(1), Is.True);
            Assert.That(saves.Get<float>("save.gems"), Is.EqualTo(9f));
            Assert.That(observed, Is.EqualTo(new[] { 10f, 9f }));
        }

        [Test]
        public void CustomResourceKeysCannotReplaceTheInventoryDuringPurchase()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var item = new Pass(5);
            inventory.Set(item);
            var fixture = CreatePurchase(saves, new Handler("custom", (_, reservation) =>
            {
                Assert.Throws<ArgumentException>(() => reservation.Get<int>("save.inventory"));
                reservation.Set("save.inventory", 0);
                return true;
            }));

            Assert.Throws<ArgumentException>(() => fixture.Purchase.Buy(Offer(Cost("custom", "item", 1))));
            Assert.That(inventory.Items[item.Id], Is.SameAs(item));
            Assert.That(saves.Writes, Has.Count.EqualTo(1));
        }

        [Test]
        public void MixedCostGroupCannotLoseAFractionalRowInEitherOrder()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 16_777_216f);
            using var currencies = new CurrenciesController(saves);
            var reserveCalls = 0;
            var fixture = CreatePurchase(saves, new Handler("coins", (cost, reservation) =>
            {
                reserveCalls++;
                return currencies.TryReserveSpend(cost.Id, cost.Amount, reservation.Currencies);
            }));
            var whole = Cost("coins", Gold, 16_777_216);
            var fraction = Cost("coins", Gold, 0.5f);

            foreach (var offer in new[] { Offer(whole, fraction), Offer(fraction, whole) })
            {
                Assert.That(fixture.Purchase.Check(offer).Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
                Assert.That(fixture.Purchase.Buy(offer).Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
            }

            Assert.That(reserveCalls, Is.Zero);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(currencies.GetCurrency(Gold).ValueRx.Value, Is.EqualTo(16_777_216f));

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
                using var first = new CurrenciesController(saves);
                using var second = new CurrenciesController(saves);
                var fixture = CreatePurchase(saves, Wallet(first, "coins"), Wallet(second, "tokens"));
                var product = Offer(Cost("coins", Gold, 6), Cost("tokens", Gold, 6));

                if (buy)
                    Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Buy(product));
                else
                    Assert.Throws<InvalidOperationException>(() => fixture.Purchase.Check(product));

                Assert.That(first.GetCurrency(Gold).ValueRx.Value, Is.EqualTo(10f));
                Assert.That(second.GetCurrency(Gold).ValueRx.Value, Is.EqualTo(10f));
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
            using var currencies = new CurrenciesController(saves);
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

            Assert.That(currencies.GetCurrency(Gold).ValueRx.Value, Is.EqualTo(10f));
            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(foreign.Writes, Is.Empty);
        }

        [Test]
        public void RefusingTheSecondRewardRollsBackTheFirstRewardAndThePrice()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.gold", 10f);
            using var currencies = new CurrenciesController(saves);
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
            Assert.That(currencies.GetCurrency(Gold).ValueRx.Value, Is.EqualTo(10f));
            Assert.That(saves.Get<float>("save.gold"), Is.EqualTo(10f));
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
                using var currencies = new CurrenciesController(saves);
                var gold = currencies.GetCurrency(Gold);
                using var failingObserver = gold.ValueRx.Subscribe(value =>
                {
                    if (value != 10f)
                        throw new InvalidOperationException("test delivery failure");
                });
                var observed = new List<float>();
                using var observer = gold.ValueRx.Subscribe(observed.Add);
                var fixture = CreatePurchase(saves, Wallet(currencies, "coins"));

                var result = fixture.Purchase.Buy(Offer(Cost("coins", Gold, 4)));

                Assert.That(result.IsSuccess, Is.True);
                Assert.That(result.TransactionId, Is.Not.Empty);
                Assert.That(fixture.Pending.GetPendingRewards().Single().Source, Is.EqualTo(result.TransactionId));
                Assert.That(failingLogger.Errors.Count, Is.EqualTo(2));
                Assert.That(observed, Is.EqualTo(new[] { 10f, 6f }));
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

        private static Handler Wallet(CurrenciesController currencies, string type) => new(type,
            (cost, reservation) => currencies.TryReserveSpend(cost.Id, cost.Amount, reservation.Currencies));

        private static Product Offer(params IResourceModel[] costs) =>
            new(OfferId, new[] { Cost("reward", "gift", 2) }, new ResourcePrice(costs));

        private static ResourceModel Cost(string type, string id, float amount) => new(type, id, amount);

        private sealed class Handler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly Func<IResourceModel, PurchaseReservation, bool> _reserve;
            public IEnumerable<string> SupportedTypes { get; }

            public Handler(string type, Func<IResourceModel, PurchaseReservation, bool> reserve)
            {
                SupportedTypes = new[] { type };
                _reserve = reserve;
            }

            public bool IsValidCost(IResourceModel cost) => true;

            public bool TryReserve(IResourceModel cost, PurchaseReservation reservation) => _reserve(cost, reservation);

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                RewardAvailability.Available;

            public bool TryApplyReward(IResourceModel reward) => true;
        }

        private sealed class RefusingPendingRewards : IPendingRewardService
        {
            private readonly IPendingRewardService _pending;
            public int CountBeforeRefusal { get; private set; }

            public RefusingPendingRewards(IPendingRewardService pending) => _pending = pending;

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

            public void Log(string message, object sender = null) { }

            public void LogWarning(string message, object sender = null) { }

            public void LogError(string message, object sender = null)
            {
                Errors.Add(message);
                throw new InvalidOperationException("test logger failure");
            }

            public void LogException(Exception exception) => throw new InvalidOperationException("test logger failure");
        }

        private sealed class Pass : Core.Inventory.ConsumableInventoryItem
        {
            public override string Type => "pass";
            public Pass(int amount) : base("pass", amount) { }
        }
    }
}
