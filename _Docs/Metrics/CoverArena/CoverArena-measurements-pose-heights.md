# CoverArena — замеры поз для высот укрытий (этап 1)

**Дата:** 2026-12-21
**Среда:** Unity 6000.5.7f1, Editor batchmode PlayMode (`-force-d3d11`), сцена `Assets/Scenes/Tests/TestArena.unity` (`ArmedUnitTemplate`).
**Метод:** `CoverPoseMeasurementPlayModeTests.Measure_StandCrouch_AimingHipFireOverhead_MatchesCoverSpec` (Long; актуальная перепроверка — `TestResults/gate/20261221-231924`, 1/1 passed; ранние прогоны `20261221-141840`, `20261221-170950`). Изолированный юнит `Unit.prefab`, оружие `Item_Weapon_M4_ModA_1`, корень в (0,0,0), игровые драйверы позы/движения отключены; базовый слой `Base Layer.Rifle_Standing.Stand_Aim_Idle` / `Base Layer.Rifle_Crouch.RifleCrouch_Idle_Ready`, слой `WeaponHold` (weight 1) — `Aiming`/`HipFire`/`Overhead`/`Crouch_*`; `Animator.Update(0.05)` × 10 до замера, 6 сэмплов с шагом 0.25 с. Значения — локальная высота Y относительно корня (ground y=0), метры. `Crouch_Overhead` использует отдельный клип `Assets/Animations/New/WeaponHold_CrouchOverhead.anim` (клон `WeaponHold_Overhead.anim`; правые мышцы руки `CrouchAiming + (Overhead − Aiming)`, `Right Hand Down-Up` 1.30 для ровного ствола).

## Измеренные высоты (min/mean/max по сэмплам)

| Поза | Ствол (muzzle) | Прицел (sight) | Верх тела/рук (hit zones) | Hand_R |
|---|---|---|---|---|
| Стоя Aiming (`Stand_Aim_Idle` + `Aiming`) | 1.393 / 1.393 / 1.394 | 1.434–1.435 | 1.699 | 1.243 |
| Стоя HipFire (`Stand_Aim_Idle` + `HipFire`) | 1.238 / 1.239 / 1.239 | 1.291–1.292 | 1.699 | 1.103 |
| Стоя Overhead (`Stand_Aim_Idle` + `Overhead`) | 1.851 / 1.852 / 1.852 | 1.895 | 1.999–2.000 | 1.819 |
| Присед Aiming (`RifleCrouch_Idle_Ready` + `Crouch_Aiming`) | 0.833 / 0.835 / 0.837 | 0.870–0.872 | 1.102 | 0.676–0.677 |
| Присед HipFire (`RifleCrouch_Idle_Ready` + `Crouch_HipFire`) | 0.645 / 0.647 / 0.649 | 0.696–0.697 | 1.101–1.103 | 0.509–0.510 |
| Присед Overhead (`RifleCrouch_Idle_Ready` + `Crouch_Overhead`) | 1.421 / 1.422 / 1.423 | 1.466 | 1.621–1.622 | 1.410–1.411 |

`UnitObservationSource` во всех позах возвращает eye height 1.600 м (не зависит от стойки).

## Производные границы (ArenaCoverSpec)

- Зазор над стволом `FireClearance = 0.08 м`, запас скрытия `HideMargin = 0.02 м`.
- `CrouchFireCoverMaxHeight = 0.835 − 0.08 = 0.755 м` — присед стреляет поверх укрытия не выше.
- `StandingAimFireCoverMaxHeight = 1.393 − 0.08 = 1.313 м`; `StandingHipFireCoverMaxHeight = 1.159 м`.
- `StandingHideMinHeight = 1.699 + 0.02 = 1.719 м` — полностью скрывает стоящего.
- `StandingOverheadFireMaxHeight = 1.851 − 0.08 = 1.771 м` — **справочно**: поза стоячий Overhead остаётся, но укрытия под неё не рассчитываются (классов «стоя + Overhead» нет).
- `CrouchOverheadFireMaxHeight = 1.422 − 0.08 = 1.342 м` — присед+overhead стреляет поверх укрытия до 1.342 м (было 0.768 м до фикса `D-14`).
- `CrouchHideMinHeight = 1.102 + 0.02 = 1.122 м`.
- `FullCoverMinHeight = 2.00 м` — единый минимум класса A для всех элементов (стены, углы, периметр, заборы); выше справочного предела стоячего Overhead (1.771) и `StandingHideMinHeight` (1.719).
- Классы: **B (для стрельбы)** = `CrouchCoverMinHeight` 1.122 … `CrouchCoverMaxHeight` 1.313 (оптимум 1.25); **A (полная защита)** = ≥ 2.00 (оптимум 2.5; периметр 3.0; забор 2.0).
- Запретная зона сплошных укрытий: `(0.755; 1.122)` (не присед-огонь и не скрывает присед) и `(1.313; 2.00)` (не стоя Aiming / сидя Overhead поверх и ниже минимума полной защиты). Полная спека классов и минимумов — `_Docs/design/Cover_Map_Instruction.md`.

## Прототипы укрытий

| Тип | Класс | Высота | Ширина / длина | Толщина | Правило |
|---|---|---|---|---|---|
| `Fence_Crouch_*` (`CrouchCover`) | B (оптимум) | 1.25 | 3.0 | 0.25 | присед скрыт (≥1.122), стоя Aiming и сидя Overhead стреляют поверх (≤1.313 / ≤1.342), обычный присед-огонь нет; стоя не скрыт; 2 Wall-зоны на забор |
| `Fence_Full_*` (`FullCoverFence`) | A (минимум) | 2.00 | 3.0 | 0.25 | полностью скрывает стоя (≥1.719), поверх не стреляют (стоя Aiming и сидя Overhead не проходят); 2 Wall-зоны на забор |
| `TallWall` (`Wall_Door` / `Wall_Window` / `Corner` / периметр) | A (оптимум/капитальные) | 2.50 (периметр 3.0) | модуль 6.0 (2.4 + 1.2 + 2.4); угол 3.0×3.0 | 0.40 (периметр 0.5) | ≥ `FullCoverMinHeight` 2.00; только проёмы/окна/углы |
| `Door` | проём в классе A | 2.10 (мин 1.90) | 1.20 (мин 1.00) | 0.40 | > верх стоя 1.699 + 0.2 |
| `Window` | пустой проём в классе A | проём 0.75…1.95 (мин: sill ≤1.31, верх ≥1.68) | 1.20 (мин 0.70) | рама 0.40, без стекла | подоконник 0.75 ≤ CrouchFireCoverMaxHeight (0.755); стоя ствол 1.393/прицел 1.434/глаз 1.60 проходят в проём |

Проверки: EditMode `ArenaCoverSpecTests` (12 тестов: замеры, границы, два класса, мин/опт проёмов и угла, запретные зоны) + `CoverTestArenaSceneTests` (2 теста, включая `WindowOpening_AllowsStandingFire_ThroughEmptyOpening`) + PlayMode `CoverPoseMeasurementPlayModeTests` (сверка с замером, допуск 0.03 м); targeted `TestResults/gate/20261222-003520` (EditMode 40/40, PlayMode 6/6, long=6; минимум класса A 2.00 м); спека — `_Docs/design/Cover_Map_Instruction.md`.
