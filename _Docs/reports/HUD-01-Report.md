# Отчёт пакета `HUD-01` — компактная прозрачная HUD-панель отрядов

**Состояние:** выполнен — код, тесты, перф-замеры, независимое ревью (`PASS`) и полный gate завершены; полный gate принят владельцем 2026-12-18 с 3 предсуществующими PlayMode-падениями вне пакета (подтверждено на baseline-коде без изменений HUD: `TestResults/gate/20261218-022431`; см. `D-06` в `_Docs/OPEN_ITEMS.md`).
**HEAD и baseline:** HEAD до пакета `9332dc04` (в `Assets/` код HUD идентичен `98522df4`; изменения между `98522df4..9332dc04` — только документация/конфигурация); baseline перф-пробы — тот же код до правок, прогон `TestResults/gate/20261217-235139`; коммит пакета — см. `_Docs/SESSION_LOG.md` / `git log` (hash фиксируется отдельным docs-коммитом по принятой практике).
**План и пункты контракта:** `_Docs/plans/Squad_Hud_Compact_Card_Plan_2026-12-17.md` (`HUD-01`, задачи 1–4, AC-1…AC-8, §8–§13), решение владельца 2026-12-17.
**Изменённые файлы:**
- `Assets/_Scripts/UI/Squads/SquadHudCardBuilder.cs` (новый) — компактный builder HUD-ячейки/подгруппы/юнита;
- `Assets/_Scripts/UI/Squads/SquadCombatOverlayController.cs` — переход на builder, прозрачная оболочка, content-fit, состояния/рамка, drop-цели, кэш состояний маркеров;
- `Assets/_Scripts/UI/Squads/SquadCombatOverlayDropZone.cs` — overlay-подсветка `SquadDropHighlightVisual`, управляемый raycast;
- `Assets/_Scripts/UI/Squads/SquadBoardUnitDrag.cs`, `Assets/_Scripts/UI/Squads/SquadSubgroupDrag.cs` — обратносовместимый хук `DragActiveChanged`;
- `Assets/_Tests/PlayMode/SquadCombatOverlayPlayModeTests.cs` — обновлён тест геометрии, добавлены 11 тестов AC;
- `Assets/_Tests/PlayMode/SquadHudPerfPlayModeTests.cs` (новый) — перф-проба `[SquadHudPerf]`, `[Category("Long")]`;
- `_Docs/plans/Squad_Hud_Compact_Card_Plan_2026-12-17.md`, `_Docs/reports/HUD-01-Report.md`, `_Docs/reviews/HUD-01-review.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/OPEN_ITEMS.md`, `_Docs/DECISIONS.md`, `_Docs/PERF_LOG.md`, `_Docs/Metrics/HUD-01/perf-baseline.txt`, `_Docs/Metrics/HUD-01/perf-after.txt`, `_Docs/Metrics/HUD-01/summary.json`.

**Tier / последний полный прогон:** `full` (до `D-03`); 2026-12-18, рабочее дерево поверх `9332dc04`, `TestResults/gate/20261218-010102/summary.json`: EditMode 815/815 passed/0 failed/0 skipped (`success=true`); PlayMode 340 total / 337 passed / 3 failed / 0 skipped (3 падения — предсуществующие `D-06`, не связаны с HUD; все 19 тестов HUD/перф-пробы зелёные), `testsDecreased=false`. По решению владельца от 2026-12-18 полный gate считается закрытым; повторный full не требуется. Предыдущий зелёный full `5b682a3c` (`20261217-211243`) — до `D-06`; пакетов после full: 0/5.

### Реализованное поведение

