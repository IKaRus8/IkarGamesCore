using System;
using System.Collections.Generic;
using System.Threading;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace Core.Audio
{
    /// <summary>
    /// Воспроизводит музыку и звуковые эффекты с независимыми настройками каналов.
    /// Создавайте и используйте сервис, а также завершайте его владельца на главном потоке Unity.
    /// </summary>
    /// <typeparam name="TMusicId">Тип идентификатора темы.</typeparam>
    /// <typeparam name="TEffectId">Тип идентификатора эффекта.</typeparam>
    public sealed class AudioService<TMusicId, TEffectId> : IDisposable
        where TMusicId : notnull
        where TEffectId : notnull
    {
        private readonly Lifetime _assets = new();
        private readonly Dictionary<TMusicId, MusicPlayback> _music = new();
        private readonly Dictionary<TEffectId, EffectPlayback> _effects = new();
        private readonly float _fadeSeconds;

        private CancellationTokenRegistration _ownerRegistration;
        private GameObject _root;
        private AudioServiceUpdate _update;
        private AudioSource _effectSource;
        private MusicPlayback _musicTarget;
        private float _musicVolume = 1f;
        private float _effectsVolume = 1f;
        private bool _musicMuted;
        private bool _effectsMuted;
        private bool _disposed;

        private AudioService(float fadeSeconds) => _fadeSeconds = fadeSeconds;

        /// <summary>Загружает каталог, создаёт источники и связывает их с временем жизни владельца.</summary>
        /// <param name="owner">Время жизни потребителя. Его завершение освобождает сервис и ресурсы каталога.</param>
        /// <param name="provider">
        /// Возвращает каталог живых клипов и групп. Переданное выделенное время жизни используйте для всех
        /// загрузок каталога и его ресурсов, чтобы они освободились при отмене, отказе или завершении сервиса.
        /// </param>
        /// <param name="parent">
        /// Необязательный родитель источников. При его отсутствии в Play Mode источники переживают смену сцен.
        /// </param>
        /// <param name="fadeSeconds">Длительность перехода в немасштабированных секундах. Ноль применяет смену сразу.</param>
        /// <returns>Готовый к воспроизведению сервис. У обоих каналов громкость 1, звук включён.</returns>
        /// <exception cref="ArgumentNullException">Не задан владелец или провайдер.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Длительность отрицательна или не является конечным числом.</exception>
        /// <exception cref="OperationCanceledException">Владелец завершился до готовности сервиса.</exception>
        /// <exception cref="InvalidOperationException">Провайдер не вернул каталог с живыми клипами.</exception>
        public static async UniTask<AudioService<TMusicId, TEffectId>> CreateAsync(
            ILifetime owner,
            Func<ILifetime, UniTask<AudioCatalog<TMusicId, TEffectId>>> provider,
            Transform parent = null,
            float fadeSeconds = 0.65f)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));

            if (provider == null)
                throw new ArgumentNullException(nameof(provider));

            if (float.IsNaN(fadeSeconds) || float.IsInfinity(fadeSeconds) || fadeSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(fadeSeconds));

            if (!owner.IsOngoing)
                throw new OperationCanceledException(new CancellationToken(canceled: true));

            var ownerToken = owner.CancellationToken;
            ownerToken.ThrowIfCancellationRequested();
            var service = new AudioService<TMusicId, TEffectId>(fadeSeconds);
            var token = service._assets.CancellationToken;
            try
            {
                service._ownerRegistration = ownerToken.Register(service.Dispose);
                token.ThrowIfCancellationRequested();
                var catalog = await provider(service._assets).AttachExternalCancellation(token);
                await UniTask.SwitchToMainThread();
                token.ThrowIfCancellationRequested();
                if (catalog == null)
                    throw new InvalidOperationException("The audio provider returned no catalog.");

                service.CreateSources(catalog, parent);
                return service;
            }
            catch
            {
                await UniTask.SwitchToMainThread();
                service.Dispose();
                throw;
            }
        }

        /// <summary>Громкость музыки от 0 до 1. Присваивание ограничивается этим диапазоном, NaN игнорируется.</summary>
        public float MusicVolume
        {
            get => _musicVolume;
            set
            {
                if (float.IsNaN(value))
                    return;

                _musicVolume = Mathf.Clamp01(value);
                foreach (var track in _music.Values)
                    track.Source.volume = track.Level * _musicVolume;
            }
        }

        /// <summary>Громкость эффектов от 0 до 1. Присваивание ограничивается этим диапазоном, NaN игнорируется.</summary>
        public float EffectsVolume
        {
            get => _effectsVolume;
            set
            {
                if (float.IsNaN(value))
                    return;

                _effectsVolume = Mathf.Clamp01(value);
                if (_effectSource)
                    _effectSource.volume = _effectsVolume;
            }
        }

        /// <summary>Приглушает музыку с сохранением громкости, позиции воспроизведения и переходов.</summary>
        public bool MusicMuted
        {
            get => _musicMuted;
            set
            {
                _musicMuted = value;
                foreach (var track in _music.Values)
                    track.Source.mute = _musicMuted;
            }
        }

        /// <summary>Приглушает текущие эффекты и пропускает новые с сохранением установленной громкости.</summary>
        public bool EffectsMuted
        {
            get => _effectsMuted;
            set
            {
                _effectsMuted = value;
                if (_effectSource)
                    _effectSource.mute = _effectsMuted;
            }
        }

        /// <summary>Выбирает зацикленную тему и плавно переводит звук с предыдущей темы на неё.</summary>
        /// <returns>
        /// true при смене темы. false для неизвестного идентификатора, текущей темы
        /// или завершившегося сервиса. Повторный выбор текущей темы сохраняет её позицию.
        /// </returns>
        public bool PlayMusic(TMusicId id)
        {
            if (_disposed || id is null || !_music.TryGetValue(id, out var track) || track == _musicTarget)
                return false;

            _musicTarget = track;
            if (!track.Started)
            {
                track.Source.Play();
                track.Started = true;
            }

            if (_fadeSeconds == 0f)
                AdvanceFade(0f);

            return true;
        }

        /// <summary>Запускает следующий вариант эффекта, если для этого сигнала выдержан интервал повтора.</summary>
        /// <returns>
        /// true при запуске. false для неизвестного сигнала, интервала повтора, выключенного канала,
        /// нулевой громкости, уничтоженного варианта или завершившегося сервиса.
        /// Пропуск сохраняет порядок клипов и интервал повтора.
        /// </returns>
        public bool PlayEffect(TEffectId id)
        {
            if (_disposed || _effectsMuted || _effectsVolume == 0f ||
                id is null || !_effects.TryGetValue(id, out var effect))
                return false;

            var now = Time.unscaledTimeAsDouble;
            if (now < effect.NextTime)
                return false;

            var clip = effect.Definition.GetVariant(effect.NextVariant);
            if (!clip)
                return false;

            _effectSource.PlayOneShot(clip, effect.Definition.Gain);
            effect.NextVariant = (effect.NextVariant + 1) % effect.Definition.VariantCount;
            effect.NextTime = now + effect.Definition.RepeatDelay;
            return true;
        }

        /// <summary>Останавливает звук и освобождает источники и загрузки. Повторный вызов безопасен.</summary>
        public void Dispose() => Release(destroyRoot: true);

        private void Release(bool destroyRoot)
        {
            if (_disposed)
                return;

            _disposed = true;
            try
            {
                _ownerRegistration.Dispose();
                if (_update)
                {
                    _update.AdvanceFade = null;
                    _update.Release = null;
                }

                foreach (var track in _music.Values)
                    ClearSource(track.Source);

                ClearSource(_effectSource);
                if (destroyRoot && _root)
                {
                    if (Application.isPlaying)
                        Object.Destroy(_root);
                    else
                        Object.DestroyImmediate(_root);
                }
            }
            finally
            {
                _music.Clear();
                _effects.Clear();
                _musicTarget = null;
                _effectSource = null;
                _update = null;
                _root = null;
                _assets.Dispose();
            }
        }

        private void CreateSources(AudioCatalog<TMusicId, TEffectId> catalog, Transform parent)
        {
            foreach (var effect in catalog.Effects.Values)
            {
                for (var i = 0; i < effect.VariantCount; i++)
                {
                    if (!effect.GetVariant(i))
                        throw new InvalidOperationException("An effect clip was destroyed before audio initialization.");
                }
            }

            _root = new GameObject("Core Audio");
            if (parent)
                _root.transform.SetParent(parent, false);
            else if (Application.isPlaying)
                Object.DontDestroyOnLoad(_root);

            _update = _root.AddComponent<AudioServiceUpdate>();
            _update.AdvanceFade = AdvanceFade;
            _update.Release = () => Release(destroyRoot: false);

            foreach (var entry in catalog.Music)
            {
                if (!entry.Value)
                    throw new InvalidOperationException("A music clip was destroyed before audio initialization.");

                var source = AddSource(catalog.MusicGroup);
                source.clip = entry.Value;
                source.loop = true;
                source.volume = 0f;
                _music.Add(entry.Key, new MusicPlayback(source));
            }

            _effectSource = AddSource(catalog.EffectsGroup);
            foreach (var entry in catalog.Effects)
                _effects.Add(entry.Key, new EffectPlayback(entry.Value));
        }

        private AudioSource AddSource(AudioMixerGroup group)
        {
            var source = _root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.outputAudioMixerGroup = group;
            return source;
        }

        private static void ClearSource(AudioSource source)
        {
            if (!source)
                return;

            source.Stop();
            source.clip = null;
            source.outputAudioMixerGroup = null;
        }

        private void AdvanceFade(float unscaledDeltaTime)
        {
            var step = _fadeSeconds == 0f ? 1f : unscaledDeltaTime / _fadeSeconds;
            foreach (var track in _music.Values)
            {
                if (!track.Started)
                    continue;

                var target = track == _musicTarget ? 1f : 0f;
                track.Level = Mathf.MoveTowards(track.Level, target, step);
                track.Source.volume = track.Level * _musicVolume;
                if (target == 0f && track.Level == 0f)
                {
                    track.Source.Stop();
                    track.Started = false;
                }
            }
        }

        private sealed class MusicPlayback
        {
            internal readonly AudioSource Source;
            internal float Level;
            internal bool Started;

            internal MusicPlayback(AudioSource source) => Source = source;
        }

        private sealed class EffectPlayback
        {
            internal readonly AudioEffect Definition;
            internal double NextTime;
            internal int NextVariant;

            internal EffectPlayback(AudioEffect definition) => Definition = definition;
        }
    }
}
