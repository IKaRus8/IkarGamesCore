using System;
using Core.Purchase;
using Core.Purchase.Interfaces;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Tests.EditMode
{
    public sealed class BuyButtonTests
    {
        [Test]
        public void InitializeUsesMappedSpriteNamesAndKeepsResourceIdWhenNoNameIsProvided()
        {
            var root = new GameObject("Buy button");
            try
            {
                var button = root.AddComponent<BuyButton>();
                var labelObject = new GameObject("Price label", typeof(RectTransform));
                labelObject.SetActive(false);
                labelObject.transform.SetParent(root.transform, false);
                var label = labelObject.AddComponent<TextMeshProUGUI>();
                using var serialized = new SerializedObject(button);
                serialized.FindProperty("_label").objectReferenceValue = label;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                var container = new DiContainer();
                container.BindInstance<IPurchaseService>(new AvailablePurchase());
                container.Inject(button);
                var price = new ResourcePrice(new[]
                {
                    new ResourceModel("material", "oak-wood", 2f),
                    new ResourceModel("material", "stone", 1f),
                });
                var product = new Product("tool", Array.Empty<IResourceModel>(), price);

                button.Initialize(product, null, null, id => id == "oak-wood" ? "Oak Cart" : null);
                Assert.That(label.text, Is.EqualTo(
                    "Buy <sprite name=\"Oak Cart\"> <color=white>2</color> + <sprite name=stone> <color=white>1</color>"));

                button.Initialize(product, null, null);
                Assert.That(label.text, Is.EqualTo(
                    "Buy <sprite name=oak-wood> <color=white>2</color> + <sprite name=stone> <color=white>1</color>"));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private sealed class AvailablePurchase : IPurchaseService
        {
            public PurchaseResult Check(IProduct product) => PurchaseResult.Success(product.Id);

            public PurchaseResult Buy(IProduct product) => throw new InvalidOperationException();
        }
    }
}
