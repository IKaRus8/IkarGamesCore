---
id: IGC-5
title: Подготовить минимальный Unity-проект для проверки интеграции
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2026-12-30T14:53:00Z'
labels: []
dependencies: []
references:
  - package.json
  - Tests/EditMode/Core.Tests.EditMode.asmdef
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 5000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C05 · P1. Зафиксировать исходные сценарии v2.0.0 для проверки одного UPM-пакета независимо от WordArena. Отделить обязательные зависимости от транзитивных и тестовых. Проект проверки не должен попадать в импортируемые ассеты пакета.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 На Unity 6000.7.1f1 воспроизводится подключение через UPM с настройкой Addressables, с testables и без них.
- [x] #2 Сверены package.json, asmdef, подключения плагинов и фактический граф разрешённых зависимостей. Подготовлен сценарий сборки Player.
- [x] #3 Зафиксировано покрытие навигации, уведомлений и сохранений. Для 85 исходных случаев Edit Mode определено, какие проверки сохранять или заменить при изменении API.
<!-- AC:END -->
