using System;
using System.Collections.Generic;
using System.Linq;
using UniRx;
using UnityEngine;

namespace Core.UI
{
    public class SimpleToggleGroup : MonoBehaviour
    {
        [SerializeField]
        private List<SimpleToggle> _toggles;
        [SerializeField]
        private bool _isMultiple;

        private List<SimpleToggle> _activeToggles;
        private Subject<IEnumerable<SimpleToggle>> _onSelectionChanged;

        public IObservable<IEnumerable<SimpleToggle>> OnSelectionChanged => _onSelectionChanged;

        private void Awake()
        {
            _activeToggles = new List<SimpleToggle>();
            _onSelectionChanged = new Subject<IEnumerable<SimpleToggle>>();
        }

        private void Start()
        {
            foreach (var toggle in _toggles)
            {
                SubscribeToToggle(toggle);
            }

            UpdateActiveList();
        }

        public void AddToggle(SimpleToggle toggle)
        {
            if (toggle == null || _toggles.Contains(toggle))
            {
                return;
            }

            _toggles.Add(toggle);

            SubscribeToToggle(toggle);
        }

        public void RemoveToggle(SimpleToggle toggle)
        {
            if (toggle == null || !_toggles.Contains(toggle))
            {
                return;
            }

            _toggles.Remove(toggle);
            _activeToggles.Remove(toggle);

            UpdateActiveList();
        }

        public IEnumerable<SimpleToggle> GetActiveToggles()
        {
            return _activeToggles;
        }

        public void SetActiveById(string id, bool state)
        {
            var toggle = _toggles.FirstOrDefault(t => t.Id == id);
            toggle?.SetState(state);
            UpdateActiveList();
        }

        private void SubscribeToToggle(SimpleToggle toggle)
        {
            toggle.OnSelected
                .Subscribe(OnToggleSelected)
                .AddTo(this);

            toggle.MarkAsGroupToggle();
        }

        private void OnToggleSelected(string id)
        {
            var toggle = _toggles.FirstOrDefault(t => t.Id == id);
            if (toggle == null)
            {
                return;
            }

            if (_isMultiple)
            {
                toggle.SetState(!toggle.IsActive.Value);
            }
            else
            {
                foreach (var t in _toggles)
                {
                    t.SetState(t == toggle);
                }
            }

            UpdateActiveList();
        }

        private void UpdateActiveList()
        {
            _activeToggles.Clear();
            _activeToggles.AddRange(_toggles.Where(t => t.IsActive.Value));
            _onSelectionChanged.OnNext(_activeToggles);
        }

        private void OnDestroy()
        {
            _onSelectionChanged.OnCompleted();
        }
    }
}