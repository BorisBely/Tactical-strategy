# Ревью пакета `219d079d` — универсальная поза юнита

**Ревьюер:** субагент `general` в чистом контексте по правилам `.opencode/agents/reviewer.md` (read-only).
**Дата:** 2026-12-17.
**Предмет:** коммит `219d079d` (`feat(unit): resolve animator pose from weapon, stance and seat state`), HEAD на момент ревью `d456edc4`.
**Вердикт первого прохода:** `NEEDS_WORK`.

## Находки первого прохода

### blocker

1. **Скрытая смена контракта спавна (`StartReady`) без решения владельца; production-спавнеры не обновлены, тесты замаскировали различие.**
   - `UnitFactionConfigurator.cs:82-83` вызывает `ApplySpawnPose(m_RuntimeConfig.StartReady)`; `UnitWeaponReadyHandsLayer.cs:295-302` / `UnitPoseResolver.cs:71-77` трактуют armed + `StartReady=false` как peaceful `NotReady`, тогда как раньше `ApplyDefaultEquippedPose` давал armed `HipFire` независимо от `StartReady`.
   - Боевые спавнеры/сцены остались с `false`/`0`: `CombatTestArenaSpawner.cs:371-375`, `EnemyAITestArenaController.cs:222,249`, `PerfBenchRunner.cs:285`, `SampleScene.unity` (armed-записи `m_StartReady: 0`), `Unit.prefab:9749`.
   - Тестовые хелперы переведены на `StartReady=true` (9 файлов) при сохранении старых ожиданий (`WeaponEngagementPosePlayModeTests.cs:59` — `HipFire`), т.е. тесты перестали воспроизводить production-конфигурацию спавна.
   - Новая трактовка `StartReady` не зафиксирована в `DECISIONS.md`/`OPEN_ITEMS.md`.

### major

2. **Прерывание перехода при возврате к исходному состоянию не работает.**
   - `UnitAnimatorWeaponMode.cs:241-250`: `IsAnimatorAtOrTransitioningToTarget` возвращает `true` при `current.fullPathHash == target` даже во время `IsInTransition(0)`. При переходе `A → B` и новом desired `A` crossfade не запускается, аниматор доезжает в `B` и только следующим кадром возвращается в `A`.
   - Новый тест `BaseCampLegacyIntegrationPlayModeTests.cs:1037-1049` не ловит дефект: он ждёт завершения перехода и проверяет отсутствие `Aim` только после возврата в relaxed.

3. **Hot-path без обязательных доказательств модели обновления/перфа и с аллокациями на переходах.**
   - `UnitAnimatorWeaponMode.cs:125-129,149-176` — безусловный `LateUpdate` на каждом юните; нужны обоснование модели обновления, idle-доказательство и перф-данные (`PerformancePolicy.md` §1/§7).
   - Строковые аллокации на смене позы: `UnitPoseResolver.cs:132-133` (интерполяция qualified path), `UnitAnimatorWeaponMode.cs:193-194` (`Animator.StringToHash` по строке), `:228` (`LeafName` → `Substring`), `:230-235` (интерполяция debug-строки для crouch-листьев даже при выключенном `m_LogCrouchTransitions`).

### minor

4. **Не зафиксирован красный прогон до фикса и не сохранены артефакты точечных прогонов** (`PoseFix-Handoff.md:15-21`); документация обновлена отдельными коммитами, а не в коммите пакета.
5. **Покрытие/мёртвые поля resolver.** Нет тестов на `ResolveWeaponMode`/`ResolveWeaponModeValue`, `Prone` в idle/locomotion, `WeaponReady`-зависимые ветки, интеграцию `ShowsWeaponHold` с сидячим состоянием; поля `Seated`, `WeaponMode`, `Stance` в `UnitBasePoseDecision` нигде не читаются.

## Что не проверено на первом проходе

