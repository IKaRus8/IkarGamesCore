namespace Core.Currencies.Interfaces
{
    /// <summary>
    /// Представляет баланс одной валюты.
    /// </summary>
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
        /// Увеличивает баланс.
        /// </summary>
        void Add(float amount);

        /// <summary>
        /// Уменьшает баланс, не опуская его ниже нуля.
        /// </summary>
        void Remove(float amount);

        /// <summary>
        /// Проверяет, хватает ли баланса.
        /// </summary>
        bool IsEnough(float amount);
    }
}
