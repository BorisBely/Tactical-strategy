# Ragdoll юнитов — D-22: перф-стенд, A/B масс, калибровка коллайдеров, ревью, full gate

**Дата:** 2026-12-26
**Статус:** технические пункты D-22 выполнены; targeted-тесты зелёные; повторное ревью — `PASS_WITH_MINOR` (блокеров/мажоров нет). Clean full gate `20261226-183928`: EditMode 987/987, PlayMode 419/420; единственное падение `VisionDynamicOccluder…` (не ragdoll) исправлено (`VisionService.ResetForTests` → `VisionDynamicOccluder.ResetForTests`, targeted 2/2 `191926`). Follow-up 2026-12-26: исправлен вход в ragdoll из анимированной позы (pose sync + reanchor, §6), затем боковой дрейф при попадании — начальная скорость сведена к общему root-only импульсу (§7); targeted зелёные (`UnitRagdollPlayModeTests` 11/11, `20261226-214533`; EditMode 6/6 + PlayMode 76/76 (64 Long) с `RagdollPerf`/`SquadCombat`/`FacingContinuity`/Grenade, `20261226-214647`); full gate после follow-up не запускался (решение владельца). Ручная визуальная приёмка и hit/Vision новых размеров остаются за владельцем.

## 1. Что изменено

- **Ragdoll-риг:** 16 Rigidbody, 15 CharacterJoint, 16 зон, 13 боевых коллайдеров (3 Box, 1 Sphere, 9 Capsule). `Spine_03`, `Hand_L/R` — без коллайдеров; цепочка `Spine_01→Spine_02→Spine_03→Neck→Head`, плечи→`Spine_03`, кисти→локти.
- **Idle против ragdoll:** в префабе/покое тела `isKinematic`, `Interpolation=None`, `CollisionDetection=Discrete`; при `SetRagdollActive(true)` → `Interpolate`/`ContinuousSpeculative`; при settle/деактивации, drag-покоях и wake — обратно в активный/покойный режим соответственно. Причина: кинематические дочерние Rigidbody с `Interpolate` + CharacterJoint при телепорте корня (NavMeshAgent warp, тесты `GrenadeAtFeet`, `HipFire`) давали рассинхрон физических поз (bounds уезжали на десятки метров); также исправлены drag/wake-ветки.
- **Кэш тел ragdoll:** `UnitRagdollController.CacheReferences` берёт только Rigidbody с `UnitBodyHitZone` (16 тел). Раньше при порядке Awake, когда `InventoryPickupZone` успевал добавить Rigidbody `InventoryPickup`, контроллер захватывал 17-е тело и не мог осесть.
- **Мягкие лимиты/тонус:** нативные `CharacterJoint` springs/`contactDistance`=0; custom twist-ramp только `Elbow_L/R`/`LowerLeg_L/R` (`UnitRagdollLimitMath.ComputeSoftLimitTorque`, `jointTwist=-physicalDegrees`, hard clamp); нейтральный PD-тонус с deadband, затухание мёртвого, кисти без тонуса, пауза на settle/drag/carry/near-rest; `m_ToneProfiles` без field-initializer-аллокации (lazy в `CacheToneJoints`).
- **Импульсы:** `ApplyHitImpulse` и `ApplyImpulse` дают вращательные limb-kick’и `Shoulder_L/R`/`UpperLeg_L/R` по inertia (`ComputeAngularImpulse`, `m_LimbImpactAngularSpeed=1.2`), без повтора при активном ragdoll, с ограничением `maxAngularVelocity`.
- **Aim/self-collision/root-sync:** `UnitSpineHorizontalAim`/`UnitSpineLean`/`UnitWeaponAiming` очищают состояние при ragdoll (включая `OnDisable` при блокировке ragdoll); self-collision игнорирует все пары 13 боевых коллайдеров; root-sync без аллокаций и без sync после settle; health ищется `GetComponent` → `GetComponentInParent`.
- **Профилирование:** `PerfDiagBucket.Ragdoll=54` (активный FixedUpdate) и `RagdollCapture=55` (живой `CaptureBonePositions`; после §7 — O(1) root-семпл) обёрнуты в `PerfDiagCpu` только при `PerformanceIsolation.CpuSampler && PerformanceIsolation.RagdollProfiling`; флаг включает только `RagdollPerfPlayModeTests`, чтобы не влиять на Vision/perf-тесты.
- **Изоляция тестов:** `RagdollPerfPlayModeTests` не реактивирует свой inactive-шаблон при TearDown, активирует юниты и сразу гасит вспомогательные компоненты (OnEnable→OnDisable чистит регистрации), по завершении сбрасывает Presentation/LOD/Vision/Detection/AI/Sound-хабы; `SquadCombatTests.SetUp` сбрасывает Presentation/LOD планировщики; `VisionService.ResetForTests` очищает `VisionDynamicOccluder` (устранён stale-падающий corridor-тест после соседних тестов).

