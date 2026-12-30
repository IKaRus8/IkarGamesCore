using Core.Inventory;
using Core.Resources.Interfaces;

namespace Core.Inventory.Interfaces
{
    /// <summary>
    /// Создает предмет инвентаря из модели ресурса.
    /// </summary>
    public interface IInventoryItemFactory
    {
        /// <summary>
        /// Преобразует ресурс в предмет инвентаря.
        /// </summary>
        InventoryItem Create(IResourceModel resource);
    }
}
