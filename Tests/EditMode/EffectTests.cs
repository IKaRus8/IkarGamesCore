using System;
using System.Collections.Generic;
using System.Linq;
using Core.EffectSystem;
using Core.EffectSystem.Interfaces;
using Core.Events;
using Core.ResourceLoader;
using NUnit.Framework;
using EffectStore = Core.EffectSystem.EffectSystem;

namespace Core.Tests.EditMode
{
    public sealed class EffectTests
    {
        [Test]
        public void ReapplyCapsStacksAndDurationTicksOnlyTheSpecifiedTarget()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var first = Guid.NewGuid();
            var other = Guid.NewGuid();
            var changed = new List<Guid>();
            using var subscription = bus.Subscribe<EffectsChanged>(change => changed.Add(change.TargetId));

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

        [Test]
        public void SnapshotRetainsOriginalStacksAndDurationAfterReapplicationAndTick()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var target = Guid.NewGuid();
            system.ApplyEffect(target, "effect", 1, 3, 3);
            var snapshot = system.GetEffects(target).Single();

            var reapplied = system.ApplyEffect(target, "effect", 1, 5, 3);

            Assert.That((reapplied.Stacks, reapplied.RemainingDuration), Is.EqualTo((2, 5)));
            Assert.That((snapshot.Stacks, snapshot.RemainingDuration), Is.EqualTo((1, 3)));

            Assert.That(system.AdvanceDurations(target), Is.Zero);
            var current = system.GetEffects(target).Single();

            Assert.That((current.Stacks, current.RemainingDuration), Is.EqualTo((2, 4)));
            Assert.That((snapshot.TargetId, snapshot.EffectId, snapshot.Stacks, snapshot.RemainingDuration),
                Is.EqualTo((target, "effect", 1, 3)));
        }

        [Test]
        public void ReapplyingWithoutChangingStateDoesNotPublish()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var target = Guid.NewGuid();
            system.ApplyEffect(target, "effect", 2, 3, 2);
            var durations = new List<int>();
            using var subscription = bus.Subscribe<EffectsChanged>(_ =>
                durations.Add(system.GetEffects(target).Single().RemainingDuration));

            system.ApplyEffect(target, "effect", 1, 1, 2);
            Assert.That(durations, Is.Empty);

            var refreshed = system.ApplyEffect(target, "effect", 1, 5, 2);

