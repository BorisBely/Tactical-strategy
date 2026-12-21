# План пакета: `VisionService` — единый сервис зрения

**Статус:** задачи 1–5 выполнены 2026-12-20…21 (baseline/after-final ×3, ядро, `VisionLink`/сетки/очередь, `VisionOccluderGrid`/`VisionDynamicOccluder`, версии/кэши, дельта-контакты, удаление legacy `VisionCandidateProvider`/`VisionLosCache`); **full gate пройден** `TestResults/gate/20261221-024101`: EditMode 903/903, PlayMode 377/377 (long=154), skipped 0, `tierIntegrity.verified=true`, `success=true`; два прохода ревью `reviewer` — `NEEDS_WORK` (major/minor исправлены, `_Docs/reviews/VisionService-review.md`), третий проход не запускался; отчёт `_Docs/reports/VisionService-Report.md`, `ADR-0015`, `M-03` closed; AC-8 частично (idle-тест 0/0/0/0, но на 100 юнитах TTL-driven detail-репробы); перф-разрыв в плотном бою (after-final ×3: CombatCover ×1.17, Move ×1.39, AimSweep ×1.29, Scope ×1.09, Idle ×1.07) вынесен в `D-13`, бюджеты — `D-10`; остаток 3.1 и порядок закрытия — `_Docs/plans/VisionService_Closure_Plan_2026-12-21.md`
**Дата:** 2026-12-18
**База:** `main` / `1ecc35d8` (рабочее дерево содержит посторонние изменения TMP fallback и `ProjectSettings/EditorBuildSettings.asset` — не трогать и не коммитить)
**Область:** `Assets/_Scripts/Unit/Vision/`, `Assets/_Scripts/Unit/UnitBodyHitZone.cs`, `Assets/_Scripts/Unit/UnitBodyHitZoneVisionUtility.cs`, `Assets/_Scripts/Unit/UnitObservationSource.cs`, `Assets/_Scripts/Unit/UnitAnimatorStance.cs`, `Assets/_Scripts/Unit/RtsUnitMember.cs`, `Assets/_Scripts/Vehicle/VehicleDoorController.cs`, новые тесты, `_Docs/`
**Контракт механики:** `_Docs/design/VisionService_Contract_2026-12-18.md`
**Место в дорожной карте:** §3.1 (`_Docs/plans/Roadmap_2026-12-12.md`) — первый подблок блока 3 «Юниты в узких местах»; выполняется первым, раньше блока 4 «Ведение стрелкового боя» (автономной огневой политики P1)
**Основание:** запрос владельца 2026-12-18: разобрать самые сложные механики, зрение — первое; найти более дешёвый способ без изменения правил; концепт новой механики; ответы владельца по вводным; распоряжение «VisionService — первым в блоке 3».

---

## 0. Вводные, зафиксированные владельцем

1. **Масштаб:** 100 активных юнитов; 24/48 — регрессия, 100 — основной стресс.
2. **Задержка:** результат проверки — в том же кадре; при исчерпании бюджета пара откладывается, но не теряется и не кэшируется как «не видно».
3. **Поворот прицела:** геометрия переиспользуется, пересчитываются только зона/угол/FOV/Q. Явный `RequestImmediateScan` сохраняет форсированную проверку.
4. **Позы:** стоя/присед — действующие геймплейные правила; лёжа закладывается тем же механизмом. Смена позы/зон тела обязательна к пересчёту геометрии и AimPoint; `StanceFactor` не меняем.
5. **Бюджеты:** значения по умолчанию (8 Detail-слотов: 6/2/0, 160 лучей/кадр, 6 scope LOS) пока не меняем; делаем настраиваемыми и собираем телеметрию для решения владельца (`D-10`).
6. **Архитектура:** логику сразу выносим в один `VisionService`; `UnitVision` остаётся тонким фасадом для префабов/инспектора/существующих API.
7. **Мир:** машины, двери, стены — подвижные; запечённая статическая видимость исключается, вместо неё — динамические препятствия и ревизии клеток.

---

## 1. Карточка пакета (DoR)

