# Отчёт пакета: доступное снаряжение U — цельные списки + п.1 + п.2

**Состояние:** реализован; точечные прогоны, полный `Tools/gate.ps1` (`TestResults/gate/20261218-210812/`), исправления по ревью и журналы завершены; вердикт ревью — `_Docs/reviews/MissionPrepFullList-review.md`.
**HEAD / baseline:** `47ad3e38` (пакет Run/Sprint закоммичен); baseline-naive (pager снят, оптимизации ещё не внесены) — `TestResults/gate/20261217-231249/playmode.log`; план — `_Docs/plans/archive/MissionPrep_AvailableEquipment_FullList_Plan_2026-12-17.md`.
**Основание изменения контракта:** запрос владельца (2026-12-17): убрать нижние страницы доступного снаряжения, сохранить смысловое разделение (категории/группы), показывать цельные списки; владелец подтвердил включение п.1 + п.2.
**Изменённые файлы:**
- удалено: `Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentPager.cs` (+ `.meta`);
- изменено: `Assets/_Scripts/UI/MissionPrep/MissionPrepLoadoutCoordinator.cs`, `Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentCategoryFilter.cs`, `Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentFilterCategory.cs`, `Assets/_Scripts/Inventory/InventoryPanelView.cs`, `Assets/_Scripts/Inventory/InventorySlotView.cs`, `Assets/_Scripts/Inventory/InventoryPanelSectionHeader.cs`, `Assets/_Tests/PlayMode/MissionPrepSquadBoardPlayModeTests.cs`;
- добавлено: `Assets/_Scripts/Inventory/InventoryScrollViewportCuller.cs`, `Assets/_Scripts/Inventory/InventoryScrollCullMath.cs`, `Assets/_Tests/PlayMode/MissionPrepAvailableEquipmentPerformanceTests.cs`, `Assets/_Tests/EditMode/InventoryScrollCullMathTests.cs` (+ `.meta`);
- документы: `_Docs/plans/archive/MissionPrep_AvailableEquipment_FullList_Plan_2026-12-17.md`, `_Docs/reports/MissionPrepFullList-Report.md`, `_Docs/reviews/MissionPrepFullList-review.md`, `_Docs/PERF_LOG.md`, `_Docs/DECISIONS.md` (`ADR-0010`), `_Docs/SESSION_LOG.md`, `_Docs/CURRENT_STATE.md`, `_Docs/TROUBLESHOOTING.md`, `_Docs/OPEN_ITEMS.md` (`D-09`).

## Реализованное поведение

- **Пагинация удалена:** нет `MissionPrepAvailableEquipmentPager`, нижней панели `< 1/N >`, среза по 24 слота и резерва 40px вьюпорта; удалены `AvailableEquipmentPageIndex/Count`, `ChangeAvailableEquipmentPage`, событие `AvailableEquipmentPageStateChanged`; `RepaintAvailableEquipmentPanel()` снова без параметров. Сериализованных ссылок в сценах не было.
- **Полные списки:** `RepaintAvailableEquipmentPanel` передаёт в `InventoryPanelView.RepaintFromSlotList` весь отфильтрованный список. Без фильтра отображаются все 106 предметов каталога `SampleScene`; при выборе категории — все предметы категории. Сохранены категории `Weapons/Mods/Ammo/Equipment/Extra`, сортировка по категориям/группам и заголовки `AvailGroup_*`.
- **П.1 (без лишних перестроений):**
  - `InventorySlotView.ApplyRowLayout` применяет раскладку только при первом заполнении/смене compact-состояния, без `LayoutRebuilder.ForceRebuildLayoutImmediate` на каждый `SetItem`/`Clear`;
  - `InventoryPanelView.RepaintFromSlotList` переиспользует активные pooled-слоты на месте (без `ClearAllSlots` → `Spawn` → двойного `Clear`), лишние возвращает быстрым путём без `RefreshVisuals`; порядок активных слотов явно фиксируется `SetAsLastSibling()` в порядке данных до `RefreshSlotsFromHierarchy`; `RefreshSlotsFromHierarchy` без `RemoveAll`-делегата; буфер рециклинга переиспользуется;
  - заголовки групп кэшируются по индексу enum; `InventoryPanelSectionHeader.Ensure` не переконфигурирует/не переактивирует уже активный заголовок с тем же ключом; неиспользуемые заголовки деактивируются только при смене набора групп;
  - каталог доступного снаряжения кэшируется в `m_AvailableCatalogSlotBuffer` (инвалидация в `Configure`, при смене языка и через `InvalidateAvailableEquipmentCache`); `FilterInPlace` использует закэшированный `Comparison`;
  - `RefreshAvailableEquipmentHighlights` вычисляет контекст модификации один раз, не обходит список при неактивном контексте и не перепривязывает уже привязанные pooled-слоты.