## 2. Калибровка 13 коллайдеров

Данные: 33 `SkinnedMeshRenderer` (`22` тела + `11` вложений: 4 Headpiece, Ghillie_Mask, 3 Neck, Scarf, Ghillie_Male, Bombsuit_Neck), вершины T-позы. Тест `UnitRagdollPrefabContractTests.CalibratedHitColliders_CoverHeadgearAndLimbExtentsAcrossAll33Variants` проверяет 33 меша, 5 headgear-рендереров (`headgearRenderers=5`), верх уборов, размах рук и долю стоп.

| Коллайдер | Было | Стало | Основание |
|---|---|---|---|
| `Head` Sphere | r `0.09549457`, center `(0,0.09549457,0)` | r `0.15`, center `(0,0.105,0.005)` | Верх 5 headgear до `1.8015 м`, голова/капюшон до `1.851 м`; `headTop=1.8241 м`; шире X/Z, закрывает шлемы/маски; низ сферы намеренно перекрывает `Neck`. |
| `Elbow_L/R` Capsule | height `0.4905855/0.49058238`, center `∓0.24529` | height `0.497`, center `∓0.2485` | Max `|x|` кистей `1.0242 м`; осевой вылет `1.0249 м` (+5–6 мм, без запаса в тесте: `elbowReach ≥ maxAbsX`). |
| `LowerLeg_L/R` Capsule | radius `0.10789`, center `(±0.21577,0,0)` | radius `0.125`, center `(+0.21577363,+0.05,0)` / `(-0.21577394,-0.05,0)` | Сдвиг к носку (+Z) и расширение под ботинок; низ/высота сохранены (`y≈0.001`). Стопы/лодыжки не отдельные хитзоны (решение владельца). |

Остальные 8 коллайдеров не менялись. Покрытие в T-позе: `headTop=1.8241 ≥ headgearTop=1.8015`; `elbowReach=1.0249 ≥ maxAbsX=1.0242`; `footCoverage=58.7% (5551/9454)` вершин стоп в `LowerLeg_L/R`. Полное покрытие всех вершин не цель (зоны — приближённые hit-объёмы); hit/Vision-приёмка новых размеров остаётся за владельцем.

**Материал:** `Assets/Settings/UnitRagdoll.physicsMaterial` не загружается `AssetDatabase.LoadAssetAtPath<PhysicsMaterial>` (null; `m_Material: 0` было и в HEAD) — предсуществующий долг, используется default friction 0.6.

## 3. Dedicated perf-стенд (чистый прогон `20261226-183928`, без сторонней нагрузки)

`RagdollPerfPlayModeTests` (`[Category("Long")]`): `Perf_UnitsAndRagdollMatrix` (15 ячеек: 24/48/100/144 × R=0/10/25/50/100 при R≤N; изоляция не-ragdoll behaviours/рендереров, своя земля, реальный `UnitConsciousness.EnterUnconscious` + половина `UnitHealth.EnterDead` без `SetInvulnerable`; batchmode без графики, default `maximumDeltaTime`, окно 1.5 с игрового времени, один прогон), `MassAB_...` (24 юнита, JIT-прогрев, 3 варианта), `Perf_PostSettleIdle` (48/10). Бакеты: `ragdoll` — только C# активного контроллера; `ragdollCapture` — живой `CaptureBonePositions`; стоимость PhysX в them не входит.

