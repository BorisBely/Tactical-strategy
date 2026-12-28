**Обновлено:** 2026-12-29
**Ветка / HEAD:** `main` (`c7b7ba19` + пакет реализации плана Standing Hide/Overhead 2026-12-29; лок heavy снят).
**Активный пакет:** план `_Docs/plans/Cover_StandingHide_Overhead_Plan_2026-12-28.md` **выполнен (этапы A–E)**, `ADR-0027`; **ждёт ручной визуальной приёмки владельцем (`D-23`) и его решения по зазору 0.034 м (`D-24`)**.

## Что действует сейчас
- **Низкое укрытие ≤0.80 удалено полностью:** `ArenaCoverSpec` (нет `LowFenceHeight`/`LowCoverMaxHeight`/`IsLowCover`/`CrouchOver`/`Crouch_Hide`/`CrouchOverhead*`/`CrouchHide*`; запрещены `(0; 1.122)` и `(1.313; 1.719)`, разрешена `[1.122; 1.313]`, `≥1.719` — полное стоячее, `Window`/`Opening` `0.75` — исключения), `CoverSlotTypes` (`CoverPeekKind.CrouchOver`/`HideCrouchLow` удалены, `CoverPeekMode { Aiming, Blind }`, `CoverPoseIds.Overhead`), `CoverSlotResolver` (ниже 1.122 слотов нет; 1.25 → `DirectStanding`; Hide всегда `Crouch`), `CoverSlotSpec`/`CoverSlotDebugDraw`/`UnitCoverGhostVisual`/`CoverTestArenaBuilder`/`CoverDemoController`.
- **Поза Hide+overhead:** `Crouch_WeaponHold_Overhead.anim` подключена состоянием `Overhead` полного слоя `CoverHide` (индекс 8, вес 0); `Crouch_Hide` удалён из аниматора/активного пути (файл оставлен); слои 8/9/10 (всего 11) сохранены. Замер (`20261228-235627`): ствол `1.281/1.284/1.286`, запас над 1.25 = `0.031/0.034/0.036` (< ориентира 0.08; владелец принял временно — `D-24`), прицел 1.330–1.332, верх 1.372–1.373 (+0.123, руки/оружие), голова 1.126, вынос z 0.949–0.952.
- **Blind-режим («Вслепую»):** `UnitEquippedWeaponPose.IsCoverOverhead` → `UnitHandIkModeResolver` `Disabled/FullAnimation`, `AnimatorHandIk`/`UnitWeaponAiming`/`UnitSpineHorizontalAim` не перетирают позу; `CoverShowcaseController` — `PeekMode` (default `Aiming`), `SetPeekMode`/`TogglePeekMode`, `IsBlindPoseReadyForFire`, `IsBlindTargetLineOfFireClear` (реальный ствол, `ProtectionHeight + 0.02`, raycast), `Fire.RequireBarrelAlignedToFire=false` только в Blind; Blind только для 1.25 (стена 2.5 игнорирует).
- **Витрина `CoverShowcase`:** 2 станции — 1) `StandingAimFence` 1.25 `DirectStanding` (x=-10), 2) `TallWall` 2.5 `SideRight` fixed 0.20/0.02/3/1, Hide `-0.45` (x=+10); орбита 8 м, ползунки, ручные ПИК/ХАЙД, переход 0.25 с; кнопка «РЕЖИМ: ПРИЦЕЛИВАНИЕ / ВСЛЕПУЮ». Сцена/NavMesh пересобраны: `stations=2`, `zones=6`, `navReachable=True`.
- **`CoverTestArena`:** бывшие 19 low-заборов/`CrateLow*`/плита `Partial` подняты до 1.25 (`ArenaCoverPiece.Kind.StandingAimFence`); пересобрана: **414 зон** (`wall 314, opening 13, window 8, corner 59, obstacle 20, edge 0`), 65 free-standing (было 417: wall 318/corner 58).

## Проверки (targeted; полный/quick gate не запускались)
- EditMode: `20261228-225944` — **78/78** (`ArenaCoverSpecTests`, `CoverSlotResolverTests`, `UnitAnimControllerCoverHideTests`, `CoverSlotRegistryAndAssignmentTests`, `CoverShowcaseSceneTests`, `CoverTestArenaSceneTests`, `CoverCalibrationEditModeTests`).
- PlayMode: `20261228-234505` — **30/30** (`CoverShowcasePlayModeTests` 8 + `CoverDemoPlayModeTests` 22); `20261228-235627` — **14/14** (`CoverPoseMeasurement` 2, `CoverTestArena` 6, `RunSprintLayerProbe` 3, `CoverTargetability` 3); `20261229-010002` — **8/8 Long** (`CoverShowcasePlayModeTests`, после фикса Hide→Blind).
- Build-логи: `build-animator-coverhide-20261228.log`, `build-covershowcase-2station-20261228.log`, `build-coverarena-standingaim-20261228.log`.
- `Tools/test-tiers.json`: full **1003/437**, quick **1003/241**, long **0/196**.
- `Tools/check-docs.ps1` и `Tools/perf-audit.ps1 -Check` — см. `_Docs/SESSION_LOG.md`; `MECH-AI-06` — `stale` (изменён активный путь, чистый замер не снимался).
- Отчёт: `_Docs/reports/CoverStandingHide-Implementation-Report.md`; метрики: `_Docs/Metrics/CoverArena/CoverArena-measurements-pose-heights.md`; ADR-0027 в `_Docs/DECISIONS.md`.

