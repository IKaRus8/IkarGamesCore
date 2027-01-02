namespace Core.Inventory
{
    /// <summary>Результат проверки при попытке записать предмет в инвентарь.</summary>
    public enum InventorySetFailure
    {
        /// <summary>Предмет записан.</summary>
        None,

        /// <summary>Вместо предмета передано значение null.</summary>
        NullItem,

        /// <summary>ID предмета равен null или пустой строке.</summary>
        EmptyId,

        /// <summary>Тип предмета равен null, пустой строке или состоит из пробельных символов.</summary>
        EmptyType,

        /// <summary>ID уже занят предметом другого типа. Типы сравниваются по Ordinal.</summary>
        TypeConflict
    }
}
