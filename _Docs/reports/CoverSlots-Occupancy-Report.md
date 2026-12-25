# CoverSlots — занятие укрытий: одно укрытие, раскладка слотов, fallback-ряды и path-бюджет

**Дата:** 2026-12-25
**Ветка / HEAD:** `main` / `fc00fc43` (occupancy + review-правки)
**Основание:** замечания владельца по демо этапа 2: призраки показываются, но «где и сколько» плохо — слоты смешиваются между соседними зонами, 3-м забор давал 2 слота в центре, fallback уходил кольцами до 10 м, 24 выделенных давали 20 призраков, путь юнита до укрытия не проверялся (юнит мог бежать вокруг длинной стены за укрытием).
**Vision/параметры:** `_Docs/design/CoverSlot_Occupancy_Vision_2026-12-25.md`; контракт `CoverSlot_Orders_Contract_2026-12-24.md`; §9.1 `Level_Assembly_Guide.md`.

## Что изменено

- **Раскладка слотов (`CoverSlotResolver`, `CoverSlotSpec`):** центр-отступ от торца `EndCenterMargin=0.45 м`, шаг 0.70 м; `span = L − 0.90`, `count = max(1, floor(span/0.70)+1)`, равномерно по `span`. 3-м забор → **4 слота** (±1.05/±0.35), 6-м стена → **8**, 5-м борт машины → **6**, 1-м ящик → 1 на грань. `Opening`/`Window` резолвятся по одному центру-слоту на каждой стороне (2 слота в зоне; сторона выбирается запросом).
- **Одно целевое укрытие и активная сторона (`CoverSlotService.TrySelectTargetZone/QueryTargetSlots`):** выбор одной зоны по пятну/грани в радиусе 3 м (с учётом подсказки луча курсора/камеры), активная сторона — Wall по `SurfaceNormal` наружу, Obstacle/машина — грань к курсору/камере, Opening/Window — сторона курсора, Corner — `CornerFacing`. Возвращаются только слоты активной стороны, отсортированные по дистанции к курсору; соседние зоны, противоположная сторона и кросс-зонный дедуп убраны. `QuerySlotsNear` теперь использует этот путь.
- **Fallback-ряды (история ревизии 1, заменено ревизией 2):** до 3 рядов постоянной ширины `span0` только low/standing Wall/Obstacle; в ревизии 2 удалены из резолвера/сервиса и заменены одним рядом от клика.
- **Path-бюджет (`CoverPathProbe.cs`: `ICoverPathProbe`, `LinearCoverPathProbe`, `NavMeshCoverPathProbe`; `CoverAssignmentService`):** полный NavMesh path; слот/fallback допускается при `P ≤ max(D×1.5+2.0 м, 5.0 м)` и `P ≤ P_click+4.0 м`; длина кэшируется по `(UnitId, SlotId, GeometryVersion, StartX/Z)` и сбрасывается при смене цели/стороны/геометрии; `NavMesh.Raycast` как дешёвая проверка прямой, `CalculatePath` только при блокировке. `CoverAssignmentRequest.StartPoint` — позиция юнита; demo передаёт её. `TacticalWorld` создаёт `NavMeshCoverPathProbe`.
- **Все N выделенных = N призраков (`CoverAssignmentService`, `CoverDemoController`):** при исчерпании слотов/локальных fallback-рядов остальные получают **обычную точку** (сетка 0.70 м вокруг курсора, NavMesh/clearance, без пересечения с уже занятыми), `CoverAssignmentResult.IsOrdinaryPoint`; демо показывает призрака и для обычной точки (подпись «точка»), `CommitPreview` пропускает fallback/обычные точки. При отсутствии цели/кандидатов `HasSlot=false`.
- **Курсор/подсказка:** при попадании луча в укрытие `_point` берётся с попадания (не с земли за укрытием); вертикальная подсказка (верх забора/ящика/подоконника) выбирает сторону по камере; для `Opening`/`Window` сторона — по камере/подсказке; для пары противоположных Wall-зон при равной дистанции предпочитается грань к камере. `TrySelectTargetZone` покрыт EditMode-тестом на верх ящика/окна/пары стен.
- **Review-правки (по итогам ревью `CoverSlots-Occupancy-review.md`):** fallback-ряды постоянной ширины `span0` и только для low/standing Wall/Obstacle (tall/Opening/Window/Corner — сразу обычные точки); fallback/ordinary помечены `Hide.Exposure=Exposed`, обычная точка без Hide-слоя в демо; двухпроходное назначение (сначала слоты/fallback, затем обычные точки, чтобы обычная точка не занимала место слота); кэш fallback чистит старые `m_SlotIndex`; `NavMeshCoverPathProbe` не теряет Y и проверяет усечение углов; `TryGetSlot` ищет fallback по кэшу стороны; удалены неиспользуемые поля/ветки.

