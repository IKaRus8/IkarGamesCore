using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Core.EffectSystem;
using Core.EffectSystem.Interfaces;
using Core.Events;
using Core.Events.Interfaces;
using Core.ResourceLoader;
using Core.Utilities.Tools.Logger;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Zenject;

namespace Core.Tests.EditMode
{
    public sealed class EventBusTests
    {
        [Test]
        public void CoreInstallerSharesTheBusBetweenProjectAndSceneContainers()
        {
            var project = new DiContainer();
            CoreInstaller.Install(project);
            var projectBus = project.Resolve<IEventBus>();
            using var ownedBus = (IDisposable)projectBus;
            Assert.That(project.ResolveAll<IEventBus>(), Has.Count.EqualTo(1));

            var scene = project.CreateSubContainer();
            EffectSystemInstaller.Install(scene);
            Assert.That(scene.Resolve<IEventBus>(), Is.SameAs(projectBus));
            Assert.That(scene.ResolveAll<IEventBus>(), Has.Count.EqualTo(1));

            using var lifetime = new Lifetime();
            var changes = new List<EffectsChanged>();
            using var subscription = projectBus.Subscribe<EffectsChanged>(changes.Add, lifetime);
            var effects = scene.Resolve<IEffectSystem>();
            var effectsWithExpiry = scene.Resolve<IEffectSystemWithExpiry>();
            var target = Guid.NewGuid();

            Assert.That(effectsWithExpiry, Is.SameAs(effects));

            effects.ApplyEffect(target, "effect", 1, 1, 1);

            Assert.That(changes, Has.Count.EqualTo(1));
            Assert.That(changes[0].TargetId, Is.EqualTo(target));

            Assert.That(effectsWithExpiry.AdvanceDurationsAndGetExpiredIds(target), Is.EqualTo(new[] { "effect" }));
            Assert.That(effects.GetEffects(target), Is.Empty);
            Assert.That(changes, Has.Count.EqualTo(2));
            Assert.That(changes[1].TargetId, Is.EqualTo(target));
        }

        [Test]
        public void EndingTokenUnsubscribesWithoutUnityLifetime()
        {
            using var bus = new EventBus();
            using var cancellation = new CancellationTokenSource();
            var received = new List<int>();
            Task cancellationTask = null;
            var completedDuringPublish = false;
            using var cancels = bus.Subscribe<int>(value =>
            {
                if (value == 1)
                {
                    cancellationTask = Task.Run(() => cancellation.Cancel());
                    completedDuringPublish = cancellationTask.Wait(TimeSpan.FromSeconds(5));
                }
            });
            using var cancelled = bus.Subscribe<int>(received.Add, cancellation.Token);

            bus.Publish(1);
            cancellationTask.GetAwaiter().GetResult();
            bus.Publish(2);

            Assert.That(completedDuringPublish, Is.True);
            Assert.That(received, Is.Empty);
            Assert.Throws<OperationCanceledException>(() => bus.Subscribe<int>(received.Add, cancellation.Token));
        }