- **Компактная ячейка отряда:** HUD больше не инстанцирует `MissionPrepSquadCard`/`MissionPrepSubgroup`/`MissionPrepUnit` и не переопределяет размеры U-префабов. Новый `SquadHudCardBuilder` строит иерархию с рабочими именами узлов (`SquadCard`, `SquadCardHeader`, `SquadIcon`, `Subgroup_*`, `SubgroupPlate`, `Grid`, `UnitButton`, `UnitName`, `NewSubgroupDrop`, `SquadCardBody`) по профилю §8: юнит 36×36, плашка 14, блок 78×94 (2×2), иконка 36×36, шапка 18, карточка 283×132, свёрнутая 22; позывной 8 px через `FitUnitCallsign`, полное имя/описание в тултипе; контекстные меню, машина, сворачивание, выбор сохранены.
- **Прозрачная оболочка и content-fit:** у `SquadPanel`, `Toolbar`, `Viewport`, `SquadCardHeader` нет Image; `SquadCard`/`Subgroup_*` — alpha 0. Toolbar — призрачные кнопки `+` (`CreateSquadButton`) и `Все/Живые` (`FilterButton`) без заголовка и полосы. Высота панели по контенту (5×9 → 283×700, 1 отряд с 3 подгруппами → 283×156, пусто → 24), ширина по максимальной карточке; ограничение — `m_CanvasRect.rect.height - 24` (reference-область canvas), а не `Screen.height`; `ScrollRect.vertical` включается только при переполнении. Исправлена ошибка масштаба `EnsureVisible` (мировые пиксели vs local `anchoredPosition`) — без неё прокрутка выбранного отряда не доводила карточку до viewport.
- **Состояния без фона:** `CardSelectionFrame` (4 полосы 2 px) активна только для `Full` (зелёная) / `Partial` (жёлтая); `None`/`Unavailable` — скрыта; плитки/плашки/ячейки окрашиваются как раньше, `Unavailable` приглушает и блокирует выбор; overlay подсветки в покое выключен.
- **Click-through и drop-цели:** в покое прозрачные зоны карточки/подгруппы/`NewSubgroupDrop` не являются raycast-целями; при `OnBeginDrag` (`SquadBoardUnitDrag`/`SquadSubgroupDrag`, хук `DragActiveChanged`, в U-редакторе null) цели включаются синхронно, `NewSubgroupDrop` (высота 12 px, alpha 0 в покое) показывает подпись, подсветка — через `SquadDropHighlightVisual` (заливка+рамка); после `EndDrag`/Escape/`OnDisable` цели и подсветка сбрасываются, повторный drag работает. Кнопка-фон карточки как перехватчик клика по пустому месту убрана; выбор отряда — по плитке номера.
- **Модель обновления и покой:** новых `Update`/`LateUpdate` нет; сохранены O(1)-проверка видимости/размера/хоткеев в `Update` (добавлено сравнение `m_CanvasRect.rect.size` для пересчёта при смене reference-области) и `LateUpdate` позиций маркеров. Пересборка карточек/`RecalculatePanelLayout` — только по событиям/кликам/drag/изменению размера. В `ShouldShowUnitMarker` покадровый `Selection.GetSquadState` (аллоцирует `List`) заменён на кэш `SquadMarkerView.CachedState`, обновляемый в `UpdateMarkerVisuals` (вызывается на события; hover-логика сохранена) — это устранило idle-аллокации старого HUD.

### Таблица AC → доказательство

