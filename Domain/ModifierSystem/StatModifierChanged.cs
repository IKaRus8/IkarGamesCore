using System;

namespace Core.ModifierSystem
{
    /// <summary>Изменение модификатора, зафиксированное в хранилище владельца.</summary>
    public readonly struct StatModifierChanged<TStat> where TStat : struct, Enum
    {
        /// <summary>Идентификатор экземпляра системы модификаторов.</summary>
        public Guid OwnerId { get; }

        /// <summary>Идентификатор сущности, которой принадлежит модификатор.</summary>
        public string EntityId { get; }

        /// <summary>Идентификатор изменённого модификатора.</summary>
        public string ModifierId { get; }

        /// <summary>Характеристика, на которую влияет модификатор.</summary>
        public TStat Stat { get; }

        /// <summary>Вид источника модификатора.</summary>
        public ModifierSource Source { get; }

        /// <summary>Операция, изменившая набор модификаторов.</summary>
        public ModifierChangeType ChangeType { get; }

        internal StatModifierChanged(
            Guid ownerId,
            string entityId,
            string modifierId,
            TStat stat,
            ModifierSource source,
            ModifierChangeType changeType)
        {
            OwnerId = ownerId;
            EntityId = entityId;
            ModifierId = modifierId;
            Stat = stat;
            Source = source;
            ChangeType = changeType;
        }
    }
}
