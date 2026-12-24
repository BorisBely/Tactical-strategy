# CoverSlots — блок 3.2, этап 2: слоты, `Peek`/`Hide`, призрак, демо и диагностика

**Дата:** 2026-12-24
**Ветка / HEAD:** `main` / `42846166` + пакет этапа 2 (коммит этого пакета — см. `_Docs/SESSION_LOG.md`)
**План:** `_Docs/plans/NarrowPlaces_Cover_Plan_2026-12-23.md` §6 (этап 2)
**Контракт:** `_Docs/design/CoverSlot_Orders_Contract_2026-12-24.md`; `ADR-0017` + дополнение 2026-12-24
**Ревью:** `_Docs/reviews/CoverSlots-Stage2-review.md` (первый проход `NEEDS_WORK` → замечания исправлены; повторный проход не запускался)
**Статус:** этап 2 реализован; targeted-тесты зелёные; ждёт ручной визуальной приёмки демо-режима владельцем; `D-18`/`D-19` открыты; полный gate не запускался.

---

## Решения владельца 2026-12-24 (перед стартом)

- Карта этапа 1 `CoverTestArena` **утверждена** (ручная приёмка принята, замечаний нет).
- **Hover:** радиус **3 м**, приоритет — ближайший к курсору слот.
- **`Crouch_Hide`:** файл `Assets/Animations/New/Crouch_Hide.anim` в коммите есть → заглушку не использовать, подключать клип сразу. Замер показал верх тела 0.926 м (> низкого укрытия 0.75) → решение владельца: низкие слоты 0.75 показывать с текущим клипом (допущение), Hide-валидность по высоте 0.946 м — для остальных укрытий; долг `D-18`.
- **Hide-слой демо:** отдельный тумблер, по умолчанию выключен.

## Что сделано

### Слоты и геометрия (`Assets/_Scripts/Unit/CoverSlots/`)
- `CoverSlotTypes.cs`: `CoverPeekKind` (`None/SideLeft/SideRight/OverTop/DirectStanding/CrouchOver/Window`), существующий `CoverStance` переиспользован (`CoverSituation.cs`), `CoverExposure`, `CoverPoseIds`, `CoverPeekState`, `CoverHideState`, `CoverSlot`.
- `CoverSlotSpec.cs`: `CapsuleRadius 0.30`, `Clearance 0.05`, `SlotWidth 0.65`, `SlotStep 0.70`, `EndMargin 0.20`, `Standoff 0.45`, `SidePeekOffset 0.30`, `FallbackStep 0.70`, `FallbackMaxRadius 10.0`, `HoverRadius 3.0`, бакеты 12 м, `PreviewTtl 2.0`, `FallbackBatch 24`.
- `CoverSlotValidator.cs`: `ICoverSlotValidator`; `PhysicsCoverSlotValidator` — `NavMesh.SamplePosition` ≤0.5 м + `Physics.CheckCapsule` (маска Default/Obstacle/Vehicle; земля/юниты не мешают); `NullCoverSlotValidator` для тестов/инспектора.
- `CoverSlotResolver.cs`: слоты из `ProtectionZone`:
  - `Wall` — 0..N по длине (ширина слота/шаг/края), низкое → `CrouchOver` (присед), стоячее → `OverTop` (стоя), высокое → только боковой пик на концах; 3-м барьер → ровно 2 слота;
  - `Edge`/`Corner` — боковой пик (сторона по направлению/валидности, при равенстве правая);
  - `Obstacle` — слоты по граням OBB (высокие — боковой пик на концах граней);
  - `Opening` — 2 слота у косяков (`DirectStanding`, с проверкой `CanStepLeft/Right`), не в створе; `Window` — 1 слот (`Window`, проверка `CanPeek|CanObserveThrough`);
  - `Facing` — наружу из укрытия по конвенции `ZonePositionSurfaceMath.DesiredFacing` (лицом к укрытию/поверх него); `ObservationPoint`/`MuzzlePoint` из измеренных высот (`CrouchEye 0.95`, `StandingEye 1.60`, `CrouchAiming 0.835`, `StandOverhead 1.851`, `StandAiming 1.393`);
  - `Hide`: обычный присед (`CrouchHideMinHeight 1.122`) или `Crouch_Hide` (`CrouchHideCoverMinHeight 0.946`); низкие ≤0.755 принимаются с допущением `D-18`;
  - fallback: локальные точки вдоль/рядом с укрытием (радиус ≤10 м), без перекрытия существующих слотов; `SlotId = ZoneId*1000 + ordinal`, fallback `+500+i`.
