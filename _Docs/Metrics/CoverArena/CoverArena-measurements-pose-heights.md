# CoverArena — замеры поз для высот укрытий (этап 1)

**Дата:** 2026-12-21
**Среда:** Unity 6000.5.7f1, Editor batchmode PlayMode (`-force-d3d11`), сцена `Assets/Scenes/Tests/TestArena.unity` (`ArmedUnitTemplate`).
**Метод:** `CoverPoseMeasurementPlayModeTests.Measure_StandCrouch_AimingHipFireOverhead_MatchesCoverSpec` (Long, targeted `TestResults/gate/20261221-141840`, 1/1 passed; перепроверка в `20261221-170950`, 1/1). Изолированный юнит `Unit.prefab`, оружие `Item_Weapon_M4_ModA_1`, корень в (0,0,0), игровые драйверы позы/движения отключены; базовый слой `Base Layer.Rifle_Standing.Stand_Aim_Idle` / `Base Layer.Rifle_Crouch.RifleCrouch_Idle_Ready`, слой `WeaponHold` (weight 1) — `Aiming`/`HipFire`/`Overhead`/`Crouch_*`; `Animator.Update(0.05)` × 10 до замера, 6 сэмплов с шагом 0.25 с. Значения — локальная высота Y относительно корня (ground y=0), метры.

## Измеренные высоты (min/mean/max по сэмплам)

| Поза | Ствол (muzzle) | Прицел (sight) | Верх тела/рук (hit zones) | Hand_R |
|---|---|---|---|---|
| Стоя Aiming (`Stand_Aim_Idle` + `Aiming`) | 1.393 / 1.393 / 1.394 | 1.434–1.435 | 1.699 | 1.243 |
| Стоя HipFire (`Stand_Aim_Idle` + `HipFire`) | 1.238 / 1.239 / 1.239 | 1.291–1.292 | 1.699 | 1.103 |
| Стоя Overhead (`Stand_Aim_Idle` + `Overhead`) | 1.851 / 1.852 / 1.852 | 1.895 | 1.999–2.000 | 1.819 |
| Присед Aiming (`RifleCrouch_Idle_Ready` + `Crouch_Aiming`) | 0.833 / 0.835 / 0.837 | 0.870–0.872 | 1.102 | 0.676–0.677 |
| Присед HipFire (`RifleCrouch_Idle_Ready` + `Crouch_HipFire`) | 0.645 / 0.647 / 0.649 | 0.696–0.697 | 1.101–1.103 | 0.509–0.510 |
| Присед Overhead (`RifleCrouch_Idle_Ready` + `Crouch_Overhead`) | 0.846 / 0.848 / 0.849 | 1.142–1.144 | 1.302–1.303 | 1.165–1.166 |

`UnitObservationSource` во всех позах возвращает eye height 1.600 м (не зависит от стойки).

## Производные границы (ArenaCoverSpec)

- Зазор над стволом `FireClearance = 0.08 м`, запас скрытия `HideMargin = 0.02 м`.
- `CrouchFireCoverMaxHeight = 0.835 − 0.08 = 0.755 м` — физический запас ствола присед-прицеливания; **игровая полоса низкого укрытия — `LowCoverMaxHeight = LowFenceHeight = 0.80 м`** (решение владельца 2026-12-27: низкое укрытие 0.80, `Peek=CrouchOver`, анимация может выпирать; фактический ствол `Crouch_Aiming` имеет локальный вынос `z=1.066 м` и при `Standoff 0.45` находится на 0.616 м за плоскостью укрытия, поэтому выстрел проходит).
- `StandingAimFireCoverMaxHeight = 1.393 − 0.08 = 1.313 м`; `StandingHipFireCoverMaxHeight = 1.159 м`.
- `StandingHideMinHeight = 1.699 + 0.02 = 1.719 м` — полностью скрывает стоящего.
- `StandingOverheadFireMaxHeight = 1.851 − 0.08 = 1.771 м` — стоя стреляет над головой.
- `CrouchOverheadFireMaxHeight = 0.848 − 0.08 = 0.768 м` — присед+overhead не выше обычного присед-огня (клип поднимает руки/верх до 1.302 м, но ствол остаётся на 0.848 м).
- `CrouchHideMinHeight = 1.102 + 0.02 = 1.122 м`.
- `TallWallMinHeight = 1.771 + 0.20 = 1.971 м` — выше предела overhead-огня стоя (только углы/окна/двери).
- Запретная зона прочих сплошных укрытий: `(0.80; 1.719)` — выше низкого укрытия и ниже полного скрытия стоящего (`IsStandaloneSolidForbiddenBand`); низкое 0.80 разрешено как отдельный тип.

