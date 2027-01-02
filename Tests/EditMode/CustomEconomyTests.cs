using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core.Currencies;
using Core.Events;
using Core.Inventory;
using Core.Inventory.Interfaces;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves;
using Core.Saves.Interfaces;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using InventoryStore = Core.Inventory.Inventory;

namespace Core.Tests.EditMode
{
    public sealed class CustomEconomyTests
    {
        private const string WoodType = "Timber";
        private const string ToolType = "equipment.tool";
        private const string ChoiceType = "choice";
        private const string WoodId = "wood";
        private const string ToolId = "hammer";

        [Test]
        public void CustomResourceHandlersPayAndRestoreBalancesItemsAndPendingRewards()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "save.json");
            try
            {
                string claimId;
                var saves = new JsonSaveStore(file, new CustomItemConverter());
                using var bus = new EventBus();
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    var inventory = new InventoryStore(saves);
                    var wood = new WoodHandler(currencies);
                    var tool = new ToolHandler(inventory);
                    var pending = new PendingRewardService(inventory, saves);
                    var rewards = CreateRewards(wood, tool, pending, saves);
                    var costs = new PurchaseCostHandlers(new IPurchaseCostHandler[] { wood, tool });
                    var purchases = new PurchaseService(costs, rewards, pending, saves);

                    Assert.That(rewards.GrantRewardsImmediately(new[] { Wood(8), Tool(2) }).Count, Is.EqualTo(2));
                    var product = Offer(Wood(2), Tool(1), Wood(3));
                    Assert.That(purchases.Check(product).IsSuccess, Is.True);
                    Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(8));
                    Assert.That(inventory.TryGet<ToolItem>(ToolId, out var before), Is.True);
                    Assert.That(before.Amount, Is.EqualTo(2));

