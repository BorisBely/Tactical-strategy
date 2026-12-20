# Отчёт: сценирование отрядов и предпросмотр в BaseCamp (`CampSquadStagingPreview`)

**Состояние:** реализовано 2026-12-19 с открытыми пунктами (`D-11`, `M-04`, `D-12`; ручная приёмка не выполнена; повторное ревью не проводилось).
**HEAD / основание:** `main` / `ffde9a6c` + рабочее дерево пакета.
**План и контракт:** `_Docs/plans/archive/BaseCamp_Squad_Staging_Preview_Plan_2026-12-17.md` (P1–P6, AC-1…AC-18), `_Docs/reviews/CampSquadStagingPreview-review.md`.
**Координация:** heavy-лок `owner.json` взят 15:30, heartbeat обновлялся на каждом heavy-шаге, после завершения heavy снят; документация и коммит — light.

## Реализованное поведение

- **P1. Геометрия и раскладка.** `BaseCamp` пересобран из `SampleScene`: земля 140×140, границы сдвинуты; 9 площадок в линию `x=-40..40`, `z=-55`, фронт `+Z`, 9 слотов шеренги с шагом 0.9 м (неполный состав центрируется), машина сзади по центру с поворотом 36°; 48 home-маркеров (16 групп: 6×4 + 4×3 + 6×2); 6 слотов стоянки (2 колонки × 3, шаг 9 м, порядок = порядок списка машин профиля); обновлены материалы, NavMesh и `CampSceneValidator` (состав, единый фронт, коллинеарность, достижимость по NavMesh).
- **P2. Camp-режим и профиль.** `SquadRulesConfig.CreateCampRules` копирует правила и ставит `MaxSquads=9` (дефолт боя не меняется); `SquadSystem.EnsureCampExists` создаёт camp-инстанс до инициализации доски U, без `SquadCombatOverlayController`, контекст Editor; 10-й отряд отклоняется валидацией; в UI кнопка «Создать отряд» и drop-зоны блокируются при 9 отрядах. `ProfileSchema.CurrentVersion=2`, поле `ProfileSaveData.squads` (`SquadSaveData`), миграция v1→v2 с пустым блоком; `ProfileSaveDataCopy` сохраняет блок; `CampProfileCaptureService.CaptureAll` захватывает отряды, `SquadSystem.LoadSquads` применяет их без dirty-пометки и без потери `missionUnitIds`/`missionVehicleIds`; `CampMissionPrepProfileBridge` привязывает `UnitPersistentId`/`VehiclePersistentId` к ID профиля.
- **P3. Сценирование.** `CampSquadStagingService` (без `Update`/`LateUpdate`; только `SquadChanged` и загрузка): свободные юниты случайно распределяются по домам кластерами 2–4 (best-fit по вместимости групп, все свободные `AtHome=true`, для всех юнитов резервируется home); при загрузке участники сохранённых отрядов и машины ставятся в слоты/на стоянку мгновенно; при изменениях в U (включая undo/redo) затронутые юниты бегут (`Run`) в слот или домой, при недостижимости (`NavMesh.CalculatePath` не `PathComplete`) — fallback-warp; по прибытии разворачиваются по фронту; машины телепортируются на площадку/стоянку со сбросом скоростей и `isKinematic`; ручные приказы после прибытия не откатываются; вложенные (пассажирские) отряды получают свои площадки, машина — только у host-отряда.
- **P4. Двойной клик и лимиты.** В `MissionPrepSquadBoardController` двойной клик по карточке/иконке отряда, ячейке юнита карточки, строке машины и резервным ячейкам (юнит/машина) вызывает `CampSquadPreviewBridge`; одиночный клик и drag/контекстные меню сохранены; в бою мост отсутствует и поведение не меняется. В camp-режиме двойной клик по посадочному месту не очищает место (`MissionPrepVehicleSeatSlotView`), а открывает кадр юнита.
- **P5. Камера.** `CampCameraFrameSolver` + `CampCameraDirector`: кадры площадки (резервные границы = 9 слотов + слот машины, фит по 8 углам в правую полосу U, целевая точка ~0.86), юнита (пружинное следование с упреждением по скорости, сохранение yaw/pitch при переходе отряд→юнит), стоянки; плавные переходы в сферических координатах с ограничением угловой скорости, коалесценция запросов 0.15 с, повторный выбор цели — no-op, без автоорбиты площадки; `CampLegacyUiAdapter` больше не двигает камеру при открытии U; закрытие U/ручной ввод отпускают фокус через `RtsSceneFlyCameraController.SyncAnglesFromTransform` без рывка. Обновлены ожидания `BaseCampLegacyIntegrationPlayModeTests` под новый контракт.

