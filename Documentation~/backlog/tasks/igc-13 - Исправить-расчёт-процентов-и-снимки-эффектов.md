---
id: IGC-13
title: Исправить расчёт процентов и снимки эффектов
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-02T11:35:00Z'
labels: []
dependencies:
  - IGC-6
references:
  - Domain/ModifierSystem/ModifierSystem.cs
  - Domain/EffectSystem/EffectSystem.cs
  - https://github.com/IKaRus8/IkarGamesCore/pull/7
documentation:
  - Documentation~/PLAN.md
priority: low
type: Bug
ordinal: 13000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C13 · P2. Вызывать StatModifierCalculator даже с пустыми вкладами, возвращать независимые снимки GetEffects. Предоставить уже рассчитанные ID истёкших эффектов вместе с количеством, чтобы потребителю не приходилось сравнивать два списка. Все уведомления об эффектах и модификаторах идут через общий IEventBus.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 База процентного параметра 1,2 даёт 1 до, во время и после модификатора другой характеристики.
- [x] #2 Сохранённый снимок одного стака на три хода не изменяется после повторного наложения и тика. Полученные ID соответствуют только истёкшим эффектам выбранной цели.
- [x] #3 Изменение эффектов проверяется по TargetId, изменение модификатора — по EntityId и Stat. Подписчик игнорирует другую цель, сущность или характеристику. На одно изменение приходит одно сообщение, после завершения подписки вызовов нет.
<!-- AC:END -->
