using Cysharp.Threading.Tasks;

namespace Core.Initialization.Interfaces
{
    /// <summary>
    /// Управляет общей инициализацией проектных сервисов.
    /// </summary>
    public interface IProjectInitializer
    {
        /// <summary>Номер текущей попытки, равный нулю до первого запуска.</summary>
        long AttemptId { get; }

        /// <summary>
        /// Доля завершённых шагов от 0 до 1. Успех определяет результат <see cref="InitializeAsync"/>.
        /// Изменения публикуются как <see cref="InitializationProgressChanged"/> с номером попытки
        /// в главном потоке Unity.
        /// </summary>
        float Progress { get; }

        /// <summary>
        /// Выполняет заданные группы инициализации. Шаги запускаются в главном потоке Unity.
        /// После завершения шага инициализатор возвращается в этот поток
        /// для обновления прогресса и журналирования. Необязательные ошибки записываются в журнал.
        /// Первую полученную ошибку обязательного шага метод передаёт вызывающему коду
        /// после завершения всех шагов текущей группы. Последующие группы при этом пропускаются.
        /// </summary>
        /// <exception cref="System.InvalidOperationException">
        /// При входе в операцию на главном потоке Unity уже выполняется попытка инициализации.
        /// </exception>
        UniTask InitializeAsync();
    }
}