## AC → доказательства

| AC | Доказательство | Статус |
|---|---|---|
| AC-1 геометрия | `CampSquadLayoutTests` (14/14), `BaseCampSceneTests` (геометрия сцены) | выполнено |
| AC-2 достижимость NavMesh | `CampSceneValidator.ValidateNavMesh` (sample + `NavMesh.CalculatePath`), ошибок в логе `20261219-202746` нет | выполнено (без отдельного теста «все пары») |
| AC-3 старт 24/3 на маркерах | `BaseCampSceneTests`, `BaseCampLegacyIntegrationPlayModeTests` bootstrap 24/3/24, `CampSceneValidator` | выполнено |
| AC-4 лимит 9 | `CampSquadLayoutTests.CampRules_TenthSquadIsRejected_AndNinthAllowed`, `CampSquadStagingPreviewPlayModeTests.Board_NineSquads...` (кнопка/drop-зона/10-й отклонён) | выполнено |
| AC-5 сохранение состава/вложенности/машин | `CampProfileSquadSaveTests` (схема v2, миграция, roundtrip, копия слота), `CampSquadStagingPreviewPlayModeTests.Staging_ProfileSaveReload...` | выполнено |
| AC-6 бой без изменений | `SquadRulesConfig.Default.MaxSquads == 0` (тест), `MissionPrepSquadBoardPlayModeTests` + `BaseCampLegacy...` 60/61 (единственный failed — известный `D-06`) | выполнено; нужен повтор/принятие D-06 |
| AC-7 свободные по домам 2–4 | `CampSquadLayoutTests` (распределение, детерминизм seed), `CampSquadStagingPreviewPlayModeTests.Staging_FreeUnits...` | выполнено; после ревью исправлен best-fit |
| AC-8 бег в слот и разворот | `CampSquadStagingPreviewPlayModeTests` (arrival + dot forward >0.95) | выполнено |
| AC-9 открепление/роспуск домой | код staging + vehicle unassign в `Staging_FreeUnits...`; отдельного PlayMode-теста на бег домой при роспуске нет | частично |
| AC-10 ручные приказы | `Staging_FreeUnits...` (прямой `IssueMoveOrder`, юнит остаётся вне слота) | выполнено |
| AC-11 вложенный отряд/машина host | `Staging_ProfileSaveReload...` (host pad + guest pad, машина у host) | выполнено |
| AC-12 покой | `CampSquadStagingService` без Update/LateUpdate; `CampCameraDirector.LateUpdate` early-return при неактивном фокусе; idle-замер аллокаций не проводился | частично (`M-04`) |
| AC-13 двойной клик без drag/удаления | `CampCamera...` (карточка, юнит-кнопка), seat-view исправлен; PlayMode-теста на seat/vehicle-row double-click нет | частично (`D-12`) |
| AC-14 лимит 9 + вместимость машины | camp-правила и существующий `CheckIncomingCapacity`; тест лимита 9 | выполнено (7–9 отдельным тестом не покрыто) |
| AC-15 фит площадки/стоянки в полосу U | `CampSquadLayoutTests` (8 углов), `CampCamera...` (`WorldToViewportPoint` для площадки и стоянки) | выполнено |
| AC-16 неподвижность кадра отряда | `CampCamera...` (0.45 с — позиция <0.001, угол <0.05°) | выполнено |
| AC-17 follow юнита/yaw-pitch/возврат | `CampCamera...` (сохранение yaw/pitch, follow при движении, возврат на тот же кадр) | выполнено |
| AC-18 одиночный клик/закрытие U | `CampCamera...` + обновлённые `BaseCampLegacyIntegrationPlayModeTests` | выполнено |

## Автотесты и артефакты

