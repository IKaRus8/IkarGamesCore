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

        internal void Reapply(int addedStacks, int duration, int maxStacks)
        {
            Stacks = (int)Math.Min((long)Stacks + addedStacks, maxStacks);
            RemainingDuration = Math.Max(RemainingDuration, duration);
        }

        internal bool AdvanceDuration()
        {
            RemainingDuration--;
            return RemainingDuration <= 0;
        }
    }
}
