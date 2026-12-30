using System.Collections.Generic;
using Core.Currencies;
using NUnit.Framework;
using UniRx;

namespace Core.Tests.EditMode
{
    public sealed class CurrencyObservationTests
    {
        [Test]
        public void SubscriberReceivesCurrentBalanceThenOnlyChangesAndCanUnsubscribe()
        {
            var storage = new MemorySaveService();
            storage.Set("save.wood", 3f);
            using var currencies = new CurrenciesController(storage);
            var wood = currencies.GetCurrency("wood");
            var observed = new List<(float Value, float Staged)>();

            using var subscription = wood.ValueRx.Subscribe(value =>
                observed.Add((value, storage.Get<float>("save.wood"))));
            currencies.AddCurrency("wood", 0f);
            currencies.AddCurrency("wood", 2f);
            subscription.Dispose();
            currencies.RemoveCurrency("wood", 1f);

            Assert.That(observed, Is.EqualTo(new[] { (3f, 3f), (5f, 5f) }));
            Assert.That(wood.ValueRx.Value, Is.EqualTo(4f));
            Assert.That(storage.Get<float>("save.wood"), Is.EqualTo(4f));
        }
    }
}
