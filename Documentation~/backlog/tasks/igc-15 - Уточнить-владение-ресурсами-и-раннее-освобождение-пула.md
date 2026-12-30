---
id: IGC-15
title: Уточнить владение ресурсами и раннее освобождение пула
status: Backlog
assignee: []
created_date: '2026-12-30T14:07:00Z'
labels: []
dependencies:
  - IGC-5
references:
  - ResourceLoader/ResourcesLoadService.cs
  - Pools/PoolController.cs
documentation:
  - Documentation~/PLAN.md
priority: low
type: Chore
ordinal: 15000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C15 · P2. Для копируемых данных дать безопасное преобразование до Release. Живые объекты загружать через LoadAsync с ILifetime. Определить владельца префаба и экземпляров PoolController, включая раннюю замену пула и повторное освобождение.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 С реальным AssetBundle и одним владельцем модель доступна после освобождения handle, живой объект защищён на период использования.
- [ ] #2 Проверены отмена при загрузке, замена пула при живом родителе и двойной Dispose. Нет необработанных исключений или повторного освобождения.
- [ ] #3 Описаны гарантии хранения и освобождения объектов после прогрева, выгрузки и замены.
<!-- AC:END -->
