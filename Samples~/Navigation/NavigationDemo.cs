using System;
using System.Linq;
using System.Threading;
using Core.Events;
using Core.Events.Interfaces;
using Core.ResourceLoader;
using Core.ScreenManager;
using Core.ScreenManager.Interfaces;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using Zenject;

namespace IkarGames.Samples.Navigation
{
    /// <summary>Показывает отмену, повтор и закрытие через штатный менеджер экранов.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NavigationDemo : MonoBehaviour
    {
        /// <summary>Адрес префаба окна.</summary>
        public const string WindowAddress = "ikargames-core-sample/navigation/window";
        /// <summary>Адрес префаба попапа.</summary>
        public const string PopupAddress = "ikargames-core-sample/navigation/popup";

        private static readonly ScreenDefinition<NavigationDemoScreen> Window =
            new(WindowAddress, ScreenKind.Window, "Window");
        private static readonly ScreenDefinition<NavigationDemoScreen> Popup =
            new(PopupAddress, ScreenKind.Popup, "Popup");

        private IScreenManager _screens;
        private IEventBus _events;
        private Lifetime _lifetime;
        private IDisposable _sceneInput;
        private VisualElement _card;
        private Button _open;
        private Label _status;
        private NavigationDemoScreen _window;
        private NavigationDemoScreen _popup;
        private bool _started;
        private bool _busy;

        [Inject]
        private void Construct(IScreenManager screens, IEventBus events)
        {
            _screens = screens;
            _events = events;
        }

        private void Start()
        {
            _started = true;
            Bind();
        }

        private void OnEnable()
        {
            if (_started)
            {
                Bind();
            }
        }

        private void Bind()
        {
            _lifetime = new Lifetime();
            var root = GetComponent<UIDocument>().rootVisualElement;
            _card = NavigationDemoScreen.AddCard(root, "UI Toolkit Navigation");
            _status = new Label { name = "navigation-status" };
            _open = new Button { text = "Open window", name = "open-window" };
            _open.clicked += OpenWindow;
            _card.Add(_status);
            _card.Add(_open);
            _sceneInput = _screens.RegisterSceneInputRoot(root);
            _events.Subscribe<ScreenClosed>(OnScreenClosed, _lifetime);
            Render("Ready.");
        }

        private void OnDisable()
        {
            if (_lifetime == null)
            {
                return;
            }

            var lifetime = _lifetime;
            _lifetime = null;
            lifetime.Dispose();
            _open.clicked -= OpenWindow;
            _sceneInput.Dispose();
            _card.RemoveFromHierarchy();
            var popup = _popup;
            var window = _window;
            _popup = null;
            _window = null;
            _busy = false;
            if (popup)
            {
                _screens.Close(popup);
            }

            if (window)
            {
                _screens.Close(window);
            }
        }

        private void OpenWindow() => Run(OpenWindowAsync, _lifetime.CancellationToken).Forget();

        private async UniTask OpenWindowAsync(CancellationToken token)
        {
            var window = await _screens.ShowAsync(Window, token);
            CloseIfCancelled(window, token);
            if (!window)
            {
                Render("Window was not opened.");
                return;
            }

            window.Bind("Window", "Queue and cancel a popup, then retry its ID.");
            _window = window;
            var windowToken = window.Token;
            window.AddAction("cancel-popup", "Cancel queued popup",
                () => Run(CancelQueuedPopupAsync, windowToken).Forget());
            window.AddAction("open-popup", "Open popup",
                () => Run(OpenPopupAsync, windowToken).Forget());
            window.AddAction("close-window", "Close window", () => _screens.Close(window));
            Render("Opened window.");
        }

        private async UniTask CancelQueuedPopupAsync(CancellationToken token)
        {
            using var queuedCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            var queued = _screens.EnqueueAsync(Popup, queuedCancellation.Token);
            queuedCancellation.Cancel();
            try
            {
                await queued;
                throw new InvalidOperationException("The queued popup did not report cancellation.");
            }
            catch (OperationCanceledException) when (queuedCancellation.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested();
                Render("Queued popup cancelled. Retry with Open popup.");
            }
        }

        private async UniTask OpenPopupAsync(CancellationToken token)
        {
            var popup = await _screens.ShowAsync(Popup, token);
            CloseIfCancelled(popup, token);
            if (!popup)
            {
                Render("Popup was not opened.");
                return;
            }

            _popup = popup;
            popup.Bind("Popup", "Popup is open. Close it to return to the window.");
            popup.AddAction("close-popup", "Close popup", () => _screens.Close(popup));
            Render("Opened popup.");
        }

        private void CloseIfCancelled(NavigationDemoScreen screen, CancellationToken token)
        {
            if (token.IsCancellationRequested && screen)
            {
                _screens.Close(screen);
            }

            token.ThrowIfCancellationRequested();
        }

        private async UniTask Run(Func<CancellationToken, UniTask> action, CancellationToken owner)
        {
            var lifetime = _lifetime;
            if (lifetime == null || _busy)
            {
                return;
            }

            using var operation = CancellationTokenSource.CreateLinkedTokenSource(owner, lifetime.CancellationToken);
            _busy = true;
            SetActionsEnabled(false);
            try
            {
                await action(operation.Token);
            }
            catch (OperationCanceledException) when (operation.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                if (lifetime.IsOngoing)
                {
                    Render(exception.Message);
                }
            }
            finally
            {
                if (lifetime.IsOngoing)
                {
                    _busy = false;
                    SetActionsEnabled(true);
                }
            }
        }

        private void SetActionsEnabled(bool enabled)
        {
            _open.SetEnabled(enabled);
            if (_window)
            {
                _window.SetActionsEnabled(enabled);
            }
        }

        private void OnScreenClosed(ScreenClosed closed)
        {
            if (closed.Id == Window.Id)
            {
                _window = null;
            }

            else if (closed.Id == Popup.Id)
            {
                _popup = null;
            }

            Render($"Closed {closed.Id}.");
        }

        private void Render(string message)
        {
            var snapshot = _screens.GetSnapshot();
            var history = snapshot.Count == 0 ? "empty" : string.Join(" > ", snapshot.Select(screen => screen.Id));
            _status.text = $"{message}\nHistory: {history}";
            if (_window)
            {
                _window.SetStatus(_status.text);
            }
        }
    }
}
