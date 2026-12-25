**Обновлено:** 2026-12-25
**Ветка / HEAD:** `main` / `35418473` + docs-коммит этого пакета (CRLF-шум `M` при `core.autocrlf=true` — не коммитить `-A`); лок освобождён.
**Фокус:** наведение по замеренному стволу (`ADR-0018`, 2026-12-25): `weaponRoot.localRotation` — authored-инвариант на экране; анимация только поза/хват; `UnitSpineHorizontalAim` доворачивает корпус по фактическому стволу; кисть — ограниченный residual ≤10°; `AimPitchTorso` для инфантерии отключён. Пехотный `Crouch_Hide` (0.926 > 0.75) → `D-18` open; `D-19` open; `D-20` (ручная приёмка/offscreen fallback/полный gate) open. Блок 3.2: этап 2 + калибровка P0+P1 сделаны, этапы 3–5 не начаты.

## Сделано и проверено
- **Наведение по замеренному стволу (heavy, 2026-12-25):** `UnitWeaponAiming` — measured intent/гейты, замер ствола в `LateUpdate`, natural/post residual, bounded wrist residual (`Hand_R`, ≤10°, min 2°, 0.05 с), видимость по кадру, ragdoll guard, offscreen fallback при невидимых рендерерах и `Animator.cullingMode != AlwaysAnimate`; убраны on-screen `weaponRoot.localRotation`/`LookRotation` и IK-вызов `ApplyWeaponVisualAimCorrection`. `UnitSpineHorizontalAim` — Q по `Spine_01/02/03` (clamp yaw 35°/pitch 70°, lean-first, restore pre-base), `NaturalBarrelYawOffsetDegrees` в `CombatBarrel`. `AimPitchTorso` для infantry `Aiming`/`HipFire` = 0. Новый тест `Aim_WeaponLocalInvariant_WithLean_AndBoundedWristResidual`; обновлены split-torso/SideTarget/NormalLod/SpawnFaceoff/FacingContinuity (оружие — `AlwaysAnimate`, реальный barrel). Ревью `PASS_WITH_MINOR` → minor-правки: refresh measured state до fallback, guard disabled/isolation в `RefreshMeasuredAimState`, restore кисти на culled-кадрах, restore bone pose при VeryFar, кэш `ResolveReferences`/общий suppression helper, удалён dead-код. Targeted PlayMode: `SquadCombatTests;FacingContinuityTests` 72/72 (`20261225-151107`, финальный), SquadCombat 11/11 (`145109`), 31/31 (`143440`), 21/21 (`143726`), FacingContinuity 61/61 (`144318`); полный gate/ручная приёмка/CPU-alloc замеры не запускались; отчёт `AimMeasuredFeedback-Report.md`.
- **Фикс коллайдеров выброса/лута оружия (heavy, 2026-12-25):** `WeaponVisualBoundsUtility` — локальные габариты активных мешей + `FitBoxCollider`; пересчитаны 28 `DropWorldPrefab`; targeted EditMode 2/2, PlayMode 2/2, RocketLauncher 2/2+14/14; полный gate не запускался.
- **Блок 3.2 — калибровка P0+P1 (heavy, 2026-12-25):** `PhysicsCoverGeometrySource`/`ProtectionZoneObstacle`/`TacticalWorldBaker`/`CoverSlotResolver`/`CoverAssignmentService`; `CoverTestArena`: 399 зон, 470 слотов; targeted 55/55 и 19/19; `D-18`/`D-19` open; отчёт `CoverSlots-Calibration-Report.md`; полный gate не запускался.
- **Блок 3.2 этап 2 (heavy, 2026-12-24):** `CoverSlots/*`, `CoverDemoController`, `CoverSlotInspectorWindow`, `UnitAnimControllerCoverHideSetup`, `TacticalWorld`/`TacticalWorldBaker`; targeted 50/50 + 19/19; ревью pass 3 PASS (`CoverSlots-Calibration-review.md`).
- **Ранее:** блок 3.2 этап 1 (`CoverTestArena`), блок 0 `PerformanceAudit`, `SwapUnits` (`ADR-0016`), `VisionService` (§3.1, `ADR-0015`), HUD-01, PauseMenu, Run/Sprint, `CampSquadStagingPreview`, `CampSavesMissionDrop` — `SESSION_LOG.md`.

