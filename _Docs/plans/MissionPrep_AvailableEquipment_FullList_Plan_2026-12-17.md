# План: доступное снаряжение U — цельные списки + оптимизация (п.1 + п.2)

**Статус:** выполнен: пагинация удалена, п.1 + п.2 внедрены, тесты и полный gate зелёные; отчёт `_Docs/reports/MissionPrepFullList-Report.md`, ревью `_Docs/reviews/MissionPrepFullList-review.md`, `ADR-0008`
**Дата:** 2026-12-17
**Проект:** `My project 001`
**База:** `main` / `9332dc04`
**Область:** `Assets/_Scripts/UI/MissionPrep/`, `Assets/_Scripts/Inventory/`, тесты PlayMode/EditMode, `_Docs/`

---

## 1. Цель, объём, non-goals

**Цель:**
- Убрать пагинацию доступного снаряжения (`MissionPrepAvailableEquipmentPager`: нижняя панель `< 1/N >`, срез списка по 24 слота, резерв 40px вьюпорта).
- Показывать в скролле **весь отфильтрованный список** с прежним смысловым разделением: категории `Оружие / Модули / Боеприпасы / Экипировка / Доп. снаряжение`, сортировка по категориям/группам, заголовки `AvailGroup_*`.
- Сохранить всё поведение: drag-and-drop, двойной клик, hover-превью, подсветку совместимости, фильтр, скролл, локализацию.
- Сразу заложить оптимизации **п.1** (убрать лишние перестроения/пересоздания данных и слотов) и **п.2** (culling отрисовки невидимых строк).

**Non-goals:**
- Полная виртуализация/рециклинг с ручной раскладкой (п.3) — не сейчас, только если замеры покажут необходимость.
- Изменение состава каталога, порядка групп, вёрстки панели, других панелей инвентаря.
- Возврат страниц или скрытое ограничение списка.

**Модель обновления:**
- Repaint — по событию: открытие U, смена фильтра, мутация данных/пресета.
- Culling — по `ScrollRect.onValueChanged`, после repaint/scroll restore и при включении панели.
- `Update`/`LateUpdate` не используются; в покое — 0 вызовов culling-refresh, 0 аллокаций.

---

## 2. Изменения по файлам

### 2.1 Удаление пагинации (контракт поведения)

- **Удалить** `Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentPager.cs` и `.meta`.
- **`Assets/_Scripts/UI/MissionPrep/MissionPrepLoadoutCoordinator.cs`:**
  - удалить `AvailableEquipmentPageStateChanged`, `c_AvailableEquipmentPageSize`, `m_AvailableEquipmentPageIndex/Count/Buffer`, свойства `AvailableEquipmentPageIndex/Count`, `ChangeAvailableEquipmentPage`, вызов `MissionPrepAvailableEquipmentPager.EnsureOn(this)`;
  - `RepaintAvailableEquipmentPanel` сделать без параметров; передавать в `RepaintFromSlotList` весь отфильтрованный список без среза;
  - сохранить `BuildSlotList`, фильтрацию категорий, группы, hints, `SyncPaintedStateFromCurrent`.
- **`Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentCategoryFilter.cs`:** вызов `RepaintAvailableEquipmentPanel()` без `_resetPage`.
- Сцены не меняются: pager создавался только в runtime, сериализованных ссылок в `BaseCamp.unity`/`SampleScene.unity` нет (проверено grep).

### 2.2 П.1 — дешёвые оптимизации

- **`Assets/_Scripts/Inventory/InventorySlotView.cs`:**
  - `ApplyRowLayout` вызывать только при первом заполнении или смене compact/normal состояния (кэш `m_LayoutInitialized`/`m_LayoutCompact`), а не на каждый `SetItem`/`Clear`;
  - убрать `LayoutRebuilder.ForceRebuildLayoutImmediate(rt)` из `ApplyRowLayout` — общий rebuild делает панель один раз после repaint;
  - добавить API `SetVisualsCulled(bool)` с кэшем `CanvasRenderer`/`Graphic` дочерних элементов.
