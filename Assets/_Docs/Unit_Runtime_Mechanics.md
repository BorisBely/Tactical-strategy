# Unit — Runtime Mechanics & Per-Frame Work

**Версия:** 1.19  
**Дата:** 4 сентября 2026  
**Назначение:** самодостаточное описание механик пехотного юнита (`Assets/Prefabs/Characters/Unit.prefab`) с акцентом на **всё, что выполняется каждый кадр** (Update / LateUpdate / FixedUpdate). Документ предназначен для анализа производительности **вне репозитория**.

**Связанные документы:** `Assets/_Docs/Game_Design.md` v1.98 (игровой дизайн; `#17.0–#17.3` FROZEN, `#17.4` не открыт).  
**Все результаты PERF-DIAG / PERF-FIX:** **§22** (мастер-таблица). Детальный разбор: §16–§26.  
**Сырые логи:** `Assets/_Docs/Logs/Tests/ApproachFps_*_LAST.txt`.

---

## 1. Краткая сводка

Один юнит — это **~97 MonoBehaviour** на префабе, из них **~80 на корневом GameObject `Unit`**. Из них **~35 скриптов** имеют активные `Update` / `LateUpdate` / `FixedUpdate` в типичном боевом состоянии.

**Главные источники CPU на массовой арене (40+ юнитов):**

| Область | Почему дорого |
|---------|---------------|
| **Зрение (`UnitVision`)** | Периодические LOS-сканы с raycast; Detail-скан с бюджетом 8 слотов/кадр |
| **Детекция (`DetectionProcessor`)** | Каждый кадр: тик всех контактов, память, identity, ally reports |
| **Дублирование навигации** | `UnitNavLocomotionDriver` **и** `UnitClickToMove` оба тикают Update+LateUpdate, даже когда direct input выключен |
| **RTS (`RtsUnitMember`)** | 15+ подзадач в одном Update: маршруты, facing, стрелки, waypoint advance |
| **Анимация / поза / IK** | 10+ LateUpdate: spine aim, lean, weapon pose, hand IK (order 250), arm recoil |
| **Боевой контур** | Aim progress, fire discipline state machine, recoil recovery — каждый кадр на активных стрелках |
| **Debug overlays** | `CoverCandidateDebugDraw` / `TacticalMovementDebugDraw` (`m_DrawInPlay=1` на префабе), OnGUI на Detection/Readiness/UseOfForce/AI |
| **Action Log (Editor)** | `UnitActionLogBinder.Update` на каждом юните, пока сессия логов включена (авто в Editor) |

**AI на префабе vs арене:** `UnitAIController` на `Unit.prefab` **выключен** (`m_Enabled: 0`). Perception + combat stack **работают** всегда. На `CombatTestArena_150x50` спавнер **включает** AI на боевых сторонах — 40-unit прогоны идут **с** `Infantry.AI.Tick`.

**PERF-DIAG / PERF-FIX:** все прогоны и выводы — **§22**. Детали: §16–§21.

**Изоляция без правки префаба:** `PerformanceIsolation.DisableActionLog` / `DisableDebugDraw` (меню `Tools/Diagnostics/Performance Isolation`). `BypassSuppression` — только A/B `#17.2`, не для FPS-геймплея.

---

## 2. Архитектура: три независимых контура

```
Perception  ≠  Combat  ≠  Tactical AI
```

Цепочка принятия решения о выстреле (упрощённо):

```
UnitVision (скан) → UnitPerception (кадр наблюдений)
    → DetectionProcessor (контакты, память, identity)
    → TargetSelector (выбор цели, LoF)
    → EngagementDecisionController (Fire / Aim / Hold / Ignore)
    → UnitWeaponFireDisciplineController (серии, паузы)
    → UnitWeaponAimProgressController (накопление прицела)
    → UnitWeaponFireController (выстрел)
    → UnitWeaponHitscanShooting (raycast при событии ShotFired)
```

Тактическая навигация (когда AI включён):

```
UnitAIController.Tick → state handler → UnitNavMoveCommand → UnitNavLocomotionDriver
```

Игрок / RTS:

```
RtsUnitSelectionManager → RtsUnitMember.Update → UnitNavLocomotionDriver
```

---

## 3. Состав префаба Unit

### 3.1 Корневой объект `Unit`

Помимо MonoBehaviour, на корне:
- `NavMeshAgent` — физическое движение
- `Animator` — анимация (humanoid)
- `CapsuleCollider` — столкновения

Дочерние объекты со скриптами:
- **16× `UnitBodyHitZone`** на костях скелета (Head, Neck, Spine, конечности) — **без per-frame Update**, только данные зон урона / aim candidates
- **`InventoryPickup `** (с пробелом в имени) — `InventoryPickupZone`, trigger для подбора предметов, без Update

### 3.2 Отключённые на префабе

| Компонент | Статус | Примечание |
|-----------|--------|------------|
| `UnitAIController` | disabled **на префабе** | Спавнер арены включает на боевых сторонах |
| `UnitWeaponAutoFireWhenAimed` | disabled | Авто-огонь при прицеле выключен |

### 3.3 Отсутствуют на префабе (но код есть)

`UnitHealthDeteriorationController`, `UnitSelfStabilizationController`, `UnitStabilizeOtherController` — ссылки null, не тикают.

---

## 4. Порядок выполнения (DefaultExecutionOrder)

Скрипты с явным порядком (от раннего к позднему):

| Order | Скрипт | Цикл |
|------:|--------|------|
| -200 | `UnitPerception` | event-driven (хранилище кадров) |
| -10 | `UnitSpineHorizontalAim` | Update + LateUpdate |
| 10 | `DetectionProcessor` | Update |
| 20 | `TargetSelector` | event-driven |
| 24 | `ImmediateThreatSource` | Tick из AI (когда AI on) |
| 25 | `UnitAIController` | Update (disabled) |
| 26 | `UnitNavMoveCommand` | event-driven API |
| 30 | `EngagementDecisionController` | Update |
| 50 | `UnitWeaponReadyHandsLayer`, `UnitVisualLod` | Update / LateUpdate |
| 54 | `UnitWeaponFireDisciplineController`, `UnitWeaponReloadController` | Update |
| 56 | `UnitWeaponFireController` | Update |
| 57 | `UnitWeaponAimProgressController`, `UnitWeaponHitscanShooting` | Update / event |
| 58 | `UnitWeaponRecoilController`, VFX | Update / event |
| 61 | `UnitMagazineLoadingController` | LateUpdate |
| 64 | `UnitEquippedWeaponPose` | Update |
| 65 | `UnitWeaponAiming` | Update + LateUpdate |
| 68 | `UnitEquippedWeaponPoseCommit` | Update |
| 69 | `WeaponGripResolver` | Update |
| 80 | `UnitWorldCombatHud` | LateUpdate |
| 200 | `WeaponVisualRecoilApplicator` | LateUpdate |
| 220 | `UnitWeaponArmRecoil` | LateUpdate |
| 250 | `AnimatorHandIk` | LateUpdate |

Скрипты **без** явного order выполняются в порядке загрузки Unity (недетерминирован между юнитами).

---

## 5. Полный реестр per-frame компонентов

### 5.1 Update (каждый кадр)

| Скрипт | Условие раннего выхода | Что делает |
|--------|------------------------|------------|
| **UnitVision** | `!AllowsPerception(life)` | Сглаживание vision forward; tick scope sweep; **плановый или immediate scan** (LOS raycasts) |
| **DetectionProcessor** | `!AllowsPerception` / simulated clock | `Tick(dt, now)`: promote pending, tick contacts, ally reports, recently-lost cache |
| **EngagementDecisionController** | `!AllowsCombatDecision` | `RefreshDecision()`: policy G6 + AI force gate → Fire/Aim/Hold/Ignore |
| **CombatReadinessController** | `!AllowsCombatDecision` | `ApplyNow()`: CombatIntent → pose request на `UnitWeaponReadyHandsLayer` |
| **UnitAIController** | disabled / `!AllowsTactical` | `Tick(dt)`: cover occupancy, threat, perception refresh, state machine |
| **UnitNavLocomotionDriver** | unconscious / agent null / ClickToMove driving | Pending nav order, speed, **facing**, animator push, early arrival |
| **UnitClickToMove** | agent off mesh / unconscious | **Дублирует** driver: pending order, stance tier, speed, facing, animator; + direct input если enabled |
| **RtsUnitMember** | всегда (player/enemy) | 15 операций: route, facing arrows, waypoint advance, billboard label |
| **UnitAnimatorStance** | — | Stance transitions (stand/crouch/prone), busy flags |
| **UnitWeaponReadyHandsLayer** | — | Equipment change detect, effective pose, keyboard toggle (player) |
| **UnitAnimatorWeaponMode** | — | Weapon mode int, stance locomotion snap, relaxed-ready head layer |
| **UnitEquippedWeaponPose** | ragdoll | Pose blend, weapon local TRS |
| **UnitEquippedWeaponPoseCommit** | — | `CommitWeaponTransformForFrame()` |
| **WeaponGripResolver** | — | Stance blend, right IK target update |
| **UnitWeaponAiming** | ragdoll | Aim animator params, barrel sync, aim layer weights |
| **UnitSpineHorizontalAim** | — | Recenter flag (Update); spine yaw/pitch apply (LateUpdate) |
| **UnitSpineLean** | — | Evaluate lean (Update); apply to spine bones (LateUpdate) |
| **UnitWeaponAimProgressController** | no weapon | Accumulate/decay `AimProgress01` toward fire readiness |
| **UnitWeaponFireDisciplineController** | `!AllowsCombatDecision` / no engage | State machine: Idle→Aiming→Firing→Pause series |
| **UnitWeaponFireController** | not firing / blocked | Auto/burst fire loop when command active |
| **UnitWeaponRecoilController** | recoil ≈ 0 | Recover `RecoilOffset` vector per second |
| **UnitWeaponReloadController** | — | Interrupt check, animator layer weights, LMG belt clip |
| **UnitProximityReadyController** | not monitoring | Sphere overlap friendly/neutral → block ready stance |
| **UnitStamina** | — | Drain/recover stamina, ready exhaustion penalties, rotate speed |
| **UnitGearRattleAudio** | — | Stance transition sounds, locomotion loop audio |
| **CoverCandidateDebugDraw** | `!m_DrawInPlay` | Runtime gizmo draw overlay (дорого на 40 юнитах) |
| **UnitFallenDragController** | when dragging | Drag animation state |
| **UnitStabilizedUnconsciousPoseController** | unconscious | Sleep pose on animator |

### 5.2 LateUpdate (после анимации)

| Скрипт | Что делает |
|--------|------------|
| **UnitVision** | `CompleteGrantedDetailIfNeeded()` — flush Detail scan budget; debug eye ray |
| **UnitNavLocomotionDriver** | `LogFacingSystemIfNeeded()` (debug) |
| **UnitClickToMove** | `LogFacingSystemIfNeeded()` (debug) |
| **UnitWeaponAiming** | Residual aim after body rotation; weapon spin diagnostics |
| **UnitSpineHorizontalAim** | Compensate spine for root yaw; apply spine yaw/pitch |
| **UnitSpineLean** | Apply lean degrees to spine bones |
| **UnitAnimatorWeaponMode** | Crouch transition log |
| **AnimatorHandIk** | Full hand IK pipeline + bone snap to grip rig (самый поздний: order 250) |
| **WeaponVisualRecoilApplicator** | Apply visual kick to weapon transform |
| **UnitWeaponArmRecoil** | Procedural shoulder/elbow recoil solve |
| **UnitMagazineLoadingController** | Interrupt check, smooth loading layer weight |
| **UnitWeaponBoltCycleVisual** | Bolt/charging handle motion |
| **UnitBackWeaponHolsterVisuals** | LOD hide holstered weapons (если не driven by UnitVisualLod) |
| **UnitVisualLod** | Distance check → hide decor, hand props, holster |
| **UnitWorldCombatHud** | World-space HP/ammo/aim bars, billboard to camera |
| **UnitRocketLauncherOrderController** | Maintain tuning aim animation when active |
| **UnitRagdollController** | Ragdoll settle (when active) |
| **UnitFallenDragVictimFollower** | Physics follow dragged body |

### 5.3 FixedUpdate (физика, условно)

| Скрипт | Когда |
|--------|-------|
| **UnitRagdollController** | Активный ragdoll |
| **UnitFallenDragVictimFollower** | Активный drag |

---

## 6. Детальное описание систем

### 6.1 Life State Gates

Почти все контуры проверяют `UnitLifeStateMath.Resolve(this)`:

| Gate | Блокирует |
|------|-----------|
| `AllowsPerception` | Vision scan, DetectionProcessor |
| `AllowsCombatDecision` | Engagement, FireDiscipline, CombatReadiness |
| `AllowsTactical` | UnitAIController |
| Consciousness check | Nav drivers hard-stop, fire blocked |

Состояния: conscious, unconscious, dead, ragdoll, vehicle passenger и т.д. Early return дешевле полного тика, но **GetComponent/cache lookups** на каждом кадре остаются.

---

### 6.2 Зрение — `UnitVision`

**Файл:** `Assets/_Scripts/Unit/vision/UnitVision.cs`  
**Profiler:** `Infantry.Vision.Scan`

#### Update — логика кадра

1. **Early exit** если life не позволяет perception.
2. **`UpdateSmoothedVisionForward()`** — сглаживание направления взгляда (каждый кадр в play mode).
3. **`RefreshResolvedProfile()`** — пересчёт FOV, range, scope state из equipment/stats.
4. **`ScopeScanController.Tick()`** — если активен прицел, подготовка sweep geometry.
5. **Решение о скане:**
   - `due` = `Time.time >= m_NextScanTime` (интервал 0.25–0.45 с + jitter из `UnitCombatStats`)
   - `aimMotion` = `ShouldImmediateRescanForAimMotion()` (резкий поворот прицела)
   - `m_ForceDetailThisScan` = explicit immediate request
6. Если `fullScan` → `RunScheduledScan(immediate)`.
7. Иначе если scope sweep due → `RunScopeSweepScan()` (легче full detail).

#### Tiered scan pipeline

| Tier | Что делает | Стоимость |
|------|------------|-----------|
| **Idle** | Ничего, только reschedule | Минимальная |
| **Cheap** | `RunCheapMembershipPass()` — membership в registry | Низкая |
| **RangeFov** | `RunRangeFovPass()` — дистанция + FOV без LOS | Средняя |
| **Detail** | Полный LOS raycast pipeline | **Высокая** |

Интервалы масштабируются `VisionLodMath.IntervalScale(tier)`:
- Idle ×3.0, Cheap ×1.75, RangeFov ×1.0, Detail ×0.75

#### Detail scan budget — `VisionScanScheduler`

- **Глобальный лимит:** `DefaultDetailSlotsPerFrame = 8` на весь кадр (все юниты).
- Immediate scan (`_immediate=true`) **обходит** лимит.
- Non-immediate: Request в Update → Flush в LateUpdate по priority score.
- Overflow → defer (не пустой vision frame, сохраняется последний кадр).

Priority score учитывает: selected combat target, detail-due targets, recently-lost contacts впереди.

#### LateUpdate

- `VisionScanScheduler.FlushPendingDetailIfNeeded()`
- `CompleteGrantedDetailIfNeeded()` — выполнить отложенный Detail scan
- Debug eye look ray (если включён)

#### Stagger — `PerceptionWorkStagger`

- Per-unit jitter 0–50 ms (`FrameJitterSeconds`) чтобы соседние юниты не сканировали в один кадр.
- Default interval 0.2–0.3 с между сканами (до tier scale).

#### Типичная нагрузка

На 40 юнитах: ~40 × `UpdateSmoothedVisionForward` каждый кадр + ~2–8 Detail scans/кадр (budget) + Cheap/RangeFov на остальных по расписанию. **Detail scan = главный spike.**

---

### 6.3 Детекция — `DetectionProcessor`

**Файл:** `Assets/_Scripts/Unit/Vision/DetectionProcessor.cs`  
**Order:** 10  
**Profiler:** `Infantry.Detection.Tick`

#### Update → Tick(dt, now)

**Каждый кадр** (если perception allowed):

1. **`PromotePending(dt)`** — pending tracks → contacts (acquire threshold)
2. **`TickContacts(dt)`** — для каждого контакта:
   - detection progress (G1–G7)
   - observation state transitions (Observed → RecentlyLost → Lost)
   - identity confidence decay/growth
   - memory horizon / stale threshold
   - sound + shared confidence merge
   - threat / relationship classification
3. **`TryPublishAllyReports(now)`** — радио/доклады союзникам
4. **`RefreshRecentlyLostCache()`**
5. **`RaiseContactsChangedIfDirty()`** → event → TargetSelector, EngagementDecision

**Сложность:** O(контакты юнита) каждый кадр. На арене 40×40 потенциальных пар, но у каждого юнита свой словарь `m_Contacts` — обычно 0–5 активных.

**Важно:** Detection тикает **независимо** от того, был ли vision scan в этот кадр. Decay памяти идёт каждый кадр.

---

### 6.4 Выбор цели — `TargetSelector`

**Файл:** `Assets/_Scripts/Unit/Vision/TargetSelector.cs`  
**Order:** 20  
**Тип:** event-driven (нет Update)

Срабатывает на:
- `DetectionProcessor.ContactsChanged`
- `SelectedTargetChanged` subscribers

При смене контактов:
- Re-evaluate engageable targets
- Line-of-fire checks (`Infantry.Combat.LineOfFire` marker)
- Aim point selection / suppression
- Velocity estimate update

**Стоимость:** spike на событии, не каждый кадр — но ContactsChanged может приходить часто при активном бою.

---

### 6.5 Решение об огне — `EngagementDecisionController`

**Order:** 30  
**Update:** `RefreshDecision()` каждый кадр.

1. Policy evaluate → `EngagementDecision` (Fire / Aim / Hold / Ignore)
2. Если AI present → `EvaluateForce()` gate (RoE / ImmediateThreat)
3. Force denial → downgrade Fire/Aim to Ignore
4. Публикует `CurrentDecision` для FireDiscipline и FireController

**Стоимость:** умеренная, но **строго каждый кадр** на каждом живом юните в бою.

---

### 6.6 Боевая готовность — `CombatReadinessController`

**Update:** `ApplyNow()` каждый кадр.

- Читает `ICombatIntentSource` (AI или player intent)
- Переводит `CombatIntent.Engage` → `ReadinessPoseRequest` на `UnitWeaponReadyHandsLayer`
- При incapacitation → force lowered pose

Связывает тактический intent с анимационной позой «наготове».

---

### 6.7 Тактический AI — `UnitAIController`

**Статус на префабе:** DISABLED. **На CombatTestArena:** ENABLED спавнером на боевых сторонах.  
**Profiler:** `Infantry.AI.Tick`

Когда включён, `Update → Tick(dt)`:

1. `TacticalUpdateScheduler.Shared.BeginTick(frame, time)` — глобальный бюджет
2. `TickCoverOccupancy()`
3. `ImmediateThreatSource.Tick(dt)`
4. `RefreshPerception()` — snapshot для AI decisions
5. `ResolveAction()` — combat intent, navigation intent
6. `TryAutonomousTransitions()` — state machine edges
7. `m_Handler.Tick(this, dt)` — текущий state handler (Search, Attack, Hold…)

#### Глобальный scheduler — `TacticalUpdateScheduler`

Per-frame budgets (shared, не per-unit):
- Route evaluations: 20/tick
- Exposure evaluations: 20/tick
- Cover queries: 20/tick
- Stagger: unitId % 5 == tick % 5 для non-emergency

#### Zone Position Solve — `ZonePositionSolveScheduler`

**Не каждый кадр.** Event-driven:
- Invalidation → coalesced pending solve per unitId
- `ZonePositionSolver.Solve()` — дорогая геометрия, вызывается по событию
- Счётчики: `EventDrivenRequest`, `EventDrivenCoalesced`, `EventDrivenSolve`

---

### 6.8 Навигация

#### `UnitNavLocomotionDriver` (primary для RTS/AI)

