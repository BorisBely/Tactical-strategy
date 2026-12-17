**Обновлено:** 2026-12-17
**Ветка / HEAD:** `main` / `a0ca58cc` (код позы — `219d079d`; docs/handoff и процессный контур — `73ff851f`; правила git — `b976d490`; WIP владельца по BaseCamp/камере закоммичен — `a0ca58cc`)
**Активный план:** пакет «универсальная поза юнита» выполнен по коду (`219d079d`); полный gate после изменений не доведён до конца (PlayMode-прогон прерван по времени). Проектные планы — `_Docs/plans/Roadmap_2026-12-12.md`, `BaseCamp_Profile_Concept_Plan_2026-12-14.md`, `FreeFly_Camera_Rework_Plan_2026-12-14.md`, `Weapon_Range_Report_System_Plan_2026-12-14.md`.

## Сделано и доказано
- Универсальный выбор позы юнита: `UnitPoseResolver` (оружие/стойка/сидя/готовность → ветка и лист base layer, `WeaponStandIdle`, `WeaponHold`); `UnitAnimatorWeaponMode` переписан — самовосстанавливающийся снап base layer, сравнение по `fullPathHash`, повтор/прерывание перехода при смене экипировки/стойки/готовности.
- Поза спавна принадлежит юниту: `UnitWeaponReadyHandsLayer.ApplySpawnPose(bool startReady)` + `UnitFactionConfigurator` использует `UnitSpawnConfig.StartReady`; `ApplyEquipmentChangedPose` сохраняет peaceful/ready-состояние при смене экипировки; `ApplyDefaultEquippedPose` детерминирован; `ApplyPeacefulNotReadyToHierarchy` удалён, вызовы из `MissionPrepSquadSpawner`, `CampMissionPrepProfileBridge`, `CampRosterSpawner` убраны.
- `UnitEquippedWeaponPose` учитывает сидячее состояние через `UnitPoseResolver.ShowsWeaponHold` + `IsSeatedAnimatorState`.
- Тесты: добавлен `Assets/_Tests/EditMode/UnitPoseResolverTests.cs`; добавлена PlayMode-регрессия `CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition` в `Assets/_Tests/PlayMode/BaseCampLegacyIntegrationPlayModeTests.cs`.
- Проверки после финальной правки `OnEnable`:
  - `Tools/gate.ps1 -EditModeOnly -Filter "UnitPoseResolverTests;WeaponHoldStateMappingTests"` → `TestResults/gate/20261217-191508/summary.json`: **30/30 passed**, skipped 0, exit 0.
  - `Tools/gate.ps1 -PlayModeOnly -Filter "CampSpawnedArmedUnit_UsesArmedRelaxedIdle_AndReSnapsDuringTransition;WeaponEngagementPosePlayModeTests"` → `TestResults/gate/20261217-191652/summary.json`: **15/15 passed**, skipped 0, exit 0.
- Ранее в этой сессии проходили: `BaseCampLegacyIntegrationPlayModeTests` (10/10), `MissionPrepSquadBoardPlayModeTests` (48/48), `FastMoveReadyPlayModeTests` (30/30), `SquadCombatTests` (10/10), `FacingContinuityTests;FacingBoneMatrixDiagnosticsTests` (69/69), `WeaponEngagementPosePlayModeTests` (14/14), батч AI/Camp/Smoke (60/61, единственное падение — известный `ManualBoltCycle_Crouch_UsesPresentationCrossFades`).
- Процессный контур (`AGENTS.md`, `_Docs/`, `.opencode/`, `Tools/gate.ps1`, `Tools/check-docs.ps1`, `.gitignore`, перенос старых документации и исходников в `_Docs`) подготовлен к коммиту и включён в docs-коммит этой сессии; отчёт — `_Docs/reports/PoseFix-Handoff.md`.

