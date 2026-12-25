# CoverSlots — калибровка этапа 2 (P0+P1): bake, высоты, двери/окна, узкие грани, дедуп

**Дата:** 2026-12-25
**Ветка / HEAD:** `main` / `c9b18419` (калибровка + пост-ревью pass 1/2)
**Основание:** замечания владельца по демо этапа 2 («очень сыро»): низкие укрытия пустые, кластеры/дубли у машин, дверей, окон, углов, колонн; ложные `Opening`; mid-height как `OverTop`; side-peek без наклона; hover цепляет соседнее укрытие.
**Связанные документы:** `_Docs/reports/CoverSlots-Stage2-Report.md`; `_Docs/reviews/CoverSlots-Stage2-review.md`; план `_Docs/plans/NarrowPlaces_Cover_Plan_2026-12-23.md`; контракт `CoverSlot_Orders_Contract_2026-12-24.md`; инструкция `Level_Assembly_Guide.md` §9.1; `OPEN_ITEMS.md` (`D-18`/`D-19`), `PERF_LOG.md`, `PERFORMANCE_AUDIT.md`.

## Что было не так (аудит до правок, разбор 426 зон bake)

- **LowFence (19 шт.) — 0 зон/слотов:** `PhysicsCoverGeometrySource.c_MinFaceHeight=0.8` резал грани 0.75 м; как Obstacle 3×0.25 не проходил `MaxSmallObstacleMeters=2.5`. `Low_W_S_1 (-26,-12)`, `Low_Plaza_SW (-33.5,-30.4)` — рядом ни одной зоны.
- **LowCrate (7 шт., 1.0×0.75×1.0):** Obstacle-зона была, но грань 1.0 м не проходила `TryBuildInterval` (нужно ≥1.1) → 0 слотов.
- **Partial (3 шт.):** низкий барьер 0.75 не пекся, оставался простенок 0.6×0.4×2.5 → 0 слотов.
- **Vehicle (4 шт.):** hull-зоны имели `ProtectionHeight=1.05` (размер бокса, а не верх 1.35) → `OverTop` поверх кузова; cabin (низ 1.3, верх 2.05) пеклась как Obstacle h=0.75 → `CrouchOver` в 0.10–0.15 м от hull-слотов.
- **Окна:** `Window`-слот + `CrouchOver` подоконника-Obstacle в 0.2 м + Edge-косяки.
- **Двери/проёмы:** 16 `Opening` при 13 дверях: ложные/сдвинутые `Z325 (-10.72,-4.3) w=2.6`, `Z332 (10.97,4.2) w=2.8`, `Z329 (1.7,25.08) w=2.2`; 5 дверей расширены до 1.75/2.3; 48 Edge-косяков; вокруг двери 4–6 слотов в пятне ~1 м.
- **Колонны (1×1×2.5):** 4 Wall-зоны w=1.0 → 8 side-peek слотов.
- **Углы:** anchor = вершина + facing·0.8 (0.35+0.45), side-peek сдвигом 0.3 без наклона.
- **CrouchOver (24 слота):** 16 слотов подоконников + 8 слотов кабин машин; на низких заборах/ящиках — ноль.
- **Hover:** радиус 3 м по всем зонам без приоритета укрытия под курсором → при курсоре на пустом низком заборе призрак прыгал на соседнее укрытие; side-peek не читался (юнит просто сдвигался на 0.3 м без наклона).

## Что исправлено (P0+P1)

