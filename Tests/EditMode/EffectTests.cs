using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using EffectStore = Core.EffectSystem.EffectSystem;

namespace Core.Tests.EditMode
{
    public sealed class EffectTests
    {
        [Test]
        public void ReapplyCapsStacksAndDurationTicksOnlyTheSpecifiedTarget()
        {
            var system = new EffectStore();
            var first = Guid.NewGuid();
            var other = Guid.NewGuid();
            var changed = new List<Guid>();
            system.EffectsChanged += changed.Add;
            try
            {
                system.ApplyEffect(first, "effect", 2, 2, 3);
                system.ApplyEffect(other, "effect", 1, 4, 3);
                system.ApplyEffect(first, "effect", 2, 1, 3);

                var effect = system.GetEffects(first).Single();
                Assert.That(effect.Stacks, Is.EqualTo(3));
                Assert.That(effect.RemainingDuration, Is.EqualTo(2));

                Assert.That(system.AdvanceDurations(first), Is.Zero);
                Assert.That(system.GetEffects(first).Single().RemainingDuration, Is.EqualTo(1));
                Assert.That(system.AdvanceDurations(first), Is.EqualTo(1));
                Assert.That(system.AdvanceDurations(first), Is.Zero);

                Assert.That(system.GetEffects(first), Is.Empty);
                var untouched = system.GetEffects(other).Single();
                Assert.That(untouched.Stacks, Is.EqualTo(1));
                Assert.That(untouched.RemainingDuration, Is.EqualTo(4));
                Assert.That(changed, Is.EqualTo(new[] { first, other, first, first, first }));
            }
            finally
            {
                system.EffectsChanged -= changed.Add;
            }
        }

        [Test]
        public void AdvancingOnlyEligibleEffectsKeepsWaitingDuration()
        {
            var system = new EffectStore();
            var owner = Guid.NewGuid();
            system.ApplyEffect(owner, "pending", 1, 1, 1);
            system.ApplyEffect(owner, "active", 1, 1, 1);
            var changes = new List<Guid>();
            system.EffectsChanged += changes.Add;

            Assert.That(system.AdvanceDurations(owner, state => state.EffectId == "active"), Is.EqualTo(1));
            Assert.That(system.AdvanceDurations(owner, state => state.EffectId == "active"), Is.Zero);
            var waiting = system.GetEffects(owner).Single();
            Assert.That((waiting.EffectId, waiting.RemainingDuration), Is.EqualTo(("pending", 1)));
            Assert.That(changes, Is.EqualTo(new[] { owner }));
        }

        [Test]
        public void RemovingOneOrAllEffectsLeavesOtherTargetsUntouched()
        {
            var system = new EffectStore();
            var first = Guid.NewGuid();
            var other = Guid.NewGuid();
            system.ApplyEffect(first, "effect", 1, 1, 1);
            system.ApplyEffect(first, "remaining", 1, 1, 1);
            system.ApplyEffect(other, "effect", 1, 2, 1);

            Assert.That(system.RemoveEffect(first, "effect"), Is.True);
            Assert.That(system.RemoveEffect(first, "effect"), Is.False);
            Assert.That(system.GetEffects(first).Single().EffectId, Is.EqualTo("remaining"));
            Assert.That(system.RemoveAllEffects(first), Is.EqualTo(1));
            Assert.That(system.GetEffects(first), Is.Empty);
            Assert.That(system.GetEffects(other).Single().EffectId, Is.EqualTo("effect"));
        }

        [TestCase(true, "effect", 1, 1, 1)]
        [TestCase(false, " ", 1, 1, 1)]
        [TestCase(false, "effect", 0, 1, 1)]
        [TestCase(false, "effect", 1, -1, 1)]
        [TestCase(false, "effect", 1, 1, 0)]
        public void InvalidEffectDoesNotCreateStateOrPublishChange(bool emptyTarget, string id, int stacks,
            int duration, int maxStacks)
        {
            var system = new EffectStore();
            var target = emptyTarget ? Guid.Empty : Guid.NewGuid();
            var changed = new List<Guid>();
            system.EffectsChanged += changed.Add;
            try
            {
                Assert.That(system.ApplyEffect(target, id, stacks, duration, maxStacks), Is.Null);
                Assert.That(system.GetEffects(target), Is.Empty);
                Assert.That(changed, Is.Empty);
            }
            finally
            {
                system.EffectsChanged -= changed.Add;
            }
        }
    }
}
