# Run/Sprint: исправление петель анимаций и слоёв Animator

> Дата: 2026-12-17  
> Статус: реализовано 2026-12-18; финальный полный gate зелёный (`TestResults/gate/20261218-184443`); ревью `PASS` (первый проход `NEEDS_WORK` → замечания закрыты); отчёт `_Docs/reports/RunSprintLoopFix-Report.md`, ревью `_Docs/reviews/RunSprintLoopFix-review.md`, коммит `47ad3e38` (merge с `origin/main`) — `_Docs/SESSION_LOG.md`.  
> Основание: разбор HEAD `98522df4` (код `UnitWeaponAiming`, `UnitEquippedWeaponPose`, `AnimatorHandIk`, `UnitWeaponReadyHandsLayer`, `UnitHandIkModeResolver`, контроллер `Assets/Animations/UnitAnimController.controller`, клипы `Assets/Animations/Rifle/Stand/Run_F.anim` и `Assets/Animations/Rifle/Stand/SprintFwdLoop.anim`), история git клипов и диагностика `WorkingFiles/FacingBoneAudit/facing_bone_matrix_20261217_211432.tsv`.
>
> Решения владельца (A2 закрыты):
> - Run/Sprint: вариант (a) — оружие в руках, руки почти без размаха.
> - Левая рука в Run и Sprint: IK на цевье 1.0 в обоих режимах.
> - Пороги приёмки: принять предложенные (таблица в §5).
> - LOD-баги `Aim_Point_U90-D90` / `AimPitchTorso`: чинить в этом же плане.
> - Способ правки клипов: на усмотрение агента; Blender подключается только если понадобится пересъёмка поз (для этого плана не требуется).

---

## 1. Проблема (со слов владельца)

1. В Run/Sprint руки дёргаются «в цикле, словно какой-то слой мешает».
2. Корпус/спина слишком сильно наклоняются в стороны.
3. Владелец сам испортил анимации: «правая рука резко дёргается — надо сгладить, чтобы хорошо зацикливалась».

## 2. Что реально включено при Run/Sprint по слоям

| Слой | Маска | Вес в устоявшемся Run/Sprint | Кто управляет |
|---|---|---|---|
| 0 `Base Layer` | — | 1 | `Rifle_Standing.Run_F_Loop` → `Run_F.anim` (0.600 с, 19 ключей 30 fps) / `Sprint_F_Loop` → `SprintFwdLoop.anim` (0.6333 с, 20 ключей). Переходы графа 0.18 с; код `UnitAnimatorWeaponMode.cs:252` — CrossFade 0.22 с. IK pass вкл. |
| 1 `Aim_Point_U90-D90` | Body+Head+обе руки+пальцы+HandIK | 0 | `UnitWeaponAiming.cs:2295-2341` (цель 0 при Run/Sprint); дефекты LOD — §3.2 |
| 2 `Magazine_Loading_Hands` | руки+пальцы+HandIK | 0 | В контроллере `defaultWeight = 1`, скрипт ставит 0 в Awake; idle-стейт без motion с `WriteDefaultValues = 1` |
| 3–6 `Medkit_Hands`, `Drag_LeftHand`, `Carried_Pose`, `Vehicle_Passenger_Hands` | — | 0 | — |
| 7 `AimPitchTorso` | Body+Head | 0 | `UnitWeaponAiming.cs:2346-2358`; дефекты LOD — §3.2 |
| 8 `WeaponHold` | RightArm+RightFingers | 0 в `NotReady`/fast-lock | `UnitEquippedWeaponPose.cs:536-553` — плавный спуск 1→0 за 0.28 с при старте бега из готовой позы |
| IK (не слой) | — | левая рука 1.0 в Run / 0.9 в Sprint (дефект) | `AnimatorHandIk.cs:458`, `UnitHandIkModeResolver.cs:109`; LateUpdate two-bone snap кисти к цевью `AnimatorHandIk.cs:200,1304` |
| Процедурный позвоночник | — | 0 | `UnitSpineHorizontalAim` / `UnitSpineLean` блокируются в Run/Sprint, остаток затухает ~0.13 с |

