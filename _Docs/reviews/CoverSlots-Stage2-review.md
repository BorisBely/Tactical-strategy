# Ревью: CoverSlots — блок 3.2, этап 2

**Дата:** 2026-12-24
**Ревьюер:** субагент `reviewer` (read-only, свежий контекст)
**Предмет:** пакет этапа 2 блока 3.2 (незакоммиченные изменения поверх `42846166`): `Assets/_Scripts/Unit/CoverSlots/*`, `CoverDemoController`, `CoverSlotInspectorWindow`, `UnitAnimControllerCoverHideSetup`, `Assets/Animations/UnitAnimController.controller`, `TacticalWorld`, `TacticalWorldBaker`, `ArenaCoverSpec`, `CoverTestArenaController`, тесты этапа 2/обновлённые тесты, `Tools/test-tiers.json`, документация (`CURRENT_STATE`, `OPEN_ITEMS` `D-18`/`D-19`, `DECISIONS` ADR-0017, план/контракт/инструкция, `PERFORMANCE_AUDIT`, `PERF_LOG`, метрики, `SESSION_LOG`, отчёт).
**Вердикт первого прохода:** `NEEDS_WORK` (1 blocker, 6 major, 5 minor).

## Находки первого прохода и статус

| # | Severity | Находка | Статус / правка |
|---|---|---|---|
| 1 | Blocker | Добавление слоя `CoverHide` последним меняет число слоёв (10) и ломает `WeaponHold`-инварианты: `WeaponHoldStateMappingTests` (WeaponHold последний) и `RunSprintLayerProbePlayModeTests` (`layerCount == 9`); `UnitAnimControllerWeaponHoldSetup.Validate` тоже требует WeaponHold последним. | **Исправлено:** слой `CoverHide` вставляется **перед** `WeaponHold` (индекс 8, `WeaponHold` остаётся 9/9; 10 слоёв); `UnitAnimControllerCoverHideSetup` проверяет порядок; `UnitAnimControllerCoverHideTests` пинит порядок; `RunSprintLayerProbePlayModeTests` обновлён на 10 слоёв (3/3 passed); `WeaponHoldStateMappingTests` 7/7 passed; `UnitAnimControllerWeaponHoldSetup` не менялся и проходит. |
| 2 | Major | `UnitCoverGhostVisual`: низкий Hide выставляет base layer weight 0, а `ApplyPeekPose` не возвращает 1 → после Hide off base-слой выключен; тест проверял только `HideApplied`/позицию. | **Исправлено:** `ApplyHidePose`/`ApplyPeekPose` всегда выставляют base=1, `CoverHide` 0/1, `WeaponHold` 0/1; `HideLayerToggle` проверяет вес base=1 после Hide on/off и `CoverHide` weight 1/0. |
| 3 | Major | `CoverSlotService.GetFallbackSlots`: условие `fallbacks.Count < _maxCount` при неполном наборе fallback заставляет перерезолвить зону на каждом псевдо-запросе (N=24: 15 fallback, каждый — до 96 кандидатов), искажая замер `D-19`. | **Исправлено:** `m_FallbackResolvedFor` кэширует зону по запрошенному максимуму (независимо от числа найденных точек); тест `FallbackSlots_AreCached_EvenWhenFewerThanBatchResolve` (EditMode). |
| 4 | Major | Панель `CoverDemoController` не считается UI: `Tick` проверял только левую панель и `IsPointerOverUi`, hover работал под панелью, клики могли проходить в RTS. | **Исправлено:** статический `CoverDemoController.IsPointerOverPanelArea()` (rect/visible из `OnGUI`), `CoverTestArenaController.IsPointerOverPanelArea()` возвращает true и для панели демо → учитывается `Tick` и `UiPointerUtility`/RTS-вводом. |
| 5 | Major | Idle early-out сбрасывался: `ClearPreviewInternal` ставил `m_LastMouse = NaN`, поэтому при неподвижной мыши над UI/панелью/вне земли каждый кадр повторялись `Tick`/raycast/clear. | **Исправлено:** `ClearPreviewInternal(bool _forceNextEvaluate=false)` сохраняет `m_LastMouse`; force-режим только при выключении/смене мира/публичном `ClearPreview`; idle-путь по UI теперь early-out. |
| 6 | Major | При выключенном демо `OnGUI`/`OnDrawGizmos` продолжали работать: статусные строки каждый GUI-проход, gizmo-слой слотов включён по умолчанию, метки рисовались независимо от `ShowLabels`; idle-тест не покрывал OnGUI/гизмо. | **Исправлено:** `OnGUI` при выключенном демо рисует только тумблер (без статусов/остальных тумблеров); `m_ShowSlotsPeek=false` по умолчанию; `OnDrawGizmos` — ранний выход при всех выключенных слоях и `DisableDebugDraw`; метки только при `ShowLabels` (лимиты). |
| 7 | Major | Повторный `CommitPreview` для того же юнита перезаписывал `m_Commitments[unitId]`, оставляя старый слот `Reserved` навсегда. | **Исправлено:** при существующей привязке `ReleaseUnit` до нового `TryReserve`; EditMode-тест `CommitPreview_SecondOrder_ReleasesOldSlot`. |
| 8 | Minor | Overflow-fallback всегда брал зону `_candidates[0]`, а не зону выбранного/ближайшего кандидата. | **Исправлено:** зона fallback = зона лучшего кандидата (или ближайшего к end point); `FindNearestCandidateIndex`. |
| 9 | Minor | TTL preview не проверялся на чтении и не обновлялся при cache-hit (стационарный hover истекал через 2 с). | **Исправлено:** `CoverSlotRegistry.GetState/TryGetOwner/CountState` учитывают `ExpiresAt`; `CoverAssignmentService.RefreshPreview` вызывается на cache-hit; тесты `Registry_PreviewExpiresOnRead_WhenTtlPassed`. |
| 10 | Minor | `Opening`/`Window` резолверы игнорировали `ProtectionCapabilities`; fallback не ограничен локальным радиусом. | **Исправлено:** `ZonePositionOpeningMath.AllowsSlot` для косяков; окно требует `CanPeek|CanObserveThrough`; `FallbackMaxRadius=10`, `maxAttempts` ограничен; тест `Opening_RespectsCapabilities_LeftJambOnly`. |
| 11 | Minor | Сигнатура призрака не учитывала архетип тела/визуальные моды. | **Исправлено частично:** добавлен `BodyArchetype` (`UnitBodyMeshSelector.CurrentArchetype`) в `CoverAppearanceSignature`/hash/Equals; камуфляж/моды вложений остаются ограничением (отмечено в отчёте). |
| 12 | Minor | Инспектор: fallback всегда 0 (считался глобально по `CopyAllSlots`, который не включает fallback), нет фильтра Kind. | **Исправлено:** fallback считается по зонам строки через `GetFallbackSlots`; добавлен фильтр `Kind` (All + enum); Room/Route/лимит строк остались. |
| 13 | Minor | Тест замера слабый: `results == n` тавтологично для 10/24, нет проверки `activeGhosts == hasSlot`; `SpawnButtons` ждёт до 2 с без границы. | **Исправлено:** добавлены проверки `activeGhosts == hasSlot`, `hasSlot == n` для 1/10 и `>= 10` для 24, `createdDuring >= 0`; таймаут `SpawnButtons` снижен до 1.2 с (реакция 0.32–0.5 с + кадры). `LogAssert.ignoreFailingMessages=true` — общая практика Long-тестов проекта. |
| 14 | Minor | Дрейф чисел в доках: `D-19` говорил «1/10/24 новых призраков» при 1/7/14 новых визуалах; метрики указывали 9 тестов `ArenaCoverSpecTests` при 11. | **Исправлено:** `D-19`/отчёт/`PERF_LOG`/`PERFORMANCE_AUDIT`/`CURRENT_STATE` используют 1/10/24 выделенных и 1/7/14 новых визуалов и значения `20261224-222405`; метрики — 11 тестов; `ArenaCoverSpecTests` + `WeaponHoldStateMappingTests` = 50/50. |