- **П.2 (viewport culling):** `InventoryScrollViewportCuller` (включается координатором для available-панели) по `ScrollRect.onValueChanged`, после repaint/scroll-restore/`ScrollToTop` и при включении выключает `CanvasRenderer.cull` у ячеек и заголовков вне вьюпорта + буфер 2 строки (`InventoryUiTheme.CellHeight * 2`), не меняя иерархию/layout/индексы. Флаг `m_CullingEnabled` живёт в самом компоненте: `SetCullingEnabled(false)` отписывает от скролла, сбрасывает cull и не рефрешит до повторного включения. В `Update`/`LateUpdate` не опрашивается. Чистая математика окна вынесена в `InventoryScrollCullMath`.
- **Поведение:** drag/drop, двойной клик, hover-превью, подсветка, фильтр, скролл, переиспользование пула и повторное открытие U сохранены.

## Модель обновления и покой

- Repaint — по событию (открытие U, смена фильтра, мутация пресета/каталога); culling — по `ScrollRect.onValueChanged`, после repaint/scroll restore и при `OnEnable` панели. `Update`/`LateUpdate` отсутствуют; при выключенном culling подписка снята.
- В покое: 60 кадров без ввода — `idle60 refreshes=0`; 50 синхронных вызовов `culler.RefreshNow()` — `heapDelta=0 B` (`TestResults/gate/20261218-210812/playmode.log`).

## Перф-полоса и перф-бриф

Полоса: `optimization` (UI в кадре + новый кэш/буфер — элементы `hot`/`budget`). Бюджет пакета (предложен в плане и принят владельцем вместе с планом): repaint полного списка median ≤ 16 ms, p95 ≤ 33 ms; scroll-update p95 ≤ 0.5 ms; idle 0 refresh/0 B; некull-элементов — видимое окно + буфер 2 строки.

- **Что измеряем:** медиана/p95 времени `RepaintAvailableEquipmentPanel` (полный список и категория), время открытия U, время scroll-update (p95), `GC.GetTotalMemory(false)` вокруг синхронных циклов repaint/`RefreshNow`, число некull-элементов и `RefreshCount` в покое. В тесте добавлены guard-ассерты: repaint median ≤ 16 ms, p95 ≤ 33 ms, alloc/repaint < 128 КБ, scroll-update p95 ≤ 0.5 ms.
- **Сценарий/данные:** `SampleScene`, 24 юнита / 3 машины, каталог `MissionPrepAvailableEquipmentCatalog` (106 предметов), Unity `6000.5.7f1`, PlayMode batchmode `-force-d3d11`, Editor, та же машина; прогрев 2 вызова, 12 замеров; замеры — `MissionPrepAvailableEquipmentPerformanceTests` (`Debug.Log [AvailableEquipPerf]`).
- **Команда:** `Tools/gate.ps1 -PlayModeOnly -Filter MissionPrepAvailableEquipmentPerformanceTests` и полный `Tools/gate.ps1`.
- **Baseline:** `TestResults/gate/20261217-231249/playmode.log` — состояние после снятия пейджера, до п.1/п.2 (тем же тестом/методом). Baseline HEAD с пейджером отдельно не снимался: пейджер рендерил только 24 слота (иной объём работы), поэтому для оптимизации использован baseline-naive полного списка; это ограничение зафиксировано.
- **Запрещённые обходы:** срез списка, возврат пагинации, уменьшение каталога, ослабление/удаление тестов, изменение порогов, кэш без инвалидации, перенос работы в другой кадр, заглушки — не использованы.
- **Критерий «готово»:** baseline/after приложены, бюджет достигнут, существующие и новые тесты зелёные, `PERF_LOG.md` заполнен, ревью проведено.

