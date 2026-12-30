using System;
using System.Collections.Generic;
using System.Numerics;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;

namespace Core.Purchase
{
    /// <summary>Цена в ресурсах. Для бесплатной покупки передают пустой список.</summary>
    public sealed class ResourcePrice : IPrice
    {
        /// <summary>Суммы по типу и ID ресурса в порядке первого появления.</summary>
        public IReadOnlyList<IResourceModel> Cost { get; }

        /// <summary>Неизменяемые исходные строки, сохранённые для проверки формата до оплаты.</summary>
        internal IReadOnlyList<IResourceModel> SourceRows { get; }

        internal IResourceModel UnrepresentableCost { get; }

        public ResourcePrice(IReadOnlyList<IResourceModel> cost)
        {
            if (cost == null)
                return;

            var rows = new List<IResourceModel>(cost.Count);
            // Сравнение строк в составном ключе по умолчанию использует Ordinal.
            var positions = new Dictionary<(string Type, string Id), int>();
            var grouped = new Dictionary<int, GroupAmount>();
            var sourceRows = new IResourceModel[cost.Count];
            var sourceIndex = 0;
            foreach (var row in cost)
            {
                var resource = row == null ? null : ResourceModel.Snapshot(row);
                sourceRows[sourceIndex++] = resource;
                if (!IsValidCost(resource))
                {
                    rows.Add(resource);
                    continue;
                }

                var key = (resource.Type, resource.Id);
                if (positions.TryGetValue(key, out var index))
                {
                    if (!grouped.TryGetValue(index, out var amount))
                        amount = new GroupAmount(rows[index].Amount);

                    grouped[index] = amount.Add(resource.Amount);
                }
                else
                {
                    positions.Add(key, rows.Count);
                    rows.Add(resource);
                }
            }

            for (var index = 0; index < rows.Count; index++)
            {
                if (!grouped.TryGetValue(index, out var group))
                    continue;

                var row = rows[index];
                if (!group.TryGetAmount(out var amount))
                    UnrepresentableCost ??= row;

                rows[index] = new ResourceModel(row.Type, row.Id, amount);
            }

            SourceRows = Array.AsReadOnly(sourceRows);
            Cost = rows.AsReadOnly();
        }

        /// <summary>Проверяет заполненность типа и ID и конечное положительное количество.</summary>
        public static bool IsValidCost(IResourceModel cost) =>
            cost != null && !string.IsNullOrWhiteSpace(cost.Type) && !string.IsNullOrWhiteSpace(cost.Id) &&
            float.IsFinite(cost.Amount) && cost.Amount > 0;

        private readonly struct GroupAmount
        {
            private static readonly double FloatQuantum = Math.Pow(2d, -149);
            private readonly BigInteger _units;
            private readonly float _smallest;
            private readonly bool _isWhole;

            public GroupAmount(float amount) : this(ToUnits(amount), amount, IsWhole(amount)) { }

            private GroupAmount(BigInteger units, float smallest, bool isWhole)
            {
                _units = units;
                _smallest = smallest;
                _isWhole = isWhole;
            }

            public GroupAmount Add(float amount) =>
                new(_units + ToUnits(amount), Math.Min(_smallest, amount), _isWhole && IsWhole(amount));

            public bool TryGetAmount(out float amount)
            {
                amount = (float)((double)_units * FloatQuantum);
                if (!float.IsFinite(amount))
                    return false;

                var error = BigInteger.Abs(ToUnits(amount) - _units);
                return _isWhole
                    ? error.IsZero
                    : (double)error <= (double)ToUnits(_smallest) * ResourceModel.FractionalAmountRelativeTolerance;
            }

            private static bool IsWhole(float amount) => amount == Math.Truncate(amount);

            // Любой положительный float кратен 2^-149. Масштабирование в double сохраняет все его биты.
            private static BigInteger ToUnits(float amount) => new((double)amount / FloatQuantum);
        }
    }
}