Подтверждение: в `WorkingFiles/FacingBoneAudit/facing_bone_matrix_20261217_211432.tsv` строки `T4_*_Move_Run_ref0` и `T4_*_Move_Sprint_ref0` для всех поз дают `poseActual=NotReady`, `aimLayerWeight=0.000`, `torsoLayerWeight=0.000`, `aimTorsoWeight=0.000`, `spineActive=0`.  
Вывод: в устоявшемся цикле `WeaponHold` (новый слой с правой рукой) весит 0; видимая картинка = клип `Run_F`/`SprintFwdLoop` + левая рука на IK.

## 3. Причины

### 3.1. Клипы: незамкнутые рампы правой руки (главное «дёрганье»)

Коммит `db361faa` (1 дек, «checkpoint E0-E3 unit fixes and pose/aim WIP») превратил правую руку в `Run_F.anim` и `SprintFwdLoop.anim` в линейные рампы через весь цикл. В `96b63498` эти кривые были константами и петля закрывалась.

| Кривая | Run_F: старт → конец (скачок на стыке) | SprintFwdLoop: старт → конец (скачок) |
|---|---|---|
| Right Arm Down-Up | -0.317 → +0.008 (0.325) | -0.317 → +0.027 (0.344) |
| Right Arm Front-Back | 0.170 → 0.278 (0.108) | 0.170 → 0.029 (0.141) |
| Right Arm Twist In-Out | -0.192 → -0.170 | -0.192 → -0.078 (0.114) |
| Right Forearm Stretch | -0.431 → -0.531 (0.100) | -0.431 → -0.366 |
| Right Forearm Twist In-Out | 0.387 → 0.488 (0.101) | 0.268 → 0.355 |
| RightHandT / RightHandQ (IK-цели) | дрейф до 0.101 / 0.084 | дрейф до 0.129 / 0.112 |

Раз в цикл правая рука и кисть мгновенно прыгают в стартовую позу.  
В `Run_F` тем же коммитом кисть и пальцы правой руки приведены к позе `Walk_F_Loop` / `Rifle Idle` (совпадают 1:1 — сохранить). В `SprintFwdLoop` кисть и пальцы остались старые — привести к той же позе.

### 3.2. Runtime-дефекты слоёв и IK

1. **Веса `Aim_Point_U90-D90` и `AimPitchTorso` обновляются только после `hub.TryBeginAim()`** (`UnitWeaponAiming.cs:470`). На Normal/Far LOD это 8–12.5 Гц (шаг веса `dt/0.08` → сброс в один кадр), на VeryFar (>80–120 м) `AllowsAim = false` — обновления нет никогда. Юнит, начавший Run/Sprint из Aiming/HipFire, на VeryFar может нести Aim-слой (Body+Head+руки) и AimPitchTorso поверх бега.
2. `MarkAimPresentationDirty()` вызывается только при смене policy-позы (`UnitWeaponReadyHandsLayer.cs:1306`), а fast-lock меняет overlay-позу (`ResolveEffectivePose`, `UnitWeaponReadyHandsLayer.cs:1278`) — на троттлинге задержка затухания до 0.08–0.25 с.
3. **Sprint не считается `Running` для IK**: `Running = IsRunningNow()` (`AnimatorHandIk.cs:458`) — `IsRunMoveMode` не включает Sprint, поэтому в спринте IK уходит в `Hold` (левая 0.9) вместо `SoftHold` (`RunLeft = 1.0`).
4. `Magazine_Loading_Hands.defaultWeight = 1` в контроллере при пустом idle с `WriteDefaultValues = 1` — хрупкий дефолт (скрипт гасит в Awake).
5. При старте бега из готовой позы `WeaponHold` гаснет 0.28 с, а база кроссфейдится 0.18–0.22 с; `WeaponStandIdle` может отставать до 0.28 с (не цикл, но старт бега).

### 3.3. Клипы: торс, ключицы, голова

Пороги владельцем приняты; текущие значения хуже:

