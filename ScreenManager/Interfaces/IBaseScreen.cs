using System;

namespace Core.ScreenManager.Interfaces
{
    /// <summary>
    /// Описывает базовый экран, которым управляет ScreenManager.
    /// </summary>
    public interface IBaseScreen
    {
        /// <summary>
        /// Синхронно сообщает о закрытии экрана до освобождения подписки.
        /// </summary>
        IDisposable SubscribeClose(Action handler);

        /// <summary>
        /// Инициирует закрытие представления и уведомляет подписчиков.
        /// </summary>
        void Close();
    }
}
