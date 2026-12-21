# Ревью: CoverTestArena

- **Статус:** `NEEDS_WORK` → review-fix `2026-12-21`: blocker #1 и major #2/#3 исправлены, повторный targeted `20261221-211827` зелёный (EditMode 36/36, PlayMode 6/6, long=6); **приёмка `CoverTestArena` закрыта владельцем 2026-12-21**, полный gate по решению владельца не запускается; minor #4–#15 остаются открытыми как не-блокеры (см. `Review-fix` ниже и `_Docs/OPEN_ITEMS.md` `D-16`).
- **Область:** коммит `610e5235` (`feat(arena): add CoverTestArena with primitive cover and controller`), база `28dff8e7`; зависимость — `87a1409b` (`WeaponHold_Overhead.anim` подключён, `WeaponHold_R(L).anim` намеренно не подключён). HEAD = `610e5235`.
- **Контракт/документы:** `_Docs/reports/CoverArena-Report.md`, `_Docs/Metrics/CoverArena/CoverArena-measurements-pose-heights.md`, `_Docs/CURRENT_STATE.md`, `_Docs/OPEN_ITEMS.md` (`D-14`, `D-15`), `AGENTS.md`.
- **Доказательства:** targeted gate `TestResults/gate/20261221-203855` — EditMode 36/36 passed; PlayMode 5/6 passed, 1 failed (`SpawnButtons_SpawnTenPerClick_SelectAndOrderArenaUnits`); повтор только этого теста `TestResults/gate/20261221-204007` — 0/1 failed (воспроизводимо). Прогоны из отчёта (`20261221-170950`, `20261221-182945`, `20261221-183404`) в `TestResults/gate/` отсутствуют. Полный gate (`-Tier full`) не запускался. Ручная приёмка `CoverTestArena` подтверждена владельцем устно (2026-12-21).

## Review-fix (2026-12-21)

- **Blocker #1 исправлен:** `CoverTestArenaPlayModeTests.SpawnButtons_SpawnTenPerClick_SelectAndOrderArenaUnits` ждёт `driver.HasMoveIntent` по realtime-дедлайну 2 с (`WaitUntilRealtime`), а не 2 кадра — учитывает задержку реакции `RtsUnitMember.ScheduleRtsCommand` (0.32–0.5 с); ожидания не ослаблены.
- **Major #3 исправлен:** `Objective_IsSinglePersistentMarker_EnemiesApproachThenDefendCover` ставит точку `(0,0,0)` — все 10 врагов спавнятся в 12+ м (с учётом ±1.5 м jitter) и обязаны реально дойти: проверяются `Approaching==10/Defending==0` на старте, `Defending>=3` после подхода (тест идёт ~11 с вместо 0.7 с), зонный gate (`ZoneTacticalCoverEnabled`: false у подходящих, true у защитников), переназначение точки → все 10 снова в подходе с выключенным gate. Нестабильная проверка `AnyDefenderHasZoneDestination` заменена: в обороне без враждебной угрозы (`ThreatDirection` пуст) зонное резервирование в арене нестабильно (наблюдение: 1 из 10 защитников за ~17 с) — это существующая система `ZoneTacticalIntegrationDriver` (вне объёма пакета), заведено `D-16`.
- **Major #2 исправлен:** `_Docs/reports/CoverArena-Report.md` обновлён (фактические артефакты `20261221-211827`/`211740`, пометка об отсутствующих `170950/182945/183404`, актуальные тайминги и `test-tiers.json`), `_Docs/CURRENT_STATE.md`/`_Docs/SESSION_LOG.md` синхронизированы.
- **Проверка после фикса:** `TestResults/gate/20261221-211827`: EditMode 36/36 passed, PlayMode 6/6 passed (long=6, 0 failed/skipped); `TestResults/gate/20261221-211740`: `CoverTestArenaPlayModeTests` 5/5 (19.28 с; `Objective` 11.09 с, `SpawnButtons` 1.69 с). Полный gate не запускался.
- **Не входило в review-fix (остаётся):** minor #4–#15 (модель обновления/`OnGUI` контроллера, `ClearObjective`/`OnDisable`, волновой разнос, `StandOverheadTopHeight` 1.999 vs замер 1.975, `[Category("Long")]` без переобоснования, `ignoreFailingMessages`, builder, scene-тест, регрессия `CombatArena` и др.).

## Замечания по существу ревью (исходные, на `610e5235`)