- `CoverSlotService.cs`: ленивый индекс зон (бакеты 12 м), ленивое построение слотов по зоне, кэш слотов и fallback (`m_FallbackResolvedFor` — повторно не резолвит зону), `QuerySlotsNear` (сортировка по расстоянию к курсору, tie — `SlotId`), счётчики `QueryCount/ZoneResolveCount/FallbackResolveCount`.
- `CoverSlotRegistry.cs`: `Free/Preview/Reserved/Occupied`, владелец, TTL (`Preview` истекает при чтении по `_now` и явным `SweepExpired`), `ReleasePreview`, идемпотентность своего владельца, инвалидация по версии.
- `CoverAssignmentService.cs`: `CoverAssignmentRequest/Result/UnitCoverAssignment`; preview-сессия (`ReleasePreview`, `RefreshPreview`), приоритет — явный выбор → ближайший к точке/курсору слот → порядок → `UnitId`; при переполнении — локальный fallback зоны выбранного кандидата; кэш committed-привязки (`CommitPreview`/`TryOccupy`/`TryGetAssignment`/`ReleaseUnit`/`InvalidateOnProfile`/`InvalidateOnGeometry`), новый приказ освобождает старый слот; preview не заменяет committed-кэш.
- `CoverHidePose.cs`: слой `CoverHide`, состояние `Crouch_Hide`, путь к клипу.

### Аниматор
- `Assets/Animations/UnitAnimController.controller`: добавлен полнотелесный слой `CoverHide` (weight 0 по умолчанию, без маски, `Override`), состояние `Crouch_Hide` → клип `Assets/Animations/New/Crouch_Hide.anim`. Слой **вставлен перед `WeaponHold`** (индекс 8 из 10), чтобы `WeaponHold` остался последним.
- `Assets/_Scripts/Editor/UnitAnimControllerCoverHideSetup.cs`: меню `Polygone/Cover/Setup CoverHide Animator Layer` + `SetupBatch`; применён batchmode; лог `[CoverHideSetup] VALIDATION PASS: CoverHide=8 WeaponHold=9/9 state=Crouch_Hide clip=Crouch_Hide`.
- Измерение (`CoverPoseMeasurementPlayModeTests.Measure_CrouchHide_LowHidePose_MatchesCoverSpec`, Long): ствол 0.204 м (0.195–0.212), прицел 0.523 м (0.518–0.527), верх тела 0.926 м (Spine_02), голова 0.827 м, Hand_R 0.447–0.452; `UnitObservationSource` eye 1.600 м. Константы внесены в `ArenaCoverSpec` (`CrouchHideMuzzleHeight=0.204`, `CrouchHideSightHeight=0.523`, `CrouchHideTopHeight=0.926`, `CrouchHideCoverMinHeight=0.946`), замер в `_Docs/Metrics/CoverArena/CoverArena-measurements-pose-heights.md`.
- **`D-18`:** верх 0.926 м > низкого укрытия 0.75 м — критерий «верх ниже укрытия» для 0.75 не выполнен; решение владельца 2026-12-24 принято и записано; возврат на этапе 3.

