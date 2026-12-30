using Core.Saves.Interfaces;

namespace Core.Currencies.Interfaces
{
    /// <summary>
    /// Даёт доступ к балансам валют по ID. Ключ <c>save.inventory</c> зарезервирован для инвентаря,
    /// поэтому ID <c>inventory</c> вызывает <see cref="System.ArgumentException"/>.
    /// </summary>
    public interface ICurrenciesController : ISaveParticipant
    {
        /// <summary>
        /// Пополняет баланс валюты по ID и возвращает результат <see cref="ICurrency.TryAdd"/>.
        /// </summary>
        bool TryAddCurrency(string id, float amount);

        /// <summary>
        /// Уменьшает баланс валюты, не опуская его ниже нуля.
        /// </summary>
        void RemoveCurrency(string id, float amount);

        /// <summary>
        /// Проверяет, хватает ли валюты.
        /// </summary>
        bool IsEnough(string id, float amount);

        /// <summary>
        /// Возвращает кошелёк для чтения и изменения баланса валюты. Повторный запрос той же валюты
        /// через этот контроллер возвращает тот же кошелёк. Для отбора уведомлений используйте
        /// <see cref="CurrencyBalanceChanged.CurrencyId"/>.
        /// </summary>
        ICurrency GetCurrency(string id);

        /// <summary>
        /// Готовит списание с кошелька в активной операции его сохранения. Возвращает false
        /// при недостатке средств, некорректном количестве или повторном списании с этого кошелька.
        /// События о балансах публикуются после принятия записей хранилища и обновления всех кошельков.
        /// </summary>
        bool TrySpend(string id, float amount, ISaveTransaction transaction);
    }
}