### blocker

1. **Тест пакета детерминированно красный на HEAD — `SpawnButtons_SpawnTenPerClick_SelectAndOrderArenaUnits`.**
   - `Assets/_Tests/PlayMode/CoverTestArenaPlayModeTests.cs:178-184`: после `IssueGroupMove` тест делает два `yield return null` и сразу требует `driver.HasMoveIntent == true`.
   - Доказательство: `TestResults/gate/20261221-203855/playmode.xml` (PlayMode 5/6, failed на `CoverTestArenaPlayModeTests.cs:184`, 1.28 с); `TestResults/gate/20261221-204007/playmode.xml` (0/1 failed, та же строка).
   - Причина не флейк: `RtsUnitSelectionManager.IssueGroupMove` (`RtsUnitSelectionManager.cs:645-646`) → `RtsUnitMember.IssueMoveOrder` → `ScheduleRtsCommand` (`RtsUnitMember.cs:1547-1552, 7097, 7115-7120`) намеренно откладывает приказ на задержку реакции `UnitCombatStats.GetReactionDelaySeconds()` (`UnitCombatStats.cs:32-34, 124-128`: дефолт `Random.Range` 0.32–0.5 с; `Unit.prefab:9658` ранг `Rank_Soldier` = 0.32–0.5 с), исполнение — через `WaitForSecondsRealtime` (`RtsUnitMember.cs:7123-7137`). Два кадра короче задержки; прошлый «зелёный» `170950` прошёл, вероятно, из-за медленных первых кадров после загрузки сцены.
   - Чинить тест, а не ожидания: ждать `driver.HasMoveIntent` с realtime-дедлайном (≥1 с) или `WaitForSecondsRealtime(0.6f)` (как `CampMovementPlayModeTests.cs:164`); `Assert ordered == 1` на `:179` проверяет только `valid.Count`, а не доставку приказа.

### major

2. **Отчёт и состояние противоречат свежим доказательствам; «зелёные» артефакты недоступны.**
   - `_Docs/reports/CoverArena-Report.md:30-31`, `_Docs/CURRENT_STATE.md:3,8,22`, `_Docs/SESSION_LOG.md` заявляют targeted `20261221-170950` PlayMode 6/6 passed; фактический последний targeted-run `20261221-203855` — EditMode 36/36, PlayMode 5/6 failed; повтор `20261221-204007` — 0/1 failed.
   - Каталогов `20261221-170950`, `20261221-182945`, `20261221-183404`, `20261221-170103`, `20261221-141840` в `TestResults/gate/` нет — проверить 6/6 и 913/913 по артефактам нельзя.
   - `_Docs/CURRENT_STATE.md:2,37` и отчёт `:4` указывают HEAD `b3997cf7` и «незакоммиченные пакеты»; фактически HEAD `610e5235`, пакеты в коммитах (`28dff8e7`, `610e5235`).

3. **AC «подход → оборона у укрытий» проверен не полностью; тест проходит, не дожидаясь подхода.**
   - `CoverTestArenaPlayModeTests.cs:188-246`: точка `(0,0,12)`, враги спавнятся на `z=14` (`CoverTestArenaBuilder.cs:35,308-313`) — маркеры №5/№6 (`x=±1.5, z=14`) уже в радиусе 2.5 м от точки (`CoverTestArenaController.cs:18`, радиус 3.5 м).
   - Свежий `Objective_IsSinglePersistentMarker_EnemiesApproachThenDefendCover` прошёл за 0.739 с (`20261221-203855/playmode.xml`); дальние враги на реальное движение/прибытие не проверяются, циклы с дедлайном 25 с не ждут; `AnyDefenderHasZoneDestination` (`:382-407`) проверяет наличие любой зонной цели в границах арены, а не достижение укрытия/корректность позиции.

### minor

