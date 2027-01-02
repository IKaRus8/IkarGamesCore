# Проверка подключения IkarGames Core

[IGC-5 и задачи миграции](../backlog/README.md#порядок-реализации) · [План C05–C10](../PLAN.md)

[Покупка](#проверка-импортированного-примера-покупки) · [Экономика](#проверка-примера-экономики) · [Навигация](#проверка-примера-навигации) · [Сервисы](#проверка-примера-сервисов) · [Устройства](#проверка-тактильного-отклика-на-устройстве)

## Чистый проект на Unity 6000.7.1f1

Запускайте PowerShell 7 или новее из корня IkarGamesCore. Укажите Unity с модулем сборки Windows Standalone и каталог с одной готовой копией Extenject 9.2.0. Сохраните структуру дистрибутива с `Zenject.asmdef` и `Zenject-usage.dll`. Используйте конфигурацию без `ZEN_SIGNALS_ADD_UNIRX`. [Зависимости пакета](../../README.md#dependencies)

[Генератор](New-IntegrationProject.ps1) создаёт два независимых проекта вне импортируемых ассетов Core. По умолчанию он подключает текущий checkout по `file:`. Для другого локального пакета задайте `$core = @{ CorePath = 'D:\Work\CoreCandidate' }`. Для опубликованного кандидата задайте `$core = @{ CoreGitRevision = '<полный SHA кандидата>' }` и подставьте полный SHA коммита. Для Git-варианта нужен Git в `PATH` и доступ к репозиторию пакета. OpenUPM разрешает `com.cysharp.unitask`, остальные UPM-зависимости приходят из реестра Unity. Для исторического запуска есть [отдельный профиль v2](#граф-установки-v2).

Пример запуска из Codex на Windows использует пользовательскую обёртку. Запустите PowerShell с загруженным профилем и доступом к списку процессов Windows и их командным строкам. Выберите редактор версии проекта. Для каждого запуска редактора получите отдельный допуск через `run`. Передавайте один и тот же абсолютный путь в `--project` и `-projectPath`. Если запуск ждёт допуска, проверяйте его через `& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" status`.

Для запуска вне Codex используйте принятый в своей среде способ запуска Unity с теми же аргументами редактора. Генератор и скрипт проверки отчётов запускаются отдельно и работают без Codex.

```powershell
$ErrorActionPreference = 'Stop'
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe'
$plugins = @{ ZenjectPath = 'D:\UnityPlugins\Zenject' }
$integration = '.\Documentation~\Integration~'
$newProject = Join-Path $integration 'New-IntegrationProject.ps1'
$verify = Join-Path $integration 'Test-Integration.ps1'
$core = @{}
$caseOptions = @{}
$runId = [Guid]::NewGuid().ToString('N')
$withTests = [IO.Path]::GetFullPath((Join-Path $env:TEMP "IkarGamesCore-tests-$runId"))
$player = [IO.Path]::GetFullPath((Join-Path $env:TEMP "IkarGamesCore-player-$runId"))

& $newProject -ProjectPath $withTests @plugins @core -WithTestables
& $newProject -ProjectPath $player @plugins @core

foreach ($project in @($withTests, $player)) {
    & "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $project '--' $unity -projectPath $project -batchmode -nographics -buildTarget Win64 -quit `
        -executeMethod CoreIntegrationChecks.VerifyImport -logFile "$project\import.log" |
        Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Ошибка импорта: $project" }
    & $verify -ProjectPath $project
}

$project = $withTests
& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $project '--' $unity -projectPath $project -batchmode -nographics -buildTarget Win64 -runTests `
    -testPlatform EditMode -assemblyNames Core.Tests.EditMode `
    -testResults "$project\editmode.xml" -logFile "$project\editmode.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка Edit Mode: $project" }
& $verify -TestResults "$project\editmode.xml" @caseOptions

$project = $player
& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $project '--' $unity -projectPath $project -batchmode -nographics -buildTarget Win64 -quit `
    -executeMethod CoreIntegrationChecks.BuildPlayer -logFile "$player\player.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка сборки Player: $player" }
```

`VerifyImport` проверяет наличие тестовой сборки в Editor согласно `testables` и её отсутствие в Player. Он создаёт настройки Addressables и добавляет тестовый ассет `core-integration-payload`. [Скрипт проверки](Test-Integration.ps1) с `-ProjectPath` сверяет манифест, lock, зарегистрированные Unity пакеты и собранные asmdef. Сохраните `Packages/manifest.json`, `Packages/packages-lock.json`, `import.log` и `Artifacts/*.tsv` обоих проектов.

Сохраните `editmode.xml` и `editmode.log`. Режим `-TestResults` сравнивает регистрозависимые полные имена в XML, включая параметры `[TestCase]`. Все ожидаемые случаи должны завершиться со статусом `Passed`. Пропущенные, лишние и повторные имена приводят к ошибке.

- Для текущего checkout оставьте `$core = @{}` и `$caseOptions = @{}`. По умолчанию скрипт сверяет полные имена из [текущего списка Edit Mode](current-editmode.txt).

Для повторной проверки готового XML текущего checkout используйте ту же команду сверки.

```powershell
# Текущий checkout, полный список Edit Mode
& $verify -TestResults "$withTests\editmode.xml"
```

Для другого кандидата с тем же графом, в том числе подключённого через `-CorePath`, укажите его полный список в `$caseOptions = @{ ExpectedCases = 'D:\Work\CoreCandidate\expected-editmode.txt' }` или передайте путь напрямую в `-ExpectedCases`. Явно переданный файл целиком заменяет список по умолчанию. Укажите по одному полному имени NUnit на строку. Если граф отличается, возьмите генератор и валидатор из проверяемой ревизии. Для сопоставления сценариев используйте [матрицу исходного покрытия](#исходное-покрытие-edit-mode).

`BuildPlayer` собирает контент Addressables и Windows Player. Результат сборки записывается в `Artifacts/player-build.txt`, исполняемый файл находится в `Artifacts/Player/CoreIntegration.exe`. Сохраните `player.log` и отчёт сборки.

### Повтор трёх проверок навигации с графикой

Эти три случая входят в основной набор. Для отдельной проверки отрисовки повторите их в `-batchmode` с графикой.

```powershell
$project = $withTests
$navigationCases = @(
    'Core.Tests.EditMode.ResourceAndNavigationTests.LateIndependentDocumentInheritsHiddenAndBlockedStateOnEveryEnable'
    'Core.Tests.EditMode.ResourceAndNavigationTests.ReplacingContainerClosesHistoryAndIgnoresLateLoadingResult'
    'Core.Tests.EditMode.ResourceAndNavigationTests.SuccessiveWindowsAndPopupsPreserveLayersAndReleaseFocusAndCapture'
)
$navigationFilter = '^(' + (($navigationCases | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$'
$navigationExpected = Join-Path $project 'navigation-graphics-expected.txt'
$navigationCases | Set-Content -LiteralPath $navigationExpected -Encoding utf8
& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $project '--' $unity -projectPath $project -batchmode -buildTarget Win64 -runTests `
    -testPlatform EditMode -assemblyNames Core.Tests.EditMode -testFilter $navigationFilter `
    -testResults "$project\navigation-graphics.xml" -logFile "$project\navigation-graphics.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка Edit Mode навигации в $project" }
& $verify -TestResults "$project\navigation-graphics.xml" -ExpectedCases $navigationExpected
```

## Проверка импортированного примера покупки

Откройте тестовый проект `$withTests` с текущим пакетом из инструкции выше тем же редактором.

```powershell
& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $withTests '--' $unity -projectPath $withTests
```

В **Window → Package Manager → IkarGames Core → Samples** нажмите **Import** у **UI Toolkit Purchase**. Дождитесь компиляции. Убедитесь, что пример и его каталог `Editor` появились в `Assets/Samples`. Закройте Editor для этого проекта перед запуском команды. В **Window → General → Test Runner → EditMode** тесты примера находятся в сборке `IkarGames.Samples.ShopPurchase.Tests`. [Манифест примера](../../package.json) · [Сборка тестов примера](../../Samples~/ShopPurchase/Editor/IkarGames.Samples.ShopPurchase.Tests.asmdef)

Запустите только сборку тестов примера в `-batchmode` с графикой. Вызов `EditorWindow.ShowUtility` при подготовке тестов требует графическое устройство. Отдельный XML сверяется с [полным списком из 11 случаев](shop-sample-editmode.txt).

```powershell
$project = $withTests
& "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1" run --project $project '--' $unity -projectPath $project -batchmode -buildTarget Win64 -runTests `
    -testPlatform EditMode -assemblyNames IkarGames.Samples.ShopPurchase.Tests `
    -testResults "$project\shop-sample-editmode.xml" -logFile "$project\shop-sample-editmode.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка Edit Mode примера в $project" }
& $verify -TestResults "$project\shop-sample-editmode.xml" -ExpectedCases (Join-Path $integration 'shop-sample-editmode.txt')
```

Сохраните XML и лог примера. Эти случаи проверяют полный результат покупки, включая причину отказа и идентификатор принятой транзакции, повторную попытку после отмены или ошибки и завершение старой привязки при смене предложения или снятии кнопки с панели. [Тесты примера](../../Samples~/ShopPurchase/Editor/ShopPurchaseExampleTests.cs)

## Проверка примера экономики

В **Window → Package Manager → IkarGames Core → Samples** импортируйте **Economy and Rewards**. Откройте **Tools → IkarGames Core → Economy**. В Play Mode входить не требуется.

1. На чистом профиле проверьте баланс 100. Нажмите **Buy (25 coins)**. Останется 75 и один отложенный выбор.
2. Полностью закройте Unity и заново откройте тот же проект. Запустите **Tools → IkarGames Core → Economy**. Баланс 75 и выбор должны восстановиться. Нажмите **Choose +10 coins** или **Choose +20 coins**. Баланс станет 85 или 95, выбор исчезнет.
3. Снова откройте окно. Проверьте, что прибавка сохранилась и прежний выбор недоступен. Повторите покупку и получение награды.

Профиль находится в `Library/IkarGamesCore/Samples/Economy/profile.json`, резервная копия — в `profile.json.bak` рядом. Для чистого старта закройте окно и используйте новый проект или перенесите оба файла в резервную папку. При ошибке записи нажмите **Retry save**. [Исходники](../../Samples~/Economy/)

## Проверка примера навигации

1. Импортируйте **UI Toolkit Navigation** на той же вкладке **Samples**. Выйдите из Play Mode и сохраните изменения сцен и ассетов. Выполните **Tools → IkarGames Core → Navigation → Setup and Open Demo Scene**. Откроется `Assets/IkarGamesCoreSamples/Navigation/NavigationDemo.unity`. Войдите в Play Mode.
2. Нажмите **Open window → Cancel queued popup → Open popup → Close popup → Close window**. Кнопка **Cancel queued popup** ставит попап в очередь через `EnqueueAsync` при открытом окне и сразу отменяет запрос. Ожидание завершается отменой. Следующая команда открывает попап с тем же ID.
3. Повторите последовательность и проверьте, что закрытие возвращает ввод сцене и что оба экрана снова открываются. [Исходники](../../Samples~/Navigation/)

Первый запуск создаёт в `Assets/IkarGamesCoreSamples/Navigation/` сцену, два префаба, два ассета PanelSettings и тему. Префабы получают адреса `ikargames-core-sample/navigation/window` и `ikargames-core-sample/navigation/popup` в отдельной группе **IkarGames Core Navigation Sample**. Повторный запуск открывает существующую сцену. Если она уже загружена, команда делает её активной и сохраняет несохранённые правки в памяти. При первом создании настройку останавливают занятый путь, имя группы, адрес или совпадение адреса демо с меткой Addressables. Перед переключением сцены редактор предлагает сохранить изменения. При первом создании несохранённые ассеты тоже останавливают настройку. [Код Setup](../../Samples~/Navigation/Editor/NavigationDemoSetup.cs)

В чистом проекте `NavigationDemoInstaller` регистрирует шину, загрузчик и менеджер экранов внутри `SceneContext`. Если в `ProjectContext` уже работает `CoreInstaller`, уберите `NavigationDemoInstaller` из списка установщиков сцены и оставьте `SceneContext` и `ScreensContainer`. Они получат общие сервисы проекта.

После импорта запускайте оба набора через **Window → General → Test Runner → EditMode**. Сборка `IkarGames.Samples.Economy.Tests` проверяет восстановление очереди, отказ повторной выдачи и повтор записи после ошибки. Для `IkarGames.Samples.Navigation.Tests` откройте одну сохранённую сцену и запустите тесты с графикой. Навигационный набор проверяет повторный Setup и проходит цикл открытия и отмены в Play Mode. [Тесты экономики](../../Samples~/Economy/Tests/EconomyProfileTests.cs) · [Тесты навигации](../../Samples~/Navigation/Tests/NavigationDemoTests.cs)

## Проверка примера сервисов

Используйте `$withTests` из основного прогона без Audio и создайте отдельный проект `$withAudio`. `-WithAudio` добавляет `com.unity.modules.audio` версии `1.0.0`. Для графа с Audio передайте этот флаг и валидатору. Пример рассчитан на модульную ревизию IGC-17. Для воспроизведения передачи WA-148 возьмите скрипты и списки из соответствующей ревизии. [Ревизии IGC-17](IGC-17.md)

```powershell
$gate = "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1"
$withAudio = [IO.Path]::GetFullPath((Join-Path $env:TEMP "IkarGamesCore-audio-$runId"))
& $newProject -ProjectPath $withAudio @plugins @core -WithTestables -WithAudio
& $gate run --project $withAudio '--' $unity -projectPath $withAudio -batchmode -nographics -buildTarget Win64 -quit `
    -executeMethod CoreIntegrationChecks.VerifyImport -logFile "$withAudio\import.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка импорта Audio: $withAudio" }
& $verify -ProjectPath $withAudio -WithAudio

& $gate run --project $withAudio '--' $unity -projectPath $withAudio -batchmode -nographics -buildTarget Win64 -runTests `
    -testPlatform EditMode -assemblyNames Core.Audio.Tests `
    -testResults "$withAudio\audio-editmode.xml" -logFile "$withAudio\audio-editmode.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка Edit Mode Audio: $withAudio" }
& $verify -TestResults "$withAudio\audio-editmode.xml" -ExpectedCases (Join-Path $integration 'audio-editmode.txt')

& $gate run --project $withAudio '--' $unity -projectPath $withAudio -batchmode -nographics -buildTarget Win64 -quit `
    -executeMethod CoreIntegrationChecks.BuildPlayer -logFile "$withAudio\player.log" |
    Out-Host
if ($LASTEXITCODE -ne 0) { throw "Ошибка сборки Player с Audio: $withAudio" }
```

`VerifyImport` подготавливает сцену `Assets/WorkshopLoft.unity` с адресом `workshop/loft` для обоих проектов. Импортируйте **Services in Play Mode** через **Window → Package Manager → IkarGames Core → Samples** в каждом проекте. Для пакетного запуска можно скопировать `Samples~/Services` из каталога Core, зарегистрированного Unity. Выберите один способ импорта на проект. Закройте открытый Editor перед пакетным прогоном.

```powershell
# Пакетный импорт в новые проекты после VerifyImport
foreach ($project in @($withTests, $withAudio)) {
    $resolvedCore = (Import-Csv -LiteralPath "$project\Artifacts\registered-packages.tsv" -Delimiter ([char]9) |
        Where-Object name -CEQ 'com.ikargames.core').resolvedPath
    Copy-Item -LiteralPath (Join-Path $resolvedCore 'Samples~/Services') `
        -Destination (Join-Path $project 'Assets/WorkshopServices') -Recurse
}
```

Запускайте Play Mode с графикой. В обоих проектах `IkarGames.Samples.Services.Tests` проверяет два случая. Первый создаёт панель UI Toolkit, проверяет два обработчика после повторной привязки, снятие при отсоединении дерева, отдельный тактильный канал и `Dispose`. Второй загружает сцену аддитивно, активирует её, повторяет запрос, выгружает, загружает снова и закрывает загрузчик. `IkarGames.Samples.Services.Audio.Tests` в проекте с Audio проверяет звук без вибрации и оба канала вместе, переход между темами при `timeScale = 0` и освобождение источников и клипов. Editor-тест считает вызовы тактильного обработчика. Физический отклик проверяется в отдельном Player. [Пример сервисов](../../Samples~/Services/WorkshopServicesTests.cs) · [Пример Audio](../../Samples~/Services/Audio/WorkshopAudioTests.cs)

```powershell
function Test-ServiceSample($project, $assembly, $caseList) {
    $report = Join-Path $project ($assembly + '.xml')
    & $gate run --project $project '--' $unity -projectPath $project -batchmode -buildTarget Win64 -runTests `
        -testPlatform PlayMode -assemblyNames $assembly `
        -testResults $report -logFile (Join-Path $project ($assembly + '.log')) |
        Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Ошибка Play Mode $assembly в $project" }
    & $verify -TestResults $report -ExpectedCases (Join-Path $integration $caseList)
}

