using System;
using System.Collections.Generic;
using Core.Saves.Interfaces;

namespace Core.Currencies
{
    /// <summary>
    /// Подготовленные списания с кошельков одного сохранения. Передаётся контроллеру валют на время подготовки.
    /// </summary>
    public sealed class CurrencyReservation
    {
        private readonly ISaveService _saves;
        private readonly Dictionary<string, (Currency Wallet, float Balance)> _wallets = new(StringComparer.Ordinal);
        private bool _closed;

        internal CurrencyReservation(ISaveService saves) => _saves = saves;

        internal void EnsureOpen(ISaveService saves)
        {
            if (_closed)
                throw new InvalidOperationException("The currency reservation has closed.");
            if (!ReferenceEquals(saves, _saves))
                throw new ArgumentException("Purchase and currencies must use the same save service.", nameof(saves));
        }

        internal bool TrySpend(string key, Currency wallet, float amount)
        {
            var hasReservation = _wallets.TryGetValue(key, out var prepared);
            if (hasReservation && !ReferenceEquals(prepared.Wallet, wallet))
                throw new InvalidOperationException($"More than one wallet owns '{key}' in the purchase.");

            var balance = hasReservation ? prepared.Balance : wallet.ValueRx.Value;
            if (!Currency.TryGetBalanceAfterSpend(balance, amount, out var remaining))
                return false;
            if (remaining.Equals(balance))
                return true;

            if (!hasReservation)
                wallet.BeginReservation();
            _wallets[key] = (wallet, remaining);
            return true;
        }

        internal void Stage()
        {
            foreach (var change in _wallets)
                _saves.Set(change.Key, change.Value.Balance);
        }

        internal void Close() => _closed = true;

        internal void Apply()
        {
            foreach (var change in _wallets.Values)
                change.Wallet.CompleteReservation(change.Balance);
        }

        internal void Publish(Action<Exception> onError)
        {
            foreach (var change in _wallets.Values)
                change.Wallet.PublishReservedBalance(change.Balance, onError);
        }

        internal void Release()
        {
            foreach (var change in _wallets.Values)
                change.Wallet.ReleaseReservation();

            _wallets.Clear();
        }
    }
}
