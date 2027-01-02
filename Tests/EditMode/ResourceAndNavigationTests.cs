using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Core.Events;
using Core.Pools;
using Core.Pools.Interfaces;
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
using UnityEngine.UIElements;
using Zenject;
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
                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
                Assert.That(lifetime.IsOngoing, Is.True);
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
                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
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

        [UnityTest]
        public IEnumerator ReplacingPoolDestroysIssuedAndWarmedInstancesBeforeReleasingPrefab()
        {
            yield return new EnterPlayMode();

            var parent = new GameObject("Pool Test Parent");
            var foreign = new GameObject("Unrelated Child");
            foreign.transform.SetParent(parent.transform);
            var prefab = new GameObject("Pool Prefab");
            var resources = new ControlledPrefabLoad();

            try
            {
                using var lifetime = new Lifetime();
                using var oldPool = MakePool(resources);
                oldPool.Init(2, parent.transform, lifetime);
                var pending = oldPool.SpawnAsync(CancellationToken.None);
                Assert.That(resources.Completion.TrySetResult(prefab), Is.True);
                var deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (pending.Status == UniTaskStatus.Pending && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                }

                Assert.That(pending.Status, Is.EqualTo(UniTaskStatus.Succeeded));
                var issued = pending.GetAwaiter().GetResult();
                var warmed = parent.transform.Cast<Transform>().Single(child => child != issued && child != foreign.transform);
                Assert.That(issued.gameObject.activeSelf, Is.True);
                Assert.That(warmed.gameObject.activeSelf, Is.False);
                using var cancelled = new CancellationTokenSource();
                var probe = warmed.gameObject.AddComponent<PoolEnableProbe>();
                probe.Enabled = cancelled.Cancel;
                var cancelledSpawn = Assert.Catch<OperationCanceledException>(() =>
                    oldPool.SpawnAsync(cancelled.Token).GetAwaiter().GetResult());
                Assert.That(cancelledSpawn.CancellationToken, Is.EqualTo(cancelled.Token));
                Assert.That(warmed.gameObject.activeSelf, Is.False);
                probe.Enabled = null;
                var reused = oldPool.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult();
                Assert.That(reused, Is.SameAs(warmed));
                oldPool.Despawn(reused);

                Assert.That(resources.PrefabOwner, Is.Not.SameAs(lifetime));
                Assert.That(resources.PrefabOwner.IsOngoing, Is.True);

                oldPool.Despawn(foreign.transform);
                oldPool.Dispose();
                Assert.That(resources.PrefabOwner.IsOngoing, Is.True);
                Assert.That(lifetime.IsOngoing, Is.True);

                var replacementResources = new ControlledPrefabLoad();
                using var replacement = MakePool(replacementResources);
                replacement.Init(0, parent.transform, lifetime);
                Assert.That(replacementResources.Completion.TrySetResult(prefab), Is.True);
                var current = replacement.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult();

                deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (resources.PrefabOwner.IsOngoing && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                }

                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
                Assert.That(issued == null && warmed == null, Is.True);
                Assert.That(foreign.activeSelf, Is.True);
                Assert.That(current.gameObject.activeSelf, Is.True);
                Assert.That(replacementResources.PrefabOwner.IsOngoing, Is.True);
                Assert.That(parent.transform.Cast<Transform>(), Is.EquivalentTo(new[] { foreign.transform, current }));
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.Destroy(parent);
                Object.Destroy(prefab);
            }
        }

        [Test]
        public void DisposingPoolTwiceDestroysNestedComponentCloneAndReleasesOnlyItsPrefab()
        {
            var parent = new GameObject("Pool Test Parent");
            var prefab = new GameObject("Pool Prefab");
            var child = new GameObject("Nested Component");
            child.transform.SetParent(prefab.transform);
            child.AddComponent<NavigationTestView>();
            var resources = new ControlledPrefabLoad();

            try
            {
                using var lifetime = new Lifetime();
                using IPoolController<NavigationTestView> pool =
                    new PoolController<NavigationTestView>(new DiContainer(), resources, new AssetReference("test-guid"));
                pool.Init(0, parent.transform, lifetime);
                Assert.That(resources.Completion.TrySetResult(prefab), Is.True);
                var item = pool.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult();
                var root = item.transform.parent;
                var cancellations = 0;
                using var observation = resources.PrefabOwner.CancellationToken.Register(() => cancellations++);

                pool.Dispose();
                pool.Dispose();

                Assert.That(item == null && root == null, Is.True);
                Assert.That(parent.transform.childCount, Is.Zero);
                Assert.That(cancellations, Is.EqualTo(1));
                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
                Assert.That(lifetime.IsOngoing, Is.True);
                Assert.Throws<ObjectDisposedException>(() => pool.Init(0, parent.transform, lifetime));
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(prefab);
            }
        }

        [Test]
        public void SpawnWithMissingInjectionDestroysFailedCloneBeforeReleasingPrefab()
        {
            var parent = new GameObject("Pool Test Parent");
            var prefab = new GameObject("Pool Prefab");
            var source = prefab.AddComponent<PoolInjectedView>();
            var resources = new ControlledPrefabLoad();

            try
            {
                using var lifetime = new Lifetime();
                using var pool = new PoolController<PoolInjectedView>(
                    new DiContainer(), resources, new AssetReference("test-guid"));
                pool.Init(0, parent.transform, lifetime);
                Assert.That(resources.Completion.TrySetResult(prefab), Is.True);

                PoolInjectedView[] viewsAtRelease = null;
                using var observation = resources.PrefabOwner.CancellationToken.Register(() =>
                    viewsAtRelease = Object.FindObjectsByType<PoolInjectedView>(
                        FindObjectsInactive.Include, FindObjectsSortMode.None));

                Assert.Throws<ZenjectException>(() => pool.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult());

                Assert.That(viewsAtRelease, Is.EqualTo(new[] { source }));
                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
                Assert.That(lifetime.IsOngoing, Is.True);
                Assert.That(parent.transform.childCount, Is.Zero);
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(prefab);
            }
        }

        [UnityTest]
        public IEnumerator DestroyingPoolParentCancelsPendingRequestAndReleasesPrefabOwner()
        {
            yield return new EnterPlayMode();

            var parent = new GameObject("Pool Test Parent");
            var prefab = new GameObject("Late Prefab");
            var resources = new ControlledPrefabLoad();
            try
            {
                using var lifetime = new Lifetime();
                using var pool = MakePool(resources);
                pool.Init(0, parent.transform, lifetime);
                var pending = pool.SpawnAsync(CancellationToken.None);
                Assert.That(pending.Status, Is.EqualTo(UniTaskStatus.Pending));

                Object.Destroy(parent);
                yield return null;

                Assert.That(parent == null, Is.True);
                Assert.That(pending.Status, Is.EqualTo(UniTaskStatus.Canceled));
                Assert.That(resources.PrefabOwner.IsOngoing, Is.False);
                Assert.That(lifetime.IsOngoing, Is.True);
                Assert.That(resources.Completion.TrySetResult(prefab), Is.True);
                Assert.Catch<OperationCanceledException>(() =>
                    pool.SpawnAsync(CancellationToken.None).GetAwaiter().GetResult());
            }
            finally
            {
                resources.Completion.TrySetCanceled();
                Object.Destroy(parent);
                Object.Destroy(prefab);
            }
        }

        [Test]
        public void EmptyScreenHistoryRejectsShowWithoutContainerOrWithCancelledToken()
        {
            var resources = new ControlledPrefabLoad();
            using var bus = new EventBus();
            using var screens = new ScreenStore(resources, bus);
            var definition = Definition("test-screen");

            Assert.That(screens.GetSnapshot(), Is.Empty);
            Assert.That(screens.Back(), Is.False);
            Assert.Throws<InvalidOperationException>(() => screens.AcquireInputBlock());
            Assert.Throws<InvalidOperationException>(() => screens.ShowAsync(definition).GetAwaiter().GetResult());
            Assert.Catch<OperationCanceledException>(() =>
                screens.ShowAsync(definition, new CancellationToken(canceled: true)).GetAwaiter().GetResult());

            Assert.That(screens.GetSnapshot(), Is.Empty);
            Assert.That(resources.Calls, Is.Zero);
        }

        [UnityTest]
        public IEnumerator InputBlock_UsesOverlayAndSurvivesCloseAllUntilLastLeaseIsReleased()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            var parent = fixture.RegisterContainer("Screens");
            using var first = fixture.Screens.AcquireInputBlock();
            using var second = fixture.Screens.AcquireInputBlock();
            var barrier = FindOverlay(parent, "screen-input-barrier");
            var backdrop = FindOverlay(parent, "screen-popup-backdrop");
            var barrierDocument = UIDocument.FindUIDocument(barrier);

            Assert.That(barrierDocument.panelSettings, Is.Not.SameAs(fixture.Settings));
            Assert.That(barrierDocument.panelSettings.sortingOrder, Is.GreaterThan(fixture.Settings.sortingOrder));
            Assert.That(barrier.pickingMode, Is.EqualTo(PickingMode.Position));
            Assert.That(barrier.style.backgroundColor.value, Is.EqualTo(Color.clear));
            Assert.That(backdrop.style.display.value, Is.EqualTo(DisplayStyle.None));

            fixture.Screens.CloseAll();
            first.Dispose();
            first.Dispose();
            Assert.That(barrier.pickingMode, Is.EqualTo(PickingMode.Position));

            second.Dispose();
            Assert.That(barrier.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(barrier.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(barrierDocument.gameObject.activeSelf, Is.True);
            Assert.That(fixture.Screens.GetSnapshot(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator SuccessiveWindowsAndPopupsPreserveLayersAndReleaseFocusAndCapture()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            var parent = fixture.RegisterContainer("Screens");
            var prefab = fixture.MakePrefab(includeNestedDocument: true);
            var lower = fixture.Open(Definition("lower"), prefab);
            var window = fixture.Open(Definition("window"), prefab);
            var lowerPanel = ScreenDocument(lower).runtimePanel;
            var windowDocument = ScreenDocument(window);
            var windowPanel = windowDocument.runtimePanel;
            var nested = window.GetComponentsInChildren<UIDocument>().Single(document => document.parentUI != null);

            Assert.That(windowDocument.panelSettings, Is.Not.SameAs(fixture.Settings));
            Assert.That(nested.panelSettings, Is.SameAs(windowDocument.panelSettings));
            Assert.That(lowerPanel.visualTree.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(lowerPanel.visualTree.enabledInHierarchy, Is.False);

            var button = new Button();
            button.style.width = 100;
            button.style.height = 40;
            var windowRoot = windowDocument.rootVisualElement;
            windowRoot.Add(button);
            yield return null;
            button.Focus();
            button.CapturePointer(PointerId.mousePointerId);
            button.CapturePointer(PointerId.touchPointerIdBase);
            Assert.That(windowPanel.focusController.focusedElement, Is.SameAs(button));
            Assert.That(windowPanel.GetCapturingElement(PointerId.mousePointerId), Is.SameAs(button));
            Assert.That(windowPanel.GetCapturingElement(PointerId.touchPointerIdBase), Is.SameAs(button));

            var first = fixture.Open(Definition("first", ScreenKind.Popup), prefab);
            var second = fixture.Open(Definition("second", ScreenKind.Popup), prefab);
            var firstDocument = ScreenDocument(first);
            var secondDocument = ScreenDocument(second);
            var backdrop = FindOverlay(parent, "screen-popup-backdrop");
            var backdropOrder = UIDocument.FindUIDocument(backdrop).panelSettings.sortingOrder;

            Assert.That(fixture.Screens.GetSnapshot().Select(entry => entry.IsVisible),
                Is.EqualTo(new[] { false, true, true, true }));
            Assert.That(fixture.Screens.GetSnapshot().Select(entry => entry.AcceptsInput),
                Is.EqualTo(new[] { false, false, false, true }));
            Assert.That(windowDocument.panelSettings.sortingOrder, Is.LessThan(backdropOrder));
            Assert.That(firstDocument.panelSettings.sortingOrder, Is.GreaterThan(backdropOrder));
            Assert.That(secondDocument.panelSettings.sortingOrder, Is.GreaterThan(firstDocument.panelSettings.sortingOrder));
            Assert.That(backdrop.style.backgroundColor.value.a, Is.InRange(0.35f, 0.65f));
            Assert.That(backdrop.pickingMode, Is.EqualTo(PickingMode.Position));
            Assert.That(windowRoot.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(nested.rootVisualElement.enabledInHierarchy, Is.False);
            Assert.That(firstDocument.rootVisualElement.enabledInHierarchy, Is.False);
            Assert.That(secondDocument.rootVisualElement.enabledInHierarchy, Is.True);
            Assert.That(windowPanel.focusController.focusedElement, Is.Null);
            Assert.That(windowPanel.GetCapturingElement(PointerId.mousePointerId), Is.Null);
            Assert.That(windowPanel.GetCapturingElement(PointerId.touchPointerIdBase), Is.Null);

            Assert.That(fixture.Screens.Back(), Is.True);
            Assert.That(firstDocument.rootVisualElement.enabledInHierarchy, Is.True);
            Assert.That(FindOverlay(parent, "screen-popup-backdrop"), Is.SameAs(backdrop));
            yield return null;
            Assert.That(windowRoot.resolvedStyle.filter.Last().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(fixture.Screens.Back(), Is.True);
            Assert.That(backdrop.style.backgroundColor.value, Is.EqualTo(Color.clear));
            Assert.That(windowDocument.rootVisualElement.enabledInHierarchy, Is.True);
            Assert.That(windowRoot.style.filter.value, Is.Null.Or.Empty);

            fixture.Open(Definition("first", ScreenKind.Popup), prefab);
            yield return null;
            Assert.That(windowRoot.resolvedStyle.filter.Last().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(fixture.Screens.Back(), Is.True);
            Assert.That(windowRoot.style.filter.value, Is.Null.Or.Empty);
            Assert.That(windowDocument.rootVisualElement.enabledInHierarchy, Is.True);

            var contrast = new FilterFunction(FilterFunctionType.Contrast);
            contrast.AddParameter(new FilterParameter(0.8f));
            windowRoot.style.filter = new StyleList<FilterFunction>(new List<FilterFunction> { contrast });
            fixture.Open(Definition("first", ScreenKind.Popup), prefab);
            yield return null;
            Assert.That(windowRoot.resolvedStyle.filter.Last().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(windowRoot.resolvedStyle.filter.Select(filter => filter.type),
                Is.EqualTo(new[] { FilterFunctionType.Contrast, FilterFunctionType.Blur }));
            var coveringWindow = fixture.Open(Definition("covering-window"), prefab);
            Assert.That(fixture.Screens.GetSnapshot().Select(entry => entry.IsVisible),
                Is.EqualTo(new[] { false, false, true }));
            Assert.That(windowPanel.visualTree.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(windowRoot.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
            Assert.That(windowDocument.rootVisualElement.enabledInHierarchy, Is.False);
            Assert.That(ScreenDocument(coveringWindow).rootVisualElement.enabledInHierarchy, Is.True);
            Assert.That(backdrop.style.backgroundColor.value, Is.EqualTo(Color.clear));

            fixture.Screens.CloseAll();
            yield return null;
            Assert.That(fixture.Screens.GetSnapshot(), Is.Empty);
            Assert.That(backdrop.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(parent.GetComponentsInChildren<UIDocument>(), Has.Length.EqualTo(2));
            Assert.That(fixture.GetClonedPanels(), Has.Length.EqualTo(2));
            Assert.That(fixture.Resources.Requests.All(request => !request.Owner.IsOngoing), Is.True);
        }

        [UnityTest]
        public IEnumerator LateIndependentDocumentInheritsHiddenAndBlockedStateOnEveryEnable()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            var parent = fixture.RegisterContainer("Screens");
            var secondarySettings = Object.Instantiate(fixture.Settings);
            secondarySettings.name = $"{fixture.Settings.name} deferred";
            try
            {
                var lower = fixture.Open(Definition("lower"), fixture.MakePrefab(deferredPanel: secondarySettings));
                var late = lower.GetComponentsInChildren<UIDocument>(includeInactive: true)
                    .Single(document => !document.enabled);
                var clonedSettings = late.panelSettings;
                Assert.That(clonedSettings, Is.Not.SameAs(secondarySettings));
                fixture.Open(Definition("upper"), fixture.MakePrefab());

                late.enabled = true;
                var panel = late.runtimePanel;
                Assert.That(panel, Is.Not.Null);
                Assert.That(panel.visualTree.style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(late.rootVisualElement.enabledInHierarchy, Is.False);
                yield return null;

                Assert.That(panel.visualTree.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(late.rootVisualElement.enabledInHierarchy, Is.False);

                late.enabled = false;
                yield return null;
                using var lease = fixture.Screens.AcquireInputBlock();
                Assert.That(fixture.Screens.Back(), Is.True);

                late.enabled = true;
                Assert.That(late.runtimePanel, Is.SameAs(panel));
                Assert.That(panel.visualTree.style.display.value, Is.Not.EqualTo(DisplayStyle.None));
                Assert.That(late.rootVisualElement.enabledInHierarchy, Is.False);
                yield return null;

                Assert.That(panel.visualTree.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(late.rootVisualElement.enabledInHierarchy, Is.False);
                lease.Dispose();
                Assert.That(late.rootVisualElement.enabledInHierarchy, Is.True);

                fixture.Open(Definition("popup", ScreenKind.Popup), fixture.MakePrefab());
                var previousRoot = late.rootVisualElement;
                Assert.That(previousRoot.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Blur));
                late.enabled = false;
                yield return null;
                Assert.That(previousRoot.style.filter.value, Is.Null.Or.Empty);

                late.enabled = true;
                var currentRoot = late.rootVisualElement;
                Assert.That(currentRoot, Is.Not.SameAs(previousRoot));
                Assert.That(late.runtimePanel, Is.SameAs(panel));
                Assert.That(currentRoot.enabledInHierarchy, Is.False);
                var contrast = new FilterFunction(FilterFunctionType.Contrast);
                contrast.AddParameter(new FilterParameter(0.8f));
                currentRoot.style.filter = new StyleList<FilterFunction>(new List<FilterFunction> { contrast });
                yield return null;

                Assert.That(currentRoot.resolvedStyle.filter.Select(filter => filter.type),
                    Is.EqualTo(new[] { FilterFunctionType.Contrast, FilterFunctionType.Blur }));
                Assert.That(currentRoot.enabledInHierarchy, Is.False);
                Assert.That(fixture.Screens.Back(), Is.True);
                Assert.That(currentRoot.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
                Assert.That(currentRoot.style.filter.value.Single().GetParameter(0).floatValue, Is.EqualTo(0.8f));
                Assert.That(currentRoot.enabledInHierarchy, Is.True);
                yield return null;
                Assert.That(currentRoot.resolvedStyle.filter.Single().type, Is.EqualTo(FilterFunctionType.Contrast));

                fixture.Screens.CloseAll();
                yield return null;
                Assert.That(clonedSettings == null, Is.True);
                Assert.That(parent.GetComponentsInChildren<UIDocument>(), Has.Length.EqualTo(2));
                Assert.That(fixture.GetClonedPanels(), Has.Length.EqualTo(2));
            }
            finally
            {
                Object.Destroy(secondarySettings);
            }
        }

        [UnityTest]
        public IEnumerator PopupBlur_LateAndNestedRegistrationsRestorePreviousFiltersOnUnregisterAndDispose()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            IPopupBackdropState backdrop = fixture.Screens;
            var parent = fixture.MakeSceneRoot();
            var child = new VisualElement();
            parent.Add(child);
            var contrast = new FilterFunction(FilterFunctionType.Contrast);
            contrast.AddParameter(new FilterParameter(0.8f));
            child.style.filter = new StyleList<FilterFunction>(new List<FilterFunction> { contrast });
            using var childRegistration = fixture.Screens.RegisterSceneInputRoot(child);
            var prefab = fixture.MakePrefab();

            Assert.That(backdrop.IsActive, Is.False);
            fixture.Open(Definition("popup", ScreenKind.Popup), prefab);
            Assert.That(backdrop.IsActive, Is.True);
            Assert.That(child.style.filter.value.Select(filter => filter.type),
                Is.EqualTo(new[] { FilterFunctionType.Contrast, FilterFunctionType.Blur }));
            Assert.That(child.enabledSelf, Is.False);

            using var parentRegistration = fixture.Screens.RegisterSceneInputRoot(parent);
            Assert.That(parent.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Blur));
            Assert.That(child.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
            parentRegistration.Dispose();
            Assert.That(backdrop.IsActive, Is.True);
            Assert.That(parent.style.filter.value, Is.Null.Or.Empty);
            Assert.That(child.style.filter.value.Last().type, Is.EqualTo(FilterFunctionType.Blur));

            var panelRoot = parent.panel.visualTree;
            using (fixture.Screens.RegisterSceneInputRoot(panelRoot))
            {
                Assert.That(panelRoot.style.filter.value, Is.Null.Or.Empty);
                Assert.That(parent.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Blur));
                Assert.That(child.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
            }

            Assert.That(parent.style.filter.value, Is.Null.Or.Empty);
            Assert.That(child.style.filter.value.Last().type, Is.EqualTo(FilterFunctionType.Blur));

            fixture.Screens.CloseAll();
            Assert.That(backdrop.IsActive, Is.False);
            Assert.That(child.enabledSelf, Is.True);
            Assert.That(child.style.filter.value.Single().GetParameter(0).floatValue, Is.EqualTo(0.8f));

            fixture.Open(Definition("popup", ScreenKind.Popup), prefab);
            fixture.Screens.Dispose();
            Assert.That(backdrop.IsActive, Is.False);
            Assert.That(child.style.filter.value.Single().type, Is.EqualTo(FilterFunctionType.Contrast));
            Assert.That(child.enabledSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator InputBlock_SceneRootsKeepEnabledStateAndStopReceivingChangesAfterUnregister()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            var enabled = fixture.MakeSceneRoot();
            var disabled = new VisualElement();
            enabled.Add(disabled);
            disabled.SetEnabled(false);
            var detached = new VisualElement();
            using var enabledRegistration = fixture.Screens.RegisterSceneInputRoot(enabled);
            using var disabledRegistration = fixture.Screens.RegisterSceneInputRoot(disabled);
            using var detachedRegistration = fixture.Screens.RegisterSceneInputRoot(detached);

            using var first = fixture.Screens.AcquireInputBlock();
            using var second = fixture.Screens.AcquireInputBlock();
            Assert.That(((IPopupBackdropState)fixture.Screens).IsActive, Is.False);
            Assert.That(enabled.enabledSelf, Is.False);
            Assert.That(disabled.enabledSelf, Is.False);
            Assert.That(detached.enabledSelf, Is.False);
            var late = new VisualElement();
            enabled.Add(late);
            using var lateRegistration = fixture.Screens.RegisterSceneInputRoot(late);
            Assert.That(late.enabledSelf, Is.False);

            detachedRegistration.Dispose();
            Assert.That(detached.enabledSelf, Is.True);
            using var reattached = fixture.Screens.RegisterSceneInputRoot(detached);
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
            using var next = fixture.Screens.AcquireInputBlock();
            reattached.Dispose();
            Assert.That(enabled.enabledSelf, Is.False);
            Assert.That(detached.enabledSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator CancellingPendingShowReleasesOwnerAndAllowsSameIdWhileOldLoadCanFinish()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            var prefab = fixture.MakePrefab();
            var definition = Definition("window");
            using var cancellation = new CancellationTokenSource();
            var first = fixture.Screens.ShowAsync(definition, cancellation.Token);
            var staleRequest = fixture.Resources.Requests.Single();

            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(fixture.Screens.ShowAsync(definition).GetAwaiter().GetResult(), Is.Null);
            Assert.That(fixture.Resources.Calls, Is.EqualTo(1));
            cancellation.Cancel();
            Assert.That(Assert.Catch<OperationCanceledException>(() => first.GetAwaiter().GetResult()).CancellationToken,
                Is.EqualTo(cancellation.Token));
            Assert.That(staleRequest.Owner.IsOngoing, Is.False);

            var current = fixture.Open(definition, prefab);
            Assert.That(fixture.Screens.ShowAsync(definition).GetAwaiter().GetResult(), Is.Null);
            Assert.That(fixture.Resources.Calls, Is.EqualTo(2));
            Assert.That(staleRequest.Completion.TrySetResult(prefab), Is.True);
            Assert.That(fixture.Screens.GetSnapshot(), Has.Count.EqualTo(1));
            Assert.That(fixture.Screens.Close(current), Is.True);
            Assert.That(fixture.Resources.Requests.Last().Owner.IsOngoing, Is.False);
        }

        [UnityTest]
        public IEnumerator ReplacingContainerClosesHistoryAndIgnoresLateLoadingResult()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            var oldParent = fixture.RegisterContainer("Previous screens");
            var prefab = fixture.MakePrefab();
            var openDefinition = Definition("window");
            var popupDefinition = Definition("pending-popup", ScreenKind.Popup);
            var oldWindow = fixture.Open(openDefinition, prefab);
            var oldPanel = ScreenDocument(oldWindow).panelSettings;
            var previousPopup = Definition("previous-popup", ScreenKind.Popup);
            var previousView = fixture.Open(previousPopup, prefab);
            var previousPopupPanel = ScreenDocument(previousView).panelSettings;
            var previousPopupRequest = fixture.Resources.Requests.Last();
            var staleResult = fixture.Screens.ShowAsync(popupDefinition);
            var staleRequest = fixture.Resources.Requests.Last();

            yield return null;
            Assert.That(ScreenDocument(oldWindow).rootVisualElement.resolvedStyle.filter.Single().type,
                Is.EqualTo(FilterFunctionType.Blur));
            var nextParent = fixture.RegisterContainer("Next screens");
            Assert.That(fixture.Screens.GetSnapshot(), Is.Empty);
            Assert.That(staleResult.GetAwaiter().GetResult(), Is.Null);
            Assert.That(staleRequest.Owner.IsOngoing, Is.False);
            Assert.That(previousPopupRequest.Owner.IsOngoing, Is.False);
            Assert.That(fixture.Resources.Requests.First().Owner.IsOngoing, Is.False);

            var currentWindow = fixture.Open(openDefinition, prefab);
            var currentPopup = fixture.Open(popupDefinition, prefab);
            Assert.That(staleRequest.Completion.TrySetResult(prefab), Is.True);
            Assert.That(fixture.Screens.Close(oldWindow), Is.False);
            Assert.That(currentWindow.transform.parent, Is.EqualTo(nextParent));
            Assert.That(currentPopup.transform.parent, Is.EqualTo(nextParent));
            Assert.That(fixture.Screens.GetSnapshot().Select(entry => entry.Id),
                Is.EqualTo(new[] { openDefinition.Id, popupDefinition.Id }));

            yield return null;
            Assert.That(oldPanel == null, Is.True);
            Assert.That(previousPopupPanel == null, Is.True);
            Assert.That(oldParent.childCount, Is.Zero);
            Assert.That(fixture.Closed.Select(closed => (closed.Id, closed.Kind)),
                Is.EqualTo(new[] { (previousPopup.Id, ScreenKind.Popup), (openDefinition.Id, ScreenKind.Window) }));
        }

        [UnityTest]
        public IEnumerator InvalidPrefabReleasesOwnerAndCanBeRetriedWithoutLeakingPanels()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            var parent = fixture.RegisterContainer("Screens");
            var definition = Definition("retry");
            var withoutDocument = fixture.MakePrefab(includeDocument: false);
            var invalid = fixture.MakePrefab(includeInvalidSettingsDocument: true);

            var withoutActivePanel = fixture.MakePrefab(enableDocument: false);

            foreach (var prefab in new[] { withoutDocument, invalid, withoutActivePanel })
            {
                var request = fixture.Screens.ShowAsync(definition);
                var load = fixture.Resources.Requests.Last();
                Assert.That(load.Completion.TrySetResult(prefab), Is.True);
                Assert.Throws<InvalidOperationException>(() => request.GetAwaiter().GetResult());
                Assert.That(load.Owner.IsOngoing, Is.False);
                Assert.That(fixture.Screens.GetSnapshot(), Is.Empty);
                Assert.That(fixture.Closed, Is.Empty);
            }

            yield return null;
            Assert.That(parent.childCount, Is.EqualTo(2));
            Assert.That(fixture.GetClonedPanels(), Has.Length.EqualTo(2));

            var current = fixture.Open(definition, fixture.MakePrefab());
            var clone = ScreenDocument(current).panelSettings;
            Assert.That(fixture.Screens.Close(current), Is.True);
            yield return null;
            Assert.That(clone == null, Is.True);
            Assert.That(fixture.GetClonedPanels(), Has.Length.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ClosePublishesOneEventAndOldViewCannotCloseReopenedScreen()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            var definition = Definition("confirmed", ScreenKind.Popup);
            var prefab = fixture.MakePrefab();
            var first = fixture.Open(definition, prefab);

            Assert.That(fixture.Screens.Close(first), Is.True);
            Assert.That(fixture.Screens.Close(first), Is.False);
            Assert.That(fixture.Closed.Select(closed => (closed.Id, closed.Kind)),
                Is.EqualTo(new[] { (definition.Id, definition.Kind) }));

            var second = fixture.Open(definition, prefab);
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(fixture.Screens.Close(first), Is.False);
            Assert.That(fixture.Screens.GetSnapshot().Single().Id, Is.EqualTo(definition.Id));
            Assert.That(fixture.Closed, Has.Count.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator QueueWaitsForEmptyHistoryAndOpensInOrderSkippingCancelledRequest()
        {
            yield return new EnterPlayMode();

            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            var prefab = fixture.MakePrefab();
            fixture.Open(Definition("active"), prefab);
            var first = fixture.Screens.EnqueueAsync(Definition("first"));
            using var cancellation = new CancellationTokenSource();
            var skipped = fixture.Screens.EnqueueAsync(Definition("cancelled"), cancellation.Token);
            var second = fixture.Screens.EnqueueAsync(Definition("second"));

            Assert.That(first.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));
            Assert.That(fixture.Resources.Calls, Is.EqualTo(1));
            cancellation.Cancel();
            Assert.Catch<OperationCanceledException>(() => skipped.GetAwaiter().GetResult());

            Assert.That(fixture.Screens.Back(), Is.True);
            yield return WaitForLoads(fixture.Resources, 2);
            var firstLoad = fixture.Resources.Requests.Last();
            Assert.That(firstLoad.Key, Is.EqualTo("first"));
            Assert.That(firstLoad.Completion.TrySetResult(prefab), Is.True);
            Assert.That(first.GetAwaiter().GetResult(), Is.Not.Null);
            Assert.That(second.Status, Is.EqualTo(UniTaskStatus.Pending));

            Assert.That(fixture.Screens.Back(), Is.True);
            yield return WaitForLoads(fixture.Resources, 3);
            var secondLoad = fixture.Resources.Requests.Last();
            Assert.That(secondLoad.Key, Is.EqualTo("second"));
            Assert.That(secondLoad.Completion.TrySetResult(prefab), Is.True);
            Assert.That(second.GetAwaiter().GetResult(), Is.Not.Null);

            var queuedWhenClosing = fixture.Screens.EnqueueAsync(Definition("never"));
            fixture.Screens.CloseAll();
            Assert.That(queuedWhenClosing.GetAwaiter().GetResult(), Is.Null);
            Assert.That(fixture.Resources.Calls, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator OpeningWindowKeepsClosingPopupIdReservedUntilItsNotification()
        {
            yield return new EnterPlayMode();
            VerifyPopupIdsDuringClose(closeAll: false);
        }

        [UnityTest]
        public IEnumerator CloseAllKeepsClosingPopupIdReservedUntilItsNotification()
        {
            yield return new EnterPlayMode();
            VerifyPopupIdsDuringClose(closeAll: true);
        }

        private static void VerifyPopupIdsDuringClose(bool closeAll)
        {
            using var fixture = new NavigationFixture();
            fixture.RegisterContainer("Screens");
            var prefab = fixture.MakePrefab();
            var first = Definition("first", ScreenKind.Popup);
            var second = Definition("second", ScreenKind.Popup);
            fixture.Open(first, prefab);
            fixture.Open(second, prefab);
            fixture.Resources.ReadyPrefab = prefab;
            NavigationTestView reopenedDuringNotification = null;
            var attempted = false;
            using var subscription = fixture.ObserveClosed(closed =>
            {
                if (closed.Id == second.Id)
                {
                    attempted = true;
                    reopenedDuringNotification = fixture.Screens.ShowAsync(first).GetAwaiter().GetResult();
                }
            });

            if (closeAll)
            {
                fixture.Screens.CloseAll();
            }
            else
            {
                var window = fixture.Screens.ShowAsync(Definition("window")).GetAwaiter().GetResult();
                Assert.That(window, Is.Not.Null);
            }

            Assert.That(attempted, Is.True);
            Assert.That(reopenedDuringNotification, Is.Null);
            Assert.That(fixture.Closed.Select(closed => (closed.Id, closed.Kind)),
                Is.EqualTo(new[] { (second.Id, ScreenKind.Popup), (first.Id, ScreenKind.Popup) }));

            var reopened = fixture.Screens.ShowAsync(first).GetAwaiter().GetResult();
            Assert.That(reopened, Is.Not.Null);
            Assert.That(fixture.Screens.GetSnapshot().Last().Id, Is.EqualTo(first.Id));
        }

        private static IEnumerator WaitForLoads(ControlledPrefabLoad resources, int count)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (resources.Calls < count && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(resources.Calls, Is.EqualTo(count));
        }

        private static VisualElement FindOverlay(Transform parent, string name) =>
            parent.GetComponentsInChildren<UIDocument>()
                .Select(document => document.rootVisualElement.Q(name))
                .Single(element => element != null);

        private static UIDocument ScreenDocument(NavigationTestView view) =>
            view.GetComponentInChildren<UIDocument>();

        private static ScreenDefinition<NavigationTestView> Definition(string id, ScreenKind kind = ScreenKind.Window) =>
            new(id, kind);

        private static PoolController<Transform> MakePool(IResourceLoadService resources) =>
            new(new DiContainer(), resources, new AssetReference("test-guid"));

        public sealed class PoolEnableProbe : MonoBehaviour
        {
            public Action Enabled { get; set; }

            private void OnEnable() => Enabled?.Invoke();
        }

        public sealed class PoolInjectedView : MonoBehaviour
        {
            [Inject]
            private void Construct(PoolInjectionDependency dependency)
            {
            }
        }

        public sealed class PoolInjectionDependency
        {
        }

        public sealed class NavigationTestView : MonoBehaviour, IBaseScreen
        {
        }

        private sealed class NavigationFixture : IDisposable
        {
            private readonly GameObject _root = new("Navigation test");
            private readonly EventBus _bus = new();
            private readonly Lifetime _observation = new();
            private readonly IDisposable _closedSubscription;
            private readonly ThemeStyleSheet _theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();

            public NavigationFixture()
            {
                Settings = ScriptableObject.CreateInstance<PanelSettings>();
                Settings.name = $"Navigation test {Guid.NewGuid():N}";
                Settings.themeStyleSheet = _theme;
                Screens = new ScreenStore(Resources, _bus);
                _closedSubscription = _bus.Subscribe<ScreenClosed>(Closed.Add, _observation);
            }

            public ControlledPrefabLoad Resources { get; } = new();
            public ScreenStore Screens { get; }
            public PanelSettings Settings { get; }
            public List<ScreenClosed> Closed { get; } = new();

            public IDisposable ObserveClosed(Action<ScreenClosed> observer) =>
                _bus.Subscribe(observer, _observation);

            public Transform RegisterContainer(string name)
            {
                var owner = MakeObject(name);
                var parent = MakeObject("Screen instances", owner.transform);
                parent.SetActive(true);
                var container = owner.AddComponent<ScreensContainer>();
                using var serialized = new SerializedObject(container);
                serialized.FindProperty("_activeScreenContainer").objectReferenceValue = parent.transform;
                serialized.FindProperty("_panelSettings").objectReferenceValue = Settings;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var dependencies = new DiContainer();
                dependencies.BindInstance(Screens);
                dependencies.Inject(container);
                owner.SetActive(true);
                return parent.transform;
            }

            public GameObject MakePrefab(
                bool includeDocument = true, bool includeNestedDocument = false,
                bool includeInvalidSettingsDocument = false, bool enableDocument = true, PanelSettings deferredPanel = null)
            {
                var prefab = MakeObject("Screen prefab");
                prefab.AddComponent<NavigationTestView>();
                if (includeDocument)
                {
                    var visual = MakeObject("Screen UIDocument", prefab.transform);
                    AddDocument(visual);
                    visual.SetActive(enableDocument);
                    if (includeNestedDocument)
                    {
                        var nested = MakeObject("Nested UIDocument", visual.transform);
                        nested.AddComponent<UIDocument>();
                        nested.SetActive(true);
                    }
                }

                if (deferredPanel)
                {
                    var deferred = MakeObject("Deferred UIDocument", prefab.transform);
                    var document = deferred.AddComponent<UIDocument>();
                    document.panelSettings = deferredPanel;
                    document.enabled = false;
                    deferred.SetActive(true);
                }

                if (includeInvalidSettingsDocument)
                {
                    var invalid = MakeObject("Independent UIDocument without settings", prefab.transform);
                    invalid.AddComponent<UIDocument>();
                }

                prefab.SetActive(true);
                return prefab;
            }

            public VisualElement MakeSceneRoot()
            {
                var owner = MakeObject("Scene document");
                var document = AddDocument(owner);
                owner.SetActive(true);
                return document.rootVisualElement;
            }

            public NavigationTestView Open(ScreenDefinition<NavigationTestView> definition, GameObject prefab)
            {
                var opening = Screens.ShowAsync(definition);
                var request = Resources.Requests.Last();
                Assert.That(opening.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(request.Completion.TrySetResult(prefab), Is.True);
                var view = opening.GetAwaiter().GetResult();
                Assert.That(view, Is.Not.Null);
                return view;
            }

            public PanelSettings[] GetClonedPanels() =>
                UnityEngine.Resources.FindObjectsOfTypeAll<PanelSettings>()
                    .Where(panel => panel.name == Settings.name + "(Clone)")
                    .ToArray();

            public void Dispose()
            {
                _closedSubscription.Dispose();
                _observation.Dispose();
                Screens.Dispose();
                Resources.CancelPending();
                Object.Destroy(_root);
                Object.Destroy(Settings);
                Object.Destroy(_theme);
                _bus.Dispose();
            }

            private GameObject MakeObject(string name, Transform parent = null)
            {
                var owner = new GameObject(name);
                owner.SetActive(false);
                owner.transform.SetParent(parent ? parent : _root.transform, false);
                return owner;
            }

            private UIDocument AddDocument(GameObject owner)
            {
                var document = owner.AddComponent<UIDocument>();
                document.panelSettings = Settings;
                return document;
            }
        }

        private sealed class ControlledPrefabLoad : IResourceLoadService
        {
            public List<Request> Requests { get; } = new();
            public GameObject ReadyPrefab { get; set; }
            public ILifetime PrefabOwner { get; private set; }
            public UniTaskCompletionSource<GameObject> Completion { get; } = new();
            public int Calls { get; private set; }

            public async UniTask<T> LoadAsync<T>(AssetReference assetReference, ILifetime lifetime)
            {
                Calls++;
                PrefabOwner = lifetime;
                return (T)(object)await Completion.Task;
            }

            public async UniTask<T> LoadAsync<T>(string key, ILifetime lifetime)
            {
                Calls++;
                if (ReadyPrefab)
                {
                    return (T)(object)ReadyPrefab;
                }

                var request = new Request(key, lifetime);
                Requests.Add(request);
                return (T)(object)await request.Completion.Task;
            }

            public void CancelPending()
            {
                foreach (var request in Requests)
                {
                    request.Completion.TrySetCanceled();
                }
            }

            public UniTask<T> LoadWithComponentAsync<T>(AssetReference assetReference, ILifetime lifetime)
                where T : Component => Unexpected<T>();
            public UniTask<T> LoadWithComponentAsync<T>(string key, ILifetime lifetime)
                where T : Component => Unexpected<T>();
            public UniTask<TResult> LoadAndConvertAsync<TAsset, TResult>(
                string key, Func<TAsset, TResult> convert, CancellationToken cancellationToken = default) =>
                Unexpected<TResult>();
            public UniTask<TResult> LoadAndConvertAsync<TAsset, TResult>(
                AssetReference assetReference, Func<TAsset, TResult> convert,
                CancellationToken cancellationToken = default) =>
                Unexpected<TResult>();

            private UniTask<T> Unexpected<T>()
            {
                Calls++;
                throw new AssertionException("Unexpected resource loading route.");
            }

            public sealed class Request
            {
                public Request(string key, ILifetime owner)
                {
                    Key = key;
                    Owner = owner;
                }

                public string Key { get; }
                public ILifetime Owner { get; }
                public UniTaskCompletionSource<GameObject> Completion { get; } = new();
            }
        }
    }
}
