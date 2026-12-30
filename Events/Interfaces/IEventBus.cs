using System;
using Core.ResourceLoader.Interfaces;

namespace Core.Events.Interfaces
{
    /// <summary>
    /// Доставляет типизированные уведомления в главном потоке.
    /// </summary>
    public interface IEventBus
    {
        /// <summary>
        /// Подписывает на будущие события точного типа. Подписка завершится вместе
        /// с временем жизни владельца или при досрочном освобождении возвращённого объекта.
        /// </summary>
        IDisposable Subscribe<TEvent>(Action<TEvent> handler, ILifetime lifetime);

        /// <summary>
        /// Синхронно доставляет событие активным подписчикам в порядке подписки.
        /// Исключение обработчика прерывает текущую доставку и передаётся вызывающему коду.
        /// </summary>
        void Publish<TEvent>(TEvent message);
    }
}
