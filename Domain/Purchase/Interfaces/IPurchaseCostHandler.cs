using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Purchase.Interfaces
{
    /// <summary>Проверяет формат и резервирует одну строку цены.</summary>
    public interface IPurchaseCostHandler
    {
        /// <summary>Непустые идентификаторы видов ресурсов, которые можно потратить через этот обработчик.</summary>
        IEnumerable<string> SupportedTypes { get; }

        /// <summary>Проверяет формат количества для этого вида без чтения или изменения остатка.</summary>
        bool IsValidCost(IResourceModel cost);

        /// <summary>
        /// Резервирует всю сумму по текущему подготовленному остатку. Возвращает false при нехватке.
        /// Метод вызывается при проверке и покупке. Для кошелька, инвентаря и собственного ключа
        /// используйте переданный резерв. Прямые изменения ресурсов, уведомления и другие внешние
        /// эффекты во время подготовки нарушают контракт.
        /// </summary>
        bool TryReserve(IResourceModel cost, PurchaseReservation reservation);
    }
}
