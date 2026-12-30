using System.Threading;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Core.Pools.Interfaces
{
    public interface IPoolController<T> where T : Component
    {
        /// <summary>Запускает загрузку и прогрев пула для одного владельца.</summary>
        void Init(int count, Transform parent, ILifetime lifetime);

        /// <summary>Ждёт готовности пула и выдаёт экземпляр, пока живы запрос и владелец.</summary>
        UniTask<T> SpawnAsync(CancellationToken token);

        /// <summary>Возвращает ранее выданный экземпляр.</summary>
        void Despawn(T item);
    }
}
