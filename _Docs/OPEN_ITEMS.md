# Открытые вопросы, отложенное и недостающие замеры

> Append + смена статуса. ID не переиспользуются. Закрытие: `closed` + ссылка на ADR/отчёт/коммит.
>
> - `Q-` — открытый вопрос, есть несколько трактовок (уровень A2 блокирует реализацию спорной части; A1 — допущение записано и принято владельцем).
> - `D-` — отложенная работа/долг, у которой есть причина и условие возврата.
> - `M-` — недостающий замер/доказательство (утверждение ещё не подтверждено измерением).

## Открытые вопросы

| ID | Статус | Вопрос | Где контекст | Что нужно решить |
|---|---|---|---|---|
| Q-01 | open | Точные целевые нагрузки и численные бюджеты производительности: максимум юнитов/отрядов/техники, сценарий стресса, frame p95/p99, управляемые аллокации на кадр | `_Docs/process/PerformancePolicy.md` §9; `AGENTS.md` §8 | Владелец фиксирует цифры; до этого действуют общие ориентиры: 60 FPS обычно, ≥30 FPS в стрессе, 0 managed-аллокаций и без LINQ/делегатов/замыканий в покадровых путях, контроль p95/p99/max |
| Q-02 | closed | Контракт `PerceptionRevision` для коалесцируемых звуковых событий (`D-02`) | `DetectionProcessor.cs:953-1061,1621-1640`; `DetectionProcessorChangeSemanticsTests.cs:30-47`; `_Docs/plans/archive/UnitOptimization_Plan.md:215` | Закрыто 2026-12-17: владелец выбрал вариант C — сохранить коалесинг звука до 4 Гц maintenance-тика; ревизия растёт при рассылке; тест явно делает плановый тик `Advance(0f, 0f)` и проверяет +1 при рассылке, неизменность при затухании и +1 при истечении; ADR-0005; тест также проверяет счётчик `ContactsChanged` (0 до тика, 1 после, 1 при затухании, 2 при истечении); артефакт `TestResults/gate/20261217-211115` 9/9 |

## Отложенное

| ID | Статус | Что отложено | Причина | Условие возврата |
|---|---|---|---|---|
| D-01 | open | Отдельные скрипты стресс/перф-прогонов (аналог `Tools/run-*.ps1` из voxel-проекта) | Сейчас есть `Tools/gate.ps1` (включая `-Filter`) и перф-тесты проекта; воспроизводимого стресс-сценария с фиксированной конфигурацией и бюджетом пока нет | Старт блока 5 дорожной карты (LOD/оптимизация, замеры «до/после») или появление согласованного стресс-сценария |
| D-02 | closed | 5 исходных падений полного baseline gate `TestResults/gate/20261217-133653`: EditMode — `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` (Expected 0, But was 1), `EquipmentTemplateMigrationTests.TemplateLibrary_IdsAreUnique` (`Duplicate template entry id 'head.item.helmet.kevlar_1'`); PlayMode — `SampleSceneSmokeTest.ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Bolt762x54R")` (bolt snapped into different starting grip without a crossfade), `SquadCombatTests.HighReady_Idle_DoesNotUseAimLayer` (Expected <0.1, But was 1.0), `SquadCombatTests.LowReady_Idle_NoTarget_DoesNotUseAimLayer` (Expected <0.1, But was 1.0) | Исходное состояние `cc660f60` + WIP владельца; пакет внедрения процессного контура менял только документацию/конфигурацию/скрипты `Tools/`, тесты не ослаблялись (см. `_Docs/reports/ProcessSetup-Report.md`, `_Docs/Metrics/baseline/`) | Закрыто 2026-12-17: `D-02` исправлен в пакете `_Docs/reports/D02-Fix-Report.md` (уникальные ID 24 head-записей в `EquipmentTemplateLibrary.asset`; звук — вариант C `ADR-0005`, тест проверяет коалесинг до/после планового тика и счётчик `ContactsChanged`; флейк затвора — детерминированная заморозка кадра в тесте, mutation-check с `Play` красный). Два `SquadCombatTests` зелёные после пакета позы `219d079d`. Полный gate `TestResults/gate/20261217-211243`: EditMode 815/815, PlayMode 328/328, skipped 0, `testsDecreased=false`, `success=true`; `Q-02` закрыт |
| D-03 | open | Внедрение механики тиров тестов: `-Tier quick|full` и авто-targeted в `Tools/gate.ps1`, карта `Tools/test-tiers.json`, разметка `[Category("Long")]` по `_Docs/process/TestTierPolicy.md`, пер-тир baseline/expected counts, проверки `quick + long == full`, `lastFullGate`/каденции 5, отчёт топ медленных неразмеченных | Решение и документация приняты (`ADR-0006`, `_Docs/process/TestTierPolicy.md`, `_Docs/reports/TestTierDocs-Report.md`); раннер/карта/разметка/проверки ещё не реализованы, до `D-03` действует полный `Tools/gate.ps1` | Пакет внедрения тиров с AC/тестами/артефактами: полный прогон даёт те же counts, quick — ожидаемые counts/время, два quick подряд без ложного `testsDecreased`, targeted Long и автозащита по карте/изменённым тестам проверены; ревью `PASS` |
| D-04 | open | Пилот и аудит тиров после `D-03`: 2–3 пакета на quick, замер экономии/просрочек full/срабатываний карты, аудит через 3–5 пакетов | Внедрение механики тиров ещё не завершено (`D-03`); пилот без работающего раннера невозможен | После `D-03` — пилот `M-02` и `/audit`, отчёт с фактами и решением о каденции/порогах |

## Недостающие замеры

| ID | Статус | Что измерить | Зачем | Условие закрытия |
|---|---|---|---|---|
| M-01 | closed | Первый полный baseline gate (EditMode + PlayMode) на HEAD `cc660f60` + WIP владельца | Зафиксировать исходную точку для `testsDecreased` и DoD; сохранить baseline XML в `_Docs/Metrics/baseline/` | Закрыто 2026-12-17: `Tools/gate.ps1` → `TestResults/gate/20261217-133653/summary.json`: EditMode 768 total / 766 passed / 2 failed / 0 skipped, PlayMode 325 / 322 / 3 failed / 0 skipped; 5 падений — исходные (`D-02`), не связаны с пакетом документации; копии XML: `_Docs/Metrics/baseline/editmode.xml`, `_Docs/Metrics/baseline/playmode.xml`; сводка: `_Docs/Metrics/ProcessSetup/summary.json` |
| M-02 | open | Пилотные замеры тиров после `D-03`: длительность `quick`/`full`, доля Long, экономия на пакет, число и причины targeted-срабатываний, просрочка каденции 5 пакетов/коммитов, топ медленных тестов без метки | Проверить амортизацию и отсутствие слепых зон на 2–3 реальных пакетах; основание для пересмотра порогов/каденции (`ADR-0006`) | После `D-03` и 2–3 пакетов на quick — таблица замеров в отчёте + вывод по каденции/порогам; через 3–5 пакетов — `/audit` |
