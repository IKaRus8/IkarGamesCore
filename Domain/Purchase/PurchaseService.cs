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

            if (!_pending.Uses(_saves))
                throw new ArgumentException("Purchase and pending rewards must use the same save service.");

            _purchaseInProgress = true;
            try
            {
                var result = default(PurchaseResult);
                var accepted = _saves.TryStage(transaction =>
                {
                    result = Prepare(product, buy ? transaction : null);
                    return buy && result.IsSuccess;
                });
                if (!accepted && buy && result.IsSuccess)
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, result.ProductId);
                if (!accepted)
                    return result;

                try { _saves.Flush(); }
                catch (Exception error) { ReportAcceptedError(result.ProductId, "is pending save", error); }
                return result;
            }
            finally
            {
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

        private PurchaseResult Prepare(IProduct product, ISaveTransaction transaction)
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

            var format = _costHandlers.Prepare(product.Price, id, out var charges);
            if (!format.IsSuccess)
                return format;

            foreach (var charge in charges)
                if (charge.Source.Participant is { } owner && !owner.Uses(_saves))
                    throw new ArgumentException($"Purchase and resource '{charge.Source.Id}' must use the same save service.");

            var debits = new List<(PurchaseCostHandlers.Charge Charge, Func<ISaveTransaction, bool> Apply)>(charges.Count);
            foreach (var charge in charges)
            {
                var apply = charge.Prepare(_saves);
                if (apply == null)
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, charge.ResourceId);

                debits.Add((charge, apply));
            }

            if (transaction == null)
                return PurchaseResult.Success(id);

            foreach (var (charge, apply) in debits)
                if (charge.Source.Kind != PurchaseSource.SourceKind.Currency && !apply(transaction))
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, charge.ResourceId);

            var transactionId = Guid.NewGuid().ToString("N");
            foreach (var reward in selected)
                if (string.IsNullOrWhiteSpace(_pending.Add(reward, transactionId)))
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedReward, id, reward.Id);

            foreach (var (charge, apply) in debits)
                if (charge.Source.Kind == PurchaseSource.SourceKind.Currency && !apply(transaction))
                    return PurchaseResult.Failure(PurchaseResultReason.NotEnoughResources, id, charge.ResourceId);

            return PurchaseResult.Success(id, transactionId);
        }
    }
}
