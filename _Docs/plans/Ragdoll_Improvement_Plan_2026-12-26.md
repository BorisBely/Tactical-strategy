# План улучшения ragdoll юнитов (2026-12-26)

**Статус:** этапы 0–4, review-fixes и D-22 выполнены; повторное ревью — `PASS_WITH_MINOR`; clean full gate `20261226-183928`: EditMode 987/987, PlayMode 419/420, единственное падение `VisionDynamicOccluder…` (не ragdoll) исправлено; follow-up 2026-12-26 — вход из анимированной позы исправлен (pose sync + reanchor, §7), targeted `UnitRagdollPlayModeTests` 10/10 / `SquadCombatTests` 11/11 / `RagdollPerfPlayModeTests` 3/3; full gate после follow-up не перезапускался (решение владельца); ручная приёмка и hit/Vision новых размеров открыты.
**Основание:** разбор `Unit.prefab` / `UnitRagdollController` / `UnitRagdollPrefabBuilder` (2026-12-26), ролик Lincoln Margison «Improving ragdolls forever» (полная расшифровка) и комментарии к нему (верхние ~200 + треды), решения владельца.
**Связанные документы:** `AGENTS.md`; `_Docs/CURRENT_STATE.md`; `_Docs/PERFORMANCE_AUDIT.md` (`MECH-POSE-04`); бюджеты `Q-01` в `_Docs/OPEN_ITEMS.md`; `_Docs/process/PerformancePolicy.md`; `_Docs/process/TestTierPolicy.md`; `_Docs/OPEN_ITEMS.md`.

## 1. Решения владельца

1. **Новые коллайдеры не добавляем.** Состав из 13 боевых коллайдеров сохраняется; размеры/центры/форму существующих 13 разрешено калибровать отдельным этапом. Зоны `Spine_03`, `Hand_L`, `Hand_R` остаются без коллайдеров; стопы/лодыжки хитбоксами не покрываются.
2. **Rigidbody + CharacterJoint для `Spine_02`, `Spine_03`, `Neck`, `Hand_L`, `Hand_R` добавляем без коллайдеров** — нужна полная цепочка для суставов/мягких лимитов. Итог: 16 Rigidbody, 15 CharacterJoint, 13 коллайдеров.
3. **Тонус мёртвого тела затухает** (как рекомендовано): живой без сознания сохраняет тонус; мёртвый плавно теряет нейтральную тягу.
4. **Ограничиваемся пассивным unconscious/dead ragdoll.** Active ragdoll (баланс/шаги) не добавляем.
5. **Оптимизация — приоритет:** минимум C# в hot-path, без новых постоянных форм/источников аллокаций. Мягкие лимиты — нативные, где они работают; после ревью B1 нативные пружины `CharacterJoint` обнулены (делают упругими все оси, нет независимого per-side end-feel), C#-ramp оставлен только на twist локтей/коленей.

## 2. Что дали видео и комментарии

- **Soft limits** (0:28–1:35): внутри жёстких лимитов сустав плавно замедляется при подходе к границе (пружина+демпфер), не бьётся в hard stop; это убирает отскок от лимитов и «мешочный» вид.
- **Neutral body posture** (1:35–2:38): слабая тяга к расслабленной позе; гравитация обязана побеждать. В комментариях/ответах автора: у мёртвого тонус должен быть слабее/затухать, у живого без сознания — сохраняться.
- **Per-joint end-feel** (топ-комментарий ортопеда, подтверждён автором): одинаковые мягкие лимиты на все суставы — неправильно. Разгибание локтя/колена — почти жёсткий стоп (короткая зона, высокая жёсткость), сгибание — мягкое; плечи/бёдра/позвоночник — широкие мягкие зоны; шея — умеренно.
- **Deadband/трение суставов** (комментарии): около нейтрали нужна мёртвая зона/демпфирование, чтобы конечность не дрожала и не возвращалась пружиной в идеальный центр.
- **Rotational impacts** (6:23–7:09): при ударе/взрыве давать вращательный импульс плечам и бёдрам в разные стороны с небольшим разбросом (руки назад, ноги вперёд).
- **Active ragdoll** (7:10–8:04): отдельная тема; в комментариях отмечена слишком быстрая реакция; в нашей игре уже есть `UnitStabilizedUnconsciousPoseController`, поэтому в пакет не входит.
- **Производительность:** автор оценил свой оверхед ~1% от ragdoll-физики; это ориентир, не наш замер — нужны собственные A/B-замеры.