- **Пакет / этап:** `VisionService` — ядро единого сервиса зрения.
- **Пункты контракта и плана:** `_Docs/design/VisionService_Contract_2026-12-18.md` §§2–3; план §§1–7.
- **Проблема / цель (наблюдаемый результат):** при 100 активных юнитах зрение дешевле в плотном бою, прицеливании и оптике (меньше лучей и повторного перебора), при этом наблюдения, AimPoint, Q, время захвата, потеря/память и поведение укрытий не меняются; вся оркестрация — в одном сервисе.
- **In-scope:** `VisionService` и парные карточки `VisionLink`; сетка юнитов; сетка динамических препятствий и ревизии клеток; `VisionProbeQueue` и бюджеты; дельта-выдача наблюдений/потерь в `UnitPerception`/`DetectionProcessor`; перенос расписания/wake/scope/immediate в сервис; `UnitVision` как фасад; версии позы/тела; кэши hot-path ссылок; телеметрия и тесты; документы/ADR/отчёт.
- **Non-Goals:** изменение констант/Q/лестницы лучей/TTL/порогов; общее зрение команды; асинхронный результат через кадр; запечённая статическая карта видимости; изменение `TargetSelector`/`EngagementDecisionController`/`LineOfFireQuery`/стрельбы; пакетные `RaycastCommand`/jobs и аудит слоёв физики (отдельный пакет после замера); изменение бюджетов по умолчанию без решения владельца.
- **Неизменное поведение (регрессии):** все существующие тесты зрения, восприятия, выбора цели и боя; `VisionPerceptionTests`, `VisionSteppedLadderPhysicsTests`, `VisionZoneAndLodPolicyTests`, `VisionAcquisitionSchedulingPolicyTests`, `VisionRayBudgetTests`, `DetectionProcessorChangeSemanticsTests`, `CombatReactionTimingPlayModeTests`, `CombatReactionMeasurementPlayModeTests`, `CoverTargetabilityTests` и др. Ожидания существующих тестов не ослабляются и не меняются без одобрения владельца.
- **A2:** закрытых блокирующих нет. Бюджеты — не A2 для реализации: используются текущие значения по умолчанию; настройка после замеров вынесена в `D-10`.
- **Модель обновления:** событие/ревизия/расписание; в покое — только проверка сроков и активные scope/движущиеся препятствия по бюджету; `UnitVision` без собственного покадрового цикла сканирования. Подробно — контракт §3.8.
- **Перф-полоса:** `optimization` + `hot` + `budget` (hot-path восприятия, новый кэш/индекс/очередь). Перф-бриф — §5.

---

## 2. Задачи пакета

### Задача 1. Контракт, baseline-стенд и красные тесты

**Наблюдаемый результат:** зафиксированы исходные цифры и тесты, которые падают до реализации; определены точки замеров.

- Зафиксировать baseline на HEAD до изменений: 100 активных юнитов (50×50) и 24/48 для регрессии; сценарии idle, движение, бой в укрытиях, поворот прицела, активная оптика; сохранить метрики в подкаталоге `VisionService/` каталога `_Docs/Metrics/` (raw не коммитить, только сводка/артефакты по правилам `_Docs/Metrics/README.md`).
- Добавить/расширить перф-стенд (PlayMode, по образцу существующих перф-тестов): счётчики сканов, лучей/кадр, cache hit/miss, причин dirty, ожиданий/`starved`, CPU-бакетов, аллокаций; сценарии с неподвижной целью, стеной/окном/флангом, дверью/машиной, стойками `Standing/Crouch`, поворотом прицела > 2.5°, активной оптикой.
- Сначала написать новые EditMode/PlayMode-тесты из контракта (см. §4) и зафиксировать красный прогон там, где поведение ещё не реализовано (например, «поворот не тратит лучи», «динамическое препятствие инвалидирует коридор», «смена стойки обновляет геометрию», «исчерпание бюджета не даёт `RecentlyLost`»).
- Проверить, что текущий baseline-стенд и тесты можно запускать без изменения существующих тестов/сцен; зафиксировать список Long/quick-разметки для новых тестов по `_Docs/process/TestTierPolicy.md`.

**Проверка:** артефакты baseline в подкаталоге `VisionService/` каталога `_Docs/Metrics/`; красные прогоны новых тестов, существующие тесты не изменены.

### Задача 2. Ядро `VisionService` и парные карточки

**Наблюдаемый результат:** сканирование, расписание, кандидаты, LOS-кэш и очередь лучей работают через `VisionService`; `UnitVision` — фасад без собственных сканов.

- Создать `VisionService` (runtime-хост с фазами `Update`/`LateUpdate`, аналогично `DetectionMaintenanceScheduler`) и структуры `VisionObserverState`, `VisionLink`, `VisionSpatialGrid`, `VisionProbeQueue`.
- Перенести из `UnitVision` в сервис: выбор tier/band и расчёт следующего срока, wake-события, обработку `RequestImmediateScan`/`DeferNextScan`, scope sweep-триггеры, сбор кандидатов, сортировку/приоритеты, проверку LOS-кэша, вызов лестницы `VisibilityChecker`, применение наблюдений, статистику `VisionScanStats`.
- `VisionLink`: хранить позиции глаза/цели, версии позы/тела наблюдателя и цели, штамп коридора препятствий, результат геометрии, время проверки, последнее отправленное наблюдение, флаг ожидания; правила валидности — контракт §3.2.
- Реализовать дешёвую переоценку: поворот взгляда > 2.5° / смена зоны/угла — пересчёт `Focused/Peripheral/Optic`, `FovOffsetDegrees`, `Q` через существующие `VisionZoneMath`/`VisionGeometry`/`DetectionQualityMath` без лучей; явный `RequestImmediateScan` — форсированная проверка.
- Сохранить существующие границы: `Player ↔ Enemy`, цели стрельбища, нейтральные наблюдатели, `Player/Turret/Passenger` источники, NEAR/Detail/Far, `Q`-пороги, 8 Detail-слотов (6/2/0), 160 лучей/кадр, 6 scope LOS, `VisionRayBudget`/`VisionScanScheduler` как настраиваемые бюджеты по умолчанию.
- `UnitVision` оставить `MonoBehaviour`-фасадом: сериализованные поля, `ResolvedMaxRange`, `CurrentVisionProfile`, `CurrentScanSource`, `ScanStats`, `RequestImmediateScan`, `DeferNextScan`, `SetVisionRange`, `TryFindTargetInDirection`, `GetGameplayVisionOriginWorld/ForwardXZ`, ready/facing API, gizmos/логи. Публичные сигнатуры и поля префабов сохранить.

