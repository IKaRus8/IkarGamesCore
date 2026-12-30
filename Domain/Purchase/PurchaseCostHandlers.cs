using System;
using System.Collections.Generic;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Saves.Interfaces;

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

        /// <summary>Проверяет исходные строки и итоговые суммы цены по зарегистрированным обработчикам без чтения остатков.</summary>
        public PurchaseResult CheckFormat(IPrice price, string productId) => Prepare(price, productId, out _);

        internal PurchaseResult Prepare(IPrice price, string productId, out List<Charge> charges)
        {
            charges = null;
            if (price == null || price is ResourcePrice { Cost: null })
                return PurchaseResult.Failure(PurchaseResultReason.CostIsNull, productId);
            if (price is not ResourcePrice resources)
                return PurchaseResult.Failure(PurchaseResultReason.UnsupportedCostType, productId);

            foreach (var cost in resources.SourceRows)
            {
                if (!ResourcePrice.IsValidCost(cost))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost?.Id);
                if (!_handlers.TryGetValue(cost.Type, out var handler))
                    return PurchaseResult.Failure(PurchaseResultReason.UnsupportedCostType, productId, cost.Id);
                if (!handler.IsValidCost(cost))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost.Id);
            }

            charges = new List<Charge>();
            var byAddress = new Dictionary<(PurchaseSource.SourceKind Kind, string Id), Charge>();
            var byAlias = new Dictionary<(string Type, string Id), (Charge Charge, PurchaseSource Source)>();
            foreach (var cost in resources.SourceRows)
            {
                var alias = (cost.Type, cost.Id);
                if (byAlias.TryGetValue(alias, out var known))
                {
                    if (!known.Source.IsValidAmount(cost.Amount))
                        return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost.Id);

                    known.Charge.AddAmount(cost.Amount);
                    continue;
                }

                var source = _handlers[cost.Type].Resolve(cost.Type, cost.Id);
                if (source == null || !source.IsValidAmount(cost.Amount))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, cost.Id);

                var address = (source.Kind, source.Id);
                if (byAddress.TryGetValue(address, out var charge))
                {
                    if (!charge.Source.IsCompatibleWith(source))
                        throw new InvalidOperationException($"Multiple incompatible purchase sources for '{source.Id}'.");

                    charge.AddAlias(source, cost);
                    charge.AddAmount(cost.Amount);
                }
                else
                {
                    charge = new Charge(source, cost);
                    byAddress.Add(address, charge);
                    charges.Add(charge);
                }

                byAlias.Add(alias, (charge, source));
            }

            foreach (var charge in charges)
                if (!charge.ValidateAmount(_handlers))
                    return PurchaseResult.Failure(PurchaseResultReason.InvalidCost, productId, charge.ResourceId);

            return PurchaseResult.Success(productId);
        }

        internal sealed class Charge
        {
            private readonly List<(PurchaseSource Source, IResourceModel Row)> _aliases = new();
            private ResourcePrice.GroupAmount _sum;
            private float _amount;

            internal Charge(PurchaseSource source, IResourceModel row)
            {
                _aliases.Add((source, row));
                _sum = new ResourcePrice.GroupAmount(row.Amount);
            }

            internal PurchaseSource Source => _aliases[0].Source;
            internal string ResourceId => _aliases[0].Row.Id;

            internal void AddAlias(PurchaseSource source, IResourceModel row) => _aliases.Add((source, row));
            internal void AddAmount(float amount) => _sum = _sum.Add(amount);

            internal bool ValidateAmount(Dictionary<string, IPurchaseCostHandler> handlers)
            {
                if (!_sum.TryGetAmount(out _amount) || !Source.IsValidAmount(_amount))
                    return false;

                foreach (var (_, row) in _aliases)
                    if (_amount != row.Amount && !handlers[row.Type].IsValidCost(new ResourceModel(row.Type, row.Id, _amount)))
                        return false;

                return true;
            }

            internal Func<ISaveTransaction, bool> Prepare(ISaveService saves)
            {
                foreach (var (source, _) in _aliases)
                    if (!source.MatchesItem())
                        return null;

                return Source.Prepare(saves, _amount);
            }
        }
    }
}