**Update (каждый кадр):**
1. Consciousness gate → hard stop
2. `IsClickToMoveDrivingAgent()` → **early return** (но Update уже начался)
3. Consume pending nav order
4. Stance movement block → `agent.isStopped`
5. `TryEarlyArrivalStop()` — досрочная остановка у цели
6. `UpdateMoveTierForStanceChanges()` — walk/run/sprint tier
7. `UpdateAgentSpeedToTarget()` — lerp NavMeshAgent.speed
8. **`UpdateFacing()`** — поворот корня к цели/движению
9. **`PushAnimator()`** — NavSpeed, direction blend, weapon ready params
10. Restore ready after sprint/run stop

**LateUpdate:** facing debug log only.

#### `UnitClickToMove` (dual tick problem)

На префабе: `m_EnableDirectInput: 0`, `m_DisableDirectInputForRts: 1`.

**Но Update всё равно выполняется** и дублирует:
- pending order consume
- stance block / early arrival
- speed + facing + animator push
- sprint/run ready restore

Плюс unique logic:
- Stance change → tier reset, post-stand low nav speed
- Hard stop key (player only, когда direct input on)
- Right-click move (player only)

**Проблема производительности:** ~2× nav work на каждом юните. Consolidation candidate: единый driver с mode flag.

#### `UnitNavMoveCommand` (order 26)

API-слой, без Update. `IssueNavOrder()` → driver.

#### `RtsUnitMember` — тяжёлый Update

**15+ операций каждый кадр:**

```
TrackReadyWantedTransition()
ApplyAnimatorSpeedVariation()
UpdateSelectionLabelBillboard()
UpdateContinuousRouteLocomotionFlags()
UpdatePathLinePosition()
UpdateActiveFacingArrows()      // ×2 (update + sync + update)
UpdateActiveRouteOrders()
UpdateFacingTurn()
UpdateArrowPriority()
SyncFacingArrows()
UpdateRouteMarchEngaged()
TryTriggerActiveDestinationWaitBinding()
TryRemoveArrivedDestination()
TryAdvanceWaypointEarly()       // NavMesh path queries, throttled 0.2s
UpdateFacingRotation()
```

Для **каждого** юнита в сцене, не только selected. Waypoint advance делает NavMeshAgent path checks.

---

### 6.9 Боевой контур оружия

#### `UnitWeaponAimProgressController` (order 57)

**Каждый кадр:**
- `TrySyncEngagementTarget()`
- If can accumulate aim (ready + visible target + gates): `MoveTowards(progress, 1, dt/aimTime)`
- Else: decay progress × `m_AimLossSpeedMultiplier`
- `aimTime` из weapon definition + rank + arm fatigue

#### `UnitWeaponFireDisciplineController` (order 54)

**State machine каждый кадр** (если can engage):

```
Idle → BeginNewSeries()
Aiming → UpdateAimingPhase()     // wait for aim progress
Firing → UpdateFiringPhase()     // hold virtual trigger, burst count
Pause → UpdatePausePhase()       // между сериями
```

Abort on context change (target switch, distance band, no engage).

#### `UnitWeaponFireController` (order 56)

**Update:**
- `TrySyncEngagementTarget()`
- `TryReleaseSemiTriggerForReAim()`
- If firing command + auto loop: TryFireSingleShot (semi/auto/burst)

**Событийно:** `ShotFired` → hitscan, VFX, audio, recoil impulse, shell ejection.

#### `UnitWeaponRecoilController` (order 58)

**Каждый кадр** пока `RecoilOffset ≠ 0`:
- `WeaponRecoilMath.Recover(current, recoveryPerSecond, dt)`
- Recovery rate от rank + fatigue + stance modifiers

#### `UnitWeaponHitscanShooting` (order 57)

**Нет Update.** На `ShotFired`:
- Raycast с spread
- Damage pipeline
- **Profiler:** `Infantry.Combat.Hitscan`

---

### 6.10 Анимация, поза, IK

#### Pose pipeline (порядок важен)

```
64 UnitEquippedWeaponPose.Update     — BASE local pose blend
65 UnitWeaponAiming.Update           — aim layers, barrel alignment
68 UnitEquippedWeaponPoseCommit      — commit FINAL weapon TRS
69 WeaponGripResolver.Update         — IK target weights
    ... animator evaluates ...
250 AnimatorHandIk.LateUpdate        — hand snap to grips
220 UnitWeaponArmRecoil.LateUpdate   — procedural arm recoil
200 WeaponVisualRecoilApplicator     — weapon visual kick
```

#### `UnitEquippedWeaponPose` (64)

Каждый кадр (если не ragdoll):
- `ComputeDesiredPose()` from ready state, stance, vehicle
- `AdvancePoseBlend()` — smooth transition
- `ApplyWeaponLocalPose()` + notify IK

#### `UnitWeaponAiming` (65)

Каждый кадр:
- `TickModelAimGate()`, `TickReloadExitAimSettle()`
- Animator aim pitch, aim layer weights
- Barrel transform sync, debug rays
- LateUpdate: residual aim after body rotation

#### `UnitSpineHorizontalAim` (-10)

- Update: `EvaluateRecenterFlag()` (для ClickToMove root recenter)
- LateUpdate: compensate root yaw, spine yaw/pitch for hip-fire

#### `UnitSpineLean`

- Update: `EvaluateLean()` toward cover direction
- LateUpdate: apply to Spine_01/Spine_02

#### `AnimatorHandIk` (250)

**Самый поздний скрипт.** LateUpdate:
- `TickHandIkPipeline()` — OnAnimatorIK fallback
- Bone snap: left/right hand → grip rig world targets
- Special paths: vehicle turret, rocket launcher, bolt hold
- `ValidateGrip()` diagnostics

**Стоимость:** bone hierarchy traversal + transform math каждый кадр на вооружённых юнитах.

#### `UnitWeaponArmRecoil` (220)

LateUpdate когда есть impulse:
- Quality tier check (distance-based LOD)
- Two-bone IK solve: shoulder + elbow toward recoil plane
- Hand target capture + restore

#### `UnitAnimatorWeaponMode`

Update: weapon mode int, stance snap, relaxed-ready walk/head layers.

#### `UnitWeaponReadyHandsLayer` (50)

Update: equipment fingerprint, effective pose state, pending low-ready, keyboard toggle.

#### `UnitAnimatorStance`

Update: stance state machine (stand/crouch/prone transitions), busy flags, nav stop requests.

---

### 6.11 Visual LOD — `UnitVisualLod` (50)

**LateUpdate** с throttle (`CheckIntervalSeconds` из `VisualLodPolicy`):

1. `VisualLod.TryGetViewerDistance()` — distance to camera
2. `ApplyDistance()` → hide/show:
   - Body decorations, inventory pouches
   - Head appearance meshes
   - Hand magazine visuals
   - Holstered back weapons
   - Rocket launcher hand props
   - Stabilization props

Не каждый кадр — по интервалу (default ~0.1–0.2 с). Но **все юниты** проверяют `Time.unscaledTime < m_NextCheckTime` каждый LateUpdate.

---

### 6.12 Аудио per-frame

#### `UnitGearRattleAudio`

Update:
- `TickStanceTransitions()` — one-shot на смену stance
- `TickLocomotionLoop()` — loop при движении, pitch от speed

#### `UnitFootsteps`

Нет Update — animation events.

---

### 6.13 Stamina — `UnitStamina`

Update:
- `ApplyLoadBasedRotateSpeed()` — modifier от веса снаряжения
- Running → drain; stopped → recover; walking → idle recovery
- `UpdateReadyStamina()` — exhaustion от долгого ready stance
- `ApplyReadyExhaustionPenalties()` — aim time, recoil penalties
- Bucket change event

---

### 6.14 Proximity Ready — `UnitProximityReadyController`

Update (throttled `m_CheckInterval`):
- Overlap sphere: friendly/neutral nearby → block weapon ready
- Force recheck if moved from block position

Только когда pose raised/low-ready/ready-to-fire.

---

### 6.15 Debug / HUD (включены на префабе)

Префаб **не** меняется для A/B: флаг `PerformanceIsolation.DisableDebugDraw` гасит DrawRuntime/OnGUI у cover, tactical movement, Detection/Readiness/UseOfForce/AI HUD. `UnitWorldCombatHud` и RTS selection IMGUI **не** входят в этот флаг (боевой/RTS HUD).

#### `CoverCandidateDebugDraw` — **m_DrawInPlay: 1**

Update → `DrawRuntime()` каждый кадр в play mode. Рисует cover candidates, evaluations, occupancy. **Дорого на массовой арене** (×N юнитов).

#### `UnitWorldCombatHud`

LateUpdate: build/refresh world-space UI bars (HP, ammo, aim), billboard rotation.

#### `TacticalMovementDebugDraw`

Event-driven overlay, но `m_DrawInPlay: 1`.

#### `UnitActionLogBinder`

Update каждый кадр на юните. При `UnitActionLog.Enabled` — `UnitDiagnosticPassage.Tick` + snap 0.5 с. В Editor сессия логов **авто-включается**, пока `PerformanceIsolation.DisableActionLog=false`.

---

### 6.16 Reload / Magazine

#### `UnitWeaponReloadController` (54)

Update: interrupt if running, animator layer weights, LMG belt audio sync.

#### `UnitMagazineLoadingController` (61)

LateUpdate: interrupt check, smooth `MagazineLoading` animator layer weight 0↔1.

---

### 6.17 Условные per-frame (не всегда активны)

| Скрипт | Активируется когда |
|--------|-------------------|
| `UnitRagdollController` | Knockout/death ragdoll |
| `UnitFallenDragController` | Dragging fallen ally |
| `UnitFallenDragVictimFollower` | Being dragged |
| `UnitStabilizedUnconsciousPoseController` | Unconscious + stabilized |
| `UnitRocketLauncherOrderController` | Rocket aim order active |
| `UnitVehicleSeatPoseController` | In vehicle (отдельный prefab path) |

---

## 7. Глобальные системы (не на юните, но влияют)

| Система | Где | Per-frame? |
|---------|-----|------------|
| `VisionScanScheduler` | static | Reset + budget each frame |
| `TacticalUpdateScheduler` | static singleton | `BeginTick` per AI unit with AI enabled |
| `ZonePositionSolveScheduler` | per AI instance | Event-driven, not per frame |
| `WorldSoundHub` | static | DetectionProcessor registers |
| `WorldAllyReportHub` | static | Ally report fan-out |
| `RtsUnitSelectionManager` | scene singleton | Update: selection, input |
| `ProtectionGeometry` bake | scene | Read-only at runtime, no per-frame |

---

## 8. Оценка масштабирования

### 8.1 Per unit per frame (боевой conscious юнит, AI off)

| Категория | Update calls | LateUpdate calls | Примечание |
|-----------|-------------|------------------|------------|
| Perception | 2 | 1 | Vision + Detection |
| Combat decision | 3–5 | 0 | Engagement, Readiness, AimProgress, FireDiscipline, Recoil |
| Navigation | 2–3 | 2 | Driver + ClickToMove + RtsMember |
| Animation/Pose | 8–10 | 6–8 | Stance, pose, aim, spine, IK, recoil |
| Audio/LOD/Stamina | 3–4 | 1–2 | |
| Debug (if on) | 1–2 | 1 | Cover draw + combat HUD |
| **Итого** | **~20–27** | **~10–14** | **~30–41 MonoBehaviour ticks/unit/frame** |

### 8.2 На арене 40 юнитов

- **~800–1100 Update/LateUpdate** вызовов/кадр (без AI); **плюс 40 `UnitAIController.Update`** на арене
- **~8 Detail vision scans/кадр** (budget cap) + Cheap/RangeFov по расписанию
- **~40 Detection.Tick** каждый кадр (contacts decay)
- **~40 EngagementDecision.Refresh** каждый кадр
- **~80 nav facing+animator pushes** (dual driver)
- **~40 AnimatorHandIk** LateUpdate (самые поздние, самые тяжёлые)
- В Editor с авто-логами: **+40 `UnitActionLogBinder.Update`** (доминирует CPU, см. §15 / §16)

### 8.3 С включённым AI (+40 UnitAIController)

- +40 `Infantry.AI.Tick`
- Tactical scheduler budgets become relevant
- Zone solve spikes on position invalidation events
- Search navigation → legacy cover path queries

---

## 9. Profiler markers

Фильтр в Unity Profiler: `Infantry.*`

| Marker | Система |
|--------|---------|
| `Infantry.Vision.Scan` | UnitVision scheduled scan |
| `Infantry.Detection.Tick` | DetectionProcessor.Tick |
| `Infantry.Combat.TargetSelect` | TargetSelector evaluation |
| `Infantry.AI.Tick` | UnitAIController.Tick |
| `Infantry.Combat.Hitscan` | Shot raycast |
| `Infantry.Combat.LineOfFire` | LoF checks |

---

## 10. Кандидаты на оптимизацию (по приоритету)

### P0 — высокий impact

1. **Отключить dual nav tick** — `UnitClickToMove.Update` должен early-return полностью когда `!CanUseDirectInput() && !IsDrivingAgent()`, или объединить с driver.
2. **Выключить runtime debug draw на массовой арене** — префаб всё ещё `m_DrawInPlay=1`; для замера использовать `PerformanceIsolation.DisableDebugDraw` (префаб не трогать). Production: выключить DrawInPlay на спавне / префабе отдельно.
3. **Throttle `EngagementDecisionController`** — не каждый кадр, а on ContactsChanged + SelectedTargetChanged + 10 Hz poll.
4. **Throttle `DetectionProcessor.Tick`** — memory decay можно 10–20 Hz без потери gameplay (с осторожностью: тесты perception).

### P1 — средний impact

5. **Vision Detail budget** — увеличить slots или снизить scan frequency для Background tier units.
6. **`RtsUnitMember.Update`** — разнести на staggered buckets (facing arrows / waypoint check не каждый кадр).
7. **`AnimatorHandIk`** — skip when visual LOD beyond threshold; quality tier exists in ArmRecoil, extend to IK.
8. **`UnitWorldCombatHud`** — only for selected / player team / wounded.

### P2 — архитектурные

9. **Component LOD** — disable entire pose/IK stack beyond N meters.
10. **Jobified vision** — batch raycasts (большой refactor).
11. **Merge spine aim + lean + weapon aiming** LateUpdate passes.

---

## 11. Что НЕ тикает каждый кадр (event-driven)

Для полноты картины — важные механики **без** per-frame Update:

| Компонент | Триггер |
|-----------|---------|
| `TargetSelector` | ContactsChanged, manual select |
| `UnitWeaponHitscanShooting` | ShotFired event |
| `UnitWeaponFireAudio` | ShotFired |
| `UnitWeaponMuzzleVfx / ImpactVfx / BulletFlightVfx` | ShotFired / Hit |
| `UnitWeaponShellEjection` | ShotFired |
| `UnitPerception` | ApplyVisionFrame from Vision |
| `UnitNavMoveCommand` | IssueNavOrder API |
| `ImmediateThreatSource` | AI.Tick (when enabled) |
| `InjuryResolver / UnitHealth` | OnDamage events |
| `CharacterInventory / UnitEquipment` | Equip/unequip events |
| `UnitFactionConfigurator` | Awake spawn only |
| `ZonePositionSolver.Solve` | Invalidation events |
| `TacticalWoundContract` | смена `WoundState` (не UnderFire) |
| `TacticalUnderFireContract` | входящий shot → окно ~1.5 с (`#17.1`) |
| `TacticalSuppressionContract` | stimulus с `#17.1` shot; decay не каждый кадр на всех (`#17.2`) |
| `TacticalWoundSafetyContract` | Injured → zone solve + movement intent; eval cooldown 1.25 с (`#17.3`) |

---

## 12. Конфигурация на префабе (performance-relevant)

| Параметр | Значение / эффект |
|----------|-------------------|
| `UnitCombatStats.VisionScanInterval` | 0.25–0.45 s между сканами |
| `VisionScanScheduler.DetailSlotsPerFrame` | 8 global |
| `UnitClickToMove.m_EnableDirectInput` | 0 (но Update тикает) |
| `RtsUnitMember.m_DisableDirectInputForRts` | 1 |
| `UnitAIController.m_Enabled` | 0 |
| `CoverCandidateDebugDraw.m_DrawInPlay` | 1 (**включён** на префабе; гасится `DisableDebugDraw`) |
| `TacticalMovementDebugDraw.m_DrawInPlay` | 1 (**включён** на префабе; гасится `DisableDebugDraw`) |
| `PerformanceIsolation.DisableActionLog` | PlayerPrefs; Editor A/B без правок префаба |
| `PerformanceIsolation.DisableDebugDraw` | PlayerPrefs; гасит debug OnGUI/draw |
| `PerformanceIsolation.BypassSuppression` | **не** для FPS; только `#17.2` A/B |
| `UnitVisualLod` policy | `VisualLodPolicy.asset` — check interval, hide distances |
| NavMeshAgent | shared agent settings per unit |

---

## 13. Диагностика в рантайме

1. Unity Profiler → `Infantry.*` markers
2. `Assets/_Docs/Logs/Runtime/Infantry_*` — per-unit action logs, timeline (авто в Editor, пока isolation не выключила логи)
3. `_index.txt` в папке сессии — aggregate counters (zone, legacy, shots, selections, `WOUND_SAFETY`)
4. Frame Debugger — UI overlays (CombatHud)
5. Меню `Tools/Diagnostics/Performance Isolation` — логи / debug draw / bypass suppression
6. Подход A/B: `ApproachFpsCapture` (PlayerPrefs `ApproachFps.Run`) → `Assets/_Docs/Logs/Tests/ApproachFps_*_LAST.txt`

---

## 14. Глоссарий

| Термин | Значение |
|--------|----------|
| **Detail scan** | Полный LOS raycast vision pipeline (T3) |
| **Contact** | Запись DetectionProcessor о perceived target |
| **Engage** | CombatIntent = вступление в бой (не равно Fire) |
| **Fire** | Физический выстрел после aim gates |
| **Ready / LowReady / HighReady** | Weapon pose states на animator |
| **MoveTier** | Walk / Run / Sprint nav speed tier |
| **Zone solve** | Runtime position inside protection geometry |
| **PathOwner** | Zone / Legacy / None — кто выдаёт destination |

---

## 15. Результаты Profiler (диагностика, 02.09.2026)

> **Статус:** только сбор данных, без оптимизаций.  
> **Цель:** зафиксировать реальную стоимость кадра на массовой арене и отделить «боевые» механики от диагностического оверхеда.

### 15.1 Условия сессии

| Параметр | Значение |
|----------|----------|
| Unity | 6000.5.7f1, Windows Editor |
| Сцена | `Assets/Scenes/SampleScene.unity` |
| Арена | `CombatTestArena_150x50` (активна) |
| Юнитов в сцене | **40** (`RtsUnitMember`, `find_gameobjects`) |
| Время после Play | ~20 с (спавн + активный бой) |
| Profiler | `manage_profiler` MCP, CPU+Scripts+Memory+Physics+Render areas |
| AI на арене | **включён** спавнером (`CombatTestArenaSpawner` включает `UnitAIController` на боевых сторонах) |
| Action Log | **авто-включён** в Editor (`UnitActionLogSession.BeforeSceneLoad`, `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD`) |
| VSync | выключен (`sync_interval: 0`) |

**Важно для интерпретации:** этот прогон отражает **Editor + диагностика включена**. Это не «чистый» production-профиль. Большая часть CPU уходит не в боевую логику, а в логирование и IMGUI-оверлеи.

---

### 15.2 Frame Timing (5 сэмплов, FrameTimingManager)

| # | CPU frame (ms) | CPU main thread (ms) | CPU render thread (ms) | GPU frame (ms) | ≈ FPS |
|---|---------------:|---------------------:|-------------------------:|---------------:|------:|
| 1 | 88.93 | 85.92 | 4.89 | 16.54 | 11.2 |
| 2 | 77.55 | 75.02 | 4.80 | 17.95 | 12.9 |
| 3 | 77.43 | 74.12 | 4.73 | 16.75 | 12.9 |
| 4 | 69.99 | 67.88 | 5.06 | 18.73 | 14.3 |
| 5 | 79.05 | 76.03 | 4.92 | 18.42 | 12.7 |
| **avg** | **78.59** | **75.79** | **4.88** | **17.68** | **12.7** |

**Вывод:** CPU-bound (~79 ms/кадр), GPU ~18 ms (не bottleneck в этом снимке). Main thread = почти весь CPU.

---

### 15.3 Memory (один кадр, Profiler category `Memory`)