## 3. Найденные дефекты (чиним в первую очередь)

1. **Бесконечное вращение спины после нокаута в прицеле.** `UnitWeaponAiming.UpdateUnguarded` при ragdoll выходит до сброса `SetCombatAimPitch`; `UnitSpineHorizontalAim.LateUpdate` не имеет раннего выхода при `ShouldBlockWeaponPoseScripts` и каждый кадр пишет в `Spine_01/Spine_02` (`ApplySpinePitch`, `ApplyLatePose`). `Spine_02` без Rigidbody — вращение накапливается.
2. **Неполный риг префаба (регресс `0bf2c08d`).** 16 зон, но 11 Rigidbody, 10 CharacterJoint, 13 коллайдеров; нет тел/суставов у 5 костей. `Spine_02` и `Neck` без тел стали compound-коллайдерами `Spine_01`, а `IgnoreRagdollSelfCollision` собирает только `body.GetComponent<Collider>()` — их перекрытия с `Head`/плечами не игнорируются.
3. **Рассинхрон настроек.** В префабе/билдере 0.35/4.5/2.5, в дефолтах скрипта 0.05/0.1/5; Rigidbody в префабе `Interpolate=None`, `CollisionDetection=Discrete`; `SetRagdollActive` это не выставляет. Текущие оси/лимиты суставов подогнаны под локальные оси костей и не совпадают с `UnitRagdollPrefabBuilder`.
4. **Существующая нагрузка/GC:** `AlignRootToRagdollPosePreservingCurrentPose` выделяет массивы при каждом вызове, а `FixedUpdate` вызывает sync каждые 0.35 с даже для осевшего ragdoll; `CaptureBonePositions` в `LateUpdate` проходит по телам каждого живого юнита каждый кадр.

## 4. Этапы

### Этап 0. План и контракт

- Зафиксировать этот план.
- Зафиксировать в тестах состав 13 коллайдеров (типы/размеры/центры/слои) как неизменный в рамках физического пакета; 16 Rigidbody, 15 CharacterJoint, 16 зон.

### Этап 1. Обязательные исправления

1. **Aim-гейты:** `UnitSpineHorizontalAim` — ранний сброс состояния и выход при ragdoll/`ShouldBlockWeaponPoseScripts` в `Update` и `LateUpdate`; `UnitWeaponAiming` — сброс `SetCombatAimPitch(0,false,0)`/aim-трима при ragdoll; `UnitSpineLean.ApplyLatePose` — гейт по ragdoll.
2. **Self-collision:** `IgnoreRagdollSelfCollision` игнорирует все пары боевых коллайдеров зон (13), включая коллайдеры на дочерних костях/compound.
3. **Риг префаба:** добавить Rigidbody + CharacterJoint для 5 костей без коллайдеров; сохранить 13 коллайдеров; синхронизировать `UnitRagdollPrefabBuilder` с текущей раскладкой (не запускать старый builder — он добавит лишние коллайдеры и перезапишет оси/лимиты).
4. **Настройки Rigidbody:** единый источник — префаб + builder; idle/kinematic — `Interpolation=None`, `CollisionDetectionMode=Discrete`, при ragdoll-активации `Interpolate`/`ContinuousSpeculative`, при settle/деактивации обратно (иначе телепорт корня/aim ломались, full gate `153006`); A/B projection/preprocessing — off/off, массы — baseline keep, `connectedMassScale=0.5` reject (D-22), без роста solver iterations.

