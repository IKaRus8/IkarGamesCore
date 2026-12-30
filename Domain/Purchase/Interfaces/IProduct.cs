using Core.Resources.Interfaces;

namespace Core.Purchase.Interfaces
{
    /// <summary>
    /// Описывает покупаемый продукт, его стоимость и награды.
    /// </summary>
    public interface IProduct
    {
        /// <summary>
        /// Возвращает идентификатор продукта.
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Возвращает награды, которые выдаются после покупки.
        /// </summary>
        IResourceModel[] Rewards { get; }

        /// <summary>
        /// Возвращает модель стоимости продукта.
        /// </summary>
        IPrice Price { get; }
    }
}
