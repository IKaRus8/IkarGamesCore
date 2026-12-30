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

        public PurchaseResult Check(IProduct product) => Run(product, buy: false);

        public PurchaseResult Buy(IProduct product) => Run(product, buy: true);

        private PurchaseResult Run(IProduct product, bool buy)
        {
            if (_purchaseInProgress)
                return PurchaseResult.Failure(PurchaseResultReason.PurchaseInProgress, product?.Id);

            if (_pending is PendingRewardService pending)
                pending.EnsureSaveService(_saves);

            _purchaseInProgress = true;
            var reservation = new PurchaseReservation(_saves);
            try
            {
                var result = default(PurchaseResult);
                var accepted = _saves.TryStage(() =>
                {
                    try
                    {
                        result = Prepare(product, reservation, buy);
                        return buy && result.IsSuccess;
                    }
                    finally
                    {
                        reservation.Close();
                    }
                });
                if (!accepted)
                    return result;

                reservation.Currencies.Apply();
                reservation.Currencies.Publish(error =>
                    ReportAcceptedError(result.ProductId, "was accepted but a notification failed", error));

                try { _saves.Flush(); }
                catch (Exception error) { ReportAcceptedError(result.ProductId, "is pending save", error); }
                return result;
            }
            finally
            {
                reservation.Currencies.Release();
                _purchaseInProgress = false;
            }
        }

        private void ReportAcceptedError(string productId, string status, Exception error)
        {
            try { CustomLogger.LogError($"Payment '{productId}' {status}. {error}", this); }
            catch (Exception)
            {
                // Ошибка диагностики не должна прервать доставку или скрыть уже принятую оплату.
            }
        }

        private PurchaseResult Prepare(IProduct product, PurchaseReservation reservation, bool buy)
        {
            if (product == null)
                return PurchaseResult.Failure(PurchaseResultReason.ProductIsNull);
            var id = product.Id;
            if (string.IsNullOrWhiteSpace(id))
                return PurchaseResult.Failure(PurchaseResultReason.ProductIdIsEmpty, id);

            var rewards = product.Rewards;
            if (rewards == null)
                return PurchaseResult.Failure(PurchaseResultReason.RewardsAreNull, id);

            var selected = new List<IResourceModel>(rewards.Length);
            foreach (var reward in rewards)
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
            if (rewards.Length > 0 && selected.Count == 0)
                return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id, rewards[0].Id);

            var price = product.Price;
            var format = _costHandlers.CheckFormat(price, id);
            if (!format.IsSuccess)
                return format;

            foreach (var cost in ((ResourcePrice)price).Cost)
                if (!_costHandlers[cost.Type].TryReserve(cost, reservation))
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, cost.Id);

            if (!buy)
                return PurchaseResult.Success(id);

            var transaction = Guid.NewGuid().ToString("N");
            foreach (var reward in selected)
                if (string.IsNullOrWhiteSpace(_pending.Add(reward, transaction)))
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id, reward.Id);

            reservation.Currencies.Stage();
            return PurchaseResult.Success(id, transaction);
        }
    }
}