- **`Assets/_Scripts/Inventory/InventoryPanelView.cs`:**
  - для `RepaintFromSlotList` сделать путь переиспользования уже существующих pooled-слотов на месте: без `ClearAllSlots` → `SpawnNewSlotFromPrefab` → двойного `Clear()`/`RefreshVisuals()`; лишние слоты возвращать в пул, новые брать из пула/создавать только при росте списка;
  - переиспользовать буфер рециклинга вместо `new List` на каждый repaint;
  - один `RebuildContentLayout` + существующий `ScrollToTop`; подключить culling и обновлять его после раскладки.
- **`Assets/_Scripts/UI/MissionPrep/MissionPrepLoadoutCoordinator.cs`:**
  - кэшировать исходный полный список каталога (`m_AvailableCatalogSlotBuffer` + флаг валидности), на repaint копировать в переиспользуемый `m_AvailableSlotBuffer` и фильтровать; инвалидация — `Configure`, смена языка (`LocalizationManager.CurrentLanguage`), явный `InvalidateAvailableEquipmentCache()`; проверить, что runtime-мутации `MissionPrepEquipmentPresetCatalog` отсутствуют (по коду — только чтение);
  - `RefreshAvailableEquipmentHighlights`: вычислить контекст модификации (`HasExpandedEmptyModificationSlots` + `TryGetModificationWeaponSlot`) один раз, без повторного вычисления на каждый из ~106 слотов; при неактивном контексте и отсутствии предыдущих подсветок — не обходить список; не перепривязывать `highlight.Bind` для уже привязанных pooled-слотов.
- **`Assets/_Scripts/UI/MissionPrep/MissionPrepAvailableEquipmentCatalog.cs`:** не меняется по контракту; при необходимости только проверить, что `BuildSlotList` вызывается из кэша координатора.

### 2.3 П.2 — viewport culling

- **Новый компонент** `Assets/_Scripts/Inventory/InventoryScrollViewportCuller.cs` (+ `.meta`):
  - работает с `InventoryPanelView` и `ScrollRect` панели доступного снаряжения;
  - единица culling — прямые активные дети `m_SlotsContainer`: ячейки **и** заголовки групп;
  - для детей вне видимой области вьюпорта + буфер 2 строки (`InventoryUiTheme.CellHeight` / высота строки) выставляет `CanvasRenderer.cull = true` на всех `Graphic` ребёнка (включая TMP), для видимых — `false`; кэширует рендереры, иерархия/layout/индексы не меняются;
  - обновление по `ScrollRect.onValueChanged`, после repaint/layout/scroll-restore/`ScrollToTop` и при `OnEnable` панели; отписка в `OnDisable`/`OnDestroy`;
  - без `Update`/`LateUpdate`; в покое — 0 вызовов; обработчик скролла без managed-аллокаций;
  - edge cases: список короче вьюпорта (всё видимо), пустой список, фильтр без результатов, повторное открытие/закрытие U, свёрнутая/развёрнутая колонка, переиспользование pooled-слотов после смены фильтра, прокрутка с инерцией.
- **`Assets/_Scripts/Inventory/InventoryScrollCullMath.cs`** (небольшой pure-helper вертикального окна «ребёнок vs viewport + buffer») + EditMode-тесты на границы, буфер и короткий список.
- **`Assets/_Scripts/Inventory/InventoryPanelView.cs`:**
  - opt-in `SetViewportCullingEnabled(true)` (включается координатором для available-панели);
  - проброс `RefreshCulling()` после repaint/scroll restore;
  - при закрытии/очистке — корректное отключение/сброс cull-флагов.
- **`Assets/_Scripts/Inventory/InventoryPanelSectionHeader.cs`:** при необходимости — такой же `SetVisualsCulled(bool)`/кэш рендереров для заголовков.

---

## 3. Тесты и критерии приёмки

### Изменение существующего теста

