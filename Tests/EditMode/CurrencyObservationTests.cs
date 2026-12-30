using System;
using System.Collections.Generic;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.Events;
using Core.ResourceLoader;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class CurrencyObservationTests
    {
        [Test]
        public void CurrencyModelRejectsInvalidAmountsWithoutChangingTheBalance()
        {
            using var bus = new EventBus();
            ICurrency currency = new Currency("wood", bus, 3f);
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

            foreach (var amount in new[] { -2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                currency.Remove(amount);
                Assert.That(currency.TryAdd(amount), Is.False);
                Assert.That(currency.IsEnough(amount), Is.False);
                Assert.That(currency.TrySpend(amount), Is.False);
            }

            Assert.That(currency.Balance, Is.EqualTo(3f));
            Assert.That(observed, Is.Empty);
        }

        [Test]
        public void CurrencyModelAcceptsPositiveAndZeroAmountsAndPublishesOnlyChanges()
        {
            using var bus = new EventBus();
            ICurrency currency = new Currency("wood", bus, 3f);
            var observed = new List<CurrencyBalanceChanged>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(observed.Add);

            Assert.That(currency.Balance, Is.EqualTo(3f));
            Assert.That(observed, Is.Empty);
            Assert.That(currency.TryAdd(2f), Is.True);
            Assert.That(currency.TryAdd(0f), Is.True);

            Assert.That(currency.Balance, Is.EqualTo(5f));
            Assert.That(observed, Has.Count.EqualTo(1));
            Assert.That(currency.OwnerId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(observed[0].OwnerId, Is.EqualTo(currency.OwnerId));
            Assert.That(observed[0].CurrencyId, Is.EqualTo("wood"));
            Assert.That(observed[0].Balance, Is.EqualTo(5f));
        }

        [Test]
        public void ControllerLeavesSaveAndSubscribersUntouchedForInvalidZeroAndUnrepresentableChanges()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", float.MaxValue);
            storage.Seed("save.gold", 1f);
            using var bus = new EventBus();
            using var controller = new CurrenciesController(storage, bus);
            ICurrenciesController currencies = controller;
            var wood = currencies.GetCurrency("wood");
            var gold = currencies.GetCurrency("gold");
            var observed = new List<CurrencyBalanceChanged>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(observed.Add);

            foreach (var amount in new[] { -2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.That(currencies.TryAddCurrency("wood", amount), Is.False);
                currencies.RemoveCurrency("wood", amount);
                Assert.That(currencies.IsEnough("wood", amount), Is.False);
            }

            Assert.That(currencies.TryAddCurrency("wood", float.MaxValue), Is.False);
            Assert.That(wood.TryAdd(float.MaxValue), Is.False);
            Assert.That(wood.TryAdd(1f), Is.False);
            Assert.That(currencies.IsEnough("wood", 1f), Is.False);
            Assert.That(wood.TrySpend(1f), Is.False);
            currencies.RemoveCurrency("wood", 1f);

            Assert.That(gold.TryAdd(float.MaxValue), Is.False);
            Assert.That(gold.TryAdd(1L << 54), Is.False);

            Assert.That(currencies.TryAddCurrency("wood", 0f), Is.True);
            currencies.RemoveCurrency("wood", 0f);
            Assert.That(currencies.IsEnough("wood", 0f), Is.True);
            Assert.That(wood.TryAdd(0f), Is.True);
            Assert.That(wood.TrySpend(0f), Is.True);

            Assert.That(wood.Balance, Is.EqualTo(float.MaxValue));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(float.MaxValue));
            Assert.That(gold.Balance, Is.EqualTo(1f));
            Assert.That(storage.Get<float>("save.gold"), Is.EqualTo(1f));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.Empty);
        }

        [Test]
        public void IntegerChangesRequireAnExactDifferenceAtLargeBalances()
        {
            const float initial = 32_000_000f;
            var storage = new MemorySaveService();
            storage.Seed("save.wood", initial);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

            Assert.That(currencies.TryAddCurrency("wood", 3f), Is.False);
            currencies.RemoveCurrency("wood", 3f);
            Assert.That(wood.TryAdd(3f), Is.False);
            Assert.That(currencies.IsEnough("wood", 3f), Is.False);
            Assert.That(wood.TrySpend(3f), Is.False);

            Assert.That(wood.Balance, Is.EqualTo(initial));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(initial));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.Empty);

            Assert.That(wood.TryAdd(4f), Is.True);
            Assert.That(wood.Balance, Is.EqualTo(initial + 4f));
            Assert.That(currencies.IsEnough("wood", 4f), Is.True);
            Assert.That(wood.TrySpend(4f), Is.True);

            Assert.That(wood.Balance, Is.EqualTo(initial));
            Assert.That(storage.Writes,
                Is.EqualTo(new[] { ("save.wood", (object)(initial + 4f)), ("save.wood", (object)initial) }));
            Assert.That(observed, Is.EqualTo(new[] { initial + 4f, initial }));
        }

        [Test]
        public void FractionalChangesUseToleranceRelativeToTheRequestedAmount()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

            foreach (var amount in new[] { 0.01f, 0.000001f })
            {
                Assert.That(currencies.TryAddCurrency("wood", amount), Is.False);
                currencies.RemoveCurrency("wood", amount);
                Assert.That(wood.TryAdd(amount), Is.False);
                Assert.That(currencies.IsEnough("wood", amount), Is.False);
                Assert.That(wood.TrySpend(amount), Is.False);
            }

            Assert.That(wood.Balance, Is.EqualTo(10f));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.Empty);

            Assert.That(currencies.IsEnough("wood", 0.1f), Is.True);
            Assert.That(wood.TrySpend(0.1f), Is.True);
            Assert.That(wood.Balance, Is.EqualTo(9.9f));
            Assert.That(wood.TryAdd(0.1f), Is.True);

            Assert.That(wood.Balance, Is.EqualTo(10f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)9.9f), ("save.wood", (object)10f) }));
            Assert.That(observed, Is.EqualTo(new[] { 9.9f, 10f }));
        }

        [Test]
        public void FullSpendAndClampedRemoveStageOnlyTheActualBalanceChanges()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 3f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

            Assert.That(currencies.IsEnough("wood", 4f), Is.False);
            Assert.That(wood.TrySpend(4f), Is.False);
            Assert.That(storage.Writes, Is.Empty);

            Assert.That(currencies.IsEnough("wood", 2f), Is.True);
            Assert.That(wood.TrySpend(2f), Is.True);
            Assert.That(wood.Balance, Is.EqualTo(1f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)1f) }));

            currencies.RemoveCurrency("wood", 2f);
            currencies.RemoveCurrency("wood", 2f);

            Assert.That(wood.Balance, Is.Zero);
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)1f), ("save.wood", (object)0f) }));
            Assert.That(observed, Is.EqualTo(new[] { 1f, 0f }));
        }

        [Test]
        public void InvalidSavedBalancesStayUntouchedUntilAChangeSucceeds()
        {
            foreach (var legacy in new[] { -2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var storage = new MemorySaveService();
                storage.Seed("save.wood", legacy);
                using var bus = new EventBus();
                using var currencies = new CurrenciesController(storage, bus);
                var wood = currencies.GetCurrency("wood");
                var observed = new List<float>();
                using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change => observed.Add(change.Balance));

                Assert.That(wood.Balance, Is.Zero);
                Assert.That(wood.TrySpend(1f), Is.False);
                Assert.That(wood.TrySpend(0f), Is.True);
                Assert.That(wood.TryAdd(0f), Is.True);
                currencies.RemoveCurrency("wood", 1f);

                Assert.That(storage.Get<float>("save.wood").Equals(legacy), Is.True);
                Assert.That(storage.Writes, Is.Empty);
                Assert.That(observed, Is.Empty);

                Assert.That(wood.TryAdd(2f), Is.True);
                Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)2f) }));
                Assert.That(observed, Is.EqualTo(new[] { 2f }));
            }
        }

        [Test]
        public void SubscriberReadsCurrentBalanceAndReceivesOnlyFutureChangesUntilDisposed()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 3f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<(float Published, float Current, float Staged)>();

            Assert.That(wood.Balance, Is.EqualTo(3f));
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
                observed.Add((change.Balance, wood.Balance, storage.Get<float>("save.wood"))));
            Assert.That(observed, Is.Empty);
            Assert.That(currencies.TryAddCurrency("wood", 0f), Is.True);
            Assert.That(currencies.TryAddCurrency("wood", 2f), Is.True);
            subscription.Dispose();
            currencies.RemoveCurrency("wood", 1f);

            Assert.That(observed, Is.EqualTo(new[] { (5f, 5f, 5f) }));
            Assert.That(wood.Balance, Is.EqualTo(4f));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(4f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)5f), ("save.wood", (object)4f) }));
        }

        [Test]
        public void ReopenedScreenReadsCurrentBalanceAndFiltersMessagesByWalletAndCurrency()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.gold", 100f);
            var otherStorage = new MemorySaveService();
            otherStorage.Seed("save.gold", 10f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            using var otherCurrencies = new CurrenciesController(otherStorage, bus);
            var gold = currencies.GetCurrency("gold");
            var otherGold = otherCurrencies.GetCurrency("gold");
            var gems = currencies.GetCurrency("gems");
            var published = new List<CurrencyBalanceChanged>();
            using var audit = bus.Subscribe<CurrencyBalanceChanged>(published.Add);

            void OpenScreen(Lifetime lifetime, List<float> shown)
            {
                shown.Add(gold.Balance);
                bus.Subscribe<CurrencyBalanceChanged>(change =>
                {
                    if (change.OwnerId == gold.OwnerId && change.CurrencyId == gold.Id)
                        shown.Add(gold.Balance);
                }, lifetime);
            }

            var firstScreen = new List<float>();
            using var firstLifetime = new Lifetime();
            OpenScreen(firstLifetime, firstScreen);
            Assert.That(firstScreen, Is.EqualTo(new[] { 100f }));
            Assert.That(otherGold.TryAdd(1f), Is.True);
            Assert.That(gems.TryAdd(2f), Is.True);
            Assert.That(firstScreen, Is.EqualTo(new[] { 100f }));

            Assert.That(gold.TrySpend(80f), Is.True);
            Assert.That(gold.TrySpend(21f), Is.False);
            firstLifetime.Dispose();
            Assert.That(gold.TryAdd(5f), Is.True);

            var secondScreen = new List<float>();
            using var secondLifetime = new Lifetime();
            OpenScreen(secondLifetime, secondScreen);
            Assert.That(secondScreen, Is.EqualTo(new[] { 25f }));
            Assert.That(gold.TryAdd(3f), Is.True);

            Assert.That(firstScreen, Is.EqualTo(new[] { 100f, 20f }));
            Assert.That(secondScreen, Is.EqualTo(new[] { 25f, 28f }));
            Assert.That(published, Has.Count.EqualTo(5));
            Assert.That(gold.OwnerId, Is.Not.EqualTo(otherGold.OwnerId));
            Assert.That(published[0].OwnerId, Is.EqualTo(otherGold.OwnerId));
            Assert.That(published[0].CurrencyId, Is.EqualTo("gold"));
            Assert.That(published[1].OwnerId, Is.EqualTo(gems.OwnerId));
            Assert.That(published[1].CurrencyId, Is.EqualTo("gems"));
            Assert.That(storage.Get<float>("save.gold"), Is.EqualTo(28f));
            Assert.That(otherStorage.Get<float>("save.gold"), Is.EqualTo(11f));
        }

        [Test]
        public void NestedChangesPreserveMessageSnapshotsAndExposeTheLatestBalance()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 5f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(storage, bus);
            var wood = currencies.GetCurrency("wood");
            var nestedChangeAccepted = false;

            using var trigger = bus.Subscribe<CurrencyBalanceChanged>(change =>
            {
                if (change.Balance == 7f)
                    nestedChangeAccepted = wood.TryAdd(2f);
            });
            var observed = new List<(float Published, float Current, float Staged)>();
            using var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
                observed.Add((change.Balance, wood.Balance, storage.Get<float>("save.wood"))));

            Assert.That(wood.TryAdd(2f), Is.True);

            Assert.That(nestedChangeAccepted, Is.True);
            Assert.That(observed, Is.EqualTo(new[] { (9f, 9f, 9f), (7f, 9f, 9f) }));
            Assert.That(wood.Balance, Is.EqualTo(9f));
        }
    }
}
