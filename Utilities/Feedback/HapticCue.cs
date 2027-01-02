namespace Core.Utilities.Feedback
{
    /// <summary>Тактильный сигнал, который приложение может воспроизвести на устройстве.</summary>
    public enum HapticCue
    {
        /// <summary>Короткий отклик на выбор или нажатие.</summary>
        Selection = 0,

        /// <summary>Ощущение удара.</summary>
        Impact = 1,

        /// <summary>Подтверждение успешного действия.</summary>
        Success = 2,

        /// <summary>Отклик на отказ или ошибку.</summary>
        Error = 3
    }
}