- **Красный прогон до сцены/фикса:** `TestResults/gate/20261219-153749` — EditMode 18/21: `BaseCampSceneTests` падали на старой сцене (0 площадок/3 стоянки), `CameraFrameSolver_FitsReservedBounds...` падал по точности композиции; затем сцена пересобрана и композиция исправлена (`20261219-154928` 20/21 → `20261219-160032` `CampSquadLayoutTests` 14/14).
- **Финальный targeted после ревью-фиксов:** `TestResults/gate/20261219-202746` — EditMode 21/21 (`CampSquadLayoutTests;CampProfileSquadSaveTests;BaseCampSceneTests`), PlayMode 4/4 (`CampSquadStagingPreviewPlayModeTests`, Long, 82.8 с), skipped 0, `success=true`; логов `CampSceneValidator:` нет.
- **Новый Long fixture:** `CampSquadStagingPreviewPlayModeTests` (4 теста): staging/ручной приказ/машина; save/reload + вложенный отряд; лимит 9 в UI; камера (одиночный/двойной клик, фит, follow, возврат, стоянка, закрытие U). `Tools/test-tiers.json`: `longFixtures` + areas; `expectedCounts`: full 865/367, quick 865/216, long 0/151.
- **Затронутые Long targeted:** `TestResults/gate/20261219-174915` (`BaseCampLegacyIntegrationPlayModeTests;MissionPrepSquadBoardPlayModeTests`) — 61 total, 60 passed, 1 failed: `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` (`D-06`); отдельный targeted `20261219-180945` — 0/1 тот же тест (`Setting HipFire did not start a base-layer transition`, `D-06`). Новый home-старт отодвигает часть юнитов в дальние LOD-полосы, из-за чего `D-06`-тайминг стал вероятнее; отдельным пакетом `D-06`.
- **Полный gate:** `TestResults/gate/20261219-181729/editmode.xml` 865/865 passed; `playmode.xml` 367 total / 364 passed / 3 failed (`D-06`: `CampSpawnedArmedUnit...`, `ManualBoltCycle...("Tune-Bolt762x54R")`, `...("Tune-Sniper762")`), skipped 0. `summary.json` отсутствует: обёртку gate прервали после записи XML; владелец 2026-12-19 велел не перепрогонять full (зафиксировано `D-11`). Quick не запускался.
- **Diff тестов:** добавлены `Assets/_Tests/EditMode/CampSquadLayoutTests.cs` (14), `CampProfileSquadSaveTests.cs` (5), `Assets/_Tests/PlayMode/CampSquadStagingPreviewPlayModeTests.cs` (4 Long); изменены `BaseCampSceneTests.cs` (+1 тест геометрии/состава, проверки сцены) и `BaseCampLegacyIntegrationPlayModeTests.cs` (только U-камера-контракт: открытие U/одиночный клик не двигают камеру, закрытие без рывка; проверки не ослаблены). Удалённых/пропущенных/`[Ignore]` тестов нет.

## Ревью и исправления

`_Docs/reviews/CampSquadStagingPreview-review.md` — вердикт **NEEDS_WORK**. Закрыто после первого прохода: best-fit распределение домов без потери `AtHome`; запрет удаления посадочного места двойным кликом в camp; fallback-warp при недостижимом NavMesh-пути; проверка достижимости в `CampSceneValidator`; сохранение mission roster при загрузке; ограничение пиковой угловой скорости (×1.5); шрифт номеров площадок (`LegacyRuntime.ttf`); повторная targeted-проверка 21/21 + 4/4. Открыто: перф-бриф/замеры камеры (`M-04`), полнота тестов (`D-12`), `D-06`/`summary.json` (`D-11`), ручная приёмка.

## Не проверено

- Ручная/визуальная приёмка (human-only): читаемость кадра в полосе U, номера площадок на земле, 36° машины, переходы/рывки камеры, группы у домов, двойные клики по местам машины.
- Нет `summary.json` полного gate и зелёного `success=true` (XML с 3 `D-06`-падениями); quick этого пакета не запускался.
- Нет перф-замеров `CampCameraDirector` (аллокации/время кадра, idle 60 кадров) и записи `_Docs/PERF_LOG.md` (`M-04`); горячий путь: `ComposePose` до 20 итераций при активном фокусе.
- Нет повторного прохода ревьюера (`PASS`) после исправлений; `D-12` — тесты AC-9 (роспуск), AC-14 (7–9 юнитов + машина), seat/vehicle-row double-click, коалесценция/ручной ввод.
- Габариты кадра стоянки в `CampCameraFrameSolver.ResolveParkingBounds` фиксированные (5.4×5.4), не по размерам конкретной машины.
