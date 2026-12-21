# Отчёт пакета: `VisionService` — единый сервис зрения (блок 3 §3.1)

**Дата:** 2026-12-20…2026-12-21
**База:** `main` / `87a1409b` (код зрения не менялся с `1ecc35d8`)
**План:** `_Docs/plans/VisionService_Plan_2026-12-18.md`
**Контракт:** `_Docs/design/VisionService_Contract_2026-12-18.md`
**Статус:** задачи 1–5 выполнены (код, тесты, baseline/after-final ×3, телеметрия); независимое ревью `reviewer` — два прохода `NEEDS_WORK` (major/minor исправлены, `_Docs/reviews/VisionService-review.md`); `Tools/gate.ps1 -Tier full` пройден: EditMode 903/903, PlayMode 377/377 (long=154), skipped 0, `tierIntegrity.verified=true`, `success=true` (`TestResults/gate/20261221-024101`); цель по перф-срезу в плотном бою достигнута частично — см. §5.

---

## 1. Что сделано

### Задача 1 — baseline, стенд, красные тесты
- `VisionServicePerfPlayModeTests`: 100/48/24 юнита (50×50 / 24×24 / 12×12), 5 сценариев (Idle, Move, CombatCover, AimSweep, Scope), 1.5 с прогрев + 2 с окно, `PerfDiagCpu` inclusive `VisionUpdate+VisionLateDetail`, счётчики `VisionScanStats`/`PerfDiagWork`/`VisionRayBudget`, `GC.GetTotalMemory(false)` вокруг синхронного `RequestImmediateScan`, телеметрия сервиса.
- Baseline ×3: `TestResults/gate/20261220-232511|232734|232942`; сводки — `_Docs/Metrics/VisionService/baseline-*`.
- Поведенческие красные тесты: `VisionServiceAimCachePlayModeTests` (поворот прицела тратил луч), `VisionServiceBudgetPlayModeTests` (исчерпание бюджета давало `RecentlyLost`) — red `20261220-231809` (0/2 по существу) → green после задач 2/4.

### Задача 2 — ядро и фасад
- Новые: `VisionService` (runtime-хост `RuntimeSchedulerHost`, один `Update`/`LateUpdate` на всех наблюдателей), `VisionObserverState` (расписание, сканы, wake, scope sweep, сбор кандидатов, `VisionLink`, очередь проб), `VisionLink`/`VisionLinkTable` (кэш геометрии: TTL 0.3 с, сдвиг 0.35 м, версии, штамп коридора; forward не инвалидирует), `VisionSpatialGrid` (клетка 32 м), `VisionProbeQueue` (приоритеты selected → RecentlyLost → near threat → Normal, коалесценция по паре, стабильный тай-брейк), `VisionServiceBudgetSettings` (дефолты 8/6/2/0, 160 лучей, 6 scope LOS), `VisionServiceTelemetry`.
- `UnitVision` — фасад: удалены `Update`/`LateUpdate` и сканирующий код; сохранены сериализованные поля и публичный API (`ScanStats`, `RequestImmediateScan`, `DeferNextScan`, `SetVisionRange`, `TryFindTargetInDirection`, gizmo/логи, profile/ready API). Профиль обновляется по событиям + при скане; smooth forward и scope tick идут из сервиса.
- Кандидаты — через `VisionSpatialGrid`, LOS-кэш — через `VisionLinkTable`, очередь — `VisionProbeQueue`.
- EditMode-тесты: `VisionServiceLinkTests`, `VisionServiceSpatialGridTests`, `VisionServiceBudgetQueueTests` (25).

### Задача 3 — динамические препятствия, версии, hot-path кэши
- `VisionOccluderGrid` (клетка 4 м, занятые клетки, ревизии, DDA-штамп коридора, исключение собственного окклюдера наблюдателя через `OccluderId`) и `VisionDynamicOccluder` (порог 0.25 м / 2°, контроль коллайдеров, `CollectUnregisteredMovable`).
- Авторегистрация: юниты (`UnitVision.Awake`), машины (`VehicleController.OnEnable`), двери (`VehicleDoorController.SetDoors/Awake`).
- `bodyVersion`/`observerVersion`: `UnitAnimatorStance.StanceChanged`, `RefreshBodyHitZones`, смена профиля/оптики/готовности → явная инвалидация затронутых `VisionLink` (`TargetBodyVersion`/`ObserverVersion` в телеметрии).
- Hot-path: кэш `HostileContactCount`/`HasObservedHostileContact` в `DetectionProcessor`, `RefreshDebugFocus` только при `m_DrawDebugHud`, кэш `TacticalTransparency` по коллайдеру (сброс при загрузке сцены/сбросе), кэш `UnitRocketLauncherOrderController` в `UnitObservationSource`, кэш коллайдера в `UnitBodyHitZone`, убран покадровый пересчёт fingerprint профиля.
- EditMode: `VisionDynamicOccluderGridTests` (9). PlayMode: `VisionServiceDynamicOccluderPlayModeTests` (2), `VisionServiceStancePlayModeTests` (1).