**Bake (`PhysicsCoverGeometrySource`, `ProtectionZoneObstacle`, `TacticalWorldBaker`):**
- `c_MinFaceHeight` 0.8 → **0.70** (грани 0.75 м пекутся; колёса 0.6 м и lintel 0.2 м — нет).
- Высота защиты = **верх грани над землёй** (AABB-проекция наклонённой/утопленной грани `worldOrigin.y + 0.5·(|tangentVec.y|+|upVec.y|)`, для mesh — `maxY`; для Obstacle — мировой верх бокса `center.y + Σ|axisVec.y|`): hull машины 1.05 → **1.35**, cabin 2.05 → tall (но см. ниже), подоконник 0.75. Утопленные объекты с верхом <0.70 пропускаются, а не считаются высокими.
- **Пропуск приподнятых коллайдеров** (`bounds.min.y > 0.40`): cabin машины (низ 1.3) не даёт ни Obstacle, ни Wall-зон; колёса/линтели отсекаются высотой.
- `ProtectionZoneObstacle`: приподнятые силуэты (низ >0.40) отклоняются; `Extents.y` = верх над землёй (без `Max(height, top)`).
- **Калибровка проёмов по эталону арены** (существующие `ArenaCoverPiece` `Kind.WallDoor`/`WallWindow` в `TacticalWorldBaker.CalibrateArenaOpenings`): маркеры фильтруются по сцене `TacticalWorld` и `worldBounds`; неизвестный родитель `Wall_Z_*`/`Wall_X_*` — пропуск с предупреждением; удаляются старые `Opening`/`Window`/`Edge`-зоны и только Obstacle-подоконник у окна (центр ≤0.15 м, высота ≤0.9 м, ширина ±0.3 м — соседние ящики сохраняются); создаются ровно **13 `Opening` (11×1.6 + 2×2.4)** и **8 `Window`** по фактическим центрам/ширинам/ориентации стены (родитель `Wall_Z_*` → axis X/normal +Z; `Wall_X_*` → axis Z/normal +X), protection-профиль сэмплится окклюзией (`CoverClassifier.SampleProtection`, не жёсткие единицы), `NavMeshValid` — хотя бы одна сторона, RegionId; ID пере-назначаются после сортировки.

**Резолвер (`CoverSlotResolver`, `CoverSlotSpec`, `CoverSlotService`):**
- **Полосы высот:** ≤0.755 — `CrouchOver`; 0.755…1.313 (`StandingAimFireCoverMaxHeight`) — `DirectStanding`; 1.313…1.771 — `OverTop`; >1.771 — tall (только боковой пик). Hull 1.35 → `OverTop`, 1.0 → `DirectStanding` (не `OverTop`).
- **Узкие грани:** если `TryBuildInterval` не помещается, но ширина ≥ `SlotWidth` (0.65) — один слот по центру: ящики 1.0 → по 1 слоту на грань (4 на ящик); 3-м барьер по-прежнему 2 слота.
- **Tall (Wall и Obstacle):** ширина ≥2.0 — 2 торцевых слота (anchor 0.15 от торца, peek 0.45 за торец, доворот 25°); 0.9…2.0 — **1 слот по центру грани** (колонна/ящик: 4 вместо 8; `SideRight` с доворотом); <0.9 — пропуск (простенок Partial).
- **Углы:** anchor = вершина + facing·`clamp(rMin+0.15)` (≈0.5 м вместо 0.8); side-peek = поворот в секторе на ±min(25°, halfAngle) с направлением от вершины (правая сторона при равенстве).
- **`Opening`:** 1 слот по центру проёма + `Standoff` (0.45) с выбранной валидной стороны, `DirectStanding`, направление сквозь проём; требует `CanPeek`. `Window` — 1 слот по центру. `Edge`-слоты для новой арены отсутствуют (Edge-зоны удалены калибровкой).
- **Fallback (этап 2, не менялся в `167a78cd`):** радиус ≤10 м, кэш `m_FallbackResolvedFor` (не перерезолвит при неполном наборе).
- **Hover-выбор (`CoverSlotService.QuerySlotsNear`):** слоты «первичной» зоны (в пределах `best + 0.9 м`) сортируются первыми, затем по расстоянию к курсору и `SlotId`; **дедупликация** слотов ближе `0.55 м` с приоритетом `Window > Corner > Side > CrouchOver/OverTop > DirectStanding`; при замене удаляются все конфликтующие kept-слоты (цепочечных дублей не остаётся); дальность 3 м сохранена. `CoverAssignmentService.BuildPreview` берёт **первый свободный слот в порядке кандидатов** (primary-зона → дистанция → `SlotId`) и зону fallback — из первого кандидата (не по расстоянию endpoint к другому укрытию).
- **Призрак (`UnitCoverGhostVisual`):** для `SideLeft/SideRight` после позы Animator — наклон корпуса (`Spine_01` 40% / `Spine_02` 60%, 22° вокруг forward, как в `UnitSpineLean`), направление `PeekState` уже довёрнуто на 25° (для углов — на угол сектора).

