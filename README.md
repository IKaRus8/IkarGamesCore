# IkarGames Core

`com.ikargames.core` provides shared gameplay services and Unity integrations. `Core.Domain` contains currencies, inventory, purchases, rewards, JSON saves, effects, and modifier calculations. `Core` supplies Unity adapters, Zenject installers, Addressables loading, lifetime management, and screen infrastructure. The package targets Unity `6000.7.1f1`.

## Install

Install Git and make it available on `PATH`. Import Zenject and DOTween into the Unity project before resolving the package. Use one installed copy of each dependency and remove any previous source copy of Core from the project when switching to the Git package. [Unity Git dependencies](https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/upm-git)

In `Packages/manifest.json`, merge the entries below into the existing `dependencies` and `scopedRegistries`. If `https://package.openupm.com` is already configured, add the scopes to that entry. OpenUPM resolves UniTask and UniRx. [Unity scoped registries](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-scoped-use.html)

```json
{
  "dependencies": {
    "com.ikargames.core": "https://github.com/IKaRus8/IkarGamesCore.git#v2.0.0",
    "com.unity.modules.audio": "1.0.0"
  },
  "scopedRegistries": [
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.cysharp.unitask", "com.neuecc.unirx"]
    }
  ]
}
```

With the registry in place, you can also use **Package Manager → Add package from git URL** and enter `https://github.com/IKaRus8/IkarGamesCore.git#v2.0.0`. The repository root contains [package.json](package.json), so the URL needs no `?path=` parameter.

## Dependencies

| Installed by | Dependency | Version or configuration |
| --- | --- | --- |
| Unity Package Manager via OpenUPM | `com.cysharp.unitask`, `com.neuecc.unirx` | `2.5.11`, `7.1.0` |
| Unity Package Manager | `com.unity.addressables`, `com.unity.nuget.newtonsoft-json`, `com.unity.ugui` | `4.2.0`, `3.2.2`, `2.7.0` |
| Unity built-in modules | `com.unity.modules.physics2d`, `com.unity.modules.uielements`, `com.unity.modules.unitywebrequestwww` | `1.0.0` each |
| Consumer project | Zenject | `9.1.0`, with the `Zenject` assembly |
| Consumer project | DOTween | `1.2.765`, including `Modules` and the `DOTween.Modules` assembly. Enable `com.unity.modules.audio` `1.0.0` when importing the DOTween Audio module. |
| Consumer project, for tests | `com.unity.test-framework` | `1.9.0` |

If your application uses assembly definitions, reference `Core` for Unity adapters and `Core.Domain` when you use its domain contracts or models. A project that uses purchases or rewards supplies its own handlers for its resource kinds and provides its item factory and JSON converters as needed.

## Resource types in v2

Define resource types as string constants in the consuming project. `IResourceModel.Type` and `InventoryItem.Type` are `string`. `ResourceModel` and `ChoiceReward` take a string type in their constructors. `IPurchaseCostHandler.SupportedTypes` and `IRewardHandler.SupportedTypes` return `IEnumerable<string>`. Handlers use ordinal, case-sensitive matching, and prices group rows by exact type and ID. For example, `Timber` and `timber` are distinct types. Each handler registry rejects null, empty, whitespace-only, and duplicate type registrations.

`PurchaseCostHandlers.CheckFormat` rejects a blank type as `InvalidCost` and an unregistered type as `UnsupportedCostType` before checking balances. A reward with a blank or unregistered type fails purchase validation as `UnsupportedReward` and is skipped by immediate grants. A choice needs a nonblank type and valid options. The service resolves handlers for the options.

`PendingRewardService` takes `IInventory` and `ISaveService` and keeps pending rewards in `save.inventory`. The entry has the reserved type `core.pending-reward`, while its `Reward` retains the consumer's resource type. Direct calls to `Add` reject blank resource types in the reward or its options. If your project stores numeric type discriminators, keep the mapping to string constants in your serialization code. Remove any `IPendingRewardImporter` implementation and binding when upgrading from v1. [Resource contract](Domain/Resources/Interfaces/IResourceModel.cs) · [Cost handlers](Domain/Purchase/PurchaseCostHandlers.cs) · [Reward service](Domain/Rewards/RewardService.cs) · [Pending rewards](Domain/Rewards/PendingRewardService.cs)

