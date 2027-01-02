# IGC-12 · Проверка кандидата IkarGames Core

**Обновление игр пока заблокировано.** Чистый проект прошёл проверки. Компилятор WordArena с библиотеками кандидата выдал 23 ошибки. В IdleCampaign и Survival при чтении кода также найдены несовместимые вызовы. В IGC-12 игры и их зависимости оставлены без изменений, новых запусков Unity не было.

Кандидат [16371de4a149b5f5e07b8c8f3fc14215fabe5ee7](https://github.com/IKaRus8/IkarGamesCore/commit/16371de4a149b5f5e07b8c8f3fc14215fabe5ee7) из [PR #5](https://github.com/IKaRus8/IkarGamesCore/pull/5) следует фиксировать по SHA. В манифесте всё ещё указана версия `2.0.0`. Между проверенным коммитом `cd4a8d6` и кандидатом изменились только план и карточка IGC-11, поэтому результаты применимы к кандидату.

## Потребители

Срез от 2 января 2027 года. Во всех трёх рабочих копиях есть локальные правки, указаны базовые HEAD. Версия Unity везде `6000.7.1f1`. Манифесты и lock-файлы совпадали с Git.

| Игра | HEAD рабочей копии | Подключённый Core |
| --- | --- | --- |
| WordArena с правками WA-141 | `3464a8a9d3afb61751f37780f051b66d0df3ce2c` | `v2.0.0` · `735ad18655499e67014bf8aa2067f405855ab6f5` |
| IdleCampaign | `461fd72723861f3a774930fba09df025ff89b3c1` | `1ae2c183f96f0adc3352703e0f5e890b61e0c570` |
| Survival | `6c8a72a0fa5f4fb1fd6fff8f79a7d62cb8224e3d` | `v2.0.0` · `735ad18655499e67014bf8aa2067f405855ab6f5` |

**WordArena.** Один проход Roslyn по 632 файлам сборки WordArena со ссылками Bee и всеми 19 DLL Core кандидата завершился с кодом 1. Разрешение ссылок asmdef в Unity не проверялось. Это первые обнаруженные ошибки.

- WA-146. Семь CS0234 и четырнадцать CS0246 связаны с удалением `Core.UI`, `SimpleButton`, `SimpleToggle` и `SimpleToggleGroup`. Затронуты навигация, книги, герои и магазин.
- WA-147. Две CS0535 в `CurrencyPurchaseCostHandler.cs:9` и `InventoryPurchaseCostHandler.cs:10`. Оба обработчика должны реализовать `IPurchaseCostHandler.Resolve(string, string)`.
- Дополнительно при чтении кода обнаружены `ValueRx` в ShopScreenPresenter и `SubscribeChanged` в BattlePowerPresenter (WA-145), а также `PlayUntilFinished` в CharacterSpriteService (WA-147).

**IdleCampaign.** В `BootInitialization.cs:44` старый конструктор ProjectInitializer. Передать общую шину IEventBus первым аргументом и добавить ссылку на Core.Domain в UI.asmdef.

**Survival.** В SettingsPopupPresenter и GameEndedPopupPresenter вызовы Close и SubscribeClose через интерфейс экрана нужно заменить на IScreenManager.Close и ScreenClosed. Для подписок с ILifetime в GameEndedPopupPresenter и OrbSystem требуется импорт Core.Events.

Эти препятствия соответствуют [изменениям API](../../README.md#upgrade-from-v2). Регрессий Core в проверенных сценариях чистого проекта не выявлено. Для IdleCampaign и Survival выполнен только статический просмотр.

## Чистый проект и сохранения

- [Стенд](README.md#чистый-проект-на-unity-600071f1) с локальным подключением `file:`, Windows 11, DX11 и Extenject 9.2.0. Подтверждены импорт UPM, повторное открытие и 22 asmdef пакета. Win64 с NavigationDemo и контентом Addressables собран без ошибок и предупреждений. Тестовых DLL в Player нет.
- В `registered-packages.tsv` 20 пакетов, включая Core. Прямые зависимости совпали с [манифестом](../../package.json) — UniTask 2.5.11, Addressables 4.2.0, Newtonsoft.Json 3.2.2 и UIElements 1.0.0. Остальной граф включает Scriptable Build Pipeline 4.0.3, Profiling Core 1.0.3, Test Framework 1.9.0, com.unity.ext.nunit 2.1.1 и модули `com.unity.modules.*` версии 1.0.0 — accessibility, animation, assetbundle, hierarchycore, imageconversion, imgui, jsonserialize, physics, ui, unitywebrequest и unitywebrequestassetbundle.
- В Play Mode дважды прошли открытие окна, отмену попапа в очереди, повтор с тем же ID и возврат ввода. В Economy после перезапуска Unity восстановились 75 монет и выбор награды. После выдачи осталось 95 монет и пустая очередь.
- При сверке XML из `%TEMP%/IGC11-QA-a2d1ab-retry/Artifacts` подтверждены 182 уникальных успешных случая. Из `editmode-all-final` приняты 165 Core, 11 ShopPurchase и 4 Economy. Два упавших случая Navigation после исправлений прошли вместе в `editmode-navigation-test-isolation`.
- Отдельная проба IGC-12 в двух процессах PowerShell на готовых DLL. JsonSaveStore v2 из WordArena записал искусственный профиль. JsonSaveStore и Inventory кандидата прочитали `save.gold` со значением 41 и обычную PendingReward `qa-pending` в `save.inventory` с источником `qa-purchase` и 12 gold. Игровой конвертер и выдача награды в этой пробе не участвовали.

### Покрытие v2

Из [85 тестов v2](v2-expected-editmode.txt) у 79 совпали полные имена. Для остальных шести сверены [сценарии](README.md#исходное-покрытие-edit-mode) и [текущий список](current-editmode.txt).

1. ShopPurchase проверяет подтверждение и результат покупки. Иконки BuyButton и запасное имя TMP перешли в ответственность игры.
2. Вместо начального события ValueRx проверяются чтение баланса, будущие изменения и отписка.
3. Сохранение баланса проверяется и без подписчиков.
4. Ошибка обработчика регистрируется, доставка другим подписчикам продолжается.
5. Вместо подложки UGUI проверяются слои UI Toolkit, единственный фон попапов и его снятие.
6. Тест ObserveCollectionChanged удалён вместе с API. Изменения списка и прекращение обновлений остаются проверкой потребителя.

## Условие продолжения и откат

Критерий №2 открыт. После адаптации WordArena зафиксировать SHA Core в lock и проверить единую шину после смены сцены (WA-145), интерфейсы и ввод (WA-146), покупку, анимации, паузу, копию старого профиля с [игровым конвертером](../../README.md#existing-saves-and-json-converters) и однократную выдачу после перезапуска (WA-147).

Перед пробным переключением сохранить состояние игры и копию профиля с резервным файлом. Для отката закрыть приложение, вернуть только правки миграции, восстановить согласованные `Packages/manifest.json` и `Packages/packages-lock.json` с ревизиями из таблицы, затем исходный профиль и его резервную копию. После открытия сверить SHA и состояние профиля.
