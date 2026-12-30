using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.ResourceLoader.Interfaces
{
    /// <summary>
    /// Описывает время жизни владельца ресурсов или подписок.
    /// </summary>
    public interface ILifetime : IDisposable
    {
        /// <summary>
        /// Показывает, что время жизни еще активно.
        /// </summary>
        bool IsOngoing { get; }

        /// <summary>
        /// Токен отмены, связанный с завершением времени жизни.
        /// </summary>
        CancellationToken CancellationToken { get; }

        /// <summary>
        /// Ожидает завершения времени жизни.
        /// </summary>
        UniTask WaitForEnd();
    }
}