### Этап 2. Оптимизация текущего ragdoll-кода

1. Убрать аллокации в `AlignRootToRagdollPosePreservingCurrentPose` (кэш массивов/трансформов, переиспользуемые буферы).
2. Не синхронизировать root периодически после `m_IsRagdollSettled`; sync нужен при активации/оседании/изменении drag.
3. Оценить/сократить `CaptureBonePositions` для живых юнитов, если замер покажет заметную цену; не ломать начальную скорость анимации.
4. Новый код — только в существующем `FixedUpdate`/кэшированных массивах, без LINQ/делегатов/замыканий/аллокаций, с ранними выходами для неактивных/осевших/kinematic/drag/carry.

### Этап 3. Мягкие лимиты и нейтральный тонус (native-first)

1. **Мягкие лимиты (revised после ревью B1):** нативные `twistLimitSpring`/`swingLimitSpring`/`contactDistance` у `CharacterJoint` = 0 — они делают упругими все оси и не дают независимого per-side end-feel. Кастомный twist-ramp только для `Elbow_L/R` и `LowerLeg_L/R`: `UnitRagdollLimitMath.ComputeSoftLimitTorque` — короткая жёсткая зона на разгибание, мягкая на сгибание, `jointTwist = -physicalDegrees`, hard clamp; остальные суставы — hard limits + нейтральный тонус. Оси/neutral проверены probe и EditMode-тестом (`Shoulder_L/R`: axis Y, swing Z; `Elbow_L/R`: axis -Z, swing Y; neutral offsets — см. §5).
2. **Нейтральная поза:** запечь relaxed-позу (плечи вперёд, локти/колени слегка согнуты, стопы нейтральны) как локальные ориентации; слабый PD-момент к нейтрали с deadband и ограничением момента. Применять парой `+τ`/`-τ` между телами; суммировать моменты по телу и делать один `AddTorque` на тело за тик.
3. **Тонус:** живой без сознания — 1; мёртвый — плавное затухание (ориентир 1.5–2.5 с) до почти нуля. Во время `soft settle`, drag/carry и для kinematic тел solver не работает.
4. **Границы C#-ramp:** только 4 шарнирных сустава (локти/колени); при `AreRagdollBodiesNearlySlow()` (0.6 rad/s, 0.35 m/s) пружины паузатся; никакого limit-кода на остальные 11 суставов.

### Этап 4. Удары и устойчивость

1. В `ApplyHitImpulse` и `ApplyImpulse` добавлен `ApplyLimbImpactTorques`: `Shoulder_L/R` и `UpperLeg_L/R` с противоположными составляющими, `Random`-разбросом и `RagdollFallProfile`; импульс считается по inertia (`UnitRagdollLimitMath.ComputeAngularImpulse`, `m_LimbImpactAngularSpeed=1.2`), ограничен `maxAngularVelocity` (2.5); повторный KO при уже активном ragdoll не дублирует импульс.
2. A/B `EnableProjection`/`EnablePreprocessing`: время settle off/off 4.51 c, projection/off 4.41 c, off/preprocess 4.61 c, оба 4.58 c — в пределах шума; оставлено `projection=false/preprocessing=false`. Массы/`connectedMassScale` A/B (D-22, 24 юнита ×3): baseline keep, `lightLimbs` не принят (3–6% settle/jitter mixed), `connectedMassScale=0.5` reject (4.05/3.84/3.91 c vs baseline 3.69/3.56/3.56 c, выше jitter). Solver iterations не поднимались.
3. Проверить сценарии: падение со стойки/приседа, лестница/укрытие, боковой удар, взрыв, drag/carry, пробуждение/реанимация.

### Этап 5. Калибровка 13 коллайдеров (выполнено 2026-12-26, без роста числа)

