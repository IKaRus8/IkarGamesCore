using System;
using System.Collections.Generic;
using Core.Events;
using Core.ResourceLoader;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class EventBusTests
    {
        [Test]
        public void PublishDeliversOnlyFutureMessagesOfExactTypeOnTheSameBus()
        {
            using var bus = new EventBus();
            using var otherBus = new EventBus();
            using var lifetime = new Lifetime();
            var received = new List<string>();

            bus.Publish("before subscription");
            bus.Subscribe<string>(received.Add, lifetime);
            bus.Subscribe<object>(_ => Assert.Fail("The object channel received a string event."), lifetime);
            otherBus.Subscribe<string>(_ => Assert.Fail("A separate bus received the event."), lifetime);

            bus.Publish("after subscription");

            Assert.That(received, Is.EqualTo(new[] { "after subscription" }));
        }

        [Test]
        public void EarlyDisposeRemovesOnlyItsOwnRegistration()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            var received = new List<int>();
            var first = bus.Subscribe<int>(received.Add, lifetime);
            bus.Subscribe<int>(received.Add, lifetime);

            first.Dispose();
            first.Dispose();
            bus.Publish(1);
            lifetime.Dispose();
            bus.Publish(2);

            Assert.That(received, Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void EndingLifetimeDuringPublishSkipsItsPendingHandlers()
        {
            using var bus = new EventBus();
            using var active = new Lifetime();
            using var ending = new Lifetime();
            var received = new List<int>();
            bus.Subscribe<int>(_ => ending.Dispose(), active);
            var removed = bus.Subscribe<int>(_ => Assert.Fail("The expired handler was called."), ending);
            bus.Subscribe<int>(received.Add, active);

            bus.Publish(1);
            removed.Dispose();
            bus.Publish(2);

            Assert.That(received, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void CancellationCallbackCannotPublishToAHandlerWhoseLifetimeIsEnding()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            bus.Subscribe<int>(_ => Assert.Fail("The ending lifetime received an event."), lifetime);
            using var registration = lifetime.CancellationToken.Register(() =>
            {
                Assert.That(lifetime.IsOngoing, Is.False);
                lifetime.Dispose();
                bus.Publish(1);
            });

            lifetime.Dispose();
        }

        [Test]
        public void NestedPublishSeesNewSubscriptionWhileOuterPublishKeepsItsOrder()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            var received = new List<string>();
            bus.Subscribe<int>(value =>
            {
                received.Add($"first {value}");
                if (value == 1)
                {
                    bus.Subscribe<int>(inner => received.Add($"third {inner}"), lifetime);
                    bus.Publish(2);
                }
            }, lifetime);
            bus.Subscribe<int>(value => received.Add($"second {value}"), lifetime);

            bus.Publish(1);

            Assert.That(received, Is.EqualTo(new[] { "first 1", "first 2", "second 2", "third 2", "second 1" }));
        }

        [Test]
        public void HandlerExceptionEndsCurrentDeliveryAndBusRemainsUsable()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            var error = new InvalidOperationException("broken handler");
            var received = new List<int>();
            using var broken = bus.Subscribe<int>(_ => throw error, lifetime);
            bus.Subscribe<int>(received.Add, lifetime);

            Assert.That(Assert.Throws<InvalidOperationException>(() => bus.Publish(1)), Is.SameAs(error));
            broken.Dispose();
            bus.Publish(2);

            Assert.That(received, Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void DisposeDuringPublishClearsTheBusAndSkipsPendingHandlers()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            bus.Subscribe<int>(_ => bus.Dispose(), lifetime);
            var pending = bus.Subscribe<int>(_ => Assert.Fail("A disposed bus delivered the event."), lifetime);

            bus.Publish(1);
            pending.Dispose();
            lifetime.Dispose();

            Assert.Throws<ObjectDisposedException>(() => bus.Publish(2));
            Assert.Throws<ObjectDisposedException>(() => bus.Subscribe<int>(_ => { }, lifetime));
        }

        [Test]
        public void SubscribeRejectsMissingArgumentsAndEndedLifetime()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            Assert.Throws<ArgumentNullException>(() => bus.Subscribe<int>(null, lifetime));
            Assert.Throws<ArgumentNullException>(() => bus.Subscribe<int>(_ => { }, null));

            lifetime.Dispose();

            Assert.Throws<OperationCanceledException>(() => bus.Subscribe<int>(_ => { }, lifetime));
        }
    }
}
