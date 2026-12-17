# Patrol Garbage + Tuner Cleanup Plan — 2026-12-03

## Решение

AI-уровень `ReadinessState.Patrol` остаётся. Убираем только мусор: `HoldNotReadyPatrol`, debug-кнопку «Patrol» и `UnitEquippedWeaponPoseRuntimeTuner` (вместе с `NotReadyPatrol`). AI, стрельба и позы не меняются.

## 1. Удалить `HoldNotReadyPatrol`

- `Assets/_Scripts/Inventory/WeaponPose/HandIkState.cs:8` — удалить поле `HoldNotReadyPatrol` (в `Pick()` оно не используется).
- `Assets/_Scripts/Inventory/WeaponGripRig.cs`:
  - константа `HoldNotReadyPatrolName` (:22);
  - поля `m_StandingHoldNotReadyPatrol`, `m_CrouchHoldNotReadyPatrol`, `m_VehicleHoldNotReadyPatrol` (:36, :45, :54);
  - присваивания в `BuildCache` (:92, :104, :116);
  - fallback-блоки миграции (:196-197, :211-212, :226-227);
  - вызовы `WireNamedSlot(..., HoldNotReadyPatrolName, ...)` (:265-267).
  - Оставить `HoldNotReady`, `WireNamedSlot` (он ещё нужен для `HipFireWalk`/`HipFireCrouchWalk`) и остальную миграцию.
- `Assets/_Scripts/UI/ActionPanelController.cs:438` — удалить debug-запись `"Patrol"`.
- `Assets/_Scripts/UI/ActionPanelController.cs:915-916` — удалить метод `OnClickDebugNotReadyPatrol`.
- Обновить комментарии: `UnitAnimatorWeaponMode.cs:16`, `RtsUnitSelectionManager.cs:17` — убрать упоминание `NotReadyPatrol`.
- В 21 prefab остались пустые поля `m_*HoldNotReadyPatrol: {fileID: 0}`. YAML не трогаем: значения null, Unity отбросит их при следующем сохранении. Ручная чистка префабов здесь рискованнее пользы.

## 2. Удалить устаревший тюнер

- Удалить `Assets/_Scripts/Inventory/UnitEquippedWeaponPoseRuntimeTuner.cs` и `.meta`.
- Вычистить ссылки в 9 скриптах:
  1. `Inventory/AnimatorHandIk.cs` — поле, resolve, ветки `IsTuningActive` / `ForcedReadyBlend01` / `ActiveWeaponPoseState` / `ActivePosture`, `ShouldDisableAllHandIkForTuning`.
  2. `Inventory/WeaponPose/WeaponGripResolver.cs` — поле, подписка/отписка `TuningModeChanged`, `HandleTunerModeChanged`, resolve.
  3. `Inventory/UnitWeaponAiming.cs` — поле, resolve, `IsRuntimePoseTuningActive`, `IsRocketLauncherIkTuningActive`; убрать `rocketLauncherTuningAimPose` из условия (сейчас всегда false, поведение не меняется).
  4. `Shooting/UnitWeaponRecoil.cs` — поле, resolve, `IsRuntimePoseTuningActive` и два guard-возврата.
  5. `Unit/UnitAnimatorWeaponMode.cs` — поле, resolve, `IsTunerHipFireWalkBody`, `ShouldFreezeTunerWalkAnimator`, tuner-проверки в snap-методах. Остальную hip-walk логику не трогать.
  6. `Unit/UnitNavLocomotionDriver.cs` — удалить `TryGetComponent<UnitEquippedWeaponPoseRuntimeTuner>` и freeze-ветку.
  7. `Unit/UnitWeaponReadyHandsLayer.cs` — поле, resolve, freeze-guard в `ShouldReplayBaseLayerForPoseChange`, tuner-ветку в `ResolveStandIdlePoseSource`.
  8. `Unit/RtsUnitMember.cs` — поля `m_WeaponPoseTuner` / `m_TriedResolveWeaponPoseTuner` и freeze-ветку в `ApplyAnimatorSpeedVariation`.
  9. `Unit/RocketLaunchers/UnitRocketLauncherOrderController.cs`:
     - убрать tuner-условия из `ShouldDriveWeaponPose` / `ShouldUseLeftHandIk`;
     - удалить `ShouldMaintainTuningAimAnimation`, `LateUpdate`, `MaintainTuningAimAnimation`;
     - удалить ожидание тюнера в `ReloadOnlyRoutine` / `OrderRoutine` и `TuningHoldRoutine`;
     - удалить неиспользуемый `TryHoldForTuning` + `TryFindLauncherForTuning` + `EnsureLauncherLoadedForTuning` (вызовов нет);
     - удалить `_holdForTuning`/`m_HoldForTuning`;
     - в `SpawnHandLauncherVisual` всегда вызывать `m_EquippedWeaponPose?.ApplyImmediateFromEquipment()`.