            Assert.That(refreshed.Stacks, Is.EqualTo(2));
            Assert.That(durations, Is.EqualTo(new[] { 5 }));
        }

        [Test]
        public void ChangesIdentifyTheirTargetAfterStateIsCommitted()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var target = Guid.NewGuid();
            var otherTarget = Guid.NewGuid();
            using var lifetime = new Lifetime();
            var published = new List<Guid>();
            var observed = new List<int>();
            using var subscription = bus.Subscribe<EffectsChanged>(change =>
            {
                published.Add(change.TargetId);
                if (change.TargetId == target)
                {
                    observed.Add(system.GetEffects(target).Count);
                }
            }, lifetime);

            system.ApplyEffect(otherTarget, "effect", 1, 1, 1);
            system.ApplyEffect(target, "effect", 1, 1, 1);
            system.ApplyEffect(target, "another", 1, 1, 1);
            var expired = system.AdvanceDurations(target);

            lifetime.Dispose();
            Assert.That(system.ApplyEffect(target, "after-lifetime", 1, 1, 1), Is.Not.Null);

            Assert.That(expired, Is.EqualTo(2));
            Assert.That(published, Is.EqualTo(new[] { otherTarget, target, target, target }));
            Assert.That(observed, Is.EqualTo(new[] { 1, 2, 0 }));
        }

        [Test]
        public void AdvancingOnlyEligibleEffectsKeepsWaitingDuration()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var owner = Guid.NewGuid();
            system.ApplyEffect(owner, "pending", 1, 1, 1);
            system.ApplyEffect(owner, "active", 1, 1, 1);
            var changes = new List<Guid>();
            using var subscription = bus.Subscribe<EffectsChanged>(change => changes.Add(change.TargetId));

            Assert.That(system.AdvanceDurations(owner, state => state.EffectId == "active"), Is.EqualTo(1));
            Assert.That(system.AdvanceDurations(owner, state => state.EffectId == "active"), Is.Zero);
            var waiting = system.GetEffects(owner).Single();
            Assert.That((waiting.EffectId, waiting.RemainingDuration), Is.EqualTo(("pending", 1)));
            Assert.That(changes, Is.EqualTo(new[] { owner }));
        }

        [Test]
        public void AdvanceReturnsOnlyEligibleExpiredIdsForTheSelectedTarget()
        {
            using var bus = new EventBus();
            IEffectSystemWithExpiry system = new EffectStore(bus);
            var target = Guid.NewGuid();
            var other = Guid.NewGuid();
            system.ApplyEffect(target, "pending", 1, 1, 1);
            system.ApplyEffect(target, "first", 1, 1, 1);
            system.ApplyEffect(target, "second", 1, 1, 1);
            system.ApplyEffect(target, "later", 1, 3, 1);
            system.ApplyEffect(other, "other-only", 1, 1, 1);
            var changes = new List<Guid>();
            using var subscription = bus.Subscribe<EffectsChanged>(change => changes.Add(change.TargetId));

            var expired = system.AdvanceDurationsAndGetExpiredIds(target, state => state.EffectId != "pending");

            Assert.That(expired, Is.EquivalentTo(new[] { "first", "second" }));
            Assert.That(system.GetEffects(target).Select(state => (state.EffectId, state.RemainingDuration)),
                Is.EquivalentTo(new[] { ("pending", 1), ("later", 2) }));
            Assert.That(system.GetEffects(other).Single().RemainingDuration, Is.EqualTo(1));
            Assert.That(changes, Is.EqualTo(new[] { target }));

            Assert.That(system.AdvanceDurationsAndGetExpiredIds(target, state => state.EffectId == "later"), Is.Empty);
            Assert.That(system.AdvanceDurationsAndGetExpiredIds(Guid.NewGuid()), Is.Empty);
            Assert.That(changes, Is.EqualTo(new[] { target, target }));
        }

        [Test]
        public void RemovingOneOrAllEffectsLeavesOtherTargetsUntouched()
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var first = Guid.NewGuid();
            var other = Guid.NewGuid();
            system.ApplyEffect(first, "effect", 1, 1, 1);
            system.ApplyEffect(first, "remaining", 1, 1, 1);
            system.ApplyEffect(other, "effect", 1, 2, 1);
            var changes = new List<Guid>();
            using var subscription = bus.Subscribe<EffectsChanged>(change => changes.Add(change.TargetId));

            Assert.That(system.RemoveEffect(first, "effect"), Is.True);
            Assert.That(system.RemoveEffect(first, "effect"), Is.False);
            Assert.That(system.GetEffects(first).Single().EffectId, Is.EqualTo("remaining"));
            Assert.That(system.RemoveAllEffects(first), Is.EqualTo(1));
            Assert.That(system.RemoveAllEffects(first), Is.Zero);
            Assert.That(system.GetEffects(first), Is.Empty);
            Assert.That(system.GetEffects(other).Single().EffectId, Is.EqualTo("effect"));
            Assert.That(changes, Is.EqualTo(new[] { first, first }));
        }

        [TestCase(true, "effect", 1, 1, 1)]
        [TestCase(false, " ", 1, 1, 1)]
        [TestCase(false, "effect", 0, 1, 1)]
        [TestCase(false, "effect", 1, -1, 1)]
        [TestCase(false, "effect", 1, 1, 0)]
        public void InvalidEffectDoesNotCreateStateOrPublishChange(bool emptyTarget, string id, int stacks,
            int duration, int maxStacks)
        {
            using var bus = new EventBus();
            var system = new EffectStore(bus);
            var target = emptyTarget ? Guid.Empty : Guid.NewGuid();
            var changed = new List<EffectsChanged>();
            using var subscription = bus.Subscribe<EffectsChanged>(changed.Add);

            Assert.That(system.ApplyEffect(target, id, stacks, duration, maxStacks), Is.Null);
            Assert.That(system.GetEffects(target), Is.Empty);
            Assert.That(changed, Is.Empty);
        }
    }
}
