using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory.Interfaces;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Inventory
{
    public class Inventory : IInventory
    {
        private const string InventoryKey = "save.inventory";
        private readonly ISaveService _saveService;

        public IReadOnlyDictionary<string, InventoryItem> Items => LoadItems();

        public Inventory(ISaveService saveService)
        {
            _saveService = saveService;
        }

        public void Set(InventoryItem item)
        {
            if (item == null)
            {
                CustomLogger.LogError("Inventory item was not saved: item is null.", this);
                return;
            }

            if (string.IsNullOrEmpty(item.Id))
            {
                CustomLogger.LogError($"Inventory item '{item.GetType().Name}' was not saved: id is null or empty.", this);
                return;
            }

            var type = item.Type;
            if (string.IsNullOrWhiteSpace(type))
            {
                CustomLogger.LogError($"Inventory item '{item.Id}' was not saved: resource type is null or whitespace.", this);
                return;
            }

            var items = LoadItems();
            if (items.TryGetValue(item.Id, out var current) &&
                !string.Equals(current.Type, type, StringComparison.Ordinal))
            {
                CustomLogger.LogError($"Cannot replace '{item.Id}' with a different item type.", this);
                return;
            }

            items[item.Id] = item;
            SaveItems(items);
        }

        public bool TryConsume(string id, int amount = 1)
        {
            if (string.IsNullOrEmpty(id) || amount <= 0)
                return false;

            var items = LoadItems();
            if (!items.TryGetValue(id, out var item) || item is not ConsumableInventoryItem stack || stack.Amount < amount)
                return false;

            stack.Amount -= amount;
            if (stack.Amount == 0)
                items.Remove(id);

            SaveItems(items);
            return true;
        }

        public IReadOnlyCollection<TItem> GetAll<TItem>() where TItem : InventoryItem
        {
            return LoadItems()
                .Values
                .OfType<TItem>()
                .ToArray();
        }

        public bool TryGet<TItem>(string id, out TItem item) where TItem : InventoryItem
        {
            item = null;

            if (string.IsNullOrEmpty(id))
            {
                return false;
            }

            if (!LoadItems().TryGetValue(id, out var inventoryItem))
            {
                return false;
            }

            item = inventoryItem as TItem;
            return item != null;
        }

        private Dictionary<string, InventoryItem> LoadItems()
        {
            return _saveService.Get(InventoryKey, new Dictionary<string, InventoryItem>());
        }

        private void SaveItems(Dictionary<string, InventoryItem> items)
        {
            _saveService.Set(InventoryKey, items);
        }
    }
}
