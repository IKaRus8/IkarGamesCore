using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine.UIElements;

namespace Core.ScreenManager
{
    internal sealed class ScreenInput : IDisposable
    {
        private readonly Action _refreshLayers;
        private readonly Dictionary<VisualElement, SceneInputRoot> _roots = new();
        private bool _occupied;
        private bool _disposed;
        private int _blockCount;

        public ScreenInput(Action refreshLayers) => _refreshLayers = refreshLayers;

        public bool IsBlocked => _blockCount > 0;
        public bool IsBehindPopup { get; private set; }

        public IDisposable Acquire()
        {
            if (++_blockCount == 1)
            {
                try
                {
                    _refreshLayers();
                }
                catch
                {
                    Release();
                    throw;
                }
            }

            return new Registration(Release);
        }

        public IDisposable RegisterRoot(VisualElement root)
        {
            if (_roots.ContainsKey(root))
            {
                throw new InvalidOperationException("This scene input root is already registered.");
            }

            var registration = new SceneInputRoot(root);
            _roots.Add(root, registration);
            try
            {
                ApplyToSceneRoots();
            }
            catch
            {
                Unregister(registration);
                throw;
            }

            return new Registration(() => Unregister(registration));
        }

        public void SetSceneState(bool occupied, bool behindPopup)
        {
            if (_disposed)
            {
                return;
            }

            _occupied = occupied;
            IsBehindPopup = behindPopup;
            ApplyToSceneRoots();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            IsBehindPopup = false;
            _blockCount = 0;
            var registrations = new List<SceneInputRoot>(_roots.Values);
            _roots.Clear();
            foreach (var registration in registrations)
            {
                registration.Dispose();
            }
        }

        private void Unregister(SceneInputRoot registration)
        {
            if (_roots.TryGetValue(registration.Root, out var current) && current == registration)
            {
                _roots.Remove(registration.Root);
                registration.Dispose();
                ApplyToSceneRoots();
            }
        }

        private void ApplyToSceneRoots()
        {
            // Потеря фокуса или захвата может изменить регистрации и состояние слоёв.
            foreach (var registration in new List<SceneInputRoot>(_roots.Values))
            {
                registration.SetBlocked(_occupied || IsBlocked);
                var ancestor = registration.Root.hierarchy.parent;
                while (ancestor != null && !_roots.ContainsKey(ancestor))
                {
                    ancestor = ancestor.hierarchy.parent;
                }

                registration.SetBlur(IsBehindPopup && ancestor == null);
            }
        }

        private void Release()
        {
            if (IsBlocked && --_blockCount == 0)
            {
                _refreshLayers();
            }
        }

        private sealed class Registration : IDisposable
        {
            private Action _release;

            public Registration(Action release) => _release = release;

            public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
        }

        private sealed class SceneInputRoot : IDisposable
        {
            private readonly ScreenInputRoot _input;
            private readonly PopupBlur _blur = new();
            private bool _disposed;

            public SceneInputRoot(VisualElement root)
            {
                Root = root;
                _input = new ScreenInputRoot(root);
            }

            public VisualElement Root { get; }

            public void SetBlocked(bool blocked) => _input.SetBlocked(blocked);

            public void SetBlur(bool blurred)
            {
                if (!_disposed)
                {
                    _blur.Set(blurred ? Root : null);
                }
            }

            public void Dispose()
            {
                _disposed = true;
                _blur.Set(null);
                _input.Dispose();
            }
        }
    }

    /// <summary>На время показа попапов добавляет один фильтр без остановки обновлений документа.</summary>
    internal sealed class PopupBlur
    {
        private readonly Dictionary<VisualElement, StyleList<FilterFunction>> _previous = new();
        private readonly List<VisualElement> _departed = new();
        private VisualElement _root;
        private IVisualElementScheduledItem _scheduled;

        public void Set(VisualElement root)
        {
            if (root == _root)
            {
                return;
            }

            _scheduled?.Pause();
            _scheduled = null;
            foreach (var (element, previous) in _previous)
            {
                element.style.filter = previous;
            }

            _previous.Clear();
            _departed.Clear();
            _root = root;
            if (root == null)
            {
                return;
            }

            if (root.panel?.visualTree != root)
            {
                Apply(root);
                return;
            }

            // Фильтр на корневом RenderTree панели нельзя безопасно снять в Unity 6000.7.
            // UIDocument может пересоздать дочерний корень без обновления стека экранов.
            UpdatePanelChildren();
            _scheduled = root.schedule.Execute(UpdatePanelChildren).Every(0);
        }

        private void UpdatePanelChildren()
        {
            _departed.Clear();
            foreach (var element in _previous.Keys)
            {
                if (element.hierarchy.parent != _root)
                {
                    _departed.Add(element);
                }
            }

            foreach (var element in _departed)
            {
                element.style.filter = _previous[element];
                _previous.Remove(element);
            }

            var children = _root.hierarchy;
            for (var index = 0; index < children.childCount; index++)
            {
                var element = children[index];
                if (element.style.display.value != DisplayStyle.None)
                {
                    Apply(element);
                }
            }
        }

        private void Apply(VisualElement element)
        {
            if (_previous.ContainsKey(element))
            {
                return;
            }

            var previous = element.style.filter;
            var previousFilters = previous.keyword == StyleKeyword.Null
                ? element.resolvedStyle.filter
                : previous.value;
            var filters = previousFilters == null
                ? new List<FilterFunction>()
                : new List<FilterFunction>(previousFilters);
            var blur = new FilterFunction(FilterFunctionType.Blur);
            blur.AddParameter(new FilterParameter(2f));
            filters.Add(blur);
            element.style.filter = new StyleList<FilterFunction>(filters);
            _previous.Add(element, previous);
        }
    }
}
