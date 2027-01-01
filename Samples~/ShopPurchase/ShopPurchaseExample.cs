using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Core.Purchase;
using Core.Purchase.Interfaces;
using UnityEngine;
using UnityEngine.UIElements;

namespace IkarGames.Samples.ShopPurchase
{
    /// <summary>Команда покупки предложения, выбранного в момент нажатия.</summary>
    public readonly struct PurchaseCommand
    {
        /// <summary>Создаёт команду для указанного предложения.</summary>
        public PurchaseCommand(string productId) => ProductId = productId;

        /// <summary>Идентификатор предложения.</summary>
        public string ProductId { get; }
    }

    /// <summary>Связывает нативную кнопку предложения с подтверждением и операцией покупки.</summary>
    /// <remarks>
    /// Создавайте экземпляр на основном потоке Unity при создании экрана. Привязывайте предложение
    /// через <see cref="Bind"/> при показе и после повторного подключения кнопки к панели.
    /// При скрытии экрана вызовите <see cref="Unbind"/>, при уничтожении — <see cref="Dispose"/>.
    /// Снятие кнопки с панели автоматически отменяет её привязку.
    /// </remarks>
    public sealed class ShopPurchaseExample : IDisposable
    {
        private readonly Button _buyButton;
        private readonly IPurchaseService _purchases;
        private readonly Func<string, IProduct> _findProduct;
        private readonly Func<PurchaseCommand, CancellationToken, UniTask<bool>> _confirm;
        private readonly Action<PurchaseResult> _showResult;
        private CancellationTokenSource _pending;
        private string _productId;
        private bool _disposed;

        /// <summary>
        /// Принимает кнопку экрана, поиск предложения, подтверждение с токеном и локальный
        /// обработчик полного результата. Подтверждение завершается на основном потоке Unity
        /// и возвращает true только после согласия игрока.
        /// </summary>
        public ShopPurchaseExample(Button buyButton, IPurchaseService purchases, Func<string, IProduct> findProduct,
            Func<PurchaseCommand, CancellationToken, UniTask<bool>> confirm, Action<PurchaseResult> showResult)
        {
            _buyButton = buyButton;
            _purchases = purchases;
            _findProduct = findProduct;
            _confirm = confirm;
            _showResult = showResult;
            _buyButton.clicked += OnBuyClicked;
            _buyButton.RegisterCallback<DetachFromPanelEvent>(OnDetached);
        }

        /// <summary>Привязывает предложение и отменяет подтверждение предыдущей привязки.</summary>
        public void Bind(string productId)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ShopPurchaseExample));

            _productId = productId;
            CancelConfirmation();
        }

        /// <summary>Снимает привязку и отменяет её подтверждение.</summary>
        public void Unbind()
        {
            _productId = null;
            CancelConfirmation();
        }

        /// <summary>Снимает обработчики кнопки и завершает привязку.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _buyButton.clicked -= OnBuyClicked;
            _buyButton.UnregisterCallback<DetachFromPanelEvent>(OnDetached);
            Unbind();
        }

        private void OnBuyClicked()
        {
            if (_productId == null || _pending != null || !_buyButton.enabledInHierarchy)
                return;

            BuyAsync(new PurchaseCommand(_productId)).Forget(Debug.LogException);
        }

        private async UniTask BuyAsync(PurchaseCommand command)
        {
            using var operation = new CancellationTokenSource();
            _pending = operation;
            try
            {
                bool confirmed;
                try
                {
                    confirmed = await _confirm(command, operation.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (!confirmed || !IsCurrent(operation))
                    return;

                var product = _findProduct(command.ProductId);
                if (!IsCurrent(operation))
                    return;

                var result = _purchases.Buy(product);
                if (ReferenceEquals(_pending, operation))
                    _showResult(result);
            }
            finally
            {
                if (ReferenceEquals(_pending, operation))
                    _pending = null;
            }
        }

        private bool IsCurrent(CancellationTokenSource operation) =>
            ReferenceEquals(_pending, operation) && _buyButton.enabledInHierarchy;

        private void OnDetached(DetachFromPanelEvent _) => Unbind();

        private void CancelConfirmation()
        {
            var pending = _pending;
            _pending = null;
            pending?.Cancel();
        }
    }
}