### Призрак, hover, демо, диагностика
- `UnitCoverGhostAppearance.cs`: сигнатура `WeaponId/HeadId/BackId/ArmorIndex/Gender/BodyArchetype/Hash` (по ID определений и компонентам `UnitEquipment/UnitHeadEquipment/UnitBackEquipment/MissionPrepUnitArmorVisualController/UnitCharacterAppearance/UnitBodyMeshSelector`).
- `UnitCoverGhostVisual.cs`: презентационный клон из исходного юнита под неактивным holder (Awake/OnEnable не выполняются), удаление всех `MonoBehaviour` в dependency-safe порядке (кэш `RequireComponent`), `NavMeshAgent/Collider/Joint/Rigidbody/CharacterController/AudioSource/Light/ParticleSystem/LODGroup`; один `Animator` (`cullingMode=AlwaysAnimate`, поза через `SetBaseParameters` + `CrossFadeInFixedTime`, затем `enabled=false`); материалы-призраки (кэш `s_GhostBySource`), слой 2 (Ignore Raycast), без теней/рефлекшенов; `Show`/`Hide`; восстановление весов слоёв (base=1, `CoverHide` 0/1, `WeaponHold` 0/1).
- `UnitCoverGhostPool.cs`: пул по сигнатуре; активные визуалы переиспользуются/создаются по требованию; `HideAll`/`DestroyAll`; счётчики `CreatedCount/VisualCount/ActiveCount`.
- `CoverHoverPreview.cs`: локальный запрос слотов в радиусе 3 м, preview-назначение, кэш по (точка, выделение, геометрия), обновление TTL preview при cache-hit, счётчики `EvaluationCount/QueryCount/CacheHitCount`.
- `CoverDemoController.cs`: создаётся `CoverTestArenaController.Start` (`Ensure`), включает `UseNewCoverSlots`; подписка на `SelectionChanged`; `Tick` вызывается из существующего `CoverTestArenaController.Update`; при неподвижной мыши/без выделения/над панелью — ранний выход (без роста heap); панель справа сверху (Демо/Призраки/Hide-слой/Слоты Peek/Hide/Зоны/Эталон/Подписи/Заморозка), статус-строки только при включённом демо; панель — UI (`IsPointerOverPanelArea` учитывает обе панели); подписи мира (лимит 32); gizmo-слои по умолчанию выключены, метки только при «Подписи» (лимиты 240 слотов/120 зон/60 меток), `PerformanceIsolation.DisableDebugDraw`.
- `CoverSlotDebugDraw.cs`: цвета/форма слотов, `FormatSlotLabel`.
- `Assets/_Scripts/Editor/CoverSlotInspectorWindow.cs` (`Tools/Cover/Cover Slot Inspector`): сравнение `ArenaCoverPiece` ↔ зоны ↔ слоты/fallback, фильтры Kind/Room/Route, лимит строк, проблемные строки; только редактор.
- `TacticalWorld.cs`: `m_UseNewCoverSlots` (по умолчанию false; `SetUseNewCoverSlots`), `m_GeometryVersion` + `GeometryVersion`/`NextGeometryVersion`; `ReplaceZones` монотонно растит версию (учитывает версию записей, проставляет её всем записям) и сбрасывает новые сервисы; ленивые `CoverSlots/CoverSlotRegistry/CoverAssignments`; `TacticalWorldBaker` передаёт `NextGeometryVersion()`.
- `CoverTestArenaController.cs`: поле `CoverDemo` + `Ensure` в `Start`, `Tick` в `Update`, `IsPointerOverPanelArea` учитывает панель демо.
- `ArenaCoverSpec.cs`: `CrouchHide*` константы и `CrouchHideCoverMinHeight`.

## Ревью первого прохода и исправления

