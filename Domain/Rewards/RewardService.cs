using System;
using System.Collections.Generic;
using System.Linq;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards.Interfaces;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Rewards
{
    public class RewardService : IRewardService
    {
        private readonly Dictionary<int, IRewardHandler> _handlers;
        private readonly IPendingRewardService _pending;
        private readonly ISaveService _saves;
        // Подписчик баланса может запросить ту же запись во время начисления.
        private readonly HashSet<string> _claiming = new();

        public RewardService(List<IRewardHandler> handlers, IPendingRewardService pending, ISaveService saves)
        {
            _pending = pending;
            _saves = saves;
            _handlers = handlers
                .SelectMany(handler => handler.SupportedTypes.Select(type => (type, handler)))
                .ToDictionary(x => x.type, x => x.handler);
        }

        public bool CanApplyReward(IResourceModel reward) => TryGetApplicableRewardHandler(reward, out _);

        public IReadOnlyList<IResourceModel> GrantRewardsImmediately(IEnumerable<IResourceModel> rewards)
        {
            if (rewards == null)
                return Array.Empty<IResourceModel>();

            var granted = new List<IResourceModel>();
            foreach (var reward in rewards)
            {
                if (!TryGetApplicableRewardHandler(reward, out var handler))
                {
                    CustomLogger.LogWarning(
                        $"Invalid or unsupported reward: type '{reward?.Type}', id '{reward?.Id}', amount '{reward?.Amount}'.",
                        this);
                    continue;
                }

                if (handler.TryApplyReward(reward))
                    granted.Add(ResourceModel.Snapshot(reward));
            }

            return granted.AsReadOnly();
        }

        private IRewardHandler FindHandler(IResourceModel reward) =>
            reward != null && !string.IsNullOrWhiteSpace(reward.Id) && _handlers.TryGetValue(reward.Type, out var handler)
                ? handler : null;

        private bool TryGetApplicableRewardHandler(IResourceModel reward, out IRewardHandler handler)
        {
            handler = FindHandler(reward);
            return handler != null && handler.CheckReward(reward) != RewardAvailability.Invalid;
        }

        public IReadOnlyList<PendingReward> GetPendingRewards() => _pending.GetPendingRewards();

        public RewardAvailability CheckGrant(IResourceModel reward, IReadOnlyList<IResourceModel> selected = null)
        {
            if (reward is ChoiceReward choice)
                return choice.Options.Count > 0 && choice.Options.All(CanApplyReward)
                    ? RewardAvailability.Available
                    : RewardAvailability.Invalid;

            bool IsAssigned(string id) => _pending.Contains(id) || selected?.Any(item => item.Id == id) == true;
            return FindHandler(reward)?.CheckReward(reward, IsAssigned) ?? RewardAvailability.Invalid;
        }

        public IReadOnlyList<PendingReward> ClaimAll(IEnumerable<PendingReward> shown = null)
        {
            var claimed = new List<PendingReward>();
            foreach (var item in shown ?? GetPendingRewards())
                if (item.Reward is not ChoiceReward && TryClaimReward(item.Id))
                    claimed.Add(item);
            return claimed;
        }

        public bool TryClaimReward(string claimId, int? optionIndex = null)
        {
            if (!_pending.TryGet(claimId, out var item) || !_claiming.Add(claimId))
                return false;
            try
            {
                var reward = item.GetClaimReward(optionIndex);
                if (reward == null || !Flush(claimId)) return false;

                var granted = false;
                _saves.StageBatch(() =>
                {
                    if (GrantRewardsImmediately(new[] { reward }).Count == 0) return;
                    granted = _pending.Remove(claimId);
                });
                if (granted) Flush(claimId);
                return granted;
            }
            finally
            {
                _claiming.Remove(claimId);
            }
        }

        private bool Flush(string id)
        {
            try { _saves.Flush(); return true; }
            catch (Exception error)
            {
                CustomLogger.LogError($"Reward '{id}' is pending save. {error}", this);
                return false;
            }
        }
    }
}
