namespace Core.Purchase
{
    public enum PurchaseResultReason
    {
        ProductIsNull = 0,
        Success = 1,
        ProductIdIsEmpty = 2,
        CostIsNull = 3,
        RewardsAreNull = 4,
        UnsupportedCostType = 5,
        NotEnoughResources = 6,
        UnsupportedReward = 7,
        InvalidCost = 8,
        PurchaseInProgress = 9,
    }
}
