---
id: IGC-8
title: Перевести навигацию и блокировку ввода на UI Toolkit
status: In Progress
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T20:17:00Z'
labels: []
dependencies:
  - IGC-6
  - IGC-7
references:
  - ScreenManager/ScreenManager.cs
  - ScreenManager/ScreensContainer.cs
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Feature
ordinal: 8000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C08 · P1. Сохранить IScreenManager, типизированные описания экранов, историю, очередь и Addressables. Убрать зависимость от Canvas, CanvasGroup, GraphicRaycaster и EventSystem. Владельцем порядка панелей, затемнения и ввода остаётся менеджер. При смене контейнера прерывать отложенные открытия и сбрасывать старую историю. Все уведомления, включая закрытие, вести через IEventBus с идентификатором экземпляра и временем жизни.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [ ] #1 В сцене без UGUI открыть два окна и два попапа, вызвать Back и CloseAll. Подложка одна, виден корректный порядок, доступен только верхний слой, блокировки сохраняются до освобождения.
- [ ] #2 Реальными действиями проверить клавиатуру, фокус, удержание и захват указателя, отсутствие сквозного клика до и после раскладки.
- [ ] #3 При отмене, смене сцены во время загрузки и неверном префабе гарантировано освобождение панелей и загрузок. Тот же ID открывается в новом контейнере без влияния старого уведомления.
<!-- AC:END -->
