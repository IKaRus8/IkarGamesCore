using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory.Interfaces;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Inventory
{
    public class Inventory : IInventoryWithTrySet
    {
        private const string SaveKey = "save.inventory";
        private readonly ISaveService _saveService;

        public IReadOnlyDictionary<string, InventoryItem> Items => LoadItems();

        public Inventory(ISaveService saveService)
        {
            _saveService = saveService;
        }

        /// <inheritdoc />
        public void Set(InventoryItem item)
        {
            if (TrySet(item, out var reason))
            {
                return;
            }

            switch (reason)
            {
                case InventorySetFailure.NullItem:
                    CustomLogger.LogError("Inventory item was not saved: item is null.", this);
                    break;
                case InventorySetFailure.EmptyId:
                    CustomLogger.LogError($"Inventory item '{item.GetType().Name}' was not saved: id is null or empty.", this);
                    break;
                case InventorySetFailure.EmptyType:
                    CustomLogger.LogError($"Inventory item '{item.Id}' was not saved: resource type is null or whitespace.", this);
                    break;
                case InventorySetFailure.TypeConflict:
                    CustomLogger.LogError($"Cannot replace '{item.Id}' with a different item type.", this);
                    break;
            }
        }

        /// <inheritdoc />
        public bool TrySet(InventoryItem item, out InventorySetFailure reason)
        {
            if (item == null)
            {
                reason = InventorySetFailure.NullItem;
                return false;
            }

            if (string.IsNullOrEmpty(item.Id))
            {
                reason = InventorySetFailure.EmptyId;
                return false;
            }

            var type = item.Type;
            if (string.IsNullOrWhiteSpace(type))
            {
                reason = InventorySetFailure.EmptyType;
                return false;
            }

            var items = LoadItems();
            if (items.TryGetValue(item.Id, out var current) &&
                !string.Equals(current.Type, type, StringComparison.Ordinal))
            {
                reason = InventorySetFailure.TypeConflict;
                return false;
            }

            var updated = new Dictionary<string, InventoryItem>(items, items.Comparer) { [item.Id] = item };
            SaveItems(updated);
            reason = InventorySetFailure.None;
            return true;
        }

        public bool TryConsume(string id, int amount = 1)
        {
            if (!TryGetConsumable(id, amount, out var items, out var stack))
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

        /// <inheritdoc />
        public bool CanConsume(string id, int amount) => TryGetConsumable(id, amount, out _, out _);

        /// <inheritdoc />
        public bool Uses(ISaveService saves) => ReferenceEquals(_saveService, saves);

        private bool TryGetConsumable(string id, int amount, out Dictionary<string, InventoryItem> items,
            out ConsumableInventoryItem stack)
        {
            items = null;
            stack = null;
            if (string.IsNullOrEmpty(id) || amount <= 0)
                return false;

            items = LoadItems();
            stack = items.TryGetValue(id, out var item) ? item as ConsumableInventoryItem : null;
            return stack != null && stack.Amount >= amount;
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
            return _saveService.Get(SaveKey, new Dictionary<string, InventoryItem>());
        }

        private void SaveItems(Dictionary<string, InventoryItem> items)
        {
            _saveService.Set(SaveKey, items);
        }
    }
}
