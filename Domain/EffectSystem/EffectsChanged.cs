using System;

namespace Core.EffectSystem
{
    /// <summary>
    /// Сообщает об изменении действующих эффектов цели. Текущее состояние
    /// можно прочитать у владельца через <see cref="Interfaces.IEffectSystem.GetEffects"/>.
    /// </summary>
    public readonly struct EffectsChanged
    {
        /// <summary>Идентификатор экземпляра системы эффектов.</summary>
        public Guid OwnerId { get; }

        /// <summary>Идентификатор цели, эффекты которой изменились.</summary>
        public Guid TargetId { get; }

        internal EffectsChanged(Guid ownerId, Guid targetId)
        {
            OwnerId = ownerId;
            TargetId = targetId;
        }
    }
}