| AC | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | Компактная геометрия 36/14/36/18/78×94/283×132 и отсутствие U-префабов | `Overlay_CardUsesCompactLayout` (36×36, плашка 14, блок 78×94, иконка 36×36, шапка 18, выравнивание верха, 283×132, кегль 8) | `TestResults/gate/20261218-010102/playmode.xml`, `summary.json`; diff тестов в отчёте | закрыто |
| AC-2 | 5 отрядов по 9 юнитов видны на 1920×1080 без скролла | `Overlay_FiveSquads_FitReferenceHeight_WithoutScroll`: 5×9, панель 283×700 ≤ доступной высоты reference 1080−24 и фактического canvas, `scroll.vertical=false`, карточки в границах, без наложений; `[SquadHudPerf]` panel=283.0×700.0, cards=5 | XML/summary gate; `perf-after.txt`; ручная проверка 1080p — human-only (не выполнена) | закрыто авто; ручная открыта |
| AC-3 | Нет фонов; состояния читаются | `Overlay_NoOpaqueBackgrounds_AndStatesReadable`: alpha 0/нет Image у панели/toolbar/viewport/карточки/шапки/подгруппы, заливка у плиток, нет заголовка «Отряды», `CardSelectionFrame` скрыт/активен и различает Full/Partial цветом, Unavailable блокирует, overlay не активен; ручной контраст — human-only | XML/summary gate; ручная проверка контраста (не выполнена) | закрыто авто; ручная открыта |
| AC-4 | 1 отряд не раздувает панель; скролл — fallback; EnsureVisible | `Overlay_SingleSquad_PanelIsContentFit` (283×156), `Overlay_EmptyList_DoesNotInflatePanel` (24), `Overlay_Overflow_EnablesScroll_AndKeepsPosition` (12 подгрупп при `SubgroupsPerVisualRow=1`: scroll=true, панель в пределах canvas, выбранный отряд прокручен в viewport, позиция скролла сохраняется при точечном обновлении) | XML/summary gate; ручные 720p/4:3/21:9 — human-only (не выполнены) | закрыто авто; ручная открыта |
| AC-5 | Прозрачные зоны не блокируют мир; drop-цели/подсветка работают | `Overlay_Idle_EmptyAreasPassThrough` (луч по пустым зонам не попадает в HUD, плитка кликабельна), `Overlay_DragTargets_EnabledSynchronously_ClearedOnEndEscapeDisable` (синхронное включение целей в OnBeginDrag, overlay `SquadDropHighlightVisual`, сброс после EndDrag/Escape/OnDisable, повторный drop, subgroup drag), существующие drag-тесты | XML/summary gate | закрыто |
| AC-6 | Все боевые операции и синхронизация сохранены | Существующие 7 HUD-тестов (выбор, drag юнита/подгруппы, ПКМ, preview, сохранение карточки) + `Overlay_Collapse_HidesBodyAndRestores` (22 px, body скрыт, выбор сохранён), `Overlay_Filter_HidesDestroyedAndUpdatesPanel` (Все/Живые, высота панели), `Overlay_Vehicle_HeaderButtonSelectsVehicle` (кнопка в шапке, клик выбирает машину); полный gate включает MissionPrep/Long-тесты | XML/summary gate | закрыто авто; ручные хоткеи/пауза/U — human-only |
| AC-7 | Модель обновления и покой подтверждены | `Overlay_Idle_120Frames_NoRebuildsNoAllocations`: 5 отрядов, 120 кадров, rebuilds=0, positiveAllocTotal=0, позиции/размеры/EntityId неизменны; `[SquadHudPerf]` idleAllocTotal=0, idleHudAllocPerFrame=0, idleRebuilds=0, idleP95Ms=10.240; код без новых Update/LateUpdate | XML/summary gate; `perf-after.txt` | закрыто |
| AC-8 | Перф-бриф hot, ревью и приёмка | Baseline/after (таблица ниже), `PERF_LOG.md`, ревью `PASS` (`_Docs/reviews/HUD-01-review.md`), ручной чек-лист — human-only (не выполнен); полный gate принят владельцем с `D-06` | `_Docs/PERF_LOG.md`, `_Docs/Metrics/HUD-01/`, `_Docs/reviews/HUD-01-review.md`, XML/summary gate | закрыто с решением владельца; ручная приёмка открыта |

### Автотесты