**Проверка:** существующие тесты ядра/политик зелёные; новые тесты на `VisionLink`/сетку/очередь/aim-cache; ручная проверка, что `UnitVision` больше не содержит собственных циклов сканирования и кэша.

### Задача 3. Динамические препятствия, позы и событийные обновления

**Наблюдаемый результат:** движение машин/дверей/стен и смена стоек корректно инвалидируют только нужные пары; в покое нет лишней работы.

- `VisionOccluderGrid` (клетка старт 4 м): occupied-клетки, ревизии, DDA-штамп коридора «глаз → цель»; проверка штампа при каждой оценке пары; при изменении ревизии клетки коридора — пара грязная, иначе геометрия переиспользуется.
- `VisionDynamicOccluder`/API регистрации; авторегистрация юнитов (как препятствий), машин, `VehicleDoorController`; будущие подвижные стены/двери — через маркер/вызов; dev-валидатор подвижных объектов без регистрации. Отслеживание изменений transform/габаритов/состояния коллайдера — порционно/по бюджету + немедленные уведомления от дверей/машин, где есть события.
- Версии позы/тела: `target.bodyVersion` при смене `LocomotionStance`/`RefreshBodyHitZones`; `observerVersion` при смене позы/источника глаза/готовности/оптики; `Standing`/`Crouch` работают сейчас, `Prone` — тем же механизмом без отдельной ветки. `StanceFactor` и расчёт `Q` не менять.
- Убрать покадровые накладные расходы: `CountHostileContacts` по словарю в каждом `Update` (кэшированные флаги/счётчики контактов), пересчёт fingerprint профиля каждый кадр (события оборудования/позы/пассажира + fallback при скане), `GetComponent<UnitRocketLauncherOrderController>()` в `UnitObservationSource.IsWeaponReadyForSightCone`, `TacticalTransparency.IsMarked` (`GetComponentInParent` на каждый хит луча — кэш по коллайдеру), повторные `TryGetComponent` по зонам тела, `RefreshDebugFocus` при выключенном HUD. Кэши — с явной инвалидацией/сбросом на сцену/выгрузку.
- Обновление гладкости forward/профиля/scope привязать к сервису/событиям; публичные `GetGameplayVisionForwardXZ`/`GetGameplayVisionOriginWorld` фасада должны возвращать те же значения, что и раньше.

**Проверка:** тесты на движение препятствия, дверь, стойку, отсутствие ложных инвалидаций вне коридора; idle-тест; профилировочные счётчики.

### Задача 4. Дельта-контакты, специальные источники и удаление старого пути

**Наблюдаемый результат:** сервис отправляет `visible`/`lost` без полного перебора контактов; старые `VisionCandidateProvider`/`VisionLosCache`/сканирующие циклы удалены или поглощены сервисом.

- Добавить в `UnitPerception`/`DetectionProcessor` путь дельты (`visible` + `lost`) с семантикой контракта §3.6; `ApplyVisionFrame` сохранить для синтетики/тестов/внешних вызовов (полная рамка = «чего нет, то потеряно»).
- В `DetectionProcessor`: вынести обработку видимого наблюдения и явной потери так, чтобы события/ревизия/`CriticalContactsChanged`/`RecentlyLost`/`HasAcquiringObservedContact`/`ForceNextVisionFrameApply` и интеграция прогресса совпадали с прежними; убрать проход «все контакты, которых нет в скане» для сервисного пути.
- При исчерпании бюджета пара в ожидании не попадает в `lost`/`visible`; последнее наблюдение в `UnitPerception.Observations` сохраняется; следующая оценка доводит проверку. Обновить/добавить тест, что контакт не становится `RecentlyLost` из-за нехватки бюджета; если это меняет существующее ожидание какого-то теста — отдельно согласовать с владельцем (это исправление ложной потери, а не ослабление теста).
- Scope sweep, `ShootingRangeTargetRegistry`, `Player/Turret/Passenger` источники перевести на общий сервис; сохранить отдельные ветки правил/лимиты.
- Удалить/поглотить: `VisionCandidateProvider` (заменён сеткой), `VisionLosCache` (заменён `VisionLink`), сканирующие `Update/LateUpdate`-циклы `UnitVision`; оставить pure-политики (`VisionLodMath`, `VisionFrequencyPolicy`, `VisionAcquisitionSchedulingPolicy`, `VisionSmoothForwardUpdatePolicy`, `VisionProfileRefreshPolicy`, `VisionZoneMath`, `VisionGeometry`, `DetectionReactionMath`, `VisionSteppedExposure`, `VisionRayBudget`, `VisionScanScheduler`) и адаптировать точки вызова/телеметрию.
- Адаптировать `UnitActionLogBinder`, debug-логи/гизмо, `PerfDiag`/`VisionPerfRollup`, `ScanStats` и существующие публичные свойства фасада; новый код не должен оставлять мёртвый старый путь.

**Проверка:** существующие тесты контактов/восприятия/боя зелёные; новые тесты дельты/бюджета/спецпутей; grep не находит старых сканирующих циклов/кэшей в активном пути.

