using System;
using System.Collections.Generic;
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

        public ResourcePrice(IReadOnlyList<IResourceModel> cost)
        {
            if (cost == null)
                return;

            var rows = new List<IResourceModel>(cost.Count);
            // Сравнение строк в составном ключе по умолчанию использует Ordinal.
            var positions = new Dictionary<(string Type, string Id), int>();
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
                    rows[index] = new ResourceModel(resource.Type, resource.Id, rows[index].Amount + resource.Amount);
                else
                {
                    positions.Add(key, rows.Count);
                    rows.Add(resource);
                }
            }

            SourceRows = Array.AsReadOnly(sourceRows);
            Cost = rows.AsReadOnly();
        }

        /// <summary>Проверяет заполненность типа и ID и конечное положительное количество.</summary>
        public static bool IsValidCost(IResourceModel cost) =>
            cost != null && !string.IsNullOrWhiteSpace(cost.Type) && !string.IsNullOrWhiteSpace(cost.Id) &&
            float.IsFinite(cost.Amount) && cost.Amount > 0;
    }
}
