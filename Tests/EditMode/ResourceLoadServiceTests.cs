using System;
using System.Collections;
using Core.ResourceLoader;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.TestTools;

namespace Core.Tests.EditMode
{
    public class ResourceLoadServiceTests
    {
        private string _key;
        private ControlledProvider _provider;
        private ResourceLocationMap _locator;

        [SetUp]
        public void SetUp()
        {
            var initialization = Addressables.InitializeAsync(autoReleaseHandle: false);
            Assert.That(initialization.WaitForCompletion(), Is.Not.Null);
            Addressables.Release(initialization);
            _key = Guid.NewGuid().ToString("N");
            _provider = new ControlledProvider(_key);
            _locator = new ResourceLocationMap(_key);
            _locator.Add(_key, new ResourceLocationBase(_key, _key, _provider.ProviderId, typeof(string)));
            Addressables.ResourceManager.ResourceProviders.Add(_provider);
            Addressables.AddResourceLocator(_locator);
        }

        [TearDown]
        public void TearDown()
        {
            Addressables.RemoveResourceLocator(_locator);
            Addressables.ResourceManager.ResourceProviders.Remove(_provider);
        }

        [UnityTest]
        public IEnumerator AddressablesReusesPendingAndReadyResourceUntilBothOwnersReleaseIt()
        {
            using var service = new ResourcesLoadService();
            using var first = new Lifetime();
            using var second = new Lifetime();

            var initial = service.LoadAsync<string>(_key, first);
            var joined = service.LoadAsync<string>(new AssetReference(_key), first);
            Assert.That(_provider.Loads, Is.EqualTo(1));
            Assert.That(joined.Status, Is.EqualTo(UniTaskStatus.Pending));

            const string asset = "Resource";
            _provider.Pending.Complete(asset, true, null);
            yield return WaitForCompletion(initial, joined);
            Assert.That(initial.GetAwaiter().GetResult(), Is.SameAs(asset));
            Assert.That(joined.GetAwaiter().GetResult(), Is.SameAs(asset));
            Assert.That(service.LoadAsync<string>(_key, first).GetAwaiter().GetResult(), Is.SameAs(asset));

            var ownLoad = service.LoadAsync<string>(_key, second);
            yield return WaitForCompletion(ownLoad);
            Assert.That(ownLoad.GetAwaiter().GetResult(), Is.SameAs(asset));
            Assert.That(_provider.Loads, Is.EqualTo(1));

            first.Dispose();
            yield return null;
            yield return null;
            Assert.That(_provider.Releases, Is.Zero);

            second.Dispose();
            for (var frame = 0; frame < 30 && _provider.Releases == 0; frame++)
            {
                yield return null;
            }
            Assert.That(_provider.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator EndingLifetimeCancelsItsWaitersAndKeepsAnotherOwner()
        {
            using var service = new ResourcesLoadService();
            using var ended = new Lifetime();
            using var remaining = new Lifetime();
            var initial = service.LoadAsync<string>(_key, ended);
            var joined = service.LoadAsync<string>(_key, ended);
            var ongoing = service.LoadAsync<string>(_key, remaining);

            var timeout = TimeSpan.FromSeconds(5);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var cancel = System.Threading.Tasks.Task.Run(ended.Dispose);
            while (!cancel.IsCompleted && elapsed.Elapsed < timeout)
            {
                yield return null;
            }
            Assert.That(cancel.IsCompleted, Is.True, $"Disposing the lifetime did not complete within {timeout}.");
            Assert.That(cancel.IsCompletedSuccessfully, Is.True, $"Disposal task status: {cancel.Status}; exception: {cancel.Exception}");
            Assert.Catch<OperationCanceledException>(() => initial.GetAwaiter().GetResult());
            Assert.Catch<OperationCanceledException>(() => joined.GetAwaiter().GetResult());
            Assert.That(ongoing.Status, Is.EqualTo(UniTaskStatus.Pending));

            _provider.Pending.Complete("Ready", true, null);
            yield return WaitForCompletion(ongoing);
            Assert.That(ongoing.GetAwaiter().GetResult(), Is.EqualTo("Ready"));
        }

        [UnityTest]
        public IEnumerator FailedLoadCanBeRetriedBySameLifetime()
        {
            using var service = new ResourcesLoadService();
            using var lifetime = new Lifetime();
            var savedHandler = ResourceManager.ExceptionHandler;
            ResourceManager.ExceptionHandler = (_, _) => { };
            try
            {
                var initial = service.LoadAsync<string>(_key, lifetime);
                var joined = service.LoadAsync<string>(_key, lifetime);
                Assert.That(_provider.Loads, Is.EqualTo(1));
                _provider.Pending.Complete<string>(null, false, new InvalidOperationException("Could not load test asset."));

                yield return WaitForCompletion(initial, joined);
                Assert.That(() => initial.GetAwaiter().GetResult(), Throws.Exception);
                Assert.That(() => joined.GetAwaiter().GetResult(), Throws.Exception);

                var retry = service.LoadAsync<string>(_key, lifetime);
                Assert.That(_provider.Loads, Is.EqualTo(2));
                _provider.Pending.Complete("Ready", true, null);
                yield return WaitForCompletion(retry);
                Assert.That(retry.GetAwaiter().GetResult(), Is.EqualTo("Ready"));
            }
            finally
            {
                ResourceManager.ExceptionHandler = savedHandler;
            }
        }

        private static IEnumerator WaitForCompletion(params UniTask<string>[] tasks)
        {
            foreach (var task in tasks)
            {
                for (var frame = 0; frame < 30 && task.Status == UniTaskStatus.Pending; frame++)
                {
                    yield return null;
                }
                Assert.That(task.Status, Is.Not.EqualTo(UniTaskStatus.Pending));
            }
        }

        private sealed class ControlledProvider : ResourceProviderBase
        {
            public ControlledProvider(string id) => m_ProviderId = id;

            public ProvideHandle Pending { get; private set; }
            public int Loads { get; private set; }
            public int Releases { get; private set; }

            public override void Provide(ProvideHandle handle)
            {
                Loads++;
                Pending = handle;
            }

            public override void Release(IResourceLocation location, object asset) => Releases++;
        }
    }
}