| Units / Ragdolls | Frames | Avg ms | p95 ms | p99 ms | `ragdoll` C# ms/frame | `ragdollCapture` ms/frame |
|---|---:|---:|---:|---:|---:|---:|
| 24 / 0 | 5686 | 0.263 | 0.367 | 0.454 | 0.000 | 0.034 |
| 24 / 10 | 3789 | 0.391 | 0.564 | 1.294 | 0.008 | 0.020 |
| 48 / 0 | 4693 | 0.319 | 0.469 | 0.627 | 0.000 | 0.066 |
| 48 / 10 | 3393 | 0.435 | 0.597 | 1.455 | 0.009 | 0.052 |
| 48 / 25 | 2609 | 0.561 | 1.732 | 2.179 | 0.028 | 0.033 |
| 100 / 0 | 3136 | 0.476 | 0.773 | 1.008 | 0.000 | 0.149 |
| 100 / 10 | 2607 | 0.565 | 1.450 | 1.804 | 0.012 | 0.120 |
| 100 / 25 | 2145 | 0.681 | 2.037 | 2.428 | 0.034 | 0.100 |
| 100 / 50 | 1493 | 0.959 | 3.195 | 3.764 | 0.095 | 0.070 |
| 100 / 100 | 716 | 1.914 | 5.597 | 6.512 | 0.353 | 0.000 |
| 144 / 0 | 3149 | 0.474 | 0.746 | 0.954 | 0.000 | 0.178 |
| 144 / 10 | 2441 | 0.604 | 1.492 | 1.764 | 0.011 | 0.166 |
| 144 / 25 | 1889 | 0.769 | 2.323 | 2.689 | 0.037 | 0.152 |
| 144 / 50 | 1386 | 1.033 | 3.308 | 3.694 | 0.093 | 0.123 |
| 144 / 100 | 688 | 1.991 | 5.711 | 9.339 | 0.357 | 0.062 |

**Idle (48/10 settled, 2 с):** `frames=6713, avg=0.297 ms, p95=0.416, p99=0.574; ragdoll=0.0000 мс/кадр (2000 вызовов settled FixedUpdate), ragdollCapture=0.0516 (255094 вызова), threadAllocBytes=0 B, heapDeltaBytes=958464 B (не thread-аллокация; фон/рост heap), gc0/1/2=0`.

**Оговорки:** batchmode, без графики, изолированные юниты/один прогон; `ragdoll` — только C#-бакет, PhysX-стоимость вне него; frame-время включает физику/движок. Предыдущие числа в `PERF_LOG` (143642/151614/152543) сняты при стороннем `vodka.exe` (PID 17320, ~8 ядер/8.6 ГБ), искажавшем тайминги; чистый итог — `183928`.

**A/B масс (24 юнита, 3 варианта; чистый прогон + 3 под нагрузкой):**

| Вариант | Settle, с (183928 / 143642 / 151614 / 152543) | maxAngular@1.5 с | Решение |
|---|---|---|---|
| baseline | **3.51** / 3.69 / 3.56 / 3.56 | 6.35 / 4.82 / 7.47 / 6.69 | **keep** |
| lightLimbs (руки ×0.65, ноги ×0.85, inertia кистей ×0.65) | 3.24 / 3.56 / 3.35 / 3.26 | 8.50 / 3.90 / 7.60 / 6.04 | не принято: settle −5–8%, но angular jitter нестабильно выше (8.50 в чистом прогоне) |
| `connectedMassScale=0.5` | 4.01 / 4.05 / 3.84 / 3.91 | 6.25 / 9.22 / 8.94 / 7.60 | reject: стабильно медленнее |

## 4. Тесты, ревью, full gate

- **Targeted зелёные:** `20261226-152543` — EditMode 11/11, PlayMode 10/10 (7 ragdoll + 3 Long perf); `20261226-162433` — 6/6 + 10/10 (7 ragdoll + `GrenadeAtFeet…` + `HipFire…` + `KnownTarget…`); `20261226-191926` — `VisionServiceDynamicOccluderPlayModeTests` 2/2 после фикса reset; `20261226-180759` — `SoundAlertFromNotReady…;SquadCombatTests` 12/12 после reset isolation.
- **Чистый full gate `20261226-183928` (без `vodka.exe`):** EditMode **987/987**; PlayMode **419/420**; `tierIntegrity verified=true`; единственное падение — `VisionServiceDynamicOccluderPlayModeTests.OccluderOutsideCorridor_DoesNotInvalidate_AndMoveIntoCorridorDoes` (не ragdoll; stale `VisionDynamicOccluder` после первого теста). Фикс: `VisionDynamicOccluder.ResetForTests()` + вызов из `VisionService.ResetForTests()`; targeted 2/2 зелёный. Финальный full gate после этого фикса не перезапускался (остановлен владельцем).
- **Промежуточные full gate:** `153006` — 987/987 Edit, 414/420 Play (выявил idle `Interpolate`-регрессию и 3 guard flake в `VisionServicePerfPlayModeTests`); `171627` — 987/987 Edit, 417/420 Play (HipFire — test-order состояние, исправлено сбросами Presentation/LOD в `SquadCombatTests.SetUp`; 2 Vision guard из-за внешней нагрузки `vodka.exe`). `170450`/`192024` прерваны владельцем.
- **Ревью:** первое `reviewer` — `NEEDS_WORK` (M1–M4 + minor) → исправлено; второе — **`PASS_WITH_MINOR`**, без блокеров/мажоров (док-минимы исправлены; финальный full gate/ручная приёмка остаются).
- **Счётчики:** `Tools/test-tiers.json` full 987/424, quick 987/237, long 0/187; EditMode +2 к прежнему снимку — pre-existing `testcasecount` (979 было на 2 меньше фактического); PlayMode: +6 ragdoll contract-тестов (из них 3 в follow-up §6), +1 root-only тест §7, 5 существующих `PerfDiagBucketTests`.