## Открытые пункты / ждёт владельца
- `D-24`: зазор 0.034 < 0.08 — принять (оставить порог 0.02) или корректировать клип/подход (ствол ≥1.33, ~+0.05 м) и повторить Stage M.
- `D-23`: ручная визуальная приёмка `CoverShowcase` (2 станции, кнопка «Прицеливание / Вслепую», Blind-поза/огонь, переходы) и Hide; живые юниты боя/4c не переведены на Blind/peek/hide-анимации.
- `D-14` closed (low-укрытие и `Crouch_Overhead`-пик удалены); `D-18` closed; `D-19`/`D-20`/`D-22`/`Q-01` — см. `_Docs/OPEN_ITEMS.md`.
- Не проверено: ручная приёмка, бой/видимость/поражаемость Blind, регрессии `WeaponEngagementPose`/`FastMoveReady`/`SquadCombat`/`WeaponHoldSuppression` (не запускались), полный/quick gate, перф-замер.

## Следующие 3 шага
1. Ручная приёмка владельцем: `CoverShowcase` (2 станции, «Прицеливание / Вслепую», попадания/линия/переходы, Hide) + решение по зазору 0.034 (`D-24`).
2. По решению: принять 0.034 (закрыть `D-24`) или скорректировать клип/подход (ствол ≥1.33, ~+0.05 м), повторить Stage M-замер и обновить константы/ADR.
3. При необходимости — targeted-регрессии `WeaponEngagementPose`/`FastMoveReady`/`SquadCombat`/`WeaponHoldSuppression`; затем блок 4/4c (живые юниты, Blind в бою, видимость/поражаемость).

## Известные ловушки
- Heavy — лок `D:\UnityProjects\.opencode-lock\owner.json`, один Unity за раз; Editor блокирует batchmode; `gate.ps1` лок не берёт; в конце heavy-этапа удалить `owner.json`. CRLF-шум: проверять `git diff --ignore-cr-at-eol`, коммитить явные файлы, не `-A`; `Tools/_tmp_*` не трогать.
- **Blind-поза:** не переиспользовать `IsCoverHidden` (он оставляет левый hand IK в `Hold`); для Blind — `IsCoverOverhead` (оба IK 0, aim/spine сброшены). При входе в Blind подавление `WeaponHold` immediate (слой 10 иначе перекрывает руки клипа); при выходе в Aiming `IsCoverOverhead` снимать только в `CompleteCoverTransition`. В `BeginCoverTransition` Hide→Blind всегда готовить `Overhead` (`HideLayerStatesPrepared` после Hide уже true).
- **Огонь Blind:** `Fire.RequireBarrelAlignedToFire=false` только в Blind; порог ствола `ProtectionHeight + 0.02` (замер 0.031–0.036); линия — от реального `FireOriginTransform` (не от `Slot.Peek.MuzzlePoint`).
- **Сцена/числа:** `CoverTestArena` — 414 зон/65 free-standing (пересобирать только builder после правок `ArenaCoverSpec`/builder); `CoverShowcase` — 2 станции/6 зон; `CoverTestArenaSceneTests`/`CoverShowcaseSceneTests` пиннят эти числа; `UnitAnimController` пересобирать `UnitAnimControllerCoverHideSetup.SetupBatch`; `test-tiers` 1003/437.
- **RTS-тест витрины:** у стены 2.5 `HideTargetPosition` на 0.65 м ближе к цели движения, чем `PeekTargetPosition` (`HidePositionOffset=-0.45`), — ждать удаления от Hide-точки, не от Peek.
- **Текущая витрина (`ADR-0026`/`ADR-0027`):** орбита 8 м (порог HipFire), `TargetAimPoint` по chest-offset, `Agent.updatePosition/rotation=false` + `ExternalRootFacingOwned=true`, `DetachUnit`/`ResetToSlots`, пересборка только builder (`Tools/Tests/Build Cover Showcase Scene`); `weaponRoot.localRotation` на экране не писать; `Animator.cullingMode=AlwaysAnimate` в PlayMode-тестах с оружием.
