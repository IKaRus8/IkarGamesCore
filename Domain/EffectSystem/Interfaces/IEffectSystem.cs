using System;
using System.Collections.Generic;

namespace Core.EffectSystem.Interfaces
{
    /// <summary>
    /// Stores active effects by target and owns their stacking and expiration rules.
    /// </summary>
    public interface IEffectSystem
    {
        /// <summary>Raised after active effects change for a target, including duration ticks.</summary>
        event Action<Guid> EffectsChanged;

        /// <summary>
        /// Applies a new effect or updates the existing effect with the same id on the target.
        /// </summary>
        EffectState ApplyEffect(
            Guid targetId,
            string effectId,
            int addedStacks,
            int duration,
            int maxStacks);

        /// <summary>
        /// Returns a snapshot of the target's active effects.
        /// </summary>
        IReadOnlyCollection<EffectState> GetEffects(Guid targetId);

        /// <summary>
        /// Уменьшает сроки выбранных эффектов и удаляет истёкшие. Без фильтра уменьшает сроки всех эффектов цели.
        /// </summary>
        int AdvanceDurations(Guid targetId, Predicate<EffectState> shouldAdvance = null);

        /// <summary>
        /// Removes one effect from the target.
        /// </summary>
        bool RemoveEffect(Guid targetId, string effectId);

        /// <summary>
        /// Removes all active effects from the target.
        /// </summary>
        int RemoveAllEffects(Guid targetId);
    }
}