## Прототипы укрытий

| Тип | Высота | Ширина / длина | Толщина | Правило |
|---|---|---|---|---|
| LowFence | 0.80 | 3.0 | 0.25 | Peek — CrouchOver/Crouch Aiming (ствол 0.835, вынос 1.066; выпирание допустимо); Hide — Crouch_Hide (верх 0.926 выступает над 0.80 — принято 2026-12-27); не скрывает стоя |
| StandingFence | 1.75 | 3.0 | 0.25 | полностью скрывает стоя (≥1.719), стоя стреляет Overhead (≤1.771); присед поверх не стреляет |
| TallWall (Wall_Door / Wall_Window / Corner) | 2.50 | модуль 6.0 (2.4 + 1.2 + 2.4); угол 3.0×3.0 | 0.40 | выше Overhead-предела; только проёмы/окна/углы |
| Door | 2.10 | 1.20 | 0.40 | > верх стоя 1.699 + 0.2 |
| Window | проём 0.75…1.95 | 1.20 | рама 0.40, панель 0.06 (`TacticalTransparent`) | подоконник ≤ CrouchFireCoverMaxHeight (0.755); верх > верх стоя + 0.2 |

Проверки: EditMode `ArenaCoverSpecTests` (11 тестов) + PlayMode `CoverPoseMeasurementPlayModeTests` (сверка с замером, допуск 0.03 м).

## Этап 2 (2026-12-24): замер низкого Hide-клипа `Crouch_Hide`

**Метод:** `CoverPoseMeasurementPlayModeTests.Measure_CrouchHide_LowHidePose_MatchesCoverSpec` (Long; слой `CoverHide`/состояние `Crouch_Hide`, weight 1, базовый слой weight 1 (как в демо), `WeaponReady=false`, `Stance=1`; 10×`Animator.Update(0.05)` + 6 сэмплов × 0.25 с; артефакт `TestResults/gate/20261224-222405` — 19/19 passed).

| Поза | Ствол (muzzle, mean) | Прицел (sight) | Верх тела (hit zones, max) | Голова (hit zone) | Hand_R |
|---|---|---|---|---|---|
| `Crouch_Hide` (низкое скрытие) | 0.204 м (min 0.195 / max 0.212) | 0.518–0.527 (0.523) | 0.926 м (Spine_02) | 0.827 м | 0.447–0.452 |

**Вывод:** клип заметно опускает оружие/торс (ствол 0.204 м, прицел 0.523 м, верх 0.926 м против приседа 1.102 м), но **верх тела 0.926 м выше низкого укрытия 0.75 м** — критерий контракта «в Hide верх тела ниже укрытия» для 0.75 не выполнен. Решение владельца 2026-12-24: низкие слоты 0.75 показывать с текущим клипом; Hide-валидность по высоте `CrouchHideCoverMinHeight = 0.926 + 0.02 = 0.946 м` — для остальных укрытий; `D-18` открыт (этап 3: новый/исправленный клип с верхом < 0.73 м или пересмотр высоты низкого укрытия/контракта).