Первый проход: `NEEDS_WORK` (1 blocker, 6 major, 5 minor) — см. `_Docs/reviews/CoverSlots-Stage2-review.md`. Исправлено:
- **Blocker:** новый слой ломал инварианты `WeaponHoldStateMappingTests` (WeaponHold последний) и `RunSprintLayerProbePlayModeTests` (9 слоёв) → `CoverHide` вставлен перед `WeaponHold` (10 слоёв, WeaponHold последний); `WeaponHoldStateMappingTests` 7/7 проходит; `RunSprintLayerProbePlayModeTests` обновлён на 10 слоёв и 3/3 проходит.
- **Major:** (1) `ApplyHidePose`/`ApplyPeekPose` восстанавливают вес base layer и `CoverHide` при переключении Hide off; тест проверяет. (2) `CoverSlotService` кэширует fallback по `m_FallbackResolvedFor` независимо от числа найденных точек; тест. (3) панель демо учитывается `IsPointerOverPanelArea` (hover и RTS-клики не проходят сквозь панель). (4) `ClearPreviewInternal` сохраняет `m_LastMouse` (idle early-out по UI/off-ground не сбрасывается); force-флаг только при выключении/смене мира. (5) `OnGUI` при выключенном демо рисует только тумблер, без статусов; gizmo/подписи по умолчанию выключены, метки только при `ShowLabels`, `OnDrawGizmos` — ранний выход. (6) повторный `CommitPreview` освобождает старый слот/привязку; тест `CommitPreview_SecondOrder_ReleasesOldSlot`.
- **Minor:** fallback берёт зону выбранного/ближайшего кандидата; TTL проверяется при чтении и обновляется на cache-hit; `Opening`/`Window` учитывают `Capabilities`; fallback ограничен локальным радиусом 10 м; в сигнатуру призрака добавлен `BodyArchetype`; инспектор считает fallback по зонам и имеет фильтр `Kind`; тест замера усилен (`activeGhosts == hasSlot`, `hasSlot` для 10), `SpawnButtons` ждёт до 1.2 с; доки синхронизированы (`D-19` — 1/10/24 выделенных, 1/7/14 новых визуалов; `ArenaCoverSpecTests` — 11 тестов).
- Повторный проход ревью не запускался (правки проверены targeted-тестами).

## Проверки

- **EditMode targeted** `Tools/gate.ps1 -Filter "CoverSlotResolverTests;CoverSlotRegistryAndAssignmentTests;TacticalWorldCoverSlotsTests;UnitAnimControllerCoverHideTests;ArenaCoverSpecTests;WeaponHoldStateMappingTests" -EditModeOnly` → `TestResults/gate/20261224-222040`: **50/50 passed** (43 cover-теста + `WeaponHoldStateMappingTests` 7), 0 failed/skipped.
  Покрыто: низкое/стоячее/высокое укрытие, 3-м=2 слота, `CrouchOver`/`OverTop`/боковой пик/tie-right, fallback налево при невалидном правом, `Window`, `Opening` (2 косяка, capabilities left-only), `Obstacle`, невалидный валидатор, слишком низкое укрытие, mid-height → `OverTop`+`Crouch_Hide`, fallback 4 позиции без пересечений, registry lifecycle/TTL/чтение с истечением/preview-сессия/инвалидация версии, preview назначения по порядку+fallback, пропуск занятого, отсутствие глобального поиска, commit/cache/recommit/invalidations/fallback-не-коммитится, fallback-кэш, `TacticalWorld` флаг/версия/сброс сервисов, аниматор (`CoverHide` перед `WeaponHold`, 10 слоёв, клип/loop), `ArenaCoverSpecTests` 11.
- **PlayMode targeted** `Tools/gate.ps1 -Filter "CoverPoseMeasurementPlayModeTests;CoverDemoPlayModeTests;CoverTestArenaPlayModeTests;RunSprintLayerProbePlayModeTests" -PlayModeOnly` → `TestResults/gate/20261224-222405`: **19/19 passed** (16 cover Long + `RunSprintLayerProbe` 3), 0 failed/skipped (~62 с).
  Покрыто: позы Stand/Crouch/Aiming/HipFire/Overhead + `Crouch_Hide`; boot демо (флаг, сервисы, слоты, 0 призраков/выбора, Hide off); слоты арены на NavMesh и все `PeekKind` (491 слот: CrouchOver 24/OverTop 136/SideLeft 119/SideRight 173/Window 8/DirectStanding 31); hover 1 юнита (призрак в `Peek`-позе, реальный визуал, без геймплейных компонентов/коллайдеров/Rigidbody/NavMeshAgent, слой 2, состояние `Preview`, владелец, повтор из кэша без роста heap, уход с укрытия — очистка/`Free`); 2 юнита с разным оружием — разные сигнатуры/призраки; Hide-тумблер — `HideState` на слое `CoverHide` (weight 1), base layer активен, после выключения вес 0 и base 1; idle — нет переоценок/роста heap, `Tick` без аллокаций; ПКМ-клик не создаёт `Reserved/Occupied`/commitment и не меняет выделение.
