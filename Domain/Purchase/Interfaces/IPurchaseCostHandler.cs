using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Purchase.Interfaces
{
    /// <summary>Проверяет и списывает одну строку цены.</summary>
    public interface IPurchaseCostHandler
    {
        /// <summary>Непустые идентификаторы видов ресурсов, которые можно потратить через этот обработчик.</summary>
        IEnumerable<string> SupportedTypes { get; }

        /// <summary>Проверяет формат количества для этого вида без чтения или изменения остатка.</summary>
        bool IsValidCost(IResourceModel cost);

        /// <summary>Хватает ли ресурса для оплаты. Остаток не меняется.</summary>
        bool CanPay(IResourceModel cost);

        /// <summary>Возвращает true, если удалось списать всю указанную сумму.</summary>
        bool TryPay(IResourceModel cost);
    }
}
