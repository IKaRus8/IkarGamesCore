using System;
using Core.Currencies.Interfaces;

namespace Core.Currencies
{
    public class Currency : ICurrency
    {
        private const double FractionalAmountRelativeTolerance = 1e-5;
        private readonly Balance _balance;

        public string Id { get; }
        public IReadOnlyValue<float> ValueRx => _balance;

        public Currency(string id, float startValue = 0)
        {
            Id = id;
            _balance = new Balance(IsValidAmount(startValue) ? startValue : 0f);
        }

        public void Add(float amount) => TryAdd(amount);

        public bool TryAdd(float amount)
        {
            if (!IsValidAmount(amount))
                return false;

            var current = _balance.Value;
            var next = (float)(current + amount);
            if (!HasAccurateSum(next, current, amount))
                return false;

            _balance.Set(next);
            return true;
        }

        public void Remove(float amount)
        {
            if (!IsValidAmount(amount))
                return;

            var current = _balance.Value;
            if (TryGetBalanceAfterSpend(current, Math.Min(amount, current), out var remaining))
                _balance.Set(remaining);
        }

        public bool IsEnough(float amount) => TryGetBalanceAfterSpend(_balance.Value, amount, out _);

        public bool TrySpend(float amount)
        {
            if (!TryGetBalanceAfterSpend(_balance.Value, amount, out var remaining))
                return false;

            _balance.Set(remaining);
            return true;
        }

        private static bool TryGetBalanceAfterSpend(float current, float amount, out float remaining)
        {
            remaining = current;
            if (!IsValidAmount(amount) || amount > current)
                return false;

            var next = (float)(current - amount);
            if (!HasAccurateSum(current, next, amount))
                return false;

            remaining = next;
            return true;
        }

        private static bool IsValidAmount(float amount) => float.IsFinite(amount) && amount >= 0f;

        private static bool HasAccurateSum(float sum, float balance, float amount)
        {
            if (!float.IsFinite(sum))
                return false;

            var larger = Math.Max(balance, amount);
            var smaller = Math.Min(balance, amount);
            if (smaller > (double)float.MaxValue - larger)
                return false;

            // Вычитаем больший операнд первым, чтобы не потерять меньший из-за округления.
            var error = Math.Abs((double)sum - larger - smaller);
            if (amount == Math.Truncate(amount))
                return error == 0d;

            return error <= amount * FractionalAmountRelativeTolerance;
        }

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
