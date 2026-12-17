**Обновлено:** 2026-12-17
**Ветка / HEAD:** `main` / `b31b4801` (+ D-02 пакет закоммичен этим пакетом; предыдущие: `f88ba13a`, `df9ae11e`, `219d079d`)
**Активный план:** `D-02` выполнен и закрыт: правки, точечные прогоны, независимое ревью (`PASS`) и полный зелёный gate `TestResults/gate/20261217-211243/` (EditMode 815/815, PlayMode 328/328, skipped 0, `success=true`). `Q-02` закрыт вариантом C. Проектные планы — `_Docs/plans/Roadmap_2026-12-12.md`, `BaseCamp_Profile_Concept_Plan_2026-12-14.md`, `FreeFly_Camera_Rework_Plan_2026-12-14.md`, `Weapon_Range_Report_System_Plan_2026-12-14.md`.

## Сделано и доказано
- `EquipmentTemplateLibrary.asset`: 24 повторявшихся head-ID `head.item.helmet.kevlar_1` заменены на уникальные `<templateId>.head.item.helmet.kevlar_1`; шаблонов по-прежнему 24. Красный `20261217-204944` (9/7/2) → зелёный `20261217-205040` (6/6); в полном gate `20261217-211243` EditMode 815/815.
- Звук (`ADR-0005`, `Q-02` → C): продакшн-код `DetectionProcessor` не менялся, звуковые события по-прежнему коалесятся до maintenance-тика 4 Гц; ревизия и `ContactsChanged` растут при рассылке. Тест `SoundConfidenceDecay...` проверяет: до/сразу после звука ревизия и счётчик событий не меняются, `Advance(0f, 0f)` даёт `+1`/`1`, затухание — без изменений, истечение — `+1`/`2` (ловит отвергнутые A и B). Артефакт `20261217-211115` (9/9); `Q-02` закрыт.
- Флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades`: причина — проверка `IsInTransition` после целого кадра могла не застать переход 0.14/0.22 с при длинном кадре; crossfade в коде корректен. Тест замораживает `Time.timeScale = 0f` на один кадр перед проверкой входа и выхода, `SetUp`/`TearDown` сбрасывают масштаб в 1; ассерты и диагностика усилены. Mutation-check с подменой crossfade на `Animator.Play` — красный `20261217-210246` (0/2), после возврата кода зелёный `20261217-210338` (2/2); серия 8/8 зелёных.
- Независимое ревью `_Docs/reviews/D02-review.md`: первый проход `NEEDS_WORK` (тест звука не проверял ревизию до/после звука), после усиления — `PASS`. Отчёт — `_Docs/reports/D02-Fix-Report.md`.
- `Tools/check-docs.ps1`: OK (см. вывод после обновления журналов).

## В работе / не проверено
- Ручная визуальная приёмка: анимация ручного затвора в приседе в SampleScene и звуковое оповещение в бою — human-only.
- В рабочем дереве есть не относящиеся к пакету модификации `Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorBuildSettings.asset` (line-ending/stat без контентного диффа) — не трогать и не коммитить.
- Старые точечные артефакты `191508`/`191652` из первого handoff в рабочей копии отсутствуют.

## Следующие 3 шага
1. Закоммитить и запушить D-02 пакет (ассет, два теста, отчёты/ревью/ADR/OPEN_ITEMS/журналы; без посторонних файлов).
2. Следующий блок `Roadmap_2026-12-12.md` — по умолчанию блок 3 «Юниты в узких местах» (проходы без застреваний, укрытия, выглядывание, помещения, строй, секторы); разбить на малые пакеты с AC/тестами/gate; при другом приоритете владельца — по его выбору.
3. Перед блоком 5 (LOD/оптимизация) получить цифры `Q-01` и стресс-сценарий `D-01`.

## Известные ловушки
- `GC.GetAllocatedBytesForCurrentThread()` в Unity batch Mono возвращает 0 даже после `new byte[4096]`; для аллокационных проверок использовать `GC.GetTotalMemory(false)` с прогревом вокруг синхронного цикла.
- `TestContext.Progress.WriteLine` не попадает в batch-лог EditMode/PlayMode; для видимых в логе метрик тест пишет `UnityEngine.Debug.Log` (`[PosePerf]`).
- `UnitPoseResolver.ResolveBasePose` не должен строить строки/хэши на каждом вызове: маршруты предвычислены в `PoseRoute`; `UnitBasePoseDecision` отдаёт `QualifiedPathHash`/`LeafHash`.
- `UnitAnimatorWeaponMode.IsAnimatorAtOrTransitioningToTarget` при `IsInTransition(0)` сравнивает цель с `GetNextAnimatorStateInfo(0)`, иначе возврат к исходному стейту пропускается до конца перехода.
- `StartReady=false` для armed — мирная `NotReady`; боевые спавнеры и armed-записи `SampleScene` используют `true`, лагерь/подготовка/гражданские — `false`; сценовое принуждение позы не возвращать.
- Звуковые события коалесятся до maintenance-тика (`ADR-0005`): не инкрементить `PerceptionRevision` в `MarkContactsChanged` и не возвращать немедленный `RaiseContactsChanged` в `OnSoundEventsApplied` без пересмотра контракта (иначе ломается `Q-02`/тест). Звуковой тест обязан проверять ревизию/счётчик до и после применения звука и после планового тика.
- В PlayMode-тестах перехода нельзя проверять `Animator.IsInTransition` после произвольного целого кадра при коротком crossfade: для детерминированной проверки замораживать `Time.timeScale = 0f` на один кадр и обязательно сбрасывать в `1f` в `SetUp`/`TearDown`.
- `EquipmentTemplateLibrary.asset`: ID записей должны быть уникальны по всей библиотеке (формат `<templateId>.<slot>.<itemId>`); не возвращать общий `head.item.helmet.kevlar_1`.
- Открытый Unity Editor блокирует `Tools/gate.ps1`; полный gate запускать в фоне, не прерывать, перед запуском закрыть Editor.

## Последний gate
- Полный `TestResults/gate/20261217-211243/summary.json`: EditMode 815 total / 815 passed / 0 failed / 0 skipped; PlayMode 328 / 328 / 0 / 0; `testsDecreased=false`; `success=true`.
- Точечные: EditMode `20261217-211115` 9/9; PlayMode `20261217-210338` 2/2 (после mutation-check `210246` 0/2).
- Предыдущий полный gate до `D-02`: `20261217-201103` — EditMode 815/813 (2 `D-02`), PlayMode 328/328.
