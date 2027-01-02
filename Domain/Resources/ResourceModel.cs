using Core.Resources.Interfaces;
using Core.Rewards;

namespace Core.Resources
{
    public class ResourceModel : IResourceModel
    {
        public string Id { get; }
        public string Type { get; }
        public float Amount { get; }

        /// <summary>Фиксирует <see cref="IResourceModel.Type"/>, <see cref="IResourceModel.Id"/> и <see cref="IResourceModel.Amount"/>.</summary>
        /// <remarks>
        /// Переиспользует экземпляр <see cref="ResourceModel"/> или <see cref="ChoiceReward"/>
        /// с его неизменяемыми снимками вариантов. Для других реализаций и наследников создаёт
        /// обычную <see cref="ResourceModel"/> из трёх свойств интерфейса. Дополнительные данные и тип исходной модели теряются.
        /// </remarks>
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