## Example

The v2.0.0 Edit Mode example wires custom currency and inventory handlers into purchases and rewards and checks balances, items, and pending rewards after reopening the save file. Use `PurchaseCostHandlers.CheckFormat` to validate price rows and grouped totals during catalog loading. `IPurchaseService.Check` also checks whether the player can pay. [v2.0.0 economy tests](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Tests/EditMode/CustomEconomyTests.cs)

`BuyButton.Initialize` accepts an optional function that maps resource IDs to TMP sprite names. The button uses the resource ID as the default sprite name. Use `SubscribeChanged` on `IModifierSystem<TStat>` to observe changes and dispose the subscription with its owner.

## Economy upgrade for the upcoming 3.0

This section describes the economy API in the current checkout. Use the published `v2.0.0` pin above for v2 consumers.

### Purchase and reward handlers

Replace `CanPay` and `TryPay` on `IPurchaseCostHandler` with `TryReserve(IResourceModel cost, PurchaseReservation reservation)`. Keep `IsValidCost` independent of the current balance. Call `PurchaseCostHandlers.CheckFormat(price, productId)` when loading a catalog. It validates the source rows and totals grouped by resource type and ID before any balance checks. [Cost handler contract](Domain/Purchase/Interfaces/IPurchaseCostHandler.cs)

The wallet and inventory handlers below use the same reservation as the other cost handlers. The examples use the `Timber` wallet and the `equipment.tool` consumable stack from the economy tests. [Economy tests](Tests/EditMode/CustomEconomyTests.cs)

```csharp
// Wallet handler with an ICurrenciesController field named _currencies.
public IEnumerable<string> SupportedTypes { get; } = new[] { "Timber" };
public bool IsValidCost(IResourceModel cost) => cost.Id == "wood";

public bool TryReserve(IResourceModel cost, PurchaseReservation reservation) =>
    _currencies.TryReserveSpend(cost.Id, cost.Amount, reservation.Currencies);
```

```csharp
// Inventory handler with an IInventory field named _inventory backed by Core.Inventory.Inventory.
public IEnumerable<string> SupportedTypes { get; } = new[] { "equipment.tool" };
public bool IsValidCost(IResourceModel cost) =>
    cost.Id == "hammer" && cost.Amount is >= 1 and <= 6 && cost.Amount % 1 == 0;

public bool TryReserve(IResourceModel cost, PurchaseReservation reservation) =>
    _inventory.TryGet<ToolItem>(cost.Id, out _) &&
    reservation.TryConsume(_inventory, cost.Id, (int)cost.Amount);
```

`ToolItem` is the project's `ConsumableInventoryItem` subtype. Bind the same `ISaveService` instance to purchases, every owner that reserves a cost, the reward and pending reward services, and the inventory that holds the items. This puts every staged change in the same preparation. [Save ownership check](Domain/Rewards/PendingRewardService.cs)

For a project-owned resource, use `reservation.Get<T>(key, defaultValue)` and `reservation.Set(key, value)` with a nonblank key outside the `save.` prefix. Reserve the full amount against the prepared balance and return `false` if it cannot be covered. Keep the reservation within the synchronous cost handler. Stage immutable values or copies and leave direct mutations and notifications to the owner after acceptance. [Reservation API](Domain/Purchase/PurchaseReservation.cs)

For direct debits outside a purchase, use `ICurrency.TrySpend` to spend the full amount or leave the balance unchanged. A currency reward handler should return `_currencies.GetCurrency(reward.Id).TryAdd(reward.Amount)` from `TryApplyReward` so a rejected credit remains pending. Both operations accept zero without a balance change. [Currency contract](Domain/Currencies/Interfaces/ICurrency.cs)

The actual balance change must equal the requested amount for a whole-unit operation. For a fractional operation, the allowed error is 0.001% of that operation's amount. A purchase uses the amount of one grouped `(Type, Id)` row per reservation. Different cost types that draw from the same wallet reserve separate amounts against its prepared balance. If every row in a price group uses whole units, its total must be exactly representable. A group containing fractional rows can round by at most 0.001% of its smallest source row, so grouping cannot absorb a small cost. [Currency reservation](Domain/Currencies/CurrencyReservation.cs) · [Price grouping](Domain/Purchase/ResourcePrice.cs)

### Purchase results and save services

