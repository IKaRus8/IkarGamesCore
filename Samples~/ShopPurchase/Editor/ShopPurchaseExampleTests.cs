using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Core.Currencies;
using Core.Events;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
using Core.Rewards.Interfaces;
using Core.Saves;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using InventoryStore = Core.Inventory.Inventory;

namespace IkarGames.Samples.ShopPurchase.Tests
{
    public sealed class ShopPurchaseExampleTests
    {
        private const string Gold = "gold";
        private const string Offer = "offer";
        private const string OtherOffer = "other-offer";
        private const string MissingOffer = "missing";
        private const string CurrencyType = "currency";
        private string _saveFolder;
        private ButtonTestWindow _window;
        private Button _button;
        private EventBus _events;
        private CurrenciesController _currencies;
        private PendingRewardService _pendingRewards;
        private CurrencyHandler _handler;
        private Func<ShopPurchaseExample> _createExample;
        private ShopPurchaseExample _example;
        private Func<PurchaseCommand, CancellationToken, UniTask<bool>> _confirm;
        private List<PurchaseResult> _results;

        [SetUp]
        public void SetUp()
        {
            _saveFolder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            var saves = new JsonSaveStore(Path.Combine(_saveFolder, "save.json"));
            _events = new EventBus();
            _currencies = new CurrenciesController(saves, _events);
            Assert.That(_currencies.TryAddCurrency(Gold, 10f), Is.True);
            _pendingRewards = new PendingRewardService(new InventoryStore(saves), saves);
            _handler = new CurrencyHandler(_currencies);
            var rewards = new RewardService(new List<IRewardHandler> { _handler }, _pendingRewards, saves);
            var purchases = new PurchaseService(new PurchaseCostHandlers(new[] { _handler }), rewards, _pendingRewards, saves);
            var catalog = new Dictionary<string, IProduct>
            {
                [Offer] = Product(Offer, 4),
                [OtherOffer] = Product(OtherOffer, 6),
                ["too-expensive"] = Product("too-expensive", 15)
            };

            _window = ScriptableObject.CreateInstance<ButtonTestWindow>();
            _window.ShowUtility();
            _button = new Button { text = "Buy" };
            _window.rootVisualElement.Add(_button);
            _results = new List<PurchaseResult>();
            _confirm = (_, _) => UniTask.FromResult(true);
            _createExample = () => new ShopPurchaseExample(_button, purchases, id => catalog.GetValueOrDefault(id),
                (command, token) => _confirm(command, token), _results.Add);
            _example = _createExample();
            _example.Bind(Offer);
        }

        [TearDown]
        public void TearDown()
        {
            _example?.Dispose();
            _window?.Close();
            _currencies?.Dispose();
            _events?.Dispose();
            if (_saveFolder != null)
                Directory.Delete(_saveFolder, recursive: true);
        }

        [UnityTest]
        public IEnumerator OnePurchaseReturnsFullReceiptAfterConfirmation()
        {
            var confirmation = new UniTaskCompletionSource<bool>();
            var commands = new List<string>();
            _confirm = (command, _) =>
            {
                commands.Add(command.ProductId);
                return confirmation.Task;
            };

            Submit(_button);
            Submit(_button);

            Assert.That(commands, Is.EqualTo(new[] { Offer }));
            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));
            Assert.That(_pendingRewards.GetPendingRewards(), Is.Empty);

            confirmation.TrySetResult(true);
            yield return null;

