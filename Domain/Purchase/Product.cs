using Core.Purchase.Interfaces;
using Core.Resources.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Purchase
{
    public class Product : IProduct
    {
        public string Id { get; }
        public IResourceModel[] Rewards { get; }
        public IPrice Price { get; }

        public Product(string id, IResourceModel[] rewards, IPrice price)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                CustomLogger.LogWarning("Product created with empty id.");
            }

            if (rewards == null)
            {
                CustomLogger.LogWarning($"Product '{id}' created with null rewards.");
            }

            if (price == null)
            {
                CustomLogger.LogWarning($"Product '{id}' created with null price.");
            }

            Id = id;
            Price = price;
            Rewards = rewards;
        }
    }
}
