using System;
using System.Threading;
using Core.Events.Interfaces;
using Core.ResourceLoader.Interfaces;

namespace Core.Events
{
    /// <summary>Связывает подписки на шину с временем жизни Unity-владельца.</summary>
    public static class EventBusExtensions
    {
        /// <summary>
        /// Подписывает на будущие сообщения и завершает подписку вместе
        /// с временем жизни или при освобождении возвращённого объекта.
        /// </summary>
        /// <exception cref="ArgumentNullException">Шина, обработчик или время жизни не заданы.</exception>
        /// <exception cref="OperationCanceledException">Время жизни уже завершено.</exception>
        /// <exception cref="ObjectDisposedException">Шина уже освобождена.</exception>
        public static IDisposable Subscribe<TEvent>(this IEventBus eventBus, Action<TEvent> handler, ILifetime lifetime)
        {
            if (eventBus == null)
            {
                throw new ArgumentNullException(nameof(eventBus));
            }

            if (lifetime == null)
            {
                throw new ArgumentNullException(nameof(lifetime));
            }

            var cancellationToken = lifetime.IsOngoing
                ? lifetime.CancellationToken
                : new CancellationToken(canceled: true);
            return eventBus.Subscribe(handler, cancellationToken);
        }
    }
}
