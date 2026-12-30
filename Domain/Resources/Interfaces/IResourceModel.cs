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
        /// Числовой идентификатор вида ресурса, заданный приложением.
        /// </summary>
        int Type { get; }

        /// <summary>
        /// Количество ресурса.
        /// </summary>
        float Amount { get; }
    }
}
