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
- `CrouchFireCoverMaxHeight = 0.835 − 0.08 = 0.755 м` — присед стреляет поверх укрытия не выше.
- `StandingAimFireCoverMaxHeight = 1.393 − 0.08 = 1.313 м`; `StandingHipFireCoverMaxHeight = 1.159 м`.
- `StandingHideMinHeight = 1.699 + 0.02 = 1.719 м` — полностью скрывает стоящего.
- `StandingOverheadFireMaxHeight = 1.851 − 0.08 = 1.771 м` — стоя стреляет над головой.
- `CrouchOverheadFireMaxHeight = 0.848 − 0.08 = 0.768 м` — присед+overhead не выше обычного присед-огня (клип поднимает руки/верх до 1.302 м, но ствол остаётся на 0.848 м).
- `CrouchHideMinHeight = 1.102 + 0.02 = 1.122 м`.
- `TallWallMinHeight = 1.771 + 0.20 = 1.971 м` — выше предела overhead-огня стоя (только углы/окна/двери).
- Запретная зона сплошных укрытий: `(0.755; 1.719)` — не стреляет присед, но и не скрывает стоя.

## Прототипы укрытий

| Тип | Высота | Ширина / длина | Толщина | Правило |
|---|---|---|---|---|
| LowFence | 0.75 | 3.0 | 0.25 | присед и стоя стреляют поверх; не скрывает стоя |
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

**Константы (`ArenaCoverSpec`):** `CrouchHideMuzzleHeight=0.204`, `CrouchHideSightHeight=0.523`, `CrouchHideTopHeight=0.926`, `CrouchHideCoverMinHeight=0.946`; `CrouchHideMinHeight=1.122` (обычный присед).
