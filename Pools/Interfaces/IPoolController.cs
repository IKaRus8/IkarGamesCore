using System;
using System.Threading;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Core.Pools.Interfaces
{
    /// <summary>
    /// Одноразовый пул. Завершение владельца, уничтожение родителя или Dispose закрывают пул,
    /// уничтожают его экземпляры и освобождают префаб после их уничтожения.
    /// Явный Dispose вызывается на главном потоке Unity.
    /// </summary>
    public interface IPoolController<T> : IDisposable where T : Component
    {
        /// <summary>Один раз запускает загрузку и прогрев пула на главном потоке Unity.</summary>
        void Init(int count, Transform parent, ILifetime lifetime);

        /// <summary>Ждёт готовности пула и выдаёт экземпляр, пока живы запрос и пул.</summary>
        UniTask<T> SpawnAsync(CancellationToken token);

        /// <summary>Возвращает на главном потоке Unity экземпляр, выданный этим пулом.</summary>
        void Despawn(T item);
    }
}