                    var purchase = purchases.Buy(product);
                    Assert.That(purchase.IsSuccess, Is.True);
                    Assert.That(wood.BalanceChecks, Is.EqualTo(2));
                    Assert.That(wood.SpendCalls, Is.EqualTo(1));
                    Assert.That(tool.ResolveCalls, Is.EqualTo(2));
                    var reward = pending.GetPendingRewards().Single();
                    Assert.That(reward.Source, Is.EqualTo(purchase.TransactionId));
                    Assert.That(reward.Type, Is.EqualTo(PendingReward.ResourceType));
                    Assert.That(reward.Type, Is.Not.EqualTo(reward.Reward.Type));
                    claimId = reward.Id;
                }

                saves = new JsonSaveStore(file, new CustomItemConverter());
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    var inventory = new InventoryStore(saves);
                    var pending = new PendingRewardService(inventory, saves);
                    var rewards = CreateRewards(new WoodHandler(currencies), new ToolHandler(inventory), pending, saves);

                    Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(3));
                    Assert.That(inventory.TryGet<ToolItem>(ToolId, out var item), Is.True);
                    Assert.That(item.Amount, Is.EqualTo(1));
                    Assert.That(pending.TryGet(claimId, out var reward), Is.True);
                    Assert.That((reward.Reward.Type, reward.Reward.Id, reward.Reward.Amount),
                        Is.EqualTo((ToolType, ToolId, 2f)));
                    Assert.That(rewards.TryClaimReward(claimId), Is.True);
                    Assert.That(item.Amount, Is.EqualTo(1));
                    Assert.That(rewards.TryClaimReward(claimId), Is.False);
                }

                saves = new JsonSaveStore(file, new CustomItemConverter());
                var restored = new InventoryStore(saves);
                Assert.That(restored.TryGet<ToolItem>(ToolId, out var restoredItem), Is.True);
                Assert.That(restoredItem.Amount, Is.EqualTo(3));
                Assert.That(new PendingRewardService(restored, saves).TryGet(claimId, out _), Is.False);
                Assert.That(saves.Get<float>("save.wood"), Is.EqualTo(3));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void ToolClaimPreservesBothEntriesOnTypeConflictAndSucceedsOnceAfterTheIdIsFreed()
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var rewards = new RewardService(new List<IRewardHandler> { new ToolHandler(inventory) }, pending, saves);
            var blocker = new OtherToolItem(ToolId);
            inventory.Set(blocker);
            var claimId = pending.Add(Tool(2), "purchase");
            Assert.That(pending.TryGet(claimId, out var queued), Is.True);
            saves.Writes.Clear();

            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(inventory.Items[ToolId], Is.SameAs(blocker));
            Assert.That(pending.TryGet(claimId, out var retained), Is.True);
            Assert.That(retained, Is.SameAs(queued));
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(inventory.TryConsume(ToolId), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(pending.TryGet(claimId, out _), Is.False);
            Assert.That(inventory.TryGet<ToolItem>(ToolId, out var granted), Is.True);
            Assert.That(granted.Amount, Is.EqualTo(2));
        }

        [TestCase(int.MaxValue - 2, true, int.MaxValue)]
        [TestCase(int.MaxValue - 1, false, int.MaxValue - 1)]
        public void ToolClaimChecksThatTheUpdatedStackFitsAnInt(int initialAmount, bool claimed, int expectedAmount)
        {
            var saves = new MemorySaveService();
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var rewards = new RewardService(new List<IRewardHandler> { new ToolHandler(inventory) }, pending, saves);
            inventory.Set(new ToolItem(ToolId, initialAmount));
            var claimId = pending.Add(Tool(2), "purchase");

            Assert.That(rewards.TryClaimReward(claimId), Is.EqualTo(claimed));
            Assert.That(inventory.TryGet<ToolItem>(ToolId, out var item), Is.True);
            Assert.That(item.Amount, Is.EqualTo(expectedAmount));
            Assert.That(pending.TryGet(claimId, out _), Is.EqualTo(!claimed));
        }

        [Test]
        public void PendingRewardAddReturnsNullAndDoesNotFlushWhenInventoryRefusesTheEntry()
        {
            var saves = new MemorySaveService();
            var inventory = new RefusingInventory(saves);
            var pending = new PendingRewardService(inventory, saves);

            Assert.That(pending.Add(Tool(2), "purchase"), Is.Null);
            Assert.That(inventory.Items, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
        }

        [Test]
        public void BuiltInPendingRewardsRoundTripAndClaimExactlyOnce()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            var file = Path.Combine(directory.FullName, "save.json");
            try
            {
                const float ordinaryAmount = 3f;
                var choice = new ChoiceReward(ChoiceType, new[] { Wood(5f), Wood(7f) });
                string source;
                (string Ordinary, string Choice) ids;
                var saves = new JsonSaveStore(file);
                using var bus = new EventBus();
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    var inventory = new InventoryStore(saves);
                    var pending = new PendingRewardService(inventory, saves);
                    var wood = new WoodHandler(currencies);
                    var rewards = new RewardService(new List<IRewardHandler> { wood }, pending, saves);
                    var purchases = new PurchaseService(new PurchaseCostHandlers(new[] { wood }), rewards, pending, saves);
                    var product = new Product("carpentry", new IResourceModel[] { Wood(ordinaryAmount), choice },
                        new ResourcePrice(new[] { Wood(2f) }));
                    Assert.That(currencies.TryAddCurrency(WoodId, 8f), Is.True);

                    var purchase = purchases.Buy(product);
                    Assert.That(purchase.IsSuccess, Is.True);
                    source = purchase.TransactionId;
                    Assert.That(source, Is.Not.Empty);
                    saves.Flush();

                    ids = AssertPendingPurchase(pending, source);
                    Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(6f));
                }

                var document = JObject.Parse(File.ReadAllText(file));
                Assert.That((int)document["version"], Is.EqualTo(1));
                var written = document["values"]["save.inventory"];
                Assert.That(JToken.DeepEquals(written[ids.Ordinary], JObject.FromObject(
                    new PendingReward(ids.Ordinary, source, Wood(ordinaryAmount)))), Is.True);
                Assert.That(JToken.DeepEquals(written[ids.Choice], JObject.FromObject(
                    new PendingReward(ids.Choice, source, choice))), Is.True);

                saves = new JsonSaveStore(file);
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    var pending = new PendingRewardService(new InventoryStore(saves), saves);
                    var rewards = new RewardService(new List<IRewardHandler> { new WoodHandler(currencies) }, pending, saves);

                    Assert.That(AssertPendingPurchase(pending, source), Is.EqualTo(ids));
                    Assert.That(rewards.TryClaimReward(ids.Choice), Is.False);
                    Assert.That(rewards.TryClaimReward(ids.Choice, 2), Is.False);
                    Assert.That(rewards.TryClaimReward(ids.Choice, 1), Is.True);
                    Assert.That(rewards.TryClaimReward(ids.Choice, 1), Is.False);
                    Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(13f));
                    Assert.That(pending.GetPendingRewards().Single().Id, Is.EqualTo(ids.Ordinary));
                    Assert.That(rewards.TryClaimReward(ids.Ordinary), Is.True);
                }

                saves = new JsonSaveStore(file);
                using var restoredCurrencies = new CurrenciesController(saves, bus);
                var restoredPending = new PendingRewardService(new InventoryStore(saves), saves);
                var restoredRewards = new RewardService(new List<IRewardHandler> { new WoodHandler(restoredCurrencies) },
                    restoredPending, saves);
                Assert.That(restoredPending.GetPendingRewards(), Is.Empty);
                Assert.That(restoredRewards.TryClaimReward(ids.Choice, 1), Is.False);
                Assert.That(restoredRewards.TryClaimReward(ids.Ordinary), Is.False);
                Assert.That(restoredCurrencies.GetCurrency(WoodId).Balance, Is.EqualTo(16f));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void ConsumerResourceConvertersRoundTripPendingRewardsAndChoiceOptions()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            try
            {
                var choiceReader = new DefaultShapeChoiceConverter();
                var profiles = new (JsonConverter[] Converters, bool CompactChoice)[]
                {
                    (new JsonConverter[] { new CompactResourceConverter(false) }, false),
                    (new JsonConverter[] { new CompactResourceConverter(true) }, true),
                    (new JsonConverter[] { new CompactResourceConverter(false), choiceReader }, false)
                };
                var profileIndex = 0;
                foreach (var profile in profiles)
                {
                    var file = Path.Combine(directory.FullName, $"save-{profileIndex++}.json");
                    var saves = new JsonSaveStore(file, profile.Converters);
                    var pending = new PendingRewardService(new InventoryStore(saves), saves);
                    string ordinaryId = null;
                    string choiceId = null;
                    saves.StageBatch(() =>
                    {
                        ordinaryId = pending.Add(Wood(3f), "purchase");
                        choiceId = pending.Add(new ChoiceReward(ChoiceType, new[] { Wood(5f), Wood(7f) }), "purchase");
                    });
                    saves.Flush();

                    var written = JObject.Parse(File.ReadAllText(file))["values"]["save.inventory"];
                    var ordinary = written[ordinaryId]["Reward"];
                    Assert.That(ordinary["value"].Type, Is.EqualTo(JTokenType.Array));
                    Assert.That(ordinary["Options"].Type, Is.EqualTo(JTokenType.Null));
                    var choice = written[choiceId]["Reward"];
                    var options = profile.CompactChoice ? choice[1] : choice["Options"];
                    Assert.That(options.Select(option => option["value"].Type),
                        Is.EqualTo(new[] { JTokenType.Array, JTokenType.Array }));

                    Assert.That(AssertPendingPurchase(pending, "purchase"), Is.EqualTo((ordinaryId, choiceId)));
                    saves = new JsonSaveStore(file, profile.Converters);
                    pending = new PendingRewardService(new InventoryStore(saves), saves);
                    Assert.That(AssertPendingPurchase(pending, "purchase"), Is.EqualTo((ordinaryId, choiceId)));
                }

                Assert.That(choiceReader.ReadCalls, Is.EqualTo(2));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void ConsumerConverterRoundTripsNumericV2ItemsAndBothRewardKinds()
        {
            const string previous = @"{
                ""version"": 1,
                ""values"": {
                    ""save.wood"": 8.0,
                    ""save.inventory"": {
                        ""hammer"": { ""id"": ""hammer"", ""kind"": ""booster"", ""amount"": 7 },
                        ""ordinary"": {
                            ""id"": ""ordinary"", ""kind"": ""reward"", ""source"": ""buy.1"",
                            ""data"": { ""_type"": 1, ""_id"": ""wood"", ""_amount"": 3.0, ""Options"": null }
                        },
                        ""choice"": {
                            ""id"": ""choice"", ""kind"": ""reward"", ""source"": ""buy.1"",
                            ""data"": {
                                ""_type"": 6, ""_id"": """", ""_amount"": 1.0,
                                ""Options"": [
                                    { ""_type"": 1, ""_id"": ""wood"", ""_amount"": 5.0 },
                                    { ""_type"": 1, ""_id"": ""wood"", ""_amount"": 7.0 }
                                ]
                            }
                        }
                    }
                }
            }";
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            var file = Path.Combine(directory.FullName, "save.json");
            try
            {
                File.WriteAllText(file, previous);
                var saves = new JsonSaveStore(file, new CustomItemConverter());
                var inventory = new InventoryStore(saves);
                Assert.That(inventory.TryGet<ToolItem>(ToolId, out var tool), Is.True);
                Assert.That(tool.Amount, Is.EqualTo(7));
                var pending = new PendingRewardService(inventory, saves);
                Assert.That(AssertPendingPurchase(pending, "buy.1"), Is.EqualTo(("ordinary", "choice")));

                inventory.Set(tool);
                saves.Flush();
                Assert.That(JToken.DeepEquals(JObject.Parse(File.ReadAllText(file)), JObject.Parse(previous)), Is.True);

                saves = new JsonSaveStore(file, new CustomItemConverter());
                inventory = new InventoryStore(saves);
                pending = new PendingRewardService(inventory, saves);
                using var bus = new EventBus();
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    var rewards = CreateRewards(new WoodHandler(currencies), new ToolHandler(inventory), pending, saves);
                    Assert.That(rewards.ClaimAll().Single().Id, Is.EqualTo("ordinary"));
                    Assert.That(rewards.TryClaimReward("choice", 1), Is.True);
                    Assert.That(rewards.TryClaimReward("choice", 1), Is.False);
                }

                saves = new JsonSaveStore(file, new CustomItemConverter());
                inventory = new InventoryStore(saves);
                Assert.That(inventory.TryGet<ToolItem>(ToolId, out tool), Is.True);
                Assert.That(tool.Amount, Is.EqualTo(7));
                Assert.That(new PendingRewardService(inventory, saves).GetPendingRewards(), Is.Empty);
                Assert.That(saves.Get<float>("save.wood"), Is.EqualTo(18f));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        [Test]
        public void BuiltInPendingRewardReaderRejectsForeignAndDamagedEntriesWithoutRewritingThem()
        {
            var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
            var file = Path.Combine(directory.FullName, "save.json");
            try
            {
                var foreign = JObject.FromObject(new PendingReward("claim", "purchase", Wood(3f)));
                foreign["Type"] = ToolType;
                var damagedEntry = JObject.FromObject(new PendingReward("claim", "purchase", Wood(3f)));
                damagedEntry["Amount"] = 2;
                var damagedChoice = JObject.FromObject(new PendingReward("claim", "purchase",
                    new ChoiceReward(ChoiceType, new[] { Wood(5f), Wood(7f) })));
                damagedChoice["Reward"]["Options"] = JValue.CreateNull();
                var legacy = JObject.Parse(@"{ ""id"": ""claim"", ""kind"": ""reward"", ""source"": ""purchase"",
                    ""data"": { ""_type"": 1, ""_id"": ""wood"", ""_amount"": 3.0 } }");

                foreach (var item in new[] { foreign, damagedEntry, damagedChoice, legacy })
                {
                    var document = new JObject
                    {
                        ["version"] = 1,
                        ["values"] = new JObject
                        {
                            ["save.inventory"] = new JObject { ["claim"] = item }
                        }
                    };
                    var previous = document.ToString(Formatting.None);
                    File.WriteAllText(file, previous);

                    var saves = new JsonSaveStore(file);
                    var pending = new PendingRewardService(new InventoryStore(saves), saves);
                    Assert.Throws<JsonSerializationException>(() => pending.GetPendingRewards(), previous);
                    saves.Flush();
                    Assert.That(File.ReadAllText(file), Is.EqualTo(previous));
                }
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        private static (string Ordinary, string Choice) AssertPendingPurchase(PendingRewardService pending, string source)
        {
            var entries = pending.GetPendingRewards();
            Assert.That(entries.Count, Is.EqualTo(2));
            Assert.That(entries.Select(entry => (entry.Type, entry.Source, entry.Amount)),
                Is.All.EqualTo((PendingReward.ResourceType, source, 1)));
            var ordinary = entries.Single(entry => entry.Reward is not ChoiceReward);
            Assert.That((ordinary.Reward.Type, ordinary.Reward.Id, ordinary.Reward.Amount),
                Is.EqualTo((WoodType, WoodId, 3f)));
            var choice = entries.Single(entry => entry.Reward is ChoiceReward);
            Assert.That((choice.Reward.Type, choice.Reward.Id, choice.Reward.Amount), Is.EqualTo((ChoiceType, "", 1f)));
            Assert.That(((ChoiceReward)choice.Reward).Options.Select(option => (option.Type, option.Id, option.Amount)),
                Is.EqualTo(new[] { (WoodType, WoodId, 5f), (WoodType, WoodId, 7f) }));
            Assert.That(ordinary.Id, Is.Not.Empty);
            Assert.That(choice.Id, Is.Not.Empty);
            Assert.That(choice.Id, Is.Not.EqualTo(ordinary.Id));
            return (ordinary.Id, choice.Id);
        }

        [Test]
        public void ReservedCurrencyIdLeavesInventoryRewardsAndBalancesIntactAcrossRestarts()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "save.json");
            try
            {
                string claimId;
                var saves = new JsonSaveStore(file, new CustomItemConverter());
                using var bus = new EventBus();
                using (var currencies = new CurrenciesController(saves, bus))
                {
                    Assert.Throws<ArgumentException>(() => currencies.TryAddCurrency("inventory", 1f));
                    Assert.That(saves.Exists("save.inventory"), Is.False);
                    Assert.That(currencies.TryAddCurrency(WoodId, 8f), Is.True);
                    Assert.That(currencies.TryAddCurrency("Inventory", 5f), Is.True);

                    var inventory = new InventoryStore(saves);
                    inventory.Set(new ToolItem(ToolId, 2));
                    claimId = new PendingRewardService(inventory, saves).Add(Wood(3f), "purchase");
                    saves.Flush();
                }

                var savedBeforeConflict = File.ReadAllText(file);
                saves = new JsonSaveStore(file, new CustomItemConverter());
                var loadedInventory = new InventoryStore(saves);
                Assert.That(loadedInventory.Items.Count, Is.EqualTo(2));
                using (var currencies = new CurrenciesController(saves, bus))
                    Assert.Throws<ArgumentException>(() => currencies.RemoveCurrency("inventory", 1f));

                saves.Flush();
                var savedAfterConflict = File.ReadAllText(file);
                Assert.That(savedAfterConflict, Is.EqualTo(savedBeforeConflict));
                Assert.That(JObject.Parse(savedAfterConflict)["values"]?["save.inventory"]?.Type,
                    Is.EqualTo(JTokenType.Object));

                saves = new JsonSaveStore(file, new CustomItemConverter());
                var restoredInventory = new InventoryStore(saves);
                Assert.That(restoredInventory.TryGet<ToolItem>(ToolId, out var item), Is.True);
                Assert.That(item.Amount, Is.EqualTo(2));
                var pending = new PendingRewardService(restoredInventory, saves);
                Assert.That(pending.TryGet(claimId, out var reward), Is.True);
                Assert.That((reward.Source, reward.Reward.Type, reward.Reward.Id, reward.Reward.Amount),
                    Is.EqualTo(("purchase", WoodType, WoodId, 3f)));
                using var restoredCurrencies = new CurrenciesController(saves, bus);
                Assert.That(restoredCurrencies.GetCurrency(WoodId).Balance, Is.EqualTo(8f));
                Assert.That(restoredCurrencies.GetCurrency("Inventory").Balance, Is.EqualTo(5f));
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public void PurchaseRejectsAChargeThatCannotChangeTheWallet()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", float.MaxValue);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var wood = new WoodHandler(currencies);
            var rewards = CreateRewards(wood, new ToolHandler(inventory), pending, saves);
            var costs = new PurchaseCostHandlers(new[] { wood });
            var purchases = new PurchaseService(costs, rewards, pending, saves);
            var product = Offer(Wood(1f));

            Assert.That(purchases.Check(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(purchases.Buy(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(float.MaxValue));
            Assert.That(wood.BalanceChecks, Is.EqualTo(2));
            Assert.That(wood.SpendCalls, Is.Zero);
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void OverflowedCurrencyRewardStaysPendingAndCanBeClaimedOnceThereIsRoom()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", float.MaxValue);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var rewards = CreateRewards(new WoodHandler(currencies), new ToolHandler(inventory), pending, saves);
            var claimId = pending.Add(Wood(float.MaxValue), "purchase");
            var wood = currencies.GetCurrency(WoodId);
            saves.Writes.Clear();

            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(wood.Balance, Is.EqualTo(float.MaxValue));
            Assert.That(pending.TryGet(claimId, out _), Is.True);
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(wood.TrySpend(float.MaxValue), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(wood.Balance, Is.EqualTo(float.MaxValue));
            Assert.That(pending.TryGet(claimId, out _), Is.False);
        }

        [TestCase(0.5f)]
        [TestCase(4f)]
        public void InvalidSourceRowsOrTotalsRejectBeforeAnyBalanceChecks(float toolAmount)
        {
            var reads = new List<string>();
            var saves = new MemorySaveService { OnRead = reads.Add };
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var wood = new WoodHandler(currencies);
            var tool = new ToolHandler(inventory);
            var rewards = CreateRewards(wood, tool, pending, saves);
            var costs = new PurchaseCostHandlers(new IPurchaseCostHandler[] { wood, tool });
            var purchases = new PurchaseService(costs, rewards, pending, saves);
            var product = Offer(Wood(1), Tool(toolAmount), Tool(toolAmount));

            Assert.That(purchases.Check(product).Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
            var result = purchases.Buy(product);
            Assert.That(result.Reason, Is.EqualTo(PurchaseResultReason.InvalidCost));
            Assert.That(result.ResourceId, Is.EqualTo(ToolId));
            Assert.That(wood.BalanceChecks, Is.Zero);
            Assert.That(wood.SpendCalls, Is.Zero);
            Assert.That(reads, Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void PurchasesRejectInvalidAndUnknownCostTypesBeforeCheckingOrChargingAnyResources()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var wood = new WoodHandler(currencies);
            var tool = new ToolHandler(inventory);
            var rewards = CreateRewards(wood, tool, pending, saves);
            var costs = new PurchaseCostHandlers(new IPurchaseCostHandler[] { wood, tool });
            var purchases = new PurchaseService(costs, rewards, pending, saves);

            var cases = new (string Type, PurchaseResultReason Reason)[]
            {
                (null, PurchaseResultReason.InvalidCost),
                (string.Empty, PurchaseResultReason.InvalidCost),
                (" \t", PurchaseResultReason.InvalidCost),
                ("timber", PurchaseResultReason.UnsupportedCostType),
                ("external.ore", PurchaseResultReason.UnsupportedCostType)
            };
            foreach (var (type, reason) in cases)
            {
                var product = Offer(Wood(1), new ExternalResource(type, "oak"));
                Assert.That(purchases.Check(product).Reason, Is.EqualTo(reason));
                var result = purchases.Buy(product);
                Assert.That(result.Reason, Is.EqualTo(reason));
                Assert.That(result.ResourceId, Is.EqualTo("oak"));
            }

            Assert.That(wood.BalanceChecks + tool.ResolveCalls, Is.Zero);
            Assert.That(wood.SpendCalls, Is.Zero);
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(8));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void PurchasesAndImmediateGrantsRejectInvalidAndUnknownRewardTypes()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var wood = new WoodHandler(currencies);
            var tool = new ToolHandler(inventory);
            var rewards = CreateRewards(wood, tool, pending, saves);
            var costs = new PurchaseCostHandlers(new IPurchaseCostHandler[] { wood, tool });
            var purchases = new PurchaseService(costs, rewards, pending, saves);
            var price = new ResourcePrice(new[] { Wood(1) });

            foreach (var type in new[] { null, string.Empty, " \t", "timber", "external.ore" })
            {
                var reward = new ExternalResource(type, WoodId);
                Assert.That(rewards.CanApplyReward(reward), Is.False);
                Assert.That(rewards.CheckGrant(reward), Is.EqualTo(RewardAvailability.Invalid));
                Assert.That(rewards.GrantRewardsImmediately(new[] { reward }), Is.Empty);
                var product = new Product("carpentry", new[] { reward }, price);
                Assert.That(purchases.Check(product).Reason, Is.EqualTo(PurchaseResultReason.UnsupportedReward));
                var result = purchases.Buy(product);
                Assert.That(result.Reason, Is.EqualTo(PurchaseResultReason.UnsupportedReward));
                Assert.That(result.ResourceId, Is.EqualTo(WoodId));
                var choice = new ChoiceReward("selection", new IResourceModel[] { reward, Wood(2) });
                Assert.That(rewards.CheckGrant(choice), Is.EqualTo(RewardAvailability.Invalid));
            }

            var productWithNullReward = new Product("carpentry", new IResourceModel[] { null }, price);
            Assert.That(purchases.Check(productWithNullReward).Reason, Is.EqualTo(PurchaseResultReason.UnsupportedReward));
            Assert.That(purchases.Buy(productWithNullReward).Reason, Is.EqualTo(PurchaseResultReason.UnsupportedReward));

            var validChoice = new ChoiceReward("selection", new[] { Wood(2), Wood(3) });
            Assert.That(ResourceModel.Snapshot(validChoice), Is.SameAs(validChoice));
            Assert.That(rewards.CheckGrant(validChoice), Is.EqualTo(RewardAvailability.Available));
            var invalidChoice = new ChoiceReward(" ", new[] { Wood(2) });
            Assert.That(purchases.Buy(new Product("carpentry", new[] { invalidChoice }, price)).Reason,
                Is.EqualTo(PurchaseResultReason.UnsupportedReward));
            Assert.That(wood.BalanceChecks, Is.Zero);
            Assert.That(wood.SpendCalls, Is.Zero);
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(8));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PurchaseQueuesAndClaimsTheCheckedSnapshotWhenTheOriginalRewardChanges(bool derivesFromResourceModel)
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var pending = new PendingRewardService(new InventoryStore(saves), saves);
            var original = new ExternalResource(WoodType, WoodId) { Amount = 3f };
            IResourceModel reward = derivesFromResourceModel ? new DerivedResourceModel(original) : original;
            var wood = new WoodHandler(currencies)
            {
                AfterCheckReward = () =>
                {
                    original.Type = string.Empty;
                    original.Id = "changed";
                    original.Amount = 50f;
                }
            };
            var rewards = new RewardService(new List<IRewardHandler> { wood }, pending, saves);
            var costs = new PurchaseCostHandlers(new[] { wood });
            var purchases = new PurchaseService(costs, rewards, pending, saves);
            var product = new Product("carpentry", new[] { reward }, new ResourcePrice(new[] { Wood(2) }));

            var purchase = purchases.Buy(product);

            Assert.That(purchase.IsSuccess, Is.True);
            Assert.That(reward.Type, Is.Empty);
            Assert.That(wood.BalanceChecks, Is.EqualTo(1));
            Assert.That(wood.SpendCalls, Is.EqualTo(1));
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(6f));
            var entry = pending.GetPendingRewards().Single();
            Assert.That(entry.Source, Is.EqualTo(purchase.TransactionId));
            Assert.That((entry.Reward.Type, entry.Reward.Id, entry.Reward.Amount), Is.EqualTo((WoodType, WoodId, 3f)));
            Assert.That(rewards.TryClaimReward(entry.Id), Is.True);
            Assert.That(rewards.TryClaimReward(entry.Id), Is.False);
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(9f));
            Assert.That(wood.BalanceChecks, Is.EqualTo(1));
            Assert.That(wood.SpendCalls, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ImmediateGrantAppliesAndReturnsTheSameSnapshotWhenTheOriginalRewardChanges(bool derivesFromResourceModel)
        {
            var saves = new MemorySaveService();
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var pending = new PendingRewardService(new InventoryStore(saves), saves);
            var original = new ExternalResource(WoodType, WoodId) { Amount = 3f };
            IResourceModel reward = derivesFromResourceModel ? new DerivedResourceModel(original) : original;
            var wood = new WoodHandler(currencies)
            {
                BeforeApplyReward = () =>
                {
                    original.Type = null;
                    original.Id = "changed";
                    original.Amount = 50f;
                }
            };
            var rewards = new RewardService(new List<IRewardHandler> { wood }, pending, saves);

            var granted = rewards.GrantRewardsImmediately(new[] { reward }).Single();

            Assert.That(reward.Type, Is.Null);
            Assert.That((granted.Type, granted.Id, granted.Amount), Is.EqualTo((WoodType, WoodId, 3f)));
            Assert.That(currencies.GetCurrency(WoodId).Balance, Is.EqualTo(3f));
            Assert.That(currencies.GetCurrency("changed").Balance, Is.Zero);
        }

        [Test]
        public void HandlerRegistrationsRejectMissingResourceTypes()
        {
            var saves = new MemorySaveService();
            using var bus = new EventBus();
            using var currencies = new CurrenciesController(saves, bus);
            var pending = new PendingRewardService(new InventoryStore(saves), saves);

            foreach (var type in new[] { null, string.Empty, " \t" })
            {
                var handler = new WoodHandler(currencies, type);
                Assert.Throws<ArgumentException>(() => new PurchaseCostHandlers(new[] { handler }));
                Assert.Throws<ArgumentException>(() => new RewardService(new List<IRewardHandler> { handler }, pending, saves));
            }
        }

        [Test]
        public void PendingRewardsRejectMissingResourceTypesWithoutSaving()
        {
            var saves = new MemorySaveService();
            var pending = new PendingRewardService(new InventoryStore(saves), saves);

            foreach (var type in new[] { null, string.Empty, " \t" })
            {
                var reward = new ExternalResource(type, WoodId);
                Assert.Throws<ArgumentException>(() => pending.Add(reward));
                Assert.Throws<ArgumentException>(() => pending.Add(new ChoiceReward(type, new[] { Wood(2) })));
                Assert.Throws<ArgumentException>(() => pending.Add(new ChoiceReward("selection", new[] { reward })));
            }

            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
            Assert.That(saves.FlushCount, Is.Zero);
        }

        [Test]
        public void ResourcePriceGroupsOnlyMatchingTypeAndId()
        {
            var price = new ResourcePrice(new[]
            {
                Wood(2),
                new ResourceModel(WoodType, "Wood", 3),
                new ResourceModel("timber", WoodId, 5),
                new ResourceModel(ToolType, WoodId, 7),
                Wood(11)
            });

            Assert.That(price.Cost.Select(row => (row.Type, row.Id, row.Amount)), Is.EqualTo(new[]
            {
                (WoodType, WoodId, 13f),
                (WoodType, "Wood", 3f),
                ("timber", WoodId, 5f),
                (ToolType, WoodId, 7f)
            }));
        }

        private static ResourceModel Wood(float amount) => new(WoodType, WoodId, amount);
        private static ResourceModel Tool(float amount) => new(ToolType, ToolId, amount);
        private static Product Offer(params IResourceModel[] costs) =>
            new("carpentry", new[] { Tool(2) }, new ResourcePrice(costs));

        private static RewardService CreateRewards(WoodHandler wood, ToolHandler tool, PendingRewardService pending,
            ISaveService saves) => new(new List<IRewardHandler> { wood, tool }, pending, saves);

        private sealed class ExternalResource : IResourceModel
        {
            public ExternalResource(string type, string id)
            {
                Type = type;
                Id = id;
            }

            public string Type { get; set; }
            public string Id { get; set; }
            public float Amount { get; set; } = 1f;
        }

        private sealed class DerivedResourceModel : ResourceModel, IResourceModel
        {
            private readonly ExternalResource _resource;

            public DerivedResourceModel(ExternalResource resource) : base("other.type", "other-id", 0f)
            {
                _resource = resource;
            }

            string IResourceModel.Type => _resource.Type;
            string IResourceModel.Id => _resource.Id;
            float IResourceModel.Amount => _resource.Amount;
        }

        private sealed class WoodHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly PurchaseWalletProbe _currencies;

            public WoodHandler(CurrenciesController currencies, string supportedType = WoodType)
            {
                _currencies = new PurchaseWalletProbe(currencies);
                SupportedTypes = new[] { supportedType };
            }

            public IEnumerable<string> SupportedTypes { get; }
            public int BalanceChecks => _currencies.Checks.Count;
            public int SpendCalls => _currencies.Spends.Count;
            public Action AfterCheckReward { get; set; }
            public Action BeforeApplyReward { get; set; }

            public bool IsValidCost(IResourceModel cost) => cost.Id == WoodId;

            public PurchaseSource Resolve(string type, string id) => PurchaseSource.Currency(_currencies, id);

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null)
            {
                var availability = reward.Id == WoodId && reward.Amount > 0
                    ? RewardAvailability.Available
                    : RewardAvailability.Invalid;
                AfterCheckReward?.Invoke();
                return availability;
            }

            public bool TryApplyReward(IResourceModel reward)
            {
                BeforeApplyReward?.Invoke();
                return _currencies.GetCurrency(reward.Id).TryAdd(reward.Amount);
            }
        }

        private sealed class ToolHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly IInventoryWithTrySet _inventory;

            public ToolHandler(IInventoryWithTrySet inventory) => _inventory = inventory;
            public IEnumerable<string> SupportedTypes { get; } = new[] { ToolType };
            public int ResolveCalls { get; private set; }

            public bool IsValidCost(IResourceModel cost) =>
                cost.Id == ToolId && cost.Amount is >= 1 and <= 6 && cost.Amount % 1 == 0;

            public PurchaseSource Resolve(string type, string id)
            {
                ResolveCalls++;
                return PurchaseSource.Item<ToolItem>(_inventory, id, type);
            }

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                IsValidCost(reward) ? RewardAvailability.Available : RewardAvailability.Invalid;

            public bool TryApplyReward(IResourceModel reward)
            {
                if (!IsValidCost(reward))
                    return false;

                var current = _inventory.TryGet<ToolItem>(reward.Id, out var item) ? item.Amount : 0;
                var total = (double)current + reward.Amount;
                return total <= int.MaxValue && _inventory.TrySet(new ToolItem(reward.Id, (int)total), out _);
            }
        }

        private sealed class ToolItem : ConsumableInventoryItem
        {
            public ToolItem(string id, int amount) : base(id, amount) { }
            public override string Type => ToolType;
        }

        private sealed class OtherToolItem : ConsumableInventoryItem
        {
            public OtherToolItem(string id) : base(id) { }
            public override string Type => "equipment.other";
        }

        private sealed class RefusingInventory : InventoryStore, IInventoryWithTrySet
        {
            public RefusingInventory(ISaveService saves) : base(saves) { }

            bool IInventoryWithTrySet.TrySet(InventoryItem item, out InventorySetFailure reason)
            {
                reason = InventorySetFailure.TypeConflict;
                return false;
            }
        }

        private sealed class CompactResourceConverter : JsonConverter
        {
            private readonly bool _includeChoice;

            public CompactResourceConverter(bool includeChoice) => _includeChoice = includeChoice;

            public override bool CanConvert(Type objectType) => _includeChoice
                ? typeof(IResourceModel).IsAssignableFrom(objectType)
                : objectType == typeof(ResourceModel);

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
            {
                var resource = (IResourceModel)value;
                JToken data = resource is ChoiceReward choice
                    ? new JArray(choice.Type, JArray.FromObject(choice.Options, serializer))
                    : new JObject
                    {
                        ["value"] = new JArray(resource.Type, resource.Id, resource.Amount),
                        [nameof(ResourceModel.Type)] = resource.Type,
                        [nameof(ResourceModel.Id)] = resource.Id,
                        [nameof(ResourceModel.Amount)] = resource.Amount,
                        ["Options"] = JValue.CreateNull()
                    };
                data.WriteTo(writer);
            }

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue,
                JsonSerializer serializer)
            {
                var token = JToken.Load(reader);
                if (token is JArray choice)
                    return new ChoiceReward((string)choice[0], choice[1].ToObject<ResourceModel[]>(serializer));

                var data = (JArray)token["value"];
                return new ResourceModel((string)data[0], (string)data[1], (float)data[2]);
            }
        }

        private sealed class DefaultShapeChoiceConverter : JsonConverter<ChoiceReward>
        {
            public int ReadCalls { get; private set; }

            public override bool CanWrite => false;

            public override void WriteJson(JsonWriter writer, ChoiceReward value, JsonSerializer serializer) =>
                throw new NotSupportedException();

            public override ChoiceReward ReadJson(JsonReader reader, Type objectType, ChoiceReward existingValue,
                bool hasExistingValue, JsonSerializer serializer)
            {
                if (objectType != typeof(ChoiceReward))
                    throw new JsonSerializationException($"Unexpected target type {objectType}.");

                ReadCalls++;
                var data = JObject.Load(reader);
                return new ChoiceReward((string)data["Type"], data["Options"].ToObject<ResourceModel[]>(serializer));
            }
        }

        private sealed class CustomItemConverter : JsonConverter<InventoryItem>
        {
            public override void WriteJson(JsonWriter writer, InventoryItem value, JsonSerializer serializer)
            {
                var item = new JObject { ["id"] = value.Id };
                switch (value)
                {
                    case ToolItem tool:
                        item["kind"] = "booster";
                        item["amount"] = tool.Amount;
                        break;
                    case PendingReward pending:
                        item["kind"] = "reward";
                        item["source"] = pending.Source;
                        var reward = WriteResource(pending.Reward);
                        reward["Options"] = pending.Reward is ChoiceReward choice
                            ? new JArray(choice.Options.Select(WriteResource))
                            : JValue.CreateNull();
                        item["data"] = reward;
                        break;
                    default:
                        throw new JsonSerializationException($"Unsupported item {value.GetType()}.");
                }
                item.WriteTo(writer);
            }

            public override InventoryItem ReadJson(JsonReader reader, Type objectType, InventoryItem existingValue,
                bool hasExistingValue, JsonSerializer serializer)
            {
                var item = JObject.Load(reader);
                var id = (string)item["id"];
                return (string)item["kind"] switch
                {
                    "booster" => new ToolItem(id, (int)item["amount"]),
                    "reward" => new PendingReward(id, (string)item["source"], ReadResource((JObject)item["data"])),
                    _ => throw new JsonSerializationException("Unknown inventory item kind.")
                };
            }

            private static JObject WriteResource(IResourceModel resource) => new()
            {
                ["_type"] = resource.Type switch
                {
                    WoodType => 1,
                    ToolType => 5,
                    ChoiceType => 6,
                    _ => throw new JsonSerializationException($"Unknown resource type {resource.Type}.")
                },
                ["_id"] = resource.Id,
                ["_amount"] = resource.Amount
            };

            private static IResourceModel ReadResource(JObject resource)
            {
                if (resource["_type"]?.Type != JTokenType.Integer)
                    throw new JsonSerializationException("Missing numeric resource type.");

                var type = (int)resource["_type"];
                return type switch
                {
                    1 => new ResourceModel(WoodType, (string)resource["_id"], (float)resource["_amount"]),
                    5 => new ResourceModel(ToolType, (string)resource["_id"], (float)resource["_amount"]),
                    6 => new ChoiceReward(ChoiceType, ((JArray)resource["Options"]).Cast<JObject>().Select(ReadResource)),
                    _ => throw new JsonSerializationException($"Unknown numeric resource type {type}.")
                };
            }
        }
    }
}