| Метрика | Run_F сейчас | SprintFwdLoop сейчас | Ориентир `Jog_Aim_F_Loop` |
|---|---|---|---|
| Боковой наклон корпуса (сумма Spine+Chest+UpperChest Left-Right) | -0.503..-0.029 (всегда в одну сторону) | Spine: -0.189..+0.196; Chest/UpperChest = 0 | сумма -0.25..+0.26 |
| Скручивание (сумма Twist) | -0.810..+0.674 | -0.048..+0.118 | 0.18..0.47 |
| Ключицы Front-Back | L 0.10..0.91, R -0.97..-0.18; шаг 0.24–0.25/кадр, изломы 4.0–4.6/с, разрыв стыка Left 6.4/с | L -0.58..0.26, R -0.85..-0.04; шаг 0.36–0.38/кадр, изломы 9.8–10.8/с, разрыв стыка 6.4–7.4/с | шаг 0.19–0.21, плавно |
| Голова Turn | -0.375..-0.149 | -0.527..+0.172 (Neck -0.093..+0.193) | -0.09..-0.01 |
| Руки | обе заморожены (кроме рампы) | левая машет (Arm FB 0.05..0.86, Down-Up -1.0..-0.46), правая заморожена | — |
| Прочее | — | `RootT.x` уезжает -0.001 → -0.646 м за цикл (петля не замкнута; root motion в игре выкл.) | `RootT.x` ≈ 0.02 const |

`db361faa` также поменял часть кривых пальцев/кистей в `Run_F` (приведены к `Walk_F_Loop` — сохраняем) и `LeftHand In-Out` / `Left Forearm Stretch` в Sprint (небольшой незамкнутый дрейф 0.042/0.025 — устраняется вместе с переводом левой руки в позу переноски).

## 4. Цели и границы

**Цель:** Run и Sprint выглядят цельно: оружие в руках, руки почти без размаха, правая рука не дёргается на стыке петли, торс без сильных боковых наклонов/перекрута; слои Aim/AimPitchTorso гарантированно 0 в Run/Sprint на всех LOD; левая рука IK 1.0 в обоих режимах; существующие скорости и контракты не меняются.

**Non-goals (не трогать):**
- `Walk_F_Loop`, `Rifle Idle`, `Jog_Aim_F_Loop`, `Walk_Aim_F_Loop` и остальные клипы.
- Длительности и `RootT.z` (2.811 м / 3.725 м → 4.69 / 5.88 м/с) — калибровка скоростей сохраняется.
- Fast-move-контракт (NotReady, snapshot, restore, player interrupt), стамина, скорости/баланс.
- Состояния и клипы `WeaponHold`, логика наведения/стрельбы (кроме поддержания весов и dirty).
- Остальные слои (Medkit, Drag, Carried, VehiclePassenger) и их контроллеры.
- Blender/пересъёмка клипов — не требуется.

## 5. Пороговые значения приёмки (согласованы владельцем)

1. Петля: для всех кривых, кроме `RootT.z`, `|value(0) − value(T)| ≤ 1e-4`; после правки также `RootT.x` (`|x(0)−x(T)| ≤ 1e-3`, боковая качка `|x| ≤ 0.05`).
2. C1: излом наклона на каждом ключе `|outSlope − inSlope| ≤ 2.0/с`; на стыке петли `|outSlope(T) − inSlope(0)| ≤ 2.0/с` (цель после пересчёта — 0).
3. Торс: `|Spine+Chest+UpperChest Left-Right| ≤ 0.25` на всех кадрах, среднее ≈ 0 (симметрично); `|Spine+Chest+UpperChest Twist| ≤ 0.5`; `Spine Left-Right` в Sprint `|≤ 0.10|`.
4. Ключицы: диапазон Front-Back/Down-Up ≤ 0.5 (фактически уйдём к позе Walk/Idle — ~0–0.16).
5. Голова/шея: диапазон `Head Turn` ≤ 0.15, `Neck Turn` ≤ 0.15.
6. Руки: правая рука/предплечье/кисть/пальцы — константы позы переноски `Walk_F_Loop` / `Rifle Idle` (диапазон ≈ 0); левая рука/предплечье/кисть в Run и Sprint — та же поза переноски (диапазон ≈ 0), IK 1.0 держит кисть на цевье; `RightHandT/Q` — константы Walk/Idle; `LeftHandT/Q` замкнуты.
7. Runtime: в устоявшемся Run/Sprint на всех LOD (Near/Normal/Far/VeryFar): веса `WeaponHold`, `Aim_Point_U90-D90`, `AimPitchTorso` ≤ 0.001; base layer в `Run_F_Loop` / `Sprint_F_Loop` без переходов; `AnimatorHandIk`: левая рука вес 1.0, режим `SoftHold` в обоих режимах.
8. Стык петли в позе: `SampleAnimation` на префабе `Unit.prefab` — для `Hand_R`, `Hand_L`, `Head`, `Spine_03` позиции и повороты измеряются относительно `Hips` (в префабе нет `WeaponRoot` — трансформ оружия создаётся в рантайме; `RootT.z` — root motion и в игре не применяется), для `Hips` — поворот относительно корня инстанса; шаг на стыке (T−dt → 0) ≤ 1.5 × максимального внутрициклового шага за цикл.