            var result = _results.Single();
            Assert.That(result.Reason, Is.EqualTo(PurchaseResultReason.Success));
            Assert.That(result.ProductId, Is.EqualTo(Offer));
            Assert.That(result.ResourceId, Is.Null);
            Assert.That(result.TransactionId, Is.Not.Null.And.Not.Empty);
            Assert.That(_pendingRewards.GetPendingRewards().Single().Source, Is.EqualTo(result.TransactionId));
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [Test]
        public void InsufficientFundsAndUnavailableProductRetainDifferentDomainResults()
        {
            _example.Bind("too-expensive");
            Submit(_button);
            _example.Bind(MissingOffer);
            Submit(_button);

            Assert.That(_results, Has.Count.EqualTo(2));
            var insufficient = _results[0];
            Assert.That(insufficient.Reason, Is.EqualTo(PurchaseResultReason.NotEnoughResources));
            Assert.That(insufficient.ProductId, Is.EqualTo("too-expensive"));
            Assert.That(insufficient.ResourceId, Is.EqualTo(Gold));
            Assert.That(insufficient.TransactionId, Is.Null);
            var unavailable = _results[1];
            Assert.That(unavailable.Reason, Is.EqualTo(PurchaseResultReason.ProductIsNull));
            Assert.That(unavailable.ProductId, Is.Null);
            Assert.That(unavailable.ResourceId, Is.Null);
            Assert.That(unavailable.TransactionId, Is.Null);
            Assert.That(Balance, Is.EqualTo(10f));
            Assert.That(_pendingRewards.GetPendingRewards(), Is.Empty);
        }

