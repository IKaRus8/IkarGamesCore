using System;
using UnityEngine;
using UnityEngine.UIElements;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.ScreenManager
{
    /// <summary>Подключает менеджер экранов к сцене и владеет её служебными панелями.</summary>
    public class ScreensContainer : MonoBehaviour
    {
        private static readonly Color PopupShade = new(0f, 0f, 0f, 0.46f);

        [SerializeField] private Transform _activeScreenContainer;
        [SerializeField] private PanelSettings _panelSettings;

        private ScreenManager _manager;
        private IInstantiator _instantiator;
        private Overlay _backdrop;
        private Overlay _inputBarrier;

        /// <summary>Родитель экземпляров экранов и служебных UIDocument вне дерева UIDocument.</summary>
        public Transform ActiveScreenContainer => _activeScreenContainer ? _activeScreenContainer : transform;

        internal int BaseSortingOrder => Mathf.CeilToInt(_panelSettings.sortingOrder);

        [Inject]
        private void Construct(ScreenManager manager, IInstantiator instantiator)
        {
            _manager = manager;
            _instantiator = instantiator;
            if (isActiveAndEnabled)
            {
                Register();
            }
        }

        private void OnEnable() => Register();

        private void OnDisable() => _manager?.UnregisterContainer(this);

        internal void CreateLayers()
        {
            var parent = ActiveScreenContainer;
            if (parent.GetComponentInParent<UIDocument>(includeInactive: true))
            {
                throw new InvalidOperationException("Screen documents must have a parent outside any UIDocument.");
            }

            if (!_panelSettings)
            {
                throw new InvalidOperationException("ScreensContainer requires PanelSettings.");
            }

            try
            {
                _backdrop = new Overlay(parent, _panelSettings, "screen-popup-backdrop", BaseSortingOrder);
                _inputBarrier = new Overlay(parent, _panelSettings, "screen-input-barrier", float.MaxValue);
            }
            catch
            {
                ReleaseLayers();
                throw;
            }
        }

        internal void SetLayers(bool occupied, int? popupOrder, bool blocked)
        {
            _backdrop.Apply(occupied, popupOrder ?? BaseSortingOrder, popupOrder.HasValue ? PopupShade : Color.clear);
            _inputBarrier.Apply(blocked, float.MaxValue, Color.clear);
        }

        internal void ReleaseLayers()
        {
            _inputBarrier?.Dispose();
            _backdrop?.Dispose();
            _inputBarrier = null;
            _backdrop = null;
        }

        private void Register() => _manager?.RegisterContainer(this, _instantiator);

        private sealed class Overlay : IDisposable
        {
            private readonly GameObject _owner;
            private readonly PanelSettings _settings;
            private readonly VisualElement _element;

            public Overlay(Transform parent, PanelSettings template, string name, float order)
            {
                _settings = Object.Instantiate(template);
                _owner = new GameObject(name);
                try
                {
                    _owner.SetActive(false);
                    _owner.transform.SetParent(parent, worldPositionStays: false);
                    _settings.sortingOrder = order;
                    var document = _owner.AddComponent<UIDocument>();
                    document.panelSettings = _settings;
                    _owner.SetActive(true);

                    var root = document.rootVisualElement;
                    root.pickingMode = PickingMode.Ignore;
                    _element = new VisualElement { name = name };
                    _element.style.position = Position.Absolute;
                    _element.style.left = 0;
                    _element.style.top = 0;
                    _element.style.right = 0;
                    _element.style.bottom = 0;
                    Apply(active: false, order, Color.clear);
                    root.Add(_element);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public void Apply(bool active, float order, Color color)
            {
                _settings.sortingOrder = order;
                _element.style.backgroundColor = color;
                _element.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                _element.pickingMode = active ? PickingMode.Position : PickingMode.Ignore;
            }

            public void Dispose()
            {
                if (_owner)
                {
                    _owner.SetActive(false);
                    DestroyOwned(_owner);
                }

                DestroyOwned(_settings);
            }

            private static void DestroyOwned(Object owned)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(owned);
                }
                else
                {
                    Object.DestroyImmediate(owned);
                }
            }
        }
    }
}
