# Handoff: универсальная поза юнита (2026-12-17)

**Статус:** основная цель выполнена по коду и проверена точечными тестами; полный gate не доведён до конца, работа остановлена по команде владельца.

## Что сделано (коммит `219d079d`)

- Причина бага «вооружённый юнит стоит в позе безоружного»: при спавне пустого префаба `UnitAnimatorWeaponMode` запускал кроссфейд в `Locomotion_Unarmed.Stand_Relaxed_Idle`; после выдачи оружия в том же кадре снап в `Rifle_Standing` пропускался (`ShouldSkipLayerCrossFade` возвращал `true` при активном переходе, а `IsLayerState` ошибочно матчил состояние по `shortNameHash`), и повторной попытки не было.
- `Assets/_Scripts/Unit/Presentation/UnitPoseResolver.cs` — pure-resolver: оружие (`Unarmed/Rifle/Pistol`), стойка (`Standing/Crouch/Prone`), посадка (`IsVehicleDriving/IsVehicleGunner/IsStabilizedSleeping`), `WeaponStandIdle`/`WeaponReady`/движение/тир → `UnitBasePoseDecision` (ветка/лист base layer, qualified path) + спавн-поза и видимость `WeaponHold`.
- `Assets/_Scripts/Unit/UnitAnimatorWeaponMode.cs` — переписан: единый LateUpdate-конвейер, ключ состояния без аллокаций, путь строится только при изменении ключа, сравнение по `fullPathHash`, повтор/прерывание перехода при изменении состояния; `ReplayLocomotionIdleCrossfade()` сохранён как API.
- `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`: добавлен `ApplySpawnPose(bool startReady)` (armed + StartReady → Immediate HipFire; иначе peaceful NotReady), `ApplyEquipmentChangedPose` сохраняет peaceful/ready при смене экипировки, `ApplyDefaultEquippedPose` детерминирован, удалён `ApplyPeacefulNotReadyToHierarchy`; `OnEnable` сохраняет ранее peaceful состояние при повторном включении.
- `UnitFactionConfigurator` использует `UnitSpawnConfig.StartReady`; из `MissionPrepSquadSpawner`, `CampMissionPrepProfileBridge`, `CampRosterSpawner` удалены вызовы сценового принуждения позы.
- `UnitEquippedWeaponPose.ShouldShowWeaponHoldLayer` учитывает сидячее состояние через resolver.
- Тесты: `Assets/_Tests/EditMode/UnitPoseResolverTests.cs`; PlayMode-регрессия `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` в `BaseCampLegacyIntegrationPlayModeTests.cs`.

## Проверки

- `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/gate.ps1 -EditModeOnly -Filter "UnitPoseResolverTests;WeaponHoldStateMappingTests"` → `TestResults/gate/20261217-191508`: 30/30 passed, exit 0.
- `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/gate.ps1 -PlayModeOnly -Filter "CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition;WeaponEngagementPosePlayModeTests"` → `TestResults/gate/20261217-191652`: 15/15 passed, exit 0.
- Ранее проходили: `BaseCampLegacyIntegrationPlayModeTests` 10/10 (`154518`), `MissionPrepSquadBoardPlayModeTests` 48/48 (`155045`), `FastMoveReadyPlayModeTests` 30/30 (`153233`), `SquadCombatTests` 10/10 (`163559`), `FacingContinuityTests;FacingBoneMatrixDiagnosticsTests` 69/69 (`164214`), `WeaponEngagementPosePlayModeTests` 14/14 (`154050`/`191652`), AI/Camp/Smoke батч 60/61 (`182516`, единственное падение — `ManualBoltCycle`).
- Полный EditMode до финальной правки `OnEnable`: `TestResults/gate/20261217-170424` — 791 / 789 passed / 2 failed (оба — известный `D-02`: `SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires`, `TemplateLibrary_IdsAreUnique`).
- Полный PlayMode после изменений не завершён: попытка `170706` прервана по времени/инструменту (XML нет).

