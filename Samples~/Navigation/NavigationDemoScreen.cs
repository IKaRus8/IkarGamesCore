using System;
using System.Collections.Generic;
using System.Threading;
using Core.ResourceLoader;
using Core.ScreenManager.Interfaces;
using UnityEngine;
using UnityEngine.UIElements;

namespace IkarGames.Samples.Navigation
{
    /// <summary>Корневое представление префабов окна и попапа.</summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NavigationDemoScreen : MonoBehaviour, IBaseScreen
    {
        private readonly List<(Button Button, Action Action)> _actions = new();
        private Lifetime _lifetime;
        private VisualElement _card;
        private Label _status;

        internal CancellationToken Token => _lifetime.CancellationToken;

        internal void Bind(string title, string description)
        {
            // ShowAsync уже заменил PanelSettings. Привязываемся к актуальному дереву.
            var root = GetComponent<UIDocument>().rootVisualElement;
            _card = AddCard(root, title);
            _status = new Label(description) { name = "screen-status" };
            _status.style.whiteSpace = WhiteSpace.Normal;
            _card.Add(_status);
            _lifetime = new Lifetime();
        }

        internal void AddAction(string name, string text, Action action)
        {
            var button = new Button { name = name, text = text };
            button.clicked += action;
            _actions.Add((button, action));
            _card.Add(button);
        }

        internal void SetActionsEnabled(bool enabled)
        {
            foreach (var (button, _) in _actions)
            {
                button.SetEnabled(enabled);
            }
        }

        internal void SetStatus(string message) => _status.text = message;

        private void OnDisable()
        {
            foreach (var (button, action) in _actions)
            {
                button.clicked -= action;
            }

            _actions.Clear();
            _card?.RemoveFromHierarchy();
            _card = null;
            _lifetime?.Dispose();
            _lifetime = null;
        }

        internal static VisualElement AddCard(VisualElement root, string title)
        {
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;
            root.style.flexGrow = 1;
            var card = new VisualElement();
            card.style.width = 360;
            card.style.maxWidth = Length.Percent(95);
            card.style.paddingTop = 16;
            card.style.paddingBottom = 16;
            card.style.paddingLeft = 16;
            card.style.paddingRight = 16;
            card.style.backgroundColor = new Color(0.10f, 0.15f, 0.22f);
            card.style.color = Color.white;
            var heading = new Label(title);
            heading.style.fontSize = 21;
            heading.style.marginBottom = 8;
            card.Add(heading);
            root.Add(card);
            return card;
        }
    }
}
