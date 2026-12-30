---
id: IGC-7
title: Убрать UniRx из автосохранения и управления подписками
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T19:28:00Z'
labels: []
dependencies:
  - IGC-5
references:
  - Saves/SaveService.cs
  - ScreenManager/ScreenInput.cs
  - Saves/SaveApplicationPauseReceiver.cs
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 7000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C07 · P1. Перевести SaveService на ожидание UniTask с отменой и штатный вход жизненного цикла Unity. Для уведомлений сервисов использовать только общий IEventBus. В ScreenInput заменить Disposable.Create идемпотентными регистрациями. Удалить UniRxExtensions и перенести нужные проверки.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 При timeScale = 0 запись выполняется раз в три секунды. OnApplicationPause(true) и завершение владельца вызывают Flush, false не запускает преждевременную запись.
- [x] #2 Проверены DI и прямое создание SaveService с путём. После сбоя запись повторяется, после Dispose фоновые операции прекращаются, нет дублирующего получателя паузы.
- [x] #3 Две вложенные блокировки снимаются независимо. Повторный Dispose безопасен, регистрации корней освобождаются. Тесты не требуют MainThreadDispatcher.
<!-- AC:END -->
