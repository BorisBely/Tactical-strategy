**Обновлено:** 2026-12-17
**Ветка / HEAD:** `main` / `98522df4` + docs/config пакет (коммит после проверки; изменения: политика тиров/приёмки, правила/команды/ревьюер, `opencode.json` git-права)
**Активный план:** документация по приёмке и тирам тестов обновлена (`ADR-0006`, `_Docs/process/TestTierPolicy.md`, DoD/шаблон отчёта/ревьюер/команды, `D-03`/`D-04`/`M-02`); механика тиров (`-Tier` в `Tools/gate.ps1`, карта `Tools/test-tiers.json`, разметка `[Category("Long")]`, пер-тир baseline) — следующий пакет `D-03`. `D-02` закрыт pulled-коммитом `5b682a3c` (+ `98522df4`).
**Последний полный gate:** 2026-12-17, commit `5b682a3c`, `TestResults/gate/20261217-211243/summary.json` (по `_Docs/reports/D02-Fix-Report.md`): EditMode 815/815, PlayMode 328/328, skipped 0, `success=true`; пакетов после full: 1/5 (текущий docs/config пакет, код/тесты не менялись).

## Сделано и доказано
- `git pull --ff-only`: `d456edc4..98522df4` (fast-forward); подтянуты фиксы `D-02`/позы, тесты `UnitAnimatorWeaponModePerformanceTests`, отчёты/ревью и зелёный полный gate `20261217-211243` (EditMode 815/815, PlayMode 328/328, skipped 0, `success=true`; `D-02`/`Q-02` закрыты).
- Создан `_Docs/process/TestTierPolicy.md`: принципы (тест не пропускается, меняется расписание), замер baseline, принятая Long-разметка (6 PlayMode-фикстур + 8 тестов ≥15 с; EditMode без Long; параметризованный `MagazineAndTubeWeapons` остаётся quick), quick/full/targeted, матрица запуска, механика раннера/карты/`summary.json`, каденция полного прогона 5 пакетов/коммитов, проверки ревьюера и аудита.
- `ADR-0006` в `_Docs/DECISIONS.md`; `D-03` (внедрение механики тиров), `D-04` (пилот/аудит), `M-02` (пилотные замеры) в `_Docs/OPEN_ITEMS.md`; до `D-03` в документах явно действует полный `Tools/gate.ps1`.
- Обновлены приёмка и роли: `AGENTS.md` (маршрут, цикл пакета, тесты/tier, ревью, шаблон `CURRENT_STATE`, DoD), `_Docs/process/PlanExecutionPolicy.md` (доказательства, целостность, ревью, шаблон отчёта, DoD), `.opencode/agents/reviewer.md`, `.opencode/commands/{gate,start,handoff,audit,review}.md`, `.opencode/rules.md`, `README.md`, `_Docs/README.md`, `_Docs/Metrics/README.md`, `_Docs/GLOSSARY.md`, `Tools/check-docs.ps1` (обязательный `_Docs/process/TestTierPolicy.md`).
- Git-права: в `opencode.json → permission.bash` добавлено `git *: allow` первым, сужающие `ask` для `reset`/`clean`/`restore`/`checkout --`/`stash`/`rebase`/force-push оставлены после; `git add/commit/pull/push` не спрашивают подтверждения. Для загрузки правил нужен перезапуск opencode.
- Отчёт: `_Docs/reports/TestTierDocs-Report.md`; `Tools/check-docs.ps1` — OK; `opencode.json` — валидный JSON.

## В работе / не проверено
- `D-03`: `Tools/gate.ps1` пока не поддерживает `-Tier quick|full`/авто-targeted, `Tools/test-tiers.json` не создан, тесты не размечены `[Category("Long")]`, пер-тир baseline не заведён — это следующий пакет.
- Тесты в этом docs/config пакете не запускались (изменены только документация/конфигурация; по политике тестовый gate не требуется).
- Перезапуск opencode для применения новых permission-правил — за владельцем.
- Ручная визуальная приёмка `D-02` (анимация затвора в приседе, звуковое оповещение) — human-only, остаётся открытой.

