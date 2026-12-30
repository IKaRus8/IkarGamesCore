using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core.Initialization;
using Core.Initialization.Interfaces;
using Core.Utilities.Tools;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UniRx;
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
            var initializer = new ProjectInitializer(
                new[] { new InitializationStep(first), new InitializationStep(second) },
                new[] { new InitializationStep(next) });
            var progress = new List<float>();
            using var subscription = initializer.OnProgress.Subscribe(progress.Add);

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

        [Test]
        public void EmptyInitializationReachesFullProgress()
        {
            var initializer = new ProjectInitializer();
            var progress = new List<float>();
            using var subscription = initializer.OnProgress.Subscribe(progress.Add);

            initializer.InitializeAsync().GetAwaiter().GetResult();

            Assert.That(progress, Is.EqualTo(new[] { 0f, 1f }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InitializationFailureStopsOnlyARequiredStep(bool required)
        {
            var first = new ControlledStep();
            var next = new ControlledStep();
            var initializer = new ProjectInitializer(
                new[] { new InitializationStep(first, required) },
                new[] { new InitializationStep(next) });
            var progress = new List<float>();
            using var subscription = initializer.OnProgress.Subscribe(progress.Add);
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
            public UniTaskCompletionSource Completion { get; } = new();
            public int Calls { get; private set; }

            public UniTask InitializeAsync()
            {
                Calls++;
                return Completion.Task;
            }
        }
    }
}
