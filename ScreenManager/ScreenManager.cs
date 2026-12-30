using System;
using System.Collections.Generic;
using System.Threading;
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
    public sealed class ScreenManager : IScreenManager, IPopupBackdropState, IDisposable
    {
        private readonly IResourceLoadService _resources;
        private readonly ScreenContainerProvider _containers;
        private readonly List<ScreenEntry> _history = new();
        private readonly Dictionary<string, Lifetime> _pending = new();
        private readonly Queue<Func<UniTask>> _queue = new();
        private readonly ScreenInput _input;

        private int _generation;
        private bool _queueScheduled;
        private bool _closing;
        private bool _disposed;
        private ScreenEntry Top => _history.Count == 0 ? null : _history[^1];
        bool IPopupBackdropState.IsActive => _input.IsBehindPopup;

        public ScreenManager(IResourceLoadService resources, ScreenContainerProvider containers)
        {
            _resources = resources;
            _containers = containers;
            _input = new ScreenInput(Refresh);
        }

        public async UniTask<T> ShowAsync<T>(
            ScreenDefinition<T> definition,
            CancellationToken token = default,
            IInstantiator instantiator = null) where T : IBaseScreen
        {
            token.ThrowIfCancellationRequested();
            if (_disposed || _closing || _pending.ContainsKey(definition.Id) ||
                _history.Exists(entry => entry.Id == definition.Id))
            {
                return default;
            }

            var generation = _generation;
            var container = _containers.CurrentContainer;
            if (!container)
            {
                throw new InvalidOperationException("Screen container has not been registered.");
            }

            var lifetime = new Lifetime();
            _pending.Add(definition.Id, lifetime);
            GameObject instance = null;
            var opened = false;
            try
            {
                var prefab = await _resources.LoadAsync<GameObject>(definition.Address, lifetime)
                    .AttachExternalCancellation(token);
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                if (prefab.GetComponent<T>() is not Component view || !view)
                {
                    throw new InvalidOperationException($"Screen {definition.Id} requires {typeof(T).Name} on its root.");
                }

                instance = (instantiator ?? _containers.Instantiator)
                    .InstantiatePrefab(prefab, container.ActiveScreenContainer);
                token.ThrowIfCancellationRequested();
                if (generation != _generation)
                {
                    return default;
                }

                var screen = instance.GetComponent<T>();
                var entry = new ScreenEntry(definition.Id, definition.Kind, screen, instance, lifetime);

                if (entry.Kind == ScreenKind.Window)
                {
                    while (_history.Count > 0 && _history[^1].Kind == ScreenKind.Popup)
                    {
                        RemoveAt(_history.Count - 1, closeView: true);
                    }
                }

                if (generation != _generation)
                {
                    entry.DestroyPanels();
                    return default;
                }

                entry.ObserveClose(() => RemoveClosed(entry));
                _pending.Remove(definition.Id);
                _history.Add(entry);
                opened = true;
                Refresh();
                return screen;
            }
            catch (OperationCanceledException)
            {
                // Токен запроса может быть отменён за пределами главного потока.
                await UniTask.SwitchToMainThread();
                if (generation != _generation && !token.IsCancellationRequested)
                {
                    return default;
                }

                throw;
            }
            finally
            {
                if (_pending.TryGetValue(definition.Id, out var pending) && pending == lifetime)
                {
                    _pending.Remove(definition.Id);
                    if (!opened)
                    {
                        lifetime.Dispose();
                    }
                }

                if (!opened && instance)
                {
                    Object.Destroy(instance);
                }

                ScheduleQueue();
            }
        }

        public void Enqueue<T>(ScreenDefinition<T> definition, Action<T> onShown = null)
            where T : IBaseScreen
        {
            if (_disposed || _closing)
            {
                return;
            }

            var generation = _generation;
            _queue.Enqueue(async () =>
            {
                var screen = await ShowAsync(definition);
                if (generation == _generation && screen is not null)
                {
                    onShown?.Invoke(screen);
                }
            });
            ScheduleQueue();
        }

        public bool Back()
        {
            if (_closing || _history.Count == 0)
            {
                return false;
            }

            RemoveAt(_history.Count - 1, closeView: true);
            Refresh();
            ScheduleQueue();
            return true;
        }

        public void CloseAll()
        {
            if (_closing)
            {
                return;
            }

            _closing = true;
            try
            {
                ++_generation;
                _queue.Clear();
                _queueScheduled = false;
                var pending = new List<Lifetime>(_pending.Values);
                _pending.Clear();

                while (_history.Count > 0)
                {
                    RemoveAt(_history.Count - 1, closeView: true);
                }

                foreach (var lifetime in pending)
                {
                    lifetime.Dispose();
                }

                Refresh();
            }
            finally
            {
                _closing = false;
            }
        }

        public IReadOnlyList<ScreenSnapshot> GetSnapshot()
        {
            var firstVisible = FirstVisibleIndex();
            var snapshot = new ScreenSnapshot[_history.Count];
            for (var i = 0; i < snapshot.Length; i++)
            {
                var entry = _history[i];
                snapshot[i] = new ScreenSnapshot(entry.Id, entry.Kind, i >= firstVisible, AcceptsInput(i));
            }

            return Array.AsReadOnly(snapshot);
        }

        public IDisposable AcquireInputBlock()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ScreenManager));
            }

            if (!_containers.CurrentContainer)
            {
                throw new InvalidOperationException("Screen container has not been registered.");
            }

            return _input.Acquire();
        }

        public IDisposable RegisterSceneInputRoot(VisualElement root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(ScreenManager));
            }

            return _input.RegisterRoot(root);
        }

        public void Dispose()
        {
            _disposed = true;
            _input.Dispose();
            CloseAll();
        }

        private void RemoveClosed(ScreenEntry entry)
        {
            var index = _history.IndexOf(entry);
            if (index < 0)
            {
                return;
            }

            RemoveAt(index, closeView: false);
            Refresh();
            ScheduleQueue();
        }

        private void RemoveAt(int index, bool closeView)
        {
            var entry = _history[index];
            _history.RemoveAt(index);
            entry.Close(closeView);
        }

        private int FirstVisibleIndex()
        {
            for (var i = _history.Count - 1; i >= 0; i--)
            {
                if (_history[i].Kind == ScreenKind.Window)
                {
                    return i;
                }
            }

            return 0;
        }

        private void Refresh()
        {
            var firstVisible = FirstVisibleIndex();
            var firstPopup = _history.FindIndex(firstVisible, entry => entry.Kind == ScreenKind.Popup);
            _input.SetPopupBlur(firstPopup >= 0);
            var container = _containers.CurrentContainer;
            if (!container)
            {
                return;
            }

            container.SetInputBlocked(_input.IsBlocked);
            for (var i = 0; i < _history.Count; i++)
            {
                var visible = i >= firstVisible;
                _history[i].ApplyLayerState(visible, AcceptsInput(i), container.BaseSortingOrder + 2 * i + 2,
                    behindPopup: visible && i < firstPopup);
            }

            container.SetBlocker(_history.Count > 0,
                firstPopup < 0 ? null : container.BaseSortingOrder + 2 * firstPopup + 1);

            _input.ClearSelectionOutside(_history.Count > 0 ? _history[^1].Instance.transform : null);
        }

        private bool AcceptsInput(int index) => !_input.IsBlocked && index == _history.Count - 1;

        private void ScheduleQueue()
        {
            if (_disposed || _closing || _queueScheduled || _history.Count > 0 ||
                _pending.Count > 0 || _queue.Count == 0)
            {
                return;
            }

            _queueScheduled = true;
            RunQueue(_generation).Forget();
        }

        private async UniTask RunQueue(int generation)
        {
            await UniTask.Delay(500, ignoreTimeScale: true);
            if (generation != _generation)
            {
                return;
            }

            _queueScheduled = false;
            if (_history.Count > 0 || _pending.Count > 0 || _queue.Count == 0)
            {
                return;
            }

            try
            {
                await _queue.Dequeue()();
            }
            finally
            {
                ScheduleQueue();
            }
        }
    }
}
