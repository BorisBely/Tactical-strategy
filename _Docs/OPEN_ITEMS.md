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
| Q-02 | open | Контракт `PerceptionRevision` для коалесцируемых звуковых событий (`D-02`): `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` добавлен в `ea587000` вместе с коалесингом `OnSoundEventsApplied` («Coalesce them into the 4 Hz maintenance raise»). Тест ожидает, что после `ApplySyntheticSound` ревизия уже отражает изменение (снимается `revision` до `Advance`), первый `Advance(0.25)` её не меняет, а истечение срока звукового свидетельства даёт `revision+1`; текущая реализация откладывает `RaiseContactsChanged`/инкремент ревизии до `Advance`, поэтому падает `Expected 0, But was 1` | `DetectionProcessor.cs:953-1061,1621-1640`; `DetectionProcessorChangeSemanticsTests.cs:30-47`; `_Docs/plans/archive/UnitOptimization_Plan.md:215` | Владелец выбирает: (A) ревизия растёт сразу при `MarkContactsChanged`/логическом изменении, а событие `ContactsChanged` остаётся коалесцированным (затрагивает `AIPerceptionSensor`, который читает ревизию в `LateUpdate`); (B) вернуть немедленный raise для звука (ломает коалесинг 4 Гц); (C) признать тест устаревшим и с одобрения владельца обновить его ожидания под коалесинг. До решения `D-02` по звуку не менять |

## Отложенное

| ID | Статус | Что отложено | Причина | Условие возврата |
|---|---|---|---|---|
| D-01 | open | Отдельные скрипты стресс/перф-прогонов (аналог `Tools/run-*.ps1` из voxel-проекта) | Сейчас есть `Tools/gate.ps1` (включая `-Filter`) и перф-тесты проекта; воспроизводимого стресс-сценария с фиксированной конфигурацией и бюджетом пока нет | Старт блока 5 дорожной карты (LOD/оптимизация, замеры «до/после») или появление согласованного стресс-сценария |
| D-02 | open | 5 исходных падений полного baseline gate `TestResults/gate/20261217-133653`: EditMode — `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` (Expected 0, But was 1), `EquipmentTemplateMigrationTests.TemplateLibrary_IdsAreUnique` (`Duplicate template entry id 'head.item.helmet.kevlar_1'`); PlayMode — `SampleSceneSmokeTest.ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Bolt762x54R")` (bolt snapped into different starting grip without a crossfade), `SquadCombatTests.HighReady_Idle_DoesNotUseAimLayer` (Expected <0.1, But was 1.0), `SquadCombatTests.LowReady_Idle_NoTarget_DoesNotUseAimLayer` (Expected <0.1, But was 1.0) | Исходное состояние `cc660f60` + WIP владельца; пакет внедрения процессного контура менял только документацию/конфигурацию/скрипты `Tools/`, тесты не ослаблялись (см. `_Docs/reports/ProcessSetup-Report.md`, `_Docs/Metrics/baseline/`) | Отдельный пакет разбора/исправления (или явное подтверждение владельцем, что падения ожидаемые) + зелёный полный gate; тесты не удалять/не пропускать/не ослаблять |

## Недостающие замеры

| ID | Статус | Что измерить | Зачем | Условие закрытия |
|---|---|---|---|---|
| M-01 | closed | Первый полный baseline gate (EditMode + PlayMode) на HEAD `cc660f60` + WIP владельца | Зафиксировать исходную точку для `testsDecreased` и DoD; сохранить baseline XML в `_Docs/Metrics/baseline/` | Закрыто 2026-12-17: `Tools/gate.ps1` → `TestResults/gate/20261217-133653/summary.json`: EditMode 768 total / 766 passed / 2 failed / 0 skipped, PlayMode 325 / 322 / 3 failed / 0 skipped; 5 падений — исходные (`D-02`), не связаны с пакетом документации; копии XML: `_Docs/Metrics/baseline/editmode.xml`, `_Docs/Metrics/baseline/playmode.xml`; сводка: `_Docs/Metrics/ProcessSetup/summary.json` |
