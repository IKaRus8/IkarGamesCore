using System;
using System.Collections.Generic;
using Core.Purchase.Interfaces;
using Core.Resources.Interfaces;

namespace Core.Purchase
{
    /// <summary>Индекс обработчиков цены по виду ресурса и общая проверка формата цены.</summary>
    public sealed class PurchaseCostHandlers
    {
        private readonly Dictionary<string, IPurchaseCostHandler> _handlers = new(StringComparer.Ordinal);

        /// <summary>Регистрирует один обработчик на каждый поддерживаемый вид ресурса.</summary>
        public PurchaseCostHandlers(IEnumerable<IPurchaseCostHandler> handlers)
        {
            foreach (var handler in handlers)
            foreach (var type in handler.SupportedTypes)
            {
                if (string.IsNullOrWhiteSpace(type))
                    throw new ArgumentException("Purchase handlers must declare non-blank resource types.", nameof(handlers));

                _handlers.Add(type, handler);
            }
        }

        internal IPurchaseCostHandler this[string type] => _handlers[type];

        /// <summary>Проверяет исходные строки и итоговые суммы цены по зарегистрированным обработчикам без чтения остатков.</summary>
        public PurchaseResult CheckFormat(IPrice price, string productId)
        {
            if (price == null || price is ResourcePrice { Cost: null })
                return PurchaseResult.Failure(PurchaseResultReason.CostIsNull, productId);
            if (price is not ResourcePrice resources)
                return PurchaseResult.Failure(PurchaseResultReason.UnsupportedCostType, productId);

            var format = CheckRows(resources.SourceRows, productId);
            if (!format.IsSuccess)
                return format;
            if (resources.UnrepresentableCost is { } invalid)
                return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, invalid.Id);

            return CheckRows(resources.Cost, productId);
        }

        private PurchaseResult CheckRows(IReadOnlyList<IResourceModel> costs, string productId)
        {
            foreach (var cost in costs)
            {
                if (!ResourcePrice.IsValidCost(cost))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost?.Id);
                if (!_handlers.TryGetValue(cost.Type, out var handler))
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedCostType, productId, cost.Id);
                if (!handler.IsValidCost(cost))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost.Id);
            }

            return PurchaseResult.Success(productId);
        }
    }
}
