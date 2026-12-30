using System;
using System.Threading;

namespace Core.Events.Interfaces
{
    /// <summary>
    /// Доставляет типизированные уведомления в потоке вызова. Публикация,
    /// создание подписок и освобождение шины выполняются в одном потоке.
    /// </summary>
    public interface IEventBus
    {
        /// <summary>
        /// Подписывает на будущие сообщения точного типа. Подписка завершается
        /// при отмене токена или при освобождении возвращённого объекта.
        /// </summary>
        /// <exception cref="ArgumentNullException">Обработчик не задан.</exception>
        /// <exception cref="OperationCanceledException">Токен уже отменён.</exception>
        /// <exception cref="ObjectDisposedException">Шина уже освобождена.</exception>
        IDisposable Subscribe<TEvent>(Action<TEvent> handler, CancellationToken cancellationToken = default);

        /// <summary>
        /// Синхронно доставляет сообщение активным подписчикам точного типа
        /// в порядке регистрации. Вложенная публикация сразу получает свой снимок подписок.
        /// Исключение обработчика журналируется, доставка продолжается.
        /// </summary>
        /// <exception cref="ObjectDisposedException">Шина уже освобождена.</exception>
        void Publish<TEvent>(TEvent message);
    }
}
