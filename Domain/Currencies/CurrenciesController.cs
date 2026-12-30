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
        public bool TryAddCurrency(string id, float amount) => GetOrCreate(id).TryAdd(amount);

        public void RemoveCurrency(string id, float amount) => GetOrCreate(id).Remove(amount);

        public bool IsEnough(string id, float amount) => GetOrCreate(id).IsEnough(amount);

        public ICurrency GetCurrency(string id) => GetOrCreate(id);

        /// <inheritdoc />
        public bool TryReserveSpend(string id, float amount, CurrencyReservation reservation)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CurrenciesController));

            reservation.EnsureOpen(_saveService);
            return reservation.TrySpend(SaveKey(id), GetOrCreate(id), amount);
        }

        private static string SaveKey(string id) => ISaveService.CoreKeyPrefix + id;

        private Currency GetOrCreate(string id)
        {
            var key = SaveKey(id);
            if (string.Equals(key, ISaveService.InventoryKey, StringComparison.Ordinal))
                throw new ArgumentException($"Currency ID '{id}' uses the reserved save key '{key}'.", nameof(id));

            if (_currencies.TryGetValue(id, out var currency))
                return currency;

            var created = new Currency(id, _saveService.Get(key, 0f), value =>
            {
                if (_saveService.IsPreparingChanges)
                    throw new InvalidOperationException("Reserve wallet changes through the purchase during isolated preparation.");
                if (!_disposed)
                    _saveService.Set(key, value);
            });
            _currencies[id] = created;

            return created;
        }

        public void Dispose() => _disposed = true;
    }
}
