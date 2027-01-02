using System;
using System.Collections.Generic;
using System.Threading;
using Core.Pools.Interfaces;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Pools
{
    public sealed class PoolController<T> : IPoolController<T> where T : Component
    {
        private static readonly CancellationToken ClosedToken = new(canceled: true);

        private readonly IInstantiator _instantiator;
        private readonly IResourceLoadService _resourceLoadService;
        private readonly AssetReference _prefabRef;
        private readonly Lifetime _prefabLifetime = new();
        private readonly List<GameObject> _instances = new();
        private readonly Stack<(T Item, GameObject Root)> _inactive = new();
        private readonly Dictionary<T, GameObject> _spawned = new();
        private readonly UniTaskCompletionSource _ready = new();

        private CancellationTokenSource _ownerCancellation;
        private CancellationToken _ownerToken;
        private CancellationTokenRegistration _onOwnerEnded;
        private Transform _parent;
        private GameObject _prefab;
        private GameObject _creationRoot;
        private bool _initialized;
        private bool _closed;
        private int _creating;

        public PoolController(
            IInstantiator instantiator,
            IResourceLoadService resourceLoadService,
            AssetReference prefabRef)
        {
            _instantiator = instantiator;
            _resourceLoadService = resourceLoadService;
            _prefabRef = prefabRef;
        }

        /// <inheritdoc/>
        public void Init(int count, Transform parent, ILifetime lifetime)
        {
            if (_closed)
            {
                throw new ObjectDisposedException(nameof(PoolController<T>));
            }

            if (_initialized)
            {
                throw new InvalidOperationException("The pool has already been initialized.");
            }

            _initialized = true;
            if (!parent || !lifetime.IsOngoing)
            {
                Dispose();
                return;
            }

            _parent = parent;
            _ownerCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                lifetime.CancellationToken, parent.GetCancellationTokenOnDestroy());
            _ownerToken = _ownerCancellation.Token;
            _onOwnerEnded = _ownerToken.Register(Dispose);
            if (!_ownerToken.IsCancellationRequested)
            {
                PrepareAsync(count).Forget();
            }
        }

        /// <inheritdoc/>
        public async UniTask<T> SpawnAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            await _ready.Task.AttachExternalCancellation(token);
            await UniTask.SwitchToMainThread(token);
            ThrowIfClosed();

            var (item, root) = TakeInstance();
            ThrowIfClosed();
            if (token.IsCancellationRequested)
            {
                Recycle(item, root);
                token.ThrowIfCancellationRequested();
            }

            _spawned.Add(item, root);
            return item;
        }

        /// <inheritdoc/>
        public void Despawn(T item)
        {
            if (_closed || _ownerToken.IsCancellationRequested || !item ||
                !_spawned.Remove(item, out var root) || !root)
            {
                return;
            }

            Recycle(item, root);
        }

        /// <inheritdoc/>
        public void Dispose() => CloseAsync().Forget();

        private async UniTask PrepareAsync(int count)
        {
            var token = _prefabLifetime.CancellationToken;
            try
            {
                var prefab = await _resourceLoadService.LoadAsync<GameObject>(_prefabRef, _prefabLifetime)
                    .AttachExternalCancellation(token);
                await UniTask.SwitchToMainThread();
                ThrowIfClosed();

                if (prefab.GetComponentsInChildren<T>(includeInactive: true).Length != 1)
                {
                    throw new InvalidOperationException($"Pool prefab {prefab.name} must contain exactly one {typeof(T).Name}.");
                }

                _prefab = prefab;
                for (var i = 0; i < count; i++)
                {
                    var (item, root) = CreateInstance();
                    ThrowIfClosed();
                    Recycle(item, root);
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                    ThrowIfClosed();
                }

                _ready.TrySetResult();
            }
            catch (Exception exception)
            {
                await UniTask.SwitchToMainThread();
                if (!_closed && !_ownerToken.IsCancellationRequested)
                {
                    await CloseAsync(exception);
                }
            }
        }

        private (T Item, GameObject Root) TakeInstance()
        {
            while (_inactive.TryPop(out var instance))
            {
                if (instance.Item && instance.Root)
                {
                    instance.Root.SetActive(true);
                    return instance;
                }
            }

            try
            {
                return CreateInstance();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private (T Item, GameObject Root) CreateInstance()
        {
            _creating++;
            try
            {
                if (!_creationRoot)
                {
                    _creationRoot = new GameObject("Pool creation");
                    _creationRoot.SetActive(false);
                    _instances.Add(_creationRoot);
                }

                // Zenject может оставить под переданным родителем клон, если инъекция завершится ошибкой.
                _creationRoot.transform.SetParent(_parent, false);
                ThrowIfClosed();
                var root = _instantiator.InstantiatePrefab(_prefab, _creationRoot.transform);
                ThrowIfClosed();
                _instances.Add(root);
                var item = root.GetComponentInChildren<T>(includeInactive: true);
                root.transform.SetParent(_parent, false);
                return (item, root);
            }
            finally
            {
                _creating--;
                if (_creating == 0)
                {
                    if (_closed)
                    {
                        DestroyInstancesAsync().Forget();
                    }
                    else if (_creationRoot)
                    {
                        _creationRoot.transform.SetParent(null, false);
                    }
                }
            }
        }

        private void Recycle(T item, GameObject root)
        {
            root.SetActive(false);
            if (!_closed)
            {
                _inactive.Push((item, root));
            }
        }

        private void ThrowIfClosed()
        {
            _ownerToken.ThrowIfCancellationRequested();
            if (_closed)
            {
                throw new OperationCanceledException(ClosedToken);
            }
        }

        private async UniTask CloseAsync(Exception preparationError = null)
        {
            await UniTask.SwitchToMainThread();
            if (_closed)
            {
                return;
            }

            _closed = true;
            _onOwnerEnded.Dispose();
            _ownerCancellation?.Dispose();
            _parent = null;
            _prefab = null;
            _inactive.Clear();
            _spawned.Clear();

            if (preparationError == null)
            {
                _ready.TrySetCanceled(ClosedToken);
            }
            else
            {
                _ready.TrySetException(preparationError);
                CustomLogger.LogException(preparationError);
            }

            // Awake и OnEnable могут закрыть пул до возврата корня из InstantiatePrefab.
            if (_creating == 0)
            {
                await DestroyInstancesAsync();
            }
        }

        private async UniTask DestroyInstancesAsync()
        {
            var isPlaying = Application.isPlaying;
            foreach (var instance in _instances)
            {
                if (!instance)
                {
                    continue;
                }

                if (isPlaying)
                {
                    instance.SetActive(false);
                    Object.Destroy(instance);
                }
                else
                {
                    Object.DestroyImmediate(instance);
                }
            }

            if (isPlaying && _instances.Exists(instance => instance))
            {
                await UniTask.WaitUntil(() => !_instances.Exists(instance => instance));
            }

            _instances.Clear();
            _creationRoot = null;
            _prefabLifetime.Dispose();
        }
    }
}
