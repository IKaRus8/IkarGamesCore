namespace Core.Purchase.Interfaces
{
    /// <summary>
    /// Проверяет и выполняет покупки продуктов.
    /// </summary>
    public interface IPurchaseService
    {
        /// <summary>Проверяет продукт, его содержимое и баланс без списания.</summary>
        PurchaseResult Check(IProduct product);

        /// <summary>Повторно проверяет продукт и выполняет покупку.</summary>
        PurchaseResult Buy(IProduct product);
    }
}
