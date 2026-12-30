namespace Core.Resources.Interfaces
{
    /// <summary>
    /// Описывает универсальный ресурс для наград, покупок и инвентаря.
    /// </summary>
    public interface IResourceModel
    {
        /// <summary>
        /// Идентификатор конкретного ресурса.
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Строковый идентификатор вида ресурса, заданный приложением. Сравнивается по Ordinal.
        /// </summary>
        string Type { get; }

        /// <summary>
        /// Количество ресурса.
        /// </summary>
        float Amount { get; }
    }
}
