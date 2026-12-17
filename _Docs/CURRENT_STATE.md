**Обновлено:** 2026-12-17
**Ветка / HEAD:** `main` / `d456edc4` (+ незакоммиченный review-fix по пакету `219d079d`; коммитится этим пакетом)
**Активный план:** пакет «универсальная поза юнита» (`219d079d`) и его review-fix закрыты: ревью `PASS`, полный gate `TestResults/gate/20261217-201103/` завершён (EditMode 815/813 — только `D-02`, PlayMode 328/328). Проектные планы — `_Docs/plans/Roadmap_2026-12-12.md`, `BaseCamp_Profile_Concept_Plan_2026-12-14.md`, `FreeFly_Camera_Rework_Plan_2026-12-14.md`, `Weapon_Range_Report_System_Plan_2026-12-14.md`.

## Сделано и доказано
- Ревью `219d079d` (`_Docs/reviews/PoseFix-review.md`): первый проход `NEEDS_WORK` (blocker `StartReady` не доведён до production; major — баг прерывания перехода и аллокации/нет idle-доказательства; minor — покрытие/мёртвые поля); повторный проход `PASS`.
- `ADR-0004`: `StartReady` = боевая готовность спавна (armed + `true` → `HipFire`, armed + `false`/без оружия → мирная `NotReady`). Боевые спавнеры (`CombatTestArenaSpawner`, `EnemyAITestArenaController`, `PerfBenchRunner`) передают `true`; в `SampleScene.unity` 16 armed-записей (`Player-01..05`, `Tune-*`, `Enemy-01..05`) переведены на `m_StartReady: 1`; гражданские, лагерь, подготовка миссии, невооружённые шаблоны и легаси `EnemyUnitSetup` остались `false`.
- `UnitAnimatorWeaponMode.IsAnimatorAtOrTransitioningToTarget` при активном переходе сравнивает цель с `GetNextAnimatorStateInfo(0)`: возврат desired к исходному стейту во время `A → B` сразу перенаправляет crossfade. Красный `20261217-195238` → зелёный `195327`.
- `UnitPoseResolver` переведён на предвычисленные `PoseRoute` (строки + хэши), `UnitAnimatorWeaponMode` использует готовые хэши/листья и не аллоцирует на переходах; добавлен `CrossFadeRequestCount`; удалены мёртвые поля `UnitBasePoseDecision`.
- Аллокации: красный `UnitPoseResolverTests.ResolveBasePose_RepeatedInputs_DoesNotAllocate` `20261217-195828` (94 208 B) → зелёный `195942`/`200256` (0 B). PlayMode `UnitAnimatorWeaponModePerformanceTests` (`200317`, `200428`): 60 idle-кадров без crossfade, 1000 idle-replay 0 B и 0 crossfade, 200 переходов → `requests=100`, `allocated=0 B`. Записи в `_Docs/PERF_LOG.md`.
- Покрытие: `UnitPoseResolverTests` 23 → 47 кейсов (`ResolveWeaponMode`, `Prone`, `WeaponReady`-ветки, `ShowsWeaponHold`, хэши, аллокации); в `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` добавлены ранние проверки re-snap, `OnEnable`-сохранение `NotReady`, `ApplySpawnPose(true)` → `HipFire`. Точечные прогоны: EditMode `20261217-200256` 47/47; PlayMode `20261217-200317` 26/26, `20261217-200428` 2/2.
- Промежуточный полный EditMode до правок (`20261217-193734/editmode.xml`): 791/789/2 failed (`D-02`), PlayMode остановлен до правок.
- **Финальный полный gate** `Tools/gate.ps1 -BaseRef "219d079d^"` → `TestResults/gate/20261217-201103/summary.json`: EditMode 815 total / 813 passed / 2 failed (`D-02`) / 0 skipped; PlayMode 328 total / 328 passed / 0 failed / 0 skipped (включая `ManualBoltCycle_Crouch_UsesPresentationCrossFades` в этом прогоне); `testsDecreased=false`; новых падений нет. В `playmode.log`: `[PosePerf] transitions=200 requests=100 allocated=0 B`, `[PosePerf] idle replays=1000 allocated=0 B crossfades=0`.
- `Tools/check-docs.ps1`: OK (61 файл, 286 ссылок).