## 6. Пакеты работ

### Пакет 1 — Диагностика и красные тесты

- EditMode-тест `RunSprintClipAuditTests` (новый, `Assets/_Tests/EditMode/`):
  - загрузка `Run_F.anim` и `SprintFwdLoop.anim`; проверки §5 п.1–6 по кривым (`m_FloatCurves`/`EditorCurveBinding` или `SampleAnimation` на 60 шагах/цикл);
  - `SampleAnimation`-тест стыка петли по §5 п.8 (инстанс `Unit.prefab`, без запуска сцены).
- PlayMode-тест `RunSprintLayerProbePlayModeTests` (новый, `Assets/_Tests/PlayMode/`):
  - `TestArena`, armed unit; Run и Sprint из `NotReady` и из `HipFire`; `hub.SetLodOverride` Near/Normal/Far/VeryFar; 3 теста (Near; Normal+Far; VeryFar);
  - проверять веса всех 9 слоёв и base weight, состояние base layer, `AnimatorHandIk.CurrentMode/LeftIkIntent/RightIkIntent`, веса IK (допуск 0.001);
  - кейсы: VeryFar-залипание Aim-слоя, Sprint IK mode/weight (вкл. Normal/Far) — красные до фиксов; дёрганье `Hand_R` на стыке — EditMode `SampleAnimation`.
- Зафиксировать красные прогоны (артефакты) в отчёте.

**AC-1.1:** оба теста компилируются и падают на HEAD по заявленным причинам (артефакты красного прогона).

### Пакет 2 — Runtime: слои и IK

- `Assets/_Scripts/Inventory/UnitWeaponAiming.cs`:
  - затухание весов `m_SmoothedLayerWeight` и `m_AimTorsoLayerWeight` к 0 каждый кадр при `fast-lock`/Run/Sprint/`NotReady` **до** гейта `hub.TryBeginAim()` (расширить `FadeStationaryAimOverlay` или отдельный дешёвый тик без запросов цели: условия по `m_ReadyHands.IsFastMoveReadyLocked`, `IsRunOrSprintMoveNow()`, `ResolveAimPointPose() == NotReady`); на VeryFar вес не залипает;
  - сохранить текущее поведение HighReady/LowReady в движении, reload/throw/rocket (вес 1), pose-blend.
- `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`: помечать `PresentationDirtyKind.Aim | Weapon` при смене effective-позы из-за fast-lock (`BeginFastMoveReadySuppression`, `EndFastMoveReadySuppression`, `PlayerInterruptFastMove`) и при overlay-смене в `RefreshEffectivePose`.
- `Assets/_Scripts/Inventory/WeaponPose/UnitHandIkModeResolver.cs` / `Assets/_Scripts/Inventory/AnimatorHandIk.cs`: `Running = IsRunningNow() || IsSprintingNow()`; проверить, что Sprint даёт `SoftHold`, `LeftWeightTarget = RunLeft = 1.0`; `m_LeftHandIkWeightWhileRunning = 1` в `Unit.prefab` / `SampleScene` / `TestArena` уже стоит.
- `Assets/Animations/UnitAnimController.controller`: `Magazine_Loading_Hands` `m_DefaultWeight: 1 → 0`.
- (Опционально, если не ломает тесты) выровнять спуск `WeaponHold` при входе в `NotReady` с кроссфейдом базы (0.18–0.22 с вместо 0.28 с) и обновление `WeaponStandIdle` при старте fast-lock — с PlayMode-проверкой.

**AC-2.1:** `RunSprintLayerProbePlayModeTests` зелёный, включая VeryFar и Sprint IK; существующие `FastMoveReadyPlayModeTests`, `FacingContinuityTests`, `FacingBoneMatrixDiagnosticsTests`, `WeaponHoldSuppressionTests`, `SquadCombatTests` зелёные.
**AC-2.2:** No-regression перф-полосы hot (см. §7), отчёт.

### Пакет 3 — Клипы `Run_F.anim` и `SprintFwdLoop.anim`

