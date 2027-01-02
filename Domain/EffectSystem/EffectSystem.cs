using System;
using System.Collections.Generic;
using System.Linq;
using Core.EffectSystem.Interfaces;
using Core.Events.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.EffectSystem
{
    public class EffectSystem : IEffectSystemWithExpiry
    {
        private readonly Dictionary<Guid, Dictionary<string, EffectState>> _effectsByTarget;

        private readonly IEventBus _eventBus;

        /// <summary>Создаёт систему эффектов, публикующую изменения в общей шине.</summary>
        public EffectSystem(IEventBus eventBus)
        {
            _eventBus = eventBus;
            _effectsByTarget = new Dictionary<Guid, Dictionary<string, EffectState>>();
        }

        public EffectState ApplyEffect(
            Guid targetId,
            string effectId,
            int addedStacks,
            int duration,
            int maxStacks)
        {
            if (!ValidateApplication(targetId, effectId, addedStacks, duration, maxStacks))
            {
                return null;
            }

            var effects = GetOrCreateEffects(targetId);

            if (effects.TryGetValue(effectId, out var state))
            {
                if (state.Reapply(addedStacks, duration, maxStacks))
                {
                    PublishChanged(targetId);
                }

                return state;
            }

            state = new EffectState(
                targetId,
                effectId,
                Math.Min(addedStacks, maxStacks),
                duration);

            effects.Add(effectId, state);
            PublishChanged(targetId);
            return state;
        }

        public IReadOnlyCollection<EffectState> GetEffects(Guid targetId)
        {
            if (targetId == Guid.Empty || !_effectsByTarget.TryGetValue(targetId, out var effects))
            {
                return Array.Empty<EffectState>();
            }

            return effects.Values.Select(effect => new EffectState(
                effect.TargetId, effect.EffectId, effect.Stacks, effect.RemainingDuration)).ToArray();
        }

        public int AdvanceDurations(Guid targetId, Predicate<EffectState> shouldAdvance = null)
        {
            return AdvanceDurationsAndGetExpiredIds(targetId, shouldAdvance).Count;
        }

        public IReadOnlyList<string> AdvanceDurationsAndGetExpiredIds(
            Guid targetId, Predicate<EffectState> shouldAdvance = null)
        {
            if (targetId == Guid.Empty || !_effectsByTarget.TryGetValue(targetId, out var effects))
            {
                return Array.Empty<string>();
            }

            var expiredEffectIds = new List<string>();

            var advanced = false;
            foreach (var effect in effects.Values)
            {
                if (shouldAdvance != null && !shouldAdvance(effect))
                {
                    continue;
                }

                advanced = true;
                if (effect.AdvanceDuration())
                {
                    expiredEffectIds.Add(effect.EffectId);
                }
            }

            foreach (var effectId in expiredEffectIds)
            {
                effects.Remove(effectId);
            }

            if (effects.Count == 0)
            {
                _effectsByTarget.Remove(targetId);
            }

            if (advanced)
            {
                PublishChanged(targetId);
            }

            if (expiredEffectIds.Count == 0)
            {
                return Array.Empty<string>();
            }

            return expiredEffectIds.AsReadOnly();
        }

        public bool RemoveEffect(Guid targetId, string effectId)
        {
            if (targetId == Guid.Empty ||
                string.IsNullOrWhiteSpace(effectId) ||
                !_effectsByTarget.TryGetValue(targetId, out var effects) ||
                !effects.Remove(effectId))
            {
                return false;
            }

            if (effects.Count == 0)
            {
                _effectsByTarget.Remove(targetId);
            }

            PublishChanged(targetId);
            return true;
        }

        public int RemoveAllEffects(Guid targetId)
        {
            if (targetId == Guid.Empty || !_effectsByTarget.TryGetValue(targetId, out var effects))
            {
                return 0;
            }

            var removedCount = effects.Count;
            _effectsByTarget.Remove(targetId);
            PublishChanged(targetId);
            return removedCount;
        }

        private void PublishChanged(Guid targetId) => _eventBus.Publish(new EffectsChanged(targetId));

        private Dictionary<string, EffectState> GetOrCreateEffects(Guid targetId)
        {
            if (!_effectsByTarget.TryGetValue(targetId, out var effects))
            {
                effects = new Dictionary<string, EffectState>(StringComparer.Ordinal);
                _effectsByTarget.Add(targetId, effects);
            }

            return effects;
        }

        private static bool ValidateApplication(
            Guid targetId,
            string effectId,
            int addedStacks,
            int duration,
            int maxStacks)
        {
            if (targetId == Guid.Empty)
            {
                CustomLogger.LogWarning("EffectSystem.ApplyEffect ignored: targetId is empty.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(effectId))
            {
                CustomLogger.LogWarning("EffectSystem.ApplyEffect ignored: effectId is null or empty.");
                return false;
            }

            if (addedStacks <= 0)
            {
                CustomLogger.LogWarning("EffectSystem.ApplyEffect ignored: addedStacks must be positive.");
                return false;
            }

            if (duration <= 0)
            {
                CustomLogger.LogWarning("EffectSystem.ApplyEffect ignored: duration must be positive.");
                return false;
            }

            if (maxStacks <= 0)
            {
                CustomLogger.LogWarning("EffectSystem.ApplyEffect ignored: maxStacks must be positive.");
                return false;
            }

            return true;
        }
    }
}
