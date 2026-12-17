# Метрики и прогоны

**Назначение:** артефакты автотестов, замеров и профилирования. Здесь только фактические результаты и baseline — без перезаписи истории.

## Правила

1. **Baseline не перезаписывать.** Новый прогон — новый файл с датой/тегом или подпапкой; старые файлы не редактируются.
2. **Именование новых файлов:** `<пакет|этап>-<вид>-<описание>.<ext>`; для отчётов и сводок — `.txt`/`.json`/`.xml`.
3. **Условия замера фиксируются:** машина, Unity-версия/сборка, backend/графика, сцена, seed, конфиг, прогрев, число прогонов (см. `_Docs/process/PerformancePolicy.md`).
4. **Тяжёлые сырые файлы** (`*-profile.raw`) в `.gitignore` и в репозиторий не попадают; в git хранятся XML/сводки/ключевые JSONL.
5. **Правила сравнения:** baseline и after — одинаковый метод, одинаковые данные/машина/конфиг; сравнение — по медиане нескольких прогонов или A/B-парам; шум не считается улучшением.
6. **Результаты пакета** дублируются в отчёте (`_Docs/reports/`) и, для оптимизаций, в `_Docs/PERF_LOG.md`.
7. **Baseline gate:** XML полного прогона `Tools/gate.ps1` кладутся в `_Docs/Metrics/baseline/` (`editmode.xml` и `playmode.xml`); по ним скрипт проверяет падение числа тестов, если нет предыдущего `summary.json`. Baseline не перезаписывать при обычных пакетах; обновление — только осознанным решением. После внедрения тиров (`D-03`) для `quick` и `full` ведутся раздельные baseline/expected counts, сравнение `testsDecreased` идёт только с тем же tier (`_Docs/process/TestTierPolicy.md`).

## Канонические команды проекта

| Задача | Команда/инструмент | Примечание |
|---|---|---|
| Полный gate EditMode + PlayMode | `Tools/gate.ps1` | Последовательно, с разбором XML и `summary.json` в `TestResults/gate/<время>/` |
| Только EditMode / только PlayMode | `Tools/gate.ps1 -EditModeOnly` / `-PlayModeOnly` | Параллельно платформы не запускать |
| Фильтр по тестам | `Tools/gate.ps1 -Filter <шаблон/имя>` | Targeted-прогон без исключения `Long`; например, конкретный класс или тест |
| Тиры тестов (после `D-03`) | `Tools/gate.ps1 -Tier quick` / `Tools/gate.ps1 -Tier full` | `quick` исключает `Long`, `full` — default; правила и каденция — `_Docs/process/TestTierPolicy.md` |
| Проверка документации | `Tools/check-docs.ps1` | Ссылки, обязательные файлы, UTF-8/BOM, старые пути |
| Ручной запуск тестов | `Window → General → Test Runner` | EditMode и PlayMode последовательно |
| Перф- и диагностические тесты | `GroupFormationPerformanceTests`, `PerfDiagAllocTests`, `PerfDiagBucketTests` (EditMode); `CombatReactionMeasurementPlayModeTests`, `CombatReactionTimingPlayModeTests` (PlayMode) | Через `Tools/gate.ps1 -Filter`; условия и метрики фиксировать в перф-брифе |
| Офлайн-расчёты баланса | `Tools/*.py` (`combat_balance_model`, `weapon_range_catalog`, `recoil_balance_model`, `export_combat_balance_excel` и др.) | Вне Unity; результаты — в отчёт/план |

## Ключевые baseline и артефакты

| Что | Файлы |
|---|---|
| Baseline gate EditMode/PlayMode | `_Docs/Metrics/baseline/` (`editmode.xml`, `playmode.xml`) — исторический baseline 2026-12-17 (`20261217-133653`): EditMode 768 total / 766 passed / 2 failed, PlayMode 325 / 322 / 3 failed, skipped 0; 5 падений — исходные (`D-02`), закрыты пакетом `5b682a3c`; сводка — `_Docs/Metrics/ProcessSetup/summary.json` |
| Последний зелёный полный gate | 2026-12-17, `TestResults/gate/20261217-211243/summary.json`: EditMode 815/815, PlayMode 328/328, skipped 0, `success=true` (`D-02` закрыт; см. `_Docs/CURRENT_STATE.md`) |
| Артефакты пакетов | `TestResults/gate/<время>/summary.json` (gitignored); ключевые копии — в `_Docs/Metrics/<пакет>/` |
| Отчёты и выводы | `_Docs/reports/` |
