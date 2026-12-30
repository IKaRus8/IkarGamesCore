using System;
using System.Collections.Generic;
using Core.Currencies.Interfaces;
using Core.Inventory;
using Core.Inventory.Interfaces;
using Core.Saves.Interfaces;

namespace Core.Purchase
{
    /// <summary>Источник списания, выбранный обработчиком цены.</summary>
    public abstract class PurchaseSource
    {
        private PurchaseSource(string id) => Id = id;

        /// <summary>Указывает кошелёк по его фактическому ID в контроллере валют.</summary>
        public static PurchaseSource Currency(ICurrenciesController currencies, string id) =>
            new CurrencySource(currencies ?? throw new ArgumentNullException(nameof(currencies)), RequireId(id));

        /// <summary>Указывает расходуемый предмет по его фактическому ID и ожидаемому типу.</summary>
        public static PurchaseSource Item<TItem>(IInventory inventory, string id, string expectedType = null)
            where TItem : ConsumableInventoryItem =>
            new ItemSource<TItem>(inventory ?? throw new ArgumentNullException(nameof(inventory)), RequireId(id), expectedType);

        /// <summary>
        /// Указывает ключ сохранения проекта. Функция возвращает результат списания всей суммы и новое значение.
        /// Она не изменяет входное значение, сохранение и другие объекты и не отправляет уведомления.
        /// Алиасы одного ключа используют одинаковое правило и начальное значение.
        /// </summary>
        public static PurchaseSource Project<T>(string key, Func<T, float, (bool Success, T Remaining)> calculate,
            T defaultValue = default)
        {
            if (string.IsNullOrWhiteSpace(key) || key.StartsWith("save.", StringComparison.Ordinal))
                throw new ArgumentException("Use a non-blank project save key outside the Core namespace.", nameof(key));

            return new ProjectSource<T>(key, calculate ?? throw new ArgumentNullException(nameof(calculate)), defaultValue);
        }

        internal enum SourceKind { Currency, Item, Project }

        internal string Id { get; }
        internal abstract SourceKind Kind { get; }
        internal virtual ISaveParticipant Participant => null;
        internal virtual bool IsCompatibleWith(PurchaseSource source) => ReferenceEquals(Participant, source.Participant);
        internal virtual bool IsValidAmount(float amount) => true;
        internal virtual bool MatchesItem() => true;
        internal abstract Func<ISaveTransaction, bool> Prepare(ISaveService saves, float amount);

        private static string RequireId(string id) => string.IsNullOrWhiteSpace(id)
            ? throw new ArgumentException("Use a non-blank resource ID.", nameof(id))
            : id;

        private sealed class CurrencySource : PurchaseSource
        {
            private readonly ICurrenciesController _currencies;

            internal CurrencySource(ICurrenciesController currencies, string id) : base(id) => _currencies = currencies;

            internal override SourceKind Kind => SourceKind.Currency;
            internal override ISaveParticipant Participant => _currencies;

            internal override Func<ISaveTransaction, bool> Prepare(ISaveService saves, float amount) =>
                _currencies.IsEnough(Id, amount) ? transaction => _currencies.TrySpend(Id, amount, transaction) : null;
        }

        private sealed class ItemSource<TItem> : PurchaseSource where TItem : ConsumableInventoryItem
        {
            private readonly IInventory _inventory;
            private readonly string _expectedType;

            internal ItemSource(IInventory inventory, string id, string expectedType) : base(id)
            {
                _inventory = inventory;
                _expectedType = expectedType;
            }

            internal override SourceKind Kind => SourceKind.Item;
            internal override ISaveParticipant Participant => _inventory;
            internal override bool IsValidAmount(float amount) => (double)amount <= int.MaxValue && amount % 1 == 0;
            internal override bool MatchesItem() => _inventory.TryGet<TItem>(Id, out var item) &&
                                                     (_expectedType == null || item.Type == _expectedType);

            internal override Func<ISaveTransaction, bool> Prepare(ISaveService saves, float amount) =>
                _inventory.CanConsume(Id, (int)amount) ? _ => _inventory.TryConsume(Id, (int)amount) : null;
        }

        private sealed class ProjectSource<T> : PurchaseSource
        {
            private readonly Func<T, float, (bool Success, T Remaining)> _calculate;
            private readonly T _defaultValue;

            internal ProjectSource(string key, Func<T, float, (bool Success, T Remaining)> calculate, T defaultValue) : base(key)
            {
                _calculate = calculate;
                _defaultValue = defaultValue;
            }

            internal override SourceKind Kind => SourceKind.Project;
            internal override bool IsCompatibleWith(PurchaseSource source) => source is ProjectSource<T> other &&
                _calculate.Equals(other._calculate) && EqualityComparer<T>.Default.Equals(_defaultValue, other._defaultValue);

            internal override Func<ISaveTransaction, bool> Prepare(ISaveService saves, float amount)
            {
                var (success, remaining) = _calculate(saves.Get(Id, _defaultValue), amount);
                if (!success)
                    return null;

                return _ =>
                {
                    saves.Set(Id, remaining);
                    return true;
                };
            }
        }
    }
}