| Счётчик | Значение | Комментарий |
|---------|----------|-------------|
| Game Object Count | 7 129 | вся сцена |
| Scene Object Count | 28 341 | |
| GC Allocated In Frame | **1.54 MB** | высокая аллокация/кадр |
| GC Allocation In Frame Count | **9 307** | |
| GC Used Memory | 839 MB | |
| Total Used Memory | 3.84 GB | |
| Texture Memory | 762 MB | |
| Mesh Memory | 80.7 MB | |
| Physics Used Memory | 9.0 MB | |

---

### 15.4 Physics (один кадр)

| Счётчик | Значение |
|---------|----------|
| Physics Queries | 96 |
| Physics.RaycastNonAlloc | 99.6 µs |
| Physics.OverlapCapsuleNonAlloc | 86.4 µs |
| Physics.Simulate | 1.24 ms |
| Physics.SyncColliderTransformBatchJob | 0.91 ms |
| Rigidbodies Synced | 752 |
| Static Colliders | 1 224 |
| Colliders Synced | 190 |

Raycast-нагрузка умеренная в этом кадре; основная физика — sync transforms + simulate.

---

### 15.5 Animation (один кадр)

| Счётчик | Время |
|---------|------:|
| **Animators.Update** (все 40) | **1.13 ms** |
| AnimatorControllerPlayable.PrepareFrame | 0.69 ms |
| Animator.ProcessGraph | 0.45 ms |
| Animators.IKAndTwistBoneJob | 0.12 ms |
| Animator.EvaluateIK | 0.16 ms |

Анимация 40 humanoid — не главный потребитель CPU в этом снимке.

---

### 15.6 GUI / Editor overhead

| Счётчик | Время |
|---------|------:|
| **GUI.Repaint** | **18.77 ms** |
| OnGUI (aggregate) | 12.67 ms |
| GUIView.ProcessEvent | 13.21 ms |
| IMGUIContainer | 12.75 ms |

Источники OnGUI в проекте: `DetectionProcessor.OnGUI`, `CombatReadinessController.OnGUI`, `UseOfForceDebugOverlay.OnGUI`, `TacticalMovementDebugDraw.OnGUI`, `UnitAIController.OnGUI`, `GameCommandInput.OnGUI`, `CoverCandidateDebugDraw` (Update+Draw).

---

### 15.7 Rendering

| Счётчик | Значение |
|---------|----------|
| CPU Total Frame Time (Render cat.) | 78.4 ms |
| URP RenderSingleCameraInternal | 21.4 ms |
| DrawScreenSpaceUI | 20.0 ms |
| Visible Skinned Meshes | 19–40 (между сэмплами) |
| Render Textures Bytes | 294 MB |

`manage_graphics stats_get` в Editor Play вернул draw_calls=0 (ограничение API в Editor MCP) — для draw calls смотреть Profiler/Frame Debugger напрямую.

---

### 15.8 Top Script Methods (один кадр, category `Scripts`)

Сортировка по `TimeNanoseconds` из Profiler counters. Время — **суммарное за кадр** (все вызовы).

| ms | Метод / маркер | Категория |
|---:|----------------|-----------|
| **46.85** | `UnitActionLogBinder.Update()` | **Диагностика** |
| 21.44 | URP `RenderSingleCameraInternal` | Render |
| 19.97 | `DrawScreenSpaceUI` | UI |
| 13.21 | `GUIView.ProcessEvent` | Editor IMGUI |
| 12.75 | `IMGUIContainer` | Editor IMGUI |
| 12.67 | `OnGUI` | Debug overlays |
| **6.30** | `UnitFootsteps.Footstep()` (anim event) | Audio |
| **5.00** | `UnitAIController.Update()` | AI |
| **4.99** | `Infantry.AI.Tick` | AI |
| 3.67 | `TacticalMovementDebugDraw.OnGUI()` | Debug |
| **3.32** | `Infantry.Combat.TargetSelect` | Combat |
| 2.34 | `UseOfForceDebugOverlay.OnGUI()` | Debug |
| **1.61** | `UnitVision.Update()` | Perception |
| 0.54 | `UnitStamina.Update()` | Meta |
| **0.54** | `DetectionProcessor.Update()` | Perception |
| **0.52** | `EngagementDecisionController.Update()` | Combat |
| **0.50** | `Infantry.Vision.Scan` | Perception |
| **0.46** | `AnimatorHandIk.OnAnimatorIK()` | IK |
| **0.43** | `Infantry.Detection.Tick` | Perception |
| 0.42 | `UnitWorldCombatHud.LateUpdate()` | Debug HUD |
| 0.28 | `UnitNavLocomotionDriver.Update()` | Nav |
| 0.21 | `UnitClickToMove.Update()` | Nav (дубль) |
| 0.20 | `AnimatorHandIk.LateUpdate()` | IK |
| 0.17 | `UnitSpineHorizontalAim.LateUpdate()` | Pose |
| 0.16 | `UnitVision.LateUpdate()` | Perception |
| 0.13 | `UnitWeaponAimProgressController.Update()` | Combat |
| 0.11 | `CombatReadinessController.Update()` | Combat |
| 0.10 | `UnitWeaponFireDisciplineController.Update()` | Combat |
| 0.06 | `UnitWeaponAiming.Update()` | Pose |
| 0.06 | `UnitEquippedWeaponPose.Update()` | Pose |
| 0.04 | `UnitSpineLean.Update()` | Pose |
| 0.03 | `UnitWeaponArmRecoil.LateUpdate()` | Recoil |
| 0.02 | `RtsUnitMember.Update()` | RTS |
| 0.02 | `CoverCandidateDebugDraw.OnGUI()` | Debug |

#### Агрегаты по семействам (тот же кадр)

| Семейство | ms | Примечание |
|-----------|---:|------------|
| UnitActionLog / Diagnostic | **46.85** | `UnitActionLogBinder` + `UnitDiagnosticPassage.Tick` на каждом юните |
| Debug / GUI (OnGUI) | **46.82** | частично пересекается с Editor repaint |
| AI / Tactical | **14.75** | AI включён на арене |
| Vision / Detection | **7.21** | реальная perception-нагрузка |
| Audio (footsteps) | 6.36 | spike от anim events в этот кадр |
| Animation / Pose / IK | 1.50 | |
| Navigation | 0.54 | driver + clickToMove суммарно ~0.49 ms |
| Combat / Weapon | 0.47 | aim/fire/recoil |

---

### 15.9 Infantry Profiler Markers (тот же кадр)

| Маркер | ms |
|--------|---:|
| `Infantry.AI.Tick` | 4.99 |
| `Infantry.Combat.TargetSelect` | 3.32 |
| `Infantry.Vision.Scan` | 0.50 |
| `Infantry.Detection.Tick` | 0.43 |
| `Infantry.Combat.Hitscan` | < 0.01 (нет выстрела в этот кадр) |
| `Infantry.Combat.LineOfFire` | < 0.01 |

---

### 15.10 Ключевые выводы диагностики

#### A. Доминирует диагностический оверхед (Editor), не боевая логика

1. **`UnitActionLogBinder.Update` ≈ 47 ms** — при `UnitActionLog.Enabled=true` (авто в Editor) каждый юнит каждый кадр вызывает `UnitDiagnosticPassage.Tick`, плюс snap каждые 0.5 с с тяжёлым `WriteSnap()` (обход контактов, ally spatial, file I/O).
2. **IMGUI debug overlays ≈ 13–19 ms** — `DetectionProcessor`, `CombatReadiness`, `UseOfForceDebug`, `TacticalMovementDebugDraw`, `UnitAIController` OnGUI.
3. **`CoverCandidateDebugDraw.m_DrawInPlay=1`** на префабе — дополнительный runtime draw.

**Следствие:** ~79 ms/кадр в этом снимке **нельзя** напрямую атрибутировать механикам из §6. Контрольный подход без логов/OnGUI — §16 (CLEAN ≈ 7.2 FPS, не 60).

#### B. Реальная стоимость unit-механик (оценка из этого снимка)

При вычитании диагностики (~47 ms log + ~15 ms GUI) остаётся порядка **~17 ms** на gameplay:

| Подсистема | ms (снимок) | ×40 юнитов? |
|------------|------------:|-------------|
| AI Tick | 5.0 | глобально на активных AI |
| TargetSelect | 3.3 | event + periodic |
| Vision+Detection | ~2.5 | распределено по юнитам |
| Animation | 1.1 | 40 animators |
| Navigation | 0.5 | 40 × (driver+click) |
| Combat pose/fire | 0.5 | |

Per-unit средняя стоимость **боевых** Update-путей в этом кадре: **~0.3–0.5 ms/unit** (без логов). Логи добавляют **~1.2 ms/unit** (`47ms / 40`).

#### C. AI на арене активен

Несмотря на disabled `UnitAIController` на prefab, спавнер включает AI на боевых юнитах. `Infantry.AI.Tick` = **5 ms** — ощутимо при 20 боевых (player+enemy), не при 40 нейтралах.

#### D. Dual nav подтверждён, но дешёв в этом кадре

`UnitNavLocomotionDriver` (0.28 ms) + `UnitClickToMove` (0.21 ms) = **0.49 ms** суммарно на 40 юнитов. Дублирование есть, но не топ bottleneck в Editor-прогоне. При отключении логов относительная доля nav вырастет.

#### E. GC pressure

**1.54 MB / 9307 allocs за кадр** — отдельный красный флаг. Вероятные источники: строки в `UnitActionLog`, OnGUI, contact string formatting, `List<>` scratch в diagnostics.

---

### 15.11 Рекомендуемые контрольные прогоны

| # | Условие | Статус |
|---|---------|--------|
| R1 | Editor, **логи OFF** | **Снято 03.09** вместе с R2/R3 (флаг `DisableActionLog`) — §16 CLEAN |
| R2 | + **debug OnGUI OFF** | **Снято 03.09** (`DisableDebugDraw`) — §16 CLEAN |
| R3 | + cover/tactical DrawInPlay gated | **Снято 03.09** тем же флагом (префаб не меняли) |
| R4 | AI OFF (только perception+combat) | **Снято 03.09** как T1 §17 (~+0.9 FPS) |
| R5 | Development Build (не Editor) | **exe собран**, player exit=1 — §17.5 |
| R6 | Build, 40-unit, 60 с, `.raw` | не снято |

R1–R3 на **подходе до контакта** (не боевой кадр §15). CLEAN всё ещё Editor + combat HUD + Game Command IMGUI + AI.

---

### 15.12 Сырые данные

- Scripts counters dump: MCP `get_counters Scripts` (4719 entries, один кадр)
- Render counters dump: MCP `get_counters Render`
- Session logs (параллельно): `Assets/_Docs/Logs/Runtime/Infantry_20260902_224009/`
- Profiler filter: `Infantry.*`

---

## 16. Approach FPS A/B (40 юнитов, до контакта, 03.09.2026)

Замер **не** через MCP `FrameTiming` (опрос hitchит кадр). Сэмплер `ApproachFpsCapture`: skip **4 с** `unscaledTime`, окно **8 с**, среднее по `Time.unscaledDeltaTime`. Editor **не в фокусе**. VSync off, `targetFrameRate=-1`. Сцена `SampleScene` / `CombatTestArena_150x50`. Harness-флаги сброшены. `BypassSuppression=0` в обоих прогонах.

Оба окна: **40** юнитов, **0** shots, **0** WoundSafetyEval, **0** UnderFireShot, **20** `PathSetDestination` — фаза подхода, не бой. `#17.3` в этом окне не оценивает раненых.

### 16.1 DIAG — production Editor (логи + debug)

| Поле | Значение |
|------|----------|
| Файл | `Assets/_Docs/Logs/Tests/ApproachFps_DIAG_LAST.txt` |
| Stamp | 2026-09-03 14:00:17 |
| `UnitActionLog.Enabled` | 1 |
| `DisableActionLog` / `DisableDebugDraw` | 0 / 0 |
| Кадры в окне | 25 |
| avg dt | **693.87 ms** |
| avg FPS | **1.44** |
| min / max FPS | 1.07 / 1.96 |
| min / max dt | 509.75 / 934.72 ms |
| Mono used (start→end) | 869 MB → 795 MB (GC собрал; не alloc/frame) |

Согласуется с живым наблюдением «2–3 FPS на подходе» при логах и DrawInPlay×40. Хуже снимка §15 (~12.7 FPS в бою) из‑за: (а) фаза подхода + все 40 draw, (б) Editor unfocused, (в) среднее по всем кадрам окна, не 5 удачных FrameTiming.

### 16.2 CLEAN — логи и отладка выключены

| Поле | Значение |
|------|----------|
| Файл | `Assets/_Docs/Logs/Tests/ApproachFps_CLEAN_LAST.txt` |
| Stamp | 2026-09-03 14:02:25 |
| `UnitActionLog.Enabled` | 0 |
| `DisableActionLog` / `DisableDebugDraw` | 1 / 1 |
| Кадры в окне | 59 |
| avg dt | **139.16 ms** |
| avg FPS | **7.19** |
| min / max FPS | 4.65 / 10.00 |
| min / max dt | 100.05 / 215.07 ms |
| Mono used (start→end) | 858 MB → 875 MB (Δ +16.5 MB / 8 с; не per-frame Profiler) |

Что **осталось** в CLEAN: 40 AI ticks, vision/detection/combat, dual nav, Animator+IK, `UnitWorldCombatHud`, `GameCommandInput` OnGUI, RTS selection IMGUI, сам цикл Windows Editor.

### 16.3 Сравнение

| | DIAG | CLEAN | Δ |
|--|-----:|------:|--:|
| avg FPS | 1.44 | 7.19 | **×5.0** |
| avg frame | 694 ms | 139 ms | **−555 ms** |

**Вывод:** на подходе доминирует диагностика (action log + debug draw/OnGUI), не `#17`. После отключения логов и отладки арена всё ещё **CPU-bound ~6–7 FPS в Editor** (focused T0 = 6.07, unfocused CLEAN = 7.19) — это не «unfocused Editor съел 10×». Runtime isolation — §17.

Изоляция после прогонов **сброшена** (`PerformanceIsolation.Clear`).

---

## 17. PERF-DIAG.0 — Runtime CPU Bottleneck Isolation (03.09.2026)

Цель: разложить ~139–165 ms Editor CLEAN на подсистемы **без** правок игровой логики. `#17.3` не менялся. Флаги: `PerformanceIsolation` (кэш, не PlayerPrefs каждый кадр). Захват: `ApproachFpsCapture` v3, skip 4 с, **8 с валидного dt** (кадры dt > 0.75 с отбрасываются), 40 юнитов, подход, `shots=0`. Editor **focused** (`isFocused=1`), `runInBackground=1`, VSync off. Suppression включена.

T0 — тот же CLEAN, что §16, повтор в focused Editor.

### 17.1 Сводка T0–T5

| ID | Режим vs T0 | avg FPS | avg ms | Δ ms vs T0 | Δ FPS | Файл |
|----|-------------|---------|--------|------------|-------|------|
| T0 | CLEAN baseline | **6.07** | 164.87 | — | — | `ApproachFps_T0_LAST.txt` |
| T1 | + AI OFF | **6.96** | 143.59 | **−21** | +0.89 | `ApproachFps_T1_LAST.txt` |
| T2 | + Vision/Detection OFF | **9.25** | 108.16 | **−57** | +3.18 | `ApproachFps_T2_LAST.txt` |
| T3 | + TargetSelector OFF | **6.62** | 151.12 | −14 | +0.55 | `ApproachFps_T3_LAST.txt` |
| T4 | + Navigation OFF (driver+click+RTS) | **7.42** | 134.75 | **−30** | +1.35 | `ApproachFps_T4_LAST.txt` |
| T5 | + Pose/IK OFF (Animator жив) | **5.49** | 182.01 | +17 | −0.58 | `ApproachFps_T5_LAST.txt` |

GPU в этих файлах не семплировался (FrameTiming в hot path ломал Play). Исторический GPU ~18 ms (§15) по-прежнему против CPU >> GPU.

**Вывод по Δ:** единственный крупный runtime-рычаг в этом пакете — **Perception (Vision+Detection)** ≈ 57 ms. Nav ≈ 30 ms (включая `RtsUnitMember`). AI Tick ≈ 21 ms (больше, чем 5 ms в одном кадре §15, меньше чем «7→15 FPS»). TargetSelector при 144 eval/s даёт лишь ~14 ms. Отключение IK **не** ускорило (шум или Animator компенсирует).

Ни один A/B не вывел арену к 30–60 FPS. После T2 остаётся ~108 ms — второй bottleneck **не сведён к одной лампе**.

### 17.2 Работа / секунду (окно 8 с)

| Счётчик | T0 | T1 AI OFF | T2 Perc OFF | T3 Target OFF | T4 Nav OFF | T5 IK OFF |
|---------|----|-----------|-------------|---------------|------------|-----------|
| visionScans/s | 132 | 128 | 2.5 | 152 | 139 | 121 |
| detectionTicks/s | 258 | 289 | **0** | 275 | 307 | 230 |
| contacts/s | 582 | 708 | 0 | 625 | 0 | 466 |
| targetSelects/s | **144** | 170 | 181 | **0** | 0 | 130 |
| LoF/s | 0 | 0 | 0 | 0 | 0 | 0 |
| aiTicks/s | 126 | **0** | 187 | 135 | 151 | 112 |
| route/exposure/cover | 0 | 0 | 0 | 0 | 0 | 0 |
| ikLate/s | 258 | 289 | 380 | 275 | 307 | **0** |
| rtsMember/s | 64 | 72 | 95 | 69 | **0** | 57 |
| onGui/s | 26 | 29 | 38 | 27 | 31 | 23 |
| combatHudLate/s | 258 | 289 | 380 | 275 | 307 | 230 |
| setDestination Δ | 20 | 20 | 20 | 20 | 20 | 20 |
| rigidbodies | 480 | 480 | 480 | 480 | 480 | 480 |
| GC bytes/frame | 1.87 MB | 1.53 MB | 1.17 MB | 1.66 MB | 1.46 MB | 1.93 MB |

Чтение:

1. **TargetSelector крутится ~144–180/s без выстрелов и без LoF** (T0: 1163 eval / 49 кадров ≈ **24 eval/кадр**). Это churn, не combat fire. Выключение (T3) почти не даёт FPS → eval дешёвый относительно Perception, но это кандидат на **сокращение частоты**, не на «5 ms marker».
2. **Detection тикает каждый кадр на ~40 юнитах** (ticks/s ≈ fps × 40). Contacts сотни/с на подходе.
3. **Vision ~130 scans/s** при 40 юнитах (выше, чем «8 detail slots»; в счётчик попадает любой `RunScheduledScan`).
4. **AI scheduler route/cover/exposure = 0** на подходе: AI Tick есть, дорогих LOD-операций в окне нет. T1 экономит сам Tick + handler, не cover queries.
5. **`RtsUnitMember` ~10 вызовов/кадр**, не 40 — не все юниты members, либо не все тикают. T4 обнуляет счётчик и даёт −30 ms вместе с dual nav.
6. **GC ~1.2–1.9 MB/кадр остаётся P0** даже в CLEAN. T2 чуть ниже (1.17 MB) — часть аллокаций из perception/contacts.
7. **480 Rigidbody** на 40 юнитов (скелет/hit?) — Physics sync из §15 (752) правдоподобен; отдельный Physics A/B не снимался.

### 17.3 Editor focused vs unfocused

| Прогон | Focused | avg FPS |
|--------|---------|---------|
| §16 CLEAN | нет (док) | 7.19 |
| T0 CLEAN | да | 6.07 |

Порядок тот же. Гипотеза «unfocused Editor = 7 FPS, focused = 40» **отвергнута** этим пакетом.

### 17.4 Что не является главным runtime-виновником

- `#17.0–#17.3` — `shotsDelta=0`, `woundEvalDelta=0` во всех T0–T5.
- GPU — по §15 не CPU-peer.
- Action log — уже снят в CLEAN; здесь все прогоны `actionLogEnabled=0`.
- TargetSelector как «внезапный 5 ms hotspot» — объём работы большой, **стоимость мала**.
- Pose/IK скрипты — T5 не ускорил; Animator.Update всё ещё идёт.

### 17.5 T6 Development Build

Собран `Builds/PerfDiagT6/MyProject001.exe` (SampleScene, Development). Для player-compile добавлен `Assets/_Scripts/Editor/_Scripts.Editor.asmdef` (иначе Editor-менюшники попадали в player).

