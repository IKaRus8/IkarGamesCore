using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Rewards.Interfaces
{
    /// <summary>Хранит записи до выдачи наград игроку.</summary>
    public interface IPendingRewardService
    {
        string Add(IResourceModel reward, string source = null);
        bool Contains(string resourceId);
        bool TryGet(string id, out PendingReward entry);
        IReadOnlyList<PendingReward> GetPendingRewards();
        bool Remove(string id);
    }
}
