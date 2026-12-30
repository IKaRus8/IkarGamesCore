using System;

namespace Core.Currencies.Interfaces
{
    /// <summary>Предоставляет текущее значение и синхронно сообщает его при подписке и изменениях.</summary>
    public interface IReadOnlyValue<out T> : IObservable<T>
    {
        /// <summary>Текущее значение.</summary>
        T Value { get; }
    }
}
