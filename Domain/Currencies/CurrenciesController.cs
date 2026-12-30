using System;
using System.Collections.Generic;
using Core.Currencies.Interfaces;
using Core.Events.Interfaces;
using Core.Saves.Interfaces;

namespace Core.Currencies
{
    /// <inheritdoc />
    /// <remarks>
    /// После освобождения контроллера обращение к кошелькам через него и попытки изменить
    /// баланс ранее выданных кошельков завершаются <see cref="ObjectDisposedException"/>.
    /// Последний принятый баланс выданного кошелька доступен для чтения.
    /// </remarks>
    public class CurrenciesController : ICurrenciesController, IDisposable
    {
        private readonly ISaveService _saveService;
        private readonly IEventBus _eventBus;
        private readonly Dictionary<string, Currency> _currencies = new();
        private bool _disposed;

        /// <summary>Создаёт контроллер кошельков для хранилища и общей шины событий.</summary>
        public CurrenciesController(ISaveService saveService, IEventBus eventBus)
        {
            _saveService = saveService;
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        }

        /// <inheritdoc />
        public bool Uses(ISaveService saves) => ReferenceEquals(_saveService, saves);

        /// <inheritdoc />
        public bool TryAddCurrency(string id, float amount) => GetOrCreate(id).TryAdd(amount);

        /// <inheritdoc />
        public void RemoveCurrency(string id, float amount) => GetOrCreate(id).Remove(amount);

        /// <inheritdoc />
        public bool IsEnough(string id, float amount) => GetOrCreate(id).IsEnough(amount);

        /// <inheritdoc />
        public ICurrency GetCurrency(string id) => GetOrCreate(id);

        /// <inheritdoc />
        public bool TrySpend(string id, float amount, ISaveTransaction transaction)
        {
            ThrowIfDisposed();

            if (!_saveService.IsPreparingChanges || transaction?.IsActiveFor(_saveService) != true)
                return false;

            var key = GetSaveKey(id);
            var wallet = _currencies.TryGetValue(id, out var cached) ? cached : ReadWallet(id, key);
            var current = wallet.Balance;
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

            return transaction.TryStage(key, Stage, Accept, _ => wallet.PublishBalance(remaining));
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
            ThrowIfDisposed();

            var key = GetSaveKey(id);
            if (_currencies.TryGetValue(id, out var currency))
                return currency;

            var created = ReadWallet(id, key);
            _currencies[id] = created;
            return created;
        }

        private Currency ReadWallet(string id, string key) =>
            new(id, _eventBus, _saveService.Get(key, 0f, includePreparedChanges: false), value =>
            {
                ThrowIfDisposed();
                if (_saveService.IsPreparingChanges)
                    throw new InvalidOperationException("Cannot change a wallet directly during a save transaction.");

                _saveService.Set(key, value);
            });

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(CurrenciesController));
        }

        /// <summary>Закрывает доступ к кошелькам и прекращает изменения ранее выданных балансов.</summary>
        public void Dispose() => _disposed = true;
    }
}
