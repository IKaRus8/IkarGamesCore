using System.Collections.Generic;
using System.Linq;
using Core.Purchase.Interfaces;
using Core.Resources.Interfaces;

namespace Core.Purchase
{
    /// <summary>Индекс обработчиков цены по виду ресурса и общая проверка формата цены.</summary>
    public sealed class PurchaseCostHandlers
    {
        private readonly Dictionary<int, IPurchaseCostHandler> _handlers;

        /// <summary>Регистрирует один обработчик на каждый поддерживаемый вид ресурса.</summary>
        public PurchaseCostHandlers(IEnumerable<IPurchaseCostHandler> handlers)
        {
            _handlers = handlers
                .SelectMany(handler => handler.SupportedTypes.Select(type => (type, handler)))
                .ToDictionary(entry => entry.type, entry => entry.handler);
        }

        internal IPurchaseCostHandler this[int type] => _handlers[type];

        /// <summary>Проверяет исходные строки и итоговые суммы цены по зарегистрированным обработчикам без чтения остатков.</summary>
        public PurchaseResult CheckFormat(IPrice price, string productId)
        {
            if (price == null || price is ResourcePrice { Cost: null })
                return PurchaseResult.Failure(PurchaseResultReason.CostIsNull, productId);
            if (price is not ResourcePrice resources)
                return PurchaseResult.Failure(PurchaseResultReason.UnsupportedCostType, productId);

            var format = CheckRows(resources.SourceRows, productId);
            return format.IsSuccess ? CheckRows(resources.Cost, productId) : format;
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
