using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Core.Audio;
using Core.ResourceLoader;
using Core.Utilities.Feedback;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace IkarGames.Samples.Services.Audio.Tests
{
    public sealed class WorkshopAudioTests
    {
        private enum MusicId { Courtyard, Loft }
        private enum EffectId { OpenDoor }

        [UnityTest]
        public IEnumerator PlaysWorkshopButtonAudioWithOptionalHaptics() => UniTask.ToCoroutine(async () =>
        {
            const string audioClass = "workshop-click";
            const string hapticClass = "workshop-tap";
            var theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = theme;
            var panelObject = new GameObject("Workshop audio document");
            var originalTimeScale = Time.timeScale;
            using var owner = new Lifetime();
            using var feedback = new ButtonFeedbackBinding();
            try
            {
                panelObject.SetActive(false);
                var document = panelObject.AddComponent<UIDocument>();
                document.panelSettings = panel;
                panelObject.SetActive(true);
                await UniTask.NextFrame();

                var button = new Button { text = "Open workshop door" };
                button.AddToClassList(audioClass);
                button.AddToClassList(hapticClass);
                document.rootVisualElement.Add(button);

                var courtyard = AudioClip.Create("Courtyard", 22050, 1, 22050, false);
                var loft = AudioClip.Create("Loft", 22050, 1, 22050, false);
                var door = AudioClip.Create("Door", 2205, 1, 22050, false);
                using var audio = await AudioService<MusicId, EffectId>.CreateAsync(owner, assets =>
                {
                    assets.CancellationToken.Register(() =>
                    {
                        Object.Destroy(courtyard);
                        Object.Destroy(loft);
                        Object.Destroy(door);
                    });
                    return UniTask.FromResult(new AudioCatalog<MusicId, EffectId>(
                        new Dictionary<MusicId, AudioClip> { [MusicId.Courtyard] = courtyard, [MusicId.Loft] = loft },
                        new Dictionary<EffectId, AudioEffect> { [EffectId.OpenDoor] = new(new[] { door }) }));
                }, parent: panelObject.transform, fadeSeconds: 0.65f);

                var effects = 0;
                var taps = 0;
                var haptics = new PlatformHaptics();
                void PlayDoor()
                {
                    Assert.That(audio.PlayEffect(EffectId.OpenDoor), Is.True);
                    effects++;
                }

                feedback.Bind(document.rootVisualElement, audioClass, PlayDoor);
                Submit(button);
                Assert.That(effects, Is.EqualTo(1));
                Assert.That(taps, Is.Zero);

                feedback.Bind(document.rootVisualElement, audioClass, PlayDoor, hapticClass, () =>
                {
                    haptics.Play(HapticCue.Selection);
                    taps++;
                });
                Submit(button);
                Assert.That(effects, Is.EqualTo(2));
                Assert.That(taps, Is.EqualTo(1));

                var sources = panelObject.GetComponentsInChildren<AudioSource>();
                var courtyardSource = sources.Single(source => source.clip == courtyard);
                var loftSource = sources.Single(source => source.clip == loft);
                Time.timeScale = 0;
                Assert.That(audio.PlayMusic(MusicId.Courtyard), Is.True);
                await WaitFor(() => courtyardSource.volume == 1f);

                Assert.That(audio.PlayMusic(MusicId.Loft), Is.True);
                Assert.That(courtyardSource.volume, Is.EqualTo(1f));
                Assert.That(loftSource.volume, Is.Zero);
                var sawCrossfade = false;
                await WaitFor(() =>
                {
                    sawCrossfade |= courtyardSource.volume > 0f && loftSource.volume > 0f;
                    return courtyardSource.volume == 0f && loftSource.volume == 1f;
                });
                Assert.That(sawCrossfade, Is.True);

                feedback.Dispose();
                owner.Dispose();
                Submit(button);
                Assert.That(effects, Is.EqualTo(2));
                Assert.That(taps, Is.EqualTo(1));
                Assert.That(audio.PlayEffect(EffectId.OpenDoor), Is.False);
                Assert.That(audio.PlayMusic(MusicId.Courtyard), Is.False);
                await UniTask.NextFrame();
                Assert.That(panelObject.GetComponentsInChildren<AudioSource>(), Is.Empty);
                Assert.That(courtyard == null && loft == null && door == null, Is.True);
            }
            finally
            {
                Time.timeScale = originalTimeScale;
                Object.Destroy(panelObject);
                Object.Destroy(panel);
                Object.Destroy(theme);
            }
        });

        private static async UniTask WaitFor(Func<bool> ready)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + 10;
            while (!ready() && Time.realtimeSinceStartupAsDouble < deadline)
                await UniTask.NextFrame();
            Assert.That(ready(), Is.True, "The workshop music did not reach the expected volume.");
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