## Результат после пересборки арены

- **Bake:** 399 зон: `Wall 310` (h=0.75: 38, h=1.35: 16, h=1.75: 34, h=2.5: 218, h=3: 4), `Opening 13` (точно 11×1.6 + 2×2.4, координаты по эталону), `Window 8`, `Corner 54`, `Obstacle 14` (7 низких ящиков + 7 высоких), `Edge 0`. Ложные проёмы, подоконники-Obstacle, кабины/колёса машин удалены.
- **Слоты арены:** **470**: `CrouchOver 101` (38 стен h=0.75 ×2 слота = 76 + 7 низких ящиков ×4 = 28 → 104 сырых, 101 после валидатора), `OverTop 136`, `SideLeft 87`, `SideRight 125`, `Window 8`, `DirectStanding 13`.
- **Замер hover** (`CoverDemoPlayModeTests`, `20261225-121625`, mouse уведён от укрытия): N=1 — 8.95 мс / +159 744 Б (1 новый визуал); N=10 — 80.21 мс / +1 269 760 Б (8 новых); N=24 — 89.33 мс / +1 437 696 Б (9 новых; hasSlot 20, fallback 16, activeGhosts 20); повтор из кэша — 0 Б; idle — 0 Б. По-прежнему ~6–9 мс/~150 КБ на новую сигнатуру (`D-19`); предыдущий замер `110349`: 6.08/48.55/53.92 мс (1/8/8).
- **`Crouch_Hide`** не менялся: ствол 0.204 / прицел 0.523 / верх 0.926 м (`D-18` открыт; низкие слоты показываются с текущим клипом).

## Пост-ревью исправления (2026-12-25)

По ревью `_Docs/reviews/CoverSlots-Calibration-review.md` (`NEEDS_WORK`, 2 major + 5 minor):

- **Major №1 (primary-приоритет не доходил до назначения):** `CoverAssignmentService.BuildPreview` теперь выбирает **первый свободный кандидат в порядке списка** (`FindFirstFreeCandidate`) и зону local fallback — по первому кандидату (`FindFirstCandidateIndex`), а не по минимальной дистанции до endpoint; порядок задаёт `CoverSlotService` (primary-зона `best+0.9` → дистанция → `SlotId`). Добавлены EditMode-тесты: порядок кандидатов важнее близости, fallback первичной зоны, primary-сортировка `QuerySlotsNear`, цепочный дедуп.
- **Major №2 (tall-Obstacle):** `ResolveTallObstacleFace` применяет общее правило 0.9–2.0/≥2.0/<0.9: колонна/ящик 1.0×2.5 м — 1 центр-слот на грань (4 вместо 8); тест `TallObstacle_OneMeterColumn_GivesFourCenteredSidePeekSlots`.
- **Minor №3 (профиль проёмов):** `CreateMarkerZone` сэмплит `Protection` через `CoverClassifier.SampleProtection` (окклюзия, не жёсткие 1f), `RearProtection`/`SideProtection` — также окклюзией (hip ± tangent/normal 0.85 м, паритет с `FillProtection`); `NavMeshValid` — OR обеих сторон; тест сцены проверяет, что ни один Opening/Window не заявляет полную защиту.
- **Minor №4 (`CalibrateArenaOpenings`):** фильтр по сцене `TacticalWorld` и `worldBounds`, пропуск маркеров с неизвестным родителем (warning), удаление только подоконника у окна (центр ≤0.15 м, высота ≤0.9 м, ширина ±0.3 м), идемпотентность; EditMode-тест `CoverCalibrationEditModeTests` (фильтр сцены через preview-scene, bounds, сохранение соседнего ящика, ориентация, профиль, повторный вызов) + проверки сцены (399/310/13/11+2/8/54/14/0).
- **Minor №5 (высота при наклоне/утоплении):** `PhysicsCoverGeometrySource` считает верх грани как AABB-проекцию (`worldOrigin.y + 0.5·(|tangentVec.y|+|upVec.y|)`), фильтрует по вертикальному выступу и верху ≥0.70, пишет в `Height` верх над землёй; `ProtectionZoneObstacle` считает мировой верх/низ бокса по сумме `|axisVec.y|`; тесты `PhysicsCoverGeometrySource_BoxFaces_UseVerticalFaceTopAboveGround`, `ProtectionZoneObstacle_TiltedAndSunkBoxes_UseWorldTopAndBottom`.
- **Minor №6 (дедуп после замены):** `SortAndFilterCandidates` удаляет все конфликтующие kept-слоты при замене более приоритетным (цепочек <0.55 м не остаётся); тест `QuerySlotsNear_DeduplicatesChain_ByPriorityWithoutLeftoverDuplicate`.
- **Minor №7 (доки):** `§9`/§9.1, план, контракт, этот отчёт и `PERF_LOG` приведены к фактическому контракту (без fallback-кэша в списке правок `167a78cd`, без вопроса в разбивке `CrouchOver`, исправлена опечатка `60%`, машины — по высоте верха).
- **Тесты (после правок):** EditMode targeted `20261225-121540`: **55/55 passed** (resolver 18, registry/assignment 16, calibration 3, мир 4, hide 2, ArenaCoverSpec 11, сцена 1), 0 failed/skipped; PlayMode targeted `20261225-121625`: **19/19 passed** (16 cover Long + 3 RunSprint), 0 failed/skipped; сцена пересобрана: `baked zones=399 navMeshMs=26 zoneBakeMs=764`, слоты 470 без изменений.
- **Повторное ревью (pass 2):** `PASS_WITH_MINOR` (блокеров/major нет; 8 minor). Закрыты: rear/side-сэмплинг профиля, различающий тест primary-зоны (secondary слот 1.2 м ближе дальнего primary 1.40 м), тест фильтра сцены (preview-scene), комментарий/контракт приоритета, числа `PERF_LOG`/`OPEN_ITEMS`/контракта; остаётся известное pre-existing расхождение `testcasecount=967` против expected 965 (quick/full не запускались).