`Assets/_Tests/PlayMode/MissionPrepSquadBoardPlayModeTests.cs`:
- `AvailableColumn_FilterAndPagerUseSharedChrome` → переименовать в `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager`:
  - проверки кнопок/цветов фильтра сохраняются;
  - `AvailableEquipmentPager`, `PrevPage`, `PageLabel`, `NextPage` отсутствуют;
  - `scroll.viewport.offsetMin.y == 0`;
  - при снятом фильтре число слотов равно полному числу из каталога (не 24), при выбранной категории — числу предметов категории; активные заголовки `AvailGroup_*` соответствуют группам списка.

Изменение ожиданий существующего теста одобрено запросом владельца на изменение поведения; отметить в отчёте и diff тестов.

### Новые тесты

- PlayMode `Assets/_Tests/PlayMode/MissionPrepAvailableEquipmentPerformanceTests.cs`:
  - полный список и фильтр отображаются целиком; pooled-слоты переиспользуются при смене фильтра;
  - culling вверху/середине/внизу списка: видимые ячейки и заголовки не culled, дальние offscreen — `canvasRenderer.cull == true`; число некull-элементов ≤ видимое окно + 2 строки буфера;
  - 60 idle-кадров: счётчик refresh culler не растёт, `GC.GetTotalMemory(false)` вокруг синхронного замера не растёт (важно: не `GC.GetAllocatedBytesForCurrentThread` — в batch Mono возвращает 0, см. `_Docs/CURRENT_STATE.md`);
  - прокрутка: обновления culling без managed-аллокаций; после скролла drag/drop/двойной клик по видимой ячейке работают;
  - замеры `Stopwatch` с логом `[AvailableEquipPerf]` через `Debug.Log` (не `TestContext.Progress`): repaint полного списка, смена категории, U open, scroll update; 10+ повторов, медиана/p95.
- EditMode: pure-тесты `InventoryScrollCullMath` (границы, буфер, пустой/короткий список).

### AC → доказательство

| AC | Критерий | Доказательство |
|---|---|---|
| AC-1 | Пагинации нет: файл/компонент/виджет и API страниц удалены, вьюпорт без резерва | Обновлённый PlayMode-тест + grep по репо/сценам |
| AC-2 | Полные списки всех категорий и без фильтра, сохранены категории/порядок/заголовки | PlayMode-тест: сравнение количества и заголовков с `BuildSlotList`/классификатором |
| AC-3 | Drag/drop, double-click, hover, подсветка, фильтр, скролл работают | Существующие `MissionPrepSquadBoardPlayModeTests`/`BaseCampLegacyIntegrationPlayModeTests` + новые проверки |
| AC-4 | П.1: нет per-slot `ForceRebuildLayoutImmediate`, нет двойного Clear, каталог кэшируется с инвалидацией, подсветка без лишней работы | Замеры времени/аллокаций до/после + структурные проверки/ревью |
| AC-5 | П.2: culled offscreen, обновление по скроллу/repaint, idle 0 работы/0 аллокаций | PlayMode culling-тесты + idle-тест + замер скролла |
| AC-6 | Перф-бриф: baseline→after, цель достигнута или разрыв эскалирован | `_Docs/PERF_LOG.md`, отчёт, `TestResults/gate/<время>/` |
| AC-7 | Тесты зелёные, ревью PASS, документы/журналы обновлены | `Tools/gate.ps1` `summary.json` (EditMode 815+/815+, PlayMode 328+/…, `testsDecreased=false`), `_Docs/reviews/...`, журналы |

### Негативные сценарии

- `m_AvailableEquipmentCatalog == null`;
- пустой результат фильтра;
- список короче вьюпорта;
- многократные клики фильтра туда-сюда;
- закрытие/повторное открытие U;
- смена языка;
- переиспользование слотов после смены размера списка;
- скролл при активном hover/drag.

---

## 4. Перф-бриф (7 полей)

