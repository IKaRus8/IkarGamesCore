using Cysharp.Threading.Tasks;

namespace Core.Initialization.Interfaces
{
    /// <summary>
    /// Описывает сервис с асинхронной инициализацией.
    /// </summary>
    public interface IInitializableAsync
    {
        /// <summary>
        /// Выполняет подготовку сервиса перед основным flow проекта.
        /// </summary>
        UniTask InitializeAsync();
    }
}
