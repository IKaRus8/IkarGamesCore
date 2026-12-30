using System;
using Core.ModifierSystem.Interfaces;

namespace Core.ModifierSystem
{
    /// <summary>Неизменяемые данные численного вклада в характеристику.</summary>
    public sealed class StatModifierModel<TStat> : IStatModifierModel<TStat> where TStat : struct, Enum
    {
        /// <inheritdoc />
        public string Id { get; }
        /// <inheritdoc />
        public float Value { get; }
        /// <inheritdoc />
        public TStat Stat { get; }
        /// <inheritdoc />
        public ModifierOperation Operation { get; }
        /// <inheritdoc />
        public ModifierSource Source { get; }
        /// <inheritdoc />
        public string SourceId { get; }

        public StatModifierModel(
            string id,
            float value,
            TStat stat,
            ModifierOperation operation,
            ModifierSource source,
            string sourceId = null)
        {
            Id = id;
            Value = value;
            Stat = stat;
            Operation = operation;
            Source = source;
            SourceId = sourceId;
        }
    }
}
