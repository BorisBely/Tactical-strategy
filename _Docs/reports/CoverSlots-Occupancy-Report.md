# CoverSlots — занятие укрытий: одно укрытие, раскладка слотов, fallback-ряды и path-бюджет

**Дата:** 2026-12-25
**Ветка / HEAD:** `main` / `d0cd7c78` + пакет occupancy (этот коммит)
**Основание:** замечания владельца по демо этапа 2: призраки показываются, но «где и сколько» плохо — слоты смешиваются между соседними зонами, 3-м забор давал 2 слота в центре, fallback уходил кольцами до 10 м, 24 выделенных давали 20 призраков, путь юнита до укрытия не проверялся (юнит мог бежать вокруг длинной стены за укрытием).
**Vision/параметры:** `_Docs/design/CoverSlot_Occupancy_Vision_2026-12-25.md`; контракт `CoverSlot_Orders_Contract_2026-12-24.md`; §9.1 `Level_Assembly_Guide.md`.

## Что изменено

- **Раскладка слотов (`CoverSlotResolver`, `CoverSlotSpec`):** центр-отступ от торца `EndCenterMargin=0.45 м`, шаг 0.70 м; `span = L − 0.90`, `count = max(1, floor(span/0.70)+1)`, равномерно по `span`. 3-м забор → **4 слота** (±1.05/±0.35), 6-м стена → **8**, 5-м борт машины → **6**, 1-м ящик → 1 на грань. `Opening`/`Window` резолвятся по одному центру-слоту на каждой стороне (2 слота в зоне; сторона выбирается запросом).
- **Одно целевое укрытие и активная сторона (`CoverSlotService.TrySelectTargetZone/QueryTargetSlots`):** выбор одной зоны по пятну/грани в радиусе 3 м (с учётом подсказки луча курсора/камеры), активная сторона — Wall по `SurfaceNormal` наружу, Obstacle/машина — грань к курсору/камере, Opening/Window — сторона курсора, Corner — `CornerFacing`. Возвращаются только слоты активной стороны, отсортированные по дистанции к курсору; соседние зоны, противоположная сторона и кросс-зонный дедуп убраны. `QuerySlotsNear` теперь использует этот путь.
- **Fallback-ряды (`CoverSlotResolver.ResolveFallbackSide`, `CoverSlotService.GetFallbackSlots`):** вместо колец от первого слота на 10 м — до 3 рядов на той же активной стороне: глубина `Standoff + r×0.70` (1.15/1.85/2.55 м), ширина `span0 + r×0.70` (для 3-м забора 5+6+7 позиций), проверка валидатором и непересечения с существующими позициями; кэш по зоне+стороне.
- **Path-бюджет (`CoverPathProbe.cs`: `ICoverPathProbe`, `LinearCoverPathProbe`, `NavMeshCoverPathProbe`; `CoverAssignmentService`):** полный NavMesh path; слот/fallback допускается при `P ≤ max(D×1.5+2.0 м, 5.0 м)` и `P ≤ P_click+4.0 м`; длина кэшируется по `(UnitId, SlotId, GeometryVersion, StartX/Z)` и сбрасывается при смене цели/стороны/геометрии; `NavMesh.Raycast` как дешёвая проверка прямой, `CalculatePath` только при блокировке. `CoverAssignmentRequest.StartPoint` — позиция юнита; demo передаёт её. `TacticalWorld` создаёт `NavMeshCoverPathProbe`.
- **Все N выделенных = N призраков (`CoverAssignmentService`, `CoverDemoController`):** при исчерпании слотов/локальных fallback-рядов остальные получают **обычную точку** (сетка 0.70 м вокруг курсора, NavMesh/clearance, без пересечения с уже занятыми), `CoverAssignmentResult.IsOrdinaryPoint`; демо показывает призрака и для обычной точки (подпись «точка»), `CommitPreview` пропускает fallback/обычные точки. При отсутствии цели/кандидатов `HasSlot=false`.
- **Курсор (`CoverDemoController`):** луч сначала проверяет укрытия (`RaycastNonAlloc` по маске cover-слоёв, без аллокаций; пропускает transparent/юнитов/технику), затем землю; подсказка точки/нормали передаётся в выбор цели; вид камеры — для активной стороны. `EvaluateHover` сохранён для тестов (без подсказки).

