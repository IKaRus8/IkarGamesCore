---
id: IGC-12
title: Проверить кандидата Core в чистом проекте и WordArena
status: In Progress
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-02T10:34:00Z'
labels: []
dependencies:
  - IGC-11
references:
  - package.json
  - Tests/EditMode
  - https://github.com/IKaRus8/IkarGamesCore/pull/6
documentation:
  - Documentation~/PLAN.md
  - Documentation~/Integration~/IGC-12.md
priority: medium
type: Chore
ordinal: 12000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C12 · P1. Собрать и проверить зафиксированную ревизию единого пакета до смены рабочего тега у потребителя. Передать кандидат в WordArena заранее. Внешнее условие завершения — результаты проверок WA-145, WA-146 и WA-147 на этом кандидате. Для их начала опубликованный релиз и закрытие IGC-12 не нужны.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 Указаны SHA, версия Unity, фактический граф и несовместимые изменения. Пройдены чистая установка, Player, Edit Mode и Play Mode UI Toolkit. Замены исходных тестов учтены по сценариям.
- [ ] #2 В WordArena проверены единый IEventBus после повторной загрузки сцены, интерфейсы, покупка, пауза, старый профиль и выдача после перезапуска.
- [x] #3 Результаты привязаны к ревизии кандидата. Известные проблемы потребителя отделены от регрессий Core. Указаны действия для отката к согласованным версиям.
<!-- AC:END -->
