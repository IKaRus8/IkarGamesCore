namespace Core.Inventory.Interfaces
{
    /// <summary>Инвентарь с явным результатом записи предмета.</summary>
    public interface IInventoryWithTrySet : IInventory
    {
        /// <summary>
        /// Записывает предмет по ID. Если ID уже занят, тип предмета должен совпадать с типом в инвентаре.
        /// При отказе сохраняет текущее состояние и сообщает причину без записи в журнал.
        /// </summary>
        /// <param name="item">Предмет для записи.</param>
        /// <param name="reason">Причина отказа или <see cref="InventorySetFailure.None"/> при успехе.</param>
        /// <returns>true, если предмет записан в инвентарь.</returns>
        bool TrySet(InventoryItem item, out InventorySetFailure reason);
    }
}
