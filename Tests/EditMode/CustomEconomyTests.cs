using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core.Currencies;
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
                using (var currencies = new CurrenciesController(saves))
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
                    Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(8));
                    Assert.That(inventory.TryGet<ToolItem>(ToolId, out var before), Is.True);
                    Assert.That(before.Amount, Is.EqualTo(2));

                    var purchase = purchases.Buy(product);
                    Assert.That(purchase.IsSuccess, Is.True);
                    Assert.That(wood.PayCalls, Is.EqualTo(1));
                    var reward = pending.GetPendingRewards().Single();
                    Assert.That(reward.Source, Is.EqualTo(purchase.TransactionId));
                    Assert.That(reward.Type, Is.EqualTo(PendingReward.ResourceType));
                    Assert.That(reward.Type, Is.Not.EqualTo(reward.Reward.Type));
                    claimId = reward.Id;
                }

                saves = new JsonSaveStore(file, new CustomItemConverter());
                using (var currencies = new CurrenciesController(saves))
                {
                    var inventory = new InventoryStore(saves);
                    var pending = new PendingRewardService(inventory, saves);
                    var rewards = CreateRewards(new WoodHandler(currencies), new ToolHandler(inventory), pending, saves);

                    Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(3));
                    Assert.That(inventory.TryGet<ToolItem>(ToolId, out var item), Is.True);
                    Assert.That(item.Amount, Is.EqualTo(1));
                    Assert.That(pending.TryGet(claimId, out var reward), Is.True);
                    Assert.That((reward.Reward.Type, reward.Reward.Id, reward.Reward.Amount),
                        Is.EqualTo((ToolType, ToolId, 2f)));
                    Assert.That(rewards.TryClaimReward(claimId), Is.True);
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
        public void ReservedCurrencyIdLeavesInventoryRewardsAndBalancesIntactAcrossRestarts()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "save.json");
            try
            {
                string claimId;
                var saves = new JsonSaveStore(file, new CustomItemConverter());
                using (var currencies = new CurrenciesController(saves))
                {
                    Assert.Throws<ArgumentException>(() => currencies.AddCurrency("inventory", 1f));
                    Assert.That(saves.Exists("save.inventory"), Is.False);
                    currencies.AddCurrency(WoodId, 8f);
                    currencies.AddCurrency("Inventory", 5f);

                    var inventory = new InventoryStore(saves);
                    inventory.Set(new ToolItem(ToolId, 2));
                    claimId = new PendingRewardService(inventory, saves).Add(Wood(3f), "purchase");
                    saves.Flush();
                }

                var savedBeforeConflict = File.ReadAllText(file);
                saves = new JsonSaveStore(file, new CustomItemConverter());
                var loadedInventory = new InventoryStore(saves);
                Assert.That(loadedInventory.Items.Count, Is.EqualTo(2));
                using (var currencies = new CurrenciesController(saves))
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
                using var restoredCurrencies = new CurrenciesController(saves);
                Assert.That(restoredCurrencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(8f));
                Assert.That(restoredCurrencies.GetCurrency("Inventory").ValueRx.Value, Is.EqualTo(5f));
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
            using var currencies = new CurrenciesController(saves);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var wood = new WoodHandler(currencies);
            var rewards = CreateRewards(wood, new ToolHandler(inventory), pending, saves);
            var costs = new PurchaseCostHandlers(new[] { wood });
            var purchases = new PurchaseService(costs, rewards, pending, saves);
            var product = Offer(Wood(1f));

            Assert.That(purchases.Check(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(purchases.Buy(product).Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(float.MaxValue));
            Assert.That(wood.PayCalls, Is.Zero);
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void OverflowedCurrencyRewardStaysPendingAndCanBeClaimedOnceThereIsRoom()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", float.MaxValue);
            using var currencies = new CurrenciesController(saves);
            var inventory = new InventoryStore(saves);
            var pending = new PendingRewardService(inventory, saves);
            var rewards = CreateRewards(new WoodHandler(currencies), new ToolHandler(inventory), pending, saves);
            var claimId = pending.Add(Wood(float.MaxValue), "purchase");
            var wood = currencies.GetCurrency(WoodId);
            saves.Writes.Clear();

            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(wood.ValueRx.Value, Is.EqualTo(float.MaxValue));
            Assert.That(pending.TryGet(claimId, out _), Is.True);
            Assert.That(saves.Writes, Is.Empty);

            Assert.That(wood.TrySpend(float.MaxValue), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.True);
            Assert.That(rewards.TryClaimReward(claimId), Is.False);
            Assert.That(wood.ValueRx.Value, Is.EqualTo(float.MaxValue));
            Assert.That(pending.TryGet(claimId, out _), Is.False);
        }

        [TestCase(0.5f)]
        [TestCase(4f)]
        public void InvalidSourceRowsOrTotalsRejectBeforeAnyBalanceChecks(float toolAmount)
        {
            var saves = new MemorySaveService();
            using var currencies = new CurrenciesController(saves);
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
            Assert.That(wood.CanPayCalls + tool.CanPayCalls, Is.Zero);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void PurchasesRejectInvalidAndUnknownCostTypesBeforeCheckingOrChargingAnyResources()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var currencies = new CurrenciesController(saves);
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

            Assert.That(wood.CanPayCalls + tool.CanPayCalls, Is.Zero);
            Assert.That(wood.PayCalls, Is.Zero);
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(8));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [Test]
        public void PurchasesAndImmediateGrantsRejectInvalidAndUnknownRewardTypes()
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var currencies = new CurrenciesController(saves);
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
            Assert.That(wood.CanPayCalls, Is.Zero);
            Assert.That(wood.PayCalls, Is.Zero);
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(8));
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(saves.Writes, Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PurchaseQueuesAndClaimsTheCheckedSnapshotWhenTheOriginalRewardChanges(bool derivesFromResourceModel)
        {
            var saves = new MemorySaveService();
            saves.Seed("save.wood", 8f);
            using var currencies = new CurrenciesController(saves);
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
            Assert.That(wood.PayCalls, Is.EqualTo(1));
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(6f));
            var entry = pending.GetPendingRewards().Single();
            Assert.That(entry.Source, Is.EqualTo(purchase.TransactionId));
            Assert.That((entry.Reward.Type, entry.Reward.Id, entry.Reward.Amount), Is.EqualTo((WoodType, WoodId, 3f)));
            Assert.That(rewards.TryClaimReward(entry.Id), Is.True);
            Assert.That(rewards.TryClaimReward(entry.Id), Is.False);
            Assert.That(pending.GetPendingRewards(), Is.Empty);
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(9f));
            Assert.That(wood.PayCalls, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ImmediateGrantAppliesAndReturnsTheSameSnapshotWhenTheOriginalRewardChanges(bool derivesFromResourceModel)
        {
            var saves = new MemorySaveService();
            using var currencies = new CurrenciesController(saves);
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
            Assert.That(currencies.GetCurrency(WoodId).ValueRx.Value, Is.EqualTo(3f));
            Assert.That(currencies.GetCurrency("changed").ValueRx.Value, Is.Zero);
        }

        [Test]
        public void HandlerRegistrationsRejectMissingResourceTypes()
        {
            var saves = new MemorySaveService();
            using var currencies = new CurrenciesController(saves);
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
            private readonly CurrenciesController _currencies;

            public WoodHandler(CurrenciesController currencies, string supportedType = WoodType)
            {
                _currencies = currencies;
                SupportedTypes = new[] { supportedType };
            }

            public IEnumerable<string> SupportedTypes { get; }
            public int CanPayCalls { get; private set; }
            public int PayCalls { get; private set; }
            public Action AfterCheckReward { get; set; }
            public Action BeforeApplyReward { get; set; }

            public bool IsValidCost(IResourceModel cost) => cost.Id == WoodId;

            public bool CanPay(IResourceModel cost)
            {
                CanPayCalls++;
                return _currencies.IsEnough(cost.Id, cost.Amount);
            }

            public bool TryPay(IResourceModel cost)
            {
                PayCalls++;
                return _currencies.GetCurrency(cost.Id).TrySpend(cost.Amount);
            }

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
            private readonly IInventory _inventory;

            public ToolHandler(IInventory inventory) => _inventory = inventory;
            public IEnumerable<string> SupportedTypes { get; } = new[] { ToolType };
            public int CanPayCalls { get; private set; }

            public bool IsValidCost(IResourceModel cost) =>
                cost.Id == ToolId && cost.Amount is >= 1 and <= 6 && cost.Amount % 1 == 0;

            public bool CanPay(IResourceModel cost)
            {
                CanPayCalls++;
                return _inventory.TryGet<ToolItem>(ToolId, out var item) && item.Amount >= cost.Amount;
            }

            public bool TryPay(IResourceModel cost) => _inventory.TryConsume(cost.Id, (int)cost.Amount);

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                IsValidCost(reward) ? RewardAvailability.Available : RewardAvailability.Invalid;

            public bool TryApplyReward(IResourceModel reward)
            {
                var current = _inventory.TryGet<ToolItem>(reward.Id, out var item) ? item.Amount : 0;
                _inventory.Set(new ToolItem(reward.Id, current + (int)reward.Amount));
                return true;
            }
        }

        private sealed class ToolItem : ConsumableInventoryItem
        {
            public ToolItem(string id, int amount) : base(id, amount) { }
            public override string Type => ToolType;
        }

        private sealed class CustomItemConverter : JsonConverter<InventoryItem>
        {
            public override void WriteJson(JsonWriter writer, InventoryItem value, JsonSerializer serializer)
            {
                var item = new JObject { ["id"] = value.Id };
                switch (value)
                {
                    case ToolItem tool:
                        item["amount"] = tool.Amount;
                        break;
                    case PendingReward pending:
                        item["source"] = pending.Source;
                        item["reward"] = JObject.FromObject(pending.Reward, serializer);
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
                return item["reward"] is JObject reward
                    ? new PendingReward(id, (string)item["source"], reward.ToObject<ResourceModel>(serializer))
                    : new ToolItem(id, (int)item["amount"]);
            }
        }
    }
}
