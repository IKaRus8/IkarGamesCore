using System;
using System.Collections.Generic;
using System.Threading;
using Core.Events.Interfaces;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Core.ScreenManager.Interfaces;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.ScreenManager
{
    /// <summary>Управляет загрузкой, историей и доступностью экранов в главном потоке Unity.</summary>
    public sealed class ScreenManager : IScreenManager, IPopupBackdropState, IDisposable
    {
        private readonly IResourceLoadService _resources;
        private readonly IEventBus _events;
        private readonly List<ScreenEntry> _history = new();
        private readonly Dictionary<string, Lifetime> _pending = new();
        private readonly HashSet<string> _closing = new();
        private readonly LinkedList<IQueuedScreen> _queue = new();
        private readonly ScreenInput _input;

        private ScreensContainer _container;
        private IInstantiator _instantiator;
        private int _generation;
        private int _layerRevision;
        private bool _queueScheduled;
        private bool _resetting;
        private bool _disposed;

        bool IPopupBackdropState.IsActive => _input.IsBehindPopup;

        /// <summary>Использует общие сервисы загрузки префабов и доставки событий.</summary>
        public ScreenManager(IResourceLoadService resources, IEventBus eventBus)
        {
            _resources = resources;
            _events = eventBus;
            _input = new ScreenInput(Refresh);
        }

        /// <inheritdoc />
        public async UniTask<T> ShowAsync<T>(
            ScreenDefinition<T> definition,
            CancellationToken token = default,
            IInstantiator instantiator = null) where T : IBaseScreen
        {
            token.ThrowIfCancellationRequested();
            if (!CanRequest(definition.Id))
            {
                return default;
            }

            EnsureContainer();
            var generation = _generation;
            var parent = _container.ActiveScreenContainer;
            var factory = instantiator ?? _instantiator;
            var lifetime = new Lifetime();
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.CancellationToken);
            _pending.Add(definition.Id, lifetime);

            GameObject instance = null;
            ScreenEntry entry = null;
            var added = false;
            try
            {
                var prefab = await _resources.LoadAsync<GameObject>(definition.Address, lifetime)
                    .AttachExternalCancellation(cancellation.Token);
                await UniTask.SwitchToMainThread();
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                ValidatePrefab(prefab, definition);
                instance = factory.InstantiatePrefab(prefab, parent);
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                var view = instance.GetComponent<T>();
                entry = new ScreenEntry(definition.Id, definition.Kind, view, instance, lifetime);
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                var popups = entry.Kind == ScreenKind.Window ? DetachPopups() : Array.Empty<ScreenEntry>();
                _history.Add(entry);
                _pending.Remove(definition.Id);
                added = true;
                FinishClosing(popups);
                return _history.Contains(entry) ? view : default;
            }
            catch (OperationCanceledException)
            {
                await UniTask.SwitchToMainThread();
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                throw;
            }
            finally
            {
                await UniTask.SwitchToMainThread();
                if (!added)
                {
                    // Резерв ID действует и во время отключения не открывшегося объекта.
                    if (entry != null)
                    {
                        entry.Close();
                    }
                    else
                    {
                        DestroyUnopened(instance, lifetime);
                    }

                    if (_pending.TryGetValue(definition.Id, out var pending) && ReferenceEquals(pending, lifetime))
                    {
                        _pending.Remove(definition.Id);
                    }
                }

                ScheduleQueue();
            }
        }

        /// <inheritdoc />
        public async UniTask<T> EnqueueAsync<T>(ScreenDefinition<T> definition, CancellationToken token = default)
            where T : IBaseScreen
        {
            token.ThrowIfCancellationRequested();
            if (!CanRequest(definition.Id))
            {
                return default;
            }

            EnsureContainer();
            var request = new QueuedScreen<T>(definition, token);
            var node = _queue.AddLast(request);
            ScheduleQueue();
            try
            {
                return await request.Result.AttachExternalCancellation(token);
            }
            catch (OperationCanceledException)
            {
                await UniTask.SwitchToMainThread();
                node.List?.Remove(node);
                throw;
            }
        }

        /// <inheritdoc />
        public bool Close(IBaseScreen view)
        {
            if (_resetting || view is null)
            {
                return false;
            }

            return CloseAt(_history.FindIndex(entry => ReferenceEquals(entry.Screen, view)));
        }

        /// <inheritdoc />
        public bool Back() => CloseAt(_history.Count - 1);

        /// <inheritdoc />
        public void CloseAll()
        {
            if (_resetting)
            {
                return;
            }

            _resetting = true;
            ScreenEntry[] entries;
            var pending = new List<Lifetime>(_pending.Values);
            var queue = new List<IQueuedScreen>(_queue);
            try
            {
                ++_generation;
                _queueScheduled = false;
                _queue.Clear();
                _pending.Clear();
                entries = DetachEntries(0, _history.Count);
                CloseEntries(entries);

                foreach (var lifetime in pending)
                {
                    EndLifetime(lifetime);
                }

                Refresh();
            }
            finally
            {
                _resetting = false;
            }

            foreach (var request in queue)
            {
                request.Skip();
            }

            PublishClosed(entries);
            ScheduleQueue();
        }

        /// <inheritdoc />
        public IReadOnlyList<ScreenSnapshot> GetSnapshot()
        {
            var firstVisible = FirstVisibleIndex();
            var snapshot = new ScreenSnapshot[_history.Count];
            for (var i = 0; i < snapshot.Length; i++)
            {
                var entry = _history[i];
                snapshot[i] = new ScreenSnapshot(entry.Id, entry.Kind, i >= firstVisible,
                    !_input.IsBlocked && i == snapshot.Length - 1);
            }

            return Array.AsReadOnly(snapshot);
        }

        /// <inheritdoc />
        public IDisposable AcquireInputBlock()
        {
            ThrowIfDisposed();
            EnsureContainer();
            return _input.Acquire();
        }

        /// <inheritdoc />
        public IDisposable RegisterSceneInputRoot(VisualElement root)
        {
            ThrowIfDisposed();
            return _input.RegisterRoot(root ?? throw new ArgumentNullException(nameof(root)));
        }

        /// <summary>Закрывает историю, освобождает панели и восстанавливает ввод сцены.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                SetContainer(null, null);
            }
            finally
            {
                _input.Dispose();
            }
        }

        internal void RegisterContainer(ScreensContainer container, IInstantiator instantiator)
        {
            if (!_disposed && !ReferenceEquals(container, _container))
            {
                container.CreateLayers();
                SetContainer(container, instantiator);
            }
        }

        internal void UnregisterContainer(ScreensContainer container)
        {
            if (ReferenceEquals(container, _container))
            {
                SetContainer(null, null);
            }
        }

        private void SetContainer(ScreensContainer container, IInstantiator instantiator)
        {
            var previous = _container;
            _container = container;
            _instantiator = instantiator;
            previous?.ReleaseLayers();
            CloseAll();
        }

        private bool CanRequest(string id)
        {
            if (_disposed || _resetting || _pending.ContainsKey(id) || _closing.Contains(id) ||
                _history.Exists(entry => entry.Id == id))
            {
                return false;
            }

            foreach (var request in _queue)
            {
                if (request.Id == id && !request.IsCanceled)
                {
                    return false;
                }
            }

            return true;
        }

        private void EnsureContainer()
        {
            if (!_container)
            {
                throw new InvalidOperationException("Screen container has not been registered.");
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ScreenManager));
            }
        }

        /// <summary>Проверяет наличие компонента экрана на корне префаба и UIDocument в его иерархии.</summary>
        /// <exception cref="ArgumentNullException">Описание экрана не задано.</exception>
        /// <exception cref="InvalidOperationException">У префаба нет требуемого компонента или UIDocument.</exception>
        public static void ValidatePrefab<T>(GameObject prefab, ScreenDefinition<T> definition) where T : IBaseScreen
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            if (!prefab || prefab.GetComponent<T>() is not Component view || !view)
            {
                throw new InvalidOperationException($"Screen {definition.Id} requires {typeof(T).Name} on its root.");
            }

            if (!prefab.GetComponentInChildren<UIDocument>(includeInactive: true))
            {
                throw new InvalidOperationException($"Screen {definition.Id} requires a UIDocument.");
            }
        }

        private static void DestroyUnopened(GameObject instance, Lifetime lifetime)
        {
            try
            {
                if (instance)
                {
                    try
                    {
                        instance.SetActive(false);
                    }
                    finally
                    {
                        Object.Destroy(instance);
                    }
                }
            }
            finally
            {
                EndLifetime(lifetime);
            }
        }

        private static void EndLifetime(Lifetime lifetime)
        {
            try
            {
                lifetime.Dispose();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private bool CloseAt(int index)
        {
            if (_resetting || index < 0)
            {
                return false;
            }

            FinishClosing(DetachEntries(index, 1));
            ScheduleQueue();
            return true;
        }

        private ScreenEntry[] DetachPopups()
        {
            var first = _history.FindLastIndex(entry => entry.Kind == ScreenKind.Window) + 1;
            return DetachEntries(first, _history.Count - first);
        }

        private ScreenEntry[] DetachEntries(int index, int count)
        {
            if (count == 0)
            {
                return Array.Empty<ScreenEntry>();
            }

            var entries = new ScreenEntry[count];
            for (var i = 0; i < count; i++)
            {
                var entry = _history[index + count - 1 - i];
                entries[i] = entry;
                _closing.Add(entry.Id);
            }

            _history.RemoveRange(index, count);
            return entries;
        }

        private static void CloseEntries(ScreenEntry[] entries)
        {
            foreach (var entry in entries)
            {
                entry.Close();
            }
        }

        private void FinishClosing(ScreenEntry[] entries)
        {
            CloseEntries(entries);
            Refresh();
            PublishClosed(entries);
        }

        private void PublishClosed(ScreenEntry[] entries)
        {
            foreach (var entry in entries)
            {
                // После снятия резерва подписчики могут открыть это окно из его уведомления.
                _closing.Remove(entry.Id);
                _events.Publish(new ScreenClosed(entry.Id, entry.Kind));
            }
        }

        private int FirstVisibleIndex() => Math.Max(0, _history.FindLastIndex(entry => entry.Kind == ScreenKind.Window));

        private void Refresh()
        {
            // Потеря фокуса или захвата может вызвать вложенное обновление из представления.
            var revision = ++_layerRevision;
            var firstVisible = FirstVisibleIndex();
            var firstPopup = _history.FindIndex(firstVisible, entry => entry.Kind == ScreenKind.Popup);
            var top = _history.Count - 1;
            var blocked = _input.IsBlocked;
            if (_container)
            {
                var baseOrder = _container.BaseSortingOrder;
                _container.SetLayers(top >= 0,
                    firstPopup < 0 ? null : baseOrder + 2 * firstPopup + 1, blocked);
                for (var i = 0; i < top && revision == _layerRevision; i++)
                {
                    var visible = i >= firstVisible;
                    _history[i].ApplyLayerState(visible, acceptsInput: false, baseOrder + 2 * i + 2,
                        behindPopup: visible && i < firstPopup);
                }

                if (revision == _layerRevision)
                {
                    _input.SetSceneState(top >= 0, firstPopup >= 0);
                }

                if (top >= 0 && revision == _layerRevision)
                {
                    _history[top].ApplyLayerState(visible: true, acceptsInput: !blocked, baseOrder + 2 * top + 2,
                        behindPopup: false);
                }
            }
            else
            {
                _input.SetSceneState(occupied: false, behindPopup: false);
            }
        }

        private void ScheduleQueue()
        {
            if (!CanRunQueue() || _queueScheduled)
            {
                return;
            }

            _queueScheduled = true;
            RunQueue(_generation).Forget();
        }

        private bool CanRunQueue() => !_disposed && !_resetting && _container && _history.Count == 0 &&
                                      _pending.Count == 0 && _closing.Count == 0 && _queue.Count > 0;

        private async UniTask RunQueue(int generation)
        {
            await UniTask.Delay(500, ignoreTimeScale: true);
            if (generation != _generation)
            {
                return;
            }

            _queueScheduled = false;
            try
            {
                if (CanRunQueue())
                {
                    var request = _queue.First.Value;
                    _queue.RemoveFirst();
                    await request.ShowAsync(this);
                }
            }
            finally
            {
                ScheduleQueue();
            }
        }

        private interface IQueuedScreen
        {
            string Id { get; }
            bool IsCanceled { get; }
            UniTask ShowAsync(ScreenManager manager);
            void Skip();
        }

        private sealed class QueuedScreen<T> : IQueuedScreen where T : IBaseScreen
        {
            private readonly ScreenDefinition<T> _definition;
            private readonly CancellationToken _token;
            private readonly UniTaskCompletionSource<T> _completion = new();

            public QueuedScreen(ScreenDefinition<T> definition, CancellationToken token)
            {
                _definition = definition;
                _token = token;
            }

            public string Id => _definition.Id;
            public bool IsCanceled => _token.IsCancellationRequested;
            public UniTask<T> Result => _completion.Task;

            public async UniTask ShowAsync(ScreenManager manager)
            {
                try
                {
                    _completion.TrySetResult(await manager.ShowAsync(_definition, _token));
                }
                catch (OperationCanceledException exception)
                {
                    _completion.TrySetCanceled(exception.CancellationToken);
                }
                catch (Exception exception)
                {
                    _completion.TrySetException(exception);
                }
            }

            public void Skip()
            {
                if (IsCanceled)
                {
                    _completion.TrySetCanceled(_token);
                }
                else
                {
                    _completion.TrySetResult(default);
                }
            }
        }
    }
}