1. **Метрики:** медиана/p95 времени `RepaintAvailableEquipmentPanel` (полный список 106+ предметов и смена категории), время первого открытия U, время обработчика scroll-update (p95), managed-аллокации на скролл и в покое, число некull-элементов контента.
2. **Предлагаемый бюджет** (нужно подтверждение владельца, т.к. `Q-01` открыт): repaint полного списка — median ≤ 16 ms, p95 ≤ 33 ms; scroll-update — p95 ≤ 0.5 ms и 0 B managed; idle 60 кадров — 0 refresh culler и 0 B managed; некull-элементов ≤ видимое окно + 2 строки буфера (обычно ≤ ~20–24). Если не достигаем — фиксируем разрыв и эскалируем, планку не снижаем.
3. **Сценарий/данные:** `SampleScene` (и ручной smoke в `BaseCamp`), 24 юнита / 3 машины, весь каталог доступного снаряжения без фильтра (худший случай) и с фильтром категории; Unity `6000.5.7f1`, Editor batchmode PlayMode `-force-d3d11`, та же машина; прогрев 2 repaint, 3+ прогона, медиана.
4. **Команда:** `Tools/gate.ps1 -PlayModeOnly -Filter MissionPrepAvailableEquipmentPerformanceTests` (замеры `[AvailableEquipPerf]` в `TestResults/gate/<время>/playmode.log`), финально полный `Tools/gate.ps1` при закрытом Unity Editor.
5. **Baseline:** HEAD `98522df4` тем же тестом/методом (с пагинацией) + промежуточный замер «наивный полный список сразу после снятия pager» для атрибуции эффекта п.1/п.2.
6. **Запрещённые обходы:** скрытый срез/лимит списка, возврат пагинации, отключение/ослабление тестов, уменьшение каталога/данных, подмена порогов, кэш без инвалидации (конфиг/язык), перенос работы в другой кадр вне учёта худшего кадра, заглушки вместо реального рендера.
7. **Критерий «готово»:** before/after тем же методом приложены, бюджет достигнут (или разрыв зафиксирован в `OPEN_ITEMS`/отчёте), все существующие и новые тесты зелёные, `PERF_LOG.md` заполнен, ревью `PASS`.

**Полоса риска:** `optimization` (плюс элементы `hot`/`budget`, т.к. UI в кадре и добавляется кэш) — с замером до/после и записью каждой попытки в `_Docs/PERF_LOG.md`.

---

## 5. Порядок выполнения

