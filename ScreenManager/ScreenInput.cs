using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UIElements;

namespace Core.ScreenManager
{
    internal sealed class ScreenInput : IDisposable
    {
        private readonly Action _refreshLayers;
        private readonly Dictionary<VisualElement, SceneInputRoot> _roots = new();
        private bool _behindPopup;
        private int _blockCount;

        public ScreenInput(Action refreshLayers) => _refreshLayers = refreshLayers;

        public bool IsBlocked => _blockCount > 0;
        public bool IsBehindPopup => _behindPopup;

        public void ClearSelectionOutside(Transform topScreen)
        {
            var events = EventSystem.current;
            if (events && events.currentSelectedGameObject is { } selected && selected &&
                (IsBlocked || (topScreen && !selected.transform.IsChildOf(topScreen))))
            {
                events.SetSelectedGameObject(null);
            }
        }

        public IDisposable Acquire()
        {
            if (++_blockCount == 1)
            {
                _refreshLayers();
                ApplyToSceneRoots(true);
            }

            return new Registration(Release);
        }

        public IDisposable RegisterRoot(VisualElement root)
        {
            var registration = new SceneInputRoot(root);
            if (!_roots.TryAdd(root, registration))
            {
                throw new InvalidOperationException("This scene input root is already registered.");
            }

            if (_behindPopup)
                UpdateRootFilters();

            if (IsBlocked)
            {
                registration.Block();
            }

            return new Registration(() =>
            {
                if (_roots.Remove(root))
                {
                    registration.Unregister();
                    if (_behindPopup)
                        UpdateRootFilters();
                }
            });
        }

        public void Dispose()
        {
            _behindPopup = false;
            _blockCount = 0;
            var registrations = new List<SceneInputRoot>(_roots.Values);
            _roots.Clear();
            foreach (var registration in registrations)
            {
                registration.Unregister();
            }
        }

        public void SetPopupBlur(bool behindPopup)
        {
            if (_behindPopup == behindPopup)
                return;

            _behindPopup = behindPopup;
            UpdateRootFilters();
        }

        private void UpdateRootFilters()
        {
            foreach (var (root, registration) in _roots)
            {
                // Если зарегистрированы оба документа, фильтр родителя уже охватывает потомка.
                var ancestor = root.parent;
                while (ancestor != null && !_roots.ContainsKey(ancestor))
                    ancestor = ancestor.parent;

                registration.Blur.Set(_behindPopup && ancestor == null ? root : null);
            }
        }

        private void Release()
        {
            if (IsBlocked && --_blockCount == 0)
            {
                ApplyToSceneRoots(false);
                _refreshLayers();
            }
        }

        private void ApplyToSceneRoots(bool blocked)
        {
            // Сброс фокуса или захвата указателя может отключить представление.
            foreach (var registration in new List<SceneInputRoot>(_roots.Values))
            {
                if (blocked)
                {
                    registration.Block();
                }
                else
                {
                    registration.Restore();
                }
            }
        }

        private static bool OwnsElement(VisualElement root, VisualElement element) =>
            root == element || root.Contains(element);

        internal static void BlurWithin(VisualElement root)
        {
            if (root.focusController?.focusedElement is VisualElement focused && OwnsElement(root, focused))
            {
                focused.Blur();
            }
        }

        private sealed class Registration : IDisposable
        {
            private Action _release;

            public Registration(Action release) => _release = release;

            public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
        }

        private sealed class SceneInputRoot
        {
            private VisualElement _root;
            private bool? _enabledBeforeBlock;

            public SceneInputRoot(VisualElement root) => _root = root;

            public PopupBlur Blur { get; } = new();

            public void Block()
            {
                var root = _root;
                if (root == null || _enabledBeforeBlock.HasValue)
                {
                    return;
                }

                _enabledBeforeBlock = root.enabledSelf;
                root.SetEnabled(false);
                if (_root == null)
                {
                    return;
                }

                BlurWithin(root);

                var panel = root.panel;
                if (panel == null)
                {
                    return;
                }

                for (var pointerId = 0; pointerId < PointerId.maxPointers && _root != null; pointerId++)
                {
                    if (panel.GetCapturingElement(pointerId) is VisualElement captured && OwnsElement(root, captured))
                    {
                        captured.ReleasePointer(pointerId);
                    }
                }
            }

            public void Restore()
            {
                if (_root == null || _enabledBeforeBlock is not { } wasEnabled)
                {
                    return;
                }

                _enabledBeforeBlock = null;
                _root.SetEnabled(wasEnabled);
            }

            public void Unregister()
            {
                Blur.Set(null);
                Restore();
                _root = null;
            }
        }
    }

    /// <summary>На время показа попапов добавляет один фильтр без остановки обновлений документа.</summary>
    internal sealed class PopupBlur
    {
        private VisualElement _root;
        private StyleList<FilterFunction> _previous;

        public void Set(VisualElement root)
        {
            if (root == _root)
                return;

            if (_root != null)
                _root.style.filter = _previous;

            _root = root;
            if (root == null)
            {
                _previous = default;
                return;
            }

            _previous = root.style.filter;
            var filters = _previous.value == null
                ? new List<FilterFunction>()
                : new List<FilterFunction>(_previous.value);
            var blur = new FilterFunction(FilterFunctionType.Blur);
            blur.AddParameter(new FilterParameter(2f));
            filters.Add(blur);
            root.style.filter = new StyleList<FilterFunction>(filters);
        }
    }
}
