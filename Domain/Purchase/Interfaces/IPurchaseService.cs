namespace Core.Purchase.Interfaces
{
    /// <summary>
    /// Проверяет и выполняет покупки продуктов.
    /// </summary>
    public interface IPurchaseService
    {
        /// <summary>Проверяет продукт, награды и всю цену без списания, записи и уведомлений.</summary>
        PurchaseResult Check(IProduct product);

        /// <summary>
        /// Повторно проверяет продукт и принимает покупку. Успех с ID транзакции означает,
        /// что оплата и награды приняты. При ошибке записи повторяют Flush сохранения.
        /// </summary>
        PurchaseResult Buy(IProduct product);
    }
}