## Проверки

- EditMode targeted `Tools/gate.ps1 -Filter "CoverSlotResolverTests;CoverSlotRegistryAndAssignmentTests;CoverCalibrationEditModeTests;CoverTestArenaSceneTests;TacticalWorldCoverSlotsTests;UnitAnimControllerCoverHideTests;ArenaCoverSpecTests" -EditModeOnly` → `TestResults/gate/20261225-121540`: **55/55 passed**, 0 failed/skipped.
- PlayMode targeted `CoverPoseMeasurementPlayModeTests;CoverDemoPlayModeTests;CoverTestArenaPlayModeTests;RunSprintLayerProbePlayModeTests` → `TestResults/gate/20261225-121625`: **19/19 passed** (16 cover Long + 3 RunSprint), 0 failed/skipped.
- Пересборка арены: `[CoverTestArena] baked zones=399 navMeshMs=26 zoneBakeMs=764 navReachable=True`.
- `Tools/test-tiers.json`: full EditMode 965 / PlayMode 399, quick 965 / 223, long 0 / 176 (EditMode +8 тестов после калибровки/ревью; pre-existing +2 к testcasecount не разрешены без quick/full).
- `Tools/check-docs.ps1` и `Tools/perf-audit.ps1 -Check` — после правок доков; pass 2 ревью — `PASS_WITH_MINOR`, pass 3 — после коммита minor-правок.

## Ограничения / не проверено

- Ручная визуальная приёмка демо владельцем после калибровки — не выполнялась (нужно снова открыть `CoverTestArena`, посмотреть низкие заборы/ящики, машины, двери/окна, углы/колонны, наклон side-peek).
- `D-18` (низкий `Crouch_Hide`) и `D-19` (холодные 20–24 призрака ~54–89 мс) остаются открытыми.
- N=24 на одном низком укрытии: 20 из 24 получили слот/fallback в радиусе 10 м (4 — без локального места; при отсутствии локального места по контракту — обычная точка, в демо призрак не создаётся); увеличение локальной ёмкости/второй ряд fallback — этап 3/4.
- Калибровка дверей/окон для арены опирается на эталонные `ArenaCoverPiece`; генератор проёмов для произвольных уровней (ложные Opening) не переписывался — этап 3.
- Силуэты машин: теперь только hull-зоны (h=1.35) без cabin/колёс; полноценная модель машины-укрытия по `Q-03` (реальные `VehicleController`, переходы остановка/движение, `GeometryVersion`) — этап 3.
