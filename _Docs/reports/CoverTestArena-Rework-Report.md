# CoverTestArena rework + low-cover pose data (2026-12-27)

**Статус:** реализовано и проверено targeted-тестами; ручная визуальная приёмка и полный gate — владелец. Открыт `D-23` (живые позы/Hide не подключены; ручная приёмка). `D-18` закрыт решением владельца 2026-12-27 (`ADR-0020`).

## Позы/данные слота (после решения 2026-12-27)

- Низкое укрытие **≤0.80 м** (`LowCoverMaxHeight = LowFenceHeight = 0.80`, `ADR-0020`): `Peek` сразу `CrouchOver`/`Crouch` (`Crouch_Aiming`, ствол 0.835 м, локальный вынос 1.066 м; корпус/оружие могут выпирать); `HasAlternatePeek`/`AlternatePeek` удалены.
- 0.80…1.313 м — `DirectStanding` (Standing Aiming); 1.313…1.771 м — `OverTop` = Standing Overhead (`Overhead`, 1.851 м); >1.771 м/углы/окна/проёмы — Standing Aiming (+наклон для `SideLeft/Right`); `WindowSillHeight=0.75` отдельно.
- Hide — присед (`Crouch`); низкое ≤0.80 и 0.946…1.121 — `Crouch_Hide` (замер: ствол 0.204, прицел 0.523, верх 0.926, голова 0.827; верх выступает над 0.80 на 0.126 м — принято владельцем); ≥1.122 — обычный присед. `D-18` closed.
- Призрак: `CrouchOver`→`Crouch_Aiming`, `OverTop`→`Overhead`, default→`Aiming`/`Crouch_Aiming`, side→`Aiming`+наклон; живой юнит получает только точку/разворот/стойку.

## Открытый подход и пересборка арены

- `CoverSlotSpec.OpenApproachDepth=1.8`; `ICoverSlotOpenApproachValidator`/`PhysicsCoverSlotValidator.TryValidateOpenApproach`: сторона слота отбрасывается, если капсула (`CheckCapsule` на anchor + `CapsuleCast` на 1.05 м, радиус 0.30 м; дальняя поверхность ровно на 1.8 м от грани, старт в `face + Standoff`) упирается в стену/препятствие в любой точке полосы; проверка в `CoverSlotResolver` для стен/ящиков/edge по **неснапленной** точке anchor (без перехода через стену по NavMesh).
- `CoverTestArenaBuilder`: коридорные заборы W/E сдвинуты в полосу коридоров (`x=±31.4/±32.9`), комнатные укрытия/ящики отодвинуты от стен, 6 новых `Obstacle`-ящиков у дверей фланговых коридоров (`CrateLow/Standing_*_DoorOut`), машины выровнены по осям (0/90); `ValidateCoverPlacement` (65 свободных укрытий, у каждого есть открытая сторона ≥1.8 м). В узком центральном коридоре оставлены 4 пристенных забора-баррикады (двустороннее укрытие с зазором 1.8 м в полосе 2.2–2.8 м геометрически невозможно); стена-сторона у них отбрасывается валидатором, открытая сторона смотрит в коридор.
- Пересборка: `[CoverTestArena] cover placement validated: 65 ...`, `zones=417 wall=318 opening=13 window=8 corner=58 obstacle=20 edge=0`, `navReachable=True`; сцена/NavMesh-ассет обновлены.
- Слотов в PlayMode (после low-cover 0.80): **623** (`CrouchOver 158`/`OverTop 206`/`SideL 89`/`SideR 128`/`Window 16`/`DirectStanding 26`; `AlternatePeek` нет); 417 зон, 65 свободных укрытий.

## Проверки

- EditMode targeted **79/79** (`TestResults/gate/20261227-182651`: `ArenaCoverSpecTests;CoverSlotResolverTests;CoverShowcaseSceneTests;CoverTestArenaSceneTests;CoverSlotRegistryAndAssignmentTests;CoverCalibrationEditModeTests;TacticalWorldCoverSlotsTests;UnitAnimControllerCoverHideTests`), включая `FreeStandingCovers_HaveAtLeastOneOpenApproachSide`, `OpenApproachBlocked_RejectsWallAndObstacleSlots`, `OpenApproach_UsesUnsnappedAnchor_NotNavMeshSnappedPoint`, `PhysicsOpenApproach_RejectsWallWithinDepth_AndAcceptsOpenSide`.
- PlayMode **34/34** (`20261227-183728`, Long): `CoverDemoPlayModeTests` 22 (+`LowCoverGhost_DefaultPeek_UsesCrouchAiming`), `CoverTestArenaPlayModeTests` 6, `CoverShowcasePlayModeTests` 4, `CoverPoseMeasurementPlayModeTests` 2 (`Crouch_Hide` 0.204/0.523/0.926; `Crouch_Aiming` 0.835/вынос 1.066).
- Ранее (до low-cover 0.80): EditMode 76/76 (`20261227-040242`), PlayMode `CoverDemoPlayModeTests` + `CoverTestArenaPlayModeTests` 28/28 (`20261227-035649`); hover 1/10/24 (грязная машина): 10.77/76.76/125.31 мс (heap +155 648/+1 445 888/+2 338 816 Б), повтор из кэша 0 Б; `PERFORMANCE_AUDIT.md` `MECH-AI-06` — `stale` (после смены низкого Peek/стойки чистый замер не снимался).
- `Tools/check-docs.ps1`: OK (WARN: `CURRENT_STATE.md` >12 КБ); `Tools/perf-audit.ps1 -Check`: OK (warnings: `MECH-POSE-02`/`MECH-AI-06` stale). Полный gate/ручная приёмка не выполнялись.

## Документы

`_Docs/design/CoverSlot_Orders_Contract_2026-12-24.md`, `_Docs/design/CoverSlot_Occupancy_Vision_2026-12-25.md`, `_Docs/design/Level_Assembly_Guide.md` (§3.4.1, §9.1, §10), `_Docs/reports/CoverShowcase-Report.md`, `_Docs/DECISIONS.md` (`ADR-0020`), `_Docs/CURRENT_STATE.md`, `_Docs/OPEN_ITEMS.md` (`D-18` closed, `D-23`), `_Docs/PERFORMANCE_AUDIT.md`, `_Docs/SESSION_LOG.md`.
