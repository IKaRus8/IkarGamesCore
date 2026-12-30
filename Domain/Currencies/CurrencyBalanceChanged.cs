using System;
using Core.Currencies.Interfaces;

namespace Core.Currencies
{
    /// <summary>Снимок изменения баланса кошелька после принятия операции.</summary>
    public readonly struct CurrencyBalanceChanged
    {
        /// <summary>Идентификатор экземпляра изменившегося кошелька.</summary>
        public Guid OwnerId { get; }

        /// <summary>Идентификатор валюты.</summary>
        public string CurrencyId { get; }

        /// <summary>Баланс на момент изменения. Актуальное значение доступно через <see cref="ICurrency.Balance"/>.</summary>
        public float Balance { get; }

        internal CurrencyBalanceChanged(Guid ownerId, string currencyId, float balance)
        {
            OwnerId = ownerId;
            CurrencyId = currencyId;
            Balance = balance;
        }
    }
}
