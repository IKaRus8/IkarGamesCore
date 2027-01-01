---
id: IGC-10
title: Снять зависимости от UniRx, UGUI, TMP и DOTween
status: Review
assignee: []
created_date: '2026-12-30T14:07:00Z'
updated_date: '2027-01-01T15:29:00Z'
labels: []
dependencies:
  - IGC-8
  - IGC-9
references:
  - package.json
  - Core.asmdef
  - Utilities/Core.Utilities.asmdef
  - Documentation~/Integration~/Test-Integration.ps1
  - https://github.com/IKaRus8/IkarGamesCore/pull/4
documentation:
  - Documentation~/PLAN.md
priority: medium
type: Chore
ordinal: 10000
---

## Description

<!-- SECTION:DESCRIPTION:BEGIN -->
C10 · P1. Удалить прямые зависимости com.neuecc.unirx и com.unity.ugui, ссылки UnityEngine.UI, Unity.TextMeshPro и UniRx из сборок и тестов. Исключить PlayUntilFinished из Core. Проверить отсутствие DOCounter после удаления расширений TMP в IGC-9. Убрать требования DOTween и аудиомодуля. Отдельно проверить удаление physics2d и unitywebrequestwww после исключения UniRx. Поставлять один пакет.
<!-- SECTION:DESCRIPTION:END -->

## Acceptance Criteria
<!-- AC:BEGIN -->
- [x] #1 В минимальном проекте без UGUI, TMP, UniRx и DOTween пакет импортируется, тесты компилируются, Player собирается. Проверены asmdef интеграций UniTask и конфигурация Zenject.
- [x] #2 Проверен результат без Physics2D и UnityWebRequestWWW. Снять прямые зависимости, если они больше не нужны, иначе указать конкретного оставшегося потребителя.
- [x] #3 Сохранены UIElements, UniTask, Addressables, Newtonsoft.Json и Zenject. Нет подмен или правок сторонних библиотек, граф сверяется по разрешённым версиям.
<!-- AC:END -->