4. **Модель обновления/стоимость в кадре `CoverTestArenaController`.** `CoverTestArenaController.cs:97-100, 274-309`: при заданной точке каждый кадр `UpdateObjectiveEnemies` → `CollectEnemyAi` (`:311-326`) делает `UnitTeam.CopyActive` (полный обход всех `UnitTeam`, включая нейтралов/игроков/стейджинг) и `TryGetComponent<UnitAIController>` по каждому врагу; аллокаций нет, без цели `Update` — O(1). `OnGUI` (`:164-167, 422-437`) на каждое событие вызывает `PlayerSpawnCount`/`EnemySpawnCount`/`NeutralSpawnCount` (3 полных скана реестра + конкатенация строк); `PerformanceIsolation.DisableRuntimeImgui` не учитывается (в отличие от `RtsUnitSelectionManager.OnGUI:493`).
5. **`ClearObjective`/`OnDisable` не возвращают состояние AI.** `CoverTestArenaController.cs:235-242`: маркер и трекинг снимаются, но враги остаются в `Attack`/`Defense` старой точки, у подходивших навсегда `ZoneTacticalCoverEnabled=false` (`UnitAIController.cs:661-674`); `OnDisable` (`:84-89`) оставляет `m_HasObjective=true` (после re-enable маркер не восстановится). Тест `:242-245` проверяет только `HasObjective`/маркер.
6. **Мёртвая логика/упрощения в контроллере.** `CoverTestArenaController.cs:276-279` — `if/else` с одинаковым `CollectEnemyAi()`; `:355-361` `TryResolveGroundPoint` всегда `true` (`SetObjectivePoint` никогда не падает); `:117-118` двойная проверка панели (`IsPointerOverPanelArea()` уже внутри `UiPointerUtility.IsPointerOverUi()`).
7. **Волновой разнос спавна не ограничен.** `CombatTestArenaSpawner.cs:506-515` (`radius = 1.5 + 1.8 * wave`) и `:441-449`: для волны 5 радиус 10.5 м, `NavMesh.SamplePosition(..., 4f)` не достаёт до арены (маркеры `z=±14`, край пола `z=±20`), fallback ставит юнита в непроверенный `candidate`; тестом не покрыто.
8. **Замер `Stand_Overhead` top расходится с документацией.** `ArenaCoverSpec.cs:19` `StandOverheadTopHeight=1.999`, метрики `:13` — 1.999–2.000, свежий лог `20261221-203855/playmode.xml` даёт `headTop=1.975`; тест проходит с запасом всего 0.006 м (допуск 0.03, `CoverPoseMeasurementPlayModeTests.cs:132,342-348`).
9. **`[Category("Long")]` не соответствует свежим замерам.** `CoverTestArenaPlayModeTests.cs:14` (фикстур 5.68 с, самый долгий тест 1.56 с), `CoverPoseMeasurementPlayModeTests.cs:13` (2.49 с) при пороге `maxUnmarkedTestSeconds=15` (`Tools/test-tiers.json:4`); отчёт/CURRENT_STATE ссылаются на «~120 с». Тесты исключены из `quick` без текущего обоснования (`TestTierPolicy.md:16`).
10. **`LogAssert.ignoreFailingMessages = true` на весь фикстур** (`CoverTestArenaPlayModeTests.cs:30`, `CoverPoseMeasurementPlayModeTests.cs:24`) скрывает реальные ошибки: в `20261221-204007/playmode.log` при выгрузке сцены видны `Can't add component to object that is being destroyed` из `UnitAIController.OnDestroy` (`UnitAIController.cs:337,2193`) → `ZoneTacticalIntegrationDriver.Release` (`:239`) → `ZonePositionLifecycleLog.Emit`; путь воспроизводится новыми тестами с зонными резервами, тест его маскирует.
11. **Устаревшие комментарии/неподключённый рантайм-путь Overhead.** `WeaponHoldStateMappingTests.cs:8` — «five-state weapon hold model» при 10 стейтах; `UnitAnimControllerWeaponHoldSetup.cs:11-13` перечисляет не все стейты; `UnitEquippedWeaponPose.cs:46-47` — константы `OverheadStateName`/`CrouchOverheadStateName` используются только сетапом и тестом замера (игровой код их пока не включает — заявлено этапом 1 и `D-14`).
12. **Неполнота scene-теста.** `CoverTestArenaSceneTests.cs:151-167` проверяет только сериализованное `ArenaCoverPiece.Height`, не фактические `Renderer.bounds` мешей; `Width`/`Thickness` не проверяются; отсутствие `UnitSceneSpawner` и наличие `EventSystem`/`InputSystemUIInputModule` не ассертятся.
13. **Инструмент сборки сцены.** `CoverTestArenaBuilder.cs:90-110, 381-417`: `NewScene(Single)` в начале и открытие `SampleScene`/`CombatArena` additively с перепривязкой `Canvas`/`EventSystem`/`MissionSpawner`/`UnitSpawner` во временный объект в `SampleScene` и `CloseScene(..., true)` без сохранения — при запуске меню с несохранёнными донорами можно потерять правки/закрыть сцену.
14. **Гигиена рабочего дерева.** `ProjectSettings/EditorBuildSettings.asset` показывает `M` при пустом `git diff` (LF→CRLF) — контентного изменения нет.
15. **`CombatTestArenaSpawner` не покрыт регрессией `CombatArena`.** `CombatTestArenaSpawner.cs:502` (`!m_DisableAutoAttackOnSpawn && ai.IsAutonomousEnemy`) сохраняет прежнее поведение (`false` default, в `CombatArena.unity` поле отсутствует), но тестов на `CombatArena`/`SpawnInitial`/`SpawnSide` в наборе нет.

