using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Core.Audio
{
    /// <summary>Клипы и маршруты, которые проект передаёт аудиосервису.</summary>
    /// <typeparam name="TMusicId">Тип идентификатора музыкальной темы.</typeparam>
    /// <typeparam name="TEffectId">Тип идентификатора звукового эффекта.</typeparam>
    public sealed class AudioCatalog<TMusicId, TEffectId>
        where TMusicId : notnull
        where TEffectId : notnull
    {
        internal IReadOnlyDictionary<TMusicId, AudioClip> Music { get; }
        internal IReadOnlyDictionary<TEffectId, AudioEffect> Effects { get; }
        internal AudioMixerGroup MusicGroup { get; }
        internal AudioMixerGroup EffectsGroup { get; }

        /// <summary>
        /// Копирует наборы тем и эффектов. Идентификаторы сравниваются стандартным сравнителем их типа.
        /// </summary>
        /// <param name="music">Музыкальные темы с загруженными клипами. Допускается пустой набор.</param>
        /// <param name="effects">Звуковые эффекты. Допускается пустой набор.</param>
        /// <param name="musicGroup">Необязательная выходная группа музыки.</param>
        /// <param name="effectsGroup">Необязательная выходная группа эффектов.</param>
        /// <exception cref="ArgumentNullException">Не задан один из наборов.</exception>
        /// <exception cref="ArgumentException">Отсутствует клип или определение эффекта либо идентификатор дублируется.</exception>
        public AudioCatalog(
            IReadOnlyDictionary<TMusicId, AudioClip> music,
            IReadOnlyDictionary<TEffectId, AudioEffect> effects,
            AudioMixerGroup musicGroup = null,
            AudioMixerGroup effectsGroup = null)
        {
            if (music == null)
                throw new ArgumentNullException(nameof(music));

            if (effects == null)
                throw new ArgumentNullException(nameof(effects));

            var themes = new Dictionary<TMusicId, AudioClip>(music.Count);
            foreach (var entry in music)
            {
                if (!entry.Value)
                    throw new ArgumentException("A music theme requires a live clip.", nameof(music));

                themes.Add(entry.Key, entry.Value);
            }

            var signals = new Dictionary<TEffectId, AudioEffect>(effects.Count);
            foreach (var entry in effects)
            {
                if (entry.Value == null)
                    throw new ArgumentException("An effect requires its definition.", nameof(effects));

                signals.Add(entry.Key, entry.Value);
            }

            Music = themes;
            Effects = signals;
            MusicGroup = musicGroup;
            EffectsGroup = effectsGroup;
        }
    }
}
