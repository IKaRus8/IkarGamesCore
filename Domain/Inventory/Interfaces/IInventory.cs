using System.Collections.Generic;
using Core.Saves.Interfaces;

namespace Core.Inventory.Interfaces
{
    /// <summary>
    /// Хранит и выдает предметы инвентаря по идентификатору.
    /// </summary>
    public interface IInventory : ISaveParticipant
    {
        /// <summary>
        /// Текущий набор предметов по их идентификаторам.
        /// </summary>
        IReadOnlyDictionary<string, InventoryItem> Items { get; }

        /// <summary>
        /// Записывает новый или изменённый предмет по ID. Замена типа предмета запрещена.
        /// </summary>
        void Set(InventoryItem item);

        /// <summary>
        /// Списывает указанное количество расходуемого предмета, при нуле удаляет запись.
        /// При нехватке, некорректном количестве или отсутствии количества у предмета возвращает false.
        /// </summary>
        bool TryConsume(string id, int amount = 1);

        /// <summary>Проверяет возможность списания расходуемого предмета по тем же правилам, что TryConsume.</summary>
        bool CanConsume(string id, int amount);

        /// <summary>
        /// Ищет предмет по идентификатору. Для поиска предмета любого типа укажите <see cref="InventoryItem"/>.
        /// Возвращает false и записывает null в <paramref name="item"/>, если идентификатор пуст,
        /// предмет отсутствует или его тип несовместим с <typeparamref name="TItem"/>.
        /// </summary>
        bool TryGet<TItem>(string id, out TItem item) where TItem : InventoryItem;

        /// <summary>
        /// Возвращает все предметы указанного типа.
        /// </summary>
        IReadOnlyCollection<TItem> GetAll<TItem>() where TItem : InventoryItem;
    }
}
