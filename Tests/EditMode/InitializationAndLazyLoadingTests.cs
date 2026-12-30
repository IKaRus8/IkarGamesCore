using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Core.Events;
using Core.Initialization;
using Core.Initialization.Interfaces;
using Core.Utilities.Tools;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Core.Tests.EditMode
{
    public sealed class InitializationAndLazyLoadingTests
    {
        [Test]
        public void StartsTasksWithinPhaseTogetherAndWaitsBeforeStartingTheNextPhase()
        {
            var first = new ControlledStep();
            var second = new ControlledStep();
            var next = new ControlledStep();
            using var bus = new EventBus();
            var initializer = new ProjectInitializer(bus,
                new[] { new InitializationStep(first), new InitializationStep(second) },
                new[] { new InitializationStep(next) });
            var progress = new List<float> { initializer.Progress };
            using var subscription = bus.Subscribe<InitializationProgressChanged>(_ => progress.Add(initializer.Progress));

            var run = initializer.InitializeAsync();

            Assert.That(first.Calls, Is.EqualTo(1));
            Assert.That(second.Calls, Is.EqualTo(1));
            Assert.That(next.Calls, Is.Zero);

            second.Completion.TrySetResult();
            Assert.That(next.Calls, Is.Zero);
            Assert.That(progress, Is.EqualTo(new[] { 0f, 1f / 3f }));

            first.Completion.TrySetResult();
            Assert.That(next.Calls, Is.EqualTo(1));
            Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(progress, Is.EqualTo(new[] { 0f, 1f / 3f, 2f / 3f }));

            next.Completion.TrySetResult();
            Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            run.GetAwaiter().GetResult();
            Assert.That(progress, Is.EqualTo(new[] { 0f, 1f / 3f, 2f / 3f, 1f }));
        }

        [UnityTest]
        public IEnumerator WorkerCompletionPublishesProgressOnTheUnityThread()
        {
            var unityThread = Thread.CurrentThread.ManagedThreadId;
            var first = new ControlledStep();
            var next = new ControlledStep();
            using var bus = new EventBus();
            var initializer = new ProjectInitializer(bus,
                new[] { new InitializationStep(first) },
                new[] { new InitializationStep(next) });
            var changes = new List<(float Published, float Stored, int ThreadId)>();
            using var subscription = bus.Subscribe<InitializationProgressChanged>(change =>
                changes.Add((change.Progress, initializer.Progress, Thread.CurrentThread.ManagedThreadId)));
            var run = initializer.InitializeAsync();

            Assert.That(initializer.Progress, Is.Zero);
            Assert.That(next.Calls, Is.Zero);
            LogAssert.Expect(LogType.Error, new Regex("ControlledStep failed:.*test worker failure"));
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            var worker = Task.Run(() =>
            {
                first.Completion.TrySetException(new InvalidOperationException("test worker failure"));
                return Thread.CurrentThread.ManagedThreadId;
            });
            while ((!worker.IsCompleted || next.Calls == 0) && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(worker.IsCompleted, Is.True);
            Assert.That(worker.GetAwaiter().GetResult(), Is.Not.EqualTo(unityThread));
            Assert.That(next.Calls, Is.EqualTo(1));
            Assert.That(changes, Is.EqualTo(new[] { (0.5f, 0.5f, unityThread) }));
            Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Pending));

            next.Completion.TrySetResult();

            Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            run.GetAwaiter().GetResult();
            Assert.That(changes, Is.EqualTo(new[] { (0.5f, 0.5f, unityThread), (1f, 1f, unityThread) }));
        }

        [Test]
        public void EmptyInitializationReachesFullProgress()
        {
            using var bus = new EventBus();
            var initializer = new ProjectInitializer(bus);
            var progress = new List<float> { initializer.Progress };
            using var subscription = bus.Subscribe<InitializationProgressChanged>(_ => progress.Add(initializer.Progress));

            initializer.InitializeAsync().GetAwaiter().GetResult();

            Assert.That(progress, Is.EqualTo(new[] { 0f, 1f }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InitializationFailureStopsOnlyARequiredStep(bool required)
        {
            var first = new ControlledStep();
            var next = new ControlledStep();
            using var bus = new EventBus();
            var initializer = new ProjectInitializer(bus,
                new[] { new InitializationStep(first, required) },
                new[] { new InitializationStep(next) });
            var progress = new List<float> { initializer.Progress };
            using var subscription = bus.Subscribe<InitializationProgressChanged>(_ => progress.Add(initializer.Progress));
            var run = initializer.InitializeAsync();
            var failure = new InvalidOperationException("test initialization failure");
            if (!required)
            {
                LogAssert.Expect(LogType.Error, new Regex("ControlledStep failed:.*test initialization failure"));
            }

            first.Completion.TrySetException(failure);

            if (required)
            {
                Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Faulted));
                Assert.That(Assert.Throws<InvalidOperationException>(() => run.GetAwaiter().GetResult()),
                    Is.SameAs(failure));
                Assert.That(next.Calls, Is.Zero);
                return;
            }

            Assert.That(next.Calls, Is.EqualTo(1));
            next.Completion.TrySetResult();
            Assert.That(run.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            run.GetAwaiter().GetResult();
            Assert.That(progress[^1], Is.EqualTo(1f));
        }

        [Test]
        public void RetryIgnoresLateProgressFromThePreviousAttempt()
        {
            using var bus = new EventBus();
            var required = new ControlledStep();
            var pending = new ControlledStep();
            var initializer = new ProjectInitializer(bus,
                new[] { new InitializationStep(required, isRequired: true), new InitializationStep(pending) });
            var changes = new List<(long Attempt, float Progress)>();
            using var subscription = bus.Subscribe<InitializationProgressChanged>(change =>
                changes.Add((change.AttemptId, change.Progress)));
            var failedRun = initializer.InitializeAsync();
            var previousPending = pending.Completion;
            var failure = new InvalidOperationException("previous attempt failed");

            required.Completion.TrySetException(failure);
            Assert.That(failedRun.Status, Is.EqualTo(UniTaskStatus.Faulted));
            Assert.That(Assert.Throws<InvalidOperationException>(() => failedRun.GetAwaiter().GetResult()),
                Is.SameAs(failure));
            Assert.That(changes, Is.EqualTo(new[] { (1L, 0.5f) }));

            required.PrepareRetry();
            pending.PrepareRetry();
            var retry = initializer.InitializeAsync();

            previousPending.TrySetResult();

            Assert.That(initializer.Progress, Is.Zero);
            Assert.That(changes, Is.EqualTo(new[] { (1L, 0.5f), (2L, 0f) }));

            required.Completion.TrySetResult();
            pending.Completion.TrySetResult();
            Assert.That(retry.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            retry.GetAwaiter().GetResult();
            Assert.That(changes, Is.EqualTo(new[] { (1L, 0.5f), (2L, 0f), (2L, 0.5f), (2L, 1f) }));
        }

        [Test]
        public void NestedRetryLetsSubscribersIgnoreProgressFromAnOlderAttempt()
        {
            using var bus = new EventBus();
            var initializer = new ProjectInitializer(bus);
            var other = new ProjectInitializer(bus);
            using var restart = bus.Subscribe<InitializationProgressChanged>(change =>
            {
                if (change.OwnerId == initializer.OwnerId && change.AttemptId == 1)
                {
                    initializer.InitializeAsync().GetAwaiter().GetResult();
                }
            });
            var delivered = new List<(Guid OwnerId, long AttemptId, float Progress)>();
            var observed = new List<float> { initializer.Progress };
            using var subscription = bus.Subscribe<InitializationProgressChanged>(change =>
            {
                delivered.Add((change.OwnerId, change.AttemptId, change.Progress));
                if (change.OwnerId == initializer.OwnerId && change.AttemptId == initializer.AttemptId)
                {
                    observed.Add(initializer.Progress);
                }
            });

            other.InitializeAsync().GetAwaiter().GetResult();
            initializer.InitializeAsync().GetAwaiter().GetResult();

            Assert.That(delivered, Is.EqualTo(new[]
            {
                (other.OwnerId, 1L, 1f),
                (initializer.OwnerId, 2L, 0f),
                (initializer.OwnerId, 2L, 1f),
                (initializer.OwnerId, 1L, 1f)
            }));
            Assert.That(observed, Is.EqualTo(new[] { 0f, 0f, 1f }));
        }

        [Test]
        public void ConcurrentRequestsShareResultAndResetStartsAnotherLoad()
        {
            var firstLoad = new UniTaskCompletionSource<object>();
            var secondLoad = new UniTaskCompletionSource<object>();
            var calls = 0;
            var loader = new AsyncLazyLoader<object>(() => ++calls == 1 ? firstLoad.Task : secondLoad.Task);

            var first = loader.GetAsync();
            var second = loader.GetAsync();

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(loader.IsLoaded, Is.False);
            Assert.Throws<InvalidOperationException>(() => _ = loader.Value);

            var loadedValue = new object();
            firstLoad.TrySetResult(loadedValue);

            Assert.That(first.GetAwaiter().GetResult(), Is.SameAs(loadedValue));
            Assert.That(second.GetAwaiter().GetResult(), Is.SameAs(loadedValue));
            Assert.That(loader.IsLoaded, Is.True);
            Assert.That(loader.Value, Is.SameAs(loadedValue));
            Assert.That(loader.GetAsync().GetAwaiter().GetResult(), Is.SameAs(loadedValue));
            Assert.That(calls, Is.EqualTo(1));

            loader.Reset();
            var next = loader.GetAsync();
            var nextValue = new object();
            secondLoad.TrySetResult(nextValue);

            Assert.That(calls, Is.EqualTo(2));
            Assert.That(next.GetAwaiter().GetResult(), Is.SameAs(nextValue));
            Assert.That(loader.Value, Is.SameAs(nextValue));
        }

        [Test]
        public void FailedPendingLoadPassesTheSameErrorToBothWaitersAndAllowsRetry()
        {
            var failedLoad = new UniTaskCompletionSource<object>();
            var nextLoad = new UniTaskCompletionSource<object>();
            var calls = 0;
            var loader = new AsyncLazyLoader<object>(() => ++calls == 1 ? failedLoad.Task : nextLoad.Task);
            var first = loader.GetAsync();
            var second = loader.GetAsync();
            var error = new InvalidOperationException("test load failure");
            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

            failedLoad.TrySetException(error);

            Assert.That(Assert.Throws<InvalidOperationException>(() => first.GetAwaiter().GetResult()), Is.SameAs(error));
            Assert.That(Assert.Throws<InvalidOperationException>(() => second.GetAwaiter().GetResult()), Is.SameAs(error));
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(loader.IsLoaded, Is.False);

            var retry = loader.GetAsync();
            var result = new object();
            nextLoad.TrySetResult(result);

            Assert.That(calls, Is.EqualTo(2));
            Assert.That(retry.GetAwaiter().GetResult(), Is.SameAs(result));
        }

        private sealed class ControlledStep : IInitializableAsync
        {
            public UniTaskCompletionSource Completion { get; private set; } = new();
            public int Calls { get; private set; }

            public void PrepareRetry() => Completion = new();

            public UniTask InitializeAsync()
            {
                Calls++;
                return Completion.Task;
            }
        }
    }
}