## Проверено и в порядке

- Дифф тестов: существующие тесты не удалены/не ослаблены (`WeaponHoldStateMappingTests` расширен двумя стейтами; в EditMode asmdef добавлена ссылка `Unity.AI.Navigation`; остальные тесты новые).
- EditMode targeted `20261221-203855`: 36/36 passed (`ArenaCoverSpecTests` 9, `WeaponHoldStateMappingTests` 7, `CoverTestArenaSceneTests` 1, `AIUnitZonePositionTests` 8, `AIUnitControlRoleTests` 11), 0 failed/skipped.
- Сцена `CoverTestArena.unity`: 16 `ArenaCoverPiece` (4 perimeter, 4 LowFence, 4 StandingFence, 1 WallDoor, 1 WallWindow, 2 Corner), 26 cube-примитивов, 53 зоны, `m_EnableZoneTacticalIntegration: 1`, NavMesh-ассет по guid совпадает с `.meta`, маски 128/64 совпадают со слоями (Unit=7, Ground=6), `m_SelectFirstPlayerUnitOnStart: 0`, `m_SpawnOnStart: 0`, `m_AutoSpawnEnabled: 0`, `m_DisableAutoAttackOnSpawn: 1`, сцена в `EditorBuildSettings` (guid совпадает с `.meta`).
- Аниматор: `Overhead`/`Crouch_Overhead` ссылаются на `WeaponHold_Overhead.anim` (guid совпадает); `WeaponHold_R(L).anim` нигде не подключён — намеренно.
- `UnitAIController.SetZoneTacticalCoverEnabled`: default `true`, не сериализуется; при `false` освобождает зонный запрос и чистит destination; гейт в `UpdateZoneTacticalIntegration` — O(1) bool без аллокаций.
- `CombatTestArenaSpawner`: дефолт `m_DisableAutoAttackOnSpawn=false`, `SpawnSide` → `SpawnSideInternal(..., 0)` сохраняет прежнее поведение и random-offset для `CombatArena`.
- `UiPointerUtility`: проверка панели арены по образцу существующих тестовых контроллеров, статический O(1)-хвост.
- Git: один логический коммит `610e5235` + зависимость `87a1409b` (только `.anim`/`.meta`), секретов нет, чужие файлы не тронуты.

## Не проверено и почему

- **Полный gate (`-Tier full`) и полный `quick`/EditMode на HEAD** — не запускались (только по прямому запросу); артефакты `170950`/`182945`/`183404` отсутствуют на диске.
- **Ручная визуальная приёмка** — подтверждена владельцем устно, по артефактам не проверяема.
- **Мышиный ввод и IMGUI-кнопки**: клики по `OnGUI`, выбор точки ЛКМ (raycast), выбор юнитов мышью, полёт камеры — тесты используют программные seams; автотестами не покрыты.
- **Инвентарь/пресет сверх проверенного**: drag/drop, тултипы, вес, редактирование ростера Mission Prep — только ручная приёмка; автотесты проверяют открытие/закрытие I/U, inline-модификации, unequip/equip, ленивый спавн 24+3 и staging `z<-700`.
- **`CombatArena` и другие сцены** после правок `CombatTestArenaSpawner`/`UnitAIController` — не запускались.
- **Волны спавна >1** (позиции/кольцевой разнос/пребывание на NavMesh) и 6+ повторных кликов — не проверялись.
- **Игровое использование `Overhead`/`Crouch_Overhead`** — рантайм-путь отсутствует (ожидаемо по отчёту/`D-14`); проверен только замер аниматора.
- **`Tools/check-docs.ps1`** — не запускался ревьюером.
