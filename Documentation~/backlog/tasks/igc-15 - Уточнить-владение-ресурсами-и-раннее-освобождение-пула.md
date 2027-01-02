---
id: IGC-15
title: Уточнить владение ресурсами и раннее освобождение пула
status: Done
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-02T14:21:00Z'
labels: []
dependencies:
  - IGC-5
references:
  - https://github.com/IKaRus8/IkarGamesCore/pull/9
priority: low
type: Chore
ordinal: 15000
---

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
LoadAndConvertAsync копирует данные до освобождения ресурса. При замене пул уничтожает выданные и свободные экземпляры, затем освобождает префаб. Повторный Dispose безопасен. [PR #9](https://github.com/IKaRus8/IkarGamesCore/pull/9)
<!-- SECTION:FINAL_SUMMARY:END -->
