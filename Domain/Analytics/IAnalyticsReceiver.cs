namespace Core.Analytics
{
    /// <summary>Получатель подготовленных событий аналитики.</summary>
    public interface IAnalyticsReceiver
    {
        /// <summary>Получает событие в потоке публикации через шину.</summary>
        void Receive(AnalyticsEvent data);
    }
}
