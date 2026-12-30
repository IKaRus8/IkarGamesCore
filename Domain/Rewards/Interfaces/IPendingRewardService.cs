using System.Collections.Generic;
using Core.Resources.Interfaces;
using Core.Saves.Interfaces;

namespace Core.Rewards.Interfaces
{
    /// <summary>Хранит записи до выдачи наград игроку.</summary>
    public interface IPendingRewardService : ISaveParticipant
    {
        /// <summary>
        /// Подготавливает запись и возвращает её непустой ID, при отказе возвращает null.
        /// Внутри покупки записывает только в сохранение этой покупки и соблюдает его изоляцию.
        /// </summary>
        string Add(IResourceModel reward, string source = null);
        bool Contains(string resourceId);
        bool TryGet(string id, out PendingReward entry);
        IReadOnlyList<PendingReward> GetPendingRewards();
        bool Remove(string id);
    }
}