## 5. Остаётся

- Перезапустить финальный `Tools/gate.ps1 -Tier full` для подтверждения зелёного PlayMode 420/420 после `VisionDynamicOccluder.ResetForTests` (EditMode 987/987 и 419/420 уже были, единственное падение исправлено и targeted 2/2).
- Ручная визуальная приёмка ragdoll (падения, укрытие/лестница, взрыв, drag/carry, пробуждение, end-feel, тонус).
- Приёмка новых hit/Vision размеров (голова r0.15/перекрытие Neck, голени r0.125/сдвиг к носку, локти h0.497, 33 варианта; hit-регистрация/нагрузка).
- Сравнение 13 против 16 коллайдеров (план §6) не выполнялось; 13 — решение владельца.
- `CaptureBonePositions` живых юнитов в §7 сведён к O(1)-семплу корня (вместо обхода 16 тел); отдельный чистый замер после этого не снимался; `UnitRagdoll.physicsMaterial` не импортируется (default friction 0.6).
- `HipFire_UsesAimingSplitTorsoPitch` одиночным фильтром зависит от прогрева/порядка (в классе `SquadCombatTests` 11/11 зелёный) — отдельный тест-долг, не ragdoll.


## 6. Follow-up 2026-12-26 — вход в ragdoll из анимированной позы

**Симптом:** при включении ragdoll юнит подпрыгивал, сначала принимал T/rest-позу (или иную позу префаба), затем физика догоняла анимацию.

**Причина:** `ProjectSettings/DynamicsManager.asset:22` — `m_AutoSyncTransforms: 0`; kinematic `Rigidbody`/коллайдеры 16 тел оставались в rest/T-позе префаба, Animator менял только `Transform`. `SetRagdollActive(true)` переводил тела в dynamic без копирования Transform→physics pose; `CaptureBonePositions` и `animVelocity` читали `body.position`; `CharacterJoint.autoConfigureConnectedAnchor=true` был настроен под rest-позицию. Тесты активировали ragdoll из rest-позы префаба и не ловили сценарий.

**Фикс:**
- `UnitRagdollController.SyncKinematicBodiesToTransformsAndReanchorJoints()`: для кинематических тел `body.position/rotation = transform.position/rotation` (без глобального `Physics.SyncTransforms` на юнита), затем `ReanchorRagdollJointsFromCurrentBodies()` — `autoConfigureConnectedAnchor=false`, `connectedAnchor = Inverse(connected.rotation) * (body.rotation * joint.anchor + body.position - connected.position)`.
- Вызовы: `SetRagdollActive(true)` до dynamic/velocity/импульсов; `SetRagdollActive(false)` после `AlignRoot/RestoreInitialPose`; `WakeRagdollPhysicsExcept`, `RestoreDynamicRagdollAfterDrag`, `PrepareRagdollPartitionedDrag` (после sync/restore joints).
- `CaptureBonePositions` хранит `body.transform.position`; `animVelocity` считается из Transform-дельты с `animDt > 0.0001` guard и клампом `m_MaxAnimationVelocity=10`; угловая скорость анимации в первом проходе не добавляется.
- Новые PlayMode-тесты в `UnitRagdollPlayModeTests`: `AnimatedPoseKnockout_PreservesCurrentPoseAndReanchorsJoints` (не-rest поза, Transform→physics pose, 13 коллайдеров, 15 якорей, порог после шага `<0.05 м/<15°`, деактивация), `MassAnimatedKnockout_SyncsAllUnitsAndActivationHelperDoesNotAllocate` (24 юнита, helper и массовая активация 0 B). `MovingAnimatedPoseKnockout…` из шага §6 заменён в §7 на `MovingRootKnockout_InheritsCommonBoundedVelocity`; счётчики на шаге §6 — full 987/423, quick 987/236, long 0/187, актуальные — full 987/424, quick 987/237, long 0/187.