- Editor-скрипт `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs` (меню + batch-метод, идемпотентный):
  - работает через `SerializedObject` AnimationClip, синхронно правит `m_FloatCurves` и `m_EditorCurves`; метаданные, GUID, длительности, `RootT.z`, `RootQ` не меняет;
  - **поза рук (константы `Walk_F_Loop` / `Rifle Idle`)**: Right Arm Front-Back 0.270, Down-Up 0.030, Twist -0.210, Forearm Stretch -0.380, Twist 0.570, Hand Down-Up -0.270, In-Out 0.200 + пальцы Walk (в Run уже совпадают; в Sprint скопировать); Left Arm Front-Back 0.320, Down-Up 0.140, Twist -0.190, Forearm Stretch -0.080, Twist 1.430, Hand Down-Up 0.160, In-Out -0.420; пальцы левой руки Walk; `RightHandT/Q` — константы Walk/Idle; `LeftHandT/Q` замкнуть;
  - **ключицы**: Right Shoulder Front-Back -1.180, Down-Up -0.770 (константы Idle/Walk); Left Shoulder — кривая Walk (0.16..0.32 FB, -0.64..-0.33 DU), пересэмплированная/замкнутая, либо её константа-среднее;
  - **торс**: Run_F — центрировать и масштабировать Spine/Chest/UpperChest Left-Right (сумма в ±0.22, среднее 0), Twist — до суммы ≤ 0.45; Sprint — Spine Left-Right до ±0.10, Chest/UpperChest оставить 0; наклон вперёд (Front-Back) не трогать;
  - **голова/шея**: центрировать и масштабировать Head/Neck Turn до диапазона ≤ 0.15;
  - **root**: `RootT.x` — убрать дрейф (Run_F 0.059, Sprint 0.646) в малую замкнутую качку |x| ≤ 0.05 или 0; `RootT.y` закрыть по петле; `RootT.z` не трогать;
  - **сглаживание**: все циклические кривые пересчитать на периодические C1-наклоны (центральные разности с ограничением, ключи 30 fps сохраняются): изломы на ключах и на стыке петли → 0.
- Применить скрипт к клипам; приложить таблицу «до/после» (амплитуды, шаги, изломы, стык) в отчёт.
- Прогнать `RunSprintClipAuditTests` (зелёный), PlayMode-пробу, ручную приёмку в SampleScene: Run/Sprint из Idle, Walk и Ready; камера близко/средне/далеко; петля без рывка правой руки, торс без сильных наклонов, оружие в руках, левая рука на цевье.
- Если поза переноски Walk на торсе Run визуально ложится плохо — подстроить только константы позы руки (быстрый превью), зафиксировать в отчёте.

**AC-3.1:** `RunSprintClipAuditTests` зелёный по §5 п.1–6, 8.
**AC-3.2:** `RunSprintLayerProbePlayModeTests` зелёный; веса слоёв и IK как в §5 п.7.
**AC-3.3:** ручная приёмка Run/Sprint выполнена и отражена в отчёте.

### Пакет 4 — Документы, gate, ревью, коммит

- Отчёт (новый файл в `_Docs/reports/`): таблица AC → доказательство, diff тестов (добавлено/изменено/удалено), до/после по кривым, перф-полоса, «не проверено».
- Обновить `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`; при решениях — `_Docs/DECISIONS.md` (записать решения по позе рук и способу правки кривых), при ловушках — `_Docs/TROUBLESHOOTING.md`.
- `Tools/gate.ps1` — полный прогон (EditMode → XML → PlayMode последовательно), разобрать XML/`summary.json`, skipped/failed.
- Независимое ревью `reviewer` → `_Docs/reviews/<пакет>-review.md`; замечания закрыть.
- Коммит/push пакета (без посторонних файлов рабочего дерева).

**AC-4.1:** полный gate зелёный (или падения равны задокументированному baseline), `summary.json` приложен, ревью `PASS`.

## 7. Модель обновления и перф-полоса

