using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Core.Currencies;
using Core.Events;
using Core.Purchase;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Core.Rewards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace IkarGames.Samples.Economy.Tests
{
    public sealed class EconomyProfileTests
    {
        private string _directory;
        private string ProfilePath => Path.Combine(_directory, "profile.json");

        [SetUp]
        public void CreateProfileDirectory()
        {
            _directory = Path.Combine(Path.GetTempPath(), "IkarGames.Economy.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
        }

        [TearDown]
        public void RemoveProfileDirectory() => Directory.Delete(_directory, recursive: true);

        [Test]
        public void ReopenedProfileRestoresChoiceAndRejectsRepeatedClaims()
        {
            string claimId;
            using (var profile = new EconomyProfile(ProfilePath))
            {
                Assert.That(profile.Balance, Is.EqualTo(100f));
                var purchase = profile.Buy();
                var pending = profile.ReadPendingRewards().Single();

                Assert.That(purchase.IsSuccess, Is.True);
                Assert.That(pending.Source, Is.EqualTo(purchase.TransactionId));
                Assert.That(profile.Balance, Is.EqualTo(75f));
                claimId = pending.Id;
            }

            using (var profile = new EconomyProfile(ProfilePath))
            {
                var pending = profile.ReadPendingRewards().Single();
                Assert.That(pending.Id, Is.EqualTo(claimId));
                Assert.That(((ChoiceReward)pending.Reward).Options.Select(option => option.Amount),
                    Is.EqualTo(new[] { 10f, 20f }));
                Assert.That(profile.Balance, Is.EqualTo(75f));
                Assert.That(profile.TryClaimReward(claimId, 2), Is.False);
                Assert.That(profile.TryClaimReward(claimId, 1), Is.True);
                Assert.That(profile.TryClaimReward(claimId, 0), Is.False);
                Assert.That(profile.Balance, Is.EqualTo(95f));
                Assert.That(profile.ReadPendingRewards(), Is.Empty);
            }

            using var reopened = new EconomyProfile(ProfilePath);
            Assert.That(reopened.TryClaimReward(claimId, 1), Is.False);
            Assert.That(reopened.Balance, Is.EqualTo(95f));
            Assert.That(reopened.ReadPendingRewards(), Is.Empty);
        }

        [Test]
        public void FailedSaveCanBeRetriedWithoutChargingOrQueuingAgain()
        {
            var temporarySavePath = ProfilePath + ".tmp";
            string claimId;
            using (var profile = new EconomyProfile(ProfilePath))
            {
                Directory.CreateDirectory(temporarySavePath);
                LogAssert.Expect(LogType.Error, new Regex("is pending save"));

                Assert.That(profile.Buy().IsSuccess, Is.True);
                claimId = profile.ReadPendingRewards().Single().Id;
                Assert.That(profile.Balance, Is.EqualTo(75f));
                Assert.That(profile.SaveError, Is.Not.Empty);
                Assert.That(profile.TrySave(), Is.False);

                using (var persisted = new EconomyProfile(ProfilePath))
                {
                    Assert.That(persisted.Balance, Is.EqualTo(100f));
                    Assert.That(persisted.ReadPendingRewards(), Is.Empty);
                }

                Directory.Delete(temporarySavePath);
                Assert.That(profile.TrySave(), Is.True);
                Assert.That(profile.SaveError, Is.Null);
                Assert.That(profile.Balance, Is.EqualTo(75f));
                Assert.That(profile.ReadPendingRewards().Single().Id, Is.EqualTo(claimId));
            }

            using var reopened = new EconomyProfile(ProfilePath);
            Assert.That(reopened.Balance, Is.EqualTo(75f));
            Assert.That(reopened.ReadPendingRewards().Single().Id, Is.EqualTo(claimId));
        }

        [Test]
        public void DeclinedPurchaseLeavesQueueUnchangedAndZeroBalanceStaysZero()
        {
            using (var profile = new EconomyProfile(ProfilePath))
            {
                for (var index = 0; index < 4; index++)
                    Assert.That(profile.Buy().IsSuccess, Is.True);

                var pendingIds = profile.ReadPendingRewards().Select(reward => reward.Id).ToArray();

                Assert.That(profile.Buy().Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
                Assert.That(profile.Balance, Is.Zero);
                Assert.That(profile.ReadPendingRewards().Select(reward => reward.Id), Is.EquivalentTo(pendingIds));
            }

            using var reopened = new EconomyProfile(ProfilePath);
            Assert.That(reopened.Balance, Is.Zero);
            Assert.That(reopened.ReadPendingRewards().Count, Is.EqualTo(4));
        }

        [Test]
        public void ProfilePublishesChangesOnlyToActiveLifetimeSubscribers()
        {
            using var profile = new EconomyProfile(ProfilePath);
            using ILifetime lifetime = new Lifetime();
            var balances = new List<float>();
            var queueSizes = new List<int>();

            Assert.That(profile.Balance, Is.EqualTo(100f));
            Assert.That(profile.ReadPendingRewards(), Is.Empty);
            profile.Events.Subscribe<CurrencyBalanceChanged>(change => balances.Add(change.Balance), lifetime);
            profile.Events.Subscribe<EconomyProfile.PendingRewardsChanged>(
                _ => queueSizes.Add(profile.ReadPendingRewards().Count), lifetime);
            Assert.That(balances, Is.Empty);
            Assert.That(queueSizes, Is.Empty);

            Assert.That(profile.Buy().IsSuccess, Is.True);
            Assert.That(balances, Is.EqualTo(new[] { 75f }));
            Assert.That(queueSizes, Is.EqualTo(new[] { 1 }));

            lifetime.Dispose();
            Assert.That(profile.TryClaimReward(profile.ReadPendingRewards().Single().Id, 0), Is.True);
            Assert.That(profile.Balance, Is.EqualTo(85f));
            Assert.That(profile.ReadPendingRewards(), Is.Empty);
            Assert.That(balances, Has.Count.EqualTo(1));
            Assert.That(queueSizes, Has.Count.EqualTo(1));
        }
    }
}
