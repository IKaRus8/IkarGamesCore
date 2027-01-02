using System;
using System.Threading;
using Core.Events.Interfaces;

namespace Core.Analytics
{
    /// <summary>Подключает получателей аналитики к типизированным событиям приложения.</summary>
    public static class AnalyticsSubscription
    {
        /// <summary>Регистрирует отдельную подписку получателя на события указанного типа.</summary>
        /// <typeparam name="TEvent">Точный тип публикуемого сообщения.</typeparam>
        /// <param name="events">Шина событий приложения.</param>
        /// <param name="map">Выбирает поля события. Возвращает null для пропуска сообщения.</param>
        /// <param name="receiver">Получатель подготовленных событий.</param>
        /// <param name="cancellationToken">Токен завершения подписки.</param>
        /// <returns>Подписка, которую можно освободить досрочно.</returns>
        /// <exception cref="ArgumentNullException">Не задана шина, преобразование или получатель.</exception>
        /// <exception cref="OperationCanceledException">Токен уже отменён.</exception>
        /// <exception cref="ObjectDisposedException">Шина уже освобождена.</exception>
        public static IDisposable Subscribe<TEvent>(
            IEventBus events,
            Func<TEvent, AnalyticsEvent> map,
            IAnalyticsReceiver receiver,
            CancellationToken cancellationToken = default)
        {
            if (events == null)
                throw new ArgumentNullException(nameof(events));

            if (map == null)
                throw new ArgumentNullException(nameof(map));

            if (receiver == null)
                throw new ArgumentNullException(nameof(receiver));

            return events.Subscribe<TEvent>(message =>
            {
                var data = map(message);
                if (data != null)
                    receiver.Receive(data);
            }, cancellationToken);
        }
    }
}
