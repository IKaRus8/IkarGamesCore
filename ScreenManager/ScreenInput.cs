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

    internal sealed class ScreenInputRoot : IDisposable
    {
        private readonly VisualElement _root;
        private readonly List<Action> _unregister = new();
        private readonly bool[] _pointerPresses = new bool[PointerId.maxPointers];
        private int _mouseButtons;
        private bool _enabledBeforeBlock;
        private bool _blocked;
        private bool _disposed;

        public ScreenInputRoot(VisualElement root)
        {
            _root = root;
            Register<PointerDownEvent>(OnPointerDown);
            Register<PointerMoveEvent>(OnPointerMove);
            Register<PointerUpEvent>(OnPointerUp);
            Register<PointerCancelEvent>(OnPointerCancel);
            Register<ClickEvent>(OnClick);
            Register<MouseDownEvent>(OnMouseDown);
            Register<MouseMoveEvent>(OnMouseMove);
            Register<MouseUpEvent>(OnMouseUp);
            Register<WheelEvent>(StopWhenBlocked);
            Register<KeyDownEvent>(StopWhenBlocked);
            Register<KeyUpEvent>(StopWhenBlocked);
            Register<NavigationMoveEvent>(StopWhenBlocked);
            Register<NavigationSubmitEvent>(StopWhenBlocked);
            Register<NavigationCancelEvent>(StopWhenBlocked);
            Register<DetachFromPanelEvent>(OnDetach);
        }

        public void SetBlocked(bool blocked)
        {
            if (_disposed || _blocked == blocked)
            {
                return;
            }

            _blocked = blocked;
            if (!blocked)
            {
                _root.SetEnabled(_enabledBeforeBlock);
                return;
            }

            ResetPresses();
            _enabledBeforeBlock = _root.enabledSelf;
            _root.SetEnabled(false);

            var panel = _root.panel;
            if (panel == null)
            {
                return;
            }

            try
            {
                if (panel.focusController.focusedElement is VisualElement focused && Owns(focused))
                {
                    focused.Blur();
                }
            }
            finally
            {
                for (var id = 0; id < PointerId.maxPointers && _blocked && !_disposed && _root.panel == panel; id++)
                {
                    if (panel.GetCapturingElement(id) is VisualElement captured && Owns(captured))
                    {
                        captured.ReleasePointer(id);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var unregister in _unregister)
            {
                unregister();
            }

            if (_blocked)
            {
                _root.SetEnabled(_enabledBeforeBlock);
            }
        }

        private void Register<T>(EventCallback<T> callback) where T : EventBase<T>, new()
        {
            const CallbackOptions options = CallbackOptions.TrickleDown | CallbackOptions.IncludeDisabled;
            _root.RegisterCallback(callback, options);
            _unregister.Add(() => _root.UnregisterCallback(callback, options));
        }

        private bool Owns(VisualElement element) => _root == element || _root.Contains(element);

        private void OnDetach(DetachFromPanelEvent evt)
        {
            if (evt.target == _root)
            {
                ResetPresses();
            }
        }

        private void ResetPresses()
        {
            Array.Clear(_pointerPresses, 0, _pointerPresses.Length);
            _mouseButtons = 0;
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            _pointerPresses[evt.pointerId] = !_blocked;
            StopWhenBlocked(evt);
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (evt.pressedButtons == 0)
            {
                _pointerPresses[evt.pointerId] = false;
            }

            if (_blocked || (evt.pressedButtons != 0 && !_pointerPresses[evt.pointerId]))
            {
                Stop(evt);
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            // После смены слоя отпускание не должно завершать жест, начатый на другом слое.
            if (_blocked || !_pointerPresses[evt.pointerId])
            {
                Stop(evt);
            }
        }

        private void OnPointerCancel(PointerCancelEvent evt)
        {
            _pointerPresses[evt.pointerId] = false;
            StopWhenBlocked(evt);
        }

        private void OnClick(ClickEvent evt)
        {
            if (_blocked || !_pointerPresses[evt.pointerId])
            {
                Stop(evt);
            }

            _pointerPresses[evt.pointerId] = false;
        }

        private void OnMouseDown(MouseDownEvent evt)
        {
            if (_blocked)
            {
                Stop(evt);
                return;
            }

            _mouseButtons |= 1 << evt.button;
        }

        private void OnMouseMove(MouseMoveEvent evt)
        {
            _mouseButtons &= evt.pressedButtons;
            if (_blocked || (evt.pressedButtons != 0 && _mouseButtons == 0))
            {
                Stop(evt);
            }
        }

        private void OnMouseUp(MouseUpEvent evt)
        {
            var button = 1 << evt.button;
            if (_blocked || (_mouseButtons & button) == 0)
            {
                Stop(evt);
            }

            _mouseButtons &= ~button;
        }

        private void StopWhenBlocked(EventBase evt)
        {
            if (_blocked)
            {
                Stop(evt);
            }
        }

        private void Stop(EventBase evt)
        {
            evt.StopImmediatePropagation();
            _root.focusController?.IgnoreEvent(evt);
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