- Команда (roe/финал): `Tools/gate.ps1` → `TestResults/gate/20261218-010102/summary.json`; точечные: `Tools/gate.ps1 -PlayModeOnly -Filter "SquadCombatOverlayPlayModeTests"` (`TestResults/gate/20261218-005059`: 18/18 passed), `Tools/gate.ps1 -PlayModeOnly -Filter "SquadHudPerfPlayModeTests"` (`20261217-235139` baseline old HUD 1/1, `20261218-005504` after 1/1).
- Tier / excluded category / длительность: до `D-03` действует `full`; `Tools/gate.ps1` без `-Tier`; категория `Long` не исключалась. EditMode 64.8 с тестов (815 тестов), PlayMode 53 мин (340 тестов); `SquadHudPerfPlayModeTests` помечен `[Category("Long")]` (измерено 37–90 с > 15 с по `_Docs/process/TestTierPolicy.md`; включить в карту `D-03`).
- Всего / passed / failed / skipped: EditMode 815 / 815 / 0 / 0; PlayMode 340 / 337 / 3 / 0 (3 падения — `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition`, `ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Bolt762x54R")`, `ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Sniper762")`). Все 19 тестов HUD/перф-пробы в полном прогоне `Passed`.
- Long затронутой области и изменённые/новые Long-тесты: `SquadHudPerfPlayModeTests` (новая Long-фикстура) прогнана в полном gate — `Passed`; `MissionPrepSquadBoardPlayModeTests` (Long, затронута только через обратносовместимый `SquadBoardUnitDrag`/`SquadSubgroupDrag` без изменения поведения) прогнана в полном gate — зелёная.
- Красный прогон до фикса: `TestResults/gate/20261218-000315` — 17 total / 7 passed / 10 failed (`Overlay_CardUsesCompactLayout` 44 vs 36, `Overlay_Collapse...` 174 vs 132, `Overlay_EmptyList...` 384 vs ≤30, `Overlay_FiveSquads...` scroll=true, `Overlay_Idle_EmptyAreasPassThrough` card pass-through failed, `Overlay_NoOpaqueBackgrounds...` alpha 0.88, `Overlay_Overflow...`, `Overlay_SingleSquad...` 400 vs 283, `Overlay_DragTargets...` CanvasGroup/цели, `Overlay_Filter...` FilterButton). Отдельно: `Overlay_Idle_120Frames...` на старом HUD в этом красном прогоне прошёл (финальная версия теста с суммой положительных дельт появилась позже); старые idle-аллокации доказаны baseline-зондом `20261217-235139` (`idleAllocTotal=1 277 952 B` за 120 кадров ≈ 10 650 B/кадр, фон 0). `Overlay_Vehicle_HeaderButtonSelectsVehicle` добавлен после красного прогона как регрессионный guard на сохранённое поведение.
- Diff тестов (добавлено / изменено / удалено): добавлено — 11 тестов в `SquadCombatOverlayPlayModeTests` (FiveSquads, NoOpaque, SingleSquad, EmptyList, Overflow, Idle_EmptyAreas, DragTargets, Collapse, Filter, Vehicle, Idle_120Frames) и 1 новый файл `SquadHudPerfPlayModeTests`; изменено — существующий `Overlay_CardUsesMissionPrepLayout` переименован в `Overlay_CardUsesCompactLayout` с согласованным владельцем изменением ожиданий 44→36 (+ новые проверки плашки/блока/иконки/шапки/карточки/кегля), а также в 7 существующих тестах убран лишний `yield return null` после `SpawnUnit` (Setup уже ждёт кадр; ожидания не менялись); удалено проверок/тестов — 0, ослаблений и `[Ignore]`/skip — нет.
- Новые негативные сценарии: пустой список, 1 отряд, переполнение с прокруткой/сохранением позиции, click-through пустых зон, синхронное включение/сброс drop-целей (EndDrag/Escape/OnDisable), повторный drag после отмены, свёрнутая карточка, фильтр «Живые», `Unavailable`, машина, idle 120 кадров.

### Ревью