        [Test]
        public void CancelledConfirmationAllowsRetry()
        {
            _confirm = (_, _) => UniTask.FromCanceled<bool>(new CancellationToken(canceled: true));
            Submit(_button);

            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));
            _confirm = (_, _) => UniTask.FromResult(true);
            Submit(_button);

            Assert.That(_results.Single().IsSuccess, Is.True);
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [Test]
        public void DeclinedConfirmationDoesNotSpendAndAllowsRetry()
        {
            _confirm = (_, _) => UniTask.FromResult(false);
            Submit(_button);

            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));
            _confirm = (_, _) => UniTask.FromResult(true);
            Submit(_button);

            Assert.That(_results.Single().IsSuccess, Is.True);
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ErrorAllowsRetryWithoutAReplacementResult(bool failInPurchase)
        {
            const string message = "sample purchase failed";
            var failure = new InvalidOperationException(message);
            if (failInPurchase)
                _handler.ResolveError = failure;
            else
                _confirm = (_, _) => UniTask.FromException<bool>(failure);

            LogAssert.Expect(LogType.Exception, new Regex(message));
            Submit(_button);

            Assert.That(_results, Is.Empty);
            Assert.That(_pendingRewards.GetPendingRewards(), Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));
            _handler.ResolveError = null;
            _confirm = (_, _) => UniTask.FromResult(true);
            Submit(_button);

            Assert.That(_results.Single().IsSuccess, Is.True);
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [UnityTest]
        public IEnumerator RebindCancelsOldConfirmationAndOnlyCurrentOfferPurchases()
        {
            var stale = new UniTaskCompletionSource<bool>();
            var current = new UniTaskCompletionSource<bool>();
            var commands = new List<string>();
            var previousToken = CancellationToken.None;
            _confirm = (command, token) =>
            {
                commands.Add(command.ProductId);
                if (command.ProductId != Offer)
                    return current.Task;

                previousToken = token;
                return stale.Task;
            };
            Submit(_button);
            _example.Bind(OtherOffer);
            _example.Bind(OtherOffer);
            Assert.That(previousToken.IsCancellationRequested, Is.True);
            Submit(_button);

            stale.TrySetResult(true);
            yield return null;

            Submit(_button);
            Assert.That(commands, Is.EqualTo(new[] { Offer, OtherOffer }));
            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));

            current.TrySetResult(true);
            yield return null;

            Assert.That(_results.Single().ProductId, Is.EqualTo(OtherOffer));
            Assert.That(Balance, Is.EqualTo(4f));
        }

        [Test]
        public void RebindingDuringBuyDoesNotSendOldResultToCurrentView()
        {
            using (_events.Subscribe<CurrencyBalanceChanged>(_ => _example.Bind(OtherOffer)))
                Submit(_button);

            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(6f));
            Assert.That(_pendingRewards.GetPendingRewards().Single().Source, Is.Not.Null.And.Not.Empty);
            Submit(_button);

            Assert.That(_results.Single().ProductId, Is.EqualTo(OtherOffer));
            Assert.That(Balance, Is.Zero);
        }

        [UnityTest]
        public IEnumerator DetachCancelsConfirmationAndRequiresNewBinding()
        {
            var confirmation = new UniTaskCompletionSource<bool>();
            var previousToken = CancellationToken.None;
            _confirm = (_, token) =>
            {
                previousToken = token;
                return confirmation.Task;
            };
            Submit(_button);
            _button.RemoveFromHierarchy();
            Assert.That(previousToken.IsCancellationRequested, Is.True);
            _window.rootVisualElement.Add(_button);

            confirmation.TrySetResult(true);
            yield return null;

            _confirm = (_, _) => UniTask.FromResult(true);
            Submit(_button);
            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));

            _example.Bind(Offer);
            Submit(_button);

            Assert.That(_results.Single().IsSuccess, Is.True);
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [UnityTest]
        public IEnumerator DisabledButtonDoesNotCommitPendingPurchase()
        {
            var confirmation = new UniTaskCompletionSource<bool>();
            _confirm = (_, _) => confirmation.Task;
            Submit(_button);
            _button.SetEnabled(false);

            confirmation.TrySetResult(true);
            yield return null;

            Assert.That(_results, Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));
            _confirm = (_, _) => UniTask.FromResult(true);
            _button.SetEnabled(true);
            Submit(_button);

            Assert.That(_results.Single().IsSuccess, Is.True);
            Assert.That(Balance, Is.EqualTo(6f));
        }

        [UnityTest]
        public IEnumerator DisposeCancelsConfirmationAndLeavesButtonReadyForNewBinding()
        {
            var confirmation = new UniTaskCompletionSource<bool>();
            var commands = new List<string>();
            var previousToken = CancellationToken.None;
            _confirm = (command, token) =>
            {
                commands.Add(command.ProductId);
                previousToken = token;
                return confirmation.Task;
            };
            Submit(_button);
            var panel = _button.panel;

            _example.Dispose();
            Assert.That(previousToken.IsCancellationRequested, Is.True);
            Assert.That(_button.panel, Is.SameAs(panel));
            Submit(_button);
            Assert.That(commands, Is.EqualTo(new[] { Offer }));

            _example = _createExample();
            _example.Bind(OtherOffer);
            _confirm = (command, _) =>
            {
                commands.Add(command.ProductId);
                return UniTask.FromResult(true);
            };
            Assert.That(confirmation.TrySetResult(true), Is.True);
            yield return null;

            Assert.That(_results, Is.Empty);
            Assert.That(_pendingRewards.GetPendingRewards(), Is.Empty);
            Assert.That(Balance, Is.EqualTo(10f));

            Submit(_button);

            Assert.That(commands, Is.EqualTo(new[] { Offer, OtherOffer }));
            Assert.That(_results.Single().ProductId, Is.EqualTo(OtherOffer));
            Assert.That(_pendingRewards.GetPendingRewards().Count, Is.EqualTo(1));
            Assert.That(Balance, Is.EqualTo(4f));
        }

        private float Balance => _currencies.GetCurrency(Gold).Balance;

        private static IProduct Product(string id, float price) =>
            new Product(id, new[] { new ResourceModel(CurrencyType, "gems", 1) },
                new ResourcePrice(new[] { new ResourceModel(CurrencyType, Gold, price) }));

        private static void Submit(VisualElement element)
        {
            Assert.That(element.panel, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
        }

        private sealed class ButtonTestWindow : EditorWindow
        {
        }

        private sealed class CurrencyHandler : IPurchaseCostHandler, IRewardHandler
        {
            private readonly CurrenciesController _currencies;
            public Exception ResolveError { get; set; }
            public IEnumerable<string> SupportedTypes { get; } = new[] { CurrencyType };

            public CurrencyHandler(CurrenciesController currencies) => _currencies = currencies;

            public bool IsValidCost(IResourceModel cost) => true;

            public PurchaseSource Resolve(string type, string id)
            {
                if (ResolveError != null)
                    throw ResolveError;

                return PurchaseSource.Currency(_currencies, id);
            }

            public RewardAvailability CheckReward(IResourceModel reward, Func<string, bool> isAssigned = null) =>
                RewardAvailability.Available;

            public bool TryApplyReward(IResourceModel reward) => _currencies.TryAddCurrency(reward.Id, reward.Amount);
        }
    }
}
