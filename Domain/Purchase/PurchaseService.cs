using System;
using System.Collections.Generic;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Purchase
{
    public class PurchaseService : IPurchaseService
    {
        private readonly PurchaseCostHandlers _costHandlers;
        private readonly IRewardService _rewards;
        private readonly IPendingRewardService _pending;
        private readonly ISaveService _saves;
        private bool _purchaseInProgress;

        /// <summary>Создаёт сервис проверки и выполнения покупок на зарегистрированных обработчиках цены.</summary>
        public PurchaseService(
            PurchaseCostHandlers costHandlers,
            IRewardService rewards,
            IPendingRewardService pending,
            ISaveService saves)
        {
            _costHandlers = costHandlers;
            _rewards = rewards;
            _pending = pending;
            _saves = saves;
        }

        public PurchaseResult Check(IProduct product) => Check(product, out _, out _);

        private PurchaseResult Check(IProduct product, out ResourcePrice price, out IReadOnlyList<IResourceModel> rewards)
        {
            price = null;
            rewards = null;
            if (product == null)
                return PurchaseResult.Failure(PurchaseResultReason.ProductIsNull);
            var id = product.Id;
            if (string.IsNullOrWhiteSpace(id))
                return PurchaseResult.Failure(PurchaseResultReason.ProductIdIsEmpty, id);
            if (product.Rewards == null)
                return PurchaseResult.Failure(PurchaseResultReason.RewardsAreNull, id);

            var selected = new List<IResourceModel>(product.Rewards.Length);
            foreach (var reward in product.Rewards)
            {
                if (reward == null)
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id);

                var snapshot = ResourceModel.Snapshot(reward);
                var availability = _rewards.CheckGrant(snapshot, selected);
                if (availability == RewardAvailability.Invalid)
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id, snapshot.Id);
                if (availability == RewardAvailability.Duplicate)
                    continue;

                selected.Add(snapshot);
            }
            if (product.Rewards.Length > 0 && selected.Count == 0)
                return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id, product.Rewards[0].Id);

            rewards = selected;
            return CheckPrice(product.Price, id, out price);
        }

        public PurchaseResult Buy(IProduct product)
        {
            if (_purchaseInProgress)
                return PurchaseResult.Failure(PurchaseResultReason.PurchaseInProgress, product?.Id);

            _purchaseInProgress = true;
            try
            {
                var check = Check(product, out var price, out var rewards);
                if (!check.IsSuccess) return check;

                var id = product.Id;
                var transaction = Guid.NewGuid().ToString("N");
                var result = PurchaseResult.Success(id, transaction);
                _saves.StageBatch(() =>
                {
                    foreach (var cost in price.Cost)
                    {
                        if (_costHandlers[cost.Type].TryPay(cost)) continue;
                        result = PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, cost.Id);
                        return;
                    }
                    foreach (var reward in rewards)
                        _pending.Add(reward, transaction);
                });
                if (result.IsSuccess)
                {
                    try { _saves.Flush(); }
                    catch (Exception error) { CustomLogger.LogError($"Payment '{id}' is pending save. {error}", this); }
                }
                return result;
            }
            finally
            {
                _purchaseInProgress = false;
            }
        }

        private PurchaseResult CheckPrice(IPrice price, string id, out ResourcePrice resources)
        {
            resources = price as ResourcePrice;
            var format = _costHandlers.CheckFormat(price, id);
            if (!format.IsSuccess)
                return format;

            foreach (var cost in resources.Cost)
                if (!_costHandlers[cost.Type].CanPay(cost))
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, cost.Id);

            return PurchaseResult.Success(id);
        }
    }
}
