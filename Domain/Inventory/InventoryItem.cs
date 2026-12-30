using System;

namespace Core.Inventory
{
    [Serializable]
    public abstract class InventoryItem
    {
        public string Id;

        /// <summary>Тип ресурса для проверки выдачи и оплаты по ID.</summary>
        public abstract int Type { get; }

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

        protected ConsumableInventoryItem()
        {
        }

        protected ConsumableInventoryItem(string id, int amount = 1) : base(id)
        {
            Amount = amount;
        }
    }
}
