using System;
using System.Linq;
using Core.Currencies;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Zenject;

namespace Core.UI
{
    public class BuyButton : SimpleButton
    {
        private IPurchaseService _purchaseService;
        private IProduct _product;
        private Action _buyCallback;
        private Action _notEnoughCallback;

        [Inject]
        private void Construct(IPurchaseService purchaseService)
        {
            _purchaseService = purchaseService;
        }

        public void Initialize(
            IProduct product,
            Action buyCallback,
            Action notEnoughCallback) =>
            Initialize(product, buyCallback, notEnoughCallback, resourceSpriteName: null);

        /// <summary>Показывает цену с именами TMP-спрайтов, выбранными проектом.</summary>
        /// <param name="product">Продукт для покупки.</param>
        /// <param name="buyCallback">Обработчик успешной покупки.</param>
        /// <param name="notEnoughCallback">Обработчик отказа в покупке.</param>
        /// <param name="resourceSpriteName">Сопоставляет ID ресурса с именем спрайта. Если имя отсутствует, используется ID.</param>
        public void Initialize(
            IProduct product,
            Action buyCallback,
            Action notEnoughCallback,
            Func<string, string> resourceSpriteName)
        {
            _notEnoughCallback = notEnoughCallback;
            _buyCallback = buyCallback;
            _product = product;

            SetPrice(_product, resourceSpriteName);
            OnClickCallback -= Buy;
            OnClickCallback += Buy;

            Show();
        }

        public void Show()
        {
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            gameObject.SetActive(false);
        }

        private void SetPrice(IProduct product, Func<string, string> resourceSpriteName)
        {
            if (product.Price is not ResourcePrice { Cost: { } cost } || cost.Any(row => row == null))
            {
                SetText("—");
                return;
            }

            var textColor = _purchaseService.Check(product).IsSuccess ? "white" : "red";
            var amounts = cost.Select(row =>
            {
                var spriteName = string.IsNullOrWhiteSpace(row.Id) ? null : resourceSpriteName?.Invoke(row.Id);
                var icon = string.IsNullOrWhiteSpace(spriteName)
                    ? CurrencyTMPIconHelper.IconById(row.Id)
                    : $"<sprite name=\"{spriteName}\">";
                return $"{icon} <color={textColor}>{row.Amount}</color>";
            });
            SetText(cost.Count == 0 ? "Buy" : $"Buy {string.Join(" + ", amounts)}");
        }

        private void Buy()
        {
            var result = _purchaseService.Buy(_product);

            if (result.IsSuccess)
            {
                _buyCallback?.Invoke();
            }
            else
            {
                _notEnoughCallback?.Invoke();
            }
        }
    }
}
