---
id: IGC-16
title: Изолировать повторную инициализацию после ошибки фазы
status: Done
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-02T14:39:00Z'
labels: []
dependencies:
  - IGC-6
references:
  - https://github.com/IKaRus8/IkarGamesCore/pull/10
priority: low
type: Bug
ordinal: 16000
---

## Final Summary

<!-- SECTION:FINAL_SUMMARY:BEGIN -->
ProjectInitializer дожидается всей фазы перед возвратом обязательной ошибки. Повтор после завершения запуска получает отдельный прогресс и новый AttemptId. [PR #10](https://github.com/IKaRus8/IkarGamesCore/pull/10)
<!-- SECTION:FINAL_SUMMARY:END -->
