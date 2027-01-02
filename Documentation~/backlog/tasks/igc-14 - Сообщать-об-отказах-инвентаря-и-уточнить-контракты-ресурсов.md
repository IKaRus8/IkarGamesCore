---
id: IGC-14
title: Сообщать об отказах инвентаря и уточнить контракты ресурсов
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-02T12:10:00Z'
labels: []
dependencies:
  - IGC-1
  - IGC-2
references:
  - Domain/Inventory/Inventory.cs
  - Domain/Purchase/PurchaseCostHandlers.cs
  - https://github.com/IKaRus8/IkarGamesCore/pull/8
documentation:
  - Documentation~/PLAN.md
priority: low
type: Feature
ordinal: 14000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C14 · P2. Добавить результат TrySet с причиной отказа. Использовать его при выдаче и не списывать запись до успеха. Описать формат ResourcePrice, расширение строк через обработчики, ключи Type и Id, границы Snapshot для наследников и ChoiceReward.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 При конфликте типов одного ID сохранены прежний предмет и отложенная награда. При успешной выдаче результат доступен вызывающему коду без разбора логов.
- [x] #2 Пример показывает регистрацию ресурса-купона и отказ для неподдерживаемого типа IPrice. Тесты различают одинаковые ID разных типов в цене и коллизию ID в инвентаре.
- [x] #3 Результат операции возвращается напрямую. Уведомления о подтверждённых изменениях передаются только через IEventBus.
<!-- AC:END -->
