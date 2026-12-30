using System;
using Cysharp.Threading.Tasks;

namespace Core.Initialization.Interfaces
{
    /// <summary>
    /// Управляет общей инициализацией проектных сервисов.
    /// </summary>
    public interface IProjectInitializer
    {
        /// <summary>Идентификатор владельца для фильтрации уведомлений о прогрессе.</summary>
        Guid OwnerId { get; }

        /// <summary>Номер текущей попытки, равный нулю до первого запуска.</summary>
        long AttemptId { get; }

        /// <summary>
        /// Текущий прогресс от 0 до 1. Последующие изменения публикуются как
        /// <see cref="InitializationProgressChanged"/> с номером попытки в главном потоке Unity.
        /// </summary>
        float Progress { get; }

        /// <summary>
        /// Выполняет заданные группы инициализации. Шаги запускаются в главном потоке Unity.
        /// После завершения шага инициализатор возвращается в этот поток
        /// для обновления прогресса и журналирования. Ошибка обязательного сервиса прерывает запуск.
        /// </summary>
        UniTask InitializeAsync();
    }
}