## В работе / не проверено
- Полный `Tools/gate.ps1` после изменений позы не завершён (PlayMode ~54 мин; предыдущая попытка была прервана, `TestResults/gate/20261217-170706` без XML). Нужен полный прогон на чистом Editor.
- Известные падения baseline (`D-02`): EditMode `SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires`, `TemplateLibrary_IdsAreUnique` — не связаны с позой; PlayMode `ManualBoltCycle_Crouch_UsesPresentationCrossFades` — тайминг-флейк (в baseline падал `Tune-Bolt762x54R`, сейчас нестабильно падает на обоих вариантах; HighReady/LowReady в `SquadCombatTests` теперь проходят при helper `StartReady=false`).
- В `WeaponEngagementPosePlayModeTests`, `FastMoveReadyPlayModeTests`, `AIUnitPlayModeTestKit`, `CombatReactionTimingPlayModeTests`, `CoverTargetabilityTests`, `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `RocketLauncherAlignmentPlayModeTests`, `RocketLauncherReloadFirstShotPlayModeTests` тестовые хелперы переведены на `StartReady=true` для боевых юнитов (ассерты не менялись; изменение контракта спавна требует подтверждения/ревью владельца). `SquadCombatTests` helper оставлен `false`.
- Независимое ревью `reviewer` пакета `219d079d` не запускалось.
- WIP владельца по BaseCamp/камере (`Assets/Scenes/BaseCamp.unity`, `CampCinematicCameraController.cs`, `BaseCampSceneBuilder.cs`, `BaseCampSceneTests.cs`, `CampCinematicCameraPlayModeTests.cs`) закоммичен отдельно (`a0ca58cc`) по команде владельца; отдельной проверки/ревью этого WIP не было.
- Правила git обновлены (`b976d490`): `git add/commit/pull/push` выполняются без запроса подтверждения; разрушительные git-команды по-прежнему требуют одобрения владельца.

## Следующие 3 шага
1. Закрыть Unity Editor и запустить полный `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/gate.ps1`; разобрать `summary.json`/XML; ожидаемо остаются только падения `D-02` (2 EditMode + `ManualBoltCycle` PlayMode); зафиксировать новый baseline/отчёт.
2. Разобрать `D-02` отдельным пакетом: два EditMode-падения (данные/тайминг) и флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades`; не ослаблять тесты без решения владельца.
3. Провести `reviewer`-ревью `219d079d` (дифф тестов и логика resolver/sync), при необходимости — правки; затем продолжить планы из `_Docs/plans/`.

## Известные ловушки
- Открытый Unity Editor блокирует `Tools/gate.ps1` (`test result XML not found`); не запускать два PlayMode-прогона параллельно.
- `Tools/gate.ps1` поддерживает несколько фильтров через `;`: `-Filter "ClassA;ClassB"`.
- Полный PlayMode gate долгий (~54 мин) и пишет большой XML/лог; обрыв инструмента оставляет неполный `TestResults/gate/<время>`.
- `UnitAnimatorWeaponMode` сравнивает `fullPathHash` (а не `shortNameHash`) — у `Stand_Relaxed_Idle` одинаковое имя в `Locomotion_Unarmed` и `Rifle_Standing`; не возвращать сравнение по shortName.
- `ApplyPeacefulNotReadyToHierarchy` удалён намеренно; не возвращать сценовое принуждение позы.
- `ManualBoltCycle_Crouch_UsesPresentationCrossFades` чувствителен к длительности кадра (`IsInTransition` после одного `yield return null`).

## Последний gate
- Точечные после финальной правки: EditMode `20261217-191508` — 30/30 passed, exit 0; PlayMode `20261217-191652` — 15/15 passed, exit 0.
- Полный EditMode до финальной правки `OnEnable`: `20261217-170424` — 791 total / 789 passed / 2 failed (`SoundConfidenceDecay...`, `TemplateLibrary_IdsAreUnique` — известный `D-02`), skipped 0.
- Полный PlayMode после изменений не завершён; последний базовый полный прогон — `TestResults/gate/20261217-133653`.
