using System;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Core.UI
{
    [RequireComponent(typeof(Button))]
    public class SimpleButton : MonoBehaviour
    {
        [SerializeField]
        private TMP_Text _label;

        protected Button _button;

        public event Action OnClickCallback;

        protected virtual void Awake()
        {
            _button = GetComponent<Button>();

            _button.onClick.AddListener(OnClick);
        }

        public void Show()
        {
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        public void SetText(string text)
        {
            _label.text = text;
        }

        protected virtual void OnClick()
        {
            OnClickCallback?.Invoke();

            ClickAwaiter().Forget();
        }

        protected virtual UniTask AditionalLogic()
        {
            return default;
        }

        private async UniTask ClickAwaiter()
        {
            _button.interactable = false;

            await AditionalLogic();

            _button.interactable = true;
        }
    }
}