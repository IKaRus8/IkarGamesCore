using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core.Audio
{
    /// <summary>Неизменяемое описание одного звукового эффекта.</summary>
    public sealed class AudioEffect
    {
        private readonly AudioClip[] _variants;

        internal float Gain { get; }
        internal float RepeatDelay { get; }

        /// <summary>Копирует варианты эффекта, которые будут проигрываться по кругу в указанном порядке.</summary>
        /// <param name="variants">Один или несколько загруженных клипов.</param>
        /// <param name="gain">Множитель громкости эффекта от 0 до 1.</param>
        /// <param name="repeatDelay">Минимальный интервал между запусками этого эффекта в немасштабированных секундах.</param>
        /// <exception cref="ArgumentNullException">Набор клипов не задан.</exception>
        /// <exception cref="ArgumentException">Набор пуст или содержит отсутствующий клип.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Громкость или интервал вне допустимого диапазона.</exception>
        public AudioEffect(IReadOnlyList<AudioClip> variants, float gain = 1f, float repeatDelay = 0f)
        {
            if (variants == null)
                throw new ArgumentNullException(nameof(variants));

            if (variants.Count == 0)
                throw new ArgumentException("An effect requires at least one clip.", nameof(variants));

            if (float.IsNaN(gain) || gain < 0f || gain > 1f)
                throw new ArgumentOutOfRangeException(nameof(gain));

            if (float.IsNaN(repeatDelay) || float.IsInfinity(repeatDelay) || repeatDelay < 0f)
                throw new ArgumentOutOfRangeException(nameof(repeatDelay));

            _variants = new AudioClip[variants.Count];
            for (var i = 0; i < _variants.Length; i++)
            {
                var clip = variants[i];
                if (!clip)
                    throw new ArgumentException("An effect variant requires a live clip.", nameof(variants));

                _variants[i] = clip;
            }

            Gain = gain;
            RepeatDelay = repeatDelay;
        }

        internal AudioClip GetVariant(int index) => _variants[index];

        internal int VariantCount => _variants.Length;
    }
}
