# Ревью пакета: MissionPrep U — доступное снаряжение (цельные списки + п.1 + п.2)

**Ревьюер:** независимый субагент `reviewer` (read-only, чистый контекст).
**Контракт/план:** `_Docs/plans/archive/MissionPrep_AvailableEquipment_FullList_Plan_2026-12-17.md`; отчёт — `_Docs/reports/MissionPrepFullList-Report.md`.
**Проверенный diff:** удаление `MissionPrepAvailableEquipmentPager`; `MissionPrepLoadoutCoordinator.cs`, `MissionPrepAvailableEquipmentCategoryFilter.cs`, `MissionPrepAvailableEquipmentFilterCategory.cs`, `InventoryPanelView.cs`, `InventorySlotView.cs`, `InventoryPanelSectionHeader.cs`, `InventoryScrollViewportCuller.cs`, `InventoryScrollCullMath.cs`; тесты `MissionPrepSquadBoardPlayModeTests.cs`, `MissionPrepAvailableEquipmentPerformanceTests.cs`, `InventoryScrollCullMathTests.cs`.

## Первый проход — вердикт `NEEDS_WORK`

### major

1. **Порядок слотов после возврата из пула не гарантирован — ломается сортировка/порядок категорий при росте списка (`filter off`, повторное открытие после фильтра).**
   - `Assets/_Scripts/Inventory/InventoryPanelView.cs` (ветка `TakeFromPool` в `RepaintFromSlotList` и `RefreshSlotsFromHierarchy`).
   - `TakeFromPool()` возвращает неактивный слот, оставшийся ребёнком `Content`; `SetParent(m_SlotsContainer, false)` в того же родителя не переносит его в конец, и слот реактивируется на старом sibling-индексе (пул наполняется в обратном порядке). `RefreshSlotsFromHierarchy()` строит `m_Slots` по иерархии, поэтому порядок данных (`m_SpawnedSlots`) и отображаемый порядок расходятся; заголовки групп встают не к своим группам. Прежний `SpawnNewSlotFromPrefab` вызывал `SetAsLastSibling()`, новый путь этот инвариант потерял. Тест проверял только `Count`/`Contains`.
   - **Исправлено:** в `RepaintFromSlotList` для каждого активного слота в порядке данных вызывается `cell.transform.SetAsLastSibling()` до `RefreshSlotsFromHierarchy()`; добавлена проверка точного порядка определений в `AvailableList_FilterSwitch_ReusesPooledSlots` и точного списка/порядка активных `AvailGroup_*` в `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager` (`AssertAvailableGroupHeaderOrder`). Красный `TestResults/gate/20261218-210633` (mutation без `SetAsLastSibling`, 0/1) → зелёный `20261218-210718` (5/5).

2. **`SetViewportCullingEnabled(false)` фактически не выключает culling.**
   - `Assets/_Scripts/Inventory/InventoryPanelView.cs`, `Assets/_Scripts/Inventory/InventoryScrollViewportCuller.cs`.
   - Панель вызывала только `ResetCulling()`, сам компонент оставался подписанным на `ScrollRect.onValueChanged` и рефрешил cull при последующем скролле/`OnEnable`.
   - **Исправлено:** в `InventoryScrollViewportCuller` добавлен флаг `m_CullingEnabled` и метод `SetCullingEnabled(bool)`: при `false` подписка снимается, cull сбрасывается, `RefreshNow`/`OnEnable` не работают; `InventoryPanelView.SetViewportCullingEnabled(false/true)` делегирует в него. В `AvailableList_ViewportCulling...` добавлена проверка: после `false` скролл не выставляет cull, после `true` cull снова применяется к текущей позиции.

### minor

3. **Мёртвый код добавления в `m_SpawnedSlots`** (`InventoryPanelView.cs`, `if (writeIndex >= m_SpawnedSlots.Count) m_SpawnedSlots.Add(cell);`). **Исправлено:** строка удалена.
4. **Перф-тест не является guard’ом по времени/аллокациям.** **Исправлено:** в `RunRepaintMeasurements` добавлены assert’ы `median ≤ 16 ms`, `p95 ≤ 33 ms`, alloc/repaint `< 128 КБ`; в `MeasureScrollUpdates` — `p95 ≤ 0.5 ms`.
5. **AC-2/отчёт переоценивали проверку заголовков групп.** **Исправлено:** добавлена точная проверка списка/порядка активных `AvailGroup_*` относительно классификатора в `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager` (до фильтра, после Weapons, после снятия фильтра) и проверка порядка определений после `Mods → off`.
6. **Документы/ссылки:** на момент первого прохода отсутствовал файл ревью, `CURRENT_STATE` не был обновлён под пакет, `check-docs` падал на ссылках на ревью; первая строка `PERF_LOG` объединяла несколько изменений. **Исправлено:** создан этот файл ревью, обновлены `CURRENT_STATE`/журналы/отчёт/план, в `PERF_LOG` добавлена пометка о сводном замере и промежуточной атрибуции, `Tools/check-docs.ps1` прогнан (см. `_Docs/CURRENT_STATE.md`).
7. **nit:** шумность `GC.GetTotalMemory(false)` и отсутствие baseline HEAD с пейджером — не дефект, ограничения явно зафиксированы в отчёте и `PERF_LOG`.

## Проверено (первый проход, с доказательствами)

