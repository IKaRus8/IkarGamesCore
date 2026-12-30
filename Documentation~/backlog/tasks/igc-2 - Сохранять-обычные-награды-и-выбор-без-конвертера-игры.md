---
id: IGC-2
title: Сохранять обычные награды и выбор без конвертера игры
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T15:24:00Z'
labels: []
dependencies:
  - IGC-3
references:
  - Domain/Rewards/PendingReward.cs
  - Domain/Saves/JsonSaveStore.cs
documentation:
  - Documentation~/PLAN.md
priority: high
type: Bug
ordinal: 2000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C02 · P0. Core отвечает за запись и чтение собственных PendingReward и ChoiceReward в JsonSaveStore. Сейчас чтение абстрактного InventoryItem может упасть сразу после Flush. Оставить проекту поддержку его предметов и приоритет явно заданного конвертера.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 В обычном хранилище без конвертера игры купить награду и выбор из двух вариантов. Очередь читается сразу после Flush и после открытия файла.
- [x] #2 ID записи, источник, типы, суммы и порядок вариантов сохраняются. Выбор второго варианта применяется ровно один раз и не оставляет запись в очереди.
- [x] #3 Профиль v2 с конвертером потребителя читается без потери предметов. Пример и тесты проверяют оба вида наград, включая вариант ChoiceReward.
<!-- AC:END -->
