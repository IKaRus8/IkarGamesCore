using Core.Resources.Interfaces;

namespace Core.Resources
{
    public class ResourceModel : IResourceModel
    {
        public string Id { get; }
        public int Type { get; }
        public float Amount { get; }

        /// <summary>Фиксирует значение изменяемого ресурса и сохраняет тип неизменяемой модели.</summary>
        public static ResourceModel Snapshot(IResourceModel resource) =>
            resource as ResourceModel ?? new ResourceModel(resource.Type, resource.Id, resource.Amount);

        public ResourceModel(int type, string id, float amount)
        {
            Type = type;
            Id = id;
            Amount = amount;
        }
    }
}
