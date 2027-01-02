using System;
using Core.Utilities.Feedback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Core.Tests.EditMode
{
    public sealed class ButtonFeedbackTests
    {
        private const string AudioClass = "workshop-sound";
        private const string HapticClass = "workshop-haptic";
        private GameObject _documentObject;
        private PanelSettings _settings;
        private ThemeStyleSheet _theme;
        private VisualElement _panelRoot;
        private ButtonFeedbackBinding _binding;

        [SetUp]
        public void SetUp()
        {
            _theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            _settings = ScriptableObject.CreateInstance<PanelSettings>();
            _settings.themeStyleSheet = _theme;
            _documentObject = new GameObject("Button feedback tests");
            _documentObject.SetActive(false);
            var document = _documentObject.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            _documentObject.SetActive(true);
            _panelRoot = document.rootVisualElement;
            _binding = new ButtonFeedbackBinding();
        }

        [TearDown]
        public void TearDown()
        {
            _binding?.Dispose();
            Object.DestroyImmediate(_documentObject);
            Object.DestroyImmediate(_settings);
            Object.DestroyImmediate(_theme);
        }

        [Test]
        public void BindRoutesOnlyMarkedButtonsToEnabledChannels()
        {
            var root = _panelRoot;
            var sound = AddButton(root, AudioClass);
            var haptic = AddButton(root, HapticClass);
            var both = AddButton(root, AudioClass, HapticClass);
            var unmarked = AddButton(root);
            var soundCount = 0;
            var hapticCount = 0;

            _binding.Bind(root, AudioClass, () => soundCount++);
            Submit(sound);
            Submit(haptic);
            Submit(both);
            Submit(unmarked);
            Assert.That(soundCount, Is.EqualTo(2));

            _binding.Bind(root, hapticClass: HapticClass, playHaptic: () => hapticCount++);
            Submit(sound);
            Submit(haptic);
            Submit(both);
            Submit(unmarked);
            Assert.That(soundCount, Is.EqualTo(2));
            Assert.That(hapticCount, Is.EqualTo(2));
        }

        [Test]
        public void RebindRefreshesButtonsAndReplacesPreviousTree()
        {
            var panelRoot = _panelRoot;
            var view = new VisualElement();
            panelRoot.Add(view);
            var first = AddButton(view, AudioClass, HapticClass);
            var nextView = AddButton(panelRoot, AudioClass, HapticClass);
            var previousAudio = 0;
            var audio = 0;
            var haptics = 0;

            _binding.Bind(view, AudioClass, () => previousAudio++);
            var added = AddButton(view, AudioClass, HapticClass);
            Submit(added);
            Assert.That(previousAudio, Is.Zero);

            _binding.Bind(view, AudioClass, () => audio++, HapticClass, () => haptics++);
            Submit(first);
            Submit(added);
            Assert.That(previousAudio, Is.Zero);
            Assert.That(audio, Is.EqualTo(2));
            Assert.That(haptics, Is.EqualTo(2));

            _binding.Bind(nextView, AudioClass, () => audio++, HapticClass, () => haptics++);
            Submit(first);
            Submit(added);
            Submit(nextView);
            Assert.That(audio, Is.EqualTo(3));
            Assert.That(haptics, Is.EqualTo(3));
        }

        [Test]
        public void DisabledButtonsSuppressFeedback()
        {
            var view = new VisualElement();
            _panelRoot.Add(view);
            var button = AddButton(view, AudioClass, HapticClass);
            var audio = 0;
            var haptics = 0;
            _binding.Bind(view, AudioClass, () => audio++, HapticClass, () => haptics++);

            button.SetEnabled(false);
            Submit(button);
            button.SetEnabled(true);
            view.SetEnabled(false);
            Submit(button);
            Assert.That(audio, Is.Zero);
            Assert.That(haptics, Is.Zero);

            view.SetEnabled(true);
            Submit(button);
            Assert.That(audio, Is.EqualTo(1));
            Assert.That(haptics, Is.EqualTo(1));
        }

        [Test]
        public void DetachClearsButtonAndRootSubscriptions()
        {
            var panelRoot = _panelRoot;
            var view = new VisualElement();
            panelRoot.Add(view);
            var removed = AddButton(view, HapticClass);
            var remaining = AddButton(view, HapticClass);
            var haptics = 0;
            _binding.Bind(view, hapticClass: HapticClass, playHaptic: () => haptics++);

            removed.RemoveFromHierarchy();
            view.Add(removed);
            Submit(removed);
            Assert.That(haptics, Is.Zero);
            Submit(remaining);
            Assert.That(haptics, Is.EqualTo(1));

            view.RemoveFromHierarchy();
            panelRoot.Add(view);
            Submit(remaining);
            Assert.That(haptics, Is.EqualTo(1));

            _binding.Bind(view, hapticClass: HapticClass, playHaptic: () => haptics++);
            Submit(removed);
            Submit(remaining);
            Assert.That(haptics, Is.EqualTo(3));
        }

        [Test]
        public void DisposeClearsFeedback()
        {
            var button = AddButton(_panelRoot, AudioClass, HapticClass);
            var clicks = 0;
            button.clicked += () => clicks++;
            _binding.Bind(button, AudioClass, () => Assert.Fail("Disposed audio handler"), HapticClass,
                () => Assert.Fail("Disposed haptic handler"));

            _binding.Dispose();
            _binding.Dispose();
            Submit(button);

            Assert.That(clicks, Is.EqualTo(1));
            Assert.Throws<ObjectDisposedException>(() => _binding.Bind(button));
        }

        [Test]
        public void PlatformHapticsAcceptsCuesInEditor()
        {
            var device = new PlatformHaptics();
            foreach (HapticCue cue in Enum.GetValues(typeof(HapticCue)))
                Assert.DoesNotThrow(() => device.Play(cue));
        }

        private static Button AddButton(VisualElement root, params string[] classes)
        {
            var button = new Button();
            foreach (var className in classes)
                button.AddToClassList(className);
            root.Add(button);
            return button;
        }

        private static void Submit(Button button)
        {
            Assert.That(button.panel, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