- `Head` Sphere: r `0.15`, center `(0, 0.105, 0.005)` — верх головных уборов/капюшонов; `Elbow_L/R`: height `0.497`, centers `∓0.2485` — закрытие 5-мм зазора до max `|x|` кистей `1.0242`; `LowerLeg_L/R`: radius `0.125`, local-Y центры `+0.05/-0.05` к носку. Остальные 8 коллайдеров без изменений.
- 33 `SkinnedMeshRenderer` (22 тела + 11 головных уборов/шеи): тест `CalibratedHitColliders_CoverHeadgearAndLimbExtentsAcrossAll33Variants`; `headTop=1.8241 ≥ headgearTop=1.8015`, `elbowReach=1.0249 ≥ maxAbsX=1.0242`, `footCoverage=58.7%` (стопы не отдельные хитзоны по решению владельца). Полное покрытие вершин не цель; ручная hit/Vision-приёмка остаётся.
- `Assets/Settings/UnitRagdoll.physicsMaterial` не загружается `AssetDatabase.LoadAssetAtPath<PhysicsMaterial>` (null); в префабе `m_Material:0` (как в HEAD), используется default friction 0.6 — pre-existing долг, не менялся.

### Этап 6. Проверки, замеры, документация

- **EditMode:** контракт префаба (13 коллайдеров/16 RB/15 joints), математика мягких лимитов/тонуса, профили.
- **PlayMode:** KO в прицеле без накопления вращения; self-collision; settle всех тел; гравитация побеждает нейтраль; end-feel локтя/колена; затухание тонуса мёртвого; drag/carry; повторный KO.
- **Перф-стенд (выполнено 2026-12-26):** `RagdollPerfPlayModeTests` (Long) — 14 ячеек 24/48/100/144 × R≤N, окно 1.5 с игрового времени, default `maximumDeltaTime`, batchmode без графики; `ragdoll`/`ragdollCapture` бакеты; `Perf_PostSettleIdle` (48/10: скрипт 0.0001 мс/кадр, capture 0.0855 мс/кадр, alloc 0 B); результаты/оговорки (100 ragdoll — 348–440 мс/кадр, 4–5 кадров catch-up) — `_Docs/reports/Ragdoll-Report.md` §3, `_Docs/PERF_LOG.md`, `_Docs/PERFORMANCE_AUDIT.md`. A/B масс: baseline keep; `lightLimbs` (руки ×0.65/ноги ×0.85) не принят (3–6% settle нестабильно), `connectedMassScale=0.5` reject. Сравнение 13 против 16 коллайдеров не выполнялось (13 — решение владельца); `CaptureBonePositions` позднее сведён к O(1) root-семплу (§8), отдельный чистый замер не снимался.
- **Ревью:** первое `reviewer` — `NEEDS_WORK` (M1–M4 + minor), исправлено; повторное ревью — см. `_Docs/SESSION_LOG.md`. Full gate: промежуточный `20261226-153006` выявил регрессию idle `Interpolate` (2 падения) + флейки; idle переведён на `None/Discrete` (активация → `Interpolate/ContinuousSpeculative`, settle/деактивация → обратно), targeted `20261226-162433` зелёный; финальный full gate — см. `SESSION_LOG.md`.
- Targeted-тесты через `Tools/gate.ps1 -Filter ...`; full gate — по прямому запросу; ручная визуальная приёмка в Unity обязательна.
- Документация в том же пакете: `SESSION_LOG.md`, `CURRENT_STATE.md`, при необходимости `OPEN_ITEMS.md`/ADR.

## 5. Прогресс 2026-12-26