| Метрика (тот же метод) | Baseline-naive `20261217-231249` | After `20261218-210812` | Бюджет |
|---|---|---|---|
| Repaint full (106), median | 19.97 ms | 3.00 ms | ≤ 16 ms |
| Repaint full (106), p95 | 22.34 ms | 4.97 ms | ≤ 33 ms |
| Repaint filtered Mods (39), median | 10.88 ms | 1.35 ms | — |
| Repaint filtered Mods (39), p95 | 13.51 ms | 2.32 ms | — |
| Scroll update, median / p95 | — | 0.014 / 0.015 ms | p95 ≤ 0.5 ms |
| Idle 60 кадров | — | refreshes=0 | 0 refresh |
| Culler `RefreshNow` ×50, heapDelta | — | 0 B | 0 B |
| Некull-элементов вверху / середине | — | 30 / 33 из 129 (106 слотов + 23 заголовка) | окно + буфер 2 строки |
| Открытие U, мс (первое открытие, включает иную инициализацию сцены) | 812.66 ms | 709.84 ms | справочно |
| Heap-delta на repaint (10 повторов, `GC.GetTotalMemory(false)`) | 540 672 B | 9 830.4 B (full), 16 384 B (filtered) | справочно, метод шумный |

Промежуточные замеры (для атрибуции, тот же метод): `20261217-231518` (layout-кэш + in-place pool + кэш каталога + culling, до оптимизации заголовков) — full median 3.51 ms / p95 3.83 ms, alloc 124 108.8 B; `20261217-231850` (без переактивации заголовков на repaint) — 2.51 / 3.57 ms, 36 044.8 B; `20261217-232053` (`RefreshSlotsFromHierarchy` без `RemoveAll`/лишнего `GetComponent`) — 2.44 / 2.92 ms, 20 070.4 B; `20261217-232228` (кэш заголовков групп) — 2.25 / 2.60 ms, 9 420.8 B; `20261218-210718`/`210812` (после фикса порядка `SetAsLastSibling` по ревью) — 2.95–3.00 / 4.34–4.97 ms, 9 420.8–9 830.4 B. Первая строка `PERF_LOG` по MissionPrep — сводный замер п.1+п.2 (несколько изменений вместе), последующие строки дают частичную атрибуцию; это ограничение зафиксировано в журнале. Подробности — `_Docs/PERF_LOG.md`.

## Таблица AC → доказательство

