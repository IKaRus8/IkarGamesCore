using System.Collections;
using Core.ResourceLoader.Scenes;
using Core.Utilities.Feedback;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace IkarGames.Samples.Services.Tests
{
    public sealed class WorkshopServicesTests
    {
        [UnityTest]
        public IEnumerator ButtonFeedbackFollowsTheWorkshopView()
        {
            const string audioClass = "workshop-click";
            const string hapticClass = "workshop-tap";
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = theme;
            var panelObject = new GameObject("Workshop document");
            using var feedback = new ButtonFeedbackBinding();
            try
            {
                panelObject.SetActive(false);
                var document = panelObject.AddComponent<UIDocument>();
                document.panelSettings = panel;
                panelObject.SetActive(true);
                yield return null;

                var view = new VisualElement();
                var button = new Button { text = "Open workshop loft" };
                button.AddToClassList(audioClass);
                button.AddToClassList(hapticClass);
                document.rootVisualElement.Add(view);
                view.Add(button);

                var audioRequests = 0;
                var hapticRequests = 0;
                var haptics = new PlatformHaptics();
                void PlayTap()
                {
                    haptics.Play(HapticCue.Selection);
                    hapticRequests++;
                }

                feedback.Bind(view, audioClass, () => audioRequests++, hapticClass, PlayTap);
                feedback.Bind(view, audioClass, () => audioRequests++, hapticClass, PlayTap);
                Submit(button);
                Assert.That(audioRequests, Is.EqualTo(1));
                Assert.That(hapticRequests, Is.EqualTo(1));

                view.RemoveFromHierarchy();
                document.rootVisualElement.Add(view);
                Submit(button);
                Assert.That(audioRequests, Is.EqualTo(1));
                Assert.That(hapticRequests, Is.EqualTo(1));

                feedback.Bind(view, hapticClass: hapticClass, playHaptic: PlayTap);
                Submit(button);
                Assert.That(audioRequests, Is.EqualTo(1));
                Assert.That(hapticRequests, Is.EqualTo(2));

                feedback.Dispose();
                Submit(button);
                Assert.That(hapticRequests, Is.EqualTo(2));
            }
            finally
            {
                Object.Destroy(panelObject);
                Object.Destroy(panel);
                Object.Destroy(theme);
            }
        }

        [UnityTest]
        public IEnumerator LoadsAndClosesTheWorkshopLoft() => UniTask.ToCoroutine(async () =>
        {
            const string address = "workshop/loft";
            const string scenePath = "Assets/WorkshopLoft.unity";
            var loader = new AddressableSceneLoader();
            var original = SceneManager.GetActiveScene();
            var sceneCount = SceneManager.sceneCount;
            try
            {
                Assert.That(loader.IsLoaded(address), Is.False);
                await loader.LoadAsync(address);
                Assert.That(loader.IsLoaded(address), Is.True);
                Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.True);
                loader.SetActiveScene(address);
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(scenePath));

                await loader.LoadAsync(address);
                Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount + 1));

                Assert.That(SceneManager.SetActiveScene(original), Is.True);
                await loader.UnloadAsync(address);
                Assert.That(loader.IsLoaded(address), Is.False);
                Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.False);
                Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));

                await loader.LoadAsync(address);
                Assert.That(loader.IsLoaded(address), Is.True);
                Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.True);
            }
            finally
            {
                if (SceneManager.GetActiveScene() != original && original.isLoaded)
                    SceneManager.SetActiveScene(original);
                await loader.CloseAsync();
            }

            Assert.That(loader.IsLoaded(address), Is.False);
            Assert.That(SceneManager.GetSceneByPath(scenePath).isLoaded, Is.False);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCount));
        });

        private static void Submit(Button button)
        {
            Assert.That(button.panel, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
