using System.Collections.Generic;
using System.Linq;
using Core.Events;
using Core.ModifierSystem;
using Core.ResourceLoader;
using NUnit.Framework;

namespace Core.Tests.EditMode
{
    public sealed class ModifierAndStatsTests
    {
        [Test]
        public void CalculatorAppliesFlatAdditiveAndMultiplicativeChangesRegardlessOfOrder()
        {
            var calculator = new StatModifierCalculator<TestStat>(IsPercentStat);
            var modifiers = new[]
            {
                new StatModifierModel<TestStat>("flat", 2f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Item),
                new StatModifierModel<TestStat>("add1", 0.25f, TestStat.Distance, ModifierOperation.AddPercent, ModifierSource.Item),
                new StatModifierModel<TestStat>("health", 3f, TestStat.Duration, ModifierOperation.AddFlat, ModifierSource.Item),
                new StatModifierModel<TestStat>("multiply", 0.5f, TestStat.Distance, ModifierOperation.MultiplyPercent, ModifierSource.Effect),
                new StatModifierModel<TestStat>("add2", 0.25f, TestStat.Distance, ModifierOperation.AddPercent, ModifierSource.Effect),
            };

            Assert.That(calculator.Calculate(10f, TestStat.Distance, modifiers), Is.EqualTo(27f));
            Assert.That(calculator.Calculate(10f, TestStat.Distance, modifiers.Reverse()), Is.EqualTo(27f));
        }

        [TestCase(TestStat.Humidity, -0.5f, 0f)]
        [TestCase(TestStat.Humidity, 1.5f, 1f)]
        [TestCase(TestStat.Slope, -0.5f, 0f)]
        [TestCase(TestStat.Slope, 1.5f, 1f)]
        public void CalculatorClampsConfiguredPercentStatsBetweenZeroAndOne(TestStat stat, float change, float expected)
        {
            var calculator = new StatModifierCalculator<TestStat>(IsPercentStat);
            var modifiers = new[]
            {
                new StatModifierModel<TestStat>("critical", change, stat, ModifierOperation.AddFlat, ModifierSource.Effect),
            };

            Assert.That(calculator.Calculate(0f, stat, modifiers), Is.EqualTo(expected));
        }

        [Test]
        public void CalculateClampsPercentBaseBeforeDuringAndAfterAnUnrelatedModifier()
        {
            using var bus = new EventBus();
            var modifiers = new ModifierSystem<TestStat>(IsPercentStat, bus);
            var unrelated = new StatModifierModel<TestStat>("distance", 3f, TestStat.Distance,
                ModifierOperation.AddFlat, ModifierSource.Item);

            Assert.That(modifiers.Calculate("target", TestStat.Humidity, 1.2f), Is.EqualTo(1f));
            Assert.That(modifiers.ClearModifiers("target"), Is.False);

            Assert.That(modifiers.AddModifier("target", unrelated).IsValid, Is.True);
            Assert.That(modifiers.Calculate("target", TestStat.Humidity, 1.2f), Is.EqualTo(1f));

            Assert.That(modifiers.RemoveModifier("target", unrelated.Id), Is.True);
            Assert.That(modifiers.Calculate("target", TestStat.Humidity, 1.2f), Is.EqualTo(1f));
        }

        [Test]
        public void ContributionsAreIsolatedByEntityAndSnapshotSurvivesRemoval()
        {
            using var bus = new EventBus();
            var modifiers = new ModifierSystem<TestStat>(IsPercentStat, bus);
            var changed = new List<StatModifierChanged<TestStat>>();
            using var subscription = bus.Subscribe<StatModifierChanged<TestStat>>(changed.Add);
            var item = new StatModifierModel<TestStat>("item", 3f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Item);
            var effect = new StatModifierModel<TestStat>("effect", 5f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Effect);
            Assert.That(modifiers.AddModifier("A", item).IsValid, Is.True);
            Assert.That(modifiers.AddModifier("A", effect).IsValid, Is.True);
            Assert.That(modifiers.AddModifier("B", effect).IsValid, Is.True);

            Assert.That(modifiers.Calculate("A", TestStat.Distance, 10f), Is.EqualTo(18f));
            Assert.That(modifiers.AddModifier("A", effect).IsValid, Is.False);
            Assert.That(changed.Count, Is.EqualTo(3));
            var before = modifiers.GetContributions("A", TestStat.Distance);

            Assert.That(modifiers.RemoveModifiersBySource("A", ModifierSource.Effect), Is.EqualTo(1));

            Assert.That(modifiers.Calculate("A", TestStat.Distance, 10f), Is.EqualTo(13f));
            Assert.That(modifiers.GetContributions("A", TestStat.Distance).Single(), Is.SameAs(item));
            Assert.That(modifiers.GetContributions("B", TestStat.Distance).Single(), Is.SameAs(effect));
            Assert.That(before.Select(entry => (entry.Id, entry.Value, entry.Source)),
                Is.EquivalentTo(new[] { ("item", 3f, ModifierSource.Item), ("effect", 5f, ModifierSource.Effect) }));
            Assert.That(changed.Count, Is.EqualTo(4));
            Assert.That(changed[^1].EntityId, Is.EqualTo("A"));
            Assert.That(changed[^1].ModifierId, Is.EqualTo("effect"));

            subscription.Dispose();
            Assert.That(modifiers.ClearModifiers("A"), Is.True);
            Assert.That(changed.Count, Is.EqualTo(4));
        }

