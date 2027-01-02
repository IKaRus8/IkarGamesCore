using System;
using System.Collections.Generic;
using System.Linq;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Core.Audio.Tests
{
    public sealed class AudioServiceTests
    {
        private enum Theme
        {
            Welcome,
            Explore
        }

        private Lifetime _owner;
        private GameObject _parent;
        private AudioClip _first;
        private AudioClip _second;

        [SetUp]
        public void SetUp()
        {
            _owner = new Lifetime();
            _parent = new GameObject("Audio service test");
            _first = AudioClip.Create("First clip", 4800, 1, 48000, false);
            _second = AudioClip.Create("Second clip", 4800, 1, 48000, false);
        }

        [TearDown]
        public void TearDown()
        {
            _owner.Dispose();
            Object.DestroyImmediate(_parent);
            if (_first)
                Object.DestroyImmediate(_first);
            if (_second)
                Object.DestroyImmediate(_second);
        }

        [Test]
        public void SwitchesLoopingThemesAndIgnoresCurrentOrUnknownId()
        {
            using var audio = Create(MakeCatalog(), fadeSeconds: 0f);
            var welcome = GetSource(_first);
            var explore = GetSource(_second);

            Assert.That(audio.PlayMusic(Theme.Welcome), Is.True);
            Assert.That(welcome.loop, Is.True);
            Assert.That(welcome.volume, Is.EqualTo(1f));
            Assert.That(explore.volume, Is.Zero);
            Assert.That(audio.PlayMusic(Theme.Welcome), Is.False);
            Assert.That(audio.PlayMusic((Theme)42), Is.False);
            Assert.That(welcome.volume, Is.EqualTo(1f));

            Assert.That(audio.PlayMusic(Theme.Explore), Is.True);
            Assert.That(welcome.volume, Is.Zero);
            Assert.That(explore.volume, Is.EqualTo(1f));
        }

        [Test]
        public void AppliesVolumeAndMuteIndependentlyToEachChannel()
        {
            using var audio = Create(MakeCatalog(), fadeSeconds: 0f);
            Assert.That(audio.PlayMusic(Theme.Welcome), Is.True);
            var music = GetSource(_first);
            var effects = GetSource(null);

            audio.MusicVolume = 0.25f;
            audio.EffectsVolume = 0.75f;
            audio.MusicMuted = true;
            Assert.That(music.volume, Is.EqualTo(0.25f));
            Assert.That(effects.volume, Is.EqualTo(0.75f));
            Assert.That(music.mute, Is.True);
            Assert.That(effects.mute, Is.False);
            Assert.That(audio.PlayEffect("Confirm"), Is.True);

            audio.MusicMuted = false;
            audio.EffectsMuted = true;
            Assert.That(music.mute, Is.False);
            Assert.That(effects.mute, Is.True);
            Assert.That(audio.PlayEffect("Select"), Is.False);
            Assert.That(audio.MusicVolume, Is.EqualTo(0.25f));

            audio.EffectsMuted = false;
            Assert.That(audio.EffectsVolume, Is.EqualTo(0.75f));
            Assert.That(audio.PlayEffect("Select"), Is.True);

            audio.EffectsVolume = 0f;
            Assert.That(audio.EffectsMuted, Is.False);
            Assert.That(audio.PlayEffect("Select"), Is.False);
        }

        [Test]
        public void SuppressesRepeatsPerSignalAndAllowsOtherSignals()
        {
            using var audio = Create(MakeCatalog(repeatDelay: 60f));

            Assert.That(audio.PlayEffect("Confirm"), Is.True);
            Assert.That(audio.PlayEffect("Confirm"), Is.False);
            Assert.That(audio.PlayEffect("Select"), Is.True);
            Assert.That(audio.PlayEffect("Select"), Is.True);
            Assert.That(audio.PlayEffect("Unknown"), Is.False);
        }

        [Test]
        public void DestroyedEffectVariantIsNotPlayedOrAdvanced()
        {
            using var audio = Create(MakeCatalog());
            Object.DestroyImmediate(_first);

            Assert.That(audio.PlayEffect("Confirm"), Is.False);
            Assert.That(audio.PlayEffect("Confirm"), Is.False);
            Assert.That(audio.PlayEffect("Select"), Is.True);
        }

        [Test]
        public void OwnsASnapshotOfThemeAndEffectIds()
        {
            var music = new Dictionary<Theme, AudioClip> { [Theme.Welcome] = _first };
            var effects = new Dictionary<string, AudioEffect> { ["Confirm"] = new(new[] { _second }) };
            var catalog = new AudioCatalog<Theme, string>(music, effects);
            music.Clear();
            effects.Clear();

            using var audio = Create(catalog);

            Assert.That(audio.PlayMusic(Theme.Welcome), Is.True);
            Assert.That(audio.PlayEffect("Confirm"), Is.True);
        }

        [Test]
        public void DisposingServiceReleasesSourcesAndLeavesOwnerActive()
        {
            ILifetime assets = null;
            var audio = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return UniTask.FromResult(MakeCatalog());
            }, _parent.transform).GetAwaiter().GetResult();

            Assert.That(assets, Is.Not.SameAs(_owner));
            Assert.That(assets.IsOngoing, Is.True);
            Assert.That(_parent.transform.childCount, Is.EqualTo(1));
            audio.Dispose();
            audio.Dispose();

            Assert.That(assets.IsOngoing, Is.False);
            Assert.That(_owner.IsOngoing, Is.True);
            Assert.That(_parent.transform.childCount, Is.Zero);
            Assert.That(audio.PlayEffect("Confirm"), Is.False);
        }

        [Test]
        public void CompletingOwnerStopsServiceAndReleasesProviderLifetime()
        {
            ILifetime assets = null;
            using var audio = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return UniTask.FromResult(MakeCatalog());
            }, _parent.transform).GetAwaiter().GetResult();

            Assert.That(audio.PlayMusic(Theme.Welcome), Is.True);
            _owner.Dispose();

            Assert.That(assets.IsOngoing, Is.False);
            Assert.That(_parent.transform.childCount, Is.Zero);
            Assert.That(audio.PlayMusic(Theme.Explore), Is.False);
        }

        [Test]
        public void CompletingOwnerCancelsPendingCatalogAndDiscardsLateResult()
        {
            ILifetime assets = null;
            var catalog = new UniTaskCompletionSource<AudioCatalog<Theme, string>>();
            var creation = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return catalog.Task;
            }, _parent.transform);

            _owner.Dispose();
            Assert.That(creation.Status, Is.EqualTo(UniTaskStatus.Canceled));
            Assert.That(assets.IsOngoing, Is.False);
            Assert.Catch<OperationCanceledException>(() => creation.GetAwaiter().GetResult());

            catalog.TrySetResult(MakeCatalog());
            Assert.That(_parent.transform.childCount, Is.Zero);
        }

        [Test]
        public void ProviderFailureReleasesAssetsAndAllowsRetry()
        {
            ILifetime assets = null;
            var failure = new InvalidOperationException("Catalog failed");
            var creation = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return UniTask.FromException<AudioCatalog<Theme, string>>(failure);
            }, _parent.transform);

            Assert.That(Assert.Throws<InvalidOperationException>(() => creation.GetAwaiter().GetResult()),
                Is.SameAs(failure));
            Assert.That(assets.IsOngoing, Is.False);
            Assert.That(_owner.IsOngoing, Is.True);
            Assert.That(_parent.transform.childCount, Is.Zero);

            using var audio = Create(MakeCatalog());
            Assert.That(audio.PlayMusic(Theme.Welcome), Is.True);
        }

        [Test]
        public void SourceCreationFailureRemovesPartialRootAndReleasesAssets()
        {
            var catalog = MakeCatalog();
            Object.DestroyImmediate(_second);

            ILifetime assets = null;
            var creation = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return UniTask.FromResult(catalog);
            }, _parent.transform);

            Assert.Throws<InvalidOperationException>(() => creation.GetAwaiter().GetResult());
            Assert.That(assets.IsOngoing, Is.False);
            Assert.That(_owner.IsOngoing, Is.True);
            Assert.That(_parent.transform.childCount, Is.Zero);
        }

        [Test]
        public void DestroyedEffectVariantRejectsCatalogAndReleasesAssetsBeforeRetry()
        {
            AudioCatalog<Theme, string> CatalogWith(params AudioClip[] clips) =>
                new(new Dictionary<Theme, AudioClip> { [Theme.Welcome] = _first },
                    new Dictionary<string, AudioEffect> { ["Confirm"] = new(clips) });

            var catalog = CatalogWith(_first, _second);
            Object.DestroyImmediate(_second);
            ILifetime assets = null;
            var creation = AudioService<Theme, string>.CreateAsync(_owner, lifetime =>
            {
                assets = lifetime;
                return UniTask.FromResult(catalog);
            }, _parent.transform);

            Assert.Throws<InvalidOperationException>(() => creation.GetAwaiter().GetResult());
            Assert.That(assets.IsOngoing, Is.False);
            Assert.That(_owner.IsOngoing, Is.True);
            Assert.That(_parent.transform.childCount, Is.Zero);

            using var audio = Create(CatalogWith(_first));
            Assert.That(_parent.transform.childCount, Is.EqualTo(1));
            Assert.That(audio.PlayEffect("Confirm"), Is.True);
        }

        private AudioCatalog<Theme, string> MakeCatalog(float repeatDelay = 0f) =>
            new(new Dictionary<Theme, AudioClip> { [Theme.Welcome] = _first, [Theme.Explore] = _second },
                new Dictionary<string, AudioEffect>
                {
                    ["Confirm"] = new(new[] { _first, _second }, repeatDelay: repeatDelay),
                    ["Select"] = new(new[] { _second })
                });

        private AudioService<Theme, string> Create(AudioCatalog<Theme, string> catalog, float fadeSeconds = 0.65f) =>
            AudioService<Theme, string>.CreateAsync(_owner, _ => UniTask.FromResult(catalog),
                _parent.transform, fadeSeconds).GetAwaiter().GetResult();

        private AudioSource GetSource(AudioClip clip) =>
            _parent.GetComponentsInChildren<AudioSource>().Single(source => source.clip == clip);
    }
}