## Результат на арене (`CoverTestArena`)

### Ревизия 3 (2026-12-25, отмена click-row)

По фидбеку владельца отменены: направление от клика/click-row, компактное ordinary-формирование вокруг клика и «без спецправил для двери/окна/угла/высокой стены». Возвращено: **один ряд fallback за укрытием** на активной стороне (глубина `Standoff+0.80`, ширина `span0`, шаг 0.80; только low/standing `Wall`/`Obstacle`; `Exposed`), для `Opening`/`Window`/`Corner`/tall-стен локального ряда нет — обычные точки; ordinary-точки — прежняя локальная сетка вокруг курсора/клика (шаг 0.80, до 4 колец, двухпроходно, без пересечения). Сохранены: шаг слотов 0.80 (569 слотов), лимит дальности юнита `P≤2×радиуса=6 м`, `P−D≤5 м`, `N=N`. Проверки: EditMode 60/60 (`20261225-213004`, +1 тест ряда/спецправил), PlayMode 21/21 (`20261225-213323`), 0 failed/skipped; hover 1/10/24: 6.64/106.69/175.20 мс (1/8/12 новых; N=10 fallback 3/ordinary 4, N=24 fallback 3/ordinary 18), cache 0; `test-tiers` full 972/404, quick 972/226, long 0/178. Click-row/ordinary-функции удалены из кода и тестов.

- **N=1/10/24** (`Measure_HoverGhosts`, внутренний низкий забор, юниты рядом с кликом): `results=1/10/24`, `hasSlot=1/10/24`, `activeGhosts=1/10/24`; N=1 — слот; N=10 — 3 слота + 3 cover-fallback + 4 ordinary; N=24 — 3 слота + 3 cover-fallback + 18 ordinary; попарная дистанция ≥0.79; `Hover_FarUnit_GetsOrdinaryGhost_NotCoverSlot` — далёкий юнит ordinary; `Hover_InteriorCover_GroupOverflow_UsesOneCoverFallbackRow` — один ряд за укрытием (fallback 3, ordinary 4).
- `[CoverHoverPerf]` (`20261225-213323`): N=1 — 6.64 мс / +151 552 Б (1 новый визуал); N=10 — 106.69 мс / +1 302 528 Б (8 новых); N=24 — 175.20 мс / +1 970 176 Б (12 новых; fallback 3, ordinary 18); cacheRepeat 0. `D-19` открыт (рост против click-row из-за большей ordinary-сетки вокруг курсора).
- EditMode/PlayMode: см. проверки ниже; `check-docs.ps1`/`perf-audit.ps1 -Check` — OK.

## Проверки

- EditMode targeted `Tools/gate.ps1 -Filter "CoverSlotResolverTests;CoverSlotRegistryAndAssignmentTests;CoverCalibrationEditModeTests;CoverTestArenaSceneTests;TacticalWorldCoverSlotsTests;UnitAnimControllerCoverHideTests;ArenaCoverSpecTests" -EditModeOnly` → `TestResults/gate/20261225-213004`: **60/60 passed**, 0 failed/skipped.
- PlayMode targeted `CoverPoseMeasurementPlayModeTests;CoverDemoPlayModeTests;CoverTestArenaPlayModeTests;RunSprintLayerProbePlayModeTests` → `TestResults/gate/20261225-213323`: **21/21 passed** (18 cover Long + 3 RunSprint), 0 failed/skipped.
- `Tools/test-tiers.json`: full EditMode 972 / PlayMode 404, quick 972 / 226, long 0 / 178 (с учётом правок пакетов коллайдеров/aim/occupancy).

## Ограничения / не проверено

- Ручная визуальная приёмка владельцем после правок (раскладка слотов, выбор стороны/укрытия под курсором, fallback-ряды, обычные точки, path-отказ у длинной стены) — не выполнялась.
- `D-18` (`Crouch_Hide` <0.73 м) и `D-19` (холодное создание + path/ordinary-цена) открыты; полный/quick gate не запускались (pre-existing +2 `testcasecount` остаётся).
- На границе арены локальные fallback-ряды с внешней стороны невалидны → обычные точки; это ожидаемо по vision, но для юнитов, зажатых у периметра, выглядит как «россыпь» вокруг курсора, а не ряд за укрытием.
- Fallback-ряды и обычные точки валидируются по NavMesh/clearance, но не проверяются на перекрытие чужих дверных проёмов/коридоров (кандидат в этап 3/4).
- Реальные машины/движущиеся окклюдеры, `D-14`, `Q-05`, этап 4 (ПКМ/drag/очередь) не затрагивались.