## Что подтвердил ревьюер (первый проход)

- Сверено с контрактом/планом/руководством: геометрия слотов (сторона/направление/высота/типы), `PeekKind`-приоритеты, правый tie-break угла, 3-м барьер = 2 слота, `HidePoseId`, fallback, приоритет группы, кэш/инвалидация, ленивость `TacticalWorld`.
- Проверены артефакты замеров: `[CoverHoverPerf]` (6.76/61.02/81.61 мс до правок; 1/8/12 новых визуалов), 491 слот (24/136/119/173/8/31), `Crouch_Hide` 0.204/0.523/0.926 м — совпадали с логами/доками; затем перемерено после исправлений (`20261224-222405`: 6.59/52.83/91.87 мс, 1/7/14 новых; `Crouch_Hide` без изменений).
- Проверены безопасность клона (порядок удаления, зависимости `RequireComponent`/`Joint`→`Rigidbody`, слой/материалы/Animator), реестр/назначения, отсутствие ПКМ-путей, `TacticalWorld` версия/сброс.
- Git-скоуп без CRLF-шума: только файлы пакета; секретов нет.

## Повторная проверка после исправлений

- EditMode targeted `TestResults/gate/20261224-222040`: **50/50 passed** (`CoverSlotResolverTests` 14, `CoverSlotRegistryAndAssignmentTests` 12, `TacticalWorldCoverSlotsTests` 4, `UnitAnimControllerCoverHideTests` 2, `ArenaCoverSpecTests` 11, `WeaponHoldStateMappingTests` 7), 0 failed/skipped.
- PlayMode targeted `TestResults/gate/20261224-222405`: **19/19 passed** (`CoverPoseMeasurementPlayModeTests` 2, `CoverDemoPlayModeTests` 8, `CoverTestArenaPlayModeTests` 6, `RunSprintLayerProbePlayModeTests` 3), 0 failed/skipped.
- Слой `CoverHide` применён batchmode: `[CoverHideSetup] VALIDATION PASS: CoverHide=8 WeaponHold=9/9 state=Crouch_Hide clip=Crouch_Hide`.
- Второй проход субагента `reviewer` после исправлений **не запускался**; закрытие находок подтверждено кодом/тестами выше.

## Что не проверялось

- Ручная визуальная приёмка демо-режима владельцем (призраки/прозрачность/подписи/Hide-слой/инспектор) — не выполнялась.
- Полный/quick gate и `tierIntegrity` (ожидаемые 954/399, 954/223, 0/176) — не запускались; targeted-прогоны `tierIntegrity` не проверяют.
- Профайлер/полный кадр с призраками на 100+ юнитах и `Q-01`-бюджеты — не снимались (`D-19`).
