using System;
using Cysharp.Threading.Tasks;

namespace Core.Initialization.Interfaces
{
    /// <summary>
    /// Управляет общей инициализацией проектных сервисов.
    /// </summary>
    public interface IProjectInitializer
    {
        /// <summary>
        /// Сообщает прогресс выполнения инициализации.
        /// </summary>
        IObservable<float> OnProgress { get; }

        /// <summary>
        /// Выполняет заданные группы инициализации. Ошибка обязательного сервиса прерывает запуск.
        /// </summary>
        UniTask InitializeAsync();
    }
}