`Check` and `Buy` share the same preparation. `Check` discards the prepared changes. On acceptance, `Buy` applies the payment and queues the rewards under one `TransactionId`, then publishes wallet changes and attempts `Flush`. `IsSuccess` and `TransactionId` report acceptance in memory even if a subscriber or `Flush` throws. If the logger also throws while reporting either failure, the purchase remains accepted, and a logging failure during notification leaves later subscribers and the flush attempt intact. Retry only `Flush` after a write failure. An outer `StageBatch` defers writing until a flush outside the group. [Purchase flow](Domain/Purchase/PurchaseService.cs) · [Purchase regression tests](Tests/EditMode/AtomicPurchaseTests.cs)

Custom `ISaveService` implementations must expose `IsPreparingChanges` and implement synchronous `TryStage(Func<bool>)`. During preparation, reads see staged writes. Preserve earlier pending values on `false` or exception, and retain the new writes for `Flush` only on `true`. Defer `Flush` during preparation, reject `Delete`, `DeleteAll`, and nested `TryStage`, and keep accepted writes pending if a flush fails. [Save contract](Domain/Saves/Interfaces/ISaveService.cs)

### Existing saves and JSON converters

Inventory and pending rewards still use `save.inventory`. The currency ID `inventory` is rejected before it can use that key. Existing wallet keys and supported v2 save data require no migration. Invalid saved currency amounts start at zero in memory and stay untouched on disk until a successful change is saved. [Currency storage](Domain/Currencies/CurrenciesController.cs)

Keep the v2 `InventoryItem` converter registered if it reads your custom items or legacy discriminators. A converter that handles the base `InventoryItem` type takes precedence over the built-in reader, so it must handle the ordinary and choice pending reward formats present in the same inventory. Without that converter, `JsonSaveStore` reads the standard `core.pending-reward` entry directly. [JSON save store](Domain/Saves/JsonSaveStore.cs) · [Save round-trip tests](Tests/EditMode/CustomEconomyTests.cs)

A custom `ResourceModel` converter can use a compact JSON format for ordinary rewards and for options inside a choice. The built-in pending reward reader selects `ChoiceReward` as the deserialization target when it sees an `Options` array, a nonblank string `Type`, an empty `Id`, and a numeric `Amount` of 1. A matching `ChoiceReward` converter can handle that shape. For a custom choice format without those markers, the reader selects `ResourceModel`. Your converter for that type must recognize the custom choice and return a `ChoiceReward`. You can also handle the entire pending entry in your `InventoryItem` converter. [Converter round-trip tests](Tests/EditMode/CustomEconomyTests.cs)

Verify the current checkout with the [standalone integration project](Documentation~/Integration~/README.md) and reopen a copy of a v2 save using your production converters.

## Run package tests

Add `"com.unity.test-framework": "1.9.0"` under `dependencies` and add `"com.ikargames.core"` to the top-level `testables` array in `Packages/manifest.json`.

```json
{
  "dependencies": {
    "com.unity.test-framework": "1.9.0"
  },
  "testables": ["com.ikargames.core"]
}
```

After Unity resolves and imports the package, initialize Addressables if this is a new project with no settings. Open **Window → Asset Management → Addressables → Groups** and select **Create Addressables Settings**. The default settings are sufficient for the package tests. For automated setup, create them before the test run with `AddressableAssetSettingsDefaultObject.GetSettings(true)`.

Open **Window → General → Test Runner**, select **EditMode**, and run `Core.Tests.EditMode`. [Unity project manifest](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-manifestPrj.html)

## Update or roll back

To update, change the `#v2.0.0` suffix to a published tag. Let Unity resolve the dependencies, verify the resolved revision in `Packages/packages-lock.json`, run the package tests, and exercise the affected application flows. Commit `Packages/manifest.json` and the Unity-generated `Packages/packages-lock.json` together.

When updating from `v1.0.0`, change the package pin and the consumer code together. Update resource and inventory models, handler registrations, and serialization adapters to the string contract. Then run the tests against the resolved v2 revision.

To roll back across this API change, restore `Packages/manifest.json`, `Packages/packages-lock.json`, and the matching consumer source and serialization adapters from the same working project revision. Restore matching plug-ins or assets if they changed with that revision. Reopen Unity and repeat the checks with a separate copy of data from before the update.
