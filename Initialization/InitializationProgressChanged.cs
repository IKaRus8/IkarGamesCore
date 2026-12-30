using System;

namespace Core.Initialization
{
    /// <summary>Зафиксированное изменение прогресса попытки инициализации.</summary>
    public readonly struct InitializationProgressChanged
    {
        /// <summary>Идентификатор экземпляра инициализатора.</summary>
        public Guid OwnerId { get; }

        /// <summary>Номер попытки инициализации у этого владельца.</summary>
        public long AttemptId { get; }

        /// <summary>Доля выполненных шагов от 0 до 1.</summary>
        public float Progress { get; }

        internal InitializationProgressChanged(Guid ownerId, long attemptId, float progress)
        {
            OwnerId = ownerId;
            AttemptId = attemptId;
            Progress = progress;
        }
    }
}
