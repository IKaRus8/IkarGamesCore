---
id: IGC-9
title: Убрать компоненты UGUI и TMP из общего интерфейса
status: In Progress
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T20:17:00Z'
labels: []
dependencies:
  - IGC-6
references:
  - UI/BuyButton.cs
  - Utilities/Extensions/UnityExtensions.cs
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 9000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C09 · P1. Удалить SimpleButton, BuyButton, SimpleToggle, SimpleToggleGroup, CurrencyTMPIconHelper, расширения Image и TMP_Text. Для взаимодействия использовать штатные элементы UI Toolkit. Обработчики Unity принимают ввод, уведомления фич идут через IEventBus. Оставить оформление цены, локализацию и иконки потребителю.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Пример UITK передаёт полный PurchaseResult с причиной отказа и TransactionId. Различаются недоступный товар и нехватка средств.
- [ ] #2 После отмены или ошибки кнопка принимает повторное нажатие, после повторной привязки один клик вызывает одну операцию.
- [ ] #3 Проверки ввода и поведения перенесены на UITK. Код и тесты виджетов не используют TMP, UGUI, UniRx, C# event и дополнительные каналы уведомлений.
<!-- AC:END -->
