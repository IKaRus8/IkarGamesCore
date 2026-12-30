using System;
using System.Collections.Generic;
using Core.Resources.Interfaces;

namespace Core.Rewards.Interfaces
{
    /// <summary>
    /// Применяет награды поддерживаемых типов ресурсов.
    /// </summary>
    public interface IRewardHandler
    {
        /// <summary>
        /// Непустые идентификаторы видов ресурсов, которые умеет применять обработчик.
        /// </summary>
        IEnumerable<string> SupportedTypes { get; }

        /// <summary>
        /// Проверяет ресурс без начисления. Для неповторяемой награды учитывает уже назначенные ID.
        /// </summary>
        RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null);

        /// <summary>
        /// Применяет одну награду. Возвращает false при отказе до изменения игрового состояния.
        /// </summary>
        bool TryApplyReward(IResourceModel reward);
    }
}
