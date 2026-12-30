using Core.Currencies.Interfaces;

namespace Core.Currencies
{
    /// <summary>Снимок изменения баланса кошелька после принятия операции.</summary>
    public readonly struct CurrencyBalanceChanged
    {
        /// <summary>Идентификатор валюты.</summary>
        public string CurrencyId { get; }

        /// <summary>Баланс на момент изменения. Актуальное значение доступно через <see cref="ICurrency.Balance"/>.</summary>
        public float Balance { get; }

        internal CurrencyBalanceChanged(string currencyId, float balance)
        {
            CurrencyId = currencyId;
            Balance = balance;
        }
    }
}
