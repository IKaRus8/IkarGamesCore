---
id: IGC-3
title: Защитить инвентарь от пересечения с ключом валюты
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T14:57:00Z'
labels: []
dependencies: []
references:
  - Domain/Currencies/CurrenciesController.cs
  - Domain/Inventory/Inventory.cs
documentation:
  - Documentation~/PLAN.md
priority: high
type: Bug
ordinal: 3000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C03 · P0. Ключ валюты save.{id} совпадает с save.inventory при ID inventory. Отклонять зарезервированный ID до чтения и кэширования, документировать занятые ключи. Существующие профили не переписывать автоматически.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Проверены оба порядка создания валюты и инвентаря. Конфликт даёт понятную ошибку с ID до изменения хранилища.
- [x] #2 После Flush и перезапуска save.inventory остаётся словарём. Предметы, очередь и прежние балансы сохранены.
<!-- AC:END -->
