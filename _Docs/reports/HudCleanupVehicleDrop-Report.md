# Отчёт пакета `HudCleanupVehicleDrop`

**Состояние:** выполнен (изменения в рабочем дереве поверх HEAD `4024bf85`; вместе с незакоммиченным `CampSavesMissionDrop`; коммит не создавался)
**HEAD и baseline:** `4024bf85`; последний полный gate — `TestResults/gate/20261219-014722/summary.json`
**План и пункты контракта:** запрос владельца 2026-12-19: (1) free-area drop в колонке «на задание» под кнопкой «Создать отряд» должен так же работать для машины — создавать новый отряд без overlay-подсветки; (2) убрать из HUD отряда кнопки «свернуть» на карточках, кнопку «Все/Живые» и «+» — всю верхнюю шапку; остаться должны только список отрядов и элементы.
**Изменённые файлы (этот пакет):** `Assets/_Scripts/UI/Squads/SquadCombatOverlayController.cs`, `Assets/_Scripts/UI/Squads/SquadHudCardBuilder.cs`, `Assets/_Scripts/UI/Squads/MissionPrepSquadBoardController.cs`, `Assets/_Tests/PlayMode/SquadCombatOverlayPlayModeTests.cs`, `Assets/_Tests/PlayMode/MissionPrepSquadBoardPlayModeTests.cs`, `Tools/test-tiers.json`, `_Docs/reports/HudCleanupVehicleDrop-Report.md`, `_Docs/DECISIONS.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`.
**Координация/блокировки:** лок брался на heavy-прогоны; первый запуск `20261219-033237` не дал XML из-за открытого Unity Editor (PID 15848); владелец закрыл Editor, после чего targeted и quick выполнены; лок освобождён.
**Tier / последний полный прогон:** `quick` `20261219-033800`: EditMode 845/845, PlayMode 216/216, auto-targeted Long 144/144, `excludedCategory=Long`, `durationSeconds=1712.134`, `tierIntegrity.verified=true`, `testsDecreased=false`, `success=true`; последний full `20261219-014722` (842/842, 360/360), пакетов после full: 3/5 (`fullGateDue=false`).

## Реализованное поведение
- **Машина в свободную область:** в `MissionPrepSquadBoardController.RefreshCompatibleTargets` ветка `VehicleCell` теперь добавляет `MissionColumnDropZone` в allowed targets, если `PreviewCellState(cell)` валиден, без `AddCompatibleTarget` (overlay-подсветка на viewport не создаётся). Drop машины из резерва в свободную область под «Создать отряд» создаёт пустой отряд с назначенной машиной; существующие цели `CreateSquadCard`/`VehicleSlot` и их подсветка работают как раньше. Машина уже в отряде в текущем UI не является drag-ячейкой (строка `SquadVehicleRow` — кнопка раскрытия мест), отдельный drag машины из отряда не добавлялся.
- **HUD без шапки:** из `SquadCombatOverlayController` удалены `Toolbar`, кнопки `+` (`CreateSquadButton`) и `Все/Живые` (`FilterButton`), фильтр уничтоженных (`m_HideDestroyed`/`ToggleDestroyedFilter`), `CreateSquadFromSelection` и `CreateGhostButton`; viewport занимает всю высоту панели, панель content-fit без запаса под toolbar. Из `SquadHudCardBuilder` и контроллера удалены `CollapseButton`/`m_Collapsed`/`ToggleCollapse`; тело карточки всегда активно; заголовок карточки с названием и кнопкой машины сохранён.
- **Только список и элементы:** в HUD остались карточки отрядов (заголовок, иконка отряда, подгруппы, юниты, drop-зоны) и маркеры; карточки уничтоженных отрядов показываются как раньше в режиме «Все».
- **Модель обновления:** новых `Update`/`LateUpdate`/подписок нет; удалённые обработчики и кнопки работали по нажатию.

## Таблица AC → доказательство
| AC | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | Машина из резерва в свободную область под «Создать отряд» создаёт отряд с машиной без overlay | `VehicleCellDropToMissionFreeArea_CreatesEmptySquad_WithoutHighlight` (реальный raycast в точку под `CreateSquadCard`, `IsTargetAllowed`, отсутствие overlay, `AssignedVehicle`, `MissionRoster`); существующие `VehicleDropToMissionColumn_CreatesEmptySquadWithVehicle` и `DragVehicleCell_ShowsOnlyCompatibleTargetsAndDropsOnlyOnThem` | targeted `20261219-033400` (68/69, единственное падение — HUD-тест) → quick `20261219-033800` (auto-targeted Long 144/144) | выполнено |
| AC-2 | В HUD нет `Toolbar`, `+`, `Все/Живые`, `CollapseButton`; тело карточки всегда видно; список/элементы сохранены | `Overlay_CardUsesCompactLayout` (нет `CollapseButton`), `Overlay_FiveSquads_FitReferenceHeight_WithoutScroll` (нет Toolbar/кнопок, панель 680 px), `Overlay_NoOpaqueBackgrounds_AndStatesReadable`, `Overlay_SingleSquad_PanelIsContentFit` (136 px), `Overlay_EmptyList_DoesNotInflatePanel` (0×4), `Overlay_CollapseRemoved_BodyStaysVisible`, `Overlay_FilterRemoved_ShowsAllSquadsWithoutHeaderControls`; `Overlay_Vehicle_HeaderButtonSelectsVehicle` сохранён | targeted `20261219-033654` (19/19, long=1); quick `20261219-033800` (216/216, auto-targeted Long 144/144) | выполнено |
| AC-3 | Счётчики тиров и производительность HUD не сломаны | `Tools/test-tiers.json`: full 845/363, quick 845/216, long 0/147; `SquadHudPerfPlayModeTests` в targeted и auto-targeted Long — passed; новых `Update` нет | `summary.json` quick `20261219-033800` (`tierIntegrity.verified=true`, `testsDecreased=false`) | выполнено |