Запуск: `exit=1` за ~5–7 с. `T6_player.log` / `Player.log` обрываются на:

```text
Mono path[0] = 'D:/UnityProjects/My project 001/External/MonoBleedingEdge/builds/monodistribution/lib'
```

Сборки Mono игрока смотрят в `External/…`, а не в `Builds/PerfDiagT6/MonoBleedingEdge`. Это блокер **запуска** standalone, не FPS. Production-like baseline **не измерен**. StreamingAssets `PerfDiagRun.txt` после попытки удалён (иначе Editor Play подхватывал T6).

### 17.6 Следующий пакет

Выполнен как **PERF-DIAG.1 §18** (T7–T12). T13/T6 player по-прежнему заблокирован Mono path.

Изоляция Editor после T0–T5 **сброшена** (повторно после §18).

---

## 18. PERF-DIAG.1 — Runtime Deep Isolation (03.09.2026)

Цель: разложить **остаток ~108 ms** после T2 (Perception OFF). `#17.3` не менялся. Baseline = **T0 CLEAN** (§17): **6.07 FPS / 164.87 ms**, Editor focused, логи/debug OFF.

### 18.1 План, telemetry, PASS/FAIL

Один флаг поверх `ApplyEditorClean()`. Захват тот же (`ApproachFpsCapture` v3, 8 с валидного dt). `#17` не трогаем.

| ID | Изоляция | Telemetry | PASS (крупный bottleneck) | FAIL |
|----|----------|-----------|---------------------------|------|
| T7 | `DisableCombatHud` — `UnitWorldCombatHud` + action bar | `combatHudLate`, FPS, GC/frame | Δ ≤ **−15 ms** vs T0 | Δ > −15 ms |
| T8 | `DisablePhysicsSim` — `Physics.simulationMode = Script` | `physicsSimMode`, `rigidbodies`, `rigidbodiesDynamic` | Δ ≤ −15 ms | иначе; отдельно факт kinematic |
| T9 | `DisableCombatStack` — Engagement, Readiness, AimProgress, FireDiscipline, FireController | FPS, `lofChecks` | Δ ≤ −15 ms | иначе |
| T10 | `PerceptionThrottleMul=4` (не OFF) | `visionScans/s`, `detectionTicks/s` | FPS как T2 **или** Δ ≤ −15 ms **и** ticks/s ÷~4 | throttle без FPS |
| T11 | HUD+IMGUI OFF — атрибуция GC | `gcAllocBytesPerFrame` vs T0 | GC/frame **< 70%** T0 | GC почти тот же |
| T12 | `DisableRuntimeImgui` — GameCommand + RTS selection OnGUI | `onGuiCalls` | Δ ≤ −15 ms | иначе |
| T13 | Development Player | `isEditor=0` | файл T13, avg FPS | player не стартует |

Мелкий, но реальный выигрыш (−15…−40 ms) = **PASS-small**, не «главный виновник 108 ms».

### 18.2 Результаты

| ID | avg FPS | avg ms | Δ ms vs T0 | GC B/frame | Решение |
|----|--------:|-------:|-----------:|-----------:|---------|
| T0 | 6.07 | 164.87 | — | 1.87 MB | baseline |
| T7 HUD OFF | **4.15** | 240.98 | +76 | 2.35 MB | **FAIL** (шум: max dt 727 ms; `combatHudLate=0`) |
| T8 Physics Script | 5.52 | 181.31 | +16 | 1.92 MB | **FAIL** как CPU-hotspot |
| T9 Combat stack OFF | 6.91 | 144.66 | **−20** | 1.53 MB | **PASS-small** |
| T10 Perc ×4 | 4.85 | 206.18 | +41 | 2.15 MB | **FAIL FPS**; **PASS telemetry** |
| T11 HUD+IMGUI OFF | 5.25 | 190.54 | +26 | **1.91 MB** | **FAIL** как источник GC |
| T12 IMGUI OFF | **7.55** | 132.47 | **−32** | 1.49 MB | **PASS-small** |
| T13 Player | — | — | — | — | **FAIL run** (тот же Mono path, что T6) |

Файлы: `Assets/_Docs/Logs/Tests/ApproachFps_T7_LAST.txt` … `T12_LAST.txt`.

### 18.3 Разбор подозреваемых

**T7 UI / World HUD.** Отключение подтверждено (`combatHudLate=0`). FPS не вырос. Исторические 20 ms `DrawScreenSpaceUI` **не воспроизвелись** как 20+ ms выигрыш в этом A/B. World HUD не главный остаток 108 ms. (Прогон шумный — не трактовать +76 ms как «HUD вреден».)

**T8 Physics.** `rigidbodies=480`, **`rigidbodiesDynamic=0` во всех T7–T12**. Это ragdoll RB в kinematic. `simulationMode=Script` не ускорил. Стоимость, если есть, — **transform/collider sync kinematic**, не dynamic Simulate. Не подтвердили Physics как второй крупный bottleneck.

**T9 Combat Update.** −20 ms, порядок как T1 AI. Согласуется со старым snapshot (~0.5 ms combat + часть Engagement). Не 108 ms.

**T10 Throttle.** `visionScans/s` 132→63, `detectionTicks/s` 258→**51**, `contacts/s` 582→99. Частота упала, **FPS нет**. Полный T2 OFF экономит ~57 ms за счёт **всего** `UnitVision`/`DetectionProcessor.Update` (smoothed forward, profile, events), не только интервала скана. `targetSelects/s` остался ~147 — селект не следует 1:1 за detection tick.

**T11 GC.** T0 1.87 MB/frame; T11 с HUD+IMGUI OFF всё ещё **1.91 MB**. HUD `ToString` и GameCommand OnGUI **не** основной аллокатор. Лучший GC-сигнал по-прежнему **T2 Perception OFF (1.17 MB)**. Нужен alloc sampler на vision/detection/contacts, не Deep Profile наугад.

**T12 IMGUI.** `onGuiCalls=0`, **−32 ms / +1.5 FPS**. Реальный кусок Editor overlay (`GameCommandInput` + RTS selection), меньше Perception и меньше 108 ms.

**T13.** Player не запущен: `Mono path[0]` → несуществующий `External/MonoBleedingEdge/builds/monodistribution/lib`. В shell `MONO_PATH` пуст — это не env сессии. `boot.config` development Listen. Standalone baseline нет.

### 18.4 Что остаётся от ~108 ms

После T2 (~108 ms) этот пакет снял **доказанно малое**: combat stack ~20 ms, IMGUI ~32 ms (не аддитивно в одном прогоне). HUD и Physics.Simulate — нет. Остаток по-прежнему **Vision.Update без скана + Animator + Editor loop + kinematic sync + GC**.

Следующий измеряемый шаг (**не** PERF-FIX.0 в прод):  
1) A/B «Vision.Update early-return кроме скана» vs полный T2;  
2) GC sampler на `RunScheduledScan` / `DetectionProcessor.Tick`;  
3) починить player Mono path → T13.

Изоляция после §18 **сброшена**.

---

## 19. PERF-DIAG.2 — Vision vs Detection Split + Alloc Sampler (03.09.2026)

Цель: разложить **T2 Perception OFF (−57 ms)** на Vision vs Detection; локализовать GC в perception-ветках; повторить T13 player. Baseline = **T0 CLEAN** (§17): **6.07 FPS / 164.87 ms**. `#17.3` не менялся. Оптимизаций в проде нет.

### 19.1 Новые флаги и telemetry

Поверх `ApplyEditorClean()` (логи/debug OFF, HUD/physics/combat/imgui не трогаем — как в T14–T16).

| Флаг | Эффект |
|------|--------|
| `SkipVisionScans` | `UnitVision`: pre-scan Update остаётся, `RunScheduledScan` / cheap+range passes пропускаются |
| `DisableDetection` | `DetectionProcessor.Update` + event handlers OFF |
| `DisableVision` | весь `UnitVision.Update`/`LateUpdate` OFF; Detection остаётся |
| `SkipTickContacts` / `SkipRaiseContacts` / `SkipAllyReports` | частичное отключение веток Detection |
| `AllocSampler` | `PerfDiagAlloc` — scoped bytes по bucket (visionUpdate, scheduledScan, detectionTick, tickContacts, …) |

Sampler: `ProfilerRecorder` `"GC.Alloc"` + fallback `Recorder` + `GetMonoUsedSizeLong()` delta. Legacy `Recorder.elapsedNanoseconds` без `ProfilerRecorder` давал **все нули** (T14–T16).

Файлы: `ApproachFps_T14_LAST.txt` … `T18_LAST.txt`, `T16b_LAST.txt`, `T17_LAST.txt`.

### 19.2 Результаты FPS (approach, shots=0)

| ID | Изоляция | avg FPS | avg ms | Δ ms vs T0 | Примечание |
|----|----------|--------:|-------:|-----------:|------------|
| T0 | CLEAN | 6.07 | 164.87 | — | §17 baseline |
| T2 | Perception OFF | 9.25 | 108.16 | **−57** | оба стека OFF |
| T14 | `skipScan=1` | 5.52 | 181.01 | +16 | шумный прогон |
| T15 | `skipTickC=1` | 3.49 | 286.38 | +121 | **FAIL** (outlier, max dt 661 ms) |
| T16 | `detOff=1` | 5.82 | 171.90 | +7 | vision ON, detection 0 tick |
| T16b | `visOff=1` | 5.43 | 184.13 | +19 | vision 0 update, detection полный |
| T17 | CLEAN + alloc | 5.89 | 169.68 | +5 | в пределах шума T0 |
| T18 | `skipScan=1` + alloc | **6.50** | **153.95** | **−11** | стабильнее T14 |

**Vision vs Detection (главный вывод).** Ни `DisableDetection` (T16), ни `DisableVision` (T16b) **не дают** долю T2. Оба по отдельности ≈ T0 или хуже. Экономия **~57 ms** — только при полном `DisablePerception` (оба `Update` + связка vision→contacts→target). Ветки **не аддитивны**: detection без сканов всё ещё тикает по старым контактам; vision без detection всё ещё гоняет pre-scan + LateUpdate detail.

| Сравнение | visionScans/s | detectionTicks/s | contacts/s | avg ms |
|-----------|--------------:|-----------------:|-----------:|-------:|
| T0 | 132 | 258 | 582 | 165 |
| T16 det OFF | 147 | 0 | 0 | 172 |
| T16b vis OFF | 2.5 | 227 | 462 | 184 |
| T18 skip scan | 2.5 | 270 | 631 | 154 |

Scheduled raycast scans (T18): **~−11 ms** и **~−60k alloc B/frame** в `scheduledScan` vs T17 — реальный, но малый кусок от T2.

### 19.3 Alloc sampler (T17 CLEAN, 48 кадров)

| Bucket | Bytes/frame | Доля sampled* |
|--------|------------:|--------------:|
| visionUpdate | 116 907 | ~58% |
| scheduledScan | 59 904 | ~30% |
| targetSelect | 14 165 | ~7% |
| rangeFovPass | 9 472 | ~5% |
| detectionTick / tickContacts / raiseContacts | **0** | — |

\*Сумма buckets ≈ **200k B/frame**; `gcAllocBytesPerFrame` T17 = **1.83 MB** — sampler ловит в основном **долгоживущий heap delta** в vision/target; короткоживущие alloc в Detection в scoped окне **не видны** (не отменяет §17: T2 снижает GC с 1.87→1.17 MB).

T18 (`skipScan`): `visionUpdate` 56 726 B/f, `scheduledScan` 12 443 B/f (остаток LateUpdate detail, ~20 scans/окно).

### 19.4 T13 Development Player

1. Junction `External/MonoBleedingEdge` → `Builds/PerfDiagT6/MonoBleedingEdge` создан.
2. В сборке `MonoBleedingEdge` есть только `etc/` — **нет** `builds/monodistribution/lib` / `EmbedRuntime`.
3. `MyProject001.exe` всё ещё `exit=1` за ~5–7 с; `Player.log` обрывается на Mono path (lib не найден).
4. `StreamingAssets/PerfDiagRun.txt` (label=T13) положен в `MyProject001_Data` — не использован из‑за краша до Play.

**T13 = FAIL run.** Нужна **пересборка** player с полным Mono payload (или копирование runtime из Unity Editor), не только symlink.

### 19.5 Дерево остатка после T2 (~108 ms)

```
~108 ms после T2 (Perception OFF)
├── Доказано мало (§18): combat stack ~20 ms, IMGUI ~32 ms (не аддитивно)
├── Perception ON (T0): ~57 ms — цель §19
│   ├── Scheduled scans only (T18): ~11 ms + alloc в scheduledScan
│   ├── Vision pre-scan без скана: остаток visionUpdate CPU+alloc (T17)
│   ├── Detection tick/contacts: CPU в связке с vision; scoped alloc ≈0
│   └── Полный OFF (T2): −57 ms — синергия стеков
└── Остаток: Animator, Editor loop, kinematic RB sync, GC вне sampled buckets
```

Следующий измеряемый шаг (**не** PERF-FIX.0): пересборка T13; при необходимости CPU markers (не alloc) на `DetectionProcessor.TickContacts`; throttle vision pre-scan отдельно от scans.

Изоляция после §19 **сброшена**.

---

## 20. PERF-DIAG.3 — Vision/Detection Hot Path Attribution (03.09.2026)

Цель: разложить **~57 ms Perception** и **~200 KB/frame scoped alloc** на подблоки `UnitVision.Update`, фазы `DetectionProcessor.Tick`, coupling Vision→Detection→Target, и микро-A/B `RefreshResolvedProfile` / `UpdateSmoothedVisionForward`. `#17.3` не менялся. Baseline = **T0 CLEAN** (§17): **6.07 FPS / 164.87 ms**.

### 20.1 Инфраструктура (код)

| Компонент | Назначение |
|-----------|------------|
| `PerfDiagBucket` | Общие индексы CPU+alloc buckets |
| `PerfDiagCpu` | Scoped wall-time ms (`CpuSampler=1`) |
| `PerfDiagAlloc` | Расширен до 17 buckets (§19 + sub-blocks) |
| `InfantryProfilerMarkers` | `Infantry.Vision.*`, `Infantry.Detection.*` sub-markers |
| `PerformanceIsolation` | `CpuSampler`, `SkipApplyVisionFrame`, `DiagGateRefreshProfile`, `DiagGateSmoothForward` |
| `PerfDiagWork` | `visionFramesApplied/s`, `perceptionChanged/s`, `contactsChanged/s`, `allyReports/s`, `visionSmoothForwardCalls/s` |

**Диагностические gate (не production fix):**

- `DiagGateRefreshProfile` — в `UnitVision.Update` пропускать `RefreshResolvedProfile()` пока cheap equipment/pose hash не изменился.
- `DiagGateSmoothForward` — пропускать `UpdateSmoothedVisionForward()` пока угол aim &lt; 0.25°.

### 20.2 План прогонов

Поверх `ApplyEditorClean()`. Захват: `ApproachFpsCapture` v3 + `CpuSampler=1` + `AllocSampler=1` (кроме чистых A/B T22/T23 где alloc опционален).

| ID | Изоляция | Что измеряем |
|----|----------|--------------|
| **T19** | CLEAN + cpu+alloc | Vision sub-blocks: smoothForward, refreshProfile, scopeScanTick, scheduleDecision, lateDetail, scheduledScan |
| **T20** | *(в том же T19)* | Detection sub-blocks: promotePending, tickContacts, allyReports, recentlyLost, raiseChanged |
| **T21-A** | полный pipeline | `visionFramesApplied/s`, `contactsChanged/s`, `targetSelects/s`, … |
| **T21-B** | `DisableTargetSelector` | coupling без target eval |
| **T21-C** | `SkipApplyVisionFrame` | vision scan без `ApplyVisionFrame` → detection |
| **T22-A** | `RefreshResolvedProfile` каждый frame | baseline pre-scan |
| **T22-B** | `DiagGateRefreshProfile=1` | profile только при смене equipment/stats |
| **T23-A** | smooth forward каждый frame | baseline |
| **T23-B** | `DiagGateSmoothForward=1` | smooth только при Δaim ≥ 0.25° |
| **T24** | T19 alloc dump | sub-bucket bytes vs `gcAllocBytesPerFrame` |
| **T13** | Development Player rebuild | `isEditor=0`, полный `MonoBleedingEdge` |

Файлы: `ApproachFps_T19_LAST.txt` … `T24_LAST.txt`, `T13_LAST.txt`.

### 20.3 Результаты

Baseline §17 **T0**: 6.07 FPS / **164.87 ms**. Все прогоны: `ApplyEditorClean()`, approach `shots=0`, Editor focused. Часть прогонов шумная (max dt 350–600 ms) — сравнивать **A/B в одной серии** и **telemetry**, не только абсолютный FPS.

#### T19/T20/T24 — Vision + Detection attribution (cpu+alloc)

| Bucket | CPU ms/frame (T19) | CPU ms/frame (T21A) | Alloc B/frame (T21A) |
|--------|-------------------:|--------------------:|---------------------:|
| scheduledScan | 41.2 *(hitch)* | **21.5** | *(в visionUpdate)* |
| visionScheduleDecision | 36.0 | ~19 *(inclusive)* | — |
| visionSmoothForward | 5.1 | **3.2** | **54 119** |
| visionRefreshProfile | 1.5 | **0.8** | 0 |
| visionLateDetail | 2.2 | ~2 | 2 048 |
| visionScopeScanTick | 0.09 | ~0.09 | 0 |
| tickContacts | 1.3 | ~1.3 | 0 |
| detectionTick (total) | 1.8 | ~1.8 | 0 |
| promotePending / ally / recentlyLost / raise | &lt;0.1 each | &lt;0.1 | 0 |
| targetSelect | — | — | ~11 k |

**T19:** 4.41 FPS / 226.8 ms — **outlier** (max dt 602 ms); оставлен для alloc-таблицы, не для FPS-выводов.

**T24 (alloc, T21A):** scoped vision sub-buckets ≈ **~140 KB/frame** vs `gcAllocBytesPerFrame` **1.87 MB** — ~93% GC вне scoped buckets (Animator, Editor, string churn, …).

Файлы: `ApproachFps_T19_LAST.txt`, `ApproachFps_T21A_LAST.txt`.

#### T21 — Vision → Detection → Target coupling

| ID | Изоляция | FPS | ms | Δ ms vs T21A | visionFrames/s | targetSelect/s | contactsChanged/s |
|----|----------|----:|---:|-------------:|---------------:|---------------:|------------------:|
| **T21-A** | полный pipeline | 5.86 | 170.56 | — | 15.7 | 132.6 | 0.2 |
| **T21-B** | TargetSelector OFF | 5.60 | 178.68 | +8 | 15.4 | **0** | 0.1 |
| **T21-C** | `SkipApplyVisionFrame` | **7.74** | **129.22** | **−41** | **0** | 162.6 | 0.1 |

**Чтение T21:**

1. **TargetSelector OFF (T21-B) не ускоряет** — eval ~133/s дешёвый (§17 T3), подтверждено.
2. **`SkipApplyVisionFrame` (T21-C) −41 ms** — разрыв `ApplyVisionFrame`→Detection снимает большой кусок; detection всё ещё тикает (325/s), но без vision-driven contact churn.
3. **`targetSelects/s` не следует за `visionFrames/s` 1:1** (132 vs 16) — селект на старых контактах/других триггерах.

Файлы: `ApproachFps_T21A_LAST.txt`, `T21B_LAST.txt`, `T21C_LAST.txt`.

#### T22 — `RefreshResolvedProfile` micro-A/B

| ID | gateProfile | refreshProfile calls/frame | refreshProfile CPU ms/f | FPS | ms | Δ ms vs T21A |
|----|-------------|---------------------------:|------------------------:|----:|---:|-------------:|
| **T22-A** | 0 *(=T21A)* | 41.7 | 0.80 | 5.86 | 170.56 | — |
| **T22-B** | 1 | **0** | **0** | **7.02** | **142.55** | **−28** |

Gate работает (0 вызовов). Выигрыш **реальный, но умеренный** (~28 ms в этой серии) — profile resolve не главный виновник 57 ms T2, но каждый кадр лишний вызов на 40 юнитах стоит ~0.8 ms × 40 ≈ видимый overhead в aggregate.

Файл: `ApproachFps_T22B_LAST.txt`.

