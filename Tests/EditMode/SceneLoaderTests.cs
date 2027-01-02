using System;
using System.Collections.Generic;
using System.Threading;
using Core.ResourceLoader.Scenes;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public class SceneLoaderTests
    {
        private const string First = "levels/first";
        private const string Second = "levels/second";

        private ControlledBackend _backend;
        private AddressableSceneLoader _loader;

        [SetUp]
        public void SetUp()
        {
            _backend = new ControlledBackend();
            _loader = new AddressableSceneLoader(_backend);
        }

        [Test]
        public void CompletedLoadsAndUnloadsAreIdempotent()
        {
            Assert.That(_loader.IsLoaded(First), Is.False);
            Assert.Throws<InvalidOperationException>(() => _loader.SetActiveScene(First));
            Succeed(_loader.UnloadAsync(First));

            var scene = Load(First);
            Assert.That(_loader.IsLoaded(First), Is.True);
            Succeed(_loader.LoadAsync(First));
            Assert.That(_backend.Loads, Is.EqualTo(1));

            _loader.SetActiveScene(First);
            Assert.That(_backend.ActiveScene, Is.SameAs(scene));
            Succeed(_loader.UnloadAsync(First));
            Succeed(_loader.UnloadAsync(First));
            Assert.That(scene.Releases, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.False);
        }

        [Test]
        public void InFlightRequestsForOneAddressAreRejected()
        {
            var load = _loader.LoadAsync(First);
            Fail<InvalidOperationException>(_loader.LoadAsync(First));
            Fail<InvalidOperationException>(_loader.UnloadAsync(First));
            Assert.That(_loader.IsLoaded(First), Is.False);
            Assert.That(_backend.Loads, Is.EqualTo(1));

            var scene = _backend.CompleteLoad(First);
            Succeed(load);
            scene.DelayUnload();
            var unload = _loader.UnloadAsync(First);
            Assert.That(unload.Status, Is.EqualTo(UniTaskStatus.Pending));
            Fail<InvalidOperationException>(_loader.LoadAsync(First));
            Fail<InvalidOperationException>(_loader.UnloadAsync(First));
            Assert.Throws<InvalidOperationException>(() => _loader.SetActiveScene(First));

            scene.CompleteUnload();
            Succeed(unload);
            Assert.That(scene.Releases, Is.EqualTo(1));
        }

        [Test]
        public void FailedLoadCanBeRetried()
        {
            var load = _loader.LoadAsync(First);
            var error = new InvalidOperationException("Scene load failed.");
            _backend.FailLoad(First, error);
            Assert.That(Fail<InvalidOperationException>(load), Is.SameAs(error));
            Assert.That(_loader.IsLoaded(First), Is.False);

            var retry = Load(First);
            Assert.That(_loader.IsLoaded(First), Is.True);
            Assert.That(_backend.Loads, Is.EqualTo(2));
            Succeed(_loader.CloseAsync());
            Assert.That(retry.Releases, Is.EqualTo(1));
        }

        [Test]
        public void FailedActivationLeavesPreviousSceneActiveAndNewSceneCanBeUnloaded()
        {
            var previous = Load(First);
            _loader.SetActiveScene(First);
            var next = Load(Second);
            next.RejectActivation = true;

            Assert.Throws<InvalidOperationException>(() => _loader.SetActiveScene(Second));
            Assert.That(_backend.ActiveScene, Is.SameAs(previous));
            Assert.That(_loader.IsLoaded(First), Is.True);
            Assert.That(_loader.IsLoaded(Second), Is.True);

            Succeed(_loader.UnloadAsync(Second));
            Assert.That(next.Releases, Is.EqualTo(1));
            Assert.That(previous.Releases, Is.Zero);
            Assert.That(_backend.ActiveScene, Is.SameAs(previous));
            Succeed(_loader.CloseAsync());
        }

        [Test]
        public void CanceledLoadWaitsForCompletionAndUnloadsLateScene()
        {
            Fail<OperationCanceledException>(_loader.LoadAsync(First, new CancellationToken(canceled: true)));
            Assert.That(_backend.Loads, Is.Zero);

            using var cancellation = new CancellationTokenSource();
            var load = _loader.LoadAsync(First, cancellation.Token);
            cancellation.Cancel();
            Assert.That(load.Status, Is.EqualTo(UniTaskStatus.Pending));

            var scene = new ControlledScene(_backend);
            scene.DelayUnload();
            _backend.CompleteLoad(First, scene);
            Assert.That(load.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(scene.UnloadAttempts, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.False);

            scene.CompleteUnload();
            Assert.That(Fail<OperationCanceledException>(load).CancellationToken, Is.EqualTo(cancellation.Token));
            Assert.That(scene.Releases, Is.EqualTo(1));
            Load(First);
            Succeed(_loader.CloseAsync());
        }

        [Test]
        public void FailedCanceledCleanupCanBeRetried()
        {
            using var cancellation = new CancellationTokenSource();
            var load = _loader.LoadAsync(First, cancellation.Token);
            cancellation.Cancel();
            var scene = new ControlledScene(_backend) { RejectUnload = true };
            _backend.CompleteLoad(First, scene);

            Fail<InvalidOperationException>(load);
            Assert.That(_loader.IsLoaded(First), Is.False);
            Assert.That(scene.Releases, Is.Zero);
            Fail<InvalidOperationException>(_loader.LoadAsync(First));
            Assert.Throws<InvalidOperationException>(() => _loader.SetActiveScene(First));

            scene.RejectUnload = false;
            Succeed(_loader.UnloadAsync(First));
            Assert.That(scene.Releases, Is.EqualTo(1));
            Load(First);
            Succeed(_loader.CloseAsync());
        }

        [Test]
        public void FailedUnloadCanBeRetriedWithoutLosingLoadedScene()
        {
            var scene = Load(First);
            scene.RejectUnload = true;

            Fail<InvalidOperationException>(_loader.UnloadAsync(First));
            Assert.That(_loader.IsLoaded(First), Is.True);
            Assert.That(scene.Releases, Is.Zero);
            Succeed(_loader.LoadAsync(First));
            Assert.That(_backend.Loads, Is.EqualTo(1));

            scene.RejectUnload = false;
            Succeed(_loader.UnloadAsync(First));
            Assert.That(scene.Releases, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.False);
        }

        [Test]
        public void CloseWaitsForLateLoadAndSharesCleanup()
        {
            var existing = Load(First);
            var load = _loader.LoadAsync(Second);
            var close = _loader.CloseAsync();
            var repeatedClose = _loader.CloseAsync();
            Assert.That(close.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(repeatedClose.Status, Is.EqualTo(UniTaskStatus.Pending));
            Fail<ObjectDisposedException>(_loader.LoadAsync(First));

            var late = new ControlledScene(_backend);
            late.DelayUnload();
            _backend.CompleteLoad(Second, late);
            Assert.That(_loader.IsLoaded(Second), Is.False);
            Assert.That(close.Status, Is.EqualTo(UniTaskStatus.Pending));

            late.CompleteUnload();
            Fail<OperationCanceledException>(load);
            Succeed(close);
            Succeed(repeatedClose);
            Succeed(_loader.CloseAsync());
            Assert.That(late.Releases, Is.EqualTo(1));
            Assert.That(existing.Releases, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.False);
            Assert.That(_loader.IsLoaded(Second), Is.False);
        }

        [Test]
        public void FailedCloseUnloadsOtherScenesAndCanBeRetried()
        {
            var first = Load(First);
            var second = Load(Second);
            first.RejectUnload = true;

            Assert.That(Fail<AggregateException>(_loader.CloseAsync()).InnerExceptions.Count, Is.EqualTo(1));
            Assert.That(first.Releases, Is.Zero);
            Assert.That(second.Releases, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.True);
            Fail<ObjectDisposedException>(_loader.LoadAsync(Second));

            first.RejectUnload = false;
            Succeed(_loader.CloseAsync());
            Assert.That(first.Releases, Is.EqualTo(1));
            Assert.That(second.UnloadAttempts, Is.EqualTo(1));
        }

        [Test]
        public void ExternallyUnloadedSceneDoesNotSatisfyNextLoad()
        {
            var first = Load(First);
            first.MarkExternallyUnloaded();
            Assert.That(_loader.IsLoaded(First), Is.False);

            var second = Load(First);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(first.Releases, Is.EqualTo(1));
            Assert.That(_loader.IsLoaded(First), Is.True);
            Succeed(_loader.CloseAsync());
        }

        private ControlledScene Load(string address)
        {
            var load = _loader.LoadAsync(address);
            var scene = _backend.CompleteLoad(address);
            Succeed(load);
            return scene;
        }

        private static void Succeed(UniTask task)
        {
            Assert.That(task.Status, Is.Not.EqualTo(UniTaskStatus.Pending));
            task.GetAwaiter().GetResult();
        }

        private static TError Fail<TError>(UniTask task) where TError : Exception
        {
            Assert.That(task.Status, Is.Not.EqualTo(UniTaskStatus.Pending));
            return Assert.Throws<TError>(() => task.GetAwaiter().GetResult());
        }

        private sealed class ControlledBackend : AddressableSceneLoader.IBackend
        {
            private readonly Dictionary<string, UniTaskCompletionSource<AddressableSceneLoader.ILoadedScene>> _pending = new();

            public int Loads { get; private set; }
            public ControlledScene ActiveScene { get; set; }

            public UniTask<AddressableSceneLoader.ILoadedScene> LoadAsync(string address)
            {
                Loads++;
                var completion = new UniTaskCompletionSource<AddressableSceneLoader.ILoadedScene>();
                _pending.Add(address, completion);
                return completion.Task;
            }

            public ControlledScene CompleteLoad(string address, ControlledScene scene = null)
            {
                scene ??= new ControlledScene(this);
                var completion = _pending[address];
                _pending.Remove(address);
                completion.TrySetResult(scene);
                return scene;
            }

            public void FailLoad(string address, Exception error)
            {
                var completion = _pending[address];
                _pending.Remove(address);
                completion.TrySetException(error);
            }
        }

        private sealed class ControlledScene : AddressableSceneLoader.ILoadedScene
        {
            private readonly ControlledBackend _backend;
            private UniTaskCompletionSource _unloadGate;

            public bool IsLoaded { get; private set; } = true;
            public bool RejectUnload { get; set; }
            public bool RejectActivation { get; set; }
            public int UnloadAttempts { get; private set; }
            public int Releases { get; private set; }

            public ControlledScene(ControlledBackend backend) => _backend = backend;

            public bool SetActive()
            {
                if (RejectActivation)
                    return false;

                _backend.ActiveScene = this;
                return true;
            }

            public async UniTask UnloadAsync()
            {
                UnloadAttempts++;
                if (_unloadGate != null)
                    await _unloadGate.Task;

                if (RejectUnload)
                    throw new InvalidOperationException("Scene unload failed.");

                IsLoaded = false;
                Releases++;
            }

            public void DelayUnload() => _unloadGate = new UniTaskCompletionSource();

            public void CompleteUnload()
            {
                var gate = _unloadGate;
                _unloadGate = null;
                gate.TrySetResult();
            }

            public void MarkExternallyUnloaded() => IsLoaded = false;
        }
    }
}
