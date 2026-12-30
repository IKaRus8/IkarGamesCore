using UnityEngine;
using UnityEngine.UI;
using Zenject;

namespace Core.ScreenManager
{
    public class ScreensContainer : MonoBehaviour
    {
        private static readonly Color PopupShade = new(0f, 0f, 0f, 0.46f);

        [SerializeField] private Transform _activeScreenContainer;
        [SerializeField] private GameObject _blocker;

        private ScreenContainerProvider _provider;
        private Canvas _canvas;
        private GraphicRaycaster _inputBarrier;
        private Canvas _blockerCanvas;
        private Graphic _blockerGraphic;

        public Transform ActiveScreenContainer => _activeScreenContainer;
        internal int BaseSortingOrder => _canvas.sortingOrder;

        [Inject]
        private void Construct(ScreenContainerProvider provider, IInstantiator instantiator)
        {
            _provider = provider;
            _provider.RegisterContainer(this, instantiator);
        }

        private void Awake()
        {
            _canvas = GetComponentInParent<Canvas>();

            if (!_blocker.TryGetComponent(out _blockerCanvas))
                _blockerCanvas = _blocker.AddComponent<Canvas>();
            _blockerCanvas.overrideSorting = true;
            if (!_blocker.TryGetComponent<GraphicRaycaster>(out _))
                _blocker.AddComponent<GraphicRaycaster>();

            if (!_blocker.TryGetComponent(out _blockerGraphic))
                _blockerGraphic = _blocker.AddComponent<Image>();
            ConfigureShield(_blockerGraphic);
            SetBlocker(false, null);
            InitializeInputBarrier();
        }

        private void OnDestroy() => _provider?.UnregisterContainer(this);

        internal void SetBlocker(bool occupied, int? popupSortingOrder)
        {
            _blockerCanvas.sortingOrder = popupSortingOrder ?? BaseSortingOrder;
            _blockerGraphic.color = popupSortingOrder.HasValue ? PopupShade : Color.clear;
            _blocker.SetActive(occupied);
        }

        internal void SetInputBlocked(bool blocked) => _inputBarrier.enabled = blocked;

        private void InitializeInputBarrier()
        {
            var barrier = new GameObject("Screen Input Barrier",
                typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
            _inputBarrier = barrier.GetComponent<GraphicRaycaster>();
            _inputBarrier.enabled = false;
            var rect = (RectTransform)barrier.transform;
            rect.SetParent(_blocker.transform.parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var canvas = barrier.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = short.MaxValue;
            ConfigureShield(barrier.GetComponent<Image>());
            // Реестр графики готов заранее, чтобы следующий луч в кадре уже встретил барьер.
            Canvas.ForceUpdateCanvases();
        }

        private static void ConfigureShield(Graphic shield)
        {
            shield.color = Color.clear;
            shield.raycastTarget = true;
            shield.canvasRenderer.cullTransparentMesh = false;
        }
    }
}
