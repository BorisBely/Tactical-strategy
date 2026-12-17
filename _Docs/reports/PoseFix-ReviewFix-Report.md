# Отчёт: закрытие замечаний ревью пакета универсальной позы (`219d079d`)

**Состояние:** выполнен; правки, точечные тесты, повторное ревью (`PASS`) и полный `Tools/gate.ps1` (`TestResults/gate/20261217-201103/`) завершены. Остаются только исходные падения `D-02` (2 EditMode); PlayMode — 328/328.
**HEAD / baseline:** `d456edc4` на момент ревью; коммит пакета — `df9ae11e`; ревьюируемый пакет `219d079d`; `D-02` (5 исходных падений baseline) остаётся открытым.
**План и пункты контракта:** `_Docs/reviews/PoseFix-review.md` (первый проход `NEEDS_WORK`), `_Docs/reports/PoseFix-Handoff.md`, ADR-0004 в `_Docs/DECISIONS.md`.
**Изменённые файлы (рабочее дерево):**
- `Assets/_Scripts/Unit/CombatTestArenaSpawner.cs`, `Assets/_Scripts/Unit/TestArena/EnemyAITestArenaController.cs`, `Assets/_Scripts/Perf/PerfBenchRunner.cs`, `Assets/Scenes/SampleScene.unity`;
- `Assets/_Scripts/Unit/Presentation/UnitPoseResolver.cs`, `Assets/_Scripts/Unit/UnitAnimatorWeaponMode.cs`;
- `Assets/_Tests/EditMode/UnitPoseResolverTests.cs`, `Assets/_Tests/PlayMode/BaseCampLegacyIntegrationPlayModeTests.cs`, `Assets/_Tests/PlayMode/UnitAnimatorWeaponModePerformanceTests.cs` (+ `.meta`);
- `_Docs/reviews/PoseFix-review.md`, `_Docs/DECISIONS.md`, `_Docs/PERF_LOG.md`, `_Docs/reports/PoseFix-ReviewFix-Report.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/reports/PoseFix-Handoff.md`.

## Реализованное поведение

- **Контракт спавна (`ADR-0004`):** armed + `StartReady=true` → `HipFire`, armed + `StartReady=false` или без оружия → мирная `NotReady`. Боевые спавнеры (`CombatTestArenaSpawner`, `EnemyAITestArenaController`, `PerfBenchRunner`) передают `true`; armed-записи `SampleScene` (Player-01..05, Tune-* — 11 записей, Enemy-01..05 — 5 записей) получили `m_StartReady: 1`; гражданские (5 записей), лагерь, подготовка миссии и невооружённые шаблоны остаются с `false`. Сценовое принуждение позы не возвращалось.
- **Прерывание перехода:** `UnitAnimatorWeaponMode.IsAnimatorAtOrTransitioningToTarget` при активном переходе сравнивает цель с `GetNextAnimatorStateInfo(0)`, а не с текущим (исходным) стейтом. Возврат desired к исходному стейту во время `A → B` теперь запускает обратный/целевой crossfade сразу, не дожидаясь завершения перехода в `B`.
- **Hot-path без аллокаций:** `UnitPoseResolver` хранит предвычисленные маршруты (`SubStateMachine`, `Leaf`, `QualifiedPath`, `LeafHash`, `QualifiedPathHash`), `ResolveBasePose` не строит строки; `UnitAnimatorWeaponMode` использует готовые хэши, не вызывает `Animator.StringToHash`/`Substring` на переходах, не интерполирует debug-строку при выключенном `m_LogCrouchTransitions`; добавлен диагностический счётчик `CrossFadeRequestCount`. Мёртвые поля `UnitBasePoseDecision` (`Seated`, `WeaponMode`, `Stance`) удалены.

## Модель обновления и покой

- `UnitAnimatorWeaponMode.LateUpdate` — O(1)-сверка текущего ключа pose-входа (чтение параметров Animator, `GetCurrent...`/`GetNext...`), без поиска, пересборок и managed-аллокаций; при неизменном ключе и целевом стейте — ранний выход, crossfade не запрашивается. Покадровость обоснована непрерывностью анимации и тем, что параметры Animator (`WeaponReady`, `WeaponStandIdle`, `Stance`, `NavSpeed`, `LocomotionTier`, bool сиденья) пишут другие компоненты без событий в этот класс; ключ входа дешёвый и O(1).
- Покой доказан тестом `UnitAnimatorWeaponModePerformanceTests.SettledArmedUnit_IdleLateUpdates_DoNotRequestCrossFades`: 60 idle-кадров, `CrossFadeRequestCount` не меняется, состояние base layer стабильно; 1000 повторных `ReplayLocomotionIdleCrossfade` → 0 B прироста managed-heap и 0 crossfade.
- Переходы: 200 переключений `WeaponStandIdle` + `ReplayLocomotionIdleCrossfade` → `requests=100`, `allocated=0 B`.

## Таблица AC → доказательство

