using System;
using Core.Currencies.Interfaces;

namespace Core.Currencies
{
    public class Currency : ICurrency
    {
        private readonly Balance _balance;

        public string Id { get; }
        public IReadOnlyValue<float> ValueRx => _balance;

        public Currency(string id, float startValue = 0)
        {
            Id = id;
            _balance = new Balance(startValue);
        }

        public void Add(float amount) => _balance.Set(_balance.Value + amount);

        public void Remove(float amount) => _balance.Set(Math.Max(0f, _balance.Value - amount));

        public bool IsEnough(float amount) => _balance.Value >= amount;

        internal IDisposable SubscribeToChanges(Action<float> onNext) => _balance.SubscribeToChanges(onNext);

        private sealed class Balance : IReadOnlyValue<float>
        {
            private event Action<float> Changed;

            public float Value { get; private set; }

            public Balance(float value) => Value = value;

            public void Set(float value)
            {
                if (Value.Equals(value))
                    return;

                Value = value;
                Changed?.Invoke(value);
            }

            public IDisposable Subscribe(IObserver<float> observer)
            {
                if (observer == null)
                    throw new ArgumentNullException(nameof(observer));

                observer.OnNext(Value);
                return SubscribeToChanges(observer.OnNext);
            }

            public IDisposable SubscribeToChanges(Action<float> onNext) => new Subscription(this, onNext);

            private sealed class Subscription : IDisposable
            {
                private readonly Balance _balance;
                private Action<float> _onNext;

                public Subscription(Balance balance, Action<float> onNext)
                {
                    _balance = balance;
                    _onNext = onNext;
                    _balance.Changed += Notify;
                }

                private void Notify(float value) => _onNext?.Invoke(value);

                public void Dispose()
                {
                    if (_onNext == null)
                        return;

                    _balance.Changed -= Notify;
                    _onNext = null;
                }
            }
        }
    }
}