## Автотесты
- Команда targeted: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools\gate.ps1 -Filter 'SquadCombatOverlayPlayModeTests;SquadHudPerfPlayModeTests;MissionPrepSquadBoardPlayModeTests'`.
- Первый запуск `20261219-033237`: XML отсутствует (exit=1) — в проекте был открыт Unity Editor; владелец закрыл Editor.
- Targeted `TestResults/gate/20261219-033400/summary.json`: EditMode 0 (фильтр без EditMode-тестов), PlayMode 68/69, единственное падение `Overlay_FilterRemoved_ShowsAllSquadsWithoutHeaderControls` — тест ждал высоту панели 272 px для карточек с 1 юнитом, фактически 218 px; проверка исправлена на сумму фактических высот карточек.
- Targeted `TestResults/gate/20261219-033654/summary.json`: PlayMode 19/19 (`SquadCombatOverlayPlayModeTests` + `SquadHudPerfPlayModeTests`), skipped 0, long=1, `success=true`.
- Команда quick: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools\gate.ps1 -Tier quick`.
- XML/лог/summary quick: `TestResults/gate/20261219-033800/summary.json`, `editmode.xml`, `playmode.xml`, `playmode-targeted.xml`.
- Tier / excluded category / длительность: `quick`, `Long`, 1712.134 s (EditMode 7.198 s, PlayMode 369.983 s, auto-targeted Long 1241.946 s).
- Всего / passed / failed / skipped: EditMode 845/845/0/0; PlayMode quick 216/216/0/0; auto-targeted Long 144/144/0/0; `tierIntegrity.verified=true` (quick 216 + long 147 == full 363), `testsDecreased=false`, `fullGateDue=false`, `success=true`.
- Diff тестов: добавлен 1 Long-тест `VehicleCellDropToMissionFreeArea_CreatesEmptySquad_WithoutHighlight`; обновлены ожидания/названия HUD-тестов (убраны проверки toolbar/filter/collapse, проверяются их отсутствие, новые размеры панели, отсутствие overlay); удалённых/`[Ignore]`/skip нет.
- Предреализационный red не зафиксирован: тесты и реализация внесены одним пакетом; первый targeted выявил ошибку ожидания теста, не дефект продукта.

## Ручная проверка
- [ ] Визуально в HUD: нет верхней шапки с `+` и «Все/Живые», на карточках нет кнопки «свернуть», список/юниты/иконки/кнопка машины на месте.
- [ ] Перетащить машину из резерва в свободное место под «Создать отряд» — создаётся отряд с машиной, подсветки колонки нет.

## Производительность
- Не требуется: изменения UI-компоновки и обработчиков нажатий, hot-path не менялся; новых `Update`/аллокаций в покое нет; `SquadHudPerfPlayModeTests` проходит.

## Отклонения / ограничения
- Машина внутри существующего отряда (`SquadVehicleRow`) не является drag-источником в текущем UI; расширен только существующий drag машины-ячейки из резерва. Если нужен перенос машины из отряда перетаскиванием — это отдельный drag-контрол и команда переназначения.
- Заголовок карточки (название отряда и кнопка машины) сохранён; удалена верхняя шапка HUD и кнопки сворачивания.

## Не проверено
- Визуальная ручная приёмка в разрешениях 1080p/720p/4:3/21:9 (human-only).
- Полный `-Tier full` не запускался: каденция не просрочена (`fullGateDue=false`, 3/5); quick + auto-targeted Long зелёные. Последний full остаётся `20261219-014722`.

## Gate
- Targeted `20261219-033654`: 19/19, skipped 0, `success=true`.
- Quick `20261219-033800`: EditMode 845/845, PlayMode 216/216, auto-targeted Long 144/144, skipped 0, `excludedCategory=Long`, `durationSeconds=1712.134`, `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=false`, `success=true`.
- Последний full `20261219-014722`: EditMode 842/842, PlayMode 360/360, `success=true`; пакетов после full 3/5.