- **Замер** (`[CoverHoverPerf]`, `20261224-222405`, мышь уведена от укрытия, чтобы исключить авто-Tick): N=1 — 6.59 мс / +147 456 Б (1 нов. визуал); N=10 — 52.83 мс / +1 024 000 Б (7 нов.); N=24 — 91.87 мс / +2 154 496 Б (14 нов., 15 fallback, 24 активных призрака); повтор из кэша — 0 Б; idle `Tick` — 0 Б. До кэша `RequireComponent`: ~55–70 мс / ~7.8 МБ на визуал (1/10/24 = 57/419/835 мс). `GC.GetAllocatedBytesForCurrentThread` в Unity Mono возвращает 0 — используется `GC.GetTotalMemory(false)` (порог теста ≤ 8 КБ на кэш/idle).
- **Регрессия:** `CoverTestArenaPlayModeTests` 6/6; в `SpawnButtons_SpawnTenPerClick_SelectAndOrderArenaUnits` ожидание реакции команды (0.32–0.5 с realtime) заменено с 2 кадров на до 1.2 с — тест падал детерминированно при быстрых кадрах (команда ещё в `WaitForSecondsRealtime`); ассерт `HasMoveIntent` сохранён. `WeaponHoldStateMappingTests` 7/7, `RunSprintLayerProbePlayModeTests` 3/3.
- `Tools/perf-audit.ps1 -Check`, `Tools/check-docs.ps1` — см. `SESSION_LOG.md`/коммит.

## Нагрузка / ленивость

- Новых `Update`/тикеров нет: `CoverDemoController.Tick` вызывается из существующего `CoverTestArenaController.Update`; при выключенном демо/неподвижной мыши/отсутствии выделения/курсоре над UI — ранний выход (чтение `Mouse.current` + сравнение экранной позиции); в покое 0 переоценок и 0 роста heap (тест).
- Слоты/индекс/fallback строятся лениво по зоне при первом локальном запросе; `QuerySlotsNear` — по бакетам 12 м и только зоны в радиусе 3 м + слоты в радиусе; сортировка вставками без делегатов.
- Призраки: пул по сигнатуре; вне preview неактивны; после позы `Animator.enabled=false`; без `MonoBehaviour`/физики; холодное создание ~6–8 мс/~150 КБ на новую сигнатуру (`D-19`); 24 выделенных с 14 новыми сигнатурами ≈92 мс на первый hover (порог не согласован, `Q-01`).
- `CoverSlotDebugDraw`/инспектор — редактор/явный debug; gizmo-слои по умолчанию выключены; `PerformanceIsolation.DisableDebugDraw` учитывается.
- `PERFORMANCE_AUDIT.md` — строка `MECH-AI-06`; `PERF_LOG.md` — запись 2026-12-24.

## Ограничения / не проверено

- **Ручная визуальная приёмка демо-режима владельцем** (призраки/подписи/Hide-слой, вид и прозрачность материалов призрака, поза) не выполнялась.
- **`D-18`:** `Crouch_Hide` не скрывает за 0.75 (верх 0.926); этап 3 — новый/исправленный клип или пересмотр высоты укрытия.
- **`D-19`:** первый hover на 24 выделенных с новыми сигнатурами ≈92 мс одним кадром; порог/оптимизация — по `Q-01`/до этапа 4.
- Side-peek призрак показывает позицию/стойку/направление (`PeekState.Position` со смещением), но не отдельный наклон корпуса/анимацию лука — калибровка/визуальный наклон на этапе 3/4.
- Сигнатура призрака включает оружие/голову/спину/броню/пол/архетип тела, но не камуфляж/визуальные моды вложений — при их различии возможен общий визуал; фиксировать/расширять на этапе 3/4.
- Fallback строится геометрически вдоль укрытия в радиусе 10 м (NavMesh/clearance); явные fallback-метаданные с исключением дверей/проходов — этап 3.
- `CoverAssignmentService` committed-кэш покрыт EditMode-тестами; в демо hover не коммитит (ПКМ-приказов нет — этап 4a).
- Полный gate не запускался; `test-tiers.json` обновлён расчётно (full 954/399, quick 954/223, long 0/176) — `tierIntegrity` будет проверен при tier-прогоне.
- `RunSprintLayerProbePlayModeTests` обновлён на 10 слоёв (осознанное изменение после добавления `CoverHide`).
