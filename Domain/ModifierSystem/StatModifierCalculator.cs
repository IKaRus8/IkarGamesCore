using System;
using System.Collections.Generic;
using Core.ModifierSystem.Interfaces;

namespace Core.ModifierSystem
{
    public class StatModifierCalculator<TStat> where TStat : struct, Enum
    {
        private readonly Func<TStat, bool> _isPercentStat;

        /// <summary>Получает правило выбора характеристик, ограниченных диапазоном от нуля до единицы.</summary>
        public StatModifierCalculator(Func<TStat, bool> isPercentStat)
        {
            _isPercentStat = isPercentStat ?? throw new ArgumentNullException(nameof(isPercentStat));
        }

        public float Calculate(float baseValue, TStat stat, IEnumerable<IStatModifierModel<TStat>> modifiers)
        {
            var flat = 0f;
            var additivePercent = 0f;
            var multiplier = 1f;

            foreach (var modifier in modifiers)
            {
                if (!EqualityComparer<TStat>.Default.Equals(modifier.Stat, stat))
                {
                    continue;
                }

                switch (modifier.Operation)
                {
                    case ModifierOperation.AddFlat:
                        flat += modifier.Value;
                        break;
                    case ModifierOperation.AddPercent:
                        additivePercent += modifier.Value;
                        break;
                    case ModifierOperation.MultiplyPercent:
                        multiplier *= 1f + modifier.Value;
                        break;
                }
            }

            var result = (baseValue + flat) * (1f + additivePercent) * multiplier;

            return _isPercentStat(stat) ? Clamp01(result) : result;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f)
            {
                return 0f;
            }

            return value > 1f ? 1f : value;
        }
    }
}