| ID | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | Пагинации нет: компонент/виджет/API страниц удалены, вьюпорт без резерва | Обновлённый PlayMode-тест `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager`; grep по `Assets/` и сценам | Красный `TestResults/gate/20261217-231021` (1 failed) → зелёный `20261217-231107` (1/1) и полный gate `20261218-210812` | закрыто |
| AC-2 | Полные списки без фильтра и по категориям; порядок данных и точный порядок активных заголовков `AvailGroup_*` сохранены | PlayMode-тест сравнивает число слотов с `BuildSlotList` (106 > 24) и категории Weapons, отсутствие pager-объектов, `offsetMin.y == 0`, точный порядок определений после `Mods → off`, точный список/порядок активных заголовков (`AssertAvailableGroupHeaderOrder`); `AvailableList_FilterSwitch_ReusesPooledSlots` проверяет порядок данных | `20261217-231107`, `20261218-210718` (5/5), полный gate `20261218-210812` (EditMode 836/836, PlayMode 335/335) | закрыто |
| AC-3 | Drag/drop, double-click, hover, подсветка, фильтр, скролл, повторное открытие U и отключение culling работают | Полный gate существующих `MissionPrepSquadBoardPlayModeTests`/`BaseCampLegacyIntegrationPlayModeTests`; `AvailableList_FilterSwitch_ReusesPooledSlots`; `AvailableList_ViewportCulling...` (scroll top/middle/bottom, close/reopen, `SetViewportCullingEnabled(false)` — скролл не cull-ит, повторное включение — cull-ит) | `TestResults/gate/20261218-210812/summary.json`, `playmode.xml` (335/335 Played) | закрыто |
| AC-4 | П.1: нет per-slot `ForceRebuildLayoutImmediate` и двойного Clear; порядок pooled-слотов корректен; каталог кэшируется с инвалидацией; подсветки без лишней работы | Код + замеры baseline-naive→after (19.97→3.00 ms median) + тест переиспользования и порядка pooled-слотов при смене фильтра; red-прогон без `SetAsLastSibling` (`20261218-210633`) → green `20261218-210718` | `TestResults/gate/20261217-231249` (baseline), `20261218-210812` (`[AvailableEquipPerf]`), `20261218-210633`/`210718`, `_Docs/PERF_LOG.md` | закрыто |
| AC-5 | П.2: offscreen culled (ячейки и заголовки), обновление по скроллу/repaint/включению; idle 0 refresh/0 аллокаций; корректное отключение | PlayMode culling-тест (CanvasRenderer.cull у дальних ячеек/заголовков, обратное после скролла, повтор после reopen, disable/enable); idle-тест (60 кадров refresh=0, 50 `RefreshNow` heapDelta=0 B, assert <4096); mutation-check с отключённым `RefreshNow` | Red mutation `TestResults/gate/20261217-234219` (1 failed) → green `20261217-234445`; final `20261218-210812` | закрыто |
| AC-6 | Перф-бриф: baseline→after, бюджет достигнут (median/p95/scroll/alloc guards), запись в журнал | Замеры тем же методом, числа в таблице выше; guard-ассерты в `RunRepaintMeasurements`/`MeasureScrollUpdates` | `_Docs/PERF_LOG.md`; `_Docs/reports/MissionPrepFullList-Report.md` | закрыто |
| AC-7 | Полный gate зелёный, skipped=0, testsDecreased=false; ревью PASS после исправлений; документы и ссылки | `Tools/gate.ps1` → `TestResults/gate/20261218-210812/summary.json`; `_Docs/reviews/MissionPrepFullList-review.md` (первый проход `NEEDS_WORK` → исправления → `PASS`); `Tools/check-docs.ps1` — OK (73 файла, 563 ссылки) | `TestResults/gate/20261218-210812/summary.json`: EditMode 836/836, PlayMode 335/335, skipped 0, `testsDecreased=false`, `success=true`; `changedTestFiles` — только 5 файлов пакета | закрыто |

## Автотесты

- Новые:
  - `Assets/_Tests/PlayMode/MissionPrepAvailableEquipmentPerformanceTests.cs`: 4 теста — замеры/полный список (с guard-ассертами median≤16 ms, p95≤33 ms, alloc<128 КБ), переиспользование пула и точный порядок данных при смене фильтра, viewport culling (top/middle/bottom + reopen + disable/enable), idle/аллокации culler (scroll p95≤0.5 ms guard).
  - `Assets/_Tests/EditMode/InventoryScrollCullMathTests.cs`: 16 кейсов чистой математики окна видимости/буфера.
