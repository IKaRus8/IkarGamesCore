using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Core.ScreenManager
{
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
}
