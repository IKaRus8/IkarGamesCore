using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Core.ResourceLoader;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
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
        public IEnumerator EndingParentOnBackgroundThreadCancelsChildLoadAndKeepsIndependentOwner()
        {
            using var service = new ResourcesLoadService();
            using var parent = new Lifetime();
            using var child = Lifetime.CreateChild(parent);
            using var independent = new Lifetime();
            var childLoad = service.LoadAsync<string>(_key, child);
            var independentLoad = service.LoadAsync<string>(_key, independent);
            var ended = child.WaitForEnd();
            Assert.That(child.IsOngoing, Is.True);
            Assert.That(ended.Status, Is.EqualTo(UniTaskStatus.Pending));

            var timeout = TimeSpan.FromSeconds(5);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var disposeParent = Task.Run(parent.Dispose);
            while (!disposeParent.IsCompleted && elapsed.Elapsed < timeout)
                yield return null;

            Assert.That(disposeParent.IsCompletedSuccessfully, Is.True, $"Disposal task status: {disposeParent.Status}");
            for (var frame = 0; frame < 30 && ended.Status == UniTaskStatus.Pending; frame++)
                yield return null;

            Assert.That(ended.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            ended.GetAwaiter().GetResult();
            Assert.That(child.IsOngoing, Is.False);
            Assert.That(child.CancellationToken.IsCancellationRequested, Is.True);
            Assert.Catch<OperationCanceledException>(() => childLoad.GetAwaiter().GetResult());
            Assert.That(independent.IsOngoing, Is.True);
            Assert.That(independentLoad.Status, Is.EqualTo(UniTaskStatus.Pending));

            _provider.Pending.Complete("Ready", true, null);
            yield return WaitForCompletion(independentLoad);
            Assert.That(independentLoad.GetAwaiter().GetResult(), Is.EqualTo("Ready"));
            Assert.That(_provider.Releases, Is.Zero);
        }

        [Test]
        public void DisposingChildTwiceLeavesParentAndSiblingOngoing()
        {
            using var parent = new Lifetime();
            using var child = Lifetime.CreateChild(parent);
            using var sibling = Lifetime.CreateChild(parent);
            var cancellations = 0;
            using var registration = child.CancellationToken.Register(() => cancellations++);

            child.Dispose();
            child.Dispose();

            Assert.That(cancellations, Is.EqualTo(1));
            Assert.That(child.IsOngoing, Is.False);
            Assert.That(child.WaitForEnd().Status, Is.EqualTo(UniTaskStatus.Succeeded));
            Assert.That(parent.IsOngoing, Is.True);
            Assert.That(parent.CancellationToken.IsCancellationRequested, Is.False);
            Assert.That(sibling.IsOngoing, Is.True);

            parent.Dispose();
            Assert.That(cancellations, Is.EqualTo(1));
            Assert.That(sibling.IsOngoing, Is.False);
            using var lateChild = Lifetime.CreateChild(parent);
            Assert.That(lateChild.IsOngoing, Is.False);
            Assert.That(lateChild.CancellationToken.IsCancellationRequested, Is.True);
        }

        [UnityTest]
        public IEnumerator WaitForEndAndResourceReleaseWaitForCancellationCallbacks()
        {
            using var service = new ResourcesLoadService();
            using var lifetime = new Lifetime();
            var load = service.LoadAsync<string>(_key, lifetime);
            _provider.Pending.Complete("Ready", true, null);
            yield return WaitForCompletion(load);
            Assert.That(load.GetAwaiter().GetResult(), Is.EqualTo("Ready"));

            var callbackEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseCallback = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = lifetime.CancellationToken.Register(() =>
            {
                callbackEntered.TrySetResult(true);
                releaseCallback.Task.GetAwaiter().GetResult();
            });
            var earlyWaiter = lifetime.WaitForEnd();
            var dispose = Task.Run(lifetime.Dispose);
            var lateWaiter = UniTask.CompletedTask;
            var timeout = TimeSpan.FromSeconds(5);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (!callbackEntered.Task.IsCompleted && elapsed.Elapsed < timeout)
                    yield return null;

                Assert.That(callbackEntered.Task.IsCompleted, Is.True);
                Assert.That(lifetime.IsOngoing, Is.False);
                lateWaiter = lifetime.WaitForEnd();
                Assert.Catch<OperationCanceledException>(() => service.LoadAsync<string>(_key, lifetime).GetAwaiter().GetResult());
                Assert.That(_provider.Loads, Is.EqualTo(1));

                yield return null;
                yield return null;
                Assert.That(earlyWaiter.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(lateWaiter.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(_provider.Releases, Is.Zero);
            }
            finally
            {
                releaseCallback.TrySetResult(true);
            }

            elapsed.Restart();
            while ((!dispose.IsCompleted || earlyWaiter.Status == UniTaskStatus.Pending ||
                    lateWaiter.Status == UniTaskStatus.Pending || _provider.Releases == 0) && elapsed.Elapsed < timeout)
                yield return null;

            Assert.That(dispose.IsCompletedSuccessfully, Is.True);
            Assert.That(earlyWaiter.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            Assert.That(lateWaiter.Status, Is.EqualTo(UniTaskStatus.Succeeded));
            earlyWaiter.GetAwaiter().GetResult();
            lateWaiter.GetAwaiter().GetResult();
            Assert.That(_provider.Releases, Is.EqualTo(1));

            lifetime.Dispose();
            service.Dispose();
            Assert.That(_provider.Releases, Is.EqualTo(1));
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

        [UnityTest]
        public IEnumerator ConversionReturnsCopiedDataAndReleasesTheAssetOnce()
        {
            using var service = new ResourcesLoadService();
            var conversion = service.LoadAndConvertAsync<string, int>(_key, asset =>
            {
                Assert.That(_provider.Releases, Is.Zero);
                return asset.Length;
            });

            _provider.Pending.Complete("Resource", true, null);
            yield return WaitForCompletion(conversion);
            Assert.That(conversion.GetAwaiter().GetResult(), Is.EqualTo(8));
            Assert.That(_provider.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ConversionExceptionIsPropagatedAndReleasesTheAssetOnce()
        {
            using var service = new ResourcesLoadService();
            var expected = new FormatException("Malformed resource.");
            var conversion = service.LoadAndConvertAsync<string, int>(new AssetReference(_key), _ => throw expected);

            _provider.Pending.Complete("Resource", true, null);
            yield return WaitForCompletion(conversion);
            Assert.That(Assert.Throws<FormatException>(() => conversion.GetAwaiter().GetResult()), Is.SameAs(expected));
            Assert.That(_provider.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CancellationStopsConversionBeforeTheAssetLoadsAndReleasesItOnce()
        {
            using var service = new ResourcesLoadService();
            using var cancellation = new CancellationTokenSource();
            var conversion = service.LoadAndConvertAsync<string, int>(
                _key, _ => throw new AssertionException("An aborted load must skip conversion."), cancellation.Token);
            Assert.That(_provider.Loads, Is.EqualTo(1));

            var cancel = Task.Run(cancellation.Cancel);
            try
            {
                yield return WaitFor(() => cancel.IsCompleted, "Cancelling the load took too long.");
                cancel.GetAwaiter().GetResult();
                yield return WaitForCompletion(conversion);
                var exception = Assert.Catch<OperationCanceledException>(() => conversion.GetAwaiter().GetResult());
                Assert.That(exception.CancellationToken, Is.EqualTo(cancellation.Token));
            }
            finally
            {
                _provider.Pending.Complete("Resource", true, null);
            }

            yield return WaitFor(() => _provider.Releases > 0, "The late asset was not released.");
            Assert.That(_provider.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ConversionRejectsTheLoadedUnityObjectAndReleasesItOnce()
        {
            using var service = new ResourcesLoadService();
            var key = $"{_key}-object";
            _locator.Add(key, new ResourceLocationBase(key, key, _provider.ProviderId, typeof(TextAsset)));
            var asset = new TextAsset("Resource");
            try
            {
                var conversion = service.LoadAndConvertAsync<TextAsset, object>(key, loaded => loaded);

                _provider.Pending.Complete(asset, true, null);
                yield return WaitForCompletion(conversion);
                Assert.Throws<InvalidOperationException>(() => conversion.GetAwaiter().GetResult());
                Assert.That(_provider.Releases, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        [UnityTest]
        public IEnumerator CopiedDataOutlivesItsBundleAndLifetimeKeepsTheReloadedAssetAlive()
        {
            const string bundleName = "resource-copy.bundle";
            const string sourceFile = "source.txt";
            const string payload = "Bundle resource";
            var fixtureName = $"igc15-{_key}";
            var assetFolder = $"Assets/{fixtureName}";
            var assetPath = $"{assetFolder}/{sourceFile}";
            var bundleDirectory = Path.Combine(Path.GetTempPath(), fixtureName);
            var bundlePath = Path.Combine(bundleDirectory, bundleName);
            var assetProvider = new BundledAssetProvider();
            assetProvider.Initialize($"{fixtureName}-asset-provider", null);
            var bundleProvider = new TestAssetBundleProvider();
            bundleProvider.Initialize($"{fixtureName}-bundle-provider", null);
            var locator = new ResourceLocationMap(fixtureName);
            var providers = Addressables.ResourceManager.ResourceProviders;

            try
            {
                AssetDatabase.CreateFolder("Assets", fixtureName);
                File.WriteAllText(Path.Combine(Application.dataPath, fixtureName, sourceFile), payload);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                Directory.CreateDirectory(bundleDirectory);
                var build = new AssetBundleBuild
                {
                    assetBundleName = bundleName,
                    assetNames = new[] { assetPath },
                    addressableNames = new[] { fixtureName }
                };
                var manifest = BuildPipeline.BuildAssetBundles(bundleDirectory, new[] { build },
                    BuildAssetBundleOptions.None, EditorUserBuildSettings.activeBuildTarget);
                Assert.That(manifest != null, Is.True, "The temporary test bundle did not build.");

                var bundle = new ResourceLocationBase(bundleName, bundlePath, bundleProvider.ProviderId,
                    typeof(IAssetBundleResource))
                {
                    Data = new AssetBundleRequestOptions { BundleName = bundleName }
                };
                locator.Add(fixtureName, new ResourceLocationBase(fixtureName, fixtureName, assetProvider.ProviderId,
                    typeof(TextAsset), bundle));
                providers.Add(bundleProvider);
                providers.Add(assetProvider);
                Addressables.AddResourceLocator(locator);

                using var service = new ResourcesLoadService();
                TextAsset original = null;
                var conversion = service.LoadAndConvertAsync<TextAsset, (string Text, int ByteCount)>(fixtureName, asset =>
                {
                    original = asset;
                    return (asset.text, asset.bytes.Length);
                });
                yield return WaitFor(() => conversion.Status != UniTaskStatus.Pending, "Asset conversion did not finish.");
                var model = conversion.GetAwaiter().GetResult();
                yield return WaitFor(() => original == null, "The converted asset survived its bundle unload.");
                Assert.That(model.Text, Is.EqualTo(payload));
                Assert.That(model.ByteCount, Is.EqualTo(payload.Length));

                using var lifetime = new Lifetime();
                var loading = service.LoadAsync<TextAsset>(fixtureName, lifetime);
                yield return WaitFor(() => loading.Status != UniTaskStatus.Pending, "The asset did not reload.");
                var liveAsset = loading.GetAwaiter().GetResult();
                yield return null;
                Assert.That(liveAsset != null, Is.True);
                Assert.That(liveAsset.text, Is.EqualTo(payload));

                lifetime.Dispose();
                yield return WaitFor(() => liveAsset == null, "The lifetime ended without unloading the asset.");
            }
            finally
            {
                TestAssetBundleProvider.FinishUnload(bundlePath);
                Addressables.RemoveResourceLocator(locator);
                providers.Remove(assetProvider);
                providers.Remove(bundleProvider);
                AssetDatabase.DeleteAsset(assetFolder);
                if (Directory.Exists(bundleDirectory))
                {
                    Directory.Delete(bundleDirectory, recursive: true);
                }
            }
        }

        private static IEnumerator WaitFor(Func<bool> finished, string failure)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var timeout = TimeSpan.FromSeconds(10);
            while (!finished() && elapsed.Elapsed < timeout)
            {
                yield return null;
            }

            Assert.That(finished(), Is.True, failure);
        }

        private sealed class TestAssetBundleProvider : AssetBundleProvider
        {
            public static void FinishUnload(string path)
            {
                if (UnloadingBundles.TryGetValue(path, out var unload))
                {
                    unload.WaitForCompletion();
                }
            }
        }

        private static IEnumerator WaitForCompletion<T>(params UniTask<T>[] tasks)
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
