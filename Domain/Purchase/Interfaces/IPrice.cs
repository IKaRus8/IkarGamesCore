namespace Core.Purchase.Interfaces
{
    /// <summary>
    /// Цена продукта. Сервис покупок принимает <see cref="ResourcePrice"/> и отклоняет другие
    /// реализации с результатом <see cref="PurchaseResultReason.UnsupportedCostType"/>.
    /// Новые виды ресурсов в строках цены подключаются через <see cref="IPurchaseCostHandler"/>.
    /// Ресурс в цене определяется парой Type и Id. Ключ предмета в инвентаре — только Id.
    /// </summary>
    public interface IPrice { }
}
