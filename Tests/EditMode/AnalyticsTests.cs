using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Core.Analytics;
using Core.Events;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class AnalyticsTests
    {
        [Test]
        public void MapsOnlyCommittedPurchaseResultsThroughTheEventBus()
        {
            using var bus = new EventBus();
            var receiver = new Receiver();
            using var subscription = AnalyticsSubscription.Subscribe<PurchaseResult>(bus, MapPurchase, receiver);
            var saves = new MemorySaveService();
            var inventory = new Core.Inventory.Inventory(saves);
            var pending = new PendingRewardService(inventory, saves);
            var rewards = new RewardService(new List<IRewardHandler>(), pending, saves);
            var purchase = new PurchaseService(new PurchaseCostHandlers(Array.Empty<IPurchaseCostHandler>()),
                rewards, pending, saves);
            var product = new Product("first-upgrade", Array.Empty<IResourceModel>(),
                new ResourcePrice(Array.Empty<IResourceModel>()));

            var check = purchase.Check(product);
            var failure = purchase.Buy(null);
            bus.Publish(check);
            bus.Publish(failure);
            Assert.That(check.IsSuccess, Is.True);
            Assert.That(check.TransactionId, Is.Null);
            Assert.That(failure.IsSuccess, Is.False);
            Assert.That(receiver.Events, Is.Empty);

            var payment = purchase.Buy(product);
            bus.Publish(payment);

            Assert.That(payment.IsSuccess, Is.True);
            Assert.That(payment.TransactionId, Is.Not.Null);
            Assert.That(receiver.Events, Has.Count.EqualTo(1));
            var recorded = receiver.Events[0];
            Assert.That(recorded.Name, Is.EqualTo("purchase_committed"));
            Assert.That(recorded.Properties["product"], Is.EqualTo("first-upgrade"));
            Assert.That(recorded.Properties["transaction"], Is.EqualTo(payment.TransactionId));
        }

        [Test]
        public void OneReceiverFailureDoesNotPreventDeliveryOrIndependentUnsubscription()
        {
            var logger = new Logger();
            var loggerField = typeof(CustomLogger).GetField("_service", BindingFlags.Static | BindingFlags.NonPublic);
            var previousLogger = loggerField.GetValue(null);
            try
            {
                CustomLogger.SetService(logger);
                using var bus = new EventBus();
                using var lifetime = new CancellationTokenSource();
                var active = new Receiver();
                var failure = new InvalidOperationException("Receiver failed.");
                using var broken = AnalyticsSubscription.Subscribe<string>(bus, value => new AnalyticsEvent(value),
                    new Receiver(failure));
                using var subscription = AnalyticsSubscription.Subscribe<string>(bus, value => new AnalyticsEvent(value),
                    active, lifetime.Token);

                bus.Publish("opened");
                broken.Dispose();
                bus.Publish("selected");
                lifetime.Cancel();
                bus.Publish("confirmed");

                Assert.That(logger.Error, Is.SameAs(failure));
                Assert.That(active.Events.ConvertAll(data => data.Name), Is.EqualTo(new[] { "opened", "selected" }));
            }
            finally
            {
                loggerField.SetValue(null, previousLogger);
            }
        }

        [Test]
        public void DebugReceiverLogsOnlyThePreparedSnapshot()
        {
            using var bus = new EventBus();
            var fields = new Dictionary<string, string> { ["screen"] = "menu" };
            var data = new AnalyticsEvent("opened", fields);
            fields["screen"] = "changed";
            var logger = new Logger();
            using var subscription = AnalyticsSubscription.Subscribe<int>(bus, _ => data, new DebugAnalyticsReceiver(logger));

            bus.Publish(42);

            var message = JObject.Parse(logger.Message);
            Assert.That((string)message["name"], Is.EqualTo("opened"));
            Assert.That((string)message["properties"]["screen"], Is.EqualTo("menu"));
        }

        private static AnalyticsEvent MapPurchase(PurchaseResult result) =>
            result.IsSuccess && result.TransactionId != null
                ? new AnalyticsEvent("purchase_committed", new Dictionary<string, string>
                {
                    ["product"] = result.ProductId,
                    ["transaction"] = result.TransactionId
                })
                : null;

        private sealed class Receiver : IAnalyticsReceiver
        {
            private readonly Exception _failure;

            public List<AnalyticsEvent> Events { get; } = new();

            public Receiver(Exception failure = null) => _failure = failure;

            public void Receive(AnalyticsEvent data)
            {
                if (_failure != null)
                    throw _failure;

                Events.Add(data);
            }
        }

        private sealed class Logger : ILoggerService
        {
            public string Message { get; private set; }
            public Exception Error { get; private set; }

            public void Log(string message, object sender = null) => Message = message;
            public void LogWarning(string message, object sender = null) { }
            public void LogError(string message, object sender = null) { }
            public void LogException(Exception exception) => Error = exception;
        }
    }
}
