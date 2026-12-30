using System;
using System.Collections.Generic;
using System.Threading;
using Core.Pools.Interfaces;
using Core.ResourceLoader.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Zenject;

namespace Core.Pools
{
    public sealed class PoolController<T> : IPoolController<T>, IDisposable where T : Component
    {
        private readonly IInstantiator _instantiator;
        private readonly IResourceLoadService _resourceLoadService;
        private readonly AssetReference _prefabRef;
        private readonly Stack<T> _inactive = new();
        private readonly UniTaskCompletionSource _ready = new();

        private CancellationTokenSource _ownerCancellation;
        private CancellationToken _ownerToken;
        private Transform _parent;
        private GameObject _prefab;

        public PoolController(
            IInstantiator instantiator,
            IResourceLoadService resourceLoadService,
            AssetReference prefabRef)
        {
            _instantiator = instantiator;
            _resourceLoadService = resourceLoadService;
            _prefabRef = prefabRef;
        }

        public void Init(int count, Transform parent, ILifetime lifetime)
        {
            _parent = parent;
            _ownerCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                lifetime.CancellationToken, parent.GetCancellationTokenOnDestroy());
            _ownerToken = _ownerCancellation.Token;
            PrepareAsync(count, lifetime).Forget();
        }

        public async UniTask<T> SpawnAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            await _ready.Task.AttachExternalCancellation(token);
            token.ThrowIfCancellationRequested();
            _ownerToken.ThrowIfCancellationRequested();

            while (_inactive.TryPop(out var item))
            {
                if (item)
                {
                    item.gameObject.SetActive(true);
                    return item;
                }
            }

            return CreateInstance();
        }

        public void Despawn(T item)
        {
            if (!item)
            {
                return;
            }

            item.gameObject.SetActive(false);
            if (!_ownerToken.IsCancellationRequested)
            {
                _inactive.Push(item);
            }
        }

        public void Dispose()
        {
            _ownerCancellation?.Cancel();
            _ownerCancellation?.Dispose();
            _ready.TrySetCanceled(_ownerToken);
            _inactive.Clear();
        }

        private async UniTask PrepareAsync(int count, ILifetime lifetime)
        {
            try
            {
                _ownerToken.ThrowIfCancellationRequested();
                _prefab = await _resourceLoadService.LoadAsync<GameObject>(_prefabRef, lifetime)
                    .AttachExternalCancellation(_ownerToken);
                _ownerToken.ThrowIfCancellationRequested();

                for (var i = 0; i < count; i++)
                {
                    Despawn(CreateInstance());
                    await UniTask.Yield(PlayerLoopTiming.Update, _ownerToken);
                }

                _ownerToken.ThrowIfCancellationRequested();
                _ready.TrySetResult();
            }
            catch (OperationCanceledException) when (_ownerToken.IsCancellationRequested)
            {
                _ready.TrySetCanceled(_ownerToken);
            }
            catch (Exception exception)
            {
                _ready.TrySetException(exception);
                CustomLogger.LogException(exception);
            }
        }

        private T CreateInstance() => _instantiator.InstantiatePrefabForComponent<T>(_prefab, _parent);
    }
}
