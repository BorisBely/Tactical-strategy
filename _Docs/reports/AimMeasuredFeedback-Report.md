**Дата:** 2026-12-25
**Статус:** реализовано, targeted-тесты зелёные, ревью/документация — в этом пакете; ручная визуальная приёмка и полный gate не выполнялись (`D-20`).

## Проблема

При наведении живого юнита на цель визуал оружия выкручивался в кисти (вплоть до направления назад), особенно в движении, при наклоне и на высоких углах. Причина — запись `weaponRoot.localRotation` по `LookRotation` на цель поверх анимационного хвата, дополнительная коррекция в `AnimatorHandIk` и наведение корпуса/анимационного `AimPitchTorso` без обратной связи по фактическому стволу.

## Контракт

- **Оружие в кисти:** `weaponRoot.localRotation` — authored-инвариант на экране; при наведении не переписывается. Анимация (`Aim_Point_U90-D90`, `AimPitchTorso`, `WeaponHold`, `Base Layer`) задаёт только позу и хват. `AimPitchTorso` для инфантерии `Aiming`/`HipFire` отключён (weight 0, `AimTorsoPitch = 0`, `AimPitch = 0` в split-ветке).
- **Наведение:** `UnitWeaponAiming` в `Update` обновляет измеренное намерение/гейты и кэш видимости по кадру, в `LateUpdate` измеряет фактический ствол (`EquippedWeapon.AimForward`) после анимации/IK. `UnitSpineHorizontalAim` доворачивает корпус по ошибке ствола: `FromToRotation` с clamp yaw ±35°/pitch ±70°, распределение `Spine_01/02/03` (`Spine_01` 0.35, `Spine_02` 0.5 остатка, `Spine_03` остаток), наклон (`UnitSpineLean`) применяется до замера; прямое следование без временного сглаживания; pre-base костей восстанавливается, если Animator их не перезаписал (culling). `NaturalBarrelYawOffsetDegrees` вычитается в `UnitNavLocomotionDriver` (`CombatBarrel`).
- **Кисть:** только ограниченный shortest-arc residual на `Hand_R`: максимум 10°, минимум 2°, сглаживание 0.05 с; оружие в пальцах не скручивается. `ApplyWeaponVisualAimCorrection` из `AnimatorHandIk.OnAnimatorIK` удалён.
- **Гейты measured aim:** `Aiming`/`HipFire` с `CurrentPose`/`TargetPose` и fire-capable оружием; без reload/throw/magazine/stance/ragdoll/bolt-held/run/sprint/rocket/turret/facing-suppressed. Цель — frozen aim point из кэша `UnitWeaponAiming`; при `Aiming` без цели/capability наведение вдоль `transform.forward`. `Update`-путь учитывает `TryBeginAim`/интервальный троттлинг (`AimIntervalSeconds`); `LateUpdate`-путь замера спины/кисти выполняется каждый кадр при `AllowsAim` (Normal/Far), чтобы поза не мигала между троттлинг-кадрами; `VeryFar`, disabled и `PerformanceIsolation.DisableAnimationIk` сбрасывают measured state. Спина/кисть используют обновлённое состояние того же кадра (`RefreshMeasuredAimState` до fallback/замера).
- **Offscreen fallback:** если все рендереры невидимы и `Animator.cullingMode != AlwaysAnimate`, временно применяется старая look-at поправка к `weaponRoot.localRotation` (для barrel-gate/оффскрин-симуляции). На экране не применяется. Осознанный компромисс; вынесен в `D-20`.
- **Допуски гейтов не менялись:** Aiming 3° стоя / 8° в движении; crouch 9°/9°; HipFire 12°/16°; HipFire crouch 14°/18°; visual punch 0.35°; AimQuality-бюджеты 5°/5° (диагностика).

## Изменённые файлы

- `Assets/_Scripts/Inventory/UnitWeaponAiming.cs` — measured intent/гейты, `RefreshMeasuredAimState`, natural/post residual, bounded wrist residual, видимость по кадру, offscreen fallback, ragdoll guard; удалён on-screen twist оружия.
- `Assets/_Scripts/Unit/UnitSpineHorizontalAim.cs` — measured barrel feedback, clamped Q по `Spine_01/02/03`, lean-first, restore pre-base, `NaturalBarrelYawOffsetDegrees`, `IsAimSuppressedByFacingOrState`.
- `Assets/_Scripts/Unit/UnitNavLocomotionDriver.cs` — `CombatBarrel` учитывает `NaturalBarrelYawOffsetDegrees`.
- `Assets/_Scripts/Inventory/AnimatorHandIk.cs` — удалён IK-pass вызов коррекции и поле `m_WeaponAiming`.
- `Assets/_Tests/PlayMode/SquadCombatTests.cs` — новый `Aim_WeaponLocalInvariant_WithLean_AndBoundedWristResidual`; обновлены `AimSplitTorso_BarrelConverges_OnElevatedTarget`, `HipFire_UsesAimingSplitTorsoPitch`, `StationarySideTarget_TorsoTracksWithoutForcedPresentation`, `StationaryNormalLod_TorsoSmoothingDoesNotSkipFrames`; `SpawnFaceoff` — `AlwaysAnimate`.
- `Assets/_Tests/PlayMode/FacingContinuityTests.cs` — обновлены ожидания torso-слоёв; `SpawnArmed*` — `AlwaysAnimate`.
- `Tools/test-tiers.json` — expected PlayMode full 401→402, quick 225→226 (+1 новый тест).

## Проверки

- Targeted PlayMode (Unity batchmode под heavy lock):
  - `TestResults/gate/20261225-151107` — `SquadCombatTests;FacingContinuityTests`: 72/72 (11 + 61), 0 failed/skipped, long=61 — финальный прогон после minor-правок ревью.
  - `TestResults/gate/20261225-145109` — `SquadCombatTests` 11/11 (до minor-правок; ранее `143341` 11/11).
  - `TestResults/gate/20261225-143440` — aim/facing/reload/observation/WeaponEngagement/RunSprint/CoverPose/T8: 31/31.
  - `TestResults/gate/20261225-143726` — `RocketLauncher`/`WeaponHoldSuppression`/`SquadCombatTests`: 21/21.
  - `TestResults/gate/20261225-144318` — `FacingContinuityTests` 61/61 (после visibility-cache edit).
  - 0 failed/skipped во всех перечисленных прогонах.
- `Tools/check-docs.ps1`, `Tools/perf-audit.ps1 -Check` — см. итог пакета/`SESSION_LOG`.
- Не запускались: полный gate, EditMode, ручная визуальная приёмка, замеры CPU/alloc нового пути.

## Риски и открытые пункты

- `D-20`: ручная приёмка (наклон/присед/бег/высокие углы/цель за спиной), offscreen fallback на экране, политика Aiming/HipFire без цели, extreme elevation HipFire (wrist residual 10°), полный gate и перф-замеры.
- `MECH-POSE-02` в `_Docs/PERFORMANCE_AUDIT.md` обновлён описанием активного пути и помечен `stale` (новый замер не снимался); `D-20` учитывает пер-кадровый `LateUpdate`-путь и скан видимости.
- Ревью `PASS_WITH_MINOR` (blockers/majors нет); внесены minor-правки: `RefreshMeasuredAimState` до fallback в `LateUpdate` и guard `isActiveAndEnabled`/`PerformanceIsolation`, восстановление кисти на culled-кадрах по сохранённой применённой ротации, сброс measured bone pose при `VeryFar`, кэш `ResolveReferences` + общий helper подавления, удалены dead-поля/комментарии; targeted-тесты перегнаны после правок (см. `SESSION_LOG`).
