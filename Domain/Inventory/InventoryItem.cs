using System;

namespace Core.Inventory
{
    [Serializable]
    public abstract class InventoryItem
    {
        public string Id;

        /// <summary>Непустой идентификатор вида ресурса. Сравнивается по Ordinal.</summary>
        public abstract string Type { get; }

        protected InventoryItem()
        {
        }

        protected InventoryItem(string id)
        {
            Id = id;
        }
    }

    /// <summary>Предмет, который можно накапливать и расходовать по количеству.</summary>
    [Serializable]
    public abstract class ConsumableInventoryItem : InventoryItem
    {
        public int Amount;

        internal ConsumableInventoryItem WithAmount(int amount)
        {
            var copy = (ConsumableInventoryItem)MemberwiseClone();
            copy.Amount = amount;
            return copy;
        }

        protected ConsumableInventoryItem()
        {
        }

        protected ConsumableInventoryItem(string id, int amount = 1) : base(id)
        {
            Amount = amount;
        }
    }
}
