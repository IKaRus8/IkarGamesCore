using System;

namespace Core.ModifierSystem
{
    public readonly struct StatModifierChanged<TStat> where TStat : struct, Enum
    {
        public string EntityId { get; }
        public string ModifierId { get; }
        public TStat Stat { get; }
        public ModifierSource Source { get; }
        public ModifierChangeType ChangeType { get; }

        public StatModifierChanged(
            string entityId,
            string modifierId,
            TStat stat,
            ModifierSource source,
            ModifierChangeType changeType)
        {
            EntityId = entityId;
            ModifierId = modifierId;
            Stat = stat;
            Source = source;
            ChangeType = changeType;
        }
    }
}