- **Ревью `reviewer` (read-only, 2026-12-26):** `NEEDS_WORK`: B1 — нативные `CharacterJoint` springs/`contactDistance` не дают независимого per-side end-feel и делают упругими все оси; M1 — сатурация импульсов; M2 — inertia/COM тел без коллайдеров; M3 — слабые тесты; M4 — нет перф-замера; M5/M6/m1–m6 — недоделки/доки. Исправлено: B1 (нативные пружины/contact 0, custom twist только локти/колени, исправленные оси/neutral), M1 (inertia-aware `ComputeAngularImpulse`, `m_LimbImpactAngularSpeed=1.2`, no-repeat), M2 (`Spine_03`: COM `(-0.06,0,0)`, inertia `(0.0064,0.0086,0.0086)`; `Hand_L/R`: COM `(±0.07,0,0)`, inertia `(0.008,0.012,0.012)` — поднято с физически малого, чтобы кисти без коллайдеров не «хлестали»; `automaticInertiaTensor=false`), M3 (5 EditMode + 7 PlayMode, включая pure math, neutral pose, minimal-rig impulse, tone/drag, alloc, health-in-parent), M4 (probe/A-B), m1/M6 (сброс aim/lean/base, `ApplyImpulse` тоже даёт limb kicks, health lookup `GetComponentInParent`, skip sleeping/connectedIndex<0), edge-фиксы root-sync. Повторное ревью не запрашивалось.
- **Префаб/билдер:** `Unit.prefab` пересобран `UnitRagdollPrefabBuilder.Build()`: 16 Rigidbody, 15 CharacterJoint, 16 зон, 13 откалиброванных коллайдеров; `Spine_02/Spine_03/Neck/Hand_L/Hand_R` — тела/суставы без новых коллайдеров; цепочка `Spine_01→Spine_02→Spine_03→Neck→Head`, плечи→`Spine_03`, кисти→локти; idle `Interpolation=None`, `CollisionDetectionMode=Discrete` (активация → `Interpolate/ContinuousSpeculative`); `m_ToneProfiles` (15), нативные springs/`contactDistance`=0; нейтральные Euler: Shoulders `(0,45,45)`, Elbows `(0,0,-25)`, UpperLegs `(0,-8,0)`, LowerLegs `(0,0,-15)`, Spine_01/02/03 `(0,0,4)`, Head `(6,0,0)`, Neck `0`; кисти без PD-тонуса (tone 0) для устойчивости settle.
- **Код:** `UnitSpineHorizontalAim`/`UnitWeaponAiming`/`UnitSpineLean` очищают и не пишут aim-состояние в ragdoll; `IgnoreRagdollSelfCollision` по всем боевым коллайдерам зон; root-sync без аллокаций и без sync после settle; `UnitRagdollController` — нейтральный тонус/PD-моменты, deadband, затухание тонуса мёртвого, пауза на settle/drag/carry/near-rest; `UnitRagdollLimitMath` — twist-ramp локтей/коленей и inertia-aware импульс; `Shoulder_L/R`/`UpperLeg_L/R`; авто-settle: `m_MaxAutoSettleSeconds=5`, force-порог .8/2 (`m_ForceSettleMaxLinearSpeed=0.8`, `m_ForceSettleMaxAngularSpeed=2`), sleep .18/.65, near-rest .6/.35.
- **Тесты:** финальный targeted `TestResults/gate/20261226-141022`: EditMode 5/5, PlayMode 12/12 (7 ragdoll + `Ragdoll_NoFacingWrites` 1/1 + `AIUnitLifecyclePlayModeTests` 4/4), 0 failed/skipped; alloc-guard ужесточён до `Is.EqualTo(0L)` и перепроверен `20261226-141547` (PlayMode 1/1, alloc=0 B); `test-tiers` full 984/417, quick 984/233, long 0/184. Permanent alloc-guard `SteadyStateRootSyncAndSoftSpringTick_DoNotAllocate`; временные probe-тесты удалены. Тесты используют `Unit.prefab` напрямую (шаблоны `TestArena` могут быть старее).
- **Перф/A-B (probe, временный тест удалён):** `AlignRootToRagdollPosePreservingCurrentPose` ×2000 — 54.685 ms, 27.34 us/call, alloc 0 B; `UpdateSoftJointSprings` ×2000 — 23.186 ms, 11.59 us/tick, alloc 0 B; A/B settle: off/off 4.51 c, projection/off 4.41 c, off/preprocess 4.61 c, оба 4.58 c → оставлено off/off. Массы/`connectedMassScale` и dedicated-стенд выполнены в D-22 (см. §5, `Ragdoll-Report.md` §3).
- **D-22 (2026-12-26):** добавлены `RagdollPerfPlayModeTests` (Long, 15 ячеек), `PerfDiagBucket.Ragdoll`/`RagdollCapture` (только при `RagdollProfiling`), `UnitRagdollPrefabContractTests.CalibratedHitColliders_...`; отчёт `Ragdoll-Report.md`; ревью 1 `NEEDS_WORK` → фиксы, ревью 2 `PASS_WITH_MINOR`; исправлены находки стенда/full gate: захват `InventoryPickup` (`CacheReferences` только `UnitBodyHitZone`), idle `Interpolate` (теперь `None/Discrete` ↔ `Interpolate/ContinuousSpeculative`, включая drag/wake), stale `VisionDynamicOccluder` (`ResetForTests` в `VisionService.ResetForTests`). Clean-стенд `183928`: 144/100 1.99/5.71 мс, ragdoll 0.356; 144/50 1.03/3.31; idle 48/10 0.297/0.416, capture 0.0516, threadAlloc 0 B; A/B baseline keep 3.51, lightLimbs 3.24/jitter 8.50 не принят, cms0.5 4.01 reject. Full gate `183928`: Edit 987/987, Play 419/420, `tierIntegrity verified`; финальный full gate не перезапускался.
- **Не выполнено/открыто:** перезапуск full gate 420/420 после `VisionDynamicOccluder.ResetForTests`; ручная визуальная приёмка (падения, укрытие/лестница, взрыв, drag/carry, пробуждение); приёмка новых hit/Vision размеров (голова/голени, 33 варианта); сравнение 13-vs-16; `UnitRagdoll.physicsMaterial` не импортируется (default friction 0.6); `HipFire_UsesAimingSplitTorsoPitch` одиночным фильтром зависит от порядка (в классе 11/11). Оптимизация `CaptureBonePositions` закрыта в §8 (O(1) root-семпл, чистый замер не снимался).