        [Test]
        public void PublishDeliversOnlyFutureMessagesOfExactTypeOnTheSameBus()
        {
            using var bus = new EventBus();
            using var otherBus = new EventBus();
            using var lifetime = new Lifetime();
            var received = new List<string>();

            var objectMessages = new List<object>();
            var otherMessages = new List<string>();
            bus.Publish("before subscription");
            bus.Subscribe<string>(received.Add, lifetime);
            bus.Subscribe<object>(objectMessages.Add, lifetime);
            otherBus.Subscribe<string>(otherMessages.Add, lifetime);

            bus.Publish("after subscription");

            Assert.That(received, Is.EqualTo(new[] { "after subscription" }));
            Assert.That(objectMessages, Is.Empty);
            Assert.That(otherMessages, Is.Empty);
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
            var expiredMessages = new List<int>();
            var removed = bus.Subscribe<int>(expiredMessages.Add, ending);
            bus.Subscribe<int>(received.Add, active);

            bus.Publish(1);
            removed.Dispose();
            bus.Publish(2);

            Assert.That(received, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(expiredMessages, Is.Empty);
        }

        [Test]
        public void CancellationCallbackCannotPublishToAHandlerWhoseLifetimeIsEnding()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            var received = new List<int>();
            var ongoingDuringCancellation = new List<bool>();
            bus.Subscribe<int>(received.Add, lifetime);
            using var registration = lifetime.CancellationToken.Register(() =>
            {
                ongoingDuringCancellation.Add(lifetime.IsOngoing);
                lifetime.Dispose();
                bus.Publish(1);
            });

            lifetime.Dispose();

            Assert.That(ongoingDuringCancellation, Is.EqualTo(new[] { false }));
            Assert.That(received, Is.Empty);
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
        public void HandlerExceptionIsLoggedAndDoesNotInterruptDelivery()
        {
            using var bus = new EventBus();
            var error = new InvalidOperationException("broken handler");
            var received = new List<int>();
            using var broken = bus.Subscribe<int>(_ => throw error);
            using var active = bus.Subscribe<int>(received.Add);
            LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: broken handler"));

            bus.Publish(1);
            broken.Dispose();
            bus.Publish(2);

            Assert.That(received, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void LoggerExceptionDoesNotInterruptDelivery()
        {
            var loggerField = typeof(CustomLogger).GetField("_service", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(loggerField, Is.Not.Null);
            var previousLogger = loggerField.GetValue(null);
            var logger = new ThrowingLogger();
            try
            {
                CustomLogger.SetService(logger);
                using var bus = new EventBus();
                var error = new InvalidOperationException("broken handler");
                var received = new List<int>();
                using var broken = bus.Subscribe<int>(_ => throw error);
                using var active = bus.Subscribe<int>(received.Add);

                bus.Publish(1);

                Assert.That(logger.LoggedException, Is.SameAs(error));
                Assert.That(received, Is.EqualTo(new[] { 1 }));
            }
            finally
            {
                loggerField.SetValue(null, previousLogger);
            }
        }

        [Test]
        public void DisposeDuringPublishClearsTheBusAndSkipsPendingHandlers()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            bus.Subscribe<int>(_ => bus.Dispose(), lifetime);
            var received = new List<int>();
            var pending = bus.Subscribe<int>(received.Add, lifetime);

            bus.Publish(1);
            pending.Dispose();

            Assert.That(received, Is.Empty);
            Assert.Throws<ObjectDisposedException>(() => bus.Publish(2));
            Assert.Throws<ObjectDisposedException>(() => bus.Subscribe<int>(received.Add, lifetime));

            lifetime.Dispose();

            Assert.Throws<ObjectDisposedException>(() => bus.Subscribe<int>(received.Add, lifetime));
        }

        [Test]
        public void SubscribeRejectsMissingArgumentsAndEndedLifetime()
        {
            using var bus = new EventBus();
            using var lifetime = new Lifetime();
            Assert.Throws<ArgumentNullException>(() => bus.Subscribe<int>(null));
            Assert.Throws<ArgumentNullException>(() => bus.Subscribe<int>(null, lifetime));
            Assert.Throws<ArgumentNullException>(() => bus.Subscribe<int>(_ => { }, null));

            lifetime.Dispose();

            Assert.Throws<OperationCanceledException>(() => bus.Subscribe<int>(_ => { }, lifetime));
        }

        private sealed class ThrowingLogger : ILoggerService
        {
            public Exception LoggedException { get; private set; }

            public void Log(string message, object sender = null) { }

            public void LogWarning(string message, object sender = null) { }

            public void LogError(string message, object sender = null) { }

            public void LogException(Exception exception)
            {
                LoggedException = exception;
                throw new InvalidOperationException("broken logger");
            }
        }
    }
}