### Задача 4 — дельта-контакты и удаление старого пути
- `UnitPerception.ApplyVisionDelta(visible, lost)`: `visible` обновляет/добавляет, `lost` удаляет и сообщает о потере, неупомянутые наблюдения (пары в `pending`) остаются в силе; `ApplyVisionFrame` сохраняет семантику полной рамки для синтетики/тестов.
- `DetectionProcessor.OnVisionDeltaApplied`: та же обработка видимых наблюдений, что и в полной рамке (общий `ProcessVisibleObservation`), для потерь — общий `ApplyLostTarget` (`ClearedIdleMovement`, `RecentlyLost/Lost`, `LostSince`, critical/changed); полный перебор контактов на скан сервиса убран.
- Сервис применяет только дельту: видимые текущего скана + явные потери по `VisionLink` (пары `Waiting` не теряются и не отправляются как `visible`).
- Legacy удалены: `VisionCandidateProvider.cs` (структура кандидата вынесена в `VisionCandidate.cs`), `VisionLosCache.cs`; ссылок в активном пути нет.
- EditMode: `UnitPerceptionDeltaTests` (3).

---

## 2. Файлы

**Новые:** `Assets/_Scripts/Unit/Vision/{VisionService,VisionObserverState,VisionLink,VisionSpatialGrid,VisionProbeQueue,VisionServiceBudgetSettings,VisionOccluderGrid,VisionDynamicOccluder,VisionCandidate}.cs`; тесты `Assets/_Tests/EditMode/{VisionServiceLinkTests,VisionServiceSpatialGridTests,VisionServiceBudgetQueueTests,VisionDynamicOccluderGridTests,UnitPerceptionDeltaTests}.cs`, `Assets/_Tests/PlayMode/{VisionPlayModeTestKit,VisionServiceAimCachePlayModeTests,VisionServiceBudgetPlayModeTests,VisionServiceDynamicOccluderPlayModeTests,VisionServiceStancePlayModeTests,VisionServicePerfPlayModeTests}.cs`.

**Изменённые:** `UnitVision.cs` (фасад), `UnitVisionRegistry.cs` (уведомления сетки), `UnitPerception.cs`, `DetectionProcessor.cs`, `UnitAnimatorStance.cs` (`StanceChanged`), `UnitObservationSource.cs`, `UnitBodyHitZone.cs`, `UnitBodyHitZoneVisionUtility.cs`, `TacticalTransparent.cs`, `VehicleController.cs`, `VehicleDoorController.cs`, `Tools/test-tiers.json`, `_Docs/*`.

**Удалённые:** `Assets/_Scripts/Unit/Vision/VisionCandidateProvider.cs(.meta)`, `VisionLosCache.cs(.meta)`.

---

## 3. Проверки

| Проверка | Результат | Артефакт |
|---|---|---|
| EditMode новые типы (red → green) | 0/25 → 25/25 | `TestResults/gate/20261220-235215`, `20261220-235446`, `20261221-000431` |
| EditMode occluder grid | 9/9 | `20261221-003840` |
| **Full gate** `Tools/gate.ps1 -Tier full` | **EditMode 903/903, PlayMode 377/377 (long=154), skipped 0, tierIntegrity verified=true, success=true** | `20261221-024101/summary.json` |
| EditMode quick (post-review) | 903/903, skipped 0 | `20261221-020857/summary.json` |
| PlayMode quick partial + auto-targeted Long (до post-review правок) | 221/221 + 152/152, skipped 0 | `20261221-010249/summary.json` |
| PlayMode aim-cache + budget (red → green, + waiting/starved) | 0/2 → 2/2 | `20261220-231809`, `20261221-000511`, `023343` (7/7) |
| PlayMode dynamic-occluder/stance/aim/budget/idle | 7/7 (idle: 90 кадров, 0/0/0/0 B) | `20261221-020813`, `023343` |
| PlayMode targeted Vision/AI/CombatReaction | 40/40, long=4 | `20261221-020928` |
| Перф-стенд baseline ×3 | 3/3 в каждом (Long) | `20261220-232511|232734|232942` |
| Перф-стенд after ×3 (до review-правок) | 3/3 в каждом (Long) | `20261221-005553|005758|010005` |
| Перф-стенд after-postfix ×3 (после 1-го ревью) | 3/3 в каждом (Long) | `20261221-021622|021833|022039` |
| **Перф-стенд after-final ×3** (после 2-го ревью, с `visionOccluderTrack` и телеметрией) | 3/3 в каждом (Long) | `20261221-023419|023627|023835` |
| `Tools/check-docs.ps1` | OK | — |

