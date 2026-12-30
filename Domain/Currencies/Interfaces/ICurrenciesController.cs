namespace Core.Currencies.Interfaces
{
    /// <summary>
    /// Даёт доступ к балансам валют по ID. Ключ <c>save.inventory</c> зарезервирован для инвентаря,
    /// поэтому ID <c>inventory</c> вызывает <see cref="System.ArgumentException"/>.
    /// </summary>
    public interface ICurrenciesController
    {
        /// <summary>
        /// Увеличивает баланс валюты по правилам <see cref="ICurrency.Add"/>.
        /// </summary>
        void AddCurrency(string id, float amount);

        /// <summary>
        /// Уменьшает баланс валюты по правилам <see cref="ICurrency.Remove"/>.
        /// </summary>
        void RemoveCurrency(string id, float amount);

        /// <summary>
        /// Проверяет возможность списания по правилам <see cref="ICurrency.IsEnough"/>.
        /// </summary>
        bool IsEnough(string id, float amount);

        /// <summary>
        /// Возвращает модель валюты для чтения и изменения баланса и подписки на его изменения.
        /// </summary>
        ICurrency GetCurrency(string id);
    }
}