### Задача 5. Верификация, замеры, ревью и документация

**Наблюдаемый результат:** доказанная эквивалентность правил, замеры baseline/after, ноль аллокаций в hot-path, полный gate/ревью.

- Прогнать существующие + новые EditMode/PlayMode-тесты; diff тестов зафиксировать; новые тесты, изменённые тесты и Long-затронутой области — targeted/quick по `_Docs/process/TestTierPolicy.md`, major refactor → полный `Tools/gate.ps1 -Tier full` с локом.
- Снять after тем же методом и на той же машине/сцене/seed, что baseline; повторить ≥3 раз для шумных метрик; сохранить медианы/p95/p99/max, лучи, счётчики, аллокации; записать `_Docs/PERF_LOG.md`.
- Проверить idle-доказательство: 60+ кадров без изменений — 0 сканов/лучей/перестроений/аллокаций (кроме допустимых O(1)-проверок сроков); активная оптика — по бюджету.
- Провести независимое ревью (`reviewer`/`/review`) с диффом тестов первым; закрыть findings; обновить `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, отчёт, при необходимости `DECISIONS.md` (ADR по реализации), `OPEN_ITEMS.md` (`D-10`/`M-03`), `TROUBLESHOOTING`/`PERF_LOG`.
- Проверить `Tools/check-docs.ps1`; убедиться, что посторонние WIP-файлы не затронуты и не закоммичены.

---

## 3. Файлы (план)

**Новые (рабочие имена; уточняются при реализации):**
- `Assets/_Scripts/Unit/Vision/VisionService.cs`;
- `Assets/_Scripts/Unit/Vision/VisionLink.cs` / `VisionLinkTable.cs`;
- `Assets/_Scripts/Unit/Vision/VisionSpatialGrid.cs`;
- `Assets/_Scripts/Unit/Vision/VisionOccluderGrid.cs`;
- `Assets/_Scripts/Unit/Vision/VisionDynamicOccluder.cs`;
- `Assets/_Scripts/Unit/Vision/VisionProbeQueue.cs` (при необходимости);
- `Assets/_Scripts/Unit/Vision/VisionBudgetSettings.cs` (или секция настроек сервиса);
- тесты: `Assets/_Tests/EditMode/VisionServiceLinkTests.cs`, `Assets/_Tests/EditMode/VisionDynamicOccluderGridTests.cs`, `Assets/_Tests/EditMode/VisionServiceSpatialGridTests.cs`, `Assets/_Tests/EditMode/VisionServiceBudgetQueueTests.cs`; `Assets/_Tests/PlayMode/VisionServiceEquivalencePlayModeTests.cs`, `VisionServiceAimCachePlayModeTests.cs`, `VisionServiceDynamicOccluderPlayModeTests.cs`, `VisionServiceStancePlayModeTests.cs`, `VisionServiceBudgetPlayModeTests.cs`, `VisionServicePerfPlayModeTests.cs`.

**Изменяемые:**
- `Assets/_Scripts/Unit/Vision/UnitVision.cs` — фасад вместо оркестратора (сохранить сериализованные поля и публичные API);
- `Assets/_Scripts/Unit/Vision/UnitVisionRegistry.cs` — события/ревизия регистрации для сервиса и сетки;
- `Assets/_Scripts/Unit/Vision/UnitPerception.cs`, `DetectionProcessor.cs` — дельта-путь `visible`/`lost`, совместимость `ApplyVisionFrame`;
- `Assets/_Scripts/Unit/Vision/VisibilityChecker.cs` — передача бюджета/интеграция с сервисом без изменения лестницы;
- `Assets/_Scripts/Unit/Vision/VisionPerfRollup.cs`, `VisionScanStats.cs`, `Assets/_Scripts/Unit/Debug/PerfDiagWork.cs`/`PerfDiagBucket.cs`/`PerformanceIsolation.cs` — телеметрия/бакеты;
- `Assets/_Scripts/Unit/Vision/ScopeScanController.cs`, `UnitObservationSource.cs` — интеграция/кэш готовности;
- `Assets/_Scripts/Unit/UnitBodyHitZone.cs`, `Assets/_Scripts/Unit/UnitBodyHitZoneVisionUtility.cs`, `Assets/_Scripts/Unit/AI/Tactical/Cover/TacticalTransparent.cs` — кэш коллайдеров/маркера;
- `Assets/_Scripts/Unit/UnitAnimatorStance.cs`, `Assets/_Scripts/Unit/RtsUnitMember.cs` — источник событий смены позы/`bodyVersion`;
- `Assets/_Scripts/Vehicle/VehicleController.cs`, `VehicleDoorController.cs` — авторегистрация подвижных препятствий;
- `Assets/_Scripts/Unit/Debug/UnitActionLogBinder.cs`, `UnitActionLogSession.cs` — адаптация логов/фасада;
- `Assets/_Scripts/ShootingRange/ShootingRangeManager.cs`, `ShootingRangeTargetRegistry.cs`, `Assets/_Scripts/Integration`-точки — через фасад/сервис без изменения правил;
- `Assets/_Tests/...` — новые тесты и, при необходимости, точечная адаптация существующих тестов без ослабления проверок (только по согласованию, если меняется ожидание).

**Удаляемые/поглощаемые:** `VisionCandidateProvider.cs`, `VisionLosCache.cs` (если не остаётся внешних пользователей; проверить grep/тесты).

---

## 4. Тесты и критерии приёмки

### 4.1. Тестовые группы

- **EditMode (новые):**
  - `VisionLink`: валидность при движении глаза/цели > 0.35 м, TTL/продление, смена `observerVersion`/`targetBodyVersion`, смена штампа коридора; **не** инвалидируется при смене только forward; запрет отрицательной записи при `BudgetExhausted`; приоритеты и стабильный тай-брейк очереди.
  - `VisionOccluderGrid`: занятие/освобождение клеток, старые+новые клетки при движении/повороте, включение/выключение коллайдера, DDA коридора (луч через клетки, вне коридора — не грязный), границы клеток, большой объект, повторная регистрация/удаление.
  - `VisionSpatialGrid`: границы радиуса, смена клетки, телепорт, спавн/смерть, стабильный порядок, команды/цели стрельбища.
  - `VisionProbeQueue`/бюджеты: лимит 160/8/6/2/0 по умолчанию, запросы не дублируются, отложенная пара сохраняет статус, после освобождения бюджета проверяется, сброс тестовых статических состояний.
- **PlayMode (новые/расширения):**
  - Эквивалентность правил: центр/периферия/границы 60°/61°/90°/91°, 150/50/51 м, оптика 8°/150–300 м, окно/угол/стена, фланг ≤12 м, невыбранный юнит вне камеры, цели полигона, пассажир/турель; сравнение наблюдений/AimPoint/Q/состояний с эталонными ожиданиями.
  - Aim-cache: многократный поворот прицела > 2.5° при неподвижных глазах/цели/стене — обновляются зона/Q/наблюдение, новые лучи = 0; поворот с последующим движением стены/цели — проверка выполняется.
  - Динамические препятствия: машина/дверь/стена пересекает линию → видимость меняется; объект вне коридора не вызывает лишних проверок; удалённый/выключенный объект.
  - Позы: `Standing → Crouch` на месте меняет AimPoint/геометрию и `Q`-фактор; обратный переход; `Prone`-математика/версия (если фича выключена — проверка контракта/готовности механизма).
  - Бюджет: сценарий с насыщением 160 лучей; ни одна отложенная пара не получает `RecentlyLost`/ложный отрицательный кэш; после освобождения бюджета проверка завершается; явный `RequestImmediateScan` в приоритете.
  - Idle/alloc: 60+ кадров без изменений — 0 сканов/лучей/перестроений, 0 B через `GC.GetTotalMemory(false)` вокруг синхронных окон; активная оптика — в бюджете.
  - Перф-стенд `VisionServicePerfPlayModeTests` (100 юнитов; сценарии idle/move/combat-cover/aim-sweep/scope; 24/48 регрессия) — метрики и guard-пороги по согласованному baseline.
- **Существующие тесты:** все остаются зелёными; `ApplyVisionFrame`-совместимость, `DetectionProcessorChangeSemanticsTests`, `PerceptionWorkStaggerTests`, `VisionRayBudgetTests`, `VisionAcquisitionSchedulingPolicyTests`, `VisionZoneAndLodPolicyTests`, `VisionSteppedLadderPhysicsTests`, `VisionPerceptionTests`, `CoverTargetabilityTests`, `CombatReactionTimingPlayModeTests`, `CombatReactionMeasurementPlayModeTests`, `AIUnitPerception*`, `SquadCombatTests` и др.

### 4.2. Acceptance criteria

**AC-1 — Единый сервис и фасад.**
Given: сцена с юнитами и `UnitVision`; When: идёт PlayMode; Then: расписание, поиск кандидатов, LOS-кэш, очередь лучей, scope и телеметрия исполняются `VisionService`; `UnitVision` не содержит собственных циклов сканирования и проксирует публичный API; старые потребители (`ResolvedMaxRange`, `ScanStats`, `RequestImmediateScan`, `TryFindTargetInDirection`, debug/gizmo) работают. Must not: остаётся второй активный путь сканирования/мёртвый старый кэш. Idle: n/a. Evidence: структурный diff/ревью + существующие тесты + grep.

**AC-2 — Правила и наблюдения не изменились.**
Given: матрица дистанций/углов/укрытий/оптики/спец источников; When: выполняется скан; Then: наблюдения, `AimPoint`, `VisiblePart`, `CoverState`, `Exposure01`, `Zone`, `FovOffsetDegrees`, `Q`, пороги/время захвата, потеря/память/события совпадают с контрактом и прежним поведением при достаточном бюджете. Must not: изменены константы/Q/лестница/TTL/пороги/правила выбора цели. Idle: n/a. Evidence: EditMode/PlayMode-матрица + существующие тесты + дифф констант.

**AC-3 — Поворот прицела не тратит лучи при валидной геометрии.**
Given: неподвижные наблюдатель, цель, препятствия, валидный `VisionLink`; When: прицел поворачивается > 2.5° и запускается переоценка; Then: зона/угол/Q/наблюдение обновляются в том же кадре, число новых лучей = 0. Must not: поворотный скан обходит обязательную проверку при смене геометрии/позы/мира. Idle: n/a. Evidence: PlayMode `VisionServiceAimCachePlayModeTests` + счётчик лучей/сканов.

**AC-4 — Динамические препятствия инвалидируют только затронутые пары.**
Given: зарегистрированные машина/дверь/стена/юнит-препятствие; When: объект двигается/поворачивается/меняет состояние и пересекает коридор пары; Then: пара становится грязной и перепроверяется в бюджете; пары вне затронутых клеток лучи не тратят. Must not: запечённая статика вместо физического LOS; незарегистрированный подвижный объект молча считается статикой. Idle: n/a. Evidence: EditMode `VisionDynamicOccluderGridTests` + PlayMode `VisionServiceDynamicOccluderPlayModeTests` + dev-валидатор.

**AC-5 — Позы и AimPoint.**
Given: цель стоит/приседает на месте, затем ложится (когда включено); When: меняется `LocomotionStance` или активные зоны тела; Then: `bodyVersion` инвалидирует пары цели, пересчитываются геометрия/AimPoint/видимая часть; `Q` использует актуальный `StanceFactor`; `Standing/Crouch/Prone` не меняют формулы. Must not: старый AimPoint остаётся после смены позы; кэш блокирует геймплейную механику стойки. Idle: n/a. Evidence: PlayMode `VisionServiceStancePlayModeTests` + `VisionSteppedExposureTests`.

**AC-6 — Бюджет: отложение без ложной потери.**
Given: пар больше, чем позволяет 160 лучей/8 Detail-слотов; When: бюджет исчерпан; Then: пары в ожидании не отправляют `lost`, не пишут отрицательный кэш, контакт не становится `RecentlyLost` из-за бюджета; после освобождения бюджета проверка завершается; явный `RequestImmediateScan` имеет приоритет, но не обходит лимит лучей. Must not: ложный `RecentlyLost`, пропуск/подмена проверки, увеличение бюджетов по умолчанию. Idle: n/a. Evidence: PlayMode `VisionServiceBudgetPlayModeTests` + счётчики `denied/pending/retry`.

**AC-7 — Дельта-контакты и совместимость.**
Given: `UnitPerception`/`DetectionProcessor`; When: сервис присылает `visible`/`lost`; Then: контакт/память/Q/события/ревизия/`RecentlyLost`/`HasAcquiringObservedContact`/`ForceNextVisionFrameApply` работают как раньше; отсутствие пары в дельте не означает потерю; старый `ApplyVisionFrame` сохраняет семантику полной рамки. Must not: полный перебор контактов на каждый скан сервиса; ослабление существующих тестов. Idle: n/a. Evidence: `DetectionProcessorChangeSemanticsTests`, новые дельта-тесты, ревью диффа тестов.

**AC-8 — Модель обновления, покой и аллокации.**
Given: сцена в покое без ввода/изменений 60+ кадров; When: кадры идут; Then: 0 сканов/лучей/перестроений сетки, 0 B managed-прироста в синхронных окнах; `UnitVision` не крутит собственный скан-цикл; трекер препятствий/сервис не делают тяжёлой работы без событий; активная оптика/движущиеся препятствия работают в бюджете. Must not: покадровый перебор всех контактов/юнитов/профилей/зон без обоснования. Idle: 60 кадров, счётчики сканов/лучей/обновлений/аллокаций = 0/0/0/0 B. Evidence: idle PlayMode-тест/замер + `PerfDiag`/`GC.GetTotalMemory(false)`.

**AC-9 — Перф-бриф, baseline/after и телеметрия.**
Given: 100 активных юнитов (50×50) и 24/48 регрессия; When: прогон baseline на HEAD и after тем же методом; Then: приложены медианы/p95/p99/max, лучи/скан, cache hit/miss, причины dirty, `pending/maxWait/starved`, аллокации, заполнен `_Docs/PERF_LOG.md`, запись в подкаталог `VisionService/` каталога `_Docs/Metrics/`; бюджеты по умолчанию не изменены. Must not: уменьшение объёма/сцены, отключение проверок/препятствий, перенос работы в неучтённый кадр, подгонка порогов. Evidence: отчёт + сводки в `_Docs/Metrics/` + `PERF_LOG`.

**AC-10 — Бюджеты настраиваемые, значения по умолчанию прежние; решение отложено.**
Given: настройки бюджета сервиса; When: тесты переопределяют/сбрасывают значения; Then: по умолчанию 8/6/2/0, 160 лучей, 6 scope LOS; тестовые API работают; телеметрия достаточна для решения. Must not: изменение дефолтов/увеличение лимитов без ADR владельца. Evidence: тесты настроек/сброса + `D-10`.

**AC-11 — Тесты, gate, ревью и документы.**
Given: завершённая реализация; When: приёмка; Then: новые тесты сначала красные (зафиксировано), после реализации зелёные; существующие не ослаблены; `Tools/gate.ps1 -Tier quick` в цикле, targeted Long затронутой области и полный `Tools/gate.ps1 -Tier full` перед приёмкой (major refactor); `testsDecreased=false`, `skipped=0`; `Tools/check-docs.ps1` OK; ревью `PASS`; отчёт/ADR/журналы обновлены; посторонние WIP-файлы не тронуты. Must not: skip/`[Ignore]`/карантин без `D-`; коммит посторонних файлов. Evidence: `TestResults/gate/<время>/summary.json`, XML/логи, `_Docs/reviews/`, `_Docs/reports/`, журналы.

### 4.3. Негативные и граничные сценарии

- пустой ростер противников; только нейтральные/мёртвые/неактивные цели;
- 101+ пара в кадре при лимите 160 лучей и 8 Detail-слотов;
- одновременные `RequestImmediateScan` от нескольких юнитов в одном кадре;
- сдвиг ровно на границе 0.35 м / TTL 0.3 с / угла 2.5° / дальности 50/150/300 м;
- переключение оптики/готовности/пассажира/турели во время активной пары;
- дверь/машина/стена появляется или исчезает, коллайдер выключается, объект уничтожается/выгружается со сцены;
- смена позы в момент, когда пара в ожидании бюджета;
- повторная регистрация/динамическое создание юнита, смена команды, смерть/бессознательное состояние;
- смена сцены/перезагрузка (`RuntimeInitializeOnLoadMethod`/DFM), повторный запуск EditMode-тестов со статическими бюджетами;
- активная оптика с 6 LOS и неподвижной/движущейся целью;
- длинная серия поворотов прицела без изменения геометрии (накопление/продление TTL, отсутствие роста кэша/аллокаций).

---

## 5. Перф-бриф (7 полей)

1. **Что измеряем:** CPU-время фаз зрения/кадра (медиана, p95, p99, max, `PerfDiag`-бакеты), число лучей и сканов за кадр/с, cache hit/miss и причины dirty, `denied/pending/maxWait/starved`, управляемые аллокации за синхронные окна, число активных `VisionLink`, время коридора/регистрации препятствий.
2. **Бюджет/цель:** общие цели проекта (`Q-01`): 60 FPS обычно, ≥30 FPS в стрессе, 0 B managed-аллокаций в hot-path. Цель пакета (предварительная, не подмена бюджета `Q-01`): при 100 юнитах — измеримое снижение CPU зрения в плотном бою и в сценарии aim-sweep (ориентир ≥1.5× в плотном бою; в чистом aim-sweep — 0 новых лучей после первичной проверки), p95/p99 не хуже baseline; бюджеты по умолчанию не увеличиваются. Если цель не достигнута — зафиксировать разрыв и эскалировать, планку не снижать.
3. **Сценарий и данные:** `TestArena`/`CombatArena` (сцена будет выбрана по готовому перф-стенду, одинаковая для baseline/after), 100 активных юнитов (50×50), 24/48 — регрессия; сценарии: idle (неподвижные), движение, плотный бой в укрытиях, aim-sweep (вращение прицела), активная оптика, динамические препятствия (машина/дверь/стена); фиксированный seed, прогрев, Unity `6000.5.7f1`, Editor batchmode PlayMode `-force-d3d11`, та же машина; медиана ≥3 повторов для шумных метрик.
4. **Точная команда:** после появления тестов — `Tools/gate.ps1 -PlayModeOnly -Filter "VisionServicePerfPlayModeTests"` (лог с метриками в `TestResults/gate/<время>/playmode.log`); в цикле — targeted `VisionService*`/`VisionPerceptionTests`/`CombatReactionTimingPlayModeTests`; финально — `Tools/gate.ps1 -Tier quick` и полный `Tools/gate.ps1 -Tier full` с локом (`_Docs/process/ProjectCoordination.md`).
5. **Baseline:** HEAD `1ecc35d8` (до изменений кода; зафиксировать актуальный HEAD на старте реализации) тем же стендом/методом; baseline не перезаписывать, копии сводок — в подкаталоге `VisionService/` каталога `_Docs/Metrics/`.
6. **Запрещённые обходы:** увеличивать/обходить бюджеты 160/8/6/2/0/6 без решения владельца; менять константы/Q/лестницу/TTL/пороги; отключать/уменьшать сценарий/число юнитов/препятствий; кэшировать без инвалидации (в т.ч. игнорировать позу/коридор/TTL); асинхронно задерживать результат в ядре; маскировать нехватку бюджета ложным «не видно»/потерей; переносить работу в неучтённый кадр; отключать проверки/логи/телеметрию; подгонять пороги/бенчмарк/ожидания тестов.
7. **Критерий «готово»:** baseline/after тем же методом приложены, цель достигнута или разрыв зафиксирован и эскалирован (`D-10`/отчёт), `_Docs/PERF_LOG.md` заполнен, все существующие и новые тесты зелёные, `Tools/check-docs.ps1` OK, ревью `PASS`.

**Полоса риска:** `optimization` + `hot` + `budget`.

---

## 6. Риски и меры

| Риск | Мера |
|---|---|
| Расхождение поведения на границах/таймингах | Матрица эквивалентности, существующие тесты без ослабления, красные тесты до кода; при изменении ожидания — только с одобрением владельца |
| Пропущенный подвижный коллайдер | Обязательная регистрация + `VisionDynamicOccluder`/dev-валидатор + тесты на машину/дверь/стену; TTL как страховка |
| Ложная потеря/мигание контакта при нехватке бюджета | Явные `lost` только по разрешённой проверке; `pending` не отправляется; тест на насыщение 160 лучей |
| Дорогой DDA/трекер препятствий | Настраиваемые клетки (старт 4/32 м), проверка коридора только для оцениваемых пар, порционная/бюджетная проверка препятствий, телеметрия длины/частоты dirty |
| Рост сложности в одном сервисе | Явные фазы, плоские массивы/переиспользуемые буферы, счётчики по фазам, запрет аллокаций; поэтапные задачи и независимое ревью |
| Спецпути (оптика/турели/пассажиры/полигон) | Явные тесты и адаптеры; общая геометрия пары, правила источника на оценке |
| Бюджеты не утверждены | Дефолты не меняем, выносим в настройки, собираем телеметрию, решение — `D-10` |
| Пакетные лучи/слои физики | Не входят в ядро; отдельный пакет только после замера и с проверкой эквивалентности |
| Посторонние WIP-файлы в дереве | Не трогать/не коммитить; коммит только своих файлов явным списком (после отдельной команды) |
| Зависимость от `UnitVision` в сценах/префабах | Сохранить компонент, сериализованные поля и публичные API; миграция только внутренняя, без переименования полей префаба |

---

## 7. Порядок выполнения и ворота

1. Прочитать `_Docs/design/VisionService_Contract_2026-12-18.md`, `_Docs/process/PerformancePolicy.md`, `_Docs/process/TestTierPolicy.md`; проверить лок перед любым heavy-запуском.
2. Задача 1: baseline-стенд/метрики, красные тесты; при необходимости — отдельный отчет о baseline.
3. Задача 2: ядро сервиса/`VisionLink`/сетка/очередь/бюджеты; `UnitVision`-фасад; зелёные существующие тесты ядра.
4. Задача 3: динамические препятствия, версии позы/тела, событийные обновления и hot-path кэши; замер после каждого крупного шага (правило «одно изменение — замер», записи в `PERF_LOG` при оптимизациях).
5. Задача 4: дельта-контакты, спецпути, удаление старого пути; зелёные тесты контактов/боя.
6. Задача 5: полный набор тестов; `Tools/gate.ps1 -Tier quick` в цикле + targeted Long затронутой области; полный `Tools/gate.ps1 -Tier full` с локом; after-замеры; `Tools/check-docs.ps1`; ревью `reviewer`/`/review`; отчёт `VisionService-Report.md` в `_Docs/reports/`; ADR по реализации; `_Docs/PERF_LOG.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, при необходимости `_Docs/TROUBLESHOOTING.md`/`_Docs/OPEN_ITEMS.md`.
7. Коммит — только после отдельной команды владельца; в коммит входят только файлы пакета (без `Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorBuildSettings.asset`).