- Клипы и Editor-скрипт: `cold` — замеры не требуются, доказательство = EditMode-аудит + `SampleAnimation` + ручная приёмка.
- Runtime-правки (`UnitWeaponAiming`, `UnitWeaponReadyHandsLayer`, `AnimatorHandIk`): полоса `hot` — правки в существующих `Update`/обработчиках событий, новых `Update`/`LateUpdate`/корутин нет; тик затухания весов O(1), без аллокаций, LINQ, строк и `GetComponent`; в покое записи весов не растут (0 записей при уже нулевых весах).
- Перф-бриф (hot): метрика — `PerfDiagCpu` bucket `WeaponAim` (и `HandIk`) + GC alloc в устоявшемся Run/Sprint; сценарий — `TestArena`, armed unit, 10 с Run и 10 с Sprint; baseline на HEAD тем же методом; запрещённые обходы — не кэшировать без инвалидации, не пропускать обновление весов, не менять пороги/данные бенчмарка; критерий готово — нет роста сверх шума и 0 B managed alloc в steady state.

## 8. Риски и стоп-условия

- Поза переноски Walk для левой руки при IK 1.0 может изменить достижимость цевья — проверять в PlayMode/вручную; fallback: оставить левую руку в константах текущего Run_F (0.33 / -0.28 / -0.03).
- `RootT.x`/`RootQ` при `applyRootMotion = false`: убедиться в пробе, что мирская позиция/поворот root не зависят от этих кривых в игре; менять `RootT.x` только как loop-hygiene, `RootT.z`/длительности не трогать.
- `SerializedObject` над `m_FloatCurves`/`m_EditorCurves`: если Unity пересчитывает кривые/TangentMode при импорте, проверить фактические наклоны после сохранения (EditMode-тест читает уже ассет); при необходимости — `AnimationUtility` API.
- Стоп: если `RunSprintClipAuditTests` не удаётся сделать зелёным без изменения порогов или если runtime-фикс ломает существующие тесты поз/наведения — остановиться, зафиксировать в `_Docs/OPEN_ITEMS.md` (`Q-`/`D-`) и вернуться к владельцу.

## 9. Чек-лист готовности (DoD)

- [x] Красные прогоны пакета 1 зафиксированы (финальные версии тестов, HEAD-код/клипы): `TestResults/gate/red-run-sprint-audit-final/out.xml` (5/5 Failed), `TestResults/gate/red-run-sprint-probe-final/out.xml` (3/3 Failed).
- [x] Runtime-фиксы слоёв/IK/Magazine defaultWeight внесены, тесты зелёные: `TestResults/gate/p2-run-sprint-probe/out.xml` 2/2 (ранняя версия пробы), `p3-run-sprint-probe2/out.xml` 3/3.
- [x] Клипы переработаны Editor-скриптом `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs`, аудит и `SampleAnimation` зелёные: `TestResults/gate/p3-run-sprint-audit3/out.xml` 5/5.
- [ ] Ручная приёмка Run/Sprint в SampleScene (близко/далеко; из Idle/Walk/Ready) — human-only, за владельцем.
- [x] Полный `Tools/gate.ps1` зелёный: `TestResults/gate/20261218-184443/summary.json` (EditMode 836/836, PlayMode 335/335, skipped 0, `testsDecreased=false`, `success=true`).
- [x] Отчёт, `CURRENT_STATE`, `DECISIONS`, `TROUBLESHOOTING`; ревью `reviewer` PASS (`_Docs/reviews/RunSprintLoopFix-review.md`); `SESSION_LOG` — в merge-коммите `47ad3e38` + `origin/main`.
- [x] Коммит `47ad3e38` и merge/push с `origin/main` без посторонних файлов.

## 10. Результат реализации

- Runtime: `UnitWeaponAiming.FadeStationaryAimOverlay` + `ShouldForceAimLayerOff` (вес Aim/AimTorso гаснет на всех LOD, включая VeryFar, до гейта `TryBeginAim`), `MarkAimPresentationDirty` на Begin/End fast-move, Sprint в `AnimatorHandIk` идёт как `SoftHold` с левой IK 1.0, `Magazine_Loading_Hands.defaultWeight=0`.
- Клипы: `Run_F.anim`, `SprintFwdLoop.anim` переработаны `RunSprintLoopClipRework` (константная поза переноски `Walk_F_Loop`, торс/голова в порогах §5, замкнутые периодические C1-кривые, `RootT.x=0`, `RootT.z`/длительности/события сохранены).
- Тесты: `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs` (5), `Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs` (3); всего 8 новых тестов. Доказательства и метрики «до/после» — `_Docs/reports/RunSprintLoopFix-Report.md`.