**Обновление 2026-12-27 (решение владельца, `ADR-0020`):** `Crouch_Hide.anim` не менялся (замер повторён в `20261227-183728` и `20261227-184600`: ствол 0.204, прицел 0.523, верх 0.926, голова 0.827; `Crouch_Aiming`: ствол 0.835, прицел 0.870, верх 1.102, `muzzleLocal z=1.066`; в `CoverPoseMeasurementPlayModeTests` добавлен ассерт выноса `z=1.066`). Низкое укрытие поднято до **0.80 м** (`LowFenceHeight = LowCoverMaxHeight = 0.80`), `WindowSillHeight` отвязан и остаётся **0.75 м**. Низкое: `Peek = CrouchOver/Crouch` (`Crouch_Aiming`), `Hide = Crouch_Hide`; **анимации используются даже если выпирают** — верх `Crouch_Hide` выступает над 0.80 на 0.126 м, ствол `Crouch_Aiming` (0.835) ниже верха 0.80, но за счёт выноса 1.066 м при `Standoff 0.45` он на 0.616 м за плоскостью укрытия, поэтому выстрел и попадание в мишень работают. `AlternatePeek`/`HasAlternatePeek` удалены; `D-18` закрыт решением. `CrouchHideCoverMinHeight=0.946` остаётся порогом полного скрытия для прочих укрытий; для низких ≤0.80 `TryResolveHidePose` использует `Crouch_Hide` по `IsLowCover`. Запретная полоса прочих сплошных укрытий — `(0.80; 1.719)`.

**Константы (`ArenaCoverSpec`):** `CrouchAimingMuzzleForwardOffset=1.066`; `CrouchHideMuzzleHeight=0.204`, `CrouchHideSightHeight=0.523`, `CrouchHideTopHeight=0.926`, `CrouchHideCoverMinHeight=0.946`; `CrouchHideMinHeight=1.122` (обычный присед); `LowFenceHeight=LowCoverMaxHeight=0.80`; `WindowSillHeight=0.75`.

## Обновление 2026-12-27: `Crouch_Hide` + `HighReady` руки (Hide во всех укрытиях)

**Метод:** `CoverPoseMeasurementPlayModeTests.RunCrouchHideMeasurement` (`TestResults/gate/20261227-191917` и в составе `20261227-195835`, 2/2 passed). В `DisableGameplayDrivers` добавлено отключение `AnimatorHandIk` (ранее левая рука могла тянуться IK к оружию); мерились обе кисти (`Hand_L`/`Hand_R`).

| Поза | `Hand_R` (min/max/mean, м) | `Hand_L` (min/max/mean, м) | Примечание |
|---|---|---|---|
| `Crouch_Hide` (чистый клип) | 0.447 / 0.452 / 0.450 | 0.305 / 0.311 / 0.308 | ствол 0.204, прицел 0.523, верх 0.926, голова 0.827 (без изменений) |
| `Crouch_Hide` тело + `CoverHideArms` (`Crouch_HighReady`) | 0.359 / 0.360 / 0.360 | 0.305 / 0.311 / 0.308 | композит живого Hide: тело `Crouch_Hide`, руки `HighReady` |

**Применение (2026-12-27, `ADR-0021`):** новый слой `CoverHideArms` (индекс 9, маска `LeftArm+RightArm+LeftFingers+RightFingers`, состояния `Crouch_HighReady`/`HighReady`, clips `Crouch_WeaponHold_HighReady.anim`/`WeaponHold_HighReady.anim`), `WeaponHold` остаётся 10-м (всего 11 слоёв). В Hide: `UnitEquippedWeaponPose.IsCoverHidden=true` → `AnimatorHandIk` `Hold`/`LeftIntent=WeaponHold` (левая кисть IK-хватом у `GripLeftHandTarget`, вес 0.9; правый IK 0/`FullAnimation`, правая рука/оружие из `CoverHideArms`), `UnitSpineHorizontalAim` причина `coverHide` (reset measured aim/yaw/pitch), `UnitWeaponAiming` без aim-параметров/offscreen/wrist; `CoverHideArms` weight 1; `CoverHide` weight 1 только для низких (`Crouch_Hide` тело). Константы рук: `CrouchHideLeftHandHeight=0.308`, `CrouchHideRightHandHeight=0.450`, `CrouchHideHighReadyLeftHandHeight=0.308`, `CrouchHideHighReadyRightHandHeight=0.360`. Ключевой баг до правки: `AnimatorHandIk` в `LateUpdate`/`OnAnimatorIK` перетягивал левую руку на `GripLeftHandTarget`, а `UnitSpineHorizontalAim`/`UnitWeaponAiming` продолжали aim поверх клипа; `Crouch_Hide.anim` сам полноскелетный (включая обе руки/пальцы) и работал корректно.

