using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Core.Pools;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Core.ScreenManager;
using Core.ScreenManager.Interfaces;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Zenject;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;
using ScreenStore = Core.ScreenManager.ScreenManager;

namespace Core.Tests.EditMode
{
    public sealed class ResourceAndNavigationTests
    {
        [Test]
        public void DisposingLifetimeTwiceCancelsCapturedTokenOnce()
        {
            using var lifetime = new Lifetime();
            var token = lifetime.CancellationToken;
            var cancellations = 0;
            using var registration = token.Register(() => cancellations++);

            lifetime.Dispose();
            lifetime.Dispose();

            Assert.That(token.IsCancellationRequested, Is.True);
            Assert.That(lifetime.IsOngoing, Is.False);
            Assert.That(cancellations, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ResourceLoadValidatesOwnerAndServiceBeforeAddressables(bool useKey)
        {
            using var service = new ResourcesLoadService();
            using var expired = new Lifetime();
            using var active = new Lifetime();
            expired.Dispose();
            var asset = new AssetReference("test-guid");

            UniTask<GameObject> Load(ILifetime lifetime) => useKey
                ? service.LoadAsync<GameObject>("test-key", lifetime)
                : service.LoadAsync<GameObject>(asset, lifetime);

            Assert.Throws<ArgumentNullException>(() => Load(null).GetAwaiter().GetResult());
            Assert.Catch<OperationCanceledException>(() => Load(expired).GetAwaiter().GetResult());

            service.Dispose();
            LogAssert.Expect(LogType.Error, new Regex(@"ResourcesLoadService\.LoadAsync ignored: service is disposed"));
            Assert.Throws<ObjectDisposedException>(() => Load(active).GetAwaiter().GetResult());
        }

        [Test]
        public void PendingPoolRequestsCancelSeparatelyAndRemainingRequestGetsLoadFailure()
        {
            var parent = new GameObject("Pool Test Parent");
            var resources = new ControlledPrefabLoad();
            try
            {
                using var lifetime = new Lifetime();
                using var cancelled = new CancellationTokenSource();
                using var other = new CancellationTokenSource();
                using var pool = MakePool(resources);
                pool.Init(0, parent.transform, lifetime);

                var first = pool.SpawnAsync(cancelled.Token);
                var second = pool.SpawnAsync(other.Token);
                Assert.That(resources.Calls, Is.EqualTo(1));
                Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

                cancelled.Cancel();

                Assert.That(Assert.Catch<OperationCanceledException>(() => first.GetAwaiter().GetResult()).CancellationToken,
                    Is.EqualTo(cancelled.Token));
                Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

                var error = new InvalidOperationException("test prefab failure");
                LogAssert.Expect(LogType.Exception, new Regex("InvalidOperationException: test prefab failure"));
                resources.Completion.TrySetException(error);

                Assert.That(Assert.Throws<InvalidOperationException>(() => second.GetAwaiter().GetResult()),
                    Is.SameAs(error));
                Assert.That(other.IsCancellationRequested, Is.False);
                Assert.That(parent.transform.childCount, Is.Zero);
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void EndingPoolLifetimeCancelsPendingRequestAndIgnoresLatePrefab()
        {
            var parent = new GameObject("Pool Test Parent");
            var prefab = new GameObject("Late Prefab");
            var resources = new ControlledPrefabLoad();
            try
            {
                using var lifetime = new Lifetime();
                using var pool = MakePool(resources);
                pool.Init(0, parent.transform, lifetime);
                var pending = pool.SpawnAsync(CancellationToken.None);
                Assert.That(resources.Calls, Is.EqualTo(1));
                Assert.That(pending.Status, Is.EqualTo(UniTaskStatus.Pending));

                lifetime.Dispose();

                Assert.That(pending.Status, Is.EqualTo(UniTaskStatus.Canceled));
                Assert.Catch<OperationCanceledException>(() => pending.GetAwaiter().GetResult());
                Assert.That(resources.Completion.TrySetResult(prefab), Is.True);
                Assert.That(parent.transform.childCount, Is.Zero);
                Assert.Catch<OperationCanceledException>(() =>
                    pool.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult());
                Assert.That(parent.transform.childCount, Is.Zero);
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.DestroyImmediate(prefab);
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void EmptyScreenHistoryRejectsShowWithoutContainerOrWithCancelledToken()
        {
            var resources = new ControlledPrefabLoad();
            using var screens = new ScreenStore(resources, new ScreenContainerProvider());
            var definition = new ScreenDefinition<IBaseScreen>("test-screen");

            Assert.That(screens.GetSnapshot(), Is.Empty);
            Assert.That(screens.Back(), Is.False);
            Assert.Throws<InvalidOperationException>(() => screens.AcquireInputBlock());
            Assert.Throws<InvalidOperationException>(() => screens.ShowAsync(definition).GetAwaiter().GetResult());
            Assert.Catch<OperationCanceledException>(() =>
                screens.ShowAsync(definition, new CancellationToken(canceled: true)).GetAwaiter().GetResult());

            Assert.That(screens.GetSnapshot(), Is.Empty);
            Assert.That(resources.Calls, Is.Zero);
        }

        [Test]
        public void InputBlock_UsesOverlayAndSurvivesCloseAllUntilLastLeaseIsReleased()
        {
            var canvas = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            try
            {
                var (provider, parent, occupiedBlocker) = RegisterScreens(canvas.transform);
                using var screens = new ScreenStore(new ControlledPrefabLoad(), provider);
                using var first = screens.AcquireInputBlock();
                using var second = screens.AcquireInputBlock();
                var barrier = parent.GetComponentsInChildren<Canvas>().Single();
                var barrierRaycaster = barrier.GetComponent<GraphicRaycaster>();
                Assert.That(barrier.overrideSorting, Is.True);
                Assert.That(barrier.sortingOrder, Is.EqualTo(short.MaxValue));
                Assert.That(barrier.GetComponent<Image>().raycastTarget, Is.True);
                Assert.That(barrier.GetComponent<Image>().canvasRenderer.cullTransparentMesh, Is.False);
                Assert.That(occupiedBlocker.activeSelf, Is.False);
                Assert.That(barrierRaycaster.enabled, Is.True);

                screens.CloseAll();
                first.Dispose();
                first.Dispose();
                Assert.That(barrierRaycaster.enabled, Is.True);

                second.Dispose();
                Assert.That(barrierRaycaster.enabled, Is.False);
                Assert.That(barrier.gameObject.activeSelf, Is.True);
                Assert.That(screens.GetSnapshot(), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void PopupDimmer_UsesTheBlockerAndClearsWhenTheScreenHistoryCloses()
        {
            var canvas = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            try
            {
                canvas.GetComponent<Canvas>().sortingOrder = 10;
                var (provider, _, blocker) = RegisterScreens(canvas.transform);
                using var screens = new ScreenStore(new ControlledPrefabLoad(), provider);
                var setBlocker = typeof(ScreensContainer).GetMethod("SetBlocker",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                var graphic = blocker.GetComponent<Graphic>();
                var layer = blocker.GetComponent<Canvas>();

                setBlocker.Invoke(provider.CurrentContainer, new object[] { true, null });
                Assert.That(blocker.activeSelf, Is.True);
                Assert.That(graphic.color, Is.EqualTo(Color.clear));
                Assert.That(layer.sortingOrder, Is.EqualTo(10));

                setBlocker.Invoke(provider.CurrentContainer, new object[] { true, 13 });
                Assert.That(blocker.activeSelf, Is.True);
                Assert.That(graphic.color.a, Is.InRange(0.35f, 0.65f));
                Assert.That(layer.sortingOrder, Is.EqualTo(13));
                Assert.That(graphic.raycastTarget, Is.True);
                Assert.That(blocker.GetComponent<GraphicRaycaster>().enabled, Is.True);

                screens.CloseAll();
                Assert.That(blocker.activeSelf, Is.False);
                Assert.That(graphic.color, Is.EqualTo(Color.clear));
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void PopupBlur_LateAndNestedRegistrationsRestorePreviousFiltersOnUnregisterAndDispose()
        {
            using var screens = new ScreenStore(new ControlledPrefabLoad(), new ScreenContainerProvider());
            IPopupBackdropState backdrop = screens;
            Assert.That(backdrop.IsActive, Is.False);
            var parent = new VisualElement();
            var child = new VisualElement();
            parent.Add(child);
            var contrast = new FilterFunction(FilterFunctionType.Contrast);
            contrast.AddParameter(new FilterParameter(0.8f));
            child.style.filter = new StyleList<FilterFunction>(new List<FilterFunction> { contrast });
            using var childRegistration = screens.RegisterSceneInputRoot(child);

            // В Edit Mode изолируем переход слоя. Реальный стек окон проверяет SceneFlowPlayModeTests.
            var input = typeof(ScreenStore).GetField("_input", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(screens);
            var setBlur = input.GetType().GetMethod("SetPopupBlur");
            setBlur.Invoke(input, new object[] { true });
            setBlur.Invoke(input, new object[] { true });
            Assert.That(backdrop.IsActive, Is.True);
            Assert.That(child.style.filter.value.Select(f => f.type),
                Is.EqualTo(new[] { FilterFunctionType.Contrast, FilterFunctionType.Blur }));
            Assert.That(child.enabledSelf, Is.True);

            using var parentRegistration = screens.RegisterSceneInputRoot(parent);
            Assert.That(parent.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(child.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
            parentRegistration.Dispose();
            Assert.That(backdrop.IsActive, Is.True);
            Assert.That(parent.style.filter.value, Is.Null.Or.Empty);
            Assert.That(child.style.filter.value.Last().type, Is.EqualTo(FilterFunctionType.Blur));

            setBlur.Invoke(input, new object[] { false });
            Assert.That(backdrop.IsActive, Is.False);
            Assert.That(child.style.filter.value.Single().GetParameter(0).floatValue, Is.EqualTo(0.8f));
            setBlur.Invoke(input, new object[] { true });
            screens.Dispose();
            Assert.That(backdrop.IsActive, Is.False);
            Assert.That(child.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
        }

        [Test]
        public void InputBlock_SceneRootsKeepEnabledStateAndStopReceivingChangesAfterUnregister()
        {
            var canvas = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            try
            {
                var (provider, _, _) = RegisterScreens(canvas.transform);
                using var screens = new ScreenStore(new ControlledPrefabLoad(), provider);
                var enabled = new VisualElement();
                var disabled = new VisualElement();
                disabled.SetEnabled(false);
                var detached = new VisualElement();
                using var enabledRegistration = screens.RegisterSceneInputRoot(enabled);
                using var disabledRegistration = screens.RegisterSceneInputRoot(disabled);
                using var detachedRegistration = screens.RegisterSceneInputRoot(detached);

                using var first = screens.AcquireInputBlock();
                using var second = screens.AcquireInputBlock();
                Assert.That(((IPopupBackdropState)screens).IsActive, Is.False);
                Assert.That(enabled.enabledSelf, Is.False);
                Assert.That(disabled.enabledSelf, Is.False);
                Assert.That(detached.enabledSelf, Is.False);
                var late = new VisualElement();
                using var lateRegistration = screens.RegisterSceneInputRoot(late);
                Assert.That(late.enabledSelf, Is.False);

                detachedRegistration.Dispose();
                Assert.That(detached.enabledSelf, Is.True);
                using var reattached = screens.RegisterSceneInputRoot(detached);
                Assert.That(detached.enabledSelf, Is.False);

                detachedRegistration.Dispose();
                first.Dispose();
                first.Dispose();
                Assert.That(enabled.enabledSelf, Is.False);
                Assert.That(detached.enabledSelf, Is.False);
                Assert.That(late.enabledSelf, Is.False);

                second.Dispose();
                Assert.That(enabled.enabledSelf, Is.True);
                Assert.That(disabled.enabledSelf, Is.False);
                Assert.That(detached.enabledSelf, Is.True);
                Assert.That(late.enabledSelf, Is.True);

                reattached.Dispose();
                using var next = screens.AcquireInputBlock();
                reattached.Dispose();
                Assert.That(enabled.enabledSelf, Is.False);
                Assert.That(detached.enabledSelf, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        private static (ScreenContainerProvider Provider, GameObject Parent, GameObject Blocker) RegisterScreens(Transform root)
        {
            var parent = MakeUiChild(root, "Screens", typeof(ScreensContainer));
            var active = MakeUiChild(parent.transform, "Windows");
            var blocker = MakeUiChild(parent.transform, "Occupied History", typeof(Image));
            var container = parent.GetComponent<ScreensContainer>();
            using var references = new SerializedObject(container);
            references.FindProperty("_activeScreenContainer").objectReferenceValue = active.transform;
            references.FindProperty("_blocker").objectReferenceValue = blocker;
            references.ApplyModifiedPropertiesWithoutUndo();

            var provider = new ScreenContainerProvider();
            var dependencies = new DiContainer();
            dependencies.BindInstance(provider);
            dependencies.Inject(container);
            typeof(ScreensContainer).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(container, null);
            return (provider, parent, blocker);
        }

        private static GameObject MakeUiChild(Transform parent, string name, params Type[] components)
        {
            var child = new GameObject(name, components.Prepend(typeof(RectTransform)).ToArray());
            child.transform.SetParent(parent, false);
            return child;
        }

        private static PoolController<Transform> MakePool(IResourceLoadService resources) =>
            new(new DiContainer(), resources, new AssetReference("test-guid"));

        private sealed class ControlledPrefabLoad : IResourceLoadService
        {
            public UniTaskCompletionSource<GameObject> Completion { get; } = new();
            public int Calls { get; private set; }

            public async UniTask<T> LoadAsync<T>(AssetReference assetReference, ILifetime lifetime)
            {
                Calls++;
                return (T)(object)await Completion.Task;
            }

            public UniTask<T> LoadAsync<T>(string key, ILifetime lifetime) => Unexpected<T>();
            public UniTask<T> LoadWithComponentAsync<T>(AssetReference assetReference, ILifetime lifetime)
                where T : Component => Unexpected<T>();
            public UniTask<T> LoadWithComponentAsync<T>(string key, ILifetime lifetime)
                where T : Component => Unexpected<T>();
            public UniTask<T> LoadAndReleaseAsync<T>(string key) => Unexpected<T>();
            public UniTask<T> LoadAndReleaseAsync<T>(AssetReference assetReference) => Unexpected<T>();

            private UniTask<T> Unexpected<T>()
            {
                Calls++;
                throw new AssertionException("Unexpected resource loading route.");
            }
        }
    }
}
