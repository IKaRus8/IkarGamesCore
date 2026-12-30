using System;
using Core.Currencies.Interfaces;
using Core.Resources;

namespace Core.Currencies
{
    public class Currency : ICurrency
    {
        private readonly Balance _balance;
        private readonly Action<float> _stageValue;
        private bool _reserved;

        public string Id { get; }
        public IReadOnlyValue<float> ValueRx => _balance;

        public Currency(string id, float startValue = 0) : this(id, startValue, null) { }

        internal Currency(string id, float startValue, Action<float> stageValue)
        {
            Id = id;
            _stageValue = stageValue;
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

            SetBalance(next);
            return true;
        }

        public void Remove(float amount)
        {
            if (!IsValidAmount(amount))
                return;

            var current = _balance.Value;
            if (TryGetBalanceAfterSpend(current, Math.Min(amount, current), out var remaining))
                SetBalance(remaining);
        }

        public bool IsEnough(float amount) => TryGetBalanceAfterSpend(_balance.Value, amount, out _);

        public bool TrySpend(float amount)
        {
            if (!TryGetBalanceAfterSpend(_balance.Value, amount, out var remaining))
                return false;

            SetBalance(remaining);
            return true;
        }

        internal static bool TryGetBalanceAfterSpend(float current, float amount, out float remaining)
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

            return error <= amount * ResourceModel.FractionalAmountRelativeTolerance;
        }

        private void SetBalance(float value)
        {
            if (_balance.Value.Equals(value))
                return;
            if (_reserved)
                throw new InvalidOperationException("Cannot change a wallet while its purchase is in progress.");

            _stageValue?.Invoke(value);
            _balance.SetValue(value);
            _balance.Publish(value);
        }

        internal void BeginReservation()
        {
            if (_reserved)
                throw new InvalidOperationException("The wallet already has an active purchase.");

            _reserved = true;
        }

        internal void CompleteReservation(float value) => _balance.SetValue(value);

        internal void PublishReservedBalance(float value, Action<Exception> onError) => _balance.Publish(value, onError);

        internal void ReleaseReservation() => _reserved = false;

        private sealed class Balance : IReadOnlyValue<float>
        {
            private event Action<float> Changed;

            public float Value { get; private set; }

            public Balance(float value) => Value = value;

            public void SetValue(float value) => Value = value;

            public void Publish(float value) => Changed?.Invoke(value);

            public void Publish(float value, Action<Exception> onError)
            {
                var changed = Changed;
                if (changed == null)
                    return;

                foreach (Action<float> notify in changed.GetInvocationList())
                {
                    try { notify(value); }
                    catch (Exception error) { onError(error); }
                }
            }

            public IDisposable Subscribe(IObserver<float> observer)
            {
                if (observer == null)
                    throw new ArgumentNullException(nameof(observer));

                observer.OnNext(Value);
                return new Subscription(this, observer.OnNext);
            }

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