- Контракт/AC-1/AC-2: файла/`.meta`/класса pager и API страниц больше нет в `Assets/`, ссылок в сценах нет, GUID удалённого `.meta` не встречается; `RepaintAvailableEquipmentPanel()` без параметров, полный список передаётся в `RepaintFromSlotList`; категории/сортировка/заголовки сохранены.
- Diff тестов: изменён 1 существующий PlayMode-тест (проверки pager заменены на отсутствие, `offsetMin.y == 0`, полный/отфильтрованный размер; проверки кнопок/цветов сохранены, ослаблений нет), добавлено 4 PlayMode-теста + 16 EditMode TestCase; удалённых/`[Ignore]`/skipped нет.
- Gate: `TestResults/gate/20261218-010404/summary.json` — EditMode 836/836, PlayMode 334/334, skipped 0, `testsDecreased=false`, `success=true`; XML подтверждает Passed наших тестов; красные `20261217-231021` и mutation `20261217-234219`.
- Модель обновления/покой: `InventoryScrollViewportCuller` без `Update`/`LateUpdate`; обновление по событиям; idle 60 кадров `refreshes=0`, 50 `RefreshNow` heapDelta=0 B.
- Перф-бриф/числа: baseline-naive `20261217-231249` и промежуточные `231518/231850/232053/232228` совпадают с отчётом/`PERF_LOG`; бюджет достигнут, запрещённых обходов не найдено; ограничения (baseline HEAD с пейджером, шумный `GC.GetTotalMemory`) заявлены честно.
- Код п.1/п.2: кэш каталога инвалидируется в `Configure`/по языку/`InvalidateAvailableEquipmentCache`; shared-данные не мутируются UI (`CloneSlot` в drag/equip); `CanvasRenderer.cull` не меняет иерархию/layout/индексы; `ResetCulling`/`ResetVisualDataForPool` сбрасывают cull; пустые/короткие списки и reopen обрабатываются.

## Повторный проход — вердикт `PASS`

Проверены фактически внесённые исправления (diff против HEAD `47ad3e38`) и артефакты `TestResults/gate/20261218-210812`, `20261218-210633`, `20261218-210718`.

- **major 1 (порядок pooled-слотов)** — закрыт: `Assets/_Scripts/Inventory/InventoryPanelView.cs` (`SetAsLastSibling()` в порядке данных до `RefreshSlotsFromHierarchy`), порядок данных и заголовков проверен в `MissionPrepAvailableEquipmentPerformanceTests` (`AssertSlotDefinitionOrder` до/после `Mods → off`) и `MissionPrepSquadBoardPlayModeTests` (`AssertAvailableGroupHeaderOrder` на полном списке, Weapons и после снятия фильтра). Красный `TestResults/gate/20261218-210633` (1 failed, `slot order mismatch at 39`) → зелёный `20261218-210718` (5/5).
- **major 2 (отключение culling)** — закрыт: `m_CullingEnabled`/`SetCullingEnabled` в `InventoryScrollViewportCuller`, guards в `RefreshNow`/`OnEnable`, снятие подписки и сброс, делегирование из `InventoryPanelView.SetViewportCullingEnabled`; тест disable/enable в `AvailableList_ViewportCulling...` (после `false` скролл не cull-ит, после `true` cull применяется).
- **minor 3** — закрыт: мёртвая ветка добавления в `m_SpawnedSlots` удалена.
- **minor 4** — закрыты: guard-ассерты median ≤16 ms, p95 ≤33 ms, alloc <128 КБ, scroll p95 ≤0.5 ms (соответствуют бюджету плана §4).
- **minor 5** — закрыт: точный список/порядок активных `AvailGroup_*` и порядок определений.
- **minor 6** — закрыт: файл ревью создан, `PERF_LOG` (пометка о сводном замере и промежуточной атрибуции, финальный замер), `DECISIONS` `ADR-0010`, `SESSION_LOG`, `TROUBLESHOOTING`, `OPEN_ITEMS` `D-09`, план §7 и отчёт обновлены; `_Docs/CURRENT_STATE.md` обновлён под пакет (HEAD `47ad3e38`, gate `20261218-210812`, `ADR-0010`, `D-09`); `Tools/check-docs.ps1` — OK (73 файла, 563 ссылки). Нумерация ADR/D обновлена при merge с `origin/main` (удалённые ветки уже заняли ADR-0007..0009 и D-05..D-08).
- **nit** — ограничения (шумный `GC.GetTotalMemory(false)`, отсутствие baseline HEAD с пейджером) остаются явно зафиксированными в отчёте и `PERF_LOG`.

**Проверено повторно:** gate `TestResults/gate/20261218-210812/summary.json` — EditMode 836/836, PlayMode 335/335, skipped 0, `testsDecreased=false`, `success=true`, `changedTestFiles` — ровно 5 файлов тестов пакета, наши тесты Passed (включая `InventoryScrollCullMathTests` 16/16); `[AvailableEquipPerf]` совпадает с отчётом/`PERF_LOG`/планом; diff тестов без удалений/`[Ignore]`/ослаблений; новых регрессий/скрытых упрощений нет (в culler/панели нет `Update`/`LateUpdate`, culling только по событиям; `cull` меняется только в culler/`ResetVisualDataForPool`; кэш каталога инвалидируется в `Configure`/по языку; пустой список и reopen обрабатываются; порядок сохраняется при росте/сокращении пула).

## Human-only / не проверено

- Ручная визуальная приёмка в `BaseCamp`/`SampleScene` (вид полного скролла, отсутствие нижней панели, culling при скролле/перетаскивании, reopen) — за владельцем.
- Поведение `Transform.SetParent` в того же родителя на `6000.5.7f1` проверено PlayMode-тестом порядка (`20261218-210633` red → `20261218-210718` green), не вручную в редакторе.