- Изменён: `MissionPrepSquadBoardPlayModeTests.AvailableColumn_FilterAndPagerUseSharedChrome` → `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager`: проверки пагинации заменены на отсутствие виджета/страниц, полный список, равенство числу каталога/категории и точный порядок активных заголовков групп; проверки кнопок/цветов фильтра сохранены. Изменение ожиданий существующего теста — по запросу владельца на изменение контракта (убрать страницы).
- Удалено тестов: нет.
- Diff тестов: добавлено 4 PlayMode-теста + 16 EditMode TestCase-кейсов, изменён 1 существующий PlayMode-тест; ассерты не ослаблены.
- Точечные прогоны:
  - red: `TestResults/gate/20261217-231021` (`AvailableColumn...` 0/1); red mutation culling `20261217-234219` (0/1); red order mutation (без `SetAsLastSibling`) `20261218-210633` (0/1);
  - green: `20261217-231107` (1/1), `20261217-231458`/`231518` (2/2), `20261217-233846` (5/5), `20261217-234445` (mutation-revert 1/1), `20261218-005619` (4/4), `20261218-210718` (5/5);
  - EditMode math: `20261217-233020` (16/16).
- Полный gate: `TestResults/gate/20261218-210812/summary.json` — EditMode 836 total / 836 passed / 0 failed / 0 skipped; PlayMode 335 / 335 / 0 / 0; `testsDecreased=false`; `success=true`; `changedTestFiles` vs HEAD — только 5 файлов тестов пакета (`InventoryScrollCullMathTests.cs`, `MissionPrepAvailableEquipmentPerformanceTests.cs`, `MissionPrepSquadBoardPlayModeTests.cs` + `.meta`).

## Ревью

- `_Docs/reviews/MissionPrepFullList-review.md`: первый проход — `NEEDS_WORK` (2 major: порядок pooled-слотов после возврата из пула и неполное отключение `SetViewportCullingEnabled(false)`; minor: мёртвый код, отсутствие guard-ассертов перфа, неполная проверка порядка заголовков, отсутствие файла ревью/`CURRENT_STATE`/`check-docs` на момент ревью; nit о шумности аллокаций/baseline). Все замечания исправлены: `SetAsLastSibling()` в порядке данных + red/green тест порядка, флаг `m_CullingEnabled` в `InventoryScrollViewportCuller` + тест disable/enable, удалён мёртвый код, добавлены guard-ассерты (median/p95/alloc/scroll), точная проверка порядка заголовков и данных, создан файл ревью, обновлены `CURRENT_STATE`/журналы, прогнан `Tools/check-docs.ps1`; повторный проход — `PASS`.

## Не проверено / ограничения

- Ручная визуальная приёмка в BaseCamp/SampleScene (как выглядит полный скролл, отсутствие нижних кнопок, поведение culling при перетаскивании/скролле) — human-only, за владельцем.
- Baseline HEAD с пейджером отдельно не снимался (иной объём работы — 24 слота); baseline-naive снят на состоянии после снятия пейджера тем же тестом.
- `GC.GetAllocatedBytesForCurrentThread()` в batch Mono возвращает 0; аллокационные числа получены через `GC.GetTotalMemory(false)` и являются шумной оценкой net-heap growth (в отчёте помечены как справочные); для idle-доказательства использованы счётчик `RefreshCount` и heapDelta=0 B на 50 синхронных `RefreshNow`.
- В рабочем дереве остаются посторонние модифицированные `Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorBuildSettings.asset` — не входят в пакет и не коммитятся.
- Пакет Run/Sprint уже закоммичен (`47ad3e38`); полный gate `20261218-210812` выполнялся на HEAD `47ad3e38` + текущий worktree нашего пакета, `changedTestFiles` — только файлы нашего пакета.
- После merge с `origin/main` (`D-03`/тиры, `HUD-01`, `PauseMenu`, `ADR-0010`/`D-09` при перенумерации ADR/D, merge-коммит `1ecc35d8`) выполнен `Tools/gate.ps1 -Tier quick` с локом: `TestResults/gate/20261218-215937/summary.json` — EditMode 840/840, PlayMode 211/209/2 failed (`FastMoveReadyPlayModeTests.RunManualFire_CloseTarget_WalksThenShootsAfterGates`, `SquadCombatTests.AimSplitTorso_BarrelConverges_OnElevatedTarget`; targeted `20261218-220721` 2/2 Passed — флейки вне пакета), skipped 0, `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=true`, `success=false` из-за 2 падений; полный `-Tier full` на объединённом дереве не запускался (`commitsSinceLastFull=9`).
