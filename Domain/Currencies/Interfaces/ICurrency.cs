namespace Core.Currencies.Interfaces
{
    /// <summary>
    /// Представляет баланс одной валюты.
    /// </summary>
    /// <remarks>
    /// Изменение на целую сумму должно быть точным. Для дробной суммы допустима погрешность
    /// не более 0,001 % от запрошенной суммы.
    /// </remarks>
    public interface ICurrency
    {
        /// <summary>
        /// Идентификатор валюты.
        /// </summary>
        string Id { get; }

        /// <summary>
        /// Текущий баланс и подписка на его изменения.
        /// </summary>
        IReadOnlyValue<float> ValueRx { get; }

        /// <summary>
        /// Пополняет баланс по правилам <see cref="TryAdd"/> без возврата результата.
        /// </summary>
        void Add(float amount);

        /// <summary>
        /// Пополняет баланс и сообщает об успехе. Ноль допустим без изменения баланса.
        /// Отклоняет отрицательную, неконечную сумму, переполнение и недопустимую погрешность.
        /// </summary>
        bool TryAdd(float amount);

        /// <summary>
        /// Уменьшает баланс по правилам <see cref="TrySpend"/>. При перерасходе конечной суммы
        /// списывает весь доступный баланс.
        /// </summary>
        void Remove(float amount);

        /// <summary>
        /// Проверяет, можно ли списать сумму по правилам <see cref="TrySpend"/>.
        /// </summary>
        bool IsEnough(float amount);

        /// <summary>
        /// Списывает сумму с допустимой погрешностью и сообщает об успехе. Ноль допустим без изменения баланса.
        /// Отклоняет отрицательную, неконечную сумму, нехватку средств и недопустимую погрешность.
        /// </summary>
        bool TrySpend(float amount);
    }
}
