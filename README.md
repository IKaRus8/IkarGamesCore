# IkarGames Core

`com.ikargames.core` provides shared gameplay services and Unity integrations. The package includes domain APIs for currencies, inventory, purchases, rewards, JSON saves, effects, and modifiers, alongside Unity modules for Zenject, Addressables, resource lifetimes, and screens. The package targets Unity `6000.7.1f1`.

[Install](#install) · [Upgrade from v2](#upgrade-from-v2) · [Reusable services](Documentation~/Services.md) · [Resources and pools](#addressable-resources-and-pools) · [Purchase button](#ui-toolkit-purchase-sample) · [Economy and Rewards](#economy-and-rewards-sample) · [UI Toolkit Navigation](#ui-toolkit-navigation-sample)

## Install

Import one configured copy of Extenject 9.2.0 into the Unity project before resolving Core. Use a distribution with the `Zenject` assembly and `Zenject-usage.dll` and keep `ZEN_SIGNALS_ADD_UNIRX` disabled.

Use one `com.ikargames.core` entry in `Packages/manifest.json`. To use the current local checkout, set the entry to `file:D:/Work/Projects/IkarGamesCore`. Remove any previous source copy of Core from `Assets` when switching to the package.

For a published commit, install Git, make it available on `PATH`, and replace `<commit-sha>` below with the full SHA you intend to use. Merge the entries into your existing manifest. If OpenUPM is already configured, add `com.cysharp.unitask` to its scopes. [Unity Git dependencies](https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/upm-git) · [Unity scoped registries](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-scoped-use.html)

```json
{
  "dependencies": {
    "com.ikargames.core": "https://github.com/IKaRus8/IkarGamesCore.git#<commit-sha>"
  },
  "scopedRegistries": [
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["com.cysharp.unitask"]
    }
  ]
}
```

With the registry in place, you can also use **Package Manager → Add package from git URL** with the same pinned URL. The repository root contains [package.json](package.json).

## Dependencies

| Installed by | Dependency | Version or configuration |
| --- | --- | --- |
| Unity Package Manager via OpenUPM | `com.cysharp.unitask` | `2.5.11` |
| Unity Package Manager | `com.unity.addressables`, `com.unity.nuget.newtonsoft-json` | `4.2.0`, `3.2.2` |
| Unity built-in module | `com.unity.modules.uielements` | `1.0.0` |
| Consumer project | Extenject | `9.2.0`, with `Zenject` and `Zenject-usage.dll`, without `ZEN_SIGNALS_ADD_UNIRX` |
| Consumer project, for audio | `com.unity.modules.audio` | `1.0.0` |
| Consumer project, for Android haptics | `com.unity.modules.androidjni` | `1.0.0` |
| Consumer project, for tests | `com.unity.test-framework` | `1.9.0` |

The current checkout drops UGUI/TMP, UniRx, DOTween, Audio, Physics 2D, and UnityWebRequestWWW from the Core installation requirements. Consumers can install dependencies their own code uses. Projects using purchases or rewards supply handlers for their resource kinds. Supply JSON converters for custom saved item types as needed. [Clean integration project](Documentation~/Integration~/README.md)

## Published v2.0.0

For a project pinned to `v2.0.0`, use its archived installation and API instructions. WordArena stays on that pin until its [WA-146 migration](Documentation~/PLAN.md#сопровождение-wordarena-при-обновлении-core). [v2.0.0 README](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/README.md)

## Resource types in v2

Define resource types as string constants in the consuming project. `IResourceModel.Type` and `InventoryItem.Type` are `string`. `ResourceModel` and `ChoiceReward` take a string type in their constructors. `IPurchaseCostHandler.SupportedTypes` and `IRewardHandler.SupportedTypes` return `IEnumerable<string>`. Handlers use ordinal, case-sensitive matching, and prices group rows by exact type and ID. For example, `Timber` and `timber` are distinct types. Each handler registry rejects null, empty, whitespace-only, and duplicate type registrations.

`PurchaseCostHandlers.CheckFormat` rejects a blank type as `InvalidCost` and an unregistered type as `UnsupportedCostType` before checking balances. A reward with a blank or unregistered type fails purchase validation as `UnsupportedReward` and is skipped by immediate grants. A choice needs a nonblank type and valid options. The service resolves handlers for the options.

`PendingRewardService` takes `IInventory` and `ISaveService` and keeps pending rewards in `save.inventory`. The entry has the reserved type `core.pending-reward`, while its `Reward` retains the consumer's resource type. Direct calls to `Add` reject blank resource types in the reward or its options. If your project stores numeric type discriminators, keep the mapping to string constants in your serialization code. Remove any `IPendingRewardImporter` implementation and binding when upgrading from v1. [Resource contract](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Domain/Resources/Interfaces/IResourceModel.cs) · [Cost handlers](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Domain/Purchase/PurchaseCostHandlers.cs) · [Reward service](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Domain/Rewards/RewardService.cs) · [Pending rewards](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Domain/Rewards/PendingRewardService.cs)

## v2.0.0 example

The v2.0.0 Edit Mode example wires custom currency and inventory handlers into purchases and rewards and checks balances, items, and pending rewards after reopening the save file. Use `PurchaseCostHandlers.CheckFormat` to validate price rows and grouped totals during catalog loading. `IPurchaseService.Check` also checks whether the player can pay. [v2.0.0 economy tests](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/Tests/EditMode/CustomEconomyTests.cs)

[Published v2.0.0 purchase button](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/UI/BuyButton.cs)

## Upgrade from v2

This branch uses version `2.0.0` in its manifest. The changes below target the planned incompatible `3.0.0` release. Pin this branch by full commit SHA to distinguish it from the published `v2.0.0` tag. [Release roadmap](Documentation~/PLAN.md)

The following API and assembly layout describe the current checkout. Projects that used `tween.PlayUntilFinished(token)` move tween playback and waiting into the consumer's animation code. If your project keeps DOTween, supply and configure your own copy, pass the owner's cancellation token, and call `tween.Kill()` in a `finally` block so the tween is cleaned up on completion or cancellation.

| v2 API | Consumer change |
| --- | --- |
| `IReadOnlyValue<T>`, `ICurrency.ValueRx`, `OnProgress` | Read `Balance` and `Progress` on attachment, subscribe to typed changes, and remove `Skip(1)`. |
| `IEffectSystem.EffectsChanged`, `IModifierSystem<TStat>.SubscribeChanged` | Subscribe by target or by entity and stat. Drive changes through the owner. The constructor of `StatModifierChanged<TStat>` is now internal. |
| `IBaseScreen.SubscribeClose/Close`, `IScreenManager.Enqueue`, `ScreenContainerProvider` | Call `IScreenManager.Close(view)`, subscribe to `ScreenClosed`, await `EnqueueAsync` with the caller's token, and register the scene through `ScreensContainer` with `PanelSettings`. |
| `SignalBusExtensions.SubscribeRx/TryUnsubscribeSafe` | Publish project notifications with `IEventBus.Publish<T>`. Subscribe with `ILifetime` and dispose the returned subscription for early release. |
| `UniRxExtensions.ObserveCollectionChanged` | Read the initial collection from its owner and refresh after its typed notification for add, remove, replace or reset. |
| `SimpleButton` | Use UI Toolkit `Button.clicked`, `text`, and `style.display` for click, label and visibility. Remove the callback when the binding ends. |
| `BuyButton` | Use a UI Toolkit `Button` and the confirmation and result flow in the [purchase sample](#ui-toolkit-purchase-sample). |
| `SimpleToggle`, `SimpleToggleGroup` | Use `Toggle` for multiple selection or `RadioButtonGroup` for single selection. Keep stable IDs, selection and deselection rules in the owning presenter. Handle value changes, use `SetValueWithoutNotify` when rendering and unregister callbacks on teardown. |
| `CurrencyTMPIconHelper.IconById` | Map each currency ID to your project's sprite and render it in a UI Toolkit `Image`. |
| `UnityExtensions.SetAlpha(Image)`, `UnityExtensions.DOCounter` | Use `style.opacity` for UI Toolkit opacity. For a counter, animate a project-owned numeric value and assign the formatted text to a `Label`. Keep any animation dependency in the project. |
| `TweenExtensions.PlayUntilFinished` | Move playback and waiting into the consumer, using the owner's cancellation token and `Kill` in `finally` when retaining DOTween. |
| v2 constructors for `Currency`, `CurrenciesController`, `EffectSystem`, `ModifierSystem<TStat>`, `ProjectInitializer`, `ScreenManager` | Pass the shared `IEventBus` when constructing these owners directly. For a manager the constructor now takes `IResourceLoadService` and `IEventBus`. |

### Assembly references

Keep `Core` if you use the shared Unity installer. Add direct assembly references for the APIs your consumer code uses. For example, code that constructs a `ResourceModel` and calls a purchase service references `Core.Resources` and `Core.Purchase`. Code that implements `ISaveService` references `Core.Saves.Api`. The domain assemblies compile without Unity engine references.

| Domain | Unity |
| --- | --- |
| [Core.Domain](Domain/Core.Domain.asmdef) | [Core](Core.asmdef) |
| [Core.Resources](Domain/Resources/Core.Resources.asmdef) | [Core.ResourceLoader](ResourceLoader/Core.ResourceLoader.asmdef) |
| [Core.Currencies](Domain/Currencies/Core.Currencies.asmdef) | [Core.Currencies.Unity](Currencies/Core.Currencies.Unity.asmdef) |
| [Core.Inventory](Domain/Inventory/Core.Inventory.asmdef) | [Core.Events](Events/Core.Events.asmdef) |
| [Core.Saves.Api](Domain/Saves/Interfaces/Core.Saves.Api.asmdef) | [Core.Saves.Unity](Saves/Core.Saves.Unity.asmdef) |
| [Core.Saves.Json](Domain/Saves/Core.Saves.Json.asmdef) | [Core.Initialization](Initialization/Core.Initialization.asmdef) |
| [Core.Rewards](Domain/Rewards/Core.Rewards.asmdef) | [Core.ScreenManager](ScreenManager/Core.ScreenManager.asmdef) |
| [Core.Purchase](Domain/Purchase/Core.Purchase.asmdef) | [Core.Pools](Pools/Core.Pools.asmdef) |
| [Core.EffectSystem](Domain/EffectSystem/Core.EffectSystem.asmdef) | [Core.Utilities](Utilities/Core.Utilities.asmdef) |
| [Core.ModifierSystem](Domain/ModifierSystem/Core.ModifierSystem.asmdef) | |

Install Zenject for modules that use its runtime assembly. The current checkout has 25 package assembly definitions. Sample assemblies become available after their own import. `ChoiceReward` keeps its `Core.Rewards` namespace and now lives in `Core.Resources`. Add a direct reference to that assembly wherever you construct or deserialise it.

The optional [Core.Audio](Audio/Core.Audio.asmdef) runtime assembly and its [Core.Audio.Tests](Tests/Audio/Core.Audio.Tests.asmdef) Edit Mode assembly require the Unity Audio module. The separate tool and test assemblies are [FolderStructureGenerator](FolderStructureGenerator/FolderStructureGenerator.asmdef), [FolderStructureGenerator.Editor](FolderStructureGenerator/Editor/FolderStructureGenerator.Editor.asmdef), [Core.ScreenManager.Editor](ScreenManager/Editor/Core.ScreenManager.Editor.asmdef), and [Core.Tests.EditMode](Tests/EditMode/Core.Tests.EditMode.asmdef).

### Installers and owners

Use [CoreInstaller](CoreInstaller.cs) in `ProjectContext` for the eight included registrations. With selected modules, install the required registrations once in the same context.

| Installer | Scope | Service and ownership |
| --- | --- | --- |
| `EventBusInstaller` | Included | `IEventBus`. The project context owns the bus. Each subscriber ends its own lifetime. |
| `ResourceLoaderInstaller` | Included | `IResourceLoadService`. Use the [resource and pool lifetime contracts](#addressable-resources-and-pools). |
| `SavesInstaller` | Included | `ISaveService`. The project context disposes `SaveService`. |
| `CurrenciesInstaller` | Included | `ICurrenciesController`. The controller owns wallets and their balances. |
| `InventoryInstaller` | Included | `IInventory`. The inventory owns stored items. |
| `RewardsInstaller` | Included | `IRewardService` and `IPendingRewardService`. The pending service stores the queue in the shared inventory. |
| `ScreenManagerInstaller` | Included | `IScreenManager` and `IPopupBackdropState`. The manager owns screen instances and load lifetimes. The scene owns its `ScreensContainer`. |
| `PurchaseInstaller` | Included | `IPurchaseService` and `PurchaseCostHandlers`. The service owns the transaction. The consumer binds cost and reward handlers. |
| [EffectSystemInstaller](EffectSystem/EffectSystemInstaller.cs) | Separate | One `EffectSystem` instance provides `IEffectSystem` and [`IEffectSystemWithExpiry`](Domain/EffectSystem/Interfaces/IEffectSystemWithExpiry.cs), which extends `IEffectSystem`. Install in the context that owns the targets and resolve the shared project bus. |

For a tick that needs to clean up effect contexts, use `IReadOnlyList<string> expiredIds = effects.AdvanceDurationsAndGetExpiredIds(targetId, shouldAdvance)` with an `IEffectSystemWithExpiry` in place of `AdvanceDurations` for that tick. The returned IDs identify effects that expired on that target during this tick. `EffectsChanged` is published synchronously before the method returns, so a handler can reapply an effect with the same ID. If `expiredIds.Count > 0`, clean up the consumer-owned contexts for the expired applications and preserve any replacement context for the same target and ID. `GetEffects(targetId)` returns an independent snapshot of the target's effect states.

Compose `ProjectInitializer` with your phases and `ModifierSystem<TStat>` with your percent-stat predicate. Give both the same bus resolved from `ProjectContext`. The modifier system clamps calculated percent stats to `[0, 1]` even when there are no modifiers.

### Reusable services

Compose audio, haptics, UI Toolkit feedback and additive scene loading where your project owns their lifetime. The [services guide](Documentation~/Services.md) shows the required references, first calls and cleanup. It also covers child resource lifetimes, Editor validation rules, event-driven analytics, file diagnostics and the isolated scheduler and migration examples.

Import **Services in Play Mode** from the package's **Samples** tab to exercise a UI Toolkit panel and an Addressables scene in the clean integration project. With the Audio module installed, run the separate example for audio-only and combined button feedback and a music crossfade. [Setup and test commands](Documentation~/Integration~/README.md#проверка-примера-сервисов)

### Addressable resources and pools

Use `LoadAndConvertAsync<TAsset, TResult>` with an Addressables key or an `AssetReference`. It replaces both `LoadAndReleaseAsync` overloads.

```csharp
var configText = await resources.LoadAndConvertAsync<TextAsset, string>(
    key, text => text.text, cancellationToken);
```

The converter runs synchronously while the asset is loaded. Copy any needed data and materialize sequences inside the converter. The result must stand on its own, with no nested Unity object references or deferred reads from the asset. A direct `UnityEngine.Object` result throws `InvalidOperationException`. The loader releases the Addressables handle in `finally`, before returning the result. Use `LoadAsync<T>(key, lifetime)` or its `AssetReference` overload for Unity objects that must stay loaded while in use. [Resource loading contract](ResourceLoader/Interfaces/IResourceLoadService.cs)

`IPoolController<T>` extends `IDisposable`. The pool owns its prefab lifetime throughout warmup and use. Ending the lifetime passed to `Init`, destroying the parent, or calling `Dispose` closes the pool. The pool destroys its active and inactive instances and releases its prefab after they are destroyed. Repeated disposal has no effect. To replace a pool early, dispose it and initialize a new controller. [Pool contract](Pools/Interfaces/IPoolController.cs) · [Pool implementation](Pools/PoolController.cs)

### Shared events and subscriber lifetime

Install [CoreInstaller](CoreInstaller.cs) once in Zenject's `ProjectContext`. It includes [EventBusInstaller](Events/EventBusInstaller.cs), which binds one `IEventBus` instance so project and scene consumers share it. If you compose only selected Core modules, install `EventBusInstaller` once in `ProjectContext` as part of that composition. Drop the separate installation when using `CoreInstaller` and resolve the project binding from scenes. Zenject supplies required dependencies to the services it resolves. When creating services yourself, pass their required dependencies explicitly, including the shared bus for `ProjectInitializer`, `EffectSystem`, and `ModifierSystem<TStat>`.

The [IEventBus contract](Domain/Events/Interfaces/IEventBus.cs) and [EventBus implementation](Domain/Events/EventBus.cs) live in `Core.Domain`. Plain C# code can use `Subscribe<T>(handler, cancellationToken)` and release the returned `IDisposable` early. Unity code adds the `Core.Events` and `Core.ResourceLoader` assembly references for the [ILifetime subscription overload](Events/EventBusExtensions.cs) and [ILifetime](ResourceLoader/Interfaces/ILifetime.cs). Use the subscriber's lifetime, such as a presenter's lifetime for one screen opening. End that lifetime when the screen closes. The returned subscription also supports early disposal.

Replace v2 currency, initialization, effect, and modifier callbacks with these messages. Read current state explicitly each time a view attaches, including when a screen reopens. Remove `Skip(1)` from old reactive observers so the first actual change reaches the view. Keep commands and current-state reads on the owning service.

Within the scope that shares the bus, use one source per domain key and one project initializer. Use a single `ICurrenciesController` for the project. It returns the same wallet when queried again for a currency ID. Messages carry only the keys below and immutable change data. Subscribers obtain the source through the project's composition and read its current state through its API.

| Message | Filter and read |
| --- | --- |
| [CurrencyBalanceChanged](Domain/Currencies/CurrencyBalanceChanged.cs) | Match `CurrencyId` to the wallet's `Id`. Read `ICurrency.Balance`. |
| [InitializationProgressChanged](Initialization/InitializationProgressChanged.cs) | Match `AttemptId` to the initializer's current `AttemptId`. Read `IProjectInitializer.Progress`. |
| [EffectsChanged](Domain/EffectSystem/EffectsChanged.cs) | Match `TargetId` to the observed target. Read `IEffectSystem.GetEffects(targetId)`. |
| [StatModifierChanged<TStat>](Domain/ModifierSystem/StatModifierChanged.cs) | Match both `EntityId` and `Stat` to the observed entity and stat. Read or recalculate through the system's API. |

For example, a presenter can call `ObserveBalance` with the shared controller and a fresh lifetime on each screen opening. `ObserveProgress` uses the initializer and the subscriber's lifetime. Add direct references to `Core.Domain`, `Core.Events`, `Core.ResourceLoader`, `Core.Currencies`, and `Core.Initialization`.

```csharp
using System;
using Core.Currencies;
using Core.Currencies.Interfaces;
using Core.Events;
using Core.Events.Interfaces;
using Core.Initialization;
using Core.Initialization.Interfaces;
using Core.ResourceLoader.Interfaces;

public static class CoreObservation
{
    public static IDisposable ObserveBalance(
        IEventBus bus, ILifetime lifetime, ICurrenciesController currencies, string currencyId, Action<float> render)
    {
        var wallet = currencies.GetCurrency(currencyId);
        var subscription = bus.Subscribe<CurrencyBalanceChanged>(change =>
        {
            if (change.CurrencyId == wallet.Id)
                render(wallet.Balance);
        }, lifetime);

        render(wallet.Balance);
        return subscription;
    }

    public static IDisposable ObserveProgress(
        IEventBus bus, ILifetime lifetime, IProjectInitializer initializer, Action<float> render)
    {
        var subscription = bus.Subscribe<InitializationProgressChanged>(change =>
        {
            if (change.AttemptId == initializer.AttemptId)
                render(initializer.Progress);
        }, lifetime);

        render(initializer.Progress);
        return subscription;
    }
}
```

Have the presenter create a fresh `new Lifetime()` for each attachment, pass it to `ObserveBalance` and `ObserveProgress`, and call `lifetime.Dispose()` on close or detach. This ends both subscriptions. Application code can publish its own typed notifications after its state changes. For example, with an injected project bus:

```csharp
using Core.Events.Interfaces;

public readonly struct ActiveOfferChanged
{
    public string OfferId { get; }
    public ActiveOfferChanged(string offerId) => OfferId = offerId;
}

public sealed class ActiveOffer
{
    private readonly IEventBus _bus;
    public string Id { get; private set; }

    public ActiveOffer(IEventBus bus) => _bus = bus;

    public void Select(string id)
    {
        if (Id == id)
            return;

        Id = id;
        _bus.Publish<ActiveOfferChanged>(new ActiveOfferChanged(id));
    }
}
```

Have subscribers read `ActiveOffer.Id` on attachment and read it again from the same owner when `ActiveOfferChanged` arrives. Core's owners publish their own change messages.

Publish, subscribe, and dispose the bus on the same thread. The bus delivers future messages of the exact type synchronously in registration order. Each publication takes its own snapshot of subscriptions, including a nested publication. A subscription ended during delivery is skipped if its turn has yet to come. Handler exceptions are logged and delivery continues. A handler can trigger another update before later handlers run, so read the owner for the latest state even when the message carries a snapshot.

Wallets stage their save value and update their balance before publishing. Purchases accept their staged changes before notification, and their results remain accepted if a subscriber fails. Progress and balances emit only actual changes. For a new initializer, the initial zero comes from `Progress`, followed by a notification for one when there are no steps. A three-step attempt reports one third, two thirds, and one after the initial zero. Replace the old observation APIs at their call sites. The change requires no event-data migration.

[ProjectInitializer](Initialization/ProjectInitializer.cs) starts steps, updates `Progress`, and publishes `InitializationProgressChanged` through the shared `IEventBus` on the Unity main thread, even when a step finishes on a worker thread. Each attempt has its own `AttemptId`. Progress counts completed steps, including failed steps. A successful `await InitializeAsync()` is the only indication that initialization succeeded.

The initializer waits for every step in the current phase to finish before propagating the first observed required-step exception to the caller. A required-step failure stops subsequent phases. Optional failures are logged and allow initialization to continue. The initializer checks for an active attempt on the Unity main thread. If an attempt is still running, the new call fails with `InvalidOperationException` and leaves `AttemptId` and `Progress` unchanged. This includes calls from the progress handler at 100%. Once the current call finishes, a retry starts with a new `AttemptId` and resets progress.

### UI Toolkit navigation

`CoreInstaller` in Zenject’s `ProjectContext` includes `ScreenManagerInstaller`. For a project that composes Core module by module, install `ScreenManagerInstaller` there once alongside `ResourceLoaderInstaller` and the shared `EventBusInstaller`. Inject `IScreenManager` into consumers. [CoreInstaller](CoreInstaller.cs) · [ScreenManagerInstaller](ScreenManager/ScreenManagerInstaller.cs) · [ResourceLoaderInstaller](ResourceLoader/ResourceLoaderInstaller.cs)

1. Add an enabled `ScreensContainer` to a scene with a Zenject `SceneContext` that injects it. It registers on injection or enable and unregisters on disable. Assign a `PanelSettings` asset for the backdrop and input barrier. Use a parent that is active in the scene hierarchy for the screen instances and service panels. Keep it outside any `UIDocument` hierarchy. When no parent is assigned, the component uses its own transform. Set scene panels below the container’s sorting order. [ScreensContainer](ScreenManager/ScreensContainer.cs)
2. Mark each screen prefab as Addressable. Put a component implementing the view contract `T : IBaseScreen` on its root. Assign `PanelSettings` to each independent `UIDocument` in the prefab and keep at least one independent document active and enabled on instantiation. The manager creates runtime panel settings for each screen and controls their order. [ScreenEntry](ScreenManager/ScreenEntry.cs)
3. Register each scene UI root that needs to participate in input blocking with `RegisterSceneInputRoot(root)`. Use one owner per root, dispose its registration when the view is disabled or the root is replaced, and register the current root when it returns. The manager handles roots belonging to its screen prefabs. [Input handling](ScreenManager/ScreenInput.cs)

For a scene root that moves between registered panels, dispose its previous registration before moving the live `VisualElement`. Register the root in its new panel after the move. A newly attached screen `UIDocument` immediately inherits its panel’s visibility and input state. If that panel is behind a popup, the blur filter reaches the new document on the next UI Toolkit update. [Input handling](ScreenManager/ScreenInput.cs)

On the Unity main thread, open a window or popup with `ShowAsync(new ScreenDefinition<T>(address, kind, id), token)`. The ID defaults to the address and identifies one screen across pending loads, the queue, history and closing. A duplicate request returns `default`. `EnqueueAsync(definition, token)` returns the opened view after earlier requests and an empty history allow the show. Resetting the history or changing the container during an opening or while a request waits returns `default`. Caller cancellation propagates through the token.

Have the presenter call `Close(view)` with the returned view. `Back()` closes the top entry. Read `GetSnapshot()` to see `IsVisible` and `AcceptsInput` for each entry. `IPopupBackdropState.IsActive` exposes the backdrop state. The top entry accepts input when there is no active `AcquireInputBlock()` lease. Dispose each lease when its owner finishes. Leases survive `CloseAll()`. The scene roots registered with the manager are blocked while a screen is open or an input lease is active. [Navigation API](ScreenManager/Interfaces/IScreenManager.cs) · [Backdrop state](ScreenManager/Interfaces/IPopupBackdropState.cs)

Subscribe to `ScreenClosed` on the shared `IEventBus` with the subscriber’s `ILifetime`. Match `Id` to the screen definition and use `Kind` for window or popup context. The manager publishes after updating history and panels. [ScreenClosed](ScreenManager/ScreenClosed.cs) · [Subscriber lifetime](#shared-events-and-subscriber-lifetime)

In Play Mode, load two windows and two popups from Addressables and verify that closing releases their loads. Try the same ID during loading and while open, then reopen it after closing. [C08 integration checks](Documentation~/Integration~/README.md#проверки-c06c10)

### UI Toolkit purchase sample

Import **UI Toolkit Purchase** from IkarGames Core’s **Samples** tab in Package Manager for the current checkout. The sample binds a native UI Toolkit `Button` to a purchase command carrying the product ID at the time of the click. Create the binding on the Unity main thread, supply your product lookup and cancellable confirmation, and display the complete `PurchaseResult` including `Reason` and `TransactionId`. Call `Bind(productId)` when showing the offer and after the button reattaches, `Unbind()` when hiding the offer, and `Dispose()` when destroying the binding. Detaching the button also cancels its binding. [Purchase sample](Samples~/ShopPurchase/ShopPurchaseExample.cs) · [PurchaseResult](Domain/Purchase/PurchaseResult.cs) · [Imported sample checks](Documentation~/Integration~/README.md#проверка-импортированного-примера-покупки)

Use native UI Toolkit controls in screen code and keep price display, localization, and icons with the consumer. The sample covers confirmation, cancellation, and purchase results.

### Economy and Rewards sample

1. Import **Economy and Rewards** from **Window → Package Manager → IkarGames Core → Samples**. Open **Tools → IkarGames Core → Economy**.
2. A fresh profile starts with 100 coins. Click **Buy (25 coins)** and check for 75 coins and one pending choice.
3. Quit Unity completely and reopen the same project. Open **Economy** and check for 75 coins and the same pending choice. Click **Choose +10 coins** or **Choose +20 coins**. Verify the new balance is 85 or 95 and the choice disappears. Close and reopen the Economy window again to verify the claim persists, then make another purchase to repeat the flow.

The profile is stored in the project's `Library/IkarGamesCore/Samples/Economy/profile.json`, with `profile.json.bak` alongside it after a replacement write. [Economy sample](Samples~/Economy/)

### UI Toolkit Navigation sample

1. Import **UI Toolkit Navigation** from the same **Samples** tab. Save modified scenes and assets and exit Play Mode. Run **Tools → IkarGames Core → Navigation → Setup and Open Demo Scene** to open `Assets/IkarGamesCoreSamples/Navigation/NavigationDemo.unity`. Enter Play Mode.
2. Click **Open window**, **Cancel queued popup**, **Open popup**, **Close popup**, then **Close window**. **Cancel queued popup** queues the request behind the open window and immediately cancels it. The `EnqueueAsync` call completes with cancellation. Opening the popup afterward exercises the same ID.
3. Repeat the sequence. The popup and window open again, and closing them restores the scene controls. [Navigation sample](Samples~/Navigation/)

Setup creates the two prefabs, panel settings and theme beside the scene, and registers the prefabs in the dedicated **IkarGames Core Navigation Sample** Addressables group. Running setup again reopens the existing demo. Occupied output paths, group names or addresses stop creation, as does a demo address matching an Addressables label. [Setup and test details](Documentation~/Integration~/README.md#проверка-примера-навигации)

Run the generated scene in a clean consumer project. Its `NavigationDemoInstaller` registers a single scene bus, resource loader and screen manager. To reuse the demo in a project that already has `CoreInstaller` in `ProjectContext`, remove `NavigationDemoInstaller` from the scene's installer list and keep `SceneContext` and `ScreensContainer` so they use the project bindings.

### Currency operations

Replace `ICurrency.Add(amount)` with `TryAdd(amount)` and `ICurrenciesController.AddCurrency(id, amount)` with `TryAddCurrency(id, amount)`. Return the result from a currency reward handler so a rejected credit remains pending. Use `TrySpend(amount)` on an `ICurrency` to debit the full amount or leave the balance unchanged. `Remove(amount)` and `RemoveCurrency(id, amount)` clamp an overdraw to the available balance. Direct credits and spends accept zero without changing the balance. [Currency contract](Domain/Currencies/Interfaces/ICurrency.cs) · [Controller contract](Domain/Currencies/Interfaces/ICurrenciesController.cs)

```csharp
public bool TryApplyReward(IResourceModel reward) =>
    _currencies.TryAddCurrency(reward.Id, reward.Amount);
```

After `CurrenciesController.Dispose`, obtaining a wallet or applying a change that would give an issued wallet a different balance throws `ObjectDisposedException` before persistence or notification. An issued wallet's last accepted `Balance` remains readable. [Controller implementation](Domain/Currencies/CurrenciesController.cs)

### Inventory reward writes

The inventory uses `Id` as its key across all item types. An item with that ID and the same `Type` can replace the stored item. A different type with the same ID causes `TypeConflict`. Inject `Core.Inventory.Interfaces.IInventory` to call `TrySet` from a handler. [Inventory contract](Domain/Inventory/Interfaces/IInventory.cs) · [Installer](Inventory/InventoryInstaller.cs)

`bool TrySet(InventoryItem item, out InventorySetFailure reason)` returns `true` with `None` on success. A rejected write returns `false` with `NullItem`, `EmptyId`, `EmptyType`, or `TypeConflict` from `Core.Inventory.InventorySetFailure`. [Write results](Domain/Inventory/InventorySetFailure.cs)

For a stackable tool reward whose amount the handler has validated as a positive integer, read the current amount, construct a fresh `ToolItem`, and return the write result from `IRewardHandler.TryApplyReward`. With a type conflict, the original item stays in the inventory and `TryClaimReward` returns `false`, leaving the reward pending. [Reward service](Domain/Rewards/RewardService.cs)

```csharp
// _inventory is the injected IInventory.
public bool TryApplyReward(IResourceModel reward)
{
    var current = _inventory.TryGet<ToolItem>(reward.Id, out var item) ? item.Amount : 0;
    var total = (double)current + reward.Amount;
    return total <= int.MaxValue &&
        _inventory.TrySet(new ToolItem(reward.Id, (int)total), out _);
}
```

### Purchase sources

Replace v2 `CanPay` and `TryPay`, or `TryReserve` from an earlier checkout, with `IPurchaseCostHandler.Resolve(string type, string id)`. Keep `IsValidCost` and `Resolve` free of balance reads and side effects so `PurchaseCostHandlers.CheckFormat(price, productId)` can validate a `ResourcePrice` during catalog loading. Use an empty `ResourcePrice` for a free purchase. [Cost handler contract](Domain/Purchase/Interfaces/IPurchaseCostHandler.cs)

These handler fragments resolve a wallet and a consumable item. `_currencies` and `_inventory` are the shared controller and inventory, and `ToolItem` is a project subtype of `ConsumableInventoryItem`. [Economy tests](Tests/EditMode/CustomEconomyTests.cs)

```csharp
// Wallet handler for the Timber resource type.
public IEnumerable<string> SupportedTypes { get; } = new[] { "Timber" };
public bool IsValidCost(IResourceModel cost) => cost.Id == "wood";

public PurchaseSource Resolve(string type, string id) =>
    PurchaseSource.Currency(_currencies, id);
```

```csharp
// Inventory handler for the equipment.tool resource type.
public IEnumerable<string> SupportedTypes { get; } = new[] { "equipment.tool" };
public bool IsValidCost(IResourceModel cost) =>
    cost.Id == "hammer" && cost.Amount is >= 1 and <= 6 && cost.Amount % 1 == 0;

public PurchaseSource Resolve(string type, string id) =>
    PurchaseSource.Item<ToolItem>(_inventory, id, type);
```

A custom cost can resolve to a project save key outside the reserved `save.` namespace. For example, a handler for `coupon` and `voucher` can debit one stored counter.

```csharp
public sealed class CouponCostHandler : IPurchaseCostHandler
{
    public IEnumerable<string> SupportedTypes { get; } = new[] { "coupon", "voucher" };

    public bool IsValidCost(IResourceModel cost) =>
        cost.Amount % 1 == 0 && (double)cost.Amount <= int.MaxValue;

    public PurchaseSource Resolve(string type, string id) =>
        PurchaseSource.Project<int>("project.coupons", SpendCoupons);

    private static (bool Success, int Remaining) SpendCoupons(int balance, float amount) =>
        (double)amount <= balance ? (true, balance - (int)amount) : (false, balance);
}

public sealed class OtherPrice : IPrice { }
```

Pass the handler to the registry when composing it directly. With `PurchaseInstaller`, bind `CouponCostHandler` as an `IPurchaseCostHandler` in Zenject so the installed registry receives it. Registered handlers extend the resource types accepted inside `ResourcePrice`. The registry rejects other implementations of `IPrice` with `UnsupportedCostType`. [Handler registry](Domain/Purchase/PurchaseCostHandlers.cs) · [Purchase installer](Purchase/PurchaseInstaller.cs)

```csharp
var handlers = new PurchaseCostHandlers(new IPurchaseCostHandler[] { new CouponCostHandler() });
var price = new ResourcePrice(new[] { new ResourceModel("coupon", "standard", 2) });

var couponCheck = handlers.CheckFormat(price, "tool-pack");
var otherCheck = handlers.CheckFormat(new OtherPrice(), "tool-pack");
// couponCheck.IsSuccess is true.
// otherCheck.Reason is PurchaseResultReason.UnsupportedCostType.
```

Aliases of a project key must use the same value type, equal calculation delegates and equal defaults. Use a shared method for the calculation. It receives the saved value and the grouped amount and returns the proposed replacement. Return an immutable value or a copy and keep writes, direct mutations and notifications out of the calculation. [Project source tests](Tests/EditMode/AtomicPurchaseTests.cs)

Core validates the original rows, resolves their actual resources, and groups aliases by source kind and resolved ID before checking availability or debiting. Each alias's format rules also apply to the combined amount when it differs from that alias's already validated amount. Wallet and inventory aliases of one source must use the same owner. For example, two cost types that charge 6 each from the same wallet require 12 and produce one debit. `ResourcePrice.Cost` is for displaying rows grouped by the original `(Type, Id)` using ordinal, case-sensitive comparison for both strings. A `Timber` row and a `coupon` row with the same `Id` form separate display groups. Rows need a nonblank type and ID and a finite, positive amount. If any display group cannot be represented within the required precision, `Cost` returns every original row in input order. [Cost grouping](Domain/Purchase/PurchaseCostHandlers.cs) · [Display price](Domain/Purchase/ResourcePrice.cs)

`ResourceModel.Snapshot` reuses an instance whose exact runtime type is `ResourceModel`. It also reuses the sealed `ChoiceReward` instance, which snapshots its options when constructed and preserves their order. For any other `IResourceModel` implementation, including subclasses, it creates a plain `ResourceModel` with only `Type`, `Id`, and `Amount`. Extra fields from custom models are discarded. Keep any data the handler needs beyond those values in your project. [Resource snapshot](Domain/Resources/ResourceModel.cs) · [Choice options](Domain/Resources/ChoiceReward.cs)

The actual wallet change must be exact for whole units. For a fractional change, the error can be at most 0.001% of the amount being credited or debited. For a purchase that amount is the total for the resolved wallet. When grouping a price, a group of whole rows must be exactly representable. A group with a fractional row can round by at most 0.001% of its smallest source row. [Currency precision](Domain/Currencies/Currency.cs) · [Price grouping](Domain/Purchase/ResourcePrice.cs)

### Purchase results and save services

`Check` and `Buy` share format and availability checks. `Check` leaves balances, inventory and pending rewards unchanged and creates no transaction ID. `Buy` stages all debits and pending rewards atomically in one save transaction. On acceptance, Core updates the participating wallets before publishing balance notifications and attempting `Flush`. `IsSuccess` and `TransactionId` report acceptance in memory. Exceptions from subscribers, logging or `Flush` leave the purchase accepted. Retry the write with `Flush`. An outer `StageBatch` defers persistence until a flush outside the group. [Purchase flow](Domain/Purchase/PurchaseService.cs)

Bind purchases, currency and inventory owners, and rewards to the same `ISaveService` instance. Custom owners participating in purchases identify it through `ISaveParticipant.Uses`. Keep price resolution and project calculations free of external effects. An isolated save transaction rolls back staged writes, while changes made by consumer code to unrelated objects, services or files are outside that boundary. [Ownership contract](Domain/Saves/Interfaces/ISaveParticipant.cs)

Implement `Get<T>(string key, T defaultValue = default, bool includePreparedChanges = true)`. Reads use the prepared values by default. Pass `includePreparedChanges: false` to read the latest accepted value, including writes waiting for `Flush`. The currency controller uses this read when opening a wallet so its cache starts from an accepted balance. [Save reads](Domain/Saves/Interfaces/ISaveService.cs) · [Wallet loading](Domain/Currencies/CurrenciesController.cs)

Implement `TryStage(Func<ISaveTransaction, bool>)` and expose `IsPreparingChanges` for both preparation and delivery. `SaveTransaction` can coordinate callbacks in a custom store. Supply an isolation function that runs the callback synchronously once, makes staged values visible to reads, and accepts its writes only on `true`. Preserve earlier pending values after a refusal or exception. Stage by unique key, update accepted in-memory state before notifying consumers, and copy mutable values before modification. Defer `Flush` during the transaction, reject deletes and nested transactions, and retain accepted writes for retry when persistence fails. [Save contract](Domain/Saves/Interfaces/ISaveService.cs) · [Transaction helper](Domain/Saves/Interfaces/SaveTransaction.cs)

### Unity autosave and shutdown

[SaveService](Saves/SaveService.cs) starts autosave when created in Play Mode, whether Zenject resolves it or the project creates it with `new SaveService(path)`. It waits three seconds of real time between attempts, including when `Time.timeScale` is zero. The shared Unity [pause receiver](Saves/SaveApplicationPauseReceiver.cs) tries to flush each active service on `OnApplicationPause(true)`. Resume leaves the normal autosave schedule in place. A failed periodic or pause write is logged by the service, with pending changes available for retry on the next interval.

The project container disposes the service registered through `CoreInstaller` or `SavesInstaller`. Dispose a directly created service when its owner ends. The first `Dispose` unregisters it from the pause receiver, cancels autosave, and calls `Flush`. This final write can throw. To retry a failed final write on the same instance, call `Flush` explicitly. Further `Dispose` calls have no effect. Edit Mode code can call `Flush` or `Dispose` explicitly to write the file.

### Existing saves and JSON converters

Unity's `SaveService` defaults to `Application.persistentDataPath/save.json`. In Zenject, bind the optional string with ID `SaveService.FilePathId` for a custom path, and bind project converters as `JsonConverter` instances. For manual composition, pass the path and converters to the constructor. `JsonSaveStore` uses save format version 1 and writes `.tmp` before replacing the primary file, keeping a `.bak` copy. If the primary is missing or malformed it can recover a valid backup. An unsupported version fails to open. Reopen a copy of your old profile with its matching converters before changing a live installation. [Unity save service](Saves/SaveService.cs) · [File format](Domain/Saves/JsonSaveFile.cs)

Wallets keep their `save.{id}` keys, and inventory and pending rewards keep `save.inventory`. The currency ID `inventory` is rejected before it can use that key. Existing wallet keys and supported v2 save data require no migration. Invalid saved currency amounts start at zero in memory and stay untouched on disk until a successful change is saved. [Currency storage](Domain/Currencies/CurrenciesController.cs)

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

Open **Window → General → Test Runner**, select **EditMode**, and run `Core.Tests.EditMode`. With the Audio module installed, also run the 11 cases in `Core.Audio.Tests`. Use the [main case list](Documentation~/Integration~/current-editmode.txt) and [audio case list](Documentation~/Integration~/audio-editmode.txt) to check the reports. Run the imported [purchase sample](Documentation~/Integration~/README.md#проверка-импортированного-примера-покупки) and [services sample](Documentation~/Integration~/README.md#проверка-примера-сервисов) separately. [Unity project manifest](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-manifestPrj.html)

## Update or roll back

To update a Git installation, replace its pin with the full SHA of the published commit you want to use. Let Unity resolve the dependencies, verify the resolved revision in `Packages/packages-lock.json`, run the package tests, and exercise the affected application flows. Commit `Packages/manifest.json` and the Unity-generated `Packages/packages-lock.json` together.

When updating Core in WordArena or Survival, update `IResourceLoadService` test doubles to implement both `LoadAndConvertAsync` overloads.

When updating from `v1.0.0`, change the package pin and the consumer code together. Update resource and inventory models, handler registrations, and serialization adapters to the string contract. Then run the tests against the resolved v2 revision.

To roll back across this API change, restore `Packages/manifest.json`, `Packages/packages-lock.json`, and the matching consumer source and serialization adapters from the same working project revision. Restore matching plug-ins or assets if they changed with that revision. Reopen Unity and repeat the checks with a separate copy of data from before the update.
