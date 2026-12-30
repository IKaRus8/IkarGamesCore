using Core.Resources.Interfaces;
using Core.Rewards;

namespace Core.Resources
{
    public class ResourceModel : IResourceModel
    {
        internal const double FractionalAmountRelativeTolerance = 1e-5;

        public string Id { get; }
        public string Type { get; }
        public float Amount { get; }

        /// <summary>Фиксирует значения интерфейса и переиспользует неизменяемые модели Core.</summary>
        public static ResourceModel Snapshot(IResourceModel resource)
        {
            if (resource is ChoiceReward choice)
                return choice;
            if (resource.GetType() == typeof(ResourceModel))
                return (ResourceModel)resource;

            return new ResourceModel(resource.Type, resource.Id, resource.Amount);
        }

        public ResourceModel(string type, string id, float amount)
        {
            Type = type;
            Id = id;
            Amount = amount;
        }
    }
}
