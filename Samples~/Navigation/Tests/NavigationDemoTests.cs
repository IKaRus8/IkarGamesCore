using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core.Events;
using Core.Events.Interfaces;
using Core.ResourceLoader;
using Core.ScreenManager;
using Core.ScreenManager.Interfaces;
using Cysharp.Threading.Tasks;
using IkarGames.Samples.Navigation.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Zenject;
using Object = UnityEngine.Object;

namespace IkarGames.Samples.Navigation.Tests
{
    public sealed class NavigationDemoTests
    {
        [SetUp]
        public void RequireSingleSavedScene()
        {
            const string message = "Run the navigation sample tests with one saved scene and no unsaved changes.";
            Assert.That(SceneManager.sceneCount, Is.EqualTo(1), message);
            var scene = SceneManager.GetActiveScene();
            Assert.That(scene.IsValid() && !scene.isDirty, Is.True, message);
        }

        [Test]
        public void SetupReusesSceneAndPreservesUnsavedChangesAndAddressablePrefabs()
        {
            NavigationDemoSetup.SetupAndOpenDemoScene();
            var scene = SceneManager.GetActiveScene();
            Assert.That(scene.path, Is.EqualTo(NavigationDemoSetup.ScenePath));
            Assert.That(scene.isDirty, Is.False, "Save the sample scene before running this test.");

            var scenePath = scene.path;
            var sceneContents = File.ReadAllBytes(scenePath);
            var buildScenes = EditorBuildSettings.scenes.Select(item => (item.path, item.enabled)).ToArray();
            var adjacent = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(adjacent);
            var adjacentMarker = new GameObject("Adjacent scene unsaved edit");
            var marker = new GameObject("Navigation scene unsaved edit");
            SceneManager.MoveGameObjectToScene(marker, scene);
            try
            {
                EditorSceneManager.MarkSceneDirty(adjacent);
                EditorSceneManager.MarkSceneDirty(scene);
                NavigationDemoSetup.SetupAndOpenDemoScene();

                Assert.That(SceneManager.GetActiveScene().handle, Is.EqualTo(scene.handle));
                Assert.That(scene.isDirty, Is.True);
                Assert.That(scene.GetRootGameObjects(), Does.Contain(marker));
                Assert.That(adjacent.isLoaded && adjacent.isDirty, Is.True);
                Assert.That(adjacent.GetRootGameObjects(), Does.Contain(adjacentMarker));
                Assert.That(File.ReadAllBytes(scenePath), Is.EqualTo(sceneContents));
                Assert.That(EditorBuildSettings.scenes.Select(item => (item.path, item.enabled)), Is.EqualTo(buildScenes));

                var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
                Assert.That(settings, Is.Not.Null);
                var entries = new List<AddressableAssetEntry>();
                settings.GetAllAssets(entries, includeSubObjects: false);
                AssertPrefab(entries.Single(entry => entry.address == NavigationDemo.WindowAddress));
                AssertPrefab(entries.Single(entry => entry.address == NavigationDemo.PopupAddress));
            }
            finally
            {
                if (adjacent.IsValid() && adjacent.isLoaded)
                {
                    EditorSceneManager.CloseScene(adjacent, removeScene: true);
                }

                if (marker)
                {
                    Object.DestroyImmediate(marker);
                }

                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            }
        }

        [UnityTest]
        public IEnumerator ButtonsCancelQueuedPopupReopenSameIdAndReleaseTheScene()
        {
            NavigationDemoSetup.SetupAndOpenDemoScene();
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(NavigationDemoSetup.ScenePath));
            Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
            Assert.That(SceneManager.GetActiveScene().isDirty, Is.False);
            yield return new EnterPlayMode();