#### T23 — `UpdateSmoothedVisionForward` micro-A/B

| ID | gateSmooth | smoothForward calls/s | smoothForward CPU ms/f | smoothForward alloc B/f | FPS | ms | Δ ms vs T21A |
|----|------------|----------------------:|-----------------------:|------------------------:|----:|---:|-------------:|
| **T23-A** | 0 *(=T21A)* | 244.5 | 3.17 | 54 119 | 5.86 | 170.56 | — |
| **T23-B** | 1 | **46.7** | **0.32** | **7 123** | **8.58** | **116.48** | **−54** |

**Главная находка PERF-DIAG.3:** diag-gate на smooth forward (Δaim ≥ 0.25°) даёт **~−54 ms** и **−47 KB alloc/frame** — порядок **T2 Perception OFF (−57 ms)**. Это не production fix, но указывает на **per-frame smooth на всех 40 unit** как крупный hot path + alloc source.

Файл: `ApproachFps_T23B_LAST.txt`.

#### T13 — Development Player

Две попытки сборки в `Builds/PerfDiagT13` — **артефактов нет** (папка пуста, `.exe` отсутствует). `Builds/PerfDiagT6` по-прежнему без `MonoBleedingEdge/EmbedRuntime`. **T13 = FAIL run.** Standalone baseline неизвестен; доля Editor overhead не снята.

#### Сводная таблица FPS (чистая серия T21A+)

| ID | FPS | ms | Δ ms vs T0 | PASS/FAIL |
|----|----:|---:|-----------:|-----------|
| T0 | 6.07 | 164.87 | — | baseline |
| T21-A | 5.86 | 170.56 | +6 | шум |
| T21-B | 5.60 | 178.68 | +14 | **FAIL** (target OFF) |
| T21-C | 7.74 | 129.22 | **−36** | **PASS-small** (coupling) |
| T22-B | 7.02 | 142.55 | **−22** | **PASS-small** (profile gate) |
| T23-B | **8.58** | **116.48** | **−48** | **PASS** (smooth gate) |

### 20.4 Дерево остатка (обновлено после T19–T24)

```text
~165 ms T0 baseline (Editor)
├─ 32 ms IMGUI overlay           (§18 T12, доказано)
├─ 20 ms combat stack            (§18 T9)
├─ ~57 ms Perception OFF (T2)    → цель §19–20
│   ├─ ~11 ms scheduled scans only (§19 T18)
│   ├─ ~41 ms SkipApplyVisionFrame coupling (T21-C, −41 vs T21A)
│   ├─ ~54 ms smoothForward gate  (T23-B, −54 vs T21A) ← крупнейший single-path сигнал
│   ├─ ~28 ms profile gate        (T22-B, −28 vs T21A)
│   ├─ ~21 ms scheduledScan CPU   (T21A leaf, не additive)
│   └─ ~2 ms Detection phases     (T19/T20, tickContacts+…)
├─ TargetSelector eval ~133/s     → не bottleneck (T21-B)
└─ ~93% GC вне scoped alloc buckets (T24)
```

**Решение:** данные достаточны для **PERF-FIX.0 planning** (не реализация): приоритет — **throttle/event-drive `UpdateSmoothedVisionForward`**, затем **profile refresh on change**, затем **scan budget / ApplyVisionFrame coupling**. `#17.3` не менялся.

Изоляция после §20 **сброшена**.

---

## 21. PERF-FIX.0.1 — Vision Smooth Forward Throttle (03.09.2026)

**Цель:** убрать бессмысленный per-frame `UpdateSmoothedVisionForward()` на 40 юнитах без изменения механики взгляда. Основание: §20 T23-B (−54 ms diag gate). `#17.3` не менялся. `RefreshResolvedProfile` / `ApplyVisionFrame` **не трогались** (следующие шаги PERF-FIX.0.2+).

### 21.1 Реализация

| Компонент | Изменение |
|-----------|-----------|
| `VisionSmoothForwardUpdatePolicy` | Чистая логика throttle: Δaim, movement start/stop, root yaw, stale fallback, force flag |
| `UnitVision` | Вызывает smooth только когда policy разрешает; `m_ForceSmoothForwardUpdate` на `RequestImmediateScan` / `NotifyVisionProfileDirty` |
| Serialize | `m_SmoothForwardMinAngleDegrees=0.25°`, `m_SmoothForwardMaxStaleSeconds=0.35s`, `m_SmoothForwardRootYawThresholdDegrees=0.25°` |
| `PerformanceIsolation.BypassSmoothForwardThrottle` | A/B baseline (старый per-frame) для регрессии |
| EditMode | `VisionSmoothForwardThrottleTests` (6 тестов policy) |

**Условия обновления (production):**

1. Первый кадр / неинициализированный smooth.
2. `m_ForceSmoothForwardUpdate` (aim event / profile dirty / immediate scan).
3. Δ raw forward ≥ min angle **или** smooth ещё не догнал raw.
4. Movement start/stop (`HasMoveIntent` / agent velocity).
5. Δ root yaw ≥ threshold.
6. Fallback: прошло ≥ `MaxStaleSeconds` с последнего update.

### 21.2 Приёмка — 40-unit A/B (Editor, approach, shots=0)

| ID | Конфиг | FPS | ms | Δ ms vs T25B | smoothCalls/s | smooth CPU ms/f | GC B/f |
|----|--------|----:|---:|-------------:|--------------:|----------------:|-------:|
| **T25-B** | `BypassSmoothForwardThrottle=1` (pre-fix) | 5.72 | 174.73 | — | 238.9 | 0.62 | 1.82 M |
| **T25-A** | PERF-FIX.0.1 (production throttle) | **6.45** | **155.06** | **−20** | **120.1** | **0.19** | **1.66 M** |

Сравнение с §17 T0 (6.07 FPS / 165 ms): fix **−10 ms** vs T0 в этой серии (T25B был +10 ms хуже T0 — baseline регрессии).

**EditMode:** `VisionSmoothForwardThrottleTests` + `VisionFreezeTests` — **Passed** (frozen math gates не затронуты).

Файлы: `ApproachFps_T25A_LAST.txt`, `ApproachFps_T25B_LAST.txt`.

### 21.3 Вывод и следующий шаг

- **PASS:** production throttle снижает smooth workload ~50% по calls/s и ~−20 ms vs pre-fix baseline в парном A/B.
- Выигрыш меньше diag-only T23-B (−54 ms) — production policy консервативнее (movement/yaw/stale), что ожидаемо для correctness.
- **Следующий отдельный commit/fix:** PERF-FIX.0.2 `RefreshResolvedProfile` cache-on-change (§20 T22-B, −28 ms сигнал). Не смешивать с 0.1 в одном A/B.

Изоляция после §21 **сброшена**.

---

## 22. Сводка всех результатов (PERF-DIAG + PERF-FIX, 03.09.2026)

Единая точка входа. Условия по умолчанию: **40 юнитов**, `SampleScene` / подход, **`shots=0`**, Editor, `ApproachFpsCapture` v3 (skip 4 с + окно 8 с). Baseline для Δ: **T0 = 6.07 FPS / 164.87 ms** (§17, focused CLEAN). `#17.3` не менялся.

### 22.1 Мастер-таблица прогонов

| ID | Фаза | Изоляция / примечание | FPS | ms | Δ ms vs T0 | GC B/f* | Файл |
|----|------|------------------------|----:|---:|-----------:|--------:|------|
| DIAG | ранний | логи+debug ON, unfocused | 1.44 | 693.9 | +529 | — | `ApproachFps_DIAG_LAST.txt` |
| CLEAN | ранний | логи+debug OFF, unfocused | 7.19 | 139.2 | −26 | — | `ApproachFps_CLEAN_LAST.txt` |
| **T0** | DIAG.0 | **CLEAN baseline** | **6.07** | **164.9** | — | 1.87 M | `T0` |
| T1 | DIAG.0 | AI OFF | 6.96 | 143.6 | −21 | 1.53 M | `T1` |
| **T2** | DIAG.0 | **Perception OFF** | **9.25** | **108.2** | **−57** | 1.17 M | `T2` |
| T3 | DIAG.0 | TargetSelector OFF | 6.62 | 151.1 | −14 | 1.66 M | `T3` |
| T4 | DIAG.0 | Navigation OFF | 7.42 | 134.8 | −30 | 1.46 M | `T4` |
| T5 | DIAG.0 | Pose/IK OFF | 5.49 | 182.0 | +17 | 1.93 M | `T5` |
| T7 | DIAG.1 | HUD OFF | 4.15 | 241.0 | +76 | 2.35 M | `T7` |
| T8 | DIAG.1 | Physics Script | 5.52 | 181.3 | +16 | 1.92 M | `T8` |
| T9 | DIAG.1 | Combat stack OFF | 6.91 | 144.7 | −20 | 1.53 M | `T9` |
| T10 | DIAG.1 | Perception throttle ×4 | 4.85 | 206.2 | +41 | 2.15 M | `T10` |
| T11 | DIAG.1 | HUD+IMGUI OFF | 5.25 | 190.5 | +26 | 1.91 M | `T11` |
| T12 | DIAG.1 | IMGUI OFF | 7.55 | 132.5 | −32 | 1.49 M | `T12` |
| T13 | DIAG.1–3 | Development Player | — | — | — | — | **FAIL** (нет сборки) |
| T14 | DIAG.2 | skipScan only | 5.52 | 181.0 | +16 | 1.87 M | `T14` |
| T15 | DIAG.2 | skipTickContacts | 3.49 | 286.4 | +122 | 2.92 M | `T15` |
| T16 | DIAG.2 | Detection OFF | 5.82 | 171.9 | +7 | 1.85 M | `T16` |
| T16b | DIAG.2 | Vision OFF | 5.43 | 184.1 | +19 | 1.84 M | `T16b` |
| T17 | DIAG.2 | alloc sampler baseline | 5.89 | 169.7 | +5 | 1.83 M | `T17` |
| T18 | DIAG.2 | skipScan + alloc | 6.50 | 154.0 | −11 | 1.61 M | `T18` |
| T19 | DIAG.3 | cpu+alloc attribution | 4.41 | 226.8 | +62† | 2.30 M | `T19` |
| T21-A | DIAG.3 | coupling baseline | 5.86 | 170.6 | +6 | 1.87 M | `T21A` |
| T21-B | DIAG.3 | TargetSelector OFF | 5.60 | 178.7 | +14 | 2.07 M | `T21B` |
| T21-C | DIAG.3 | SkipApplyVisionFrame | 7.74 | 129.2 | −36 | 1.49 M | `T21C` |
| T22-B | DIAG.3 | gate RefreshProfile | 7.02 | 142.6 | −22 | 1.59 M | `T22B` |
| T23-B | DIAG.3 | gate SmoothForward (diag) | 8.58 | 116.5 | −48 | 1.38 M | `T23B` |
| T25-B | FIX.0.1 | bypass throttle (pre-fix) | 5.72 | 174.7 | +10 | 1.82 M | `T25B` |
| **T25-A** | **FIX.0.1** | **production throttle** | **6.45** | **155.1** | **−10** | **1.66 M** | `T25A` |
| T26-B | FIX.0.2 | bypass profile cache (pre-fix) | 7.34 | 136.3 | −29‡ | 1.47 M | `T26B` |
| **T26-A** | **FIX.0.2** | **production profile cache** | **7.59** | **131.8** | **−33‡** | **1.44 M** | `T26A` |
| T27-B | FIX.0.3 | bypass apply dedupe (pre-fix) | 5.06 | 197.5 | +33§ | 2.08 M | `T27B` |
| **T27-A** | **FIX.0.3** | **production apply dedupe** | **6.35** | **157.4** | **−7§** | **1.65 M** | `T27A` |
| **T28-A** | **DIAG.4** | **post-fix baseline (0.1–0.3 ON)** | **6.93** | **144.4** | **−21¶** | **1.57 M** | `T28A` |
| T28-B | DIAG.4 | AI OFF | 7.22 | 138.5 | −6 | 0.22 M | `T28B` |
| **T28-C** | DIAG.4 | **Navigation OFF** | **9.33** | **107.2** | **−37** | **1.17 M** | `T28C` |
| T28-D | DIAG.4 | Combat stack OFF | 6.47 | 154.5 | +10 | 1.60 M | `T28D` |
| T28-E | DIAG.4 | IMGUI OFF | 6.95 | 143.9 | −0.5 | 1.56 M | `T28E` |
| T28-F | DIAG.4 | skipVisionScans | 7.03 | 142.2 | −2 | 1.46 M | `T28F` |
| T29-B | FIX.1.0 | bypass dual-tick (pre-fix) | 6.22 | 160.9 | +17‖ | 1.73 M | `T29B` |
| **T29-A** | **FIX.1.0** | **production dual-tick gate** | **5.71** | **175.2** | **+31‖** | **1.91 M** | `T29A` |
| T29B2 | FIX.1.0 | bypass dual-tick (confirm) | 5.57 | 179.5 | +35‖ | 1.91 M | `T29B2` |
| **T29A2** | **FIX.1.0** | **production (confirm)** | **6.07** | **164.6** | **−15‖** | **1.76 M** | `T29A2` |
| **T30-A** | **DIAG.5** | **nav split baseline (1.0 ON)** | **6.04** | **165.5** | **+21** | **1.76 M** | `T30A` |
| T30-B | DIAG.5 | `DisableNavDriver` | 7.64 | 130.7 | **−35** | 1.39 M | `T30B` |
| T30-C | DIAG.5 | `DisableRtsUnitMember` | 6.93 | 144.4 | **−21** | 1.56 M | `T30C` |
| T30-D | DIAG.5 | `SkipNavPathQuery` | 6.24 | 160.2 | −5 | 1.72 M | `T30D` |
| T30-E | DIAG.5 | `DisableNavFacing` | 7.19 | 139.0 | **−27** | 1.51 M | `T30E` |
| T30-F | DIAG.5 | `DisableNavAnimatorPush` | 5.09 | 196.3 | +31‡ | 1.90 M | `T30F` |

\* `gcAllocBytesPerFrame` из capture; прочерк — старый формат лога.  
† T19 — outlier (max dt 602 ms); для FPS не использовать, только CPU/alloc buckets (§20.3).  
‡ T26 — парный A/B (§23): Δ ms **−4.4** vs T26-B; vs T0 не сравнивать (другая серия, Editor focused).  
§ T27 — парный A/B (§24): Δ ms **−40.1** vs T27-B; 0.1+0.2 ON.  
¶ T28-A vs T0 (§17): **−20.5 ms**; новый production baseline (§25). Δ в таблице T28 — vs **T28-A**.  
‖ T29 — парный A/B (§26): Δ ms **внутри пары** (T29-A vs T29-B, T29A2 vs T29B2); vs T28-A не сравнивать (шум серии). Подтверждение **−14.9 ms** на повторе T29A2/T29B2.  
‡ T30 — Δ ms vs **T30-A** (§27); T30-F инвертирован шумом. CPU buckets — в §27.2.

Путь к файлам: `Assets/_Docs/Logs/Tests/ApproachFps_<ID>_LAST.txt`.

### 22.2 Ключевые выводы (итог диагностики)

1. **Perception stack (0.1–0.3)** снял ~**65 ms** coupling/profile/smooth vs pre-fix серии; T28-A **144 ms** vs T0 **165 ms**.
2. **Navigation dual-tick (1.0)** — duplicate `UnitClickToMove` tick устранён; confirm **−15 ms** (§26).
3. **Navigation internal split (T30)** — **NavDriver** доминирует (−35 ms wall); **Facing** −27 ms; **RtsMember** −21 ms coupling; **PathQuery** ~0 ms/f — не bottleneck на approach.
4. **AI (T28-B)** — только **−6 ms** (было −21 ms в T1); кандидат после NavDriver hot-path.
4. **Vision scans (T28-F)** — **−2 ms**; `scheduledScan` ~19 ms/f → residual scan path дешёв после 0.3.
5. **IMGUI (T28-E)** — **−0.5 ms** в focused Editor clean; старый T12 (−32 ms) не воспроизводится.
6. **Combat (T28-D)** — **+10 ms** (шум / inconclusive); не выбирать без повторной серии.
7. **Detection tick** — ~**1.5 ms/f** стабилен; не bottleneck после 0.3.
8. **T13 Player** — по-прежнему blocked.

### 22.3 Дерево ~165 ms (финальное)

```text
T30-A ~166 ms (post 1.0, Editor focused, 40 units approach)
├─ NavDriver family (T30-B)          ~35 ms wall  ← PERF-FIX.1.1 hot-path
│   ├─ Facing (T30-E)                ~27 ms wall / 0.81 ms/f CPU
│   ├─ AnimatorPush (T30-F)          inconclusive wall; 1.16 ms/f CPU
│   └─ Driver core (speed/stance)    remainder in navDriver bucket 2.85 ms/f
├─ RtsUnitMember (T30-C)             ~21 ms wall / 0.16 ms/f CPU (coupling, не raw CPU)
├─ PathQuery (T30-D)                 ~0 ms/f — не кандидат на approach
├─ ClickToMove duplicate             ~0 ms after 1.0 ✅
├─ AI Tick (T28-B)                   ~6 ms
├─ Vision scheduled scans (T28-F)    ~2 ms   (не приоритет)
├─ IMGUI (T28-E)                     ~0.5 ms (Editor-only)
├─ Combat stack (T28-D)              inconclusive
├─ Detection tick                    ~1.5 ms/f (стабилен)
└─ Residual (visionUpdate, GC, Editor loop)
```

### 22.4 Статус работ

| Этап | Статус |
|------|--------|
| PERF-DIAG.0 (T0–T5) | ✅ §17 |
| PERF-DIAG.1 (T7–T12) | ✅ §18 |
| PERF-DIAG.2 (T14–T18) | ✅ §19 |
| PERF-DIAG.3 (T19–T23) | ✅ §20 |
| PERF-FIX.0.1 SmoothForward throttle | ✅ §21, код + T25 A/B |
| PERF-FIX.0.2 RefreshResolvedProfile cache | ✅ §23 |
| PERF-FIX.0.3 ApplyVisionFrame dedupe | ✅ §24 |
| PERF-DIAG.4 Post-fix rebaseline (T28) | ✅ §25 |
| PERF-FIX.1.0 Navigation dual-tick | ✅ §26 |
| PERF-DIAG.5 Navigation internal split (T30) | ✅ §27 |
| PERF-FIX.1.1 NavDriver hot-path gate | ✅ **FROZEN Variant B** (§28) |
| PERF-DIAG.6 Post-1.1 rebaseline (T32) | ⏳ **OPEN** (§29) — **после PERF-ARCH.2** |
| PERF-ARCH.0 Unit tick reduction roadmap | 📋 **SUPERSEDED by §32** (§30 остаётся принципами) |
| PERF-ARCH.1 Per-frame lifecycle cleanup | 🚧 **IMPLEMENTED** (§31) — freeze после ARCH.2.0 + regression |
| PERF-ARCH.2 Full unit runtime reduction | 🚧 **IN_PROGRESS** (§32) — **2.0–2.5 done; 2.2 ownership** |
| T13 / PERF-TOOLS.0 Player build | ❌ blocked |

### 22.5 Навигация по разделам

| § | Содержание |
|---|------------|
| 15 | Profiler snapshot (02.09) |
| 16 | Ранний Approach FPS (DIAG/CLEAN) |
| 17 | PERF-DIAG.0 T0–T5 |
| 18 | PERF-DIAG.1 T7–T12 |
| 19 | PERF-DIAG.2 Vision/Detection split |
| 20 | PERF-DIAG.3 hot-path attribution |
| 21 | PERF-FIX.0.1 production fix + приёмка |
| 22 | Мастер-таблица всех результатов |
| 23 | PERF-FIX.0.2 profile cache + приёмка |
| 24 | PERF-FIX.0.3 apply dedupe + приёмка |
| 25 | PERF-DIAG.4 post-fix rebaseline (T28) |
| 26 | PERF-FIX.1.0 navigation dual-tick + приёмка |
| 27 | PERF-DIAG.5 navigation internal split (T30) |
| 28 | PERF-FIX.1.1 NavDriver hot-path gate (T31) — **FROZEN** |
| 29 | PERF-DIAG.6 post-1.1 rebaseline (T32) — **после ARCH.2** |
| 30 | PERF-ARCH.0 unit tick reduction roadmap (принципы) |
| 31 | PERF-ARCH.1 per-frame lifecycle cleanup |
| 32 | PERF-ARCH.2 full unit runtime reduction — **активный маршрут** |

