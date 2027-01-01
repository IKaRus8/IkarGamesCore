using System;
using System.Collections.Generic;
using Core.ResourceLoader;
using Core.ScreenManager.Interfaces;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Core.ScreenManager
{
    internal sealed class ScreenEntry
    {
        private readonly Lifetime _lifetime;
        private readonly List<PanelLayer> _layers = new();
        private int _layerRevision;
        private bool _closed;

        public ScreenEntry(string id, ScreenKind kind, IBaseScreen screen, GameObject instance, Lifetime lifetime)
        {
            Id = id;
            Kind = kind;
            Screen = screen;
            Instance = instance;
            _lifetime = lifetime;

            try
            {
                var documents = instance.GetComponentsInChildren<UIDocument>(includeInactive: true);
                if (documents.Length == 0)
                {
                    throw new InvalidOperationException($"Screen {id} requires a UIDocument.");
                }

                var independentDocuments = GetIndependentDocuments(documents);
                var bySource = new Dictionary<PanelSettings, PanelLayer>();
                foreach (var document in independentDocuments)
                {
                    var source = document.panelSettings;
                    if (!bySource.TryGetValue(source, out var layer))
                    {
                        layer = new PanelLayer(source, _layers.Count, instance.transform.parent);
                        _layers.Add(layer);
                        bySource.Add(source, layer);
                    }

                    // Вложенные UIDocument получают настройки своего родителя средствами Unity.
                    document.panelSettings = layer.Settings;
                }

                if (!independentDocuments.Exists(document =>
                        document && document.isActiveAndEnabled && document.runtimePanel is { } panel &&
                        _layers.Exists(layer => layer.Settings == panel.panelSettings)))
                {
                    throw new InvalidOperationException($"Screen {id} requires a UIDocument attached to an active panel.");
                }

                _layers.Sort(CompareLayers);
                ApplyLayerState(visible: false, acceptsInput: false, order: 0, behindPopup: false);
            }
            catch
            {
                if (instance)
                {
                    RunCleanup(() => instance.SetActive(false));
                }

                DestroyPanels();
                throw;
            }
        }

        public IBaseScreen Screen { get; }
        public string Id { get; }
        public ScreenKind Kind { get; }
        public GameObject Instance { get; }

        public void ApplyLayerState(bool visible, bool acceptsInput, int order, bool behindPopup)
        {
            if (_closed)
            {
                return;
            }

            var revision = ++_layerRevision;
            for (var index = 0; index < _layers.Count && revision == _layerRevision; index++)
            {
                var layer = _layers[index];
                // В пределах одного слоя сохраняем порядок исходных панелей.
                layer.Settings.sortingOrder = order + (float)index / _layers.Count;
                layer.Apply(visible, acceptsInput, behindPopup);
            }
        }

        public void Close()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            ++_layerRevision;
            foreach (var layer in _layers)
            {
                RunCleanup(() => layer.Apply(visible: false, acceptsInput: false, behindPopup: false));
            }

            RunCleanup(DestroyInstance);
            DestroyPanels();
            RunCleanup(_lifetime.Dispose);
        }

        private void DestroyInstance()
        {
            if (!Instance)
            {
                return;
            }

            try
            {
                Instance.SetActive(false);
            }
            finally
            {
                Object.Destroy(Instance);
            }
        }

        private List<UIDocument> GetIndependentDocuments(UIDocument[] documents)
        {
            var independent = new List<UIDocument>();
            foreach (var document in documents)
            {
                // parentUI у пока не активированного компонента может ещё не отражать иерархию.
                var parent = document.transform.parent;
                var parentDocument = parent ? parent.GetComponentInParent<UIDocument>(includeInactive: true) : null;
                if (parentDocument)
                {
                    if (!parentDocument.transform.IsChildOf(Instance.transform))
                    {
                        throw new InvalidOperationException($"Screen {Id} cannot inherit a UIDocument from its container.");
                    }

                    continue;
                }

                if (!document.panelSettings)
                {
                    throw new InvalidOperationException($"Screen {Id} requires PanelSettings on {document.name}.");
                }

                independent.Add(document);
            }

            return independent;
        }

        private void DestroyPanels()
        {
            foreach (var layer in _layers)
            {
                RunCleanup(layer.Dispose);
            }

            _layers.Clear();
        }

        private static void RunCleanup(Action cleanup)
        {
            try
            {
                cleanup();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private static int CompareLayers(PanelLayer left, PanelLayer right)
        {
            var order = left.SourceOrder.CompareTo(right.SourceOrder);
            return order == 0 ? left.Index.CompareTo(right.Index) : order;
        }

        private sealed class PanelLayer : IDisposable
        {
            private readonly GameObject _panelOwner;
            private readonly VisualElement _root;
            private readonly ScreenInputRoot _input;
            private readonly PopupBlur _blur = new();
            private StyleEnum<DisplayStyle>? _displayBeforeHide;

            public PanelLayer(PanelSettings source, int index, Transform parent)
            {
                SourceOrder = source.sortingOrder;
                Index = index;
                Settings = Object.Instantiate(source);
                try
                {
                    // Пустой документ удерживает дерево панели при выключении пользовательских документов.
                    _panelOwner = new GameObject("Screen panel");
                    _panelOwner.SetActive(false);
                    _panelOwner.transform.SetParent(parent, worldPositionStays: false);
                    var document = _panelOwner.AddComponent<UIDocument>();
                    document.panelSettings = Settings;

                    _panelOwner.SetActive(true);
                    if (document.runtimePanel is not { } panel)
                    {
                        throw new InvalidOperationException($"Cannot create a screen panel from {source.name}.");
                    }

                    var root = document.rootVisualElement;
                    root.pickingMode = PickingMode.Ignore;
                    root.style.display = DisplayStyle.None;
                    _root = panel.visualTree;
                    _input = new ScreenInputRoot(_root);
                    Apply(visible: false, acceptsInput: false, behindPopup: false);
                }
                catch
                {
                    RunCleanup(Dispose);
                    throw;
                }
            }

            public PanelSettings Settings { get; }
            public float SourceOrder { get; }
            public int Index { get; }

            public void Apply(bool visible, bool acceptsInput, bool behindPopup)
            {
                _blur.Set(visible && behindPopup ? _root : null);

                if (!visible)
                {
                    _displayBeforeHide ??= _root.style.display;
                    _root.style.display = DisplayStyle.None;
                }
                else if (_displayBeforeHide is { } display)
                {
                    _displayBeforeHide = null;
                    _root.style.display = display;
                }

                _input.SetBlocked(!visible || !acceptsInput);
            }

            public void Dispose()
            {
                RunCleanup(() => _blur.Set(null));
                RunCleanup(DestroyPanelOwner);
                if (_input != null)
                {
                    RunCleanup(_input.Dispose);
                }

                Object.Destroy(Settings);
            }

            private void DestroyPanelOwner()
            {
                if (_panelOwner)
                {
                    try
                    {
                        _panelOwner.SetActive(false);
                    }
                    finally
                    {
                        Object.Destroy(_panelOwner);
                    }
                }
            }
        }
    }
}