Test-ServiceSample $withTests 'IkarGames.Samples.Services.Tests' 'services-playmode.txt'
Test-ServiceSample $withAudio 'IkarGames.Samples.Services.Tests' 'services-playmode.txt'
Test-ServiceSample $withAudio 'IkarGames.Samples.Services.Audio.Tests' 'services-audio-playmode.txt'
```

Сохраните логи, XML и отчёты графа и сборки. Списки ожидаемых имён содержат [11 случаев Audio Edit Mode](audio-editmode.txt), [2 случая Services Play Mode](services-playmode.txt) и [1 случай Services Audio Play Mode](services-audio-playmode.txt). Валидатор сравнивает полные имена и статус `Passed` каждого случая по отдельному XML.

## Проверка тактильного отклика на устройстве

Для каждого целевого устройства создайте отдельный чистый проект. `-WithHapticsProbe` добавляет Android JNI для адаптера, IMGUI для четырёх кнопок проверки и скрипт `HapticsProbe`. Выберите установку Unity 6000.7.1f1 с Android Build Support и SDK, NDK и JDK для Android или с iOS Build Support для экспорта Xcode. Итоговая сборка и подпись iOS для установки на устройство выполняются в Xcode на macOS. [Код проверки](HapticsProbe.cs.txt)

```powershell
$gate = "$HOME/.codex/tools/unity-editor-gate/unity-editor-gate.ps1"
foreach ($target in @('Android', 'iOS')) {
    $project = [IO.Path]::GetFullPath((Join-Path $env:TEMP "IkarGamesCore-haptics-$target-$runId"))
    & $newProject -ProjectPath $project @plugins @core -WithHapticsProbe
    & $gate run --project $project '--' $unity -projectPath $project -batchmode -nographics -buildTarget $target -quit `
        -executeMethod CoreIntegrationChecks.BuildHapticsProbe -logFile "$project\haptics-build.log" |
        Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Ошибка сборки Haptics Probe для $target" }
}
```

Для Android установите `Artifacts/Android/Probe.apk`. Для iOS соберите и запустите `Artifacts/iOS/Unity-iPhone.xcodeproj` на устройстве. При запуске импульса нет. Нажмите по одному разу **Selection**, **Impact**, **Success** и **Error** и запишите отклик каждой кнопки, модель устройства и версию ОС. Для Android проверьте сигналы на API 30 и выше и запасные сигналы на поддерживаемом устройстве с более ранним API. Сохраните `haptics-build.log` и `Artifacts/Android-build.txt` или `Artifacts/iOS-build.txt`. Отчёт Unity подтверждает сборку APK или экспорт Xcode, ощущаемый отклик фиксируется отдельной проверкой на устройстве.

## Модульный граф текущей ветки

Проверка Unity и `Test-Integration.ps1 -ProjectPath` сопоставляют все пути asmdef в установленном пакете с полным профилем. У v2 пять определений. В текущем checkout 25 определений, включая 10 доменных, 10 Unity-сборок Core, `Core.ScreenManager.Editor`, две сборки генератора папок и две тестовые. В число 25 входят условные `Core.Audio` и `Core.Audio.Tests`, даже если Audio отключён. Графы компиляции включают их только при наличии Audio, а тестовая сборка дополнительно требует `testables`. Сборки из `Samples~` входят в проект потребителя после импорта каждого примера. Лишние или недостающие определения приводят к ошибке. [Список модулей](../../README.md#assembly-references)

`VerifyImport` проверяет графы Editor и Player, наличие собранных DLL в Editor и отсутствие ссылок доменных модулей на движок и сборки вне домена. `Test-Integration.ps1 -ProjectPath` сверяет входящие в пакет asmdef, их прямые ссылки и явные DLL с выгрузкой Unity. Сборки только для Editor и `Core.Tests.EditMode` отсутствуют в графе Player. `Core.ScreenManager` напрямую ссылается на `Core.ResourceLoader` и `Unity.Addressables`. [Сборка экранов](../../ScreenManager/Core.ScreenManager.asmdef)

## Граф установки v2

Для воспроизведения опубликованного `v2.0.0` используйте его [архивный README](https://github.com/IKaRus8/IkarGamesCore/blob/v2.0.0/README.md) и замените параметры `$core`, `$plugins` и `$caseOptions` в основном примере до создания новых проектов. Только для этой ревизии передайте `-DOTweenPath` с DOTween 1.2.765, включая `DOTween.dll`, `DOTween.Modules.asmdef` и модуль Audio. Генератор добавит аудиомодуль и scope UniRx для этого профиля. Повтор навигации с графикой и импорт примера покупки относятся к текущему пакету.

```powershell
$core = @{ CoreGitRevision = '735ad18655499e67014bf8aa2067f405855ab6f5' }
$plugins = @{
    ZenjectPath = 'D:\UnityPlugins\Zenject'
    DOTweenPath = 'D:\UnityPlugins\DOTween'
}
$caseOptions = @{ ExpectedCases = (Join-Path $integration 'v2-expected-editmode.txt') }
```

Для повторной сверки готового XML v2 выполните `& $verify -TestResults "$withTests\editmode.xml" @caseOptions`. [Список v2 из 85 случаев](v2-expected-editmode.txt)

Пять определений опубликованного v2 соответствуют сборкам `Core` и `Core.Domain`, двум сборкам генератора папок и `Core.Tests.EditMode`. Тестовая сборка доступна в Editor при `testables`.

В манифесте потребителя напрямую указаны `com.ikargames.core` и `com.unity.modules.audio` 1.0.0. Режим `-WithTestables` добавляет `com.unity.test-framework` 1.9.0 и `com.ikargames.core` в `testables`. Zenject и DOTween лежат в `Assets/Plugins` потребителя и проверяются отдельно от UPM. В профиле Player проверьте отсутствие прямой записи Test Framework и `testables` в манифесте. Test Framework может оставаться в lock-файле как транзитивная зависимость Addressables.

| Источник | Прямые зависимости |
| --- | --- |
| [Манифест пакета v2](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/package.json) | UniTask 2.5.11 и UniRx 7.1.0 через OpenUPM. Addressables 4.2.0, Newtonsoft.Json 3.2.2, UGUI 2.7.0 и модули Unity `physics2d`, `uielements`, `unitywebrequestwww` версии 1.0.0. |
| [Core.asmdef](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/Core.asmdef) | `Core.Domain`, `UnityEngine.UI`, `Unity.TextMeshPro`, `UniRx`, `UniTask`, `Unity.ResourceManager`, `Unity.Addressables`, `UniTask.Addressables`, `Zenject`. Ссылку на `DOTween.dll` Unity даёт как на импортированный плагин. |
| [Core.Domain.asmdef](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/Domain/Core.Domain.asmdef) | Стандартная библиотека и `Newtonsoft.Json.dll`. Ссылки на движок отключены. |
| [Core.Tests.EditMode.asmdef](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/Tests/EditMode/Core.Tests.EditMode.asmdef) | Только Editor с `UNITY_INCLUDE_TESTS`. Ссылки на `Core.Domain`, `Core`, `FolderStructureGenerator`, `UniRx`, `UniTask`, `Unity.Addressables`, `UnityEngine.UI`, `Unity.TextMeshPro`, `Unity.ResourceManager`, `Zenject`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner`, `Newtonsoft.Json.dll` и `nunit.framework.dll`. |

В `packages-lock.json` корневые зависимости проекта имеют `depth: 0`, прямые зависимости Core в чистом проекте начинаются с `depth: 1`. Сверяйте `source`, версии, `dependencies` и SHA для Git-подключения. В логе импорта также проверяйте, что тестовая сборка доступна в тестовом профиле. В прежнем Consumer с `testables` наблюдались следующие рёбра графа. Имена встроенных модулей во всех строках этой таблицы приведены без префикса `com.unity.modules.`.

| Пакет | Транзитивные зависимости в прежнем Consumer |
| --- | --- |
| Addressables 4.2.0 | Scriptable Build Pipeline 4.0.3, Profiling Core (запрошено 1.0.2, разрешено 1.0.3), Test Framework (запрошено 1.4.5), `assetbundle`, `jsonserialize`, `imageconversion`, `unitywebrequest`, `unitywebrequestassetbundle`. Scriptable Build Pipeline также требует Test Framework 1.4.5 и `assetbundle`. |
| Test Framework 1.9.0 | `com.unity.ext.nunit` (запрошено 2.1.0, разрешено 2.1.1) и `jsonserialize`. Прямая запись потребителя в тестовом профиле задала версию 1.9.0 при транзитивном требовании 1.4.5. |
| UGUI 2.7.0 | `ui` и `imgui`. Сборки `UnityEngine.UI` и `Unity.TextMeshPro` входят в UGUI, отдельной записи TMP в этом lock нет. |
| `uielements` | `ui`, `imgui`, `jsonserialize`, `hierarchycore`, `physics`, `animation` и `accessibility`. |
| `physics2d` и `unitywebrequestwww` | Первый требует `physicscore2d`. Второй требует `unitywebrequest`, `unitywebrequestassetbundle`, `unitywebrequestaudio`, `audio`, `assetbundle` и `imageconversion`. `unitywebrequestassetbundle` зависит от `assetbundle` и `unitywebrequest`, `unitywebrequestaudio` от `unitywebrequest` и `audio`. |

## Проверка сокращённых зависимостей C10

В обоих чистых проектах сверяйте `Packages/manifest.json`, `Packages/packages-lock.json`, регистрацию пакетов и графы сборок Editor и Player. В ожидаемом графе сохраняются UniTask 2.5.11, Addressables 4.2.0, Newtonsoft.Json 3.2.2, встроенный модуль `uielements` и его зависимости. Extenject поставляется отдельной готовой копией в проекте потребителя.

Проверьте отсутствие UGUI, TMP, UniRx и модулей `audio`, `physics2d`, `unitywebrequestwww` в разрешённых зависимостях, а также DOTween в импортируемых плагинах. Сверьте условия сборки `UniTask.TextMeshPro` и `UniTask.DOTween` в UniTask 2.5.11 и конфигурацию Extenject без UniRx. Сторонние пакеты и плагины должны использоваться без правок.

На Unity 6000.7.1f1 оба чистых профиля разрешили по 20 пакетов, включая Core. В тестовом манифесте два корня, Core и Test Framework. В манифесте Player корень один, Core, а Test Framework 1.9.0 разрешился транзитивно через Addressables и Scriptable Build Pipeline. Прямые зависимости Core разрешились в UniTask 2.5.11, Addressables 4.2.0, Newtonsoft.Json 3.2.2 и `uielements` 1.0.0. Модуль `ui` приходит через `uielements`, а `unitywebrequest` через Addressables.

`VerifyImport` прошёл в обоих профилях, валидатор сопоставил 22 asmdef пакета. В профиле без `testables` сборка `Core.Tests.EditMode` отсутствует. В графах Editor и Player сборки `UniTask.TextMeshPro` и `UniTask.DOTween` ссылаются только на `UniTask`. Флаги `UNITASK_TEXTMESHPRO_SUPPORT` и `UNITASK_DOTWEEN_SUPPORT` не заданы. В Extenject 9.2.0 отсутствует `ZEN_SIGNALS_ADD_UNIRX`.

Модули Physics 2D, Physics Core 2D, UnityWebRequestWWW, Audio и UnityWebRequestAudio отсутствуют в lock-файлах и графе компиляции Player. В штатном дистрибутиве Mono Win64 соответствующие DLL движка присутствуют, а у сборок Core, UniTask, Zenject, Addressables и ResourceManager нет AssemblyRef и TypeRef на эти модули. Ссылки внутри движка сохраняются, например `UnityEngine.dll` переадресует типы, а `TilemapModule` ссылается на `Collider2D`.

## Исходное покрытие Edit Mode

База v2.0.0 привязана к `735ad18655499e67014bf8aa2067f405855ab6f5`. В прежнем отдельном Consumer на Unity 6000.7.1f1 Git-пакет импортировался со свежим lock. Отчёт `Logs/WA139/consumer-v2-git/report.json` в рабочем каталоге WordArena фиксирует 85 прошедших случаев и 0 ошибок компиляции. Прямой прогон той же ревизии пакета в WordArena подтверждает те же 85 имён и результатов `Passed` по `expected.txt` и `results.xml` в `Logs/WordArenaQA/qa-direct-core-20261230-162620-461/`. Эти отчёты относятся к исходному пакету. Приведённые выше команды задают проверку нового генератора, двух профилей и Player.

| Фикстура | Случаев | Что проверить после C06–C10 |
| --- | ---: | --- |
| [AssemblyBoundaryTests](../../Tests/EditMode/AssemblyBoundaryTests.cs) | 1 | C06 сохраняет независимость `Core.Domain` от Unity и `Core`, включая новый контракт шины. C10 дополнительно проверяет снятие ссылок в манифесте и asmdef. |
| [BuyButtonTests](https://github.com/IKaRus8/IkarGamesCore/blob/735ad18655499e67014bf8aa2067f405855ab6f5/Tests/EditMode/BuyButtonTests.cs) | 1 | Исторический тест v2 проверял сопоставление ID ресурса с именем TMP-спрайта и запасное имя. Цены и иконки принадлежат потребителю. C09 проверяет поведение покупки в [импортированном примере](#проверка-импортированного-примера-покупки). |
| [CurrencyObservationTests](../../Tests/EditMode/CurrencyObservationTests.cs) | 1 | C06 заменяет `ValueRx` на явное чтение текущего баланса и подписку на будущие изменения. Нулевое изменение и освобождённая подписка не уведомляют представление. Обработчик видит новый баланс и значение, уже переданное в буфер сохранения. Изменение другой валюты фильтруется по `CurrencyId`. |
| [CustomEconomyTests](../../Tests/EditMode/CustomEconomyTests.cs) | 12 | Сохранить покупку и восстановление балансов, предметов и отложенных наград, все отказы формата и типов, группировку цены по типу и ID, снимки отложенной и немедленной выдачи. В C06 утверждения о балансе используют явное чтение вместо `ValueRx`. |
| [EconomyStorageTests](../../Tests/EditMode/EconomyStorageTests.cs) | 9 | C06 заменяет один случай старой подписки сохранения проверкой кэширования модели, чтения сохранённого значения и записи при изменении через владельца даже без внешних подписчиков. Сохранить восемь случаев количества, конфликта типа и отказов инвентаря, отсутствующих ID и пустых ключей хранилища. |
| [EffectTests](../../Tests/EditMode/EffectTests.cs) | 8 | Сохранить предел стеков, изоляцию цели, выбранное уменьшение длительности, удаление и пять вариантов неверных параметров. В семи случаях C06 меняет `EffectsChanged` на типизированную доставку, проверяет чтение обновлённого состояния и отсутствие событий при отказе. Случай удаления проверяет само состояние. |
| [EventBusTests](../../Tests/EditMode/EventBusTests.cs) | 8 | C06 сохраняет доставку только будущих событий точного типа с изоляцией шин, поведение при досрочной отписке и завершении владельца, отмену во время доставки, вложенный порядок, исключение обработчика, завершение шины и проверку аргументов. |
| [InitializationAndLazyLoadingTests](../../Tests/EditMode/InitializationAndLazyLoadingTests.cs) | 6 | Четыре случая инициализации перенести на типизированное событие C06. Сохранить порядок фаз, прогресс `0, ⅓, ⅔, 1` и `0, 1` для пустого запуска, отдельно обязательную и необязательную ошибку. Сохранить два случая общего ленивого запроса, сброса, ошибки и повторной загрузки. |
| [ModifierAndStatsTests](../../Tests/EditMode/ModifierAndStatsTests.cs) | 7 | Сохранить пять расчётных случаев. Два случая перевести в C06 с `SubscribeChanged` на сообщения шины. Сохранить отбор по `EntityId` и `Stat`, снимок после удаления, отсутствие сообщения о дубле и независимое освобождение двух регистраций одного обработчика. |
| [ResourceAndNavigationTests](../../Tests/EditMode/ResourceAndNavigationTests.cs) | 10 | Сохранить пять случаев времени жизни, валидации загрузки и отмены запросов пула, а также отказ открытия без контейнера или при отмене. В C07/C08 сохранить четыре сценария на новом UI Toolkit. Проверить две блокировки и `CloseAll`, включённость корней и снятие регистрации, единственный фон попапа и его снятие, восстановление фильтров вложенных и поздних регистраций. Проверять состояние и поведение UI Toolkit взамен утверждений о `Canvas`, `Image` и `GraphicRaycaster`. |
| [ResourceLoadServiceTests](../../Tests/EditMode/ResourceLoadServiceTests.cs) | 3 | Сохранить для C08/C10 совместное использование Addressables-загрузки, освобождение после ухода последнего владельца, отдельную отмену ожиданий и повтор после отказа. В тестах используется управляемый провайдер Addressables. |
| [SaveServiceTests](../../Tests/EditMode/SaveServiceTests.cs) | 10 | Сохранить для C07 DI-путь и конвертеры, чистый старт, запись при `Dispose`, отсрочку записи до завершения вложенных групп `StageBatch`, удаление, откат после повреждения или отсутствия файла, ручной повтор после ошибки и защиту нечитаемой или более новой версии. |
| [UtilityTests](../../Tests/EditMode/UtilityTests.cs) | 9 | Сохранить восемь случаев JSON, структуры папок и перемешивания. C07 удаляет один тест `ObserveCollectionChanged` вместе с API. Для оставшегося потребителя проверять, что его список обновляется на каждое нужное изменение и перестаёт обновляться после освобождения владельца. |
| **Всего** | **85** | Результаты новых сценариев фиксируются по мере реализации C06–C10. |

## Проверки C06–C10

- **C06.** [Тесты шины](../../Tests/EditMode/EventBusTests.cs) проверяют один экземпляр у проектного и сценового потребителей, подписку с обычным токеном и Unity `ILifetime`, досрочную отписку, вложенную публикацию и продолжение доставки после ошибки. [Тесты валюты](../../Tests/EditMode/CurrencyObservationTests.cs) проверяют чтение актуального баланса при повторном подключении, принятие изменения до уведомления, повторную выдачу того же кошелька, одно уведомление о прямом изменении и отбор по `CurrencyId`. [Тесты инициализатора](../../Tests/EditMode/InitializationAndLazyLoadingTests.cs) проверяют доставку прогресса в главном потоке Unity после завершения шага в рабочем потоке и отбор уведомлений по текущему `AttemptId` при повторной попытке. [Тесты эффектов](../../Tests/EditMode/EffectTests.cs) и [модификаторов](../../Tests/EditMode/ModifierAndStatsTests.cs) проверяют отбор по `TargetId` и по паре `EntityId` и `Stat` соответственно. Повторное открытие экрана проверяется также на стороне WordArena в WA-145.
- **C07.** [SaveLifecycleTests](../../Tests/EditMode/SaveLifecycleTests.cs) входят в список Edit Mode и переключаются в Play Mode для проверки трёхсекундного интервала при `timeScale = 0`, повтора после сбоя, паузы через общий получатель и остановки автосохранения при `Dispose`. Покрыты DI и `new SaveService(path)`. Файловые тесты проверяют финальную запись и ошибку при завершении. [Тесты ввода](../../Tests/EditMode/ResourceAndNavigationTests.cs) проверяют вложенные блокировки и освобождение регистраций.
- **C08.** В Play Mode открыть два окна и два попапа из реальных Addressables-ассетов. Вызвать `Back` и `CloseAll`, проверить порядок слоёв, одну подложку, удержание блокировки до освобождения и выгрузку ассетов после закрытия. Проверить ввод верхнего слоя реальными кликами, фокусом, клавиатурой и захватом указателя. Повторить запрос того же ID во время загрузки, показа и после закрытия. Проверить освобождение панелей и загрузок при отмене и смене контейнера, а также отказ префаба без активного `UIDocument` до записи в историю.
- **C09.** Выполнить [проверки импортированного примера покупки](#проверка-импортированного-примера-покупки).
- **C10.** Подтвердить импорт и сборку чистого Player на сокращённом графе. Загрузку реального Addressables-ассета проверить отдельно в запущенном Player.
