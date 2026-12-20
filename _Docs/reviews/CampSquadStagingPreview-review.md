# Ревью: BaseCamp squad staging preview

- **Вердикт:** `NEEDS_WORK` (первый проход; повторный проход не проводился)
- **Пакет:** `_Docs/plans/archive/BaseCamp_Squad_Staging_Preview_Plan_2026-12-17.md`
- **HEAD:** `ffde9a6c` + рабочее дерево пакета
- **Артефакты:** `TestResults/gate/20261219-154928`, `160032`, `174221`, `174915`, `180945`, `181729` (XML), `202746` (после исправлений)
- **Отчёт:** `_Docs/reports/CampSquadStagingPreview-Report.md`

## Находки первого прохода

### major (закрыты после прохода)
1. `Assets/_Scripts/Camp/CampHomeDistributor.cs` — кластеры могли не помещаться в группы/fallback обрезал кластер и оставлял свободных с `AtHome=false`; тесты с random seed могли флейкать. Исправлено: сортировка кластеров, best-fit по вместимости, при нехватке — раскладка по нескольким группам без потери `AtHome`. Проверено `CampSquadLayoutTests` и `CampSquadStagingPreviewPlayModeTests` (`20261219-202746` 21/21 + 4/4).
2. `Assets/_Scripts/UI/MissionPrep/MissionPrepVehicleSeatSlotView.cs` — двойной клик по посадочному месту в camp чистил место вместо кадра юнита (AC-13). Исправлено: в camp (`CampSquadPreviewBridge.Instance != null`) двойной клик не очищает место; для компактной строки передаёт клик в board, где юнит получает кадр. Автотеста на seat/vehicle-row double-click нет (`D-12`).
3. `Assets/_Scripts/Camp/CampSquadStagingService.cs` — не было fallback-warp при недостижимости пути (`NavMesh.CalculatePath`). Исправлено: при не-`PathComplete` `ApplyRunOrder` возвращает false → `WarpUnit`.
4. `Assets/_Scripts/Camp/CampSceneValidator.cs` — проверялась только близость к NavMesh, не достижимость. Исправлено: sample + `NavMesh.CalculatePath` от стартового маркера; в `20261219-202746` ошибок нет.
5. `Assets/_Scripts/Camp/CampCameraDirector.cs` — пиковая угловая скорость SmoothStep могла быть ~1.5× лимита. Исправлено: длительность ×1.5 для дельты угла.
6. `Assets/_Scripts/Camp/CampCameraDirector.cs` — нет перф-брифа/замеров hot path (камера обновляется в `LateUpdate`, `ComposePose` до 20 итераций). Не закрыто: вынесено в `M-04`.
7. Gate/DoD: полный XML `20261219-181729` содержит 3 известных `D-06`-падения, `summary.json` отсутствует (обёртка прервана; владелец велел не перепрогонять full). Не закрыто: `D-11`.

### minor (закрыты)
- `SquadSystem.LoadSquads` вызывал `MissionRoster.SyncWithRepository` и терял свободные mission-единицы. Исправлено: после `Apply` roster не синхронизируется, контекст ставится напрямую.
- `BaseCampSceneBuilder.CreatePadNumber` оставлял `TextMesh` без шрифта. Исправлено: `LegacyRuntime.ttf` + материал; сцена пересобрана, в YAML `m_Font` задан (9 меток).
- Документы/план/журналы не были обновлены на момент ревью — обновлены в том же коммите.

### minor (открыты)
- `Assets/_Scripts/Camp/CampCameraFrameSolver.cs` — `ResolveParkingBounds` использует фиксированные 5.4×5.4 вместо габаритов конкретной машины (P5).
- `D-12`: нет PlayMode-тестов на бег домой при роспуске/откреплении (AC-9), запрет машины для 7–9 юнитов (AC-14), double-click по строке/ячейке машины и посадочным местам, коалесценцию камеры и ручной ввод, idle-замеры.
- Предупреждения `FindObjectsByType(..., FindObjectsSortMode.None)` (CS0618) в новом коде; `m_SquadSpawner`/`m_LogStaging` в `CampSquadStagingService` имеют ограниченное использование.
- Ручная/визуальная приёмка не выполнена.

## Проверено и подтверждено

- Прочитаны план, `AGENTS.md`, `PlanExecutionPolicy.md`, `TestTierPolicy.md`, `PerformancePolicy.md`; дифф тестов проверен первым: удалений/`[Ignore]`/skip нет, изменения существующих ожиданий в `BaseCampLegacyIntegrationPlayModeTests` соответствуют новому U-камера-контракту.
- Артефакты: `20261219-154928` 20/21 (red: scene/geometry), `160032` 14/14, `174221` 4/4 Long (91.1 с), `174915` 60/61 (1 failed — `D-06`), `180945` 0/1 (тот же `D-06`), XML full `181729`: EditMode 865/865, PlayMode 364/367 (3 failed — `D-06`), `202746` 21/21 + 4/4 (Long 82.8 с).
- Тиры: `Tools/test-tiers.json` full 865/367, quick 865/216, long 0/151 (`quick+long==full`, EditMode без Long); новый fixture в `longFixtures` и областях; expected counts соответствуют XML полного прогона.
- Сцена/геометрия: 9 площадок × (9+1), 48 домов (6×4+4×3+6×2), 6 стоянок, NavMesh данные, валидатор без ошибок в логе.
- Camp-режим: порядок bridge (-400) → staging (-390) → board; `MaxSquads=9`, без overlay, контекст Editor; профиль v2/миграция/roundtrip/копия слота; захват/загрузка без dirty; staging идемпотентен по diff, ручные приказы не перебиваются, undo/redo через `SquadChanged`, машины телепортируются, вложенные отряды на своих площадках; камера: двойной клик/фит/неподвижность/follow/yaw-pitch/возврат/закрытие U.
- Модель обновления: `CampSquadStagingService` без Update/LateUpdate; `CampCameraDirector.LateUpdate` early-return при неактивном фокусе; в покое нет пересборок/поисков; аллокации и перф-замеры не подтверждены (`M-04`).
