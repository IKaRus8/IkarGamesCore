---
id: IGC-11
title: Добавить два примера подключения и руководство перехода с v2
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-01T22:25:00Z'
labels: []
dependencies:
  - IGC-1
  - IGC-2
  - IGC-10
references:
  - README.md
  - CoreInstaller.cs
  - https://github.com/IKaRus8/IkarGamesCore/pull/5
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 11000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C11 · P1. Подготовить импортируемые примеры Samples~ для экономики и UI Toolkit. Обновить README, таблицу установщиков и владельцев, версии плагинов, отличия перехода с v2, условия работы сохранений. Примеры используют одну шину IEventBus для всех уведомлений.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Пользователь по README запускает покупку, восстанавливает очередь и получает выбранный вариант ровно один раз без кода WordArena и копирования NUnit.
- [x] #2 Второй пример открывает окно и попап, обрабатывает отмену и повтор с корректным освобождением ресурсов и подписок.
- [x] #3 Для удалённых API описана замена. Показаны чтение начального состояния, типизированный Publish, Subscribe с ILifetime, единая регистрация шины и завершение подписчика.
<!-- AC:END -->
