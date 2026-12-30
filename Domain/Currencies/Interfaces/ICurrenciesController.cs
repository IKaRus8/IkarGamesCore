namespace Core.Currencies.Interfaces
{
    /// <summary>
    /// Дает доступ к балансам валют по id.
    /// </summary>
    public interface ICurrenciesController
    {
        /// <summary>
        /// Увеличивает баланс валюты.
        /// </summary>
        void AddCurrency(string id, float amount);

        /// <summary>
        /// Уменьшает баланс валюты, не опуская его ниже нуля.
        /// </summary>
        void RemoveCurrency(string id, float amount);

        /// <summary>
        /// Проверяет, хватает ли валюты.
        /// </summary>
        bool IsEnough(string id, float amount);

        /// <summary>
        /// Возвращает модель валюты для чтения и подписки на баланс.
        /// </summary>
        ICurrency GetCurrency(string id);
    }
}
