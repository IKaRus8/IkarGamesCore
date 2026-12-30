namespace Core.Purchase
{
    public readonly struct PurchaseResult
    {
        public bool IsSuccess => Reason == PurchaseResultReason.Success;
        public PurchaseResultReason Reason { get; }
        public string ProductId { get; }
        public string ResourceId { get; }

        /// <summary>Идентификатор совершённой операции. У проверки и отказа отсутствует.</summary>
        public string TransactionId { get; }

        private PurchaseResult(PurchaseResultReason reason, string productId, string resourceId,
            string transactionId = null)
        {
            Reason = reason;
            ProductId = productId;
            ResourceId = resourceId;
            TransactionId = transactionId;
        }

        public static PurchaseResult Success(string productId, string transactionId = null)
        {
            return new PurchaseResult(PurchaseResultReason.Success, productId, null, transactionId);
        }

        public static PurchaseResult Failure(PurchaseResultReason reason, string productId = null, string resourceId = null)
        {
            if (reason == PurchaseResultReason.Success)
                throw new System.ArgumentException("A failure requires a failure reason.", nameof(reason));

            return new PurchaseResult(reason, productId, resourceId);
        }
    }
}