---

## 4. Baseline / after-final (`VisionServicePerfPlayModeTests`, медианы ×3)

100 юнитов (50×50), ms/кадр (inclusive `VisionUpdate+VisionLateDetail+VisionOccluderTrack`; baseline occluder-бакета не было — 0):

| Сценарий | Baseline | After-final | Ускорение | p95 baseline → after | hit-zone checks | occTrack ms/кадр | dirtyNew | pendingMaxWait s / starved |
|---|---|---|---|---|---|---|---|---|
| Idle | 13.69 | 12.84 | ×1.07 | 20.98 → 17.96 | 7280 → 10280 | 0.086 | 439 | 3.98 / 5570 |
| Move | 14.63 | 10.52 | ×1.39 | 22.83 → 17.28 | 7041 → 8158 | 0.165 | 306 | 4.15 / 5372 |
| CombatCover | 9.08 | 7.79 | ×1.17 | 14.28 → 11.55 | 11730 → 15553 | 0.086 | 20 | 4.19 / 11949 |
| AimSweep | 21.45 | 16.57 | ×1.29 | 54.08 → 37.07 | 5960 → 6957 | 0.150 | 514 | 4.21 / 14829 |
| Scope | 30.93 | 28.34 | ×1.09 | 43.09 → 40.56 | 3520 → 6405 | 0.087 | 157 | 4.22 / 26845 |

48 юнитов (24×24): Idle 1.75→1.76 (×1.00), Move 2.48→2.27 (×1.09), CombatCover 2.18→1.90 (×1.15), AimSweep 2.51→1.92 (×1.30), Scope 1.92→1.98 (×0.97). 24 юнита (12×12): 0.66→0.80 (×0.83), 0.73→0.85 (×0.86), 0.68→0.85 (×0.81), 0.62→0.76 (×0.82), 0.68→0.84 (×0.81) — абсолютный рост 0.04–0.17 ms/кадр (накладные occluder-трекера/телеметрии/дельты; p95 в основном на уровне или ниже, Idle 24: 1.09→1.17).

- `allocSyncScanBytes = 0` на всех 15 точках (baseline и after-final); `allocHeapDeltaWindowBytes` — справочно (общий heap сцены, включает не-vision компоненты).
- Телеметрия after-final (100 юнитов, медианы): `dirtyNew` 20–514 (ранее 8.7–20 тыс.: pending-ретраи теперь классифицируются как `Pending`), `dirtyTtl` 3.3–7.7 тыс., `dirtyCorridor` 1261/0 (AimSweep/остальные), `telemetryProbesDenied` 8.4–21 тыс./2 с, `pendingMaxWaitSec` ~4.0–4.2, `pendingStarved` 5.4–26.8 тыс. (ожидаемо при насыщении 100 юнитов), `activeLinks`/`linksRemoved`/`occluderGridChanges`/`corridorPairs`/`corridorStepsTotal`/`corridorStepsMax` — в логе.
- Новые CPU-бакеты в логе: `visionLinkValidate`, `visionProbe`, `visionOccluderTrack`, `visionDeltaApply` (ms/кадр; `occluderTrack` 0.06–0.17 на 100 юнитов).
- Артефакты: `_Docs/Metrics/VisionService/` — `baseline-*` (3 прогона), `after-*` (до review-правок), `after-postfix-*` (после 1-го ревью), `after-final-*` (актуальные, 3 прогона), `full-gate-20261221-024101-summary.json`; сырые строки `*-playmode-perf.txt`, медианы `*-medians.txt`.

---

## 5. Цель перф-среза и разрыв