- `Inventory/WeaponPose/UnitHandIkModeResolver.cs` — удалить `Query.TunerHandsFrozen` и ветку `HandIkMode.Frozen`; `AnimatorHandIk` больше не заполняет это поле. Сам `HandIkMode.Frozen` можно оставить (на него есть защитные проверки).
- 23 пустых поля `m_RuntimeTuner: {fileID: 0}` в `Unit.prefab`, `SampleScene.unity`, `TestArena.unity` — YAML не трогаем, Unity уберёт при пересейве. Компонентов с этим скриптом в ассетах нет.

## 3. Что не трогаем

- `ReadinessState.Patrol`, `ReadinessMath`, `ReadinessPoseMath`, `ReadinessProfile`, HUD, AI — остаются как есть.
- `EnemyPatrolAI` — не относится к позам оружия.
- `WeaponPoseState` / `WeaponPoseMode` и боевые позы.
- Чистку HipFire из отдельного плана `HipFire_Ready_Cleanup_Plan_2026-12-03.md`.
- Префабы и сцены вручную.

## 4. Проверка, что ничего не сломалось

1. Поиск остатков — в `.cs` должно быть 0 совпадений:
   `UnitEquippedWeaponPoseRuntimeTuner`, `m_RuntimeTuner`, `TuningTarget`, `TuningPosture`, `IsTuningActive`, `ShouldFreezeWalkAnimator`, `ShouldDisableAllHandIk`, `ForcedReadyBlend01`, `ActiveWeaponPoseState`, `TuningModeChanged`, `TryHoldForTuning`, `HoldNotReadyPatrol`, `OnClickDebugNotReadyPatrol`, `NotReadyPatrol`.
2. Компиляция + EditMode-тесты батчем:
   ```
   & "D:\Programs\Unity Hub\6000.5.7f1\Editor\Unity.exe" -batchmode -nographics ^
     -projectPath "D:\UnityProjects\My project 001" ^
     -runTests -testPlatform EditMode -assemblyNames _Scripts.Tests.EditMode ^
     -testResults "TestResults-tuner-cleanup.xml" -logFile "UnityTest-tuner-cleanup.log"
   ```
   Особое внимание: `WeaponHoldStateMappingTests`, `PoseBlendRestartTests`.
3. PlayMode smoke:
   ```
   -runTests -testPlatform PlayMode -assemblyNames _Scripts.Tests.PlayMode
   ```
   Минимум `SampleSceneSmokeTest` и `SquadCombatTests`.
4. Ручная проверка в Play:
   - E-цикл: LowReady → HighReady → Aiming → HipFire → LowReady.
   - Ctrl+E: вход/выход из peaceful NotReady (выход в Aiming).
   - NotReady на ходьбе: левая рука держит, правая расслаблена.
   - Перезарядка, затвор, зарядка магазина — рука не залипает.
   - Гранатомёт: aim → fire → reload завершается, нет вечного «hold».
   - AI в спокойном состоянии по-прежнему показывает `Patrol` в HUD и поднимает оружие.
   - Панель действий: кнопка «Patrol» исчезла, остальные debug-кнопки на местах.

## 5. Безопасность изменений

Рабочее дерево уже содержит много несвязанных изменений, в том числе в этих же файлах. Поэтому:

- перед правкой каждого файла смотрим `git diff` по нему и удаляем только перечисленные блоки;
- ничего не откатываем и не коммитим без отдельной команды;
- YAML префабов/сцен не редактируем.
