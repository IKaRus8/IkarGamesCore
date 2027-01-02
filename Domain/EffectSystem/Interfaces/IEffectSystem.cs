using System;
using System.Collections.Generic;

namespace Core.EffectSystem.Interfaces
{
    /// <summary>
    /// Владеет действующими эффектами целей и правилами их накопления и истечения.
    /// </summary>
    /// <remarks>
    /// Изменения публикуются как <see cref="EffectsChanged"/> с идентификатором цели.
    /// </remarks>
    public interface IEffectSystem
    {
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
        /// Возвращает снимок действующих эффектов цели, который сохраняет значения на момент запроса.
        /// </summary>
        IReadOnlyCollection<EffectState> GetEffects(Guid targetId);

        /// <summary>
        /// Уменьшает сроки выбранных эффектов и удаляет истёкшие. Без фильтра уменьшает сроки всех эффектов цели.
        /// </summary>
        /// <returns>Количество истёкших эффектов.</returns>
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