- Предварительная цель плана: ≥1.5× в плотном бою; в «чистом» aim-sweep — 0 новых лучей после первичной проверки.
- Факт (after-final ×3): Move ×1.39, AimSweep ×1.29, CombatCover ×1.17, Scope ×1.09, Idle ×1.07. **Цель ≥1.5× в плотном бою не достигнута** (CombatCover 1.17×; ближе всех Move 1.39×). Разброс между сериями замеров заметный (одни и те же сценарии в разных сериях: AimSweep 12.85→11.44→16.57 ms/кадр, CombatCover 6.97→7.33→7.79), поэтому разрыв оценивается по актуальной серии ×3.
- «0 новых лучей» в AimSweep при 100 юнитах не достижимо при текущем TTL 0.3 с и насыщении Detail-слотов: наблюдатели сканируются реже TTL (`dirtyTtl`), плюс поворот юнитов-целей меняет их оккудеры (`dirtyCorridor`); `statsCacheHits` ~0. На малых сценах/при малом числе юнитов кэш работает (AimCache-тест: 0 лучей при повороте прицела).
- 24 юнита: рост абсолютного времени 0.04–0.17 ms/кадр (накладные расходы трекера/телеметрии/дельты/бюджетных проверок); 48 юнитов — смешанно (×0.97–1.30).
- Бюджеты по умолчанию не менялись (8/6/2/0, 160 лучей, 6 scope LOS, `MaxOccluderChecksPerFrame=16`); настраиваемость и телеметрия готовы для решения `D-10`. Планка не снижена; разрыв вынесен в `D-13`.

---

## 6. Трассировка AC

| AC | Статус | Доказательство |
|---|---|---|
| AC-1 единый сервис/фасад | выполнено | `VisionService`/`VisionObserverState`; `UnitVision` без `Update`/`LateUpdate`; legacy удалены; full gate зелёный |
| AC-2 правила/наблюдения | выполнено | full gate EditMode 903/903, PlayMode 377/377 (long 154), skipped 0 |
| AC-3 поворот прицела без лучей | выполнено (наблюдатель) | `VisionServiceAimCachePlayModeTests` 2/2; `VisionLink` не зависит от forward |
| AC-4 динамические препятствия | выполнено | `VisionDynamicOccluderGridTests` 10/10, `VisionServiceDynamicOccluderPlayModeTests` 2/2 |
| AC-5 позы/AimPoint | выполнено (механизм) | `UnitAnimatorStance.StanceChanged` → инвалидация; `VisionServiceStancePlayModeTests` 1/1 |
| AC-6 бюджет без ложной потери | выполнено | `VisionServiceBudgetPlayModeTests` (pending не шлёт lost/visible; waiting→lost при неактивной цели; starved), `VisionServiceBudgetQueueTests` |
| AC-7 дельта-контакты | выполнено | `UnitPerceptionDeltaTests` 3/3, `ApplyVisionFrame` совместимость, delta-путь в `DetectionProcessor` |
| AC-8 покой/аллокации | частично | `VisionServiceIdlePlayModeTests`: 90 кадров, 0 лучей/проб/ссылок/occluder-изменений, alloc=0 (одиночный наблюдатель без противников); на 100 юнитах в сцене с противниками «Idle» — TTL-driven detail-репробы (`statsScans≈400–600`, `raysUsed`/`dirtyTtl`/`dirtyPending`), а не 0 сканов; occluder-трекер бюджетный (16 проверок/кадр) |
| AC-9 перф-бриф baseline/after | выполнено, цель частично | §4–5, `after-final-*`, `PERF_LOG`, `full-gate-20261221-024101-summary.json` |
| AC-10 настраиваемые бюджеты | выполнено | `VisionServiceBudgetSettings` (+ `MaxOccluderChecksPerFrame=16`), тесты defaults/override/reset; `D-10` открыт |
| AC-11 тесты/gate/ревью/доки | выполнено (с оговоркой) | full gate `20261221-024101` verified/success; два прохода ревью `NEEDS_WORK` → major/minor исправлены; третий проход ревью не запускался |

---

## 7. Отклонения и ограничения

