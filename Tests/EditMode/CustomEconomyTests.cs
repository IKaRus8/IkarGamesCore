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
        private const int WoodType = 101;
        private const int ToolType = 307;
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

        private static ResourceModel Wood(float amount) => new(WoodType, WoodId, amount);
        private static ResourceModel Tool(float amount) => new(ToolType, ToolId, amount);
        private static Product Offer(params IResourceModel[] costs) =>
            new("carpentry", new[] { Tool(2) }, new ResourcePrice(costs));

        private static RewardService CreateRewards(WoodHandler wood, ToolHandler tool, PendingRewardService pending,
            ISaveService saves) => new(new List<IRewardHandler> { wood, tool }, pending, saves);

        private sealed class WoodHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly CurrenciesController _currencies;

            public WoodHandler(CurrenciesController currencies) => _currencies = currencies;
            public IEnumerable<int> SupportedTypes { get; } = new[] { WoodType };
            public int CanPayCalls { get; private set; }
            public int PayCalls { get; private set; }

            public bool IsValidCost(IResourceModel cost) => cost.Id == WoodId;

            public bool CanPay(IResourceModel cost)
            {
                CanPayCalls++;
                return _currencies.IsEnough(cost.Id, cost.Amount);
            }

            public bool TryPay(IResourceModel cost)
            {
                PayCalls++;
                _currencies.RemoveCurrency(cost.Id, cost.Amount);
                return true;
            }

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                reward.Id == WoodId && reward.Amount > 0 ? RewardAvailability.Available : RewardAvailability.Invalid;

            public bool TryApplyReward(IResourceModel reward)
            {
                _currencies.AddCurrency(reward.Id, reward.Amount);
                return true;
            }
        }

        private sealed class ToolHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly IInventory _inventory;

            public ToolHandler(IInventory inventory) => _inventory = inventory;
            public IEnumerable<int> SupportedTypes { get; } = new[] { ToolType };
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
            public override int Type => ToolType;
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