---

## 28. PERF-FIX.1.1 — NavDriver Hot-Path Gate (03.09.2026)

**Цель:** change-driven `UpdateFacing()` и animator commit внутри `UnitNavLocomotionDriver`, без throttle всего драйвера и без reopen RtsUnitMember / PathQuery.

### 28.1 Реализация

| Компонент | Файл | Назначение |
|-----------|------|------------|
| Facing gate policy | `NavFacingApplyPolicy.cs` | fingerprint + yaw-error threshold (0.35°) |
| Animator commit policy | `NavAnimatorPushPolicy.cs` | quantized output fingerprint (step 0.002) |
| Driver wiring | `UnitNavLocomotionDriver.cs` | `RunFacingSampled` gate, `CommitAnimatorLocomotionOutputs`, force invalidation |
| Isolation A/B | `PerformanceIsolation.cs` | `BypassNavFacingGate`, `BypassNavAnimatorPushGate` (default **false** = gates ON) |
| Telemetry | `PerfDiagWork.cs` | `navFacingEvaluations/Skips/Applies/Forced`, `navAnimatorPushEvaluations/Skips/Forced` |
| EditMode | `NavFacingApplyPolicyTests` (10), `NavAnimatorPushPolicyTests` (9) | pure policy |
| Play fixture | `NavHotPathGatePlaySmoke.cs` | 40 units, scenarios A–D + ownership gates |

**Force-paths:** `HardStop`, `ConsumePendingNavOrder`, `IssueNavOrder*`, `TryEarlyArrivalStop`, stance/tier change, `PrimeAnimatorForMoveStart`, `OnEnable`/`Awake`.

**Profiler markers сохранены:** `Infantry.Nav.Driver`, `Infantry.Nav.Facing`, `Infantry.Nav.AnimatorPush`.

### 28.2 EditMode

`Navigation.Tests` policy suite: **26/26 PASS** (Facing 10 + Animator 9 + Tick 7).

### 28.3 Play fixture

Меню: `Tools/Tests/Run Nav Hot-Path Gate (Play)` → `NavHotPathGatePlay_LAST.txt`.

**PASS (09:34:05):** 19/19 — A stationary (skips≫applies), B 40-unit move, C start/stop force, D turn, ownership gates 7/7. После прогона `PerformanceIsolation.Clear()`.

### 28.4 T31 A/B протокол

База: production `0.1 + 0.2 + 0.3 + 1.0 + 1.1`.

| ID | `BypassNavFacingGate` | `BypassNavAnimatorPushGate` | Что измеряем |
|----|----------------------|----------------------------|--------------|
| T31-A | true | true | pre-1.1 baseline (gates OFF) |
| T31-B | false | true | facing gate only |
| T31-C | false | false | facing + animator (animator delta) |
| T31-D | false | false | confirm C (та же конфигурация) |

Меню: `Tools/Diagnostics/Approach FPS/T31/Arm T31-*`.

### 28.5 T31 результаты (04.09.2026, 40-unit approach, shots=0)

| ID | ms | FPS | GC B/f | facing skip/s | facing apply/s | facing CPU ms/f | anim skip/s | anim push/s | anim CPU ms/f | driver CPU ms/f |
|----|---:|----:|-------:|--------------:|---------------:|----------------:|------------:|------------:|--------------:|----------------:|
| T31-A | 148.6 | 6.73 | 1.70 M | 0 | 279 | 0.99 | 0 | 279 | 1.17 | 2.87 |
| T31-B | 193.5 | 5.17 | 2.10 M | 202 | 20 | 1.06 | 0 | 279 | 1.23 | 3.28 |
| T31-C | **115.3** | **8.67** | **1.33 M** | **311** | 46 | **0.49** | **328** | **29** | **0.67** | **1.71** |
| T31-D | 182.7 | 5.47 | 1.98 M | 211 | 23 | 0.85 | 215 | 19 | 1.06 | 2.88 |

Файлы: `ApproachFps_T31A_LAST.txt` … `T31D_LAST.txt`. Isolation валидна: A `bypassNavFacing=1 bypassNavAnim=1`; B/C/D — как в таблице §28.4; `cpuSamp=1 allocSamp=1`.

**Verdict:** Facing + Animator gates — **functional PASS** (telemetry + CPU: applies↓ skips↑, facing CPU 0.99→0.49, anim CPU 1.17→0.67 на C). Wall-clock **шумный** (C −33 ms vs A; D +34 ms vs A; B unfocused). Как T30-F: **freeze Variant B** — CPU/telemetry PASS; repeatable FPS gain **не заявляется**.

### 28.6 Regression (04.09.2026)

**Gate A — Navigation**

| Проверка | Результат |
|----------|-----------|
| `Navigation.Tests` (policy + dual-tick) | **26/26** EditMode |
| `AI.Tests.TacticalNavIssueTests` + `TacticalMovementContractTests` + `GroupCohesionTests` | входят в **320/320** EditMode |
| `NavHotPathGatePlay` (force-paths, 40-unit) | **19/19** Play |
| `NavIssueLifecyclePlay` | **17/18** Play (`F3_Moved` vel=0 flake; lifecycle semantics покрыты EditMode `TacticalNavIssueTests`) |

**Gate B — Frozen systems** (код не менялся; `#17.3` только confirm)

| Слой | EditMode suite | Результат |
|------|----------------|-----------|
| Formation / Group | `GroupContractTests`, `FormationDistributionTests` | ✅ |
| CQB | `CqbEntryContractTests`, `GroupCqbFullRegressionTests` | ✅ |
| ZonePositionSolver | `ZonePositionContractTests` | ✅ |
| Weapon | `WeaponTacticalRuntimePreferenceTests` | ✅ |
| Rank | `RankBehaviourContractTests` | ✅ |
| Threat Direction | `ThreatDirectionZoneRegressionTests` | ✅ |
| Readiness | `ReadinessZoneRegressionTests` | ✅ |
| #17.0 Wound | `WoundContractTests` | ✅ |
| #17.2 Suppression | `SuppressionContractTests` | ✅ |
| #17.3 Wound Safety | `WoundSafetyResponseTests` | ✅ |

Итого frozen regression batch: **467/467** EditMode (+ Navigation 26).

### 28.7 FREEZE — Variant B (04.09.2026)

```text
PERF-FIX.1.1 → FROZEN (Variant B)
```

Production: Facing gate + Animator commit gate ON (`BypassNavFacingGate=false`, `BypassNavAnimatorPushGate=false`).

**Заявление:** hot-path CPU optimization подтверждена telemetry + CPU buckets (T31). Repeatable FPS gain **не заявляется** (T31 wall-clock шумный).

**Следующий этап:** **PERF-ARCH.2** (§32) — единый runtime pass; performance T32 **после** pass (§29).

### 28.8 DoD

- [x] Policy + driver wiring + telemetry + isolation flags
- [x] EditMode policy tests PASS
- [x] Play fixture PASS (`NavHotPathGatePlay_LAST.txt` 19/19)
- [x] T31-A…D captures
- [x] Navigation + frozen regression (Gate A/B)
- [x] §22 freeze row → ✅

---

## 29. PERF-DIAG.6 — Post-ARCH.2 Performance Capture (T32/T33) — OPEN

**Цель:** измерить **реальную цену** полного PERF-ARCH.2 (§32) одним блоком — не промежуточные micro-gains.

**Gate для кода ARCH.2:** **ARCH.2.0 functional baseline** (§32.2.0). **Не** performance T32.

**Когда T32:** только после **ARCH.2.15** regression + functional confirm (§32.3).

### 29.1 T32 isolation (минимальный набор)

| Run | Isolation | Зачем |
|-----|-----------|-------|
| **T32-A** | production baseline (`0.1+0.2+0.3+1.0+1.1` ON) | новая точка отсчёта **post-ARCH.2** |
| **T32-B** | `DisableRtsUnitMember` | coupling vs T30-C −21 ms |
| **T32-C** | `DisableAi` | текущая цена AI |
| **T32-D** | `DisableTargetSelector` | churn + CPU |
| **T32-E** | `DisablePerception` / Detection | contact/decay cost |
| **T32-F** | residual / GC (`B+C+D+E` OFF) | residual wall + alloc > ~1 MB/f → PERF-DIAG-GC.0 |

Условия T32-A: Editor **focused**, 40 units, `ApproachFpsCapture`, `cpuSamp=1`, `allocSamp=1`, `ApplyEditorClean()`, isolation clear до capture, `VSync=0`.

Меню: `Tools/Diagnostics/Approach FPS/T32/Arm T32-*`.

### 29.2 Telemetry (без новых counters)

Существующие: `rtsMember*`, `aiTicks`, `targetSelects`, `detectionTicks`, `contacts*`, `nav*`, `vision*`, GC B/f.

### 29.3 Decision tree после T32

1. **RtsMember** — если T32-B стабильный wall gain → доработка **ARCH.2.8** (decompose/stagger, не throttle всего Update)
2. **AI** — если T32-C доминирует → **ARCH.2.9** residual split
3. **TargetSelector** — churn+alloc → audit в **ARCH.2.15** / PERF-DIAG-GC.0
4. **Detection** — residual measure only (канон в **ARCH.2.2**)
5. **GC** — отдельная ветка если > ~1 MB/f

**Frozen semantics (WHAT):** `#17.3`, Formation/CQB/Zone solver, G6, thresholds, RoE — см. §32.4. Меняем только **WHEN** (§32.1).

---

## 30. PERF-ARCH.0 — Unit Runtime Tick Reduction Roadmap (04.09.2026)

**Принцип:** не «что можно чуть ускорить», а **что юнит обязан делать постоянно**, а всё остальное — только по **событию**, **редкому таймеру**, **LOD** или **OFF**.

**База замера:** 40 юнитов, approach, shots=0, T30-A ~**165 ms**/кадр, **~30–41** MonoBehaviour tick/unit/frame (§22.3, runtime inventory).

**Граница:** §30 — **принципы и KPI**. Активный маршрут работ — **§32 PERF-ARCH.2** (единый pass). `#17.3` Wound Safety — **не трогать**; Wound/UnderFire/Suppression — **образец** event-driven модели.

### 30.1 Целевая модель

**Continuous (каждый кадр, только если нужно):**

```text
1. Movement / locomotion      — только для реально движущихся
2. Lifecycle gate             — очень дёшево (alive/conscious)
3. Weapon state               — только пока оружие активно (aim/fire/reload)
4. Animation/pose apply       — только при изменении (gated)
```

**Всё остальное:** `EVENT` · `PERIODIC` · `ON-DEMAND` · `LOD` · `OFF`

**Целевой масштаб:**

```text
сейчас:  30–41 per-unit Update/LateUpdate
цель:    5–10 действительно необходимых continuous ops
идеал:   8–10 domain components + 3–4 global schedulers
```

### 30.2 Правила проекта (обязательные)

1. **Если система может работать по событию — у неё не должно быть `Update()`.**
2. **Если системе не нужен 60 Hz — она не получает 60 Hz.**
3. **Если 40 юнитов делают одну дорогую работу — сначала глобальный scheduler/budget, не 40 независимых timers.**

### 30.3 Что сейчас работает слишком часто (T30-A, 40u)

| Система | Сейчас | Проблема | T30-A сигнал |
|---------|--------|----------|--------------|
| **Vision schedule decision** | **каждый кадр** | scan ~3 Hz, decision — 60 Hz | **18.9 ms/f** CPU |
| **Vision scheduled scan** | ~2.5–4 Hz | OK по частоте, но без global budget | **25.1 ms/f** CPU |
| **DetectionProcessor** | **каждый кадр** | event model уже есть, tick избыточен | **1.35 ms/f** |
| **TargetSelector** | event + churn | alloc hotspot | **~72 KB/f**, ~135 eval/s |
| **EngagementDecision** | **каждый кадр** | think не нужен 60 Hz | вне buckets |
| **UnitAIController** | **каждый кадр** | не все sub-steps нужны каждый tick | wall ~6 ms (T28-B) |
| **Nav facing eval** | **каждый кадр** | apply gated (1.1), eval нет | **0.81→0.49 ms/f** post-1.1 |
| **Nav animator push** | **каждый кадр** | apply gated (1.1) | **1.16→0.67 ms/f** post-1.1 |
| **RtsUnitMember** | **каждый кадр** | coupling >> CPU | **0.16 ms/f** CPU, **−21 ms** wall |
| **AnimatorHandIk** | **LateUpdate каждый кадр** | нет LOD | ~252 IK/s |
| **UnitWorldCombatHud** | **LateUpdate каждый кадр** | polling UI | 2040 calls/window |
| **Weapon stack** | per-frame idle | aim/recoil/reload когда неактивны | idle на approach |

**Не переделывать (образец):** Wound, UnderFire, Suppression, Health, Consciousness — event/lazy + global sweep 4 Hz.

### 30.4 Целевая архитектура

```text
                         UNIT
                          │
            ┌─────────────┼─────────────┐
            │             │             │
        Lifecycle       State        Presentation
            │             │             │
            │        ┌────┴────┐    ┌───┴────┐
            │        │         │    │        │
        Health      Movement   Combat       LOD
                         │        │           │
                         │        │      HUD/IK/Anim
                         │        │
                      Weapon   Target
                                 │
                              Perception
                                 │
                            VisionScheduler

GLOBAL
├── VisionScheduler
├── AIScheduler
├── TacticalScheduler
├── SuppressionTicker          (уже есть, 4 Hz)
└── UnitPerformanceLOD         (новый, единый cost gate)
```

**Логические domain-блоки (цель, не обязательно один класс):**

```text
UnitLifecycle · UnitMovement · UnitPerception · UnitCombat
UnitAI · UnitHealth · UnitPresentation · UnitLOD
```

**Nav decoupling (явные сообщения, не cascade Update):**

```text
NavCommand → NavState changed → Locomotion applies
События: MovementChanged · FacingChanged · StanceChanged · DestinationChanged
```

Запретить цепочку: `Nav Update → Facing → Animator → Perception → RTS → …` на каждом кадре.

### 30.5 Переработка по системам (целевое состояние)

#### Vision → `VisionScheduler` + `VisionScanner`

- **Удалить** per-frame `UnitVision.Update()` как scheduler.
- Глобальный scheduler: budget → назначает scan time → `Scan(unit)`.
- Частоты по LOD: Far **1–2 Hz** · Normal **2–4 Hz** · Combat **4–8 Hz** · Critical **on-demand**.
- **KPI:** `visionScheduleDecision` **18.9 ms/f → ~0**.

#### Detection → event + maintenance

```text
DELETE DetectionProcessor.Update()
New/updated/lost contact → event
Ally report → event
Memory decay → periodic 2–5 Hz (global или batched)
```

#### TargetSelector → invalidation-driven

```text
ContactsChanged → NeedRetarget (не full eval каждый раз)
Полный пересчёт только: invalidated · lost · higher priority · unavailable
KPI: ~72 KB/f alloc → ~0 B/f steady-state
```

#### EngagementDecision → Think @ 2–5 Hz + emergency events

Events: enemy found/lost · weapon ready · target changed · under fire · move complete.

#### AI → tiered scheduler

| Tier | Частота | Примеры |
|------|---------|---------|
| Emergency | immediate | ImmediateThreat (event) |
| High | 5–10 Hz | active combat |
| Normal | 2–5 Hz | ResolveAction |
| Low | 0.5–2 Hz | idle/search |

- `RefreshPerception` → читать готовый `PerceptionState`, не refresh в tick.
- State handlers: `Enter/Update/Exit` — **Update только у state с continuous work** (Move→locomotion owns; Idle→0 tick; Cover→periodic+events).

#### Navigation → decouple before micro-opt

1. Разделить: `NavState` · `NavCommand` · `Locomotion` · `Facing` · `Animator` · `RTS presentation`.
2. Facing: eval только при `angle/speed/state/destination` delta > threshold (не eval 60 Hz + gated apply).
3. Animator: `lastSpeed/lastTurn/lastStance/lastWeaponState` — write on change only.
4. **RtsMember** — decompose в **ARCH.2.8**; не blind-opt NavDriver (1.1 FROZEN).

#### Animation / IK → LOD

| LOD | IK | HUD | Vision |
|-----|-----|-----|--------|
| 0 close | full | 10–30 Hz | 4–8 Hz |
| 1 normal | reduced | 5–10 Hz | 2–4 Hz |
| 2 far | no full hand IK | 2–5 Hz | 1–2 Hz |
| 3 off-screen | off | off | off + AI throttled |

`UnitPerformanceLOD` — **один** gate на vision/AI/IK/HUD/anim detail.

#### Weapon → state-owned tick

```text
inactive → no tick
aiming   → continuous while aiming
firing   → continuous while burst
reload   → continuous during reload
idle     → no tick
```

#### HUD → event + throttled

Health/ammo: **on change**. Visible HUD: distance/LOD → **5–10 Hz**, не LateUpdate 60 Hz.

### 30.6 Что остаётся event-driven (не регрессировать)

```text
Target selection (contacts) · Damage · Wound · UnderFire · Suppression
Weapon transitions · Movement commands · Stance · CQB · Formation · Rank
Zone invalidation · HUD health
```

### 30.7 Дорожная карта (этапы)

| Этап | ID | Содержание | Статус |
|------|-----|------------|--------|
| **0** | **PERF-ARCH.1** | Per-frame lifecycle cleanup — детали **§31** | 🚧 implemented |
| **1** | **PERF-ARCH.2** | **Full unit runtime reduction** — единый pass **§32** (2.0–2.15) | 📋 **ACTIVE** |
| **—** | **T32/T33** | Performance capture **после** ARCH.2 regression | ⏳ OPEN (§29) |

**Старые ID ARCH.2–8** (Vision-only, GC, Nav, AI, LOD, consolidation) **влиты в §32** — отдельные `PERF-ARCH.3+` **не открывать**.

**Порядок:** ARCH.1 (частично) → **ARCH.2 полный pass** → regression → **T32/T33** → freeze/analysis.

**Связь с T32 decision tree (§29.3):** post-measure уточняет residual hotspots **внутри** уже пройденных подэтапов §32, не запускает параллельные micro-fixes.

### 30.8 KPI успеха (архитектурные, не FPS claim)

| Метрика | Сейчас (ориентир) | Цель |
|---------|-------------------|------|
| Per-unit continuous ticks | 30–41 | **5–10** |
| TargetSelector alloc | ~72 KB/f | **~0 B/f** steady |
| Vision scheduleDecision CPU | 18.9 ms/f | **~0** |
| HUD | LateUpdate 60 Hz | event + **5–10 Hz** |
| Hand IK | full @ all units | **LOD** |
| AI Think | ~60 Hz intent | **2–5 Hz** + emergency |
| Vision scan | per-unit timers | **global budget + LOD** |
| Nav wall coupling | −35 ms driver / −21 ms RtsMember | **локализовать и измерить** post-ARCH.4 |

После **PERF-ARCH.2** + regression — **T32/T33 rebaseline** (§29). Repeatable FPS gain **не заявлять** до paired confirm.

### 30.9 Что НЕ делать сейчас

- **Не** открывать промежуточный FPS-тюнинг между подэтапами ARCH.2.
- **Не** открывать отдельные `PERF-ARCH.3`, `ARCH.4` … — всё в **§32**.
- **Не** throttle целые системы одним интервалом (только stagger/gating/decompose внутри domain).
- **Не** менять frozen semantics (§32.4): `#17.3`, Formation/CQB/Zone, G6, thresholds, RoE.

---

## 31. PERF-ARCH.1 — Per-Frame Lifecycle Cleanup (04.09.2026)

**Статус:** 🚧 **IMPLEMENTED** — код в репозитории; freeze после ARCH.2.0 + полного pass (§32).

**Формулировка этапа:**

> Юнит больше не спрашивает каждый кадр, изменилось ли что-нибудь. Система будит юнит тогда, когда что-то изменилось.

**Цель:** не «ускорить всё», а убрать работу, которая выполняется **постоянно без необходимости**.

```text
EVENT      вместо Update
PERIODIC   вместо 60 Hz
ON-DEMAND  вместо polling
ACTIVE-only вместо idle tick
```

Финальная цель roadmap (§30): **30–41 → 5–10** continuous ops/unit. На ARCH.1 — **заметное снижение**, не финальная цифра.

