using System.Collections.Generic;
using Core.Currencies;
using Core.Currencies.Interfaces;
using NUnit.Framework;
using UniRx;

namespace Core.Tests.EditMode
{
    public sealed class CurrencyObservationTests
    {
        [Test]
        public void CurrencyModelRejectsInvalidAmountsWithoutChangingTheBalance()
        {
            ICurrency currency = new Currency("wood", 3f);
            var observed = new List<float>();
            using var subscription = currency.ValueRx.Subscribe(observed.Add);

            foreach (var amount in new[] { -2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                currency.Remove(amount);
                Assert.That(currency.TryAdd(amount), Is.False);
                Assert.That(currency.IsEnough(amount), Is.False);
                Assert.That(currency.TrySpend(amount), Is.False);
            }

            Assert.That(currency.ValueRx.Value, Is.EqualTo(3f));
            Assert.That(observed, Is.EqualTo(new[] { 3f }));
        }

        [Test]
        public void CurrencyModelAcceptsPositiveAndZeroAmountsAndPublishesOnlyChanges()
        {
            ICurrency currency = new Currency("wood", 3f);
            var observed = new List<float>();
            using var subscription = currency.ValueRx.Subscribe(observed.Add);

            Assert.That(currency.TryAdd(2f), Is.True);
            Assert.That(currency.TryAdd(0f), Is.True);

            Assert.That(currency.ValueRx.Value, Is.EqualTo(5f));
            Assert.That(observed, Is.EqualTo(new[] { 3f, 5f }));
        }

        [Test]
        public void ControllerLeavesSaveAndSubscribersUntouchedForInvalidZeroAndUnrepresentableChanges()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", float.MaxValue);
            storage.Seed("save.gold", 1f);
            using var controller = new CurrenciesController(storage);
            ICurrenciesController currencies = controller;
            var wood = currencies.GetCurrency("wood");
            var gold = currencies.GetCurrency("gold");
            var observed = new List<float>();
            var observedGold = new List<float>();
            using var subscription = wood.ValueRx.Subscribe(observed.Add);
            using var goldSubscription = gold.ValueRx.Subscribe(observedGold.Add);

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

            Assert.That(wood.ValueRx.Value, Is.EqualTo(float.MaxValue));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(float.MaxValue));
            Assert.That(gold.ValueRx.Value, Is.EqualTo(1f));
            Assert.That(storage.Get<float>("save.gold"), Is.EqualTo(1f));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.EqualTo(new[] { float.MaxValue }));
            Assert.That(observedGold, Is.EqualTo(new[] { 1f }));
        }

        [Test]
        public void IntegerChangesRequireAnExactDifferenceAtLargeBalances()
        {
            const float initial = 32_000_000f;
            var storage = new MemorySaveService();
            storage.Seed("save.wood", initial);
            using var currencies = new CurrenciesController(storage);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = wood.ValueRx.Subscribe(observed.Add);

            Assert.That(currencies.TryAddCurrency("wood", 3f), Is.False);
            currencies.RemoveCurrency("wood", 3f);
            Assert.That(wood.TryAdd(3f), Is.False);
            Assert.That(currencies.IsEnough("wood", 3f), Is.False);
            Assert.That(wood.TrySpend(3f), Is.False);

            Assert.That(wood.ValueRx.Value, Is.EqualTo(initial));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(initial));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.EqualTo(new[] { initial }));

            Assert.That(wood.TryAdd(4f), Is.True);
            Assert.That(wood.ValueRx.Value, Is.EqualTo(initial + 4f));
            Assert.That(currencies.IsEnough("wood", 4f), Is.True);
            Assert.That(wood.TrySpend(4f), Is.True);

            Assert.That(wood.ValueRx.Value, Is.EqualTo(initial));
            Assert.That(storage.Writes,
                Is.EqualTo(new[] { ("save.wood", (object)(initial + 4f)), ("save.wood", (object)initial) }));
            Assert.That(observed, Is.EqualTo(new[] { initial, initial + 4f, initial }));
        }

        [Test]
        public void FractionalChangesUseToleranceRelativeToTheRequestedAmount()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 10f);
            using var currencies = new CurrenciesController(storage);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = wood.ValueRx.Subscribe(observed.Add);

            foreach (var amount in new[] { 0.01f, 0.000001f })
            {
                Assert.That(currencies.TryAddCurrency("wood", amount), Is.False);
                currencies.RemoveCurrency("wood", amount);
                Assert.That(wood.TryAdd(amount), Is.False);
                Assert.That(currencies.IsEnough("wood", amount), Is.False);
                Assert.That(wood.TrySpend(amount), Is.False);
            }

            Assert.That(wood.ValueRx.Value, Is.EqualTo(10f));
            Assert.That(storage.Writes, Is.Empty);
            Assert.That(observed, Is.EqualTo(new[] { 10f }));

            Assert.That(currencies.IsEnough("wood", 0.1f), Is.True);
            Assert.That(wood.TrySpend(0.1f), Is.True);
            Assert.That(wood.ValueRx.Value, Is.EqualTo(9.9f));
            Assert.That(wood.TryAdd(0.1f), Is.True);

            Assert.That(wood.ValueRx.Value, Is.EqualTo(10f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)9.9f), ("save.wood", (object)10f) }));
            Assert.That(observed, Is.EqualTo(new[] { 10f, 9.9f, 10f }));
        }

        [Test]
        public void FullSpendAndClampedRemoveStageOnlyTheActualBalanceChanges()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 3f);
            using var currencies = new CurrenciesController(storage);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<float>();
            using var subscription = wood.ValueRx.Subscribe(observed.Add);

            Assert.That(currencies.IsEnough("wood", 4f), Is.False);
            Assert.That(wood.TrySpend(4f), Is.False);
            Assert.That(storage.Writes, Is.Empty);

            Assert.That(currencies.IsEnough("wood", 2f), Is.True);
            Assert.That(wood.TrySpend(2f), Is.True);
            Assert.That(wood.ValueRx.Value, Is.EqualTo(1f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)1f) }));

            currencies.RemoveCurrency("wood", 2f);
            currencies.RemoveCurrency("wood", 2f);

            Assert.That(wood.ValueRx.Value, Is.Zero);
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)1f), ("save.wood", (object)0f) }));
            Assert.That(observed, Is.EqualTo(new[] { 3f, 1f, 0f }));
        }

        [Test]
        public void InvalidSavedBalancesStayUntouchedUntilAChangeSucceeds()
        {
            foreach (var legacy in new[] { -2f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var storage = new MemorySaveService();
                storage.Seed("save.wood", legacy);
                using var currencies = new CurrenciesController(storage);
                var wood = currencies.GetCurrency("wood");
                var observed = new List<float>();
                using var subscription = wood.ValueRx.Subscribe(observed.Add);

                Assert.That(wood.ValueRx.Value, Is.Zero);
                Assert.That(wood.TrySpend(1f), Is.False);
                Assert.That(wood.TrySpend(0f), Is.True);
                Assert.That(wood.TryAdd(0f), Is.True);
                currencies.RemoveCurrency("wood", 1f);

                Assert.That(storage.Get<float>("save.wood").Equals(legacy), Is.True);
                Assert.That(storage.Writes, Is.Empty);
                Assert.That(observed, Is.EqualTo(new[] { 0f }));

                Assert.That(wood.TryAdd(2f), Is.True);
                Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)2f) }));
                Assert.That(observed, Is.EqualTo(new[] { 0f, 2f }));
            }
        }

        [Test]
        public void SubscriberReceivesCurrentBalanceThenOnlyChangesAndCanUnsubscribe()
        {
            var storage = new MemorySaveService();
            storage.Seed("save.wood", 3f);
            using var controller = new CurrenciesController(storage);
            ICurrenciesController currencies = controller;
            var wood = currencies.GetCurrency("wood");
            var observed = new List<(float Value, float Staged)>();

            using var subscription = wood.ValueRx.Subscribe(value =>
                observed.Add((value, storage.Get<float>("save.wood"))));
            Assert.That(currencies.TryAddCurrency("wood", 0f), Is.True);
            Assert.That(currencies.TryAddCurrency("wood", 2f), Is.True);
            subscription.Dispose();
            currencies.RemoveCurrency("wood", 1f);

            Assert.That(observed, Is.EqualTo(new[] { (3f, 3f), (5f, 5f) }));
            Assert.That(wood.ValueRx.Value, Is.EqualTo(4f));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(4f));
            Assert.That(storage.Writes, Is.EqualTo(new[] { ("save.wood", (object)5f), ("save.wood", (object)4f) }));
        }
    }
}