## Этап M (2026-12-28): новая анимация `Crouch_WeaponHold_Overhead` (кандидат для укрытия 1.25)

**Метод:** временный PlayMode-харнесс (в коммит не входит, после замеров удалён), `TestResults/gate/20261228-221755` (1/1 passed). Клип проигран через `AnimatorOverrideController` в слое `CoverHide` (индекс 8, состояние `Crouch_Hide`, вес 1.00) поверх базы вес 1.00 (`Stance=1`), `WeaponHold`/`CoverHideArms` 0, игровые драйверы и IK отключены; `ArmedUnitTemplate`, `Item_Weapon_M4_ModA_1`, корень `(0,0,0)`; 10×`Animator.Update(0.05)` + 41 замер × `0.05 с` = полный цикл 2.0 с. Подробности — `_Docs/reports/CoverStandingHide-StageM-Report.md`.

**Импорт:** `Crouch_WeaponHold_Overhead`, 2.0 с, 30 fps, `humanMotion=True`, loop, событий 0, `hasGenericRootTransform=False`/`hasMotionFloatCurves=False`/`hasMotionCurves=False`, `hasRootCurves=True` (humanoid `RootQ`/`RootT`); 130 float-биндингов (`Animator`-мышцы), 130 уникальных, **дублей 0** (в YAML `m_FloatCurves` 130 + `m_EditorCurves` 130 — стандартная редакторская копия, как у `Crouch_Hide.anim`), 3190 ключей; ошибок/warnings импорта нет.

| Метрика | min / mean / max, м |
|---|---|
| Ствол (`muzzleY`) | 1.281 / 1.284 / 1.286 |
| Запас ствола над 1.25 (`muzzleY − 1.25`) | **0.031 / 0.034 / 0.036** |
| Прицел (`sightY`) | 1.330–1.332 |
| Верх тела (hit zones, max) | 1.372–1.373 (RightArm 1.373, LeftArm 1.372; Head 1.126, Chest 1.082, Neck 1.026, Abdomen 0.939) |
| Выступание над 1.25 (верх) | 0.123 |
| `Hand_R` / `Hand_L` | 1.230–1.232 / 1.211–1.214 |
| `muzzleLocal` (x; y; z) | −0.018; 1.281–1.286; 0.949–0.952 (mean 0.951) |
| `eyeY` (фикс. `UnitObservationSource`) | 1.600 |

**Шлюз:** ориентир плана — ствол выше `1.25 + 0.08 = 1.33 м`; факт `1.284 м` (min `1.281`) → **не проходит**, дефицит `0.046–0.049 м` (`clearanceOverGate(min) = −0.049`). Над укрытием выступают только руки/оружие (+0.123 м), голова ниже верха; поза стабильна по циклу (±0.003 м). Ориентиры: `Crouch_Aiming` 0.835, `Crouch_Overhead` 0.847. Реализация A–E не начата — ждёт решения владельца: принять запас ~0.034 м или скорректировать клип/подход (ствол ≥1.33, ~+0.05 м) и повторить замер.