## Открытые технические пункты
- `D-20` — наведение: ручная визуальная приёмка (наклон/присед/бег/высокие углы/цель за спиной), offscreen fallback, Aiming/HipFire без цели, extreme elevation, полный gate/CPU-alloc замеры.
- `Q-01` — бюджеты/приоритет пакетов P-A..P-E (`PERFORMANCE_AUDIT.md` §6); после — `D-16`/`D-17`/`D-13`. `M-05`/`M-06` — deep Profiler/плотность/frame-цена/реальный урон.
- `D-18` — низкий `Crouch_Hide` (0.926 > 0.75); `D-19` — холодное создание призрака (~6–9 мс/~150 КБ; 1/10/24 ≈8.95/80.21/89.33 мс).
- `Q-05` — критерии «не застрял»/группы (этап 5); `D-14` (`Crouch_Overhead`/`OverTop` только стоя), `D-15`, `D-06`, `D-12`, `D-05`, `D-07`/`D-08`/`D-09` — `OPEN_ITEMS.md`.

## Не проверено / ждёт владельца
- **Наведение:** ручная визуальная приёмка в бою за владельцем; offscreen fallback не должен проявляться на экране; полный gate не запускался; CPU/alloc нового пути не замерялись.
- **Блок 3.2:** ручная визуальная приёмка демо калибровки в `CoverTestArena` за владельцем; этапы 3–5 не начаты; полный gate не запускался.
- **Выброс/лут оружия:** ручная визуальная приёмка падения одноразового и лут-дропа AK/M4/RPG в Unity за владельцем.
- `SwapUnits`/`CoverTestArena` — ручная приёмка (human-only); `VisionService` — AC-8 частично, третий проход ревью не запускался.

## Следующие 3 шага
1. Ручная приёмка наведения (`D-20`) и закрытие замечаний; при необходимости — правки whisker-канала/fallback и повторные targeted-тесты.
2. Этап 3 блока 3.2 — калибровка всех типов (неподвижные машины — укрытия, движущиеся — окклюдеры), fallback/сторонние метаданные, `D-18` → 4a → 4b → 4c; этап 5 параллельно.
3. По решению: `Q-01`/P-A..P-E, порог/оптимизация `D-19`, затем блок 4 на контракте `Peek`/`Hide`.

## Известные ловушки
- Heavy — под локом `D:\UnityProjects\.opencode-lock\owner.json`, один Unity за раз; Editor блокирует batchmode; `perf-audit.ps1` лок берёт/отпускает сам; `gate.ps1` лок не берёт; запускать `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/gate.ps1`; в конце heavy-этапа удалить `owner.json`.
- CRLF-шум: `git status` ~1600 `M` при `core.autocrlf=true`; проверять `git diff --ignore-cr-at-eol`, коммитить явные файлы, не `-A`; `Tools/_tmp_*` не трогать.
- **Наведение:** `weaponRoot.localRotation` на экране не писать; только `UnitSpineHorizontalAim` (Q по фактическому стволу, lean-first, restore pre-base) + bounded wrist residual; `AimPitchTorso` для infantry Aiming/HipFire = 0; `Animator.cullingMode` в PlayMode-тестах с оружием — `AlwaysAnimate`, иначе offscreen fallback; не проверять `Animator.IsInTransition` после произвольного кадра.
- **Коллайдеры выброса оружия:** только `WeaponVisualBoundsUtility.FitBoxCollider` по локальным габаритам активных мешей; ручные размеры/мировой AABB запрещены; тесты `WeaponDropColliderTests`/`WeaponDropPhysicsPlayModeTests`.
- `CoverTestArena`: UI-канвас из `SampleScene`, staging `z=-800`; сборка `Tools/Tests/Build Primitive Cover Test Arena`; двери 2,3 м; `CoverTestArenaPlayModeTests` — Long; `SpawnButtons` ждёт реакцию 0.32–0.5 с (до 1.2 с).
- **Укрытия 3.2:** `UseNewCoverSlots` false, включает `CoverDemoController`; полосы `CrouchOver≤0.755/DirectStanding≤1.313/OverTop≤1.771/tall`; `Opening` 1 центр; `QuerySlotsNear` primary (best+0.9) + дедуп <0.55; fallback `ZoneId*1000+500+i`, 10 м; `CoverHide` перед `WeaponHold`; ghost: кэш `RequireComponent`, один `Animator` + наклон Spine 22°; heap мерить `GC.GetTotalMemory(false)`.
- **Укрытия (legacy):** legacy-кандидаты не мертвы в не-зонных состояниях/сценах без zone integration; удалять только в 4c после миграции; общие символы выносить до удаления файлов; `Shift+ПКМ` — замена приказа, очередь отдельным шагом.
- **Анимация:** `AnimationClip` muscle-кривые без `SetKey*TangentMode(Free)`; Sprint в `AnimatorHandIk` = `Running`; у `UnitAnimController` нет `AimPitchTorso` (есть `AimPitch`/`AimTorsoPitch`).
- `SwapUnits`: `TrySwapUnits` чистит места машины, `ExecuteSwapUnits` пересевает host (`SeatUnseatedTransportUnits`), иначе `VehicleSeatInvalid`; Undo/Redo пересоздаёт `SquadDefinition`/`SubgroupDefinition`.
