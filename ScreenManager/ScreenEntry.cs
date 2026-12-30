using System;
using System.Collections.Generic;
using Core.ResourceLoader;
using Core.ScreenManager.Interfaces;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Core.ScreenManager
{
    internal sealed class ScreenEntry
    {
        private readonly IBaseScreen _screen;
        private readonly Lifetime _lifetime;
        private readonly CanvasGroup _canvasInput;
        private readonly float _visibleAlpha;
        private readonly Canvas _canvas;
        private readonly GraphicRaycaster _raycaster;
        private readonly UIDocument[] _documents;
        private readonly PopupBlur[] _blur;
        private readonly Dictionary<PanelSettings, PanelSettings> _panels = new();
        private IDisposable _closeSubscription;

        public ScreenEntry(string id, ScreenKind kind, IBaseScreen screen, GameObject instance, Lifetime lifetime)
        {
            Id = id;
            Kind = kind;
            _screen = screen;
            Instance = instance;
            _lifetime = lifetime;
            _canvasInput = GetOrAdd<CanvasGroup>(instance);
            _visibleAlpha = _canvasInput.alpha;
            if (instance.GetComponentInChildren<Graphic>(includeInactive: true))
            {
                _canvas = GetOrAdd<Canvas>(instance);
                _canvas.overrideSorting = true;
                _raycaster = GetOrAdd<GraphicRaycaster>(instance);
            }

            _documents = instance.GetComponentsInChildren<UIDocument>(includeInactive: true);
            _blur = new PopupBlur[_documents.Length];
            foreach (var document in _documents)
            {
                var settings = document.panelSettings;
                if (settings == null || _panels.ContainsValue(settings))
                {
                    continue;
                }

                if (!_panels.TryGetValue(settings, out var panel))
                {
                    panel = Object.Instantiate(settings);
                    _panels.Add(settings, panel);
                }

                document.panelSettings = panel;
            }
        }

        public string Id { get; }
        public ScreenKind Kind { get; }
        public GameObject Instance { get; }

        public void ApplyLayerState(bool visible, bool acceptsInput, int order, bool behindPopup)
        {
            if (_canvas)
            {
                _canvas.sortingOrder = order;
                _canvas.enabled = visible;
                _raycaster.enabled = acceptsInput;
            }

            _canvasInput.alpha = visible ? _visibleAlpha : 0f;
            _canvasInput.interactable = acceptsInput;
            _canvasInput.blocksRaycasts = acceptsInput;

            foreach (var panel in _panels.Values)
            {
                panel.sortingOrder = order;
            }

            for (var i = 0; i < _documents.Length; i++)
            {
                var document = _documents[i];
                var root = document.rootVisualElement;
                if (behindPopup && document.parentUI == null)
                    (_blur[i] ??= new PopupBlur()).Set(root);
                else
                    _blur[i]?.Set(null);

                if (root == null)
                {
                    continue;
                }

                if (!acceptsInput)
                {
                    ScreenInput.BlurWithin(root);
                }

                root.style.display = visible ? new StyleEnum<DisplayStyle>(StyleKeyword.Null) : DisplayStyle.None;
                root.SetEnabled(acceptsInput);
            }
        }

        public void ObserveClose(Action callback) => _closeSubscription = _screen.SubscribeClose(callback);

        public void Close(bool closeView)
        {
            _closeSubscription?.Dispose();
            _closeSubscription = null;
            try
            {
                if (Instance && closeView)
                {
                    _screen.Close();
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                if (Instance)
                {
                    Instance.SetActive(false);
                    Object.Destroy(Instance);
                }

                DestroyPanels();
                _lifetime.Dispose();
            }
        }

        public void DestroyPanels()
        {
            foreach (var blur in _blur)
                blur?.Set(null);

            foreach (var panel in _panels.Values)
            {
                Object.Destroy(panel);
            }
        }

        private static TComponent GetOrAdd<TComponent>(GameObject instance) where TComponent : Component =>
            instance.TryGetComponent<TComponent>(out var existing) ? existing : instance.AddComponent<TComponent>();
    }
}