## Следующие 3 шага
1. Реализовать `D-03`: `-Tier quick|full` и авто-targeted в `Tools/gate.ps1`, `Tools/test-tiers.json`, разметка Long по `_Docs/process/TestTierPolicy.md`, пер-тир baseline/`lastFullGate`, проверки `quick + long == full`; доказать полным+quick+двумя quick+targeted и ревью.
2. После `D-03` — пилот 2–3 пакетов на quick (`M-02`), замер экономии/просрочек/срабатываний карты; через 3–5 пакетов — `/audit` (`D-04`).
3. Далее — следующий блок `_Docs/plans/Roadmap_2026-12-12.md` (по умолчанию блок 3 «Юниты в узких местах»; при другом приоритете владельца — по его выбору).

## Известные ловушки
- `opencode.json` читается при старте opencode и не перезагружается на лету: после изменения permission-правил нужен перезапуск.
- В `permission.bash` порядок правил важен: широкое `git *: allow` должно идти первым, сужающие `ask` для destructive-команд — после него (последнее совпавшее правило побеждает).
- `Tools/check-docs.ps1` проверяет существование всех упомянутых в документах путей `_Docs/...`; плановые документы/файлы нельзя упоминать как существующие до их создания.
- До завершения `D-03` действует полный `Tools/gate.ps1`; нельзя имитировать quick через `[Category("Long")]`, `[Ignore]` или пропуск тестов.
- `GC.GetAllocatedBytesForCurrentThread()` в Unity batch Mono возвращает 0 даже после `new byte[4096]`; для аллокационных проверок использовать `GC.GetTotalMemory(false)` с прогревом вокруг синхронного цикла.
- `TestContext.Progress.WriteLine` не попадает в batch-лог EditMode/PlayMode; для видимых в логе метрик тест пишет `UnityEngine.Debug.Log` (`[PosePerf]`).
- `UnitPoseResolver.ResolveBasePose` не должен строить строки/хэши на каждом вызове: маршруты предвычислены в `PoseRoute`; `UnitBasePoseDecision` отдаёт `QualifiedPathHash`/`LeafHash`.
- `UnitAnimatorWeaponMode.IsAnimatorAtOrTransitioningToTarget` при `IsInTransition(0)` сравнивает цель с `GetNextAnimatorStateInfo(0)`, иначе возврат к исходному стейту пропускается до конца перехода.
- `StartReady=false` для armed — мирная `NotReady`; боевые спавнеры и armed-записи `SampleScene` используют `true`, лагерь/подготовка/гражданские — `false`; сценовое принуждение позы не возвращать.
- Звуковые события коалесятся до maintenance-тика (`ADR-0005`): не инкрементить `PerceptionRevision` в `MarkContactsChanged` и не возвращать немедленный `RaiseContactsChanged` в `OnSoundEventsApplied` без пересмотра контракта (иначе ломается `Q-02`/тест).
- В PlayMode-тестах перехода нельзя проверять `Animator.IsInTransition` после произвольного целого кадра при коротком crossfade: для детерминированной проверки замораживать `Time.timeScale = 0f` на один кадр и обязательно сбрасывать в `1f` в `SetUp`/`TearDown`.
- `EquipmentTemplateLibrary.asset`: ID записей должны быть уникальны по всей библиотеке (формат `<templateId>.<slot>.<itemId>`); не возвращать общий `head.item.helmet.kevlar_1`.
- Открытый Unity Editor блокирует `Tools/gate.ps1`; полный gate запускать в фоне, не прерывать, перед запуском закрыть Editor.

## Последний gate
- Полный (по pulled-отчёту `D-02`, `5b682a3c`): `TestResults/gate/20261217-211243/summary.json` — EditMode 815 total / 815 passed / 0 failed / 0 skipped; PlayMode 328 / 328 / 0 / 0; `testsDecreased=false`; `success=true`. Локальная копия в `TestResults/gate/` (gitignored) в этой рабочей копии отсутствует.
- Текущий docs/config пакет: тестовый gate не запускался (только документация/конфигурация); `Tools/check-docs.ps1` — OK; `opencode.json` — валидный JSON.