## 6. DoD

- [x] Дефекты п.3 (aim-гейты, self-collision, неполный риг) закрыты тестами.
- [x] 16 RB/15 CharacterJoint/13 неизменных коллайдеров; builder воспроизводит раскладку.
- [x] Нет новых hot-path аллокаций; sync/GC-долг исправлен (`AlignRoot...`/soft-spring tick 0 B).
- [x] Twist-ramp локтей/коленей (native springs 0) + нейтральный тонус + затухание мёртвого + импульсы конечностям работают и проверены.
- [x] Dedicated perf-стенд (24/48/100/144 × R≤N + idle), A/B масс (baseline keep, cms0.5 reject), калибровка 13 коллайдеров без роста состава; method-замеры/оговорки записаны (`Ragdoll-Report.md`).
- [ ] Перезапуск full gate 420/420; ручная приёмка и приёмка hit/Vision новых размеров; 13-vs-16; оптимизация capture — открыты; targeted зелёные (`20261226-162433`, `191926`), clean full gate `183928` 419/420 с единственным не-ragdoll падением, исправленным и targeted 2/2.


## 7. Follow-up 2026-12-26 — продолжение из анимированной позы

- **Дефект:** при `SetRagdollActive(true)` из анимации (Aiming/Crouch/бег) юнит подпрыгивал и принимал T/rest-позу: `m_AutoSyncTransforms=0`, kinematic Rigidbody не следовали за Transform, `body.position`/якоря суставов были от rest-позы префаба.
- **Фикс:** `SyncKinematicBodiesToTransformsAndReanchorJoints` (Transform→body pose + `autoConfigureConnectedAnchor=false` + расчёт `connectedAnchor`; без глобального `Physics.SyncTransforms` на юнита) в активации/деактивации/wake/drag-restore; `CaptureBonePositions`+`animVelocity` переведены на `transform.position` с guard `animDt` и клампом `m_MaxAnimationVelocity`; угловая скорость анимации не добавлялась.
- **Тесты:** +3 PlayMode (`AnimatedPoseKnockout…`, `MovingAnimatedPoseKnockout…`, `MassAnimatedKnockout…`), `test-tiers` 987/423/236/187. Targeted: `20261226-205925` Edit 6/6, UnitRagdoll 10/10, FacingContinuity/RagdollPerf/Grenade passed (AimSplit — флейк нагрузки, SquadCombat 11/11 `210853`); `211008` RagdollPerf 3/3; helper x32 0.65 ms/0 B, mass 24 units 2.94 ms/0 B; animated pose после шага maxPos 0.001 м/maxAngle 0°. Full gate/ревью после follow-up не запускались; ручная приёмка — за владельцем. Per-bone `animVelocity` из этого follow-up заменён на root-only в §8.

