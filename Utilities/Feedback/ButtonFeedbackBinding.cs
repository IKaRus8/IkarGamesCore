using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Core.Utilities.Feedback
{
    /// <summary>Владеет подписками звукового и тактильного отклика кнопок одного дерева UI Toolkit.</summary>
    public sealed class ButtonFeedbackBinding : IDisposable
    {
        private readonly Dictionary<Button, Action> _handlers = new();
        private VisualElement _root;
        private bool _disposed;

        /// <summary>
        /// Заменяет предыдущую привязку и подключает отклик к штатному нажатию текущих кнопок дерева.
        /// После перестроения дерева вызовите метод повторно. Отключённые кнопки не дают отклика.
        /// </summary>
        /// <param name="root">Корень дерева. Подходящая кнопка в корне тоже получает отклик.</param>
        /// <param name="audioClass">Имя USS-класса звукового отклика. Пустое имя отключает канал.</param>
        /// <param name="playAudio">Обработчик звукового отклика или null для отключения канала.</param>
        /// <param name="hapticClass">Имя USS-класса тактильного отклика. Пустое имя отключает канал.</param>
        /// <param name="playHaptic">Обработчик тактильного отклика или null для отключения канала.</param>
        /// <exception cref="ArgumentNullException">Корень не передан.</exception>
        /// <exception cref="ObjectDisposedException">Привязка уже освобождена.</exception>
        public void Bind(VisualElement root, string audioClass = null, Action playAudio = null,
            string hapticClass = null, Action playHaptic = null)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ButtonFeedbackBinding));
            if (root == null)
                throw new ArgumentNullException(nameof(root));

            Unbind();
            var bindAudio = !string.IsNullOrEmpty(audioClass) && playAudio != null;
            var bindHaptics = !string.IsNullOrEmpty(hapticClass) && playHaptic != null;
            if (!bindAudio && !bindHaptics)
                return;

            _root = root;
            root.RegisterCallback<DetachFromPanelEvent>(OnRootDetached);
            root.Query<Button>().ForEach(button =>
            {
                var audio = bindAudio && button.ClassListContains(audioClass) ? playAudio : null;
                var haptics = bindHaptics && button.ClassListContains(hapticClass) ? playHaptic : null;
                if (audio == null && haptics == null)
                    return;

                Action playFeedback = null;
                playFeedback = () =>
                {
                    if (!_handlers.TryGetValue(button, out var current) || current != playFeedback ||
                        !button.enabledInHierarchy || (button != root && !root.Contains(button)))
                        return;

                    audio?.Invoke();
                    haptics?.Invoke();
                };

                _handlers.Add(button, playFeedback);
                button.clicked += playFeedback;
                button.RegisterCallback<DetachFromPanelEvent>(OnButtonDetached);
            });
        }

        /// <summary>Снимает все подписки. Повторный вызов безопасен.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            Unbind();
        }

        private void OnRootDetached(DetachFromPanelEvent evt)
        {
            if (evt.target == _root)
                Unbind();
        }

        private void OnButtonDetached(DetachFromPanelEvent evt)
        {
            if (evt.target is Button button && button == evt.currentTarget && _handlers.Remove(button, out var handler))
                Unsubscribe(button, handler);
        }

        private void Unbind()
        {
            _root?.UnregisterCallback<DetachFromPanelEvent>(OnRootDetached);
            _root = null;
            foreach (var (button, handler) in _handlers)
                Unsubscribe(button, handler);
            _handlers.Clear();
        }

        private void Unsubscribe(Button button, Action handler)
        {
            button.clicked -= handler;
            button.UnregisterCallback<DetachFromPanelEvent>(OnButtonDetached);
        }
    }
}