1. Закрыть Unity Editor; не трогать посторонние WIP-файлы (`Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset`, `ProjectSettings/EditorBuildSettings.asset`).
2. Сначала тесты: обновить тест пагинации + добавить culling/perf-тесты и EditMode math-тесты; зафиксировать красный прогон на HEAD.
3. Этап A: удалить пагинацию, добиться зелёных AC-1/AC-2; снять замер «наивный полный список» (baseline-naive).
4. Этап B (п.1): по одному изменению (layout-кэш/без ForceRebuild → in-place pooled repaint → кэш каталога → подсветки), после каждого — замер тем же методом; нейтральное/ухудшение откатывать; писать в `_Docs/PERF_LOG.md`.
5. Этап C (п.2): culling-компонент + интеграция + тесты; замер scroll/idle/visible count.
6. Негативные сценарии и ручной smoke в BaseCamp/SampleScene (визуал, скролл, drag/drop).
7. Полный `Tools/gate.ps1` (EditMode → PlayMode), проверка `summary.json`, `skipped=0`, `testsDecreased=false`.
8. Независимое ревью (`reviewer`/`/review`), исправление findings, отчёт в каталоге `_Docs/reviews/` (`MissionPrepFullList-review.md`).
9. Документы в тот же коммит: отчёт с таблицей AC→доказательство и diff тестов, `_Docs/PERF_LOG.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, при необходимости `_Docs/DECISIONS.md` (ADR: цельный список + culling вместо пагинации; виртуализация отложена) и `_Docs/OPEN_ITEMS.md` (если будет разрыв по бюджету). Коммит и push после зелёного gate.

---

## 6. Риски и ограничения

- **Culling не убирает первичное создание** ~106 ячеек/заголовков при первом открытии — сокращает рендер/скролл. Первичную стоимость снижают п.1: кэш каталога, отсутствие per-slot `ForceRebuildLayoutImmediate` и двойного `Clear`.
- Если после замеров первичное открытие/repaint всё равно выйдет за бюджет — фиксируем разрыв в отчёте и `OPEN_ITEMS.md` (`D-`/`Q-`), эскалируем владельцу; виртуализация (п.3) — отдельным пакетом, без возврата страниц.
- `CanvasRenderer.cull` не меняет иерархию/layout/индексы, поэтому drag/drop и hover-логика сохраняются; при реализации проверить, что `RefreshVisuals`/подсветка не сбрасывают cull у скрытых ячеек.
- Кэш каталога обязан инвалидироваться при смене каталога/языка; `MissionPrepInventoryCopyUtility.CloneSlot` в drag/equip уже клонирует данные, поэтому shared-ссылки кэша не мутируются UI.

---

## 7. Результат (2026-12-18)

- **Пагинация:** `MissionPrepAvailableEquipmentPager` и API страниц удалены; доступное снаряжение показывает цельные списки с категориями и заголовками `AvailGroup_*`.
- **П.1:** layout-кэш `InventorySlotView` без per-slot `ForceRebuildLayoutImmediate`; in-place переиспользование pooled-слотов в `InventoryPanelView.RepaintFromSlotList` с явным `SetAsLastSibling()` в порядке данных; кэш каталога с инвалидацией (`Configure`/язык/`InvalidateAvailableEquipmentCache`); кэш заголовков групп без лишних `SetActive`-переключений; контекст подсветки вычисляется один раз.
- **П.2:** `InventoryScrollViewportCuller` + `InventoryScrollCullMath` — `CanvasRenderer.cull` для ячеек/заголовков вне вьюпорта + буфер 2 строки; обновление по `ScrollRect.onValueChanged`/repaint/scroll-restore/`OnEnable`, без `Update`; флаг `m_CullingEnabled` отключает подписку/refresh/reset.
- **Замеры (тот же метод, `SampleScene`, PlayMode batchmode D3D11):** baseline-naive `20261217-231249` → after `20261218-210812`: repaint full (106) 19.97 → 3.00 ms median (p95 22.34 → 4.97 ms), filtered Mods (39) 10.88 → 1.35 ms median (p95 13.51 → 2.32 ms); scroll-update p95 0.015 ms; idle 60 кадров refreshes=0; `RefreshNow` ×50 heapDelta=0 B; некull-элементов 30/33 из 129. Подробности — `_Docs/reports/MissionPrepFullList-Report.md`, `_Docs/PERF_LOG.md`.
- **Тесты:** изменён `AvailableColumn_FilterAndPagerUseSharedChrome` → `AvailableColumn_FilterUsesSharedChromeAndFullListWithoutPager` (по запросу владельца, добавлены проверка порядка заголовков/данных); добавлены `MissionPrepAvailableEquipmentPerformanceTests` (4 PlayMode, с guard-ассертами бюджета), `InventoryScrollCullMathTests` (16 EditMode cases). Красные: `20261217-231021` (пагинация), `20261217-234219` (mutation culling), `20261218-210633` (mutation порядка без `SetAsLastSibling`).
- **Ревью:** первый проход `NEEDS_WORK` (порядок pooled-слотов, отключение culling, мёртвый код, guard-ассерты, проверка заголовков, доки), все замечания исправлены; повторный проход `PASS` — `_Docs/reviews/MissionPrepFullList-review.md`.
- **Gate:** `TestResults/gate/20261218-210812/summary.json` — EditMode 836/836, PlayMode 335/335, skipped 0, `testsDecreased=false`, `success=true`; `changedTestFiles` — только 5 файлов тестов пакета.
- **Решение:** `ADR-0008` (`_Docs/DECISIONS.md`): цельный список + event-driven culling; полная виртуализация отложена (`D-05`).
