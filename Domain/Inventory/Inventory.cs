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

            var updated = new Dictionary<string, InventoryItem>(items, items.Comparer) { [item.Id] = item };
            SaveItems(updated);
        }

        public bool TryConsume(string id, int amount = 1)
        {
            if (string.IsNullOrEmpty(id) || amount <= 0)
                return false;

            var items = LoadItems();
            if (!items.TryGetValue(id, out var item) || item is not ConsumableInventoryItem stack || stack.Amount < amount)
                return false;

            var updated = new Dictionary<string, InventoryItem>(items, items.Comparer);
            var remaining = stack.Amount - amount;
            if (remaining == 0)
                updated.Remove(id);
            else
                updated[id] = stack.WithAmount(remaining);

            SaveItems(updated);
            return true;
        }

        internal void EnsureSaveService(ISaveService saves)
        {
            if (!ReferenceEquals(_saveService, saves))
                throw new ArgumentException("Purchase and inventory must use the same save service.", nameof(saves));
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
            return _saveService.Get(ISaveService.InventoryKey, new Dictionary<string, InventoryItem>());
        }

        private void SaveItems(Dictionary<string, InventoryItem> items)
        {
            _saveService.Set(ISaveService.InventoryKey, items);
        }
    }
}
