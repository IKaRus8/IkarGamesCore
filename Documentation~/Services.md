# Reusable services

These APIs describe the current Core checkout. For the first four modules in WordArena, use the revision and integration notes for WA-148. [Package setup](../README.md#install) · [IGC-17 handoff](Integration~/IGC-17.md)

| API | Direct references and setup |
| --- | --- |
| `AudioService<TMusicId, TEffectId>` | `Core.Audio`, `Core.ResourceLoader` and `UniTask`. Add `com.unity.modules.audio` at `1.0.0` to the consumer manifest. |
| `PlatformHaptics`, `ButtonFeedbackBinding` | `Core.Utilities`. The button binding uses UI Toolkit. Add `com.unity.modules.androidjni` at `1.0.0` for Android haptics. The iOS adapter ships in Core. |
| `AddressableSceneLoader`, `Lifetime.CreateChild` | `Core.ResourceLoader` and `UniTask` for these async examples. Register your scene with Addressables. |
| `IAddressValidationRule` | `Core.ScreenManager.Editor` in a consumer Editor assembly. Add `Core.ScreenManager` for screen definitions and `Unity.Addressables.Editor` when calling `AddressValidation.Validate` with settings. |
| Analytics and file diagnostics | `Core.Domain`. Add `Core.Purchase` for the purchase example and `Core.Utilities` for `FormattedConsoleLoggerService` in Unity. |

Create these services in your composition code. `CoreInstaller` supplies the shared `IEventBus` and `IResourceLoadService`. With selected Zenject modules, install `EventBusInstaller` or `ResourceLoaderInstaller` as needed. The examples use project-owned IDs, paths, assets and settings. [Installers and owners](../README.md#installers-and-owners)

## Audio

Run this on the Unity main thread in an async initialization method. Supply imported `AudioClip` assets for `loftTheme` and `doorClip` and an active `AudioListener` to hear playback. Keep `audioOwner` in the project or scene that owns the service. An optional `parent` keeps sources under a scene object. Without it, sources survive scene changes during Play Mode. [Audio service](../Audio/AudioService.cs) · [Audio catalog](../Audio/AudioCatalog.cs)

```csharp
using System.Collections.Generic;
using Core.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;
```

```csharp
var audio = await AudioService<string, string>.CreateAsync(audioOwner, _ =>
    UniTask.FromResult(new AudioCatalog<string, string>(
        new Dictionary<string, AudioClip> { ["loft"] = loftTheme },
        new Dictionary<string, AudioEffect> { ["door"] = new(new[] { doorClip }, repeatDelay: 0.15f) })));

audio.MusicVolume = 0.55f;
audio.EffectsVolume = 0.8f;
audio.PlayMusic("loft");
audio.PlayEffect("door");
```

The theme loops and the door clip plays once. Requests for the current theme return `false` and preserve its position. Switching to another catalog theme fades between them in unscaled time. Effects cycle through their clips in order. Each effect has its own repeat delay. `PlayEffect` returns `false` for a suppressed, unknown or unavailable signal. Music and effects have separate volume and mute properties. Copy saved preferences into those properties before playback. Keep your settings keys, defaults and enable/disable behavior in the consumer.

For Addressables clips or mixer groups, load through `IResourceLoadService.LoadAsync` using the provider's `ILifetime` argument in place of `_`. The service releases that lifetime on initialization error or cancellation. On a provider error, report the error and retry initialization with a live owner. Call `audio.Dispose()` to stop sound early or dispose `audioOwner` at shutdown. Both paths release audio sources and provider loads. [Audio tests](../Tests/Audio/AudioServiceTests.cs)

## Haptics and UI Toolkit buttons

Use `Core.Utilities.Feedback`. In the example, `root` is the root of the view and `openDoorButton` is a `Button` in that tree. Keep one binding per view. The action that opens the door has its own `Button.clicked` subscription.

```csharp
var haptics = new PlatformHaptics();
var feedback = new ButtonFeedbackBinding();
openDoorButton.AddToClassList("workshop-tap");
feedback.Bind(root, hapticClass: "workshop-tap", playHaptic: () =>
{
    if (hapticsEnabled())
        haptics.Play(HapticCue.Selection);
});
```

An enabled button activates the callback through its usual pointer or keyboard action. Call `PlatformHaptics.Play` directly for `Selection`, `Impact`, `Success` or `Error` outside a button. Android uses the system view's haptic feedback and falls back to older signals for success and error below API 30. The iOS adapter uses UIKit feedback generators. Unsupported platforms and the Editor produce no pulse. Hardware support and system settings affect what a player feels.

For sound, add a class such as `workshop-click` and pass `audioClass: "workshop-click", playAudio: () => audio.PlayEffect("door")` to the same `Bind` call. Either channel can be omitted. `Bind` replaces the old subscriptions, so repeat it after rebuilding or reattaching the tree. Detaching the root removes all subscriptions. Detaching a button removes its subscription and disabling it suppresses feedback. Dispose the binding when the view ends and create a fresh binding for a later opening. [Binding](../Utilities/Feedback/ButtonFeedbackBinding.cs) · [Platform adapter](../Utilities/Feedback/PlatformHaptics.cs)

## Additive scenes

Mark your scene Addressable and use its address. Load and activate on the Unity main thread. Here `token` belongs to the request and `previous` is the bootstrap scene. `LoadAsync` completes when the added scene is available. `SetActiveScene` changes Unity's active scene.

```csharp
// using Core.ResourceLoader.Scenes;
// using UnityEngine.SceneManagement;
var loader = new AddressableSceneLoader();
var previous = SceneManager.GetActiveScene();
const string address = "workshop/loft";
try
{
    await loader.LoadAsync(address, token);
    loader.SetActiveScene(address);
    UnityEngine.Debug.Log(SceneManager.GetActiveScene().name);
}
finally
{
    if (previous.isLoaded)
        SceneManager.SetActiveScene(previous);
    await loader.CloseAsync();
}
```

Keep a shared loader for a longer route owner and use `UnloadAsync(address)` to release an individual scene after switching away from it. `LoadAsync` for an already loaded address is a no-op. A concurrent operation on the same address throws `InvalidOperationException`. If loading fails, the default backend releases the failed handle and the consumer can retry. If activation fails, unload the new scene and leave the previous scene available. Cancellation waits for a load already started and unloads its late result. If that unload fails, retry it before reloading. At shutdown await `CloseAsync`. It waits for pending operations, and an `AggregateException` lets the caller report the failures and retry closing the remaining scenes. Routes, transitions and input locks belong to the consumer. [Scene loader](../ResourceLoader/Scenes/AddressableSceneLoader.cs) · [Play Mode example](../Samples~/Services/WorkshopServicesTests.cs)

## Child resource lifetime

Create a child for a shown view whose resources should end with `screenLifetime`. Pass the child to every load or subscription owned by that view. Release the child when the view closes. The parent can continue serving other views.

```csharp
var viewLifetime = Lifetime.CreateChild(screenLifetime);
// During setup, with a registered prefab address and an IResourceLoadService:
var prefab = await resources.LoadAsync<GameObject>(prefabAddress, viewLifetime);
// Use the prefab while the view is open.
// On close, or if setup fails:
viewLifetime.Dispose();
```

`IsOngoing` becomes `false` and `WaitForEnd()` completes when either owner or child ends. An already ended parent yields an ended child. On cancellation, stop setup and release the child while the parent continues. When request cancellation should only stop a pending load, use a separate token and keep resources for the displayed content under their own owner. [Lifetime API](../ResourceLoader/Lifetime.cs) · [Resource lifetime tests](../Tests/EditMode/ResourceLoadServiceTests.cs)

## Addressables validation in the Editor

Put a public, concrete rule with a public parameterless constructor in an Editor assembly. This one checks a project address during Player build preparation. A missing, ambiguous or incorrectly typed key reports `WorkshopAddresses.Panel` and fails the build. Fix the asset or its registration and build again. [Editor build hook](../ScreenManager/Editor/AddressValidation.cs)

```csharp
using Core.ScreenManager.Editor;
using UnityEngine.UIElements;

public sealed class WorkshopAddresses : IAddressValidationRule
{
    public void Validate(AddressValidationContext context) =>
        context.Require<PanelSettings>("workshop/panel", "WorkshopAddresses.Panel");
}
```

For a `ScreenDefinition<T>`, use `context.RequireScreen(definition, source)`. It checks the root screen component and a `UIDocument` anywhere in the prefab hierarchy, including inactive children. `Require<TAsset>` returns the asset for further inspection or `null` on a key error. Use `ReportError(source, message)` for invalid config values. For a direct check, call `AddressValidation.Validate(settings, new WorkshopAddresses())` and read its returned messages. [Validation tests](../Tests/EditMode/AddressValidationTests.cs)

## Analytics and file diagnostics

Resolve the shared `IEventBus` as `events` and give the subscriber `ownerToken`. The purchase caller passes the result from `purchase.Buy(product)` to `events.Publish(result)` once. The receiver logs a `purchase_committed` event with the product ID after a successful transaction. A successful `Check` has no `TransactionId`, and a rejected purchase has `IsSuccess == false`. To count rejections separately, map them to a separate event in your project. End the subscription with `ownerToken` or dispose it early. `EventBus` reports subscriber failures and continues delivering to other subscribers. [Analytics tests](../Tests/EditMode/AnalyticsTests.cs)

```csharp
using System.Collections.Generic;
using Core.Analytics;
using Core.Purchase;
using Core.Utilities.Tools.Logger;
```

```csharp
var subscription = AnalyticsSubscription.Subscribe<PurchaseResult>(events, result =>
    result.IsSuccess && result.TransactionId != null
        ? new AnalyticsEvent("purchase_committed", new Dictionary<string, string>
            { ["product"] = result.ProductId })
        : null,
    new DebugAnalyticsReceiver(new FormattedConsoleLoggerService()), ownerToken);
```

Use `RotatingFileLogger` when support needs a local archive. Supply the active Console logger and a field selector. For the example below, `persistentPath` is `Application.persistentDataPath`, an existing writable directory. Use `log` as an `ILoggerService` or call `CustomLogger.SetService(log)` during project startup after Core's Console logger registration. The `workshop_ready` call appears in Console and writes a JSON line with the selected phase. [File logger](../Domain/Utilities/Tools/Logger/RotatingFileLogger.cs)

```csharp
var log = new RotatingFileLogger(new FormattedConsoleLoggerService(),
    System.IO.Path.Combine(persistentPath, "diagnostics"), 64 * 1024, 3,
    entry => entry.Message == "workshop_ready"
        ? new Dictionary<string, string> { ["phase"] = "ready" }
        : null);
log.Log("workshop_ready");
bool exported = log.TryExportZip(System.IO.Path.Combine(persistentPath, "diagnostics.zip"));
```

Export on request to a new `.zip` path. `false` means that the archive could not be created or there are no records. Check the destination and retry if appropriate. File I/O and field selection failures leave Console logging available. The writer closes files after each operation and requires no disposal. [File logger tests](../Tests/EditMode/FileLoggerTests.cs)

## Scheduler and migration examples

The [scheduler tests](../Tests/EditMode/SchedulerExampleTests.cs) supply a UTC clock, schedule by deadline or delay, advance the clock and call `RunDue`. Each callback runs once. Owner cancellation removes waiting work. The [JSON migration tests](../Tests/EditMode/JsonMigrationExampleTests.cs) transform a copy of a sample through versions 1 → 2 → 3 and reopen the exported copy. A missing step, unknown version or failed transform rejects the migration and preserves the original. Both implementations live in their test fixtures.

[Clean integration and device checks](Integration~/README.md#проверка-примера-сервисов)
