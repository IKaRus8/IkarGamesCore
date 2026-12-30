namespace Core.Initialization
{
    /// <summary>Зафиксированное изменение прогресса попытки инициализации.</summary>
    public readonly struct InitializationProgressChanged
    {
        /// <summary>Номер попытки инициализации.</summary>
        public long AttemptId { get; }

        /// <summary>Доля выполненных шагов от 0 до 1.</summary>
        public float Progress { get; }

        internal InitializationProgressChanged(long attemptId, float progress)
        {
            AttemptId = attemptId;
            Progress = progress;
        }
    }
}
