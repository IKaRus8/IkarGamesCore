using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Purchase.Interfaces
{
    /// <summary>Проверяет формат строки цены и определяет источник списания.</summary>
    public interface IPurchaseCostHandler
    {
        /// <summary>Непустые идентификаторы видов ресурсов, которые можно потратить через этот обработчик.</summary>
        IEnumerable<string> SupportedTypes { get; }

        /// <summary>Проверяет формат количества для этого вида без чтения или изменения остатка.</summary>
        bool IsValidCost(IResourceModel cost);

        /// <summary>
        /// Возвращает источник списания для строки цены. Алиасы одного ресурса должны указывать
        /// один источник. Метод используется при проверке формата и не читает остатки,
        /// не изменяет состояние и не отправляет уведомления.
        /// </summary>
        PurchaseSource Resolve(string type, string id);
    }
}