        [Test]
        public void IndependentlyDisposedSubscriptionsWithTheSameHandlerStopReceivingChanges()
        {
            using var bus = new EventBus();
            var modifiers = new ModifierSystem<TestStat>(IsPercentStat, bus);
            var changes = new List<StatModifierChanged<TestStat>>();
            using var first = bus.Subscribe<StatModifierChanged<TestStat>>(changes.Add);
            using var second = bus.Subscribe<StatModifierChanged<TestStat>>(changes.Add);
            var item = new StatModifierModel<TestStat>("item", 3f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Item);

            first.Dispose();
            first.Dispose();
            Assert.That(modifiers.AddModifier("target", item).IsValid, Is.True);
            Assert.That(changes, Has.Count.EqualTo(1));
            Assert.That(changes[0].ChangeType, Is.EqualTo(ModifierChangeType.Added));

            second.Dispose();
            Assert.That(modifiers.RemoveModifier("target", item.Id), Is.True);
            Assert.That(changes, Has.Count.EqualTo(1));
        }

        [Test]
        public void BulkRemovalPublishesCommittedChangesForTheMatchingEntityAndStat()
        {
            using var bus = new EventBus();
            var modifiers = new ModifierSystem<TestStat>(IsPercentStat, bus);
            var first = new StatModifierModel<TestStat>("a", 3f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Item);
            var second = new StatModifierModel<TestStat>("b", 2f, TestStat.Distance, ModifierOperation.AddFlat, ModifierSource.Item);
            var duration = new StatModifierModel<TestStat>("duration", 4f, TestStat.Duration, ModifierOperation.AddFlat,
                ModifierSource.Item);
            modifiers.AddModifier("target", first);
            modifiers.AddModifier("target", second);
            modifiers.AddModifier("target", duration);
            modifiers.AddModifier("other-target", first);
            using var lifetime = new Lifetime();
            var published = new List<(string EntityId, TestStat Stat)>();
            var changes = new List<(string ModifierId, ModifierSource Source, ModifierChangeType ChangeType, float Value)>();
            using var subscription = bus.Subscribe<StatModifierChanged<TestStat>>(change =>
            {
                published.Add((change.EntityId, change.Stat));
                if (change.EntityId == "target" && change.Stat == TestStat.Distance)
                {
                    var value = modifiers.Calculate("target", TestStat.Distance, 10f);
                    changes.Add((change.ModifierId, change.Source, change.ChangeType, value));
                }
            }, lifetime);

            Assert.That(modifiers.RemoveModifier("other-target", first.Id), Is.True);
            Assert.That(modifiers.RemoveModifier("target", duration.Id), Is.True);
            var removed = modifiers.RemoveModifiersBySource("target", ModifierSource.Item);

            lifetime.Dispose();
            Assert.That(modifiers.AddModifier("target", first).IsValid, Is.True);

            Assert.That(removed, Is.EqualTo(2));
            Assert.That(published, Is.EqualTo(new[]
            {
                ("other-target", TestStat.Distance),
                ("target", TestStat.Duration),
                ("target", TestStat.Distance),
                ("target", TestStat.Distance)
            }));
            Assert.That(changes, Is.EquivalentTo(new[]
            {
                ("a", ModifierSource.Item, ModifierChangeType.Removed, 10f),
                ("b", ModifierSource.Item, ModifierChangeType.Removed, 10f)
            }));
        }

        private static bool IsPercentStat(TestStat stat) => stat is TestStat.Humidity or TestStat.Slope;

        public enum TestStat
        {
            Distance,
            Duration,
            Humidity,
            Slope
        }
    }
}