- Отдельный red-прогон до реализации сделан для поведенческих тестов (aim-cache/budget) и EditMode-типов задачи 2; тесты задачи 3 и дельты добавлены вместе с реализацией.
- `Tools/gate.ps1 -Tier full` пройден (`TestResults/gate/20261221-024101`, EditMode 903/903, PlayMode 377/377, long 154, skipped 0, `tierIntegrity.verified=true`, `success=true`); EditMode/PlayMode-only прогоны остаются `partial: true`.
- Ручная приёмка в Unity (human-only) не проводилась.
- 24/48-юнит регрессия: небольшой рост абсолютного времени (см. §5); требуется решение по накладным расходам/бюджетам (`D-10`/`D-13`).
- Актуальная перф-серия — `after-final-*` (3 прогона `20261221-023419|023627|023835`); более ранние `after-*`/`after-postfix-*` оставлены как история.
- Heavy-прогоны выполнялись под локом `D:\UnityProjects\.opencode-lock\owner.json`, по одному прогону за раз, лок отпущен после; в git координация не фиксировалась.

## 8. Независимое ревью и исправления

Два прохода субагентом `reviewer` (read-only, свежий контекст) по незакоммиченным файлам пакета; оба — `NEEDS_WORK` без блокеров. Полный разбор — `_Docs/reviews/VisionService-review.md`.

**1-й проход (6 major / 10 minor) → исправлено:**
- Pending-пары: `LastProbeSerial`/`WaitingSince`, разрешение pending только после реальной попытки в текущем eye-скане (иначе явный `lost`), scope-sort читает `TryPeekExposure` без мутации, `Waiting` проверяется до `!HasGeometry`; тест `WaitingPair_TargetDisabled_IsReportedLost_NoGhostObservation`.
- Occluder-трекер: убран per-object `LateUpdate`; единый `TickBudgeted` (16 проверок/кадр) из `VisionService.LateUpdate` под бакетом `visionOccluderTrack`.
- Аллокации `VisionOccluderGrid.Update`: переиспользование массивов клеток и occupant-списков, scratch-буферы.
- Телеметрия/бакеты `visionLinkValidate`, `visionProbe`, `visionOccluderTrack`, `visionDeltaApply`; счётчики `ActiveLinks/LinksRemoved/PendingMaxWaitSeconds/PendingStarved/OccluderGridChanges/CorridorPairs/StepsTotal/StepsMax`.
- AC-8: `VisionServiceIdlePlayModeTests` (90 кадров, 0/0/0/0); AC-8/AC-11 помечены «частично».
- Minor: удалён мёртвый код, `NearThreat` подключён, `bodyVersion` цели передаётся в `VisionLink`, dev-валидатор подключён тестом, `TacticalTransparency` сбрасывается на `sceneLoaded`/маркере, static-lifecycle guards, guard-пороги perf-теста, комментарий `UnitVision` обновлён.

**2-й проход (после исправлений):** подтверждены фиксы pending/occluder-трекера/аллокаций/AC-8; найдены:
- `WaitingSince` сбрасывался при `Pending`-ретрае → `PendingMaxWaitSeconds`/`PendingStarved` были ~0. Исправлено: `TryGetValid` не инвалидирует `Pending`-ссылку; `MarkWaiting` сохраняет `WaitingSince`; тест ждёт 0.6 с при исчерпанном бюджете и проверяет `PendingMaxWaitSeconds>0.5`, `PendingStarved>0`.
- Перф-метрика не включала `visionOccluderTrack`, лог не печатал новые бакеты/счётчики. Исправлено: `visionCpu` включает `VisionOccluderTrack`; в лог добавлены 4 бакета и `activeLinks/linksRemoved/occluderGridChanges/corridorPairs/corridorStepsTotal/corridorStepsMax/pendingMaxWaitSec/pendingStarved`; выполнена новая серия `after-final ×3`.
- Документы отставали от post-fix метрик — обновлены (этот отчёт, `PERF_LOG`, `CURRENT_STATE`, `OPEN_ITEMS`, `ADR-0015`, `_Docs/Metrics/README.md`).
- Minor: `OnGridCleared` перерегистрирует живые окклюдеры после очистки сетки; счётчики ссылок/окклюдеров обновляются при очистке/снятии; `MaxOccluderChecksPerFrame` покрыт тестом и `RuntimeInitializeOnLoadMethod`-сбросом; stale-null наблюдение при уничтоженной цели форсирует дельту; AC-8 формулировка исправлена (TTL-driven detail-репобы, не «дешёвые проходы»); опечатки/счётчики в отчёте (`VisionDynamicOccluderGridTests` 10/10); `_Docs/README.md`/`_Docs/Metrics/README.md` обновлены.
- Повторный (третий) проход ревью после этих правок не запускался; новые/изменённые тесты, targeted, after-final ×3 и full gate зелёные.