## В работе / не проверено
- `D-02` (исходные падения baseline: 2 EditMode + флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades` в PlayMode) остаётся открытым; не входит в пакет. В финальном PlayMode-прогоне флейк прошёл (328/328).
- Ручная визуальная приёмка SampleScene/CombatArena/лагеря/подготовки миссии, стрельбы и сидячих поз не выполнялась (human-only).
- В рабочем дереве есть не относящиеся к пакету модификации `Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorBuildSettings.asset` (line-ending/stat без контентного диффа) — не трогать и не коммитить.
- Старые точечные артефакты `191508`/`191652` из первого handoff в рабочей копии отсутствуют.

## Следующие 3 шага
1. Закоммитить и запушить review-fix пакет (только относящиеся к нему файлы; см. `_Docs/reports/PoseFix-ReviewFix-Report.md`).
2. Отдельным пакетом закрыть `D-02`: семантика `PerceptionRevision`/коалесинга звука (`SoundConfidenceDecay...` — тест ждёт немедленного revision-бампа после `ApplySyntheticSound`, а `OnSoundEventsApplied` намеренно коалесит `ContactsChanged` до 4 Гц тика; нужно решение владельца, если это смена контракта), дубль `head.item.helmet.kevlar_1` в `EquipmentTemplateLibrary.asset` (24 одинаковых head-entry id вместо `<templateId>.head.<itemId>`), флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades` (не ослаблять тест).
3. После `D-02` — следующий блок `Roadmap_2026-12-12.md` (блок 3 «Юниты в узких местах» или приоритет владельца).

## Известные ловушки
- `GC.GetAllocatedBytesForCurrentThread()` в Unity batch Mono возвращает 0 даже после `new byte[4096]`; для аллокационных проверок использовать `GC.GetTotalMemory(false)` с прогревом вокруг синхронного цикла (как в `UnitPoseResolverTests`/`UnitAnimatorWeaponModePerformanceTests`).
- `TestContext.Progress.WriteLine` не попадает в batch-лог EditMode/PlayMode; для видимых в логе метрик тест пишет `UnityEngine.Debug.Log` (`[PosePerf]`).
- `IsAnimatorAtOrTransitioningToTarget` во время `IsInTransition(0)` должен сравнивать цель с `GetNextAnimatorStateInfo(0)`, иначе возврат к исходному стейту пропускается до конца перехода.
- `UnitPoseResolver.ResolveBasePose` не должен строить строки/хэши на каждом вызове: маршруты предвычислены в `PoseRoute`; `UnitBasePoseDecision` отдаёт `QualifiedPathHash`/`LeafHash`.
- `StartReady=false` для armed — мирная `NotReady`; боевые спавнеры/тестовые арены и armed-записи `SampleScene` должны передавать `true`; лагерь/подготовка/гражданские — `false`; сценовое принуждение позы не возвращать.
- Новые файлы тестов в `Assets/_Tests/PlayMode` требуют коммита вместе с `.meta` (Unity генерирует при импорте).
- Полный PlayMode gate долгий (~54 мин) и пишет большой XML/лог; запускать в фоне, не прерывать; при открытом Unity Editor gate падает без XML.

## Последний gate
- Полный `TestResults/gate/20261217-201103/summary.json`: EditMode 815 / 813 passed / 2 failed (`D-02`), skipped 0; PlayMode 328 / 328 passed / 0 failed / 0 skipped; `testsDecreased=false`.
- Точечные после правок: EditMode `20261217-200256` 47/47; PlayMode `20261217-200317` 26/26, `20261217-200428` 2/2.
- Предыдущий промежуточный полный EditMode на `219d079d`: `20261217-193734` — 791/789/2 failed (`D-02`), PlayMode остановлен до правок.
