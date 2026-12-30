using System;

namespace Core.EffectSystem
{
    /// <summary>
    /// Сообщает об изменении действующих эффектов цели. Текущее состояние
    /// можно прочитать у владельца через <see cref="Interfaces.IEffectSystem.GetEffects"/>.
    /// </summary>
    public readonly struct EffectsChanged
    {
        /// <summary>Идентификатор цели, эффекты которой изменились.</summary>
        public Guid TargetId { get; }

        internal EffectsChanged(Guid targetId)
        {
            TargetId = targetId;
        }
    }
}
