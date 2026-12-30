namespace Core.Rewards
{
    /// <summary>Результат проверки ресурса до начисления.</summary>
    public enum RewardAvailability
    {
        /// <summary>Неизвестный ресурс или недопустимое количество.</summary>
        Invalid,
        Available,
        /// <summary>Постоянный предмет уже получен или назначен.</summary>
        Duplicate
    }
}
