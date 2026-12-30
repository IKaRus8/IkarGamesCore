---
id: IGC-6
title: Перевести все уведомления Core на общий IEventBus
status: In Progress
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T19:53:00Z'
labels: []
dependencies:
  - IGC-4
  - IGC-5
references:
  - ResourceLoader/Interfaces/ILifetime.cs
  - CoreInstaller.cs
  - Domain/Events/Interfaces/IEventBus.cs
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Feature
ordinal: 6000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C06 · P1. Один IEventBus для уведомлений валют, прогресса, эффектов, модификаторов и остальных подсистем. Разместить независимые контракты в Core.Domain без ссылок на Unity, Core, UniRx и UniTask. Сохранить одну шину из ProjectContext для домена и Unity, привязку к ILifetime в Unity и досрочную отписку. Удалить параллельные каналы C# event, ValueRx, OnProgress, SubscribeChanged, EffectsChanged и обёртки SignalBus для тех же сообщений. Состояние читать у владельца, операции выполнять напрямую. Запись состояния выполняет сам владелец до Publish, независимо от порядка и исключений подписчиков.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 В чистом домене доступны публикация и отменяемая подписка без Unity. В Unity обе стороны используют тот же экземпляр IEventBus. Нет шины на каждую систему или сцену.
- [ ] #2 Типизированные сообщения неизменяемы. Подписчик отбирает изменения по CurrencyId, TargetId либо паре EntityId и Stat. Для прогресса учитывается только текущий AttemptId. Идентификатор экземпляра сервиса не требуется.
- [x] #3 Подписчик сам читает Balance и Progress при подключении. Шина доставляет только последующие изменения. Повтор значений не уведомляет, прогресс пустой инициализации проходит 0 → 1, трёх шагов — 0 → ⅓ → ⅔ → 1.
- [x] #4 Сообщения публикуются после фиксации данных. Ошибка или отписка обработчика не вызывает повторную оплату. Тесты подтверждают порядок, повторный вход, завершение lifetime и отсутствие дублирующей доставки.
- [ ] #5 Прямое изменение ICurrency уведомляет один раз. В одном контроллере повторный запрос валюты возвращает тот же кошелёк. Изменение другой валюты не обновляет счётчик. В ProjectContext один биндинг шины. Core.Domain не зависит от UniTask, а WaitForEnd остаётся в адаптере.
<!-- AC:END -->