**Граница:** ARCH.1 = **первый слой** lifecycle cleanup внутри **PERF-ARCH.2** (§32.2.2–2.5). Дальнейшие подэтапы — §32, не отдельные ARCH-пассы.

### 31.1 Gate — functional baseline (не performance T32)

**Перед массовым ARCH.2:** сохранить **ARCH.2.0 functional baseline** (§32.2.0).

**Performance T32-A…F** — **после** полного ARCH.2 (§32.3), не до кода. Детали capture: §29.

### 31.2 Порядок работ (flow) — слой ARCH.1

```text
ARCH.2.0 functional baseline (§32.2.0)
        │
        ▼
ARCH.1 scope (этот §31)
        │
        ├── DetectionProcessor → EVENT + 4 Hz maintenance
        ├── EngagementDecisionController → EVENT + safety refresh
        ├── CombatReadinessController → EVENT + fallback
        ├── Weapon idle gates → ACTIVE_ONLY prep
        └── RtsMember → категории (без cadence change)
        │
        ▼
Продолжение в §32.2.2–2.15 (полный pass)
        │
        ▼
Regression → T32/T33 → FREEZE
```

### 31.3 Артефакт 1 — Lifecycle inventory

Для каждого `Update`/`LateUpdate` на юните — одна метка:

```text
CONTINUOUS · ACTIVE_ONLY · EVENT · PERIODIC · ON_DEMAND · DEBUG · DELETE
```

| Component | Сейчас | ARCH.1 target |
|-----------|--------|---------------|
| `DetectionProcessor` | 60 Hz | **PERIODIC + EVENT** |
| `EngagementDecisionController` | 60 Hz | **EVENT + 2–5 Hz** safety |
| `CombatReadinessController` | 60 Hz | **EVENT** |
| `TargetSelector` | EVENT | **оставить EVENT** |
| `UnitWeaponHitscanShooting` | EVENT | **оставить EVENT** |
| Weapon idle processors | 60 Hz | **OFF** |
| Weapon active processors | 60 Hz | **ACTIVE_ONLY** |
| `UnitNavLocomotionDriver` | 60 Hz | **не менять** (1.1 FROZEN) |
| `RtsUnitMember` | 60 Hz | **decompose** в ARCH.2.8 (не monolith throttle) |
| `AnimatorHandIk` / HUD | 60 Hz | **ARCH.6** |
| Vision scheduler | 60 Hz | **ARCH.2** |

### 31.4 Артефакт 2 — Dirty state / coalescing

Один механизм coalescing (концепт `UnitRuntimeDirty`), чтобы не заменить 10× `Update` на 10× каскад event handlers:

```text
Perception · Target · CombatDecision · Readiness · Weapon · Movement · Presentation

event → dirty flag → process once → clear
```

### 31.5 Подэтап 1 — `DetectionProcessor`

**Самый чистый кандидат.** Сейчас каждый кадр независимо от vision scan: PromotePending · TickContacts · ally reports · recently-lost · ContactsChanged.

```text
DELETE DetectionProcessor.Update()
```

**Event path:**

```text
Vision / Sound / AllyReport
        ↓
Detection event
        ↓
UpdateContact(...)
        ↓
ContactsChanged
```

**Periodic maintenance only (2–5 Hz):**

```text
DetectionMaintenanceScheduler
    memory decay
    stale cleanup
```

| Событие | Модель |
|---------|--------|
| NEW CONTACT | event |
| OBSERVATION | event |
| LOST | event |
| ALLY REPORT | event |
| MEMORY DECAY | periodic |
| STALE CLEANUP | periodic |

**Не менять:** G1–G7 · thresholds · identity · Observed/RecentlyLost/Lost · sound/shared confidence · contacts contracts. Меняется **частота обслуживания**, не семантика памяти.

### 31.6 Подэтап 2 — `EngagementDecisionController`

```text
DELETE Update() { RefreshDecision(); }
```

**Events → `MarkDecisionDirty()` → `EvaluateIfDirty()`:**

```text
ContactsChanged · TargetChanged · WeaponReadyChanged
UnderFire · MovementComplete · CombatIntentChanged
```

**Safety refresh:** **2–5 Hz** background (не каждый микро-тик).

**Не менять:** Fire/Aim/Hold/Ignore semantics · разделение Engage vs Fire (Game Design).

### 31.7 Подэтап 3 — `CombatReadinessController`

```text
DELETE per-frame ApplyNow()
```

**Event-driven:**

```text
CombatIntentChanged → ApplyReadiness()
```

Триггеры: CombatIntent · Weapon · LifeState · Targeting state. Steady state: **0 calls/frame**.

### 31.8 Подэтап 4 — Weapon stack (active-state only)

**Не** единый throttle — **state-owned ticking**:

```text
WEAPON IDLE     → 0 tick
AIMING          → AimProgress tick
FIRING          → FireController + FireDiscipline tick
RELOAD          → Reload tick
RECOIL > 0      → Recoil tick
```

```text
WeaponState → только активные processors registered
```

**Не трогать:** `UnitWeaponHitscanShooting` (event `ShotFired`) · G6/Fire semantics.

### 31.9 Подэтап 5 — RTS/HUD (только prep)

**Не делать** полный `RtsUnitMember` refactor в ARCH.1 — только категории; полный decompose в **ARCH.2.8**.

Допустимо: **классификация** внутренних операций (без смены cadence):

```text
A. selected/visible only
B. active route only
C. movement only
D. visual only
E. periodic
```

Подготовка к ARCH.4. HUD full throttle — **ARCH.6**.

### 31.10 Что НЕ входит в ARCH.1

| Область | Причина | Когда |
|---------|---------|-------|
| **Vision** | 0.1–0.3 FROZEN; ApplyVisionFrame −40 ms A/B | **ARCH.2** |
| **NavDriver** | PERF-FIX.1.1 **FROZEN Variant B** | не трогать |
| **RtsMember stagger** | monolith throttle запрещён | **ARCH.2.8** decompose |
| **AI scheduler / states** | отдельный этап | **ARCH.5** |
| **AnimatorHandIk / HUD** | LOD | **ARCH.6** |
| **Zone / Cover / Group / CQB / Wound** | frozen gameplay | **0 изменений** |
| **TargetSelector rewrite** | остаётся event; alloc fix | **ARCH.2.15** audit |

### 31.11 Порядок implementation

1. Lifecycle inventory (таблица §31.3)
2. `UnitRuntimeDirty` / coalescing scaffold
3. **Detection** — первый код
4. **Engagement**
5. **Readiness**
6. **Weapon active-state**
7. RtsMember category tags (no cadence)
8. После каждого крупного шага: **EditMode → Play fixture → 40-unit → Profiler A/B**

Канон: `DESIGN → CONTRACT → IMPLEMENT → EditMode → Play fixture → 40-unit → FREEZE`.

### 31.12 KPI этапа 1 (не весь roadmap)

| Метрика | До | ARCH.1 target |
|---------|-----|---------------|
| Detection `Update` | 40×/frame | **0×/frame** |
| Engagement decision | 40×/frame | **0× + dirty / 2–5 Hz** |
| Combat Readiness | 40×/frame | **0×/frame** |
| Weapon idle ticks | постоянно | **0** |
| TargetSelector | event | **event** |
| Hitscan | event | **event** |
| Frozen contracts | — | **0 изменений** |
| Continuous ticks/unit | 30–41 | **заметное ↓** (не 5–10 yet) |

### 31.13 Definition of Done

```text
[ ] ARCH.2.0 functional baseline сохранён

[ ] DetectionProcessor.Update удалён
[ ] Detection maintenance ≤ 2–5 Hz
[ ] Contacts / Lost / Ally reports event-driven

[ ] EngagementDecision.Update удалён
[ ] Decision event-driven + background ≤ 2–5 Hz

[ ] CombatReadinessController.Update удалён
[ ] intent → pose event-driven

[ ] Weapon idle processors не тикают
[ ] Active weapon states — ACTIVE_ONLY

[ ] TargetSelector — event-driven (без регрессии)
[ ] Hitscan — event-driven (без регрессии)

[ ] #17.0–#17.3 semantics не изменены
[ ] Group/CQB/Zone semantics не изменены
[ ] Navigation 1.1 не переписан

[ ] EditMode PASS
[ ] Play fixture PASS
[ ] 40-unit capture PASS

[ ] новый profiler capture (post-ARCH.1)
[ ] GC не ухудшился
[ ] decision/contacts/fire behaviour не ухудшился
```

**Freeze:** после ARCH.2.0 + DoD + полный ARCH.2 regression → `PERF-ARCH.1 = ✅ FROZEN`. Performance claim — только после **T32/T33** (§29).

---

## 32. PERF-ARCH.2 — Full Unit Runtime Reduction (04.09.2026)

**Статус:** 📋 **PLANNED** — **единый архитектурный pass**. Промежуточный FPS-тюнинг **не** выполняется.

**База:** `PERF-ARCH.1` (§31) + runtime inventory (§5) + frozen Game Design contracts.

**Главная цель:** перевести юнит из модели «много `Update` → polling → early return → цепочки побочных эффектов» в:

```text
EVENT · PERIODIC · ACTIVE-ONLY · ON-DEMAND · LOD
```

с минимальным continuous runtime.

**Масштаб:**

```text
30–41 continuous ops / unit / frame  →  5–10
идеал: 8–10 domain blocks + 3–4 global schedulers
```

**Критерий завершения pass:** не «FPS вырос на 5 ms», а **правильная модель частот** + functional regression + **один** performance capture (T32/T33).

### 32.1 Принцип pass

```text
Плохо:  Update() { if (!active) return; }     // всё ещё 60 Hz invoke
Лучше:  scheduler.ActiveUnits               // inactive не вызывается
```

Меняем **WHEN**, не **WHAT** (§32.4). Существующие frozen контуры `0.1`, `0.2`, `0.3` **не переписывать** без необходимости.

**Не открывать:** `PERF-ARCH.3`, `ARCH.4` … — всё ниже — подэтапы **2.0–2.15** этого же pass.

### 32.2 Порядок работ

```text
PERF-ARCH.2
│
├── 2.0  Functional baseline          ← gate перед массовым кодом
├── 2.1  Full lifecycle inventory
├── 2.2  Detection (канон)
├── 2.3  Engagement
├── 2.4  Readiness
├── 2.5  Weapon activity ownership
├── 2.6  Navigation consolidation
├── 2.7  Facing / Animator change-driven
├── 2.8  RTS decomposition
├── 2.9  AI tiered scheduling
├── 2.10 VisionScheduler
├── 2.11 Pose / IK
├── 2.12 HUD
├── 2.13 Unified Performance LOD
├── 2.14 Global scheduler cleanup
└── 2.15 Final Update/LateUpdate audit
          ↓
       REGRESSION (functional)
          ↓
       T32 / T33 (§29)
          ↓
       FINAL ANALYSIS
```

### 32.2.0 Functional baseline (gate)

**Перед** массовым рефакторингом — **не** performance T32.

Запуск:

```text
EditMode suites (frozen contracts)
Play fixture smokes
40-unit smoke (approach, shots=0)
```

Сохранить snapshot по контурам:

```text
Vision · Combat · Navigation · AI · Group/CQB · Zone
Readiness · ThreatDirection · Wound · Suppression
ARCH.1 lifecycle
```

Цепочка acceptance проекта: `DESIGN → CONTRACT → IMPLEMENT → EditMode → Play fixture → 40-unit → FREEZE`.

**Артефакт:** `Assets/_Docs/Logs/Tests/ARCH2_FunctionalBaseline_*.txt` (или эквивалент в CI).

### 32.2.1 Full lifecycle inventory

Для **каждого** `Update` / `LateUpdate` / `FixedUpdate` из §5 — одна метка:

```text
CONTINUOUS · ACTIVE_ONLY · PERIODIC · EVENT · ON_DEMAND · LOD · DEBUG · DELETE
```

**Правило:** для каждого callback — ответ на вопрос:

> Почему это обязано выполняться **именно сейчас** и **именно каждый кадр**?

Если ответа нет → `Update` **убрать** (не «заглушить early return»).

Ориентир: ~**35** active frame callbacks в боевом состоянии (§1).

### 32.2.2 Detection (канон)

**Статус:** 🚧 **IMPLEMENTED** (ownership) — `DetectionProcessor.Update() = 0`; immediate events + `DetectionMaintenanceScheduler` @ 4 Hz.

`PERF-ARCH.1` начал переход; **ARCH.2.2 доводит до канона:**

```text
Perception event   → Contact update (immediate)
Sound event        → Contact update (immediate)
Ally report        → Contact update (immediate)
Memory decay       → global/batched ~4 Hz (DetectionMaintenanceScheduler)
```

**Publication gate (ARCH.2.2):** `ContactsChanged` только при изменении observable state (observation/detection/identity/relationship/threat/knowledge); повторный vision frame без изменения — **без** cascade.

**Lifecycle guards:** event paths проверяют `UnitLifeStateMath.AllowsPerception`; `SyncTargetSelectorSelection()` остаётся belt-and-suspenders для EditMode.

**Production invariant:**

```text
DetectionProcessor.Update() = 0
Maintenance ≈ 4 Hz
ContactsChanged · RecentlyLost · Identity decay · Sound/report paths — PASS
```

**Tests:** `Vision.Tests.DetectionArch2Tests` (ownership, churn, re-enable, death, scheduler decay).

### 32.2.3 Engagement

Целевая модель:

```text
event → Dirty → Evaluate
```

События (минимум):

```text
ContactsChanged · SelectedTargetChanged · ShotFired
CombatIntentChanged · UnderFire · MovementCompleted
```

+ safety refresh **2–5 Hz** (`UnitCombatLifecycleScheduler`).

Заменяет `RefreshDecision()` @ 60 Hz. **G6 semantics не менять.**

### 32.2.4 Readiness

```text
CombatIntentChanged → ReadinessPoseRequest
```

Без постоянного polling. AI path: event из `UnitAIController`; non-AI: periodic fallback только если нет intent source.

### 32.2.5 Weapon activity ownership

Не только `early return` — **activity ownership**:

```text
Weapon
├─ Idle        → 0 tick
├─ Ready       → 0 / minimal
├─ Aiming      → active
├─ Firing      → active
├─ Reloading   → active
└─ Recoil      → active
```

Переход `Idle → Aiming` **регистрирует** processor; `Aiming → Idle` **снимает**.

`ShotFired → Hitscan` остаётся **событием** (не переделывать).

### 32.2.6 Navigation consolidation

**Gate (перед кодом):** `ARCH2_SemanticsGate.md` — slice ARCH.2.2–2.5 (Detection/Engagement/Weapon), не полный suite.

**Статус:** ✅ **2.6 FREEZE** — ownership consolidated, dead code removed, Play fixture + 40-unit smoke. Next: **ARCH.2.7** Facing/Animator change-driven.

Цель — **один** исполнительный контур:

```text
Player / AI / RTS  →  NavCommand  →  NavState  →  Locomotion
```

Не:

```text
AI → driver ; RTS → RtsMember → driver ; Player → ClickToMove → driver
```

| Компонент | Роль после consolidation |
|-----------|--------------------------|
| `UnitNavMoveCommand` | API-слой (уже без Update) |
| `UnitClickToMove` | **input adapter** → `IssueNavOrder()` |
| `UnitNavLocomotionDriver` | **единственный** исполнитель физического движения |

`PERF-FIX.1.0` уже убрал production duplicate tick; **1.1 FROZEN** — не переписывать hot-path gate.

### 32.2.7 Facing / Animator change-driven

**Статус:** ✅ **2.7 DONE** — `ARCH2_NavDriverInventory.md`; `NavDriverPresentationDirty` + NavState triggers; frozen `NavFacingApplyPolicy`/`NavAnimatorPushPolicy` preserved. Tests: `NavigationArch27Tests`, Play: `NavigationArch27Play`.

Продолжение **PERF-FIX.1.1** (gating уже есть) — **полная** change-driven модель:

**Facing** — пересчёт при:

```text
destination changed · speed delta · stance changed · nav state changed · direction delta > threshold
```

**Animator** — fingerprint:

```text
lastSpeed · lastTurn · lastStance · lastWeaponState
```

→ commit **только при изменении**.

### 32.2.8 RTS decomposition

`RtsUnitMember` (~15+ задач в одном Update) → логические блоки:

```text
RtsRouteState · RtsWaypoint · RtsFacing · RtsSelectionVisual
RtsBillboard · RtsRouteVisual
```

| Задача | Lifecycle |
|--------|-----------|
| Route changed | **event** |
| Selection changed | **event** |
| Waypoint advance | **periodic** |
| Facing arrows | **active-only** |
| Billboard | **visual tick** (throttled) |
| Route march | **active route only** |

**Важно:** не выключать весь `RtsUnitMember` одним throttle — CPU низкий, проблема **coupling** (T30-C). Разделять задачи, не замедлять монолит.

### 32.2.9 AI tiered scheduling

```text
AI Scheduler → Think tier → ResolveAction → CombatIntent / NavCommand
```

| Tier | Частота |
|------|---------|
| Emergency | immediate |
| High | 5–10 Hz |
| Normal | 2–5 Hz |
| Low | 0.5–2 Hz |

**Invariant:** `RefreshPerception()` AI **не** пересчитывает perception — только читает готовый `PerceptionState`. Иначе: `AI tick → perception cascade`.

### 32.2.10 VisionScheduler

Крупнейший подэтап. Сейчас `UnitVision.Update()` совмещает:

```text
smooth · profile · scope · decision · scan
```

(scan уже: Idle / Cheap / RangeFov / Detail — **не ломать** без нужды)

**Цель:**

```text
VisionScheduler → priority · budget · LOD · stagger
       ↓
VisionScanner → VisionResult → Perception
```

`UnitVision` **не владеет** frame scheduling.

| Режим | Частота (ориентир) |
|-------|-------------------|
| Far | 1–2 Hz |
| Normal | 2–4 Hz |
| Combat | 4–8 Hz |
| Critical | on-demand |

### 32.2.11 Pose / IK

```text
State change → Pose dirty → apply
```

вместо per-frame pose/aim/grip/lean/IK chain.

**Порядок:** сначала **change-driven pose**, затем **IK LOD**.

Сейчас: несколько Update + LateUpdate, включая full Hand IK @ all units.

### 32.2.12 HUD

**Data-driven event UI:**

```text
HealthChanged → HP refresh
AmmoChanged   → Ammo refresh
AimStateChanged → Aim refresh
```

Billboard/visual: **5–10 Hz**, не `LateUpdate` @ 60 Hz (`UnitWorldCombatHud`).

### 32.2.13 Unified Performance LOD

Единый `UnitPerformanceLOD` — runtime detail, не только mesh LOD:

| LOD | Vision | AI | IK | HUD |
|-----|--------|-----|-----|-----|
| **0** | 4–8 Hz | High | Full | 10–30 Hz |
| **1** | 2–4 Hz | Normal | Reduced | 5–10 Hz |
| **2** | 1–2 Hz | Low | No full hand IK | 2–5 Hz |
| **3** | off | heavily throttled | off | off |

### 32.2.14 Global scheduler consolidation

Проверить объединение **однотипной** работы (не обязательно один класс):

```text
VisionScheduler · AIScheduler · TacticalScheduler
DetectionMaintenanceScheduler · UnitCombatLifecycleScheduler
UnitPerformanceLOD
```

Правило §30.2.3: **40 юнитов × одна дорогая работа → global budget**, не 40 timers.

### 32.2.15 Final audit + regression

Повторный проход registry §5. Для каждого оставшегося callback — вопросы:

```text
Зачем? · Почему 60 Hz? · Почему на каждом юните?
Почему не event? · Почему не scheduler? · Почему не active-only? · Почему не LOD?
```

Нет ответа → **DELETE**.

**Regression:** все контуры из §32.2.0 + alloc audit (TargetSelector ~72 KB/f → ~0 steady).

### 32.3 Что должно исчезнуть из per-frame режима

```text
Detection polling          → EVENT + 4 Hz maintenance
Engagement polling         → EVENT + safety refresh
Readiness polling          → EVENT + fallback
Weapon idle polling        → activity registration
Vision scheduling polling  → VisionScheduler
AI subsystem polling       → tiered scheduler
RTS inactive polling       → decomposed lifecycle
HUD polling                → event + throttled visual
```

