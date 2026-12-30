using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Rewards.Interfaces
{
    /// <summary>Проверяет и выдаёт награды через обработчики ресурсов.</summary>
    public interface IRewardService
    {
        /// <summary>Проверяет возможность немедленной выдачи конкретного ресурса.</summary>
        bool CanApplyReward(IResourceModel reward);

        /// <summary>Возвращает только фактически начисленные награды.</summary>
        IReadOnlyList<IResourceModel> GrantRewardsImmediately(IEnumerable<IResourceModel> rewards);

        IReadOnlyList<PendingReward> GetPendingRewards();

        /// <summary>Проверяет назначение ресурса или варианты выбора до оплаты и запуска уровня.</summary>
        /// <param name="reward">Проверяемая награда.</param>
        /// <param name="selected">Уже отобранные награды того же набора.</param>
        RewardAvailability CheckGrant(IResourceModel reward, IReadOnlyList<IResourceModel> selected = null);

        /// <summary>Выдаёт одну награду либо выбранный вариант. Удаляет запись только при успехе.</summary>
        bool TryClaimReward(string claimId, int? optionIndex = null);

        /// <summary>Выдаёт обычные награды. Варианты выбора остаются до явного решения игрока.</summary>
        IReadOnlyList<PendingReward> ClaimAll(IEnumerable<PendingReward> shown = null);
    }
}
