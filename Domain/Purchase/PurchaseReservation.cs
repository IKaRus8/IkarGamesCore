using System;
using Core.Currencies;
using Core.Inventory.Interfaces;
using Core.Saves.Interfaces;
using InventoryStore = Core.Inventory.Inventory;

namespace Core.Purchase
{
    /// <summary>
    /// Подготовленные расходы в одном сохранении. Действует только в синхронном вызове обработчика цены.
    /// </summary>
    public sealed class PurchaseReservation
    {
        private readonly ISaveService _saves;
        private bool _closed;

        /// <summary>Передаётся контроллеру валют для подготовки списания с принадлежащего ему кошелька.</summary>
        public CurrencyReservation Currencies { get; }

        internal PurchaseReservation(ISaveService saves)
        {
            _saves = saves;
            Currencies = new CurrencyReservation(saves);
        }

        /// <summary>Читает собственный ключ проекта с учётом уже подготовленных расходов. Префикс save. занят Core.</summary>
        public T Get<T>(string key, T defaultValue = default)
        {
            EnsureProjectKey(key);
            return _saves.Get(key, defaultValue);
        }

        /// <summary>
        /// Готовит новое значение ресурса по собственному ключу проекта.
        /// Передавайте неизменяемое значение или копию, не изменяя полученный через Get объект.
        /// </summary>
        public void Set<T>(string key, T value)
        {
            EnsureProjectKey(key);
            _saves.Set(key, value);
        }

        /// <summary>
        /// Резервирует списание расходуемого предмета из штатного инвентаря Core в общем сохранении покупки.
        /// Другие владельцы могут подготовить собственное значение через Get и Set.
        /// </summary>
        public bool TryConsume(IInventory inventory, string id, int amount)
        {
            EnsureOpen();
            if (inventory is not InventoryStore store)
                throw new ArgumentException("Register a Core inventory or reserve a project resource via the purchase save.", nameof(inventory));

            store.EnsureSaveService(_saves);
            return store.TryConsume(id, amount);
        }

        internal void Close()
        {
            _closed = true;
            Currencies.Close();
        }

        private void EnsureProjectKey(string key)
        {
            EnsureOpen();
            if (string.IsNullOrWhiteSpace(key) || key.StartsWith(ISaveService.CoreKeyPrefix, StringComparison.Ordinal))
                throw new ArgumentException("Use a non-blank project save key outside the Core namespace.", nameof(key));
        }

        private void EnsureOpen()
        {
            if (_closed)
                throw new InvalidOperationException("The purchase reservation has closed.");
        }
    }
}
