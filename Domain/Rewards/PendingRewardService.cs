using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory.Interfaces;
using Core.Resources.Interfaces;
using Core.Rewards.Interfaces;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Rewards
{
    public sealed class PendingRewardService : IPendingRewardService
    {
        private readonly IInventory _inventory;
        private readonly ISaveService _saves;

        public PendingRewardService(IInventory inventory, ISaveService saves)
        {
            _inventory = inventory;
            _saves = saves;
        }

        /// <inheritdoc />
        public bool Uses(ISaveService saves) => ReferenceEquals(_saves, saves) && _inventory.Uses(saves);

        /// <inheritdoc />
        public string Add(IResourceModel reward, string source = null)
        {
            var id = Guid.NewGuid().ToString("N");
            var entry = new PendingReward(id, source, reward);
            if (_inventory is IInventoryWithTrySet inventoryWithTrySet)
            {
                if (!inventoryWithTrySet.TrySet(entry, out _))
                {
                    return null;
                }
            }
            else
            {
                _inventory.Set(entry);
                if (!TryGet(id, out _))
                {
                    return null;
                }
            }

            Flush(id);
            return id;
        }

        public bool TryGet(string id, out PendingReward entry) => _inventory.TryGet(id, out entry);

        public bool Remove(string id) => TryGet(id, out _) && _inventory.TryConsume(id);

        public bool Contains(string resourceId) => !string.IsNullOrWhiteSpace(resourceId) &&
            _inventory.GetAll<PendingReward>().Any(item => item.Reward.Id == resourceId);

        public IReadOnlyList<PendingReward> GetPendingRewards() => _inventory.GetAll<PendingReward>().ToArray();

        private void Flush(string id)
        {
            try { _saves.Flush(); }
            catch (Exception error) { CustomLogger.LogError($"Reward '{id}' is pending save. {error}", this); }
        }
    }
}