**Доказательства:** `20261226-205925`: EditMode 6/6, PlayMode 85/86 (AimSplit — флейк внешней нагрузки; `SquadCombatTests` 11/11 в `20261226-210853`); `UnitRagdollPlayModeTests` 10/10 (включая 3 новых), FacingContinuity 64 Long, RagdollPerf и Grenade — passed. `20261226-211008`: `RagdollPerfPlayModeTests` 3/3 (Long). Логи: `[RagdollAnimatedPose] maxPositionDelta=0.0010 (Hand_L) maxAngleDelta=0.00`, `[RagdollSyncPerf] Helper x32=0.65ms alloc=0B; MassActivation units=24 ms=2.94 alloc=0B`. Внешний `vodka.exe` (PID 18860) снова висел во время перф-прогона и не остановился (Access denied), поэтому абсолютные числа стенда под нагрузкой не эталон; сам стенд 3/3 и alloc 0 B. Full gate после follow-up не перезапускался; ручная приёмка KO из Aiming/приседания/бега/укрытия — за владельцем.

## 7. Follow-up 2026-12-26 — root-only начальная скорость (боковой дрейф)

**Симптом:** после исправления входа из анимации (§6) при попадании юнит уезжал в бок.

**Причина:** `UnitRagdollController` `[DefaultExecutionOrder(-20)]` снимал позиции 16 костей в `LateUpdate` до процедурных `UnitWeaponAiming` (65), `AnimatorHandIk` (250), `UnitSpineHorizontalAim` (-10), `UnitSpineLean` (0). Разовый сдвиг IK/aim/позвоночника менял мировые позиции костей, и per-bone `animVelocity = (body.transform.position - previous)/dt` давала каждой кости отдельную скорость; при активации все 16 тел получали боковую скорость. `ApplyLimbImpactTorques` (`m_LimbImpactAngularSpeed=1.2`) добавляет только вращательный kick; pose sync/reanchor трансляцию не добавляет.

**Фикс в `UnitRagdollController`:**
- Убраны `m_BonePositionsPrevious`/`m_HasBonePreviousPositions`; `CaptureBonePositions` теперь O(1) сохраняет только `transform.position` корня в `m_RootPositionPrevious`.
- `SetRagdollActive(true)` считает один `commonVelocity` из root-дельты с guard `dt > 0.0001`, deadzone `0.05 м/с`, fallback `NavMeshAgent.velocity` и клампом `m_MaxAnimationVelocity=10`; все 16 тел получают одинаковую `linearVelocity`, `angularVelocity=0`.
- После деактивации (после `AlignRoot/RestoreInitialPose`) root-семпл сбрасывается на текущую позицию; pose sync/reanchor, limb-импульсы, префаб и 13 коллайдеров не менялись.

**Тесты/доказательства:** `UnitRagdollPlayModeTests` 11/11 (`20261226-214533`) — новые `ProceduralLimbPoseKnockout_DoesNotInjectLateralVelocity` (root статичен, spine/руки двигаются как aim/IK → все тела с нулевой скоростью) и `MovingRootKnockout_InheritsCommonBoundedVelocity` (движение корня → одинаковая ограниченная скорость всех тел, направление по root-дельте), `AnimatedPoseKnockout…`/`MassAnimatedKnockout…`/деактивация сохранены. `20261226-214647`: EditMode 6/6, PlayMode 76/76 (64 Long; `FacingContinuityTests`, `RagdollPerfPlayModeTests`, `SquadCombatTests`, Grenade). Логи: `[RagdollAnimatedPose] maxPositionDelta=0.0010 maxAngleDelta=0.00`, `[RagdollSyncPerf] Helper x32=0.80ms alloc=0B; MassActivation units=24 ms=3.19 alloc=0B`. `Tools/test-tiers.json`: full 987/424, quick 987/237, long 0/187. Clean-замер стенда после root-only не снимался; внешний `vodka.exe` (PID 18860) на момент прогонов оставался, абсолютные тайминги не эталон. Full gate/ревью не запускались (решение владельца); ручная приёмка попаданий/движения — за владельцем.