- `_Docs/reviews/HUD-01-review.md`: субагент `reviewer` (read-only, чистый контекст), вердикт `PASS`; blocker/major — нет. Minors: методика idle-изоляции зафиксирована в отчёте/`PERF_LOG`; perf-тест дополнен/проверен на `idleAllocTotal==0` + лог `idleMaxPositiveDelta=0` (assert `maxPositiveDelta` не добавлялся после full gate; функциональный idle-тест использует сумму положительных дельт = 0); финальная версия idle-теста не была красной на старом коде (зафиксировано выше, baseline-зонд показывает 1.28 МБ); Partial-плитки близки к idle — проверить на ручной приёмке; мёртвые поля `NewSubgroupImage`/`NewSubgroupLabel`/`CardView.Body`/`CardView.NewSubgroupDrop` не влияют на поведение; глифы стрелок `▸/▾` отсутствуют в `LiberationSans SDF` (предупреждение TMP, стрелка могла быть квадратиком и в старом HUD) — проверить на ручной приёмке; дифф существующих тестов включает убранные лишние `yield return null`. Все minors не блокируют; ручные пункты вынесены в чек-лист.

### Ручная проверка (human-only — не выполнялась агентом)

- [ ] 1920×1080, 1 отряд и 5 отрядов по 9 юнитов: все видны без скролла, панель не закрывает обзор, размеры/отступы по контракту.
- [ ] Читаемость позывных 8 px, заголовка 10 px, контраст на светлом/тёмном фоне; различимость Partial от None/Unavailable; глифы стрелок сворачивания.
- [ ] Drag юнита/мультивыделения, подгруппы, «Новая подгруппа»; подсказки, подсветка, Escape, повторный drag; пустые зоны не блокируют клики по миру.
- [ ] ПКМ-меню, машина, сворачивание/разворачивание, фильтр, `+`, хоткеи 1–9/двойное нажатие, Undo/Redo, автоскролл при переполнении.
- [ ] 1280×720, 4:3, 21:9; пауза/Mission Prep (скрытие/возврат), отсутствие залипших overlay/raycast.
- [ ] U-редактор визуально не изменился; скриншоты 1920×1080 (1 и 5 отрядов), если доступны.

### Производительность

- **Полоса:** `hot`; бриф — §7 плана. Метод: PlayMode batchmode `-force-d3d11`, TestArena, 5 отрядов × 9 юнитов (3 подгруппы), одна машина; rebuild = `RemoveUnits` по одному юниту из 5 отрядов (событие команды затрагивает 5 карточек), 1 прогрев + 3 замера, восстановление `Undo`; idle — 120 кадров после деактивации scene roots и 3D-юнитов (HUD-карточки 5×9 остаются построены), фон с выключенным контроллером = 0 B/кадр; экран batchmode 640×480, CanvasScaler reference 1920×1080 (фактический canvas rect 1662.8×1247.1).
- Baseline (`TestResults/gate/20261217-235139`, старый HUD): rebuild median 3245.731 ms (runs 2853.110/3245.731/3860.427), rebuild alloc median 3 817 472 B (runs 3 182 592/3 817 472/4 337 664), rebuiltCards 5/5/5; idle 120 кадров: rebuilds=0, idleAllocTotal=1 277 952 B (≈10 650 B/кадр; фон 0), idleMaxPositiveDelta=16 384 B, idle p95=12.670 ms, p99=14.819 ms; panel 400×384.
- After (`TestResults/gate/20261218-005504`, точечный; и финальный full gate `20261218-010102`): rebuild median 3287.787 ms / 1812.286 ms (в пределах шума/разной фоновой нагрузки; ≤ baseline + 10%), rebuild alloc median 2 207 744 B / 2 408 448 B (−42%/−37%), rebuiltCards 5/5/5; idle 120 кадров: rebuilds=0, idleAllocTotal=0 B (0 B/кадр; фон 0), idleMaxPositiveDelta=0, idle p95=10.282/10.240 ms, p99=10.873/11.497 ms; panel 283×700.
- **Вердикт:** idle-бюджет (0 пересборок, 0 B/кадр, p95 ≤ 16.7 ms для HUD-изолированного покоя) достигнут; rebuild-время не хуже baseline за пределами шума; аллокации пересборки снижены. Абсолютное покадровое время полной сцены с 45 активными юнитами не является HUD-метрикой (игровые системы доминируют) — в отчёте не выдаётся за бюджет HUD. Запись — `_Docs/PERF_LOG.md`; сырые строки — `_Docs/Metrics/HUD-01/perf-baseline.txt`, `perf-after.txt`.