## Изменения в тестовых хелперах (проверить на ревью)

Для боевых тестов, которые раньше опирались на неявный armed-HipFire, `ConfigureLikeSpawner`/`CreatePlayerConfig` переведены на `StartReady=true`: `AIUnitPlayModeTestKit`, `CombatReactionTimingPlayModeTests`, `CoverTargetabilityTests`, `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `FastMoveReadyPlayModeTests`, `RocketLauncherAlignmentPlayModeTests`, `RocketLauncherReloadFirstShotPlayModeTests`, `WeaponEngagementPosePlayModeTests`. Ассерты не менялись; `SquadCombatTests` helper оставлен `StartReady=false` (так класс проходит полностью).

## Что осталось следующей сессии

1. Закрыть Unity Editor; запустить полный `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/gate.ps1` (EditMode → PlayMode последовательно, ~54 мин PlayMode). Проверить `summary.json`: должны отсутствовать регрессии; ожидаемые остатки — `D-02` (2 EditMode + `ManualBoltCycle`).
2. Отдельным пакетом разобрать `D-02`:
   - `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` (Expected 0, But was 1);
   - `EquipmentTemplateMigrationTests.TemplateLibrary_IdsAreUnique` (`Duplicate template entry id 'head.item.helmet.kevlar_1'`);
   - `SampleSceneSmokeTest.ManualBoltCycle_Crouch_UsesPresentationCrossFades` — timing-flaky: падает на `IsInTransition` после одного `yield return null`; в baseline падал `Tune-Bolt762x54R`, сейчас нестабильно падают оба варианта. Не ослаблять тест без решения владельца.
3. Прогнать `reviewer` по `219d079d` (особенно `UnitAnimatorWeaponMode`, `UnitWeaponReadyHandsLayer`, `UnitPoseResolver`, diff тестовых хелперов); при необходимости — правки.
4. WIP владельца по BaseCamp/камере (`Assets/Scenes/BaseCamp.unity`, `CampCinematicCameraController.cs`, `BaseCampSceneBuilder.cs`, `BaseCampSceneTests.cs`, `CampCinematicCameraPlayModeTests.cs`) закоммичен отдельным коммитом `a0ca58cc` по команде владельца; не откатывать без его команды.

## Полезные детали

- `UnitBasePoseInput`/`UnitBasePoseDecision` — обычные struct; ключ `ComputeBasePoseKey` пакует поля в `long`; `ResolveBasePose` возвращает `QualifiedPath = null` при `Seated=true`.
- В `UnitAnimatorWeaponMode` нельзя возвращать матчинг состояния по `shortNameHash`: `Stand_Relaxed_Idle` дублируется в `Locomotion_Unarmed` и `Rifle_Standing`.
- `UnitWeaponReadyHandsLayer.ApplySpawnPose` применяет позу немедленно (`m_EquippedWeaponPose?.ApplyImmediateFromEquipment()`), чтобы спавн не давал ложный бленд из NotReady в HipFire.
- Не возвращать `ApplyPeacefulNotReadyToHierarchy` и сценовые вызовы позы.

## Статус после review-fix (2026-12-17)

Пакет `219d079d` прошёл независимое ревью: первый проход `NEEDS_WORK`, после правок — `PASS` (см. `_Docs/reviews/PoseFix-review.md`). Закрыты: контракт `StartReady` (ADR-0004, production-спавнеры и armed-записи `SampleScene`), прерывание перехода при возврате к исходному стейту, аллокации/hot-path (`PoseRoute`, `CrossFadeRequestCount`, idle/alloc-тесты, `PERF_LOG.md`), покрытие resolver и мёртвые поля. Детали, красные/зелёные прогоны и финальный gate — в `_Docs/reports/PoseFix-ReviewFix-Report.md` и `_Docs/CURRENT_STATE.md`.
