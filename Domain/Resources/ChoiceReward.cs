using System;
using System.Collections.Generic;
using System.Linq;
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
}
