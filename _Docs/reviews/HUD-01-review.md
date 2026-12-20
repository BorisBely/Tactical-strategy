# Ревью пакета `HUD-01` — компактная прозрачная HUD-панель отрядов

**Ревьюер:** субагент `reviewer` в чистом контексте по правилам `.opencode/agents/reviewer.md` (read-only).
**Дата:** 2026-12-18.
**Предмет:** незакоммиченные изменения `HUD-01` поверх `9332dc04` (`SquadHudCardBuilder.cs`, `SquadCombatOverlayController.cs`, `SquadCombatOverlayDropZone.cs`, `SquadBoardUnitDrag.cs`, `SquadSubgroupDrag.cs`, `SquadCombatOverlayPlayModeTests.cs`, `SquadHudPerfPlayModeTests.cs`); план `_Docs/plans/archive/Squad_Hud_Compact_Card_Plan_2026-12-17.md`.
**Вердикт:** `PASS` (blocker/major — нет; minor-замечания ниже).

## Findings

### Blocker / major

Не найдено.

### Minor

1. **Методика idle-замера требует явной фиксации в отчёте/`PERF_LOG`** (`SquadHudPerfPlayModeTests.cs:131-136`, `SquadCombatOverlayPlayModeTests.cs:1146-1154`). Idle-проба деактивирует scene roots, кроме `SquadSystem`, чтобы измерить HUD; baseline снят тем же методом (`20261217-235139`: `idleBgAllocTotal=0`, старый HUD `idleAllocTotal=1277952`), after `20261218-005504`: `idleAllocTotal=0`, `panel=283.0x700.0`, `cards=5`. В логе нет флага «scene roots deactivated», а `idleP95Ms=10.282` — HUD-only, не полносценный p95. **Закрыто документально:** методика и ограничение явно описаны в `_Docs/reports/HUD-01-Report.md` и `_Docs/PERF_LOG.md`; полносценное наблюдение помечено как не-HUD и не выдаётся за бюджет.
2. **Perf-тест проверяет net-дельту, а не сумму положительных приростов** (`SquadHudPerfPlayModeTests.cs:157-172,248`). **Статус:** `idleAllocTotal == 0` проверяется, `idleMaxPositiveDelta=0` логируется; функциональный `Overlay_Idle_120Frames_NoRebuildsNoAllocations` использует строгую сумму положительных дельт (`positiveAllocTotal=0`). Дополнительный assert `maxPositiveDelta` после полного gate не добавлялся (чтобы не менять артефакт gate); на поведение/доказательство не влияет.
3. **Финальная версия idle-теста не показана красной на старом коде** (`Overlay_Idle_120Frames...` прошёл в красном прогоне `20261218-000315` со старым форматом). **Закрыто документально:** красное доказательство старых idle-аллокаций — baseline-зонд `20261217-235139` (`idleAllocTotal=1 277 952 B/120 кадров`); причина отражена в отчёте. `Overlay_Vehicle_HeaderButtonSelectsVehicle` добавлен после красного прогона как регрессионный guard.
4. **Partial-состояние читается в основном за счёт жёлтой рамки/обводки; заливка плиток близка к idle** (`SquadCombatOverlayController.cs:1074-1079`). **Статус:** рамка/Outline различают состояния, тест проверяет различия; вынесено в ручную приёмку (контраст/различимость).
5. **Мёртвые поля после рефакторинга:** `SquadHudCardBuilder.cs:72-73,616-617` (`NewSubgroupImage`, `NewSubgroupLabel`), `SquadCombatOverlayController.cs:814,821,1814,1821` (`CardView.Body`, `CardView.NewSubgroupDrop`). **Статус:** minor, на поведение не влияет; зафиксировано в отчёте как известное ограничение/чистка.
6. **Глифы стрелок `▸/▾` отсутствуют в `LiberationSans SDF`** (`SquadHudCardBuilder.cs:244`; предупреждение TMP в логах). Для `▾` было и в старом HUD; **статус:** вынесено в ручную проверку шапки.
7. **Дифф существующих тестов содержит не только 44→36:** в 7 существующих тестах убран лишний `yield return null` после `SpawnUnit`. **Статус:** отражено в строке «Diff тестов» отчёта; утверждения не ослаблены, тесты зелёные.

## Проверено без замечаний

- Границы: изменены только HUD/тесты/документы; `MissionPrepSquadBoardController`, U-префабы и сцены не тронуты; в HUD нет `SquadUiPrefabs`/`MissionPrepSquadCard`/`MissionPrepSubgroup`/`MissionPrepUnit`.
- AC-1 геометрия 36/14/36/18/78×94/283×132/22; AC-2/4 content-fit, ширина/высота, скролл-fallback, исправленный `EnsureVisible`, сохранение позиции; AC-3 прозрачность/состояния/рамка; AC-5 click-through, `SquadDropHighlightVisual`, синхронное включение/сброс целей, обратносовместимый хук drag; AC-6 выбор/меню/машина/сворачивание/фильтр/хоткеи/маркеры; AC-7 модель обновления, кэш `CachedState`, idle 0 аллокаций/0 пересборок.
- Перф baseline/after: `20261217-235139` vs `20261218-005504`/full `20261218-010102`: rebuild median 3245.7 → 3287.8/1812.3 ms (в пределах шума/≤10%), rebuild alloc 3 817 472 → 2 207 744/2 408 448 B, idle alloc 1 277 952 → 0 B, p95 12.670 → 10.282/10.240 ms; метод одинаковый, запрещённых обходов нет.
- Diff тестов: нет удалений/`[Ignore]`/skip/ослаблений; согласованное изменение 44→36; новые тесты содержательные; красный прогон `20261218-000315` падает по существу (17/7/10).
- Tier: `SquadHudPerfPlayModeTests` — `[Category("Long")]` по замеру >15 с; до `D-03` full gate запускает все тесты; карантина нет.
- Чистота: отладочных логов в реализации нет; незакоммиченных изменений вне области пакета нет; индексированных изменений нет.
- Полный gate: EditMode `20261218-010102` 815/815; PlayMode 340/337/3 — три падения вне HUD (`D-06`), подтверждены на baseline-коде без изменений HUD (`20261218-022431`); все HUD/перф-тесты зелёные. Владелец 2026-12-18 принял полный gate закрытым (`ADR-0007`).

## Не проверено на момент ревью

- Ручная приёмка human-only (визуал/контраст/читаемость/глифы/разрешения/ввод/пауза/U-редактор/скриншоты).
- `Tools/check-docs.ps1` после добавления документов (запускается автором после записи; результат — в `_Docs/CURRENT_STATE.md`/`_Docs/SESSION_LOG.md`).
- `D-06` (стабилизация/карантин предсуществующих PlayMode-флейков) — отдельный пакет по возврату владельца.
