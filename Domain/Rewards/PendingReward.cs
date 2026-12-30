using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory;
using Core.Resources;
using Core.Resources.Interfaces;

namespace Core.Rewards
{
    /// <summary>Одна отложенная награда с неизменяемым порядком вариантов.</summary>
    public sealed class ChoiceReward : ResourceModel
    {
        public IReadOnlyList<IResourceModel> Options { get; }

        public ChoiceReward(string type, IEnumerable<IResourceModel> options) : base(type, string.Empty, 1)
        {
            Options = Array.AsReadOnly(options?.Select(option => option == null ? null : Snapshot(option)).ToArray() ?? Array.Empty<ResourceModel>());
        }
    }

    /// <summary>Одна запись в инвентаре. Списывается целиком после получения награды.</summary>
    [Serializable]
    public sealed class PendingReward : ConsumableInventoryItem
    {
        /// <summary>Зарезервированный тип записи отложенной награды в инвентаре.</summary>
        public const string ResourceType = "core.pending-reward";

        /// <summary>Тип служебной записи. Вид выдаваемого ресурса хранится в <see cref="Reward"/>.</summary>
        public override string Type => ResourceType;

        /// <summary>Источник начисления. При покупке содержит ID транзакции.</summary>
        public string Source { get; }

        /// <summary>Снимок назначенной награды. Сама запись расходуется ровно один раз.</summary>
        public IResourceModel Reward { get; }

        /// <summary>Создаёт одну запись с источником и порядком вариантов награды.</summary>
        public PendingReward(string id, string source, IResourceModel reward) : base(id)
        {
            Source = source;
            Reward = ResourceModel.Snapshot(reward ?? throw new ArgumentNullException(nameof(reward)));
            if (string.IsNullOrWhiteSpace(Reward.Type) ||
                Reward is ChoiceReward choice &&
                choice.Options.Any(option => option != null && string.IsNullOrWhiteSpace(option.Type)))
                throw new ArgumentException("Reward and its options must have a non-blank resource type.", nameof(reward));
        }

        internal IResourceModel GetClaimReward(int? optionIndex)
        {
            if (Reward is not ChoiceReward choice)
                return optionIndex.HasValue ? null : Reward;

            return optionIndex is int index && index >= 0 && index < choice.Options.Count
                ? choice.Options[index]
                : null;
        }
    }
}