| ID | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| R1 | Контракт `StartReady` зафиксирован и доведён до боевых спавнеров/сцен; лагерь остаётся мирным | Код/сцена + ADR-0004 + `UnitPoseResolverTests` (спавн-поза), `BaseCampLegacyIntegrationPlayModeTests`, `WeaponEngagementPosePlayModeTests` | Точечные `20261217-200256` (47/47), `20261217-200317` (26/26); полный gate `20261217-201103`: EditMode 815/813 (2 `D-02`), PlayMode 328/328 | закрыто |
| R2 | Возврат desired к исходному стейту во время перехода немедленно перенаправляет crossfade | Красный прогон до фикса → зелёный после; усиленный тест `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` | Красный `TestResults/gate/20261217-195238` (1 failed: «kept transitioning to aim idle…»), зелёный `20261217-195327` (1/1), сводный `20261217-200317` (26/26), полный gate `20261217-201103` (PlayMode 328/328) | закрыто |
| R3 | Нет managed-аллокаций в resolver и на переходах позы; idle не плодит crossfade | `ResolveBasePose_RepeatedInputs_DoesNotAllocate` (1000 вызовов, `GC.GetTotalMemory(false)`), `UnitAnimatorWeaponModePerformanceTests` | красный `20261217-195828` (94 208 B, 1 failed) → зелёный `20261217-195942`/`200256` (0 B); PlayMode `20261217-200428`/`200317` и полный `20261217-201103` (0 B, idle crossfades=0); `PERF_LOG.md` | закрыто |
| R4 | Покрытие resolver и сохранение мирного состояния при re-enable | Добавлены тесты `ResolveWeaponMode`, `Prone` idle/locomotion, `WeaponReady`-ветки, `ShowsWeaponHold`, хэши; в BaseCamp-тест добавлены `OnEnable`-сохранение `NotReady` и `ApplySpawnPose(true)` → `HipFire` | `20261217-200256` (47/47), `20261217-200317` (26/26), полный gate `20261217-201103` | закрыто |
| R5 | Независимое повторное ревью и полный gate | Повторное ревью — `PASS`; полный gate — без новых падений (только `D-02` в EditMode), `testsDecreased=false` | `_Docs/reviews/PoseFix-review.md`; `TestResults/gate/20261217-201103/summary.json` | закрыто (кроме human-only приёмки) |

## Автотесты

- `Tools/gate.ps1 -EditModeOnly -Filter "UnitPoseResolverTests"` → `TestResults/gate/20261217-200256/summary.json`: 47/47 passed, skipped 0.
- `Tools/gate.ps1 -PlayModeOnly -Filter "BaseCampLegacyIntegrationPlayModeTests;UnitAnimatorWeaponModePerformanceTests;WeaponEngagementPosePlayModeTests"` → `TestResults/gate/20261217-200317/summary.json`: 26/26 passed, skipped 0.
- `Tools/gate.ps1 -PlayModeOnly -Filter "UnitAnimatorWeaponModePerformanceTests"` → `TestResults/gate/20261217-200428/summary.json`: 2/2 passed; в логе `[PosePerf] transitions=200 requests=100 allocated=0 B`, `idle replays=1000 allocated=0 B crossfades=0`.
- Красные прогоны: `20261217-195238` (дефект прерывания перехода), `20261217-195828` (94 208 B аллокаций resolver). Ошибка ожидания в новом тесте `20261217-200158` (Crouch Walk, `UseAim=true`) исправлена в тест-кейсе до фиксации зелёного `200256`.
- Diff тестов: добавлено — `UnitAnimatorWeaponModePerformanceTests.cs` (+`.meta`), 24 тест-кейса (23 → 47) в `UnitPoseResolverTests.cs` (аллокационный + покрытие resolver/ready-hand); изменено — `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` (ранние проверки re-snap, re-enable, `ApplySpawnPose(true)`); удалено — нет. Ассерты существующих тестов не ослаблялись.
- **Финальный полный gate:** `Tools/gate.ps1 -BaseRef "219d079d^"` → `TestResults/gate/20261217-201103/summary.json`: EditMode 815 total / 813 passed / 2 failed / 0 skipped (только `D-02`: `SoundConfidenceDecay...`, `TemplateLibrary_IdsAreUnique`), PlayMode 328 total / 328 passed / 0 failed / 0 skipped (включая `ManualBoltCycle_Crouch_UsesPresentationCrossFades` в этом прогоне), `testsDecreased=false`, `changedTestFiles` — 16 файлов (пакет `219d079d` + `a0ca58cc`). В `playmode.log`: `[PosePerf] transitions=200 requests=100 allocated=0 B`, `[PosePerf] idle replays=1000 allocated=0 B crossfades=0`.
- Промежуточный полный EditMode до правок (`TestResults/gate/20261217-193734/editmode.xml`, PlayMode тогда был остановлен): 791 total / 789 passed / 2 failed (`D-02`).

## Ревью

- Первый проход: `_Docs/reviews/PoseFix-review.md`, `NEEDS_WORK` (1 blocker, 2 major, 2 minor).
- Повторный проход: `PASS` (блокеры и major закрыты; остаточные minor по синхронизации журналов закрыты этим отчётом; полный gate приложен ниже).

## Не проверено

- Ручная визуальная приёмка боевых сцен (SampleScene/CombatArena/TestArena), стрельбы и сидячих поз — human-only.
- Исходные падения `D-02` не входят в пакет и остаются открытыми: 2 EditMode-падения + флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades` (в финальном прогоне PlayMode прошёл).
- Baseline по PlayMode-переходам отдельно не снимался: до фикса аллокации подтверждены красным EditMode-тестом resolver (94 208 B → 0 B), PlayMode-замер — подтверждение после фикса; см. `_Docs/PERF_LOG.md`.

## Gate

- Выполнен: `Tools/gate.ps1 -BaseRef "219d079d^"` → `TestResults/gate/20261217-201103/summary.json`; EditMode 815/813/2 failed (`D-02`), PlayMode 328/328/0 failed, skipped 0, `testsDecreased=false`.
