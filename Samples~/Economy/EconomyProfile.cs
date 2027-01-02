using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.Events;
using Core.Events.Interfaces;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves;

[assembly: InternalsVisibleTo("IkarGames.Samples.Economy.Tests")]

namespace IkarGames.Samples.Economy
{
    internal sealed class EconomyProfile : IDisposable
    {
        internal const string CoinId = "sample.economy.coins";
        internal const int Price = 25;

        private const string InitializedKey = "sample.economy.initialized";
        private const string CoinType = "sample.currency";

        private readonly JsonSaveStore _saves;
        private readonly EventBus _events;
        private readonly CurrenciesController _currencies;
        private readonly ICurrency _wallet;
        private readonly IPurchaseService _purchases;
        private readonly IRewardService _rewards;
        private readonly IProduct _offer;

        internal IEventBus Events => _events;
        internal float Balance => _wallet.Balance;
        internal string SaveError { get; private set; }

        internal EconomyProfile(string path)
        {
            _saves = new JsonSaveStore(path);
            _events = new EventBus();
            _currencies = new CurrenciesController(_saves, Events);

            try
            {
                _wallet = _currencies.GetCurrency(CoinId);
                var pending = new PendingRewardService(new Core.Inventory.Inventory(_saves), _saves);
                var coins = new CoinHandler(_currencies);
                _rewards = new RewardService(new List<IRewardHandler> { coins }, pending, _saves);
                _purchases = new PurchaseService(new PurchaseCostHandlers(new[] { coins }), _rewards, pending, _saves);

                var choice = new ChoiceReward("sample.choice", new[] { Coins(10), Coins(20) });
                _offer = new Product("sample.economy.offer", new IResourceModel[] { choice },
                    new ResourcePrice(new[] { Coins(Price) }));

                if (!_saves.Exists(InitializedKey))
                {
                    if (!_wallet.TryAdd(100))
                        throw new InvalidOperationException("Could not set the initial coin balance.");

                    _saves.Set(InitializedKey, true);
                    TrySave();
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal IReadOnlyList<PendingReward> ReadPendingRewards() => _rewards.GetPendingRewards();

        internal PurchaseResult Buy()
        {
            RequireSaved();
            var result = _purchases.Buy(_offer);
            if (result.IsSuccess)
                SaveAndNotify();

            return result;
        }

        internal bool TryClaimReward(string claimId, int optionIndex)
        {
            RequireSaved();
            if (!_rewards.TryClaimReward(claimId, optionIndex))
                return false;

            SaveAndNotify();
            return true;
        }

        internal bool TrySave()
        {
            try
            {
                _saves.Flush();
                SaveError = null;
                return true;
            }
            catch (Exception error)
            {
                SaveError = error.Message;
                return false;
            }
        }

        private void SaveAndNotify()
        {
            // Сервисы могли принять действие, даже если их Flush завершился ошибкой.
            // Повторяем только запись. Шина сообщает об актуальной очереди после завершения операции.
            TrySave();
            Events.Publish(new PendingRewardsChanged());
        }

        private void RequireSaved()
        {
            if (SaveError != null)
                throw new InvalidOperationException("Retry saving the accepted changes first.");
        }

        public void Dispose()
        {
            _currencies.Dispose();
            _events.Dispose();
        }

        private static ResourceModel Coins(int amount) => new(CoinType, CoinId, amount);

        internal readonly struct PendingRewardsChanged
        {
        }

        private sealed class CoinHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly ICurrenciesController _currencies;

            internal CoinHandler(ICurrenciesController currencies) => _currencies = currencies;

            public IEnumerable<string> SupportedTypes { get; } = new[] { CoinType };

            public bool IsValidCost(IResourceModel cost) =>
                ResourcePrice.IsValidCost(cost) && cost.Type == CoinType && cost.Id == CoinId;

            public PurchaseSource Resolve(string type, string id) =>
                type == CoinType && id == CoinId ? PurchaseSource.Currency(_currencies, id) : null;

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                IsValidCost(reward) ? RewardAvailability.Available : RewardAvailability.Invalid;

            public bool TryApplyReward(IResourceModel reward) =>
                CheckReward(reward) == RewardAvailability.Available && _currencies.TryAddCurrency(reward.Id, reward.Amount);
        }
    }
}