**Обновление 2026-12-29 (`ADR-0027`):** владелец 2026-12-28: «делай пока так, несмотря на запас ~0.034 м; я позже проверю и приму решение» — реализация A–E выполнена, решение по зазору — `D-24`. Клип подключён состоянием `Overhead` полного слоя `CoverHide` (индекс 8, вес 0 по умолчанию); `Crouch_Hide` выведен из активного пути. Постоянный замер — `CoverPoseMeasurementPlayModeTests.Measure_OverheadHide_OverheadPose_MatchesCoverSpec` (`TestResults/gate/20261228-235627`, 2/2 passed; `stateCheck pose=Overhead ok=True weight=1,00`): `muzzleY 1,281/1,284/1,286`, `clearanceOver125 0,031/0,036`, `muzzleLocalX −0,018`, `muzzleLocalZ 0,949/0,951/0,952`, `sightY 1,330–1,332`, `headTop 1,372–1,373`, `Hand_R 1,230–1,232`, `Hand_L 1,211–1,214` — совпадает с этапом M; константы `ArenaCoverSpec.StandingHideOverhead*` (1.284/1.331/1.373/1.213/1.231/0.951), порог гейта `StandingHideOverheadFireClearanceMeters=0.02`; Blind-режим в витрине проверен `CoverShowcasePlayModeTests` (`20261228-234505` 30/30, `20261229-010002` 8/8).

**Обновление 2026-12-29 (2, `AimLeft` и `BlindLeft`, `ADR-0027` дополнение 9):**
- **`WeaponHold_L_Aim.anim`** (`AimLeft`, root 0/facing +Z, оружие в `Hand_R`): ствол `(-0.078,1.425,1.090)`, yaw −2.0°/pitch −0.8°; sight `(-0.057,1.476,0.533)`; `Hand_R (-0.015,1.285,0.348)`, `Hand_L (-0.127,1.330,0.695)`; голова `(-0.005,1.514,0.127)`, грудь `(0.010,1.146,-0.029)`, таз `(-0.004,0.869,-0.083)`; 2.0 с, 30 fps, loop, 130 humanoid bindings, 0 событий; стабильность по циклу ±0.005 м.
- **`BlindLeft`** (зеркальный `WeaponHold_R(L)` + оружие в `Hand_L`, `localRotation` Euler `296.75/177.18/4.82`, root 0): ствол локально `(-0.351,1.331,0.870)` (yaw +1.1°/pitch −2.1°), sight `(-0.344,1.390,0.313)`; `Hand_R` (support IK) and `Hand_L` mirror right-arm roots: `Hand_L (-0.385,1.204,0.124)`, `Hand_R (-0.229,1.247,0.562)`; голова `(-0.045,1.515,0.118)`; повтор цикла ±0.003 м.
- **Ст. 3 `BlindLeftPosition = PeekTargetPosition + right*0.17 − facing*0.22`** (цель 0°, 3 точки обзора × 9 сэмплов): видимость **24** — `Shoulder_L=12, Elbow_L=9, Elbow_R=3`; голова/торс/бёдра **0**; `chest→muzzle` и `muzzle→target` чисты, ствол на цели; для сравнения ст. 2 `BlindRight` (inset 0.21/back 0.22): **15** — `Shoulder_R=12, Elbow_R=3`, core 0. Разница из-за незеркальной геометрии оружия (muzzle local x −0.351 против +0.392); `D-23` — решить, прятать ли локоть.

**Обновление 2026-12-29 (2, фикс хвата `BlindLeft`):** зеркальный локальный transform оружия под `Hand_L` (`localRotation=Euler(180,0,0)`, `localScale=(-1,1,1)`) и позиционный правый IK (rotation из зеркального клипа) вернули хват обеих рук; `BlindLeftRootInsetMeters=0.21`, `Back=0.22` (точное зеркало `BlindRight`): видимость **15** (ядро 0), `chest→muzzle`/`muzzle→target` чисты; ствол при наведении ~`(-0.367,1.367,0.873)` (yaw +2.7°, pitch +0.3°), без наведения локально ~`(-0.378,1.307,0.882)`. Прежний замер 24 относился к поворотному transform `296.75/177.18/4.82` и более не действует.