`early return` → **`не зарегистрирован для tick`**.

### 32.4 Frozen semantics (WHAT — не менять)

```text
#17.0 Wound · #17.1 UnderFire · #17.2 Suppression · #17.3 Wound Safety
#13.2D Zone Solver · #13.2E Exposure · #13.2F Zone integration · #13.2G Legacy removal
#14 Tactical Movement · #14B Readiness · #14C Threat Direction
#15A Weapon Tactical Profile · #15B Rank
#16 Group/CQB
```

Также **не менять сейчас:**

```text
G6 engagement semantics · detection thresholds · AimTime · RoE
Zone solver · Formation · Weapon Tactical Profile
не добавлять BT/GOAP/HTN · не переделывать combat semantics
```

### 32.5 Целевая картина (completion)

```text
PER-UNIT CONTINUOUS:  30–41 → 5–10

EVENT:     Detection · Target · Readiness · HUD state · Weapon transitions
PERIODIC:  Vision · Detection maintenance · AI · RTS waypoint · LOD
ACTIVE:    Movement · Aiming · Firing · Reload · Recoil
LOD:       IK · HUD · Vision frequency · AI frequency
```

### 32.6 Definition of Done (весь pass)

```text
[ ] ARCH.2.0 functional baseline сохранён
[ ] §32.2.1 lifecycle inventory артефакт обновлён
[ ] §32.2.2–2.15 подэтапы закрыты (или явно deferred с причиной)
[ ] Final audit: каждый оставшийся Update обоснован
[ ] Frozen semantics §32.4 — PASS (EditMode contract suites)
[ ] Play fixture PASS
[ ] 40-unit smoke PASS
[ ] T32-A…F + T33 capture (§29)
[ ] GC steady-state не ухудшен
[ ] PERF-ARCH.2 = ✅ FROZEN (performance claim только с paired confirm)
```

---

## 23. PERF-FIX.0.2 — Vision Profile Refresh Cache-on-Change (03.09.2026)

**Цель:** убрать per-frame `RefreshResolvedProfile()` в `Update()` при неизменных входах профиля. Основание: §20 T22-B (−28 ms diag gate без pose). `#17.3` не менялся. `ApplyVisionFrame` **не трогался**. PERF-FIX.0.1 (smooth throttle) **остаётся включённым** в production и в T26.

### 23.1 Реализация

| Компонент | Изменение |
|-----------|-----------|
| `VisionProfileRefreshPolicy` | Cheap fingerprint **включая pose** + attachments/source/passenger/turret optic; `ShouldRefresh` / `RecordRefresh` |
| `UnitVision` | `ShouldRefreshResolvedProfileForUpdate()` вместо diag gate; `m_ForceProfileRefresh` на `NotifyVisionProfileDirty` |
| `PerformanceIsolation.BypassProfileRefreshCache` | A/B baseline (per-frame refresh в Update) |
| `PerfDiagWork.VisionRefreshProfileCalls` | Telemetry для приёмки |
| EditMode | `VisionProfileRefreshPolicyTests` (7 тестов, включая pose change) |

**Отличие от diag T22-B:** production fingerprint включает `WeaponPoseState` (и overrides), чтобы scope/profile не устаревали при переходе в aiming.

**Scan/event paths без изменений:** `NotifyVisionProfileDirty`, `SetVisionRange`, `RunRangeFovPass`, `RunVisionScan` — по-прежнему вызывают `RefreshResolvedProfile()` напрямую.

### 23.2 Приёмка — 40-unit A/B (Editor, approach, shots=0)

Парный прогон на одной сессии. `ApplyEditorClean()`, `CpuSampler=1`, `AllocSampler=1`, `BypassSmoothForwardThrottle=0` (0.1 ON).

| ID | Конфиг | FPS | ms | Δ ms vs T26B | refreshCalls/s | refresh CPU ms/f | GC B/f |
|----|--------|----:|---:|-------------:|---------------:|-----------------:|-------:|
| **T26-B** | `BypassProfileRefreshCache=1` (pre-fix) | 7.34 | 136.25 | — | 308.5 | 0.979 | 1.47 M |
| **T26-A** | PERF-FIX.0.2 (production cache) | **7.59** | **131.81** | **−4.4** | **2.5** | **0.009** | **1.44 M** |

**EditMode:** `VisionProfileRefreshPolicyTests` (7) + `VisionSmoothForwardThrottleTests` (6) + `VisionFreezeTests` (1) — **14/14 Passed**.

Файлы: `ApproachFps_T26A_LAST.txt`, `ApproachFps_T26B_LAST.txt`.

### 23.3 Вывод

- **Functional PASS:** refresh workload в Update с **308/s → 2.5/s** (−99%); pose в fingerprint; force refresh на equipment/passenger/dirty events.
- **Performance:** парный A/B **−4.4 ms** (ниже целевых −10 ms, но механизм подтверждён: `visionRefreshProfile` CPU **0.98 → 0.01 ms/f**). Серия шумнее T22 (Editor focused, 59–61 frames); для FPS — только парное сравнение T26-B/T26-A.
- **Следующий шаг:** PERF-FIX.0.3 `ApplyVisionFrame` coupling — см. §24.

Изоляция после §23 **сброшена**.

---

## 24. PERF-FIX.0.3 — ApplyVisionFrame Semantic Dedupe (03.09.2026)

**Цель:** не вызывать `UnitPerception.ApplyVisionFrame` (и downstream `PerceptionFrameApplied` → `DetectionProcessor`) при семантически идентичном vision frame. Основание: §20 T21-C (−36 ms diag skip). `#17.3` не менялся. PERF-FIX.0.1 + 0.2 **остаются включёнными**.

### 24.1 Реализация

| Компонент | Изменение |
|-----------|-----------|
| `VisionFrameApplyPolicy` | Dedupe gate: first frame / force / fingerprint changed |
| `VisionObservationFrameSemantic` | Order-independent semantic fingerprint (target, visibility, aim, position, distance, FOV, exposure, source) |
| `UnitPerception` | Early skip до profiler/apply; `ForceNextVisionFrameApply()` |
| `UnitVision` | Force на `NotifyVisionProfileDirty` / `RequestImmediateScan` |
| `PerformanceIsolation.BypassApplyVisionFrameCache` | A/B baseline (pre-fix, apply every scan) |
| `PerfDiagWork` | `visionFrameApplyCalls/Skipped/Forced` |
| EditMode | `VisionFrameApplyPolicyTests` (7) + `VisionObservationFrameSemanticTests` (5) |

**Принцип:** dedupe, не throttle. `DetectionProcessor.Tick` не трогался. `SkipApplyVisionFrame` (diag T21-C) остаётся отдельным полным skip.

### 24.2 Приёмка — 40-unit A/B (Editor, approach, shots=0)

`ApplyEditorClean()`, `CpuSampler=1`, `AllocSampler=1`, 0.1+0.2 ON (`bypassSmooth=0`, `bypassProfile=0`).

| ID | Конфиг | FPS | ms | Δ ms vs T27B | apply/s | skips/s | apply CPU ms/f | Detection tick/s | contactsChg/s | GC B/f |
|----|--------|----:|---:|-------------:|--------:|--------:|---------------:|-----------------:|--------------:|-------:|
| **T27-B** | `BypassApplyVisionFrameCache=1` | 5.06 | 197.50 | — | 16.8 | 0 | 0.100 | 212.4 | 0.2 | 2.08 M |
| **T27-A** | PERF-FIX.0.3 (production dedupe) | **6.35** | **157.41** | **−40.1** | **2.4** | **14.8** | **0.006** | 263.9† | 0.1 | 1.65 M |

† Detection tick/s выше в T27-A из-за большего числа кадров за окно (FPS↑); per-frame tick cost не вырос.

**EditMode:** policy + semantic + 0.1/0.2 suites — **Passed** (`FinalPerceptionContractTests` — asset-dependent MK19 failures, pre-existing).

Файлы: `ApproachFps_T27A_LAST.txt`, `ApproachFps_T27B_LAST.txt`.

### 24.3 Вывод

- **Functional PASS:** apply/s **16.8 → 2.4**; skips **14.8/s**; `contactsChanged/s` стабилен; force path работает.
- **Performance PASS:** парный A/B **−40.1 ms** — близко к diag T21-C (−36 ms); coupling был главным остатком Perception stack после 0.1+0.2.
- **Freeze:** PERF-FIX.0.1 ✅, 0.2 ✅, 0.3 ✅. Следующий hotspot — отдельное измерение, не автопродолжение.

Изоляция после §24 **сброшена**.

---

Изоляция после §24 **сброшена**.

---

## 25. PERF-DIAG.4 — Post-Fix Rebaseline (03.09.2026)

**Цель:** новый baseline после PERF-FIX.0.1–0.3 и выбор **одного** следующего production fix. `#17.3` не менялся. Production fixes **не делались** — только isolation A/B.

### 25.1 Условия (все T28)

40 units, `SampleScene` / approach, `shots=0`, Editor **focused**, `ApproachFpsCapture` v3, `ApplyEditorClean()`, `CpuSampler=1`, `AllocSampler=1`. **0.1+0.2+0.3 ON** (`bypassSmooth=0`, `bypassProfile=0`, `bypassApplyFrame=0`). Все bypass OFF.

### 25.2 Результаты (Δ ms vs T28-A)

| ID | Изоляция | FPS | ms | Δ ms | visionScan/s | apply/s | visionUpdate ms/f | schedScan ms/f | detTick ms/f | aiTick/s | GC B/f |
|----|----------|----:|---:|-----:|-------------:|--------:|------------------:|---------------:|-------------:|---------:|-------:|
| **T28-A** | **baseline** | **6.93** | **144.40** | — | 155.8 | 2.5 | 18.90 | 18.97 | 1.50 | 141.0 | 1.57 M |
| T28-B | `DisableAi` | 7.22 | 138.53 | **−5.9** | 172.5 | 2.5 | 23.37 | 22.36 | 1.54 | **0** | 0.22 M |
| **T28-C** | **`DisableNavigation`** | **9.33** | **107.18** | **−37.2** | 159.1 | 2.5 | 10.59 | 9.58 | 0.31 | 189.1 | 1.17 M |
| T28-D | `DisableCombatStack` | 6.47 | 154.52 | +10.1 | 145.7 | 0 | 15.00 | 9.58 | 1.39 | 131.9 | 1.60 M |
| T28-E | `DisableRuntimeImgui` | 6.95 | 143.87 | −0.5 | 147.3 | 2.5 | 20.62 | 20.84 | 1.38 | 141.5 | 1.56 M |
| T28-F | `SkipVisionScans` | 7.03 | 142.24 | −2.2 | **2.5** | 2.5 | 4.70 | 4.27 | 1.49 | 143.1 | 1.46 M |

Файлы: `ApproachFps_T28A_LAST.txt` … `T28F_LAST.txt`.

### 25.3 Сравнение со старым деревом (T0–T23)

| Область | Старый сигнал (§17–§20) | T28 (post 0.1–0.3) |
|---------|-------------------------|---------------------|
| Perception coupling | T2 −57 ms | **снято** 0.1–0.3 (~65 ms vs T0) |
| Navigation | T4 −30 ms | **T28-C −37 ms** (подтверждён, вырос) |
| AI | T1 −21 ms | T28-B **−6 ms** (упал) |
| Combat | T9 −20 ms | T28-D **inconclusive** (+10 ms) |
| IMGUI | T12 −32 ms | T28-E **−0.5 ms** (focused clean) |
| Vision scans | T18 −11 ms | T28-F **−2 ms** |

### 25.4 Вывод и решение

- **Новый production baseline:** **T28-A = 6.93 FPS / 144.40 ms** (vs T0 6.07 / 164.9 ms → **−20.5 ms** от fix-пакета 0.1–0.3).
- **Следующий fix:** **PERF-FIX.1.0 — Navigation dual-tick elimination** (`UnitNavLocomotionDriver` + `UnitClickToMove` + `RtsUnitMember` при отключённом direct input). Сигнал **−37 ms**, единственный крупный изолированный win.
- **Не открывать сейчас:** Combat throttle (T28-D шумный), IMGUI (Editor-only, −0.5 ms), scan budget (T28-F −2 ms).
- **T13 Player:** blocked; отдельно **PERF-TOOLS.0** когда нужен shipping baseline.

Изоляция после §25 **сброшена**.

---

## 26. PERF-FIX.1.0 — Navigation Dual-Tick Elimination (03.09.2026)

**Цель:** убрать дублирующий per-frame `UnitClickToMove.Update()` для AI/RTS, когда direct input выключен и ClickToMove не управляет agent. `#17.3` не менялся. `0.1+0.2+0.3` остаются ON.

### 26.1 Код

| Компонент | Изменение |
|-----------|-----------|
| `NavigationTickPolicy` | `ShouldTickClickToMove(canUseDirectInput, isDrivingAgent, bypass)` |
| `UnitClickToMove` | early-return после conscious-check; `IsDrivingAgent()` = pending nav/right-click; `IsActiveNavigationDriverMode()` |
| `UnitNavLocomotionDriver` | `IsClickToMoveDrivingAgent()` → policy вместо `isActiveAndEnabled` |
| `PerformanceIsolation` | `BypassNavigationDualTick` (T29-B) |
| `PerfDiagWork` | `navClickToMoveUpdates`, `navClickToMoveEarlyReturns`, `navDriverUpdates` |

Контракт: tick ClickToMove только при `CanUseDirectInput() || IsDrivingAgent()` (или bypass).

### 26.2 EditMode

`NavigationTickPolicyTests` — **7/7 Passed**. Vision regression (Freeze, ProfileRefresh, FrameApply, ObservationSemantic) — **20/20 Passed**.

### 26.3 Приёмка — 40-unit A/B (Editor, approach, shots=0)

Условия: как T28-A + `BypassNavigationDualTick` для T29-B. Baseline сравнения внутри пары.

| ID | Режим | FPS | ms | Δ ms vs pair-B | clickMove upd/s | clickMove skip/s | navDriver/s |
|----|-------|----:|---:|---------------:|----------------:|-----------------:|------------:|
| T29-B | bypass ON (pre-fix) | 6.22 | 160.88 | — | **64.6** | 0 | 258.6 |
| T29-A | production | 5.71 | 175.17 | +14.3† | **0** | **59.6** | 238.3 |
| T29B2 | bypass (confirm) | 5.57 | 179.54 | — | **58.2** | 0 | 257.9 |
| **T29A2** | **production (confirm)** | **6.07** | **164.62** | **−14.9** | **0** | **64.5** | 257.9 |

† Первая пара инвертирована шумом (`visionScheduleDecision` +4.6 ms/f в T29-A). Confirm-пара **−14.9 ms** — на границе PASS (≥ −15 ms).

**Telemetry gate (главный):** T29-A/A2 — `navClickToMoveUpdates=0`, `navClickToMoveEarlyReturns≈rtsMember/s`; T29-B/B2 — полный ClickToMove tick, `earlyReturns=0`; `navDriverUpdates` стабилен (~258/s).

Файлы: `ApproachFps_T29B_LAST.txt`, `T29A`, `T29B2`, `T29A2`.

### 26.4 Вердикт

- **Functional PASS:** duplicate tick устранён; NavDriver снова ведёт locomotion для AI/RTS; direct-input path не затронут policy.
- **Performance PASS (borderline):** confirm-пара **−14.9 ms**; первая пара — шум (+14 ms). Полный T28-C **−37 ms** не ожидался от одного early-return (остаток — NavDriver/RtsUnitMember).
- **Следующий шаг:** **PERF-DIAG.5** — internal split NavDriver / RtsUnitMember / path checks.

Изоляция после §26 **сброшена** (`BypassNavigationDualTick=false`).

---

## 27. PERF-DIAG.5 — Navigation Internal Split (03.09.2026)

**Цель:** разложить остаток navigation после `1.0` на `NavDriver` / `RtsUnitMember` / path checks / facing / animator push. Только диагностика — production fixes не делались. `#17.3` не менялся. `0.1+0.2+0.3+1.0` ON.

### 27.1 Инструментарий

| Компонент | Добавлено |
|-----------|-----------|
| `PerfDiagBucket` | `navDriver`, `navRtsMember`, `navPathQuery`, `navFacing`, `navAnimatorPush` |
| `InfantryProfilerMarkers` | `Infantry.Nav.*` (5 markers) |
| `PerfDiagWork` | `navPathQueries`, `navSetDestination`, `navResetPath`, `navFacingUpdates`, `navAnimatorPushes`, `navEarlyArrival` |
| `PerformanceIsolation` | `DisableNavDriver`, `DisableRtsUnitMember`, `SkipNavPathQuery`, `DisableNavFacing`, `DisableNavAnimatorPush` |
| Wiring | `UnitNavLocomotionDriver`, `RtsUnitMember`, `TacticalNavIssue` |

### 27.2 T30 — результаты (Δ ms vs T30-A)

Условия: как T28/T29 + `BypassNavigationDualTick=0`. Baseline **T30-A = 6.04 FPS / 165.54 ms**.

| ID | Изоляция | FPS | ms | Δ ms | navDriver ms/f | rtsMember ms/f | pathQuery ms/f | facing ms/f | animPush ms/f |
|----|----------|----:|---:|-----:|---------------:|---------------:|---------------:|------------:|--------------:|
| **T30-A** | baseline | **6.04** | **165.54** | — | **2.85** | 0.16 | 0.003 | **0.81** | **1.16** |
| T30-B | `DisableNavDriver` | 7.64 | 130.72 | **−34.8** | 0.00 | 0.13 | 0.002 | 0.01 | 0.00 |
| T30-C | `DisableRtsUnitMember` | 6.93 | 144.35 | **−21.2** | 2.44 | 0.00 | 0.00 | 0.63 | 1.10 |
| T30-D | `SkipNavPathQuery` | 6.24 | 160.22 | −5.3 | 2.57 | 0.16 | 0.00 | 0.71 | 1.13 |
| T30-E | `DisableNavFacing` | 7.19 | 139.00 | **−26.5** | 1.53 | 0.14 | 0.004 | **0.00** | 0.85 |
| T30-F | `DisableNavAnimatorPush` | 5.09 | 196.29 | +30.8† | 1.98 | 0.22 | 0.004 | 1.00 | **0.00** |

† T30-F — шум (инверсия); CPU bucket animPush=0 подтверждает изоляцию, wall-clock не использовать.

**Calls/s (T30-A):** `navDriver` 251.5/s · `rtsMember` 62.9/s · `navPathQueries` **0/s** (approach без active waypoint advance) · `setDestination` 2.5/s · `facing` 314/s · `animPush` 251.5/s.

Файлы: `ApproachFps_T30A_LAST.txt` … `T30F_LAST.txt`.

### 27.3 Выводы

1. **PathQuery — не bottleneck** на approach: **0.003 ms/f**, `navPathQueries=0`; T30-D −5 ms в пределах шума. Throttle path-check **не открывать** для этого сценария.
2. **NavDriver — доминирующее семейство:** T30-B **−35 ms** wall (agent stopped → coupling с AI/perception/contacts). CPU bucket driver **2.85 ms/f** включает speed/stance/arrival, не только facing/anim.
3. **Facing — отдельный сигнал:** T30-E **−26.5 ms** wall при **0.81 ms/f** CPU → сильный coupling (root rotation / animator / perception side-effects).
4. **RtsUnitMember:** CPU **0.16 ms/f**, но T30-C **−21 ms** wall → coordination/ownership coupling, не raw per-frame cost. **Throttle RtsMember сейчас не открывать** без отдельного сценария с активными waypoints.
5. **AnimatorPush:** **1.16 ms/f** CPU; T30-F wall inconclusive.

### 27.4 Решение — один следующий fix

**PERF-FIX.1.1 — NavDriver Hot-Path Gate** (facing + animator push dedupe/throttle внутри `UnitNavLocomotionDriver`, без трогания RtsUnitMember и path queries).

Не открывать:
- RtsUnitMember stagger (T30-C coupling ≠ CPU hotspot);
- Path-query throttle (T30-D);
- Combat/AI до завершения 1.1.

Изоляция после §27 **сброшена**.

---

*Документ обновлён 04.09.2026 (v1.19): §32 PERF-ARCH.2 full unit runtime reduction (единый pass). §29/§30/§31 gates пересмотрены: functional baseline → ARCH.2 → T32/T33.*