- Полный gate на момент ревью не завершён (PlayMode и `summary.json` ещё не готовы). Промежуточный EditMode-прогон `TestResults/gate/20261217-193734/editmode.xml`: 791 total / 789 passed / 2 failed (`SoundConfidenceDecay...`, `TemplateLibrary_IdsAreUnique` — известный `D-02`).
- Точечные прогоны из handoff недоступны в рабочей копии (каталоги `TestResults` отсутствуют); принимаются только как текст отчёта.
- Ручная/визуальная приёмка, перф-замеры и idle-проверка отсутствуют.

## Повторное ревью (после правок)

**Вердикт:** `PASS` (с оговоркой: полный gate после правок на момент повторного ревью ещё не завершён).

Закрыто:
- **blocker StartReady** — ADR-0004 фиксирует семантику; боевые спавнеры (`CombatTestArenaSpawner.cs:374`, `EnemyAITestArenaController.cs:222,249`, `PerfBenchRunner.cs:285`) передают `true`; в `SampleScene.unity` все 16 armed-записей (`Player-01..05`, `Tune-*`, `Enemy-01..05`) имеют `m_StartReady: 1`; гражданские, лагерь, подготовка миссии, невооружённые шаблоны и легаси `EnemyUnitSetup` остались `false`. Armed production-спавнеров с `false` не осталось.
- **major прерывание перехода** — `UnitAnimatorWeaponMode.cs:255-266` при активном переходе сравнивает цель с `GetNextAnimatorStateInfo(0)`; тест `BaseCampLegacyIntegrationPlayModeTests.cs:1037-1074` проверяет ранний re-snap, `OnEnable`-сохранение `NotReady` и `ApplySpawnPose(true)` → `HipFire`. Красный `20261217-195238`, зелёные `195327`, `200317`.
- **major hot-path** — предвычисленные маршруты `UnitPoseResolver`, готовые хэши/листья в `UnitAnimatorWeaponMode`, убраны `Substring`/`StringToHash` на переходах и debug-интерполяция при выключенном логе, добавлен `CrossFadeRequestCount`. Артефакты: красный `20261217-195828` (94 208 B) → зелёный `195942`/`200256` (0 B, 47/47), `200317` (26/26), `200428` (2/2; в логе transitions=200 requests=100 allocated=0 B, idle replays=1000 allocated=0 B crossfades=0); `PERF_LOG.md`.
- **minor покрытие/мёртвые поля** — добавлены тесты `ResolveWeaponMode`, `Prone`, `WeaponReady`-веток, `ShowsWeaponHold`, хэшей; удалены нечитаемые поля `UnitBasePoseDecision`. Ассерты существующих тестов не ослаблены.

Остаточные minor (закрываются синхронизацией документации в этом пакете):
1. `PoseFix-ReviewFix-Report.md` должен перечислять фактически изменённые журналы (`CURRENT_STATE.md`, `SESSION_LOG.md`, `PoseFix-Handoff.md`) и точное число добавленных тест-кейсов (24: 23 → 47).
2. `PERF_LOG.md` честно фиксирует, что baseline по PlayMode-переходам отдельно не снимался; baseline/after по аллокациям есть для EditMode-resolver (тот же метод, красный → зелёный), а PlayMode-замер — подтверждение после фикса.

Не проверено на момент повторного прохода:
- Полный `Tools/gate.ps1` после правок (запущен, артефакт ожидается `TestResults/gate/20261217-201103/`).
- Ручная визуальная приёмка SampleScene/CombatArena/лагеря/подготовки миссии.
- Модификации TMP fallback-ассета и `ProjectSettings/EditorBuildSettings.asset` (line-ending/stat без контентного диффа) к пакету не относятся и игнорируются.

## Закрытие

Правки по повторному ревью — см. `_Docs/reports/PoseFix-ReviewFix-Report.md`.

Финальный полный gate после правок: `TestResults/gate/20261217-201103/summary.json` — EditMode 815 total / 813 passed / 2 failed (`D-02`: `SoundConfidenceDecay...`, `TemplateLibrary_IdsAreUnique`), PlayMode 328/328 passed, skipped 0, `testsDecreased=false`; новых падений нет. В `playmode.log`: `[PosePerf] transitions=200 requests=100 allocated=0 B`, `[PosePerf] idle replays=1000 allocated=0 B crossfades=0`.
