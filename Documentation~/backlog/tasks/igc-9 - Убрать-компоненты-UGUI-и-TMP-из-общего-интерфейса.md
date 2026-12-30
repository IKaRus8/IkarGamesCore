---
id: IGC-9
title: Убрать компоненты UGUI и TMP из общего интерфейса
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T21:38:00Z'
labels: []
dependencies:
  - IGC-6
references:
  - Utilities/Extensions/UnityExtensions.cs
  - Samples~/ShopPurchase/ShopPurchaseExample.cs
  - Samples~/ShopPurchase/Editor/ShopPurchaseExampleTests.cs
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 9000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C09 · P1. Удалить SimpleButton, BuyButton, SimpleToggle, SimpleToggleGroup, CurrencyTMPIconHelper, расширения Image и TMP_Text. Для взаимодействия использовать штатные элементы UI Toolkit. Обработчики Unity принимают ввод, уведомления фич идут через IEventBus. Оставить оформление цены, локализацию и иконки потребителю. Пример покупки разместить в Samples~ с собственными проверками. Убрать опустевшую сборку Core.UI.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Проверяемый пример в Samples~ использует штатную Button UI Toolkit и передаёт полный PurchaseResult с причиной отказа и TransactionId. Различаются недоступный товар и нехватка средств. Пустой сборки Core.UI в пакете нет.
- [x] #2 После отмены или ошибки кнопка принимает повторное нажатие, после повторной привязки один клик вызывает одну операцию.
- [x] #3 Проверки ввода и поведения перенесены на UITK. Код и тесты виджетов не используют TMP, UGUI, UniRx, C# event и дополнительные каналы уведомлений.
<!-- AC:END -->