## Результат на арене (`CoverTestArena`)

- Слоты: **626** (`CrouchOver 164`, `OverTop 208`, `SideLeft 87`, `SideRight 125`, `Window 16`, `DirectStanding 26`) вместо 470; зоны не менялись (399).
- `N=1/10/24` (таргет — низкий забор у границы, `FindStableSlot`): `results=1/10/24`, `hasSlot=1/10/24`, `activeGhosts=1/10/24`; 4 слота + остальные обычные точки (локальные fallback-ряды у границы за решёткой невалидны — сработал path/validator-каскад). Для внутреннего укрытия `Hover_InteriorCover_GroupOverflow_UsesLocalFallbackRows` подтверждает 4 слота + 6 локальных fallback без обычных точек.
- `[CoverHoverPerf]` (`20261225-163903`, mouse уведён от укрытия): N=1 — 8.07 мс / +155 648 Б (1 новый визуал); N=10 — 64.01 мс / +1 105 920 Б (7 новых); N=24 — 130.88 мс / +2 060 288 Б (13 новых; hasSlot 24, activeGhosts 24); cacheRepeatHeapDelta 0. Рост cold-времени/heap против прежнего (89 мс/1.4 МБ): path-проверки и обычные точки (валидатор NavMesh/капсулы); `D-19` открыт.
- EditMode/PlayMode: см. проверки ниже; `check-docs.ps1`/`perf-audit.ps1 -Check` — OK.

## Проверки

- EditMode targeted `Tools/gate.ps1 -Filter "CoverSlotResolverTests;CoverSlotRegistryAndAssignmentTests;CoverCalibrationEditModeTests;CoverTestArenaSceneTests;TacticalWorldCoverSlotsTests;UnitAnimControllerCoverHideTests;ArenaCoverSpecTests" -EditModeOnly` → `TestResults/gate/20261225-163748`: **59/59 passed** (резолвер 19, реестр/назначения 19, калибровка 3, мир 4, hide 2, ArenaCoverSpec 11, сцена 1), 0 failed/skipped.
- PlayMode targeted `CoverPoseMeasurementPlayModeTests;CoverDemoPlayModeTests;CoverTestArenaPlayModeTests;RunSprintLayerProbePlayModeTests` → `TestResults/gate/20261225-163903`: **20/20 passed** (17 cover Long + 3 RunSprint), 0 failed/skipped.
- `Tools/test-tiers.json`: full EditMode 971 / PlayMode 403, quick 971 / 226, long 0 / 177 (с учётом +2 EditMode/+2 PlayMode от пакета коллайдеров и +1 Long от occupancy).

## Ограничения / не проверено

- Ручная визуальная приёмка владельцем после правок (раскладка слотов, выбор стороны/укрытия под курсором, fallback-ряды, обычные точки, path-отказ у длинной стены) — не выполнялась.
- `D-18` (`Crouch_Hide` <0.73 м) и `D-19` (холодное создание + path/ordinary-цена) открыты; полный/quick gate не запускались (pre-existing +2 `testcasecount` остаётся).
- На границе арены локальные fallback-ряды с внешней стороны невалидны → обычные точки; это ожидаемо по vision, но для юнитов, зажатых у периметра, выглядит как «россыпь» вокруг курсора, а не ряд за укрытием.
- Fallback-ряды и обычные точки валидируются по NavMesh/clearance, но не проверяются на перекрытие чужих дверных проёмов/коридоров (кандидат в этап 3/4).
- Реальные машины/движущиеся окклюдеры, `D-14`, `Q-05`, этап 4 (ПКМ/drag/очередь) не затрагивались.
