using System;

namespace Core.EffectSystem
{
    public sealed class EffectState
    {
        public Guid TargetId { get; }
        public string EffectId { get; }
        public int Stacks { get; private set; }
        public int RemainingDuration { get; private set; }

        internal EffectState(
            Guid targetId,
            string effectId,
            int stacks,
            int duration)
        {
            TargetId = targetId;
            EffectId = effectId;
            Stacks = stacks;
            RemainingDuration = duration;
        }

        internal bool Reapply(int addedStacks, int duration, int maxStacks)
        {
            var stacks = (int)Math.Min((long)Stacks + addedStacks, maxStacks);
            var remainingDuration = Math.Max(RemainingDuration, duration);
            var changed = stacks != Stacks || remainingDuration != RemainingDuration;
            Stacks = stacks;
            RemainingDuration = remainingDuration;
            return changed;
        }

        internal bool AdvanceDuration()
        {
            RemainingDuration--;
            return RemainingDuration <= 0;
        }
    }
}
