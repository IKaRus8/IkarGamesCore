using System;
using System.Collections.Generic;

namespace Core.EffectSystem.Interfaces
{
    /// <summary>
    /// Владеет действующими эффектами целей и правилами их накопления и истечения.
    /// </summary>
    public interface IEffectSystem
    {
        /// <summary>Идентификатор владельца для фильтрации уведомлений <see cref="EffectsChanged"/>.</summary>
        Guid OwnerId { get; }

        /// <summary>
        /// Применяет эффект или обновляет состояние эффекта с тем же идентификатором у цели.
        /// </summary>
        EffectState ApplyEffect(
            Guid targetId,
            string effectId,
            int addedStacks,
            int duration,
            int maxStacks);

        /// <summary>
        /// Возвращает текущий список действующих эффектов цели.
        /// </summary>
        IReadOnlyCollection<EffectState> GetEffects(Guid targetId);

        /// <summary>
        /// Уменьшает сроки выбранных эффектов и удаляет истёкшие. Без фильтра уменьшает сроки всех эффектов цели.
        /// </summary>
        int AdvanceDurations(Guid targetId, Predicate<EffectState> shouldAdvance = null);

        /// <summary>
        /// Удаляет указанный эффект у цели.
        /// </summary>
        bool RemoveEffect(Guid targetId, string effectId);

        /// <summary>
        /// Удаляет все действующие эффекты у цели.
        /// </summary>
        int RemoveAllEffects(Guid targetId);
    }
}