## 8. Follow-up 2026-12-26 — root-only начальная скорость (боковой дрейф)

- **Дефект:** после §7 на попадании юнит стал заметно уезжать в бок: `[DefaultExecutionOrder(-20)]` `CaptureBonePositions` снимал `transform.position` 16 костей до процедурных `UnitWeaponAiming` (65), `AnimatorHandIk` (250), `UnitSpineHorizontalAim` (-10), `UnitSpineLean` (0); разовый сдвиг IK/aim давал каждой кости свою `animVelocity`, а `SetRagdollActive(true)` — боковую скорость. Pose sync/reanchor сил не добавлял; `m_LimbImpactAngularSpeed=1.2` даёт только вращательный kick, не трансляцию.
- **Фикс:** `UnitRagdollController` хранит только `m_RootPositionPrevious`/`m_HasRootPositionPrevious`; `CaptureBonePositions` пишет `transform.position` корня (O(1)); `SetRagdollActive(true)` считает один `commonVelocity` из `(transform.position - m_RootPositionPrevious)/dt` с guard `dt>0.0001`, deadzone `0.05 м/с`, fallback `NavMeshAgent.velocity` и клампом `m_MaxAnimationVelocity=10`; одинаковая скорость всем 16 телам, `angularVelocity=0`; семпл сбрасывается после деактивации (`AlignRoot/RestoreInitialPose`) и следующий кадр покоя даёт ноль. Pose sync/reanchor и limb-импульсы без изменений, префаб/13 коллайдеров не тронуты.
- **Тесты:** `UnitRagdollPlayModeTests` 11/11 (`20261226-214533`): новый `ProceduralLimbPoseKnockout_DoesNotInjectLateralVelocity` (root статичен, меняются spine/руки → все тела 0 скорости) и переименованный `MovingRootKnockout_InheritsCommonBoundedVelocity` (движение корня → одинаковая ограниченная скорость всех тел, направление по root); `AnimatedPoseKnockout…`/`MassAnimatedKnockout…`/деактивация сохранены. `test-tiers` full 987/424, quick 987/237, long 0/187.
- **Доказательства:** `20261226-214647`: EditMode 6/6, PlayMode 76/76 (64 Long: `FacingContinuityTests`, `RagdollPerfPlayModeTests`, `SquadCombatTests`, Grenade); `20261226-214533`: UnitRagdoll 11/11; `[RagdollAnimatedPose] maxPositionDelta=0.0010 (Hand_L) maxAngleDelta=0.00`, `[RagdollSyncPerf] Helper x32=0.80ms alloc=0B; MassActivation units=24 ms=3.19 alloc=0B`. Full gate/ревью не запускались (решение владельца); ручная приёмка попаданий/движения — за владельцем.
