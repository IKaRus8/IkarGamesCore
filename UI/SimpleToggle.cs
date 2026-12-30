using UniRx;
using UnityEngine;
using UnityEngine.UI;

namespace Core.UI
{
    [RequireComponent(typeof(Button))]
    public class SimpleToggle : SimpleButton
    {
        [SerializeField]
        private GameObject _activeState;

        [SerializeField]
        private GameObject _inactiveState;

        [SerializeField]
        private bool _toggleGroup; // если true — значит, им управляет группа

        [Tooltip("Можно ли вручную выключить этот тогл (например, повторным нажатием)")]
        [SerializeField]
        private bool _canDeactivateManually = true;

        public ReactiveProperty<bool> IsActive { get; private set; }
        public Subject<string> OnSelected { get; private set; }
        public string Id { get; private set; }

        protected override void Awake()
        {
            base.Awake();

            IsActive = new ReactiveProperty<bool>();
            OnSelected = new Subject<string>();

            Id = GetId();

            IsActive.Subscribe(ChangeState).AddTo(this);
        }

        public void SetState(bool state)
        {
            if (IsActive.Value == state)
            {
                return;
            }

            IsActive.Value = state;
        }

        public void MarkAsGroupToggle()
        {
            _toggleGroup = true;
        }

        public void SetCanDeactivateManually(bool canDeactivate)
        {
            _canDeactivateManually = canDeactivate;
        }

        protected override void OnClick()
        {
            // Если тоггл не в группе — просто переключаем вручную
            if (!_toggleGroup)
            {
                // Если уже активен и нельзя выключить вручную — ничего не делаем
                if (IsActive.Value && !_canDeactivateManually)
                {
                    return;
                }

                // Иначе просто переключаем
                SetState(!IsActive.Value);
            }

            // В любом случае уведомляем, что был выбран
            OnSelected.OnNext(Id);

            base.OnClick();
        }

        protected virtual string GetId()
        {
            return gameObject.GetEntityId().ToString();
        }

        private void ChangeState(bool state)
        {
            Debug.Log($"id {Id} State: {state}");

            _inactiveState.SetActive(!state);
            _activeState.SetActive(state);
        }
    }
}
