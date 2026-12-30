---
id: IGC-4
title: Проверять суммы и списывать валюту целиком через TrySpend
status: Backlog
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T14:09:00Z'
labels: []
dependencies: []
references:
  - Domain/Currencies/Currency.cs
documentation:
  - Documentation~/PLAN.md
priority: high
type: Bug
ordinal: 4000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C04 · P0. Владелец правил — Currency. Валидировать сумму и конечность результата во всех публичных операциях, в том числе при вызове через CurrenciesController. Добавить полное списание TrySpend и сохранить документированное ограничение Remove снизу.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 Отрицательные значения, NaN, бесконечность, переполнение и нехватка на TrySpend не изменяют баланс и данные сохранения.
- [ ] #2 При успехе списывается вся сумма один раз. Нулевое изменение и отказ не порождают уведомлений. Доставка подтверждённого изменения через IEventBus проверяется в IGC-6.
- [ ] #3 Тесты проходят через модель и контроллер, в том числе для Remove(-2) и отрицательного Add. Общая проверка доступна владельцу оплаты.
<!-- AC:END -->