---

## 8. Трассировка AC → задачи → тесты → артефакты

| AC | Задачи | Тесты/проверки | Артефакт |
|---|---|---|---|
| AC-1 | 2, 4 | структурный diff/ревью, существующие тесты, grep | отчёт, ревью |
| AC-2 | 2, 4, 5 | EditMode/PlayMode-матрица, существующие тесты | `TestResults/gate/<время>/`, отчёт |
| AC-3 | 2, 5 | `VisionServiceAimCachePlayModeTests` + счётчики | лог теста/замер |
| AC-4 | 3, 5 | `VisionDynamicOccluderGridTests`, `VisionServiceDynamicOccluderPlayModeTests` | тесты, телеметрия |
| AC-5 | 3, 5 | `VisionServiceStancePlayModeTests`, `VisionSteppedExposureTests` | тесты |
| AC-6 | 2, 4, 5 | `VisionServiceBudgetPlayModeTests`, `VisionServiceBudgetQueueTests` | тесты, счётчики |
| AC-7 | 4, 5 | `DetectionProcessorChangeSemanticsTests`, дельта-тесты | тесты, diff тестов |
| AC-8 | 3, 4, 5 | idle PlayMode/замер, `PerfDiag`/heapDelta | лог/отчёт |
| AC-9 | 1, 5 | перф-стенд 100/48/24, baseline/after | сводки в `_Docs/Metrics/` (подкаталог `VisionService/`), `PERF_LOG` |
| AC-10 | 2, 3, 5 | тесты настроек/сброса, `D-10` | тесты, `OPEN_ITEMS` |
| AC-11 | 1–5 | gate quick/targeted/full, `check-docs`, ревью | `summary.json`/XML, `_Docs/reviews/`, журналы |

---

## 9. Открытые пункты и журналы

- `D-10` (`_Docs/OPEN_ITEMS.md`): настройка/пересмотр бюджетов `VisionService` после замеров (владелец: «пока не могу сказать»).
- `M-03` (`_Docs/OPEN_ITEMS.md`): baseline/after-замеры `VisionService` на 100/48/24 юнитах.
- `Q-01` (`_Docs/OPEN_ITEMS.md`): общие численные бюджеты проекта — остаётся открытым.
- После реализации: `ADR` в `_Docs/DECISIONS.md`, строка в `_Docs/SESSION_LOG.md`, обновление `_Docs/CURRENT_STATE.md`, при находках — `_Docs/TROUBLESHOOTING.md`.
- Остаток 3.1 и порядок закрытия (третий проход ревью, решение по AC-8, ручная приёмка; `D-13` — отдельный follow-up) — `_Docs/plans/VisionService_Closure_Plan_2026-12-21.md`.