            var context = Object.FindAnyObjectByType<SceneContext>();
            Assert.That(context, Is.Not.Null);
            var screens = context.Container.Resolve<IScreenManager>();
            var events = context.Container.Resolve<IEventBus>();
            var closed = new List<string>();
            using (var listener = new Lifetime())
            {
                events.Subscribe<ScreenClosed>(item => closed.Add(item.Id), listener);
                yield return WaitFor(() => Find<Button>("open-window")?.enabledInHierarchy == true);

                var launcherStatus = Find<Label>("navigation-status");
                Assert.That(launcherStatus.text, Does.Contain("History: empty"));
                for (var cycle = 0; cycle < 2; cycle++)
                {
                    Submit("open-window");
                    yield return WaitFor(() => Find<Button>("cancel-popup")?.enabledInHierarchy == true);
                    AssertHistory(screens, "Window");
                    Assert.That(Find<Button>("open-window").enabledInHierarchy, Is.False);

                    Submit("cancel-popup");
                    yield return WaitFor(() => Find<Label>("screen-status")?.text.Contains("Queued popup cancelled.") == true);
                    AssertHistory(screens, "Window");
                    Assert.That(Find<Button>("close-popup"), Is.Null);

                    Submit("open-popup");
                    yield return WaitFor(() => Find<Button>("close-popup")?.enabledInHierarchy == true);
                    AssertHistory(screens, "Window", "Popup");
                    Assert.That(Find<Button>("close-window").enabledInHierarchy, Is.False);
                    Assert.That(screens.GetSnapshot().Select(item => item.AcceptsInput),
                        Is.EqualTo(new[] { false, true }));

                    Submit("close-popup");
                    AssertHistory(screens, "Window");
                    Assert.That(Find<Label>("screen-status").text, Does.Contain("Closed Popup."));
                    Assert.That(Find<Button>("close-window").enabledInHierarchy, Is.True);
                    yield return null;
                    Assert.That(Find<Button>("close-popup"), Is.Null);

                    Submit("close-window");
                    AssertHistory(screens);
                    Assert.That(launcherStatus.text, Does.Contain("Closed Window."));
                    Assert.That(Find<Button>("open-window").enabledInHierarchy, Is.True);
                    yield return null;
                }

                Assert.That(closed, Is.EqualTo(new[] { "Popup", "Window", "Popup", "Window" }));

                Submit("open-window");
                yield return WaitFor(() => Find<Button>("cancel-popup")?.enabledInHierarchy == true);
                Submit("open-popup");
                yield return WaitFor(() => Find<Button>("close-popup")?.enabledInHierarchy == true);
                var otherDefinition = new ScreenDefinition<NavigationDemoScreen>(
                    NavigationDemo.PopupAddress, ScreenKind.Popup, "Foreign popup");
                var otherLoad = screens.ShowAsync(otherDefinition);
                yield return WaitFor(() => otherLoad.Status != UniTaskStatus.Pending);
                var otherPopup = otherLoad.GetAwaiter().GetResult();
                AssertHistory(screens, "Window", "Popup", "Foreign popup");

                var queuedDefinition = new ScreenDefinition<NavigationDemoScreen>(
                    NavigationDemo.WindowAddress, ScreenKind.Window, "Foreign queued window");
                var otherRequest = screens.EnqueueAsync(queuedDefinition);
                Assert.That(otherRequest.Status, Is.EqualTo(UniTaskStatus.Pending));
                var lastStatus = launcherStatus.text;
                Object.FindAnyObjectByType<NavigationDemo>().enabled = false;

                AssertHistory(screens, "Foreign popup");
                Assert.That(otherRequest.Status, Is.EqualTo(UniTaskStatus.Pending));
                Assert.That(closed.Skip(closed.Count - 2), Is.EqualTo(new[] { "Popup", "Window" }));
                Assert.That(launcherStatus.text, Is.EqualTo(lastStatus));
                yield return null;
                Assert.That(Object.FindObjectsByType<NavigationDemoScreen>(), Is.EqualTo(new[] { otherPopup }));

                Assert.That(screens.Close(otherPopup), Is.True);
                yield return WaitFor(() => otherRequest.Status != UniTaskStatus.Pending);
                var queuedWindow = otherRequest.GetAwaiter().GetResult();
                AssertHistory(screens, "Foreign queued window");
                Assert.That(screens.Close(queuedWindow), Is.True);
            }

            yield return new ExitPlayMode();

            // Unity может пометить восстановленную после Play Mode сцену изменённой.
            var restored = SceneManager.GetActiveScene();
            if (SceneManager.sceneCount == 1 && restored.IsValid() && restored.isDirty &&
                restored.path == NavigationDemoSetup.ScenePath)
            {
                EditorSceneManager.OpenScene(restored.path, OpenSceneMode.Single);
            }
        }

        private static void AssertPrefab(AddressableAssetEntry entry)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.activeSelf, Is.True);
            Assert.That(prefab.GetComponent<IBaseScreen>(), Is.Not.Null);
            var document = prefab.GetComponent<UIDocument>();
            Assert.That(document, Is.Not.Null);
            Assert.That(document.enabled, Is.True);
            Assert.That(document.panelSettings.themeStyleSheet, Is.Not.Null);
        }

        private static void AssertHistory(IScreenManager screens, params string[] ids) =>
            Assert.That(screens.GetSnapshot().Select(screen => screen.Id), Is.EqualTo(ids));

        private static T Find<T>(string name) where T : VisualElement =>
            Object.FindObjectsByType<UIDocument>()
                .Select(document => document.rootVisualElement?.Q<T>(name))
                .FirstOrDefault(element => element != null);

        private static void Submit(string name)
        {
            var button = Find<Button>(name);
            Assert.That(button?.enabledInHierarchy, Is.True, name);
            Assert.That(button.panel, Is.Not.Null, name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static IEnumerator WaitFor(Func<bool> condition)
        {
            var deadline = Time.realtimeSinceStartup + 15;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, "The navigation button or status did not become ready.");
        }
    }
}
