# IkarGames Core

`com.ikargames.core` provides shared gameplay services and Unity integrations. `Core.Domain` contains currencies, inventory, purchases, rewards, JSON saves, effects, and modifier calculations. `Core` supplies Unity adapters, Zenject installers, Addressables loading, lifetime management, and screen infrastructure. The package targets Unity `6000.7.1f1`.

## Install

Install Git and make it available on `PATH`. Import Zenject and DOTween into the Unity project before resolving the package. Use one installed copy of each dependency and remove any previous source copy of Core from the project when switching to the Git package. [Unity Git dependencies](https://docs.unity.com/en-us/engine/6000.0/manual/packages-list/upm-git)

In `Packages/manifest.json`, merge the entries below into the existing `dependencies` and `scopedRegistries`. If `https://package.openupm.com` is already configured, add the scopes to that entry. OpenUPM resolves UniTask and UniRx. [Unity scoped registries](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-scoped-use.html)

```json
{
  "dependencies": {
    "com.ikargames.core": "https://github.com/IKaRus8/IkarGamesCore.git#v1.0.0",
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

With the registry in place, you can also use **Package Manager → Add package from git URL** and enter `https://github.com/IKaRus8/IkarGamesCore.git#v1.0.0`. The repository root contains [package.json](package.json), so the URL needs no `?path=` parameter.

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

## Example

The Edit Mode example wires custom currency and inventory handlers into purchases and rewards and checks balances, items, and pending rewards after reopening the save file. Use `PurchaseCostHandlers.CheckFormat` to validate price rows and grouped totals during catalog loading. `IPurchaseService.Check` also checks whether the player can pay. [CustomEconomyTests.cs](Tests/EditMode/CustomEconomyTests.cs)

`BuyButton.Initialize` accepts an optional function that maps resource IDs to TMP sprite names. The button uses the resource ID as the default sprite name. Use `SubscribeChanged` on `IModifierSystem<TStat>` to observe changes and dispose the subscription with its owner.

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

To update, change the `#v1.0.0` suffix to a published tag. Let Unity resolve the dependencies, verify the resolved revision in `Packages/packages-lock.json`, run the package tests, and exercise the affected application flows. Commit `Packages/manifest.json` and the Unity-generated `Packages/packages-lock.json` together.

To roll back, restore both files from the last working project revision. If the update also changed consumers, plug-ins, or serialized assets, restore the matching revisions of those files. Reopen Unity and repeat the checks with a copy of representative application data.
