using System;
using System.Collections.Generic;
using System.Threading;
using Core.ResourceLoader.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Core.ResourceLoader
{
    public class ResourcesLoadService : IResourceLoadService, IDisposable
    {
        private readonly Dictionary<ILifetime, List<AsyncOperationHandle>> _handles = new();
        private bool _isDisposed;

        public async UniTask<T> LoadAsync<T>(AssetReference assetReference, ILifetime lifetime)
        {
            var token = GetActiveToken(lifetime);
            return await Load(lifetime, Addressables.LoadAssetAsync<T>(assetReference), token);
        }

        public async UniTask<T> LoadAsync<T>(string key, ILifetime lifetime)
        {
            var token = GetActiveToken(lifetime);
            return await Load(lifetime, Addressables.LoadAssetAsync<T>(key), token);
        }

        public async UniTask<T> LoadWithComponentAsync<T>(AssetReference assetReference, ILifetime lifetime)
            where T : Component
        {
            var go = await LoadAsync<GameObject>(assetReference, lifetime);

            if (!go.TryGetComponent<T>(out var component))
            {
                throw new NullReferenceException($"Can't get {typeof(T).Name} from {go.name}");
            }

            return component;
        }

        public async UniTask<T> LoadWithComponentAsync<T>(string key, ILifetime lifetime) where T : Component
        {
            var go = await LoadAsync<GameObject>(key, lifetime);

            if (!go.TryGetComponent<T>(out var component))
            {
                throw new NullReferenceException($"Can't get {typeof(T).Name} from {go.name}");
            }

            return component;
        }

        public async UniTask<T> LoadAndReleaseAsync<T>(string key)
        {
            EnsureCanLoad(nameof(LoadAndReleaseAsync));

            var handle = Addressables.LoadAssetAsync<T>(key);

            try
            {
                return await handle.ToUniTask();
            }
            finally
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
        }

        public async UniTask<T> LoadAndReleaseAsync<T>(AssetReference assetReference)
        {
            EnsureCanLoad(nameof(LoadAndReleaseAsync));

            var handle = Addressables.LoadAssetAsync<T>(assetReference);

            try
            {
                return await handle.ToUniTask();
            }
            finally
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
        }

        private async UniTask<T> Load<T>(ILifetime lifetime, AsyncOperationHandle<T> handle, CancellationToken token)
        {
            StoreHandle(lifetime, handle);

            // Освобождением владеет реестр по lifetime, а не ожидание.
            var result = await handle.ToUniTask(cancellationToken: token, cancelImmediately: true);
            token.ThrowIfCancellationRequested();
            return result;
        }

        private void StoreHandle<T>(ILifetime lifetime, AsyncOperationHandle<T> handle)
        {
            if (_handles.TryGetValue(lifetime, out var handles))
            {
                handles.Add(handle);
                return;
            }

            _handles.Add(lifetime, new List<AsyncOperationHandle> { handle });
            RemoveHandlesOnLifetimeEnd(lifetime).Forget();
        }

        private async UniTaskVoid RemoveHandlesOnLifetimeEnd(ILifetime lifetime)
        {
            await lifetime.WaitForEnd();

            RemoveHandlesForLifetime(lifetime);
        }

        private void RemoveHandlesForLifetime(ILifetime lifetime)
        {
            if (!_handles.TryGetValue(lifetime, out var handles))
            {
                return;
            }

            _handles.Remove(lifetime);

            foreach (var handle in handles)
            {
                if (handle.IsValid())
                {
                    Addressables.Release(handle);
                }
            }
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            foreach (var lifetime in new List<ILifetime>(_handles.Keys))
            {
                RemoveHandlesForLifetime(lifetime);
            }
        }

        private CancellationToken GetActiveToken(ILifetime lifetime)
        {
            EnsureCanLoad(nameof(LoadAsync));

            if (lifetime == null)
            {
                throw new ArgumentNullException(nameof(lifetime));
            }

            if (!lifetime.IsOngoing)
            {
                throw new OperationCanceledException(new CancellationToken(canceled: true));
            }

            var token = lifetime.CancellationToken;
            token.ThrowIfCancellationRequested();
            return token;
        }

        private void EnsureCanLoad(string operation)
        {
            if (!_isDisposed)
            {
                return;
            }

            CustomLogger.LogError($"ResourcesLoadService.{operation} ignored: service is disposed.", this);
            throw new ObjectDisposedException(nameof(ResourcesLoadService));
        }
    }
}
