using System;
using Core.Currencies.Interfaces;
using Core.Events.Interfaces;
using Core.Resources;

namespace Core.Currencies
{
    /// <inheritdoc />
    public class Currency : ICurrency
    {
        private readonly IEventBus _eventBus;
        private readonly Action<float> _stageValue;

        /// <inheritdoc />
        public Guid OwnerId { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public string Id { get; }

        /// <inheritdoc />
        public float Balance { get; private set; }

        /// <summary>Создаёт самостоятельный кошелёк с указанным начальным балансом и общей шиной событий.</summary>
        public Currency(string id, IEventBus eventBus, float startValue = 0) : this(id, eventBus, startValue, null) { }

        internal Currency(string id, IEventBus eventBus, float startValue, Action<float> stageValue)
        {
            Id = id;
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _stageValue = stageValue;
            Balance = IsValidAmount(startValue) ? startValue : 0f;
        }

        /// <inheritdoc />
        public bool TryAdd(float amount)
        {
            if (!IsValidAmount(amount))
                return false;

            var current = Balance;
            var next = (float)(current + amount);
            if (!HasAccurateSum(next, current, amount))
                return false;

            SetBalance(next);
            return true;
        }

        /// <inheritdoc />
        public void Remove(float amount)
        {
            if (!IsValidAmount(amount))
                return;

            var current = Balance;
            if (TryGetBalanceAfterSpend(current, Math.Min(amount, current), out var remaining))
                SetBalance(remaining);
        }

        /// <inheritdoc />
        public bool IsEnough(float amount) => TryGetBalanceAfterSpend(Balance, amount, out _);

        /// <inheritdoc />
        public bool TrySpend(float amount)
        {
            if (!TryGetBalanceAfterSpend(Balance, amount, out var remaining))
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

            return ResourceAmount.IsWithinFractionalTolerance(error, amount);
        }

        private void SetBalance(float value)
        {
            if (Balance.Equals(value))
                return;

            _stageValue?.Invoke(value);
            AcceptBalance(value);
            PublishBalance(value);
        }

        internal void AcceptBalance(float value) => Balance = value;

        internal void PublishBalance(float value) =>
            _eventBus.Publish(new CurrencyBalanceChanged(OwnerId, Id, value));
    }
}