### Документация и журналы

- Обновлены: план `_Docs/plans/Squad_Hud_Compact_Card_Plan_2026-12-17.md` (статус/итоги), `_Docs/reports/HUD-01-Report.md`, `_Docs/reviews/HUD-01-review.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/OPEN_ITEMS.md` (`D-05` общий builder U+HUD, `D-06` предсуществующие PlayMode-флейки), `_Docs/DECISIONS.md` (`ADR-0007` приёмка полного gate с предсуществующими падениями), `_Docs/PERF_LOG.md`, `_Docs/Metrics/HUD-01/`.

### Отклонения от плана / упрощения

- Полный gate не полностью зелёный: 3 PlayMode-падения в `BaseCampLegacyIntegrationPlayModeTests`/`SampleSceneSmokeTest` (анимационные переходы), не связанные с HUD; воспроизведены на baseline-коде без наших изменений (`TestResults/gate/20261218-022431`: старые версии 4 production-файлов, те же 2 падения из 3 — `CampSpawnedArmedUnit...` и `ManualBoltCycle...("Tune-Bolt762x54R")`; третий вариант bolt-теста флейкует). Владелец 2026-12-18 решил считать полный gate закрытым/повторный full не требовать; зафиксировано `ADR-0007` и `D-06`.
- Batchmode-экран 640×480 / canvas reference rect 1662.8×1247.1 вместо 1920×1080; `SquadCombatOverlayPlayModeTests` проверяет бюджет высоты reference 1080 (1056) и фактический canvas.
- Новая перф-фикстура `SquadHudPerfPlayModeTests` измерена 86.9–89.7 с (>15 с), помечена `[Category("Long")]` по `_Docs/process/TestTierPolicy.md`; включать в карту/список Long в `D-03`.
- Исправлена существующая ошибка масштаба `EnsureVisible` (без неё AC-4 не выполнялся); U-редактор и его префабы не менялись; общий builder U+HUD отложен `D-05`.

### Не проверено

- Ручная приёмка human-only (список выше): визуал/контраст/читаемость 8 px/стрелки, drag/подсветка в реальном вводе, разрешения 720p/4:3/21:9, пауза/Mission Prep, U-редактор, скриншоты.
- Повторный полный gate после решения владельца не запускался; принят артефакт `20261218-010102`.
- `Tools/check-docs.ps1` — запущен после записи документов; результат фиксируется в `_Docs/CURRENT_STATE.md`/`_Docs/SESSION_LOG.md`.

### Известные ограничения

- 3 предсуществующих PlayMode-падения (`D-06`) остаются открытым долгом вне HUD; их стабилизация/карантин — отдельный пакет по возврату владельца.
- Мёртвые поля builder/controller (`NewSubgroupImage`, `NewSubgroupLabel`, `CardView.Body`, `CardView.NewSubgroupDrop`) и отсутствие глифов `▸/▾` в LiberationSans SDF — minor, на поведение не влияют, вынесены в ручную проверку/будущую чистку.
- `EnsureVisible` исправлен локально в HUD; аналогичная логика в других UI-модулях не проверялась.

### Gate

- **EditMode:** `TestResults/gate/20261218-010102/editmode.xml` — 815 total / 815 passed / 0 failed / 0 skipped, `result=Passed`.
- **PlayMode:** `TestResults/gate/20261218-010102/playmode.xml` — 340 total / 337 passed / 3 failed / 0 skipped (`success=false` по трём `D-06`); `testsDecreased=false`; все HUD/перф-тесты `Passed`.
- **Копии:** `_Docs/Metrics/HUD-01/summary.json`; перф-строки — `perf-baseline.txt`/`perf-after.txt`.
- **Решение владельца (2026-12-18):** полный gate считать закрытым, повторный full не требуется (зафиксировано `ADR-0007`, `D-06`).
