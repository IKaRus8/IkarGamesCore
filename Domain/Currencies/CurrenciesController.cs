using System;
using System.Collections.Generic;
using Core.Currencies.Interfaces;
using Core.Saves.Interfaces;

namespace Core.Currencies
{
    public class CurrenciesController : ICurrenciesController, IDisposable
    {
        private readonly ISaveService _saveService;
        private readonly Dictionary<string, Currency> _currencies = new();
        private bool _disposed;

        public CurrenciesController(ISaveService saveService)
        {
            _saveService = saveService;
        }

        /// <inheritdoc />
        public bool Uses(ISaveService saves) => ReferenceEquals(_saveService, saves);

        /// <inheritdoc />
        public bool TryAddCurrency(string id, float amount) => GetOrCreate(id).TryAdd(amount);

        public void RemoveCurrency(string id, float amount) => GetOrCreate(id).Remove(amount);

        public bool IsEnough(string id, float amount) => GetOrCreate(id).IsEnough(amount);

        public ICurrency GetCurrency(string id) => GetOrCreate(id);

        /// <inheritdoc />
        public bool TrySpend(string id, float amount, ISaveTransaction transaction)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CurrenciesController));

            if (!_saveService.IsPreparingChanges || transaction?.IsActiveFor(_saveService) != true)
                return false;

            var key = GetSaveKey(id);
            var wallet = _currencies.TryGetValue(id, out var cached) ? cached : ReadWallet(id, key);
            var current = wallet.ValueRx.Value;
            if (!Currency.TryGetBalanceAfterSpend(current, amount, out var remaining))
                return false;
            if (remaining.Equals(current))
                return true;

            bool Stage()
            {
                if (_disposed)
                    return false;

                _saveService.Set(key, remaining);
                return true;
            }

            void Accept()
            {
                if (_currencies.TryGetValue(id, out var known))
                    wallet = known;
                else
                    _currencies.Add(id, wallet);

                wallet.AcceptBalance(remaining);
            }

            return transaction.TryStage(key, Stage, Accept, onError => wallet.NotifyAcceptedBalance(remaining, onError));
        }

        private static string GetSaveKey(string id)
        {
            var key = "save." + id;
            if (string.Equals(key, "save.inventory", StringComparison.Ordinal))
                throw new ArgumentException($"Currency ID '{id}' uses the reserved save key '{key}'.", nameof(id));

            return key;
        }

        private Currency GetOrCreate(string id)
        {
            var key = GetSaveKey(id);
            if (_currencies.TryGetValue(id, out var currency))
                return currency;

            var created = ReadWallet(id, key);
            _currencies[id] = created;
            return created;
        }

        private Currency ReadWallet(string id, string key) =>
            new(id, _saveService.Get(key, 0f, includePreparedChanges: false), value =>
            {
                if (_saveService.IsPreparingChanges)
                    throw new InvalidOperationException("Cannot change a wallet directly during a save transaction.");
                if (!_disposed)
                    _saveService.Set(key, value);
            });

        public void Dispose() => _disposed = true;
    }
}
