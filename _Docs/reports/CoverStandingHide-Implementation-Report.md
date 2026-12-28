# Cover Standing Hide + Overhead — реализация (этапы A–E)

**Дата:** 2026-12-28/29
**План:** `_Docs/plans/Cover_StandingHide_Overhead_Plan_2026-12-28.md` (этапы A–E)
**ADR:** `_Docs/DECISIONS.md` `ADR-0027` (заменяет low-части `ADR-0020`/`ADR-0021` и станционную часть `ADR-0026`)
**Статус:** реализовано, targeted-тесты зелёные; **ждёт ручной визуальной приёмки владельцем и его решения по зазору 0.034 м (`D-24`)**; полный/quick gate не запускались.

## Основание

- Решения владельца 2026-12-28 (план): полный отказ от низкого укрытия ≤0.80; новая анимация `Crouch_WeaponHold_Overhead` для укрытия 1.25; второй режим пика «Вслепую» (Hide + стрельба поверх); кнопка-переключатель «Прицеливание / Вслепую» в витрине; перенумерация станций; сначала замеры (Stage M) и стоп на утверждение.
- Этап M выполнен (`_Docs/reports/CoverStandingHide-StageM-Report.md`, `TestResults/gate/20261228-221755`): ствол 1.281/1.284/1.286, запас над 1.25 = 0.031/0.034/0.036 (ориентир 0.08 не выполнен, дефицит 0.046–0.049), прицел 1.330–1.332, верх 1.372–1.373 (руки/оружие, +0.123), голова 1.126, вынос z 0.951, дублей каналов 0.
- **Решение владельца 2026-12-28:** «делай пока так, несмотря на запас ~0.034 м; я позже проверю и приму решение» — реализация выполнена с запасом 0.034; проверка/решение вынесены в `D-24`; гейт огня использует порог по замеру `StandingHideOverheadFireClearanceMeters = 0.02` (см. `ArenaCoverSpec`).

## Этап A — удаление низкого укрытия ≤0.80

- `ArenaCoverSpec`: удалены `LowFenceHeight`, `LowCoverMaxHeight`, `IsLowCover`, `CrouchFireCoverMaxHeight`, `IsCrouchFireable`, `CrouchOverhead*`, `CrouchHideCoverMinHeight`, `CrouchHide*`, `IsCrouchOverheadFireable`; добавлены замеренные константы Blind-позы `StandingHideOverheadMuzzleHeight=1.284`, `Sight=1.331`, `Top=1.373`, `LeftHand=1.213`, `RightHand=1.231`, `ForwardOffset=0.951`, `FireClearanceMeters=0.02`, `StandingHideOverheadFireMaxHeight=1.264`, `SupportsStandingHideOverheadFire` (полоса `[1.122; 1.264]`). `IsStandaloneSolidForbiddenBand`: запрещены `(0; 1.122)` и `(1.313; 1.719)`, разрешена `[1.122; 1.313]`, `≥1.719` — полное стоячее; `Window`/`Opening` (`0.75`) — отдельные исключения.
- `CoverSlotTypes`: удалены `CoverPeekKind.CrouchOver`, `CoverPoseIds.CrouchOver`, `HideCrouchLow`; добавлены `CoverPeekMode { Aiming, Blind }`, `CoverPoseIds.Overhead`; `HideCrouch = "Crouch"` остаётся единственным Hide.
- `CoverSlotResolver`: ниже `CrouchHideMinHeight` (1.122) слотов нет; `TryResolveHidePose` без `useLowHide`; `Hide` всегда `Crouch`; `ClassifyWallPeek` без CrouchOver (1.25 → `DirectStanding`, 1.313–1.771 → `OverTop`, >1.771 — торцы/край); `ResolveEdge` без low-ветки.
- `CoverSlotSpec`: удалён `CrouchEyeHeight`. `CoverSlotDebugDraw`, `UnitCoverGhostVisual`: low-ветки удалены (ghost Hide = crouch base + `CoverHideArms`/`Crouch_HighReady`; Peek Hold-состояние: `OverTop → Overhead`, остальные → `Aiming`/`Crouch_Aiming`).
- `CoverHidePose`/`UnitAnimControllerCoverHideSetup`: `StateName`/`ClipResourcePath` заменены на `OverheadStateName = "Overhead"`/`OverheadClipPath = Assets/Animations/New/Crouch_WeaponHold_Overhead.anim`; состояние `Crouch_Hide` удаляется из `CoverHide`/Base; проверка валидации обновлена. Аниматор пересобран: `VALIDATION PASS: CoverHide=8 CoverHideArms=9 WeaponHold=10/10 states=Overhead,Crouch_HighReady,HighReady` (11 слоёв, порядок 8/9/10 сохранён). `Crouch_Hide.anim` оставлен в репозитории без подключения.
- `ArenaCoverPiece.Kind`: `LowFence → StandingAimFence` (1.25). `CoverTestArenaBuilder`: 19 бывших low-заборов, `CrateLow*` и плита `Partial` подняты до `StandingAimCoverHeight` (1.25); арена/NavMesh пересобраны: **414 зон** (`wall 314, opening 13, window 8, corner 59, obstacle 20, edge 0`), 65 свободных укрытий, `navReachable=True` (было 417: `wall 318, corner 58` — сегментация углов изменилась из-за поднятия заборов). `CoverDemoController` — подпись Hide-слоя и цвет `StandingAimFence`.
- `CoverTestArenaSceneTests` обновлён под новые числа/типы (414/314/59; 19 `StandingAimFence` 1.25; ящики 1.25/1.75; комнаты по 7/зал 14; 65 free-standing).

## Этап B — Blind-режим и поза Overhead

- `UnitEquippedWeaponPose`: добавлен `IsCoverOverhead`/`SetCoverOverhead(bool)` (сброс в `OnDisable`) — отдельный от `IsCoverHidden` флаг полнотелой Blind-позы.
- `UnitHandIkModeResolver.Query.CoverOverhead`: возвращает `Hold`/`LeftIntent=WeaponHold`/`RightIntent=FullAnimation` (`LeftWeightTarget=holdLeft`, `RightWeightTarget=0`) — левая рука IK-хватом держит оружие (`GripLeftHandTarget`), правый IK 0, как `CoverHidden` (см. Follow-up ниже: ранняя версия `Disabled/FullAnimation` исправлена); `AnimatorHandIk` прокидывает `IsCoverOverhead`; `IsBlindPoseReadyForFire` требует `Hold`/left IK ≥0.8/right ≤0.02.
- `UnitWeaponAiming`: `IsCoverPoseSuppressed()` = `IsCoverHidden || IsCoverOverhead` (Reset aim/layer/measured/wrist/offscreen); `UnitSpineHorizontalAim`: причина `coverOverhead`, сброс spine aim; `UnitSpineLean` — уровень 0.
- `CoverShowcaseController`:
  - `PeekMode` (`CoverPeekMode.Aiming` default), `IsBlindMode`, `SetPeekMode`, `TogglePeekMode`, `UnitState.SupportsBlindPeek` (`ArenaCoverSpec.SupportsStandingHideOverheadFire`), `EffectivePeekMode`, `IsBlindPeek`; ст. 1 (1.25) поддерживает Blind, ст. 2 (2.5) игнорирует (остаётся Aiming).
  - Blind-поза: позиция `HideTargetPosition`, стойка Hide (`Crouch`), `ReadyHands=Aiming`, `CoverHide` вес 1/состояние `Overhead`, `CoverHideArms` 0, `WeaponHold` подавлен `ExternalCarry` (immediate при входе), `IsCoverOverhead=true`, `IsCoverHidden=false`, `SpineLean=0`.
  - Переходы 0.25 с: Aiming↔Blind и Blind↔Hide/Aiming через `BeginCoverTransition`/`AdvanceCoverTransitions`/`CompleteCoverTransition`; при выходе из Blind `IsCoverOverhead`/подавление снимаются в `CompleteCoverTransition`; `DetachUnit`/`ResetToSlots` сбрасывают флаги/веса.
  - Готовность/огонь: `IsPoseReadyForFire` → `IsBlindPoseReadyForFire` (поза/слои/позиция/стойка/нет перехода/линия) vs `IsAimingPoseReadyForFire` (без изменений, без CrouchOver); `IsBlindTargetLineOfFireClear` — от реального `FireOriginTransform`: `muzzleLocal.y ≥ ProtectionHeight + 0.02`, raycast к `TargetAimPoint` по `c_StaticMask`; `Fire.RequireBarrelAlignedToFire=false` только в Blind (в Aiming/Hide — true).
  - GUI: кнопка «РЕЖИМ: ПРИЦЕЛИВАНИЕ / ВСЛЕПУЮ», обновлённые подписи панели/станций/мировых меток (ПИК (ВСЛЕПУЮ) Overhead).
- `CoverShowcaseStationSpec` не менялся (режим — глобальный переключатель контроллера; применимость — по высоте слота).

## Этап C — витрина `CoverShowcase` (2 станции)

- `CoverShowcaseBuilder`: `s_StationX = {-10f, 10f}`, камера (0, 36, -30), 2 станции: `Station_01_StandingFence` (1 — «Стоячий забор», `StandingAimFence` 1.25, `DirectStanding`, x=-10) и `Station_02_TallWall` (2 — «Высокая стена — правый край», `TallWall` 2.5, `SideRight`, fixed peek 0.20/0.02, lean 3/1, `HidePositionOffset=-0.45`, x=+10); орбита 8 м, ползунки 0…360°, ручные ПИК/ХАЙД, переход 0.25 с сохранены. Сцена/NavMesh пересобраны: `stations=2, zones=6, navReachable=True`.
- `CoverShowcaseSceneTests`: 2 станции, номера 1/2, `DirectStanding`/`SideRight`, центры -10/+10, fixed только ст. 2, `pieces.Count=2` (1 `StandingAimFence` 1.25 + 1 `TallWall` 2.5), `m_PeekMode=Aiming`, зон 6.

## Этап D — тесты и проверки

- EditMode (переписаны): `ArenaCoverSpecTests` (12), `CoverSlotResolverTests` (22, +1: low <1.122 → 0 слотов, 1.25 → DirectStanding/обычный Hide, поддержка Blind-полосы), `CoverShowcaseSceneTests` (1), `CoverTestArenaSceneTests` (2), `UnitAnimControllerCoverHideTests` (2: Overhead вместо Crouch_Hide), `CoverSlotRegistryAndAssignmentTests` (36: хелперы на 1.25/`StandingAimFence`).
- PlayMode (переписаны/добавлены): `CoverPoseMeasurementPlayModeTests` (2: Overhead-поза 41×0.05 с; старые замеры Crouch_Hide/Crouch_Overhead убраны), `CoverDemoPlayModeTests` (22: second cover DirectStanding/Aiming, ghost Hide HighReady arms), `CoverShowcasePlayModeTests` (8 Long: 2 станции/Aiming default, ручные кнопки, орбита 360°/линия, огонь в Aiming, Hide фронт/тыл/бок, **BlindMode_Station1_OverheadPose_AndStation2_IgnoresBlind**, **BlindMode_FiresOverCover_HitsTarget_AndRespectsLineOfFire** (попадания, блокер линии, стоп в Hide), RTS-выбор/приказ/отряд/ResetToSlots).
- `Tools/test-tiers.json`: `full 1003/437, quick 1003/241, long 0/196` (EditMode +1, PlayMode Long +2).
- Прогоны:
  - EditMode targeted `Tools/gate.ps1 -Filter "ArenaCoverSpecTests;CoverSlotResolverTests;UnitAnimControllerCoverHideTests;CoverSlotRegistryAndAssignmentTests;CoverShowcaseSceneTests;CoverTestArenaSceneTests;CoverCalibrationEditModeTests"` → `TestResults/gate/20261228-225944`: **78/78 passed**, 0 failed/skipped (первый прогон `20261228-224604` 71/72 — ожидаемо падал тест аниматора до пересборки контроллера).
  - PlayMode targeted `-Filter "CoverShowcasePlayModeTests;CoverDemoPlayModeTests"` → `TestResults/gate/20261228-234505`: **30/30 passed** (50.7 с).
  - PlayMode targeted `-Filter "CoverPoseMeasurementPlayModeTests;CoverTestArenaPlayModeTests;RunSprintLayerProbePlayModeTests;CoverTargetabilityTests"` → `TestResults/gate/20261228-235627`: **14/14 passed** (59.8 с; в логе Overhead-замер совпал с этапом M).
  - PlayMode targeted `-Filter "CoverShowcasePlayModeTests"` → `TestResults/gate/20261229-010002`: **8/8 Long passed** (26.8 с) — после фикса `BeginCoverTransition` (Hide→Blind).
  - Первый прогон витрины `20261228-230604` 9/10: `PlayerSelection_...` падал из-за `HideTargetPosition` стены 2.5 (0.65 м ближе к цели движения); тест исправлен (ждать удаления от Hide-точки >1.0 м), перепрогон зелёный.
- Сборки: `TestResults/build-animator-coverhide-20261228.log`, `build-covershowcase-2station-20261228.log`, `build-coverarena-standingaim-20261228.log`.
- `Tools/check-docs.ps1` — OK (120 файлов, 1834 ссылки); `Tools/perf-audit.ps1 -Check` — OK (rows=55, warnings: stale `MECH-AI-06`, `MECH-POSE-02`).

## Этап E — документация

- `_Docs/DECISIONS.md`: `ADR-0027` (полный текст решения, реализация, проверки, последствия).
- `_Docs/design/CoverSlot_Orders_Contract_2026-12-24.md`: верхняя ревизия 2026-12-29, типы 1/2/3, правила высот/Hide/Blind, `D-14`, `Crouch_Hide`→`Overhead`.
- `_Docs/design/Level_Assembly_Guide.md`: верхняя ревизия, §3.4 высоты/состав, §3.4.1 сцена 414 зон, новый §9.2 (реализация 2026-12-29).
- `_Docs/OPEN_ITEMS.md`: `D-14` closed (low удалён, Blind на новой позе), `D-23` дополнен, добавлен `D-24` (зазор 0.034 < 0.08 — решение владельца).
- `_Docs/PERFORMANCE_AUDIT.md`: `MECH-AI-06` помечен `stale` с описанием изменения 2026-12-29 (новых `Update`/тиков/аллокаций нет, чистый замер не снимался).
- `_Docs/TROUBLESHOOTING.md`: раздел 2026-12-29 (ловушки Blind/IK, Hide→Blind, счётчики арены, RTS-тест).
- `_Docs/Metrics/CoverArena/CoverArena-measurements-pose-heights.md`: обновление 2026-12-29 (клип подключён как `Overhead`, постоянный замер в `CoverPoseMeasurementPlayModeTests`).
- `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, этот отчёт.

## Отклонения / риски / не проверено

- **Зазор 0.034 < 0.08:** принят владельцем временно; гейт огня — `StandingHideOverheadFireClearanceMeters=0.02`; если владелец не примет — корректировать клип (ствол ≥1.33) и повторить Stage M (`D-24`).
- **Blind-огонь:** в Blind `RequireBarrelAlignedToFire=false` (ствол из клипа не наводится; hitscan направляется в точку прицела выбранной цели); готовность — отдельный предикат витрины. Для живых юнитов боя Blind-режим не переводился (блок 4).
- **Видимость/поражаемость Blind-позы:** верх/оружие выступают над 1.25 на 0.123 м (руки); правило скрытности `ADR-0025` относится к обычному Hide; для Blind в бою потребуется отдельный ADR/контракт (этап 4/4c).
- **`CoverTestArena`:** числа изменились (414 зон / 65 free-standing; было 417); слоты пересчитаны резолвером; `CoverTestArenaPlayModeTests` 6/6 зелёные; ручная визуальная приёмка арены не выполнялась.
- Не запускались: полный/quick gate (только targeted, по плану), `WeaponEngagementPose`/`FastMoveReady`/`SquadCombat`/`WeaponHoldSuppression` регрессии (изменения в IK/aim затрагивают их косвенно — рекомендуется targeted при приёмке), перф-замер (новых тиков/аллокаций не добавлено), ручная приёмка.

## Follow-up 2026-12-29 — исправления Blind по замечаниям владельца

- **Левая рука в Blind:** `UnitHandIkModeResolver.Query.CoverOverhead` переведён с `Disabled/FullAnimation` на `Hold`/`LeftIntent=WeaponHold`/`RightIntent=FullAnimation` (`LeftWeightTarget=holdLeft`, `RightWeightTarget=0`) — как Hide: левая кисть IK-хватом держит оружие (`GripLeftHandTarget`), правый IK 0; `CoverOverhead` приоритетнее `PoseBlending`/`StanceBusy`. Иначе при Blind-стрельбе левая рука не была подключена к оружию и при отдаче расходилась с ним. `IsBlindPoseReadyForFire` дополнительно требует `AnimatorHandIk`: `Hold`, `CurrentLeftIkWeight ≥ 0.8`, `CurrentRightIkWeight ≤ 0.02`; в `UnitState` добавлен `HandIk`.
- **Выход Blind→Aiming после стрельбы:** проверен новый Long-тест `CoverShowcasePlayModeTests.BlindMode_FireThenExitToAiming_KeepsAimPoseHandsAndFire`: Blind-поза и слои (`CoverHide`/`Overhead` вес 1, `CoverHideArms` 0, `WeaponHold` ≤0.05, left IK Hold) сохраняются во время Blind-огня; после переключения в Aiming (при активной цели) переход 0.25 с, затем `IsCoverOverhead`/подавление сняты, `CoverHide` 0, `WeaponHold` ≥0.95/`Aiming`, `Fire.RequireBarrelAlignedToFire=true`, spine aim не подавлен, огонь возобновляется и попадает в цель. В Aiming `AnimatorHandIk.CurrentRightIkWeight` внутренне ~0.14 — норма (правый IK пехоты очищается в `AnimatorHandIk`, в тесте не проверяется).
- **Тесты/проверки:** `UnitHandIkModeResolverTests` (3 EditMode: `CoverOverhead`→Hold/WeaponHold/FullAnimation, приоритет над PoseBlending/StanceBusy, `CoverHidden` без изменений); EditMode targeted `20261229-011937` — **39/39** (`UnitHandIkModeResolverTests` 3 + `ArenaCoverSpecTests` 12 + `CoverSlotResolverTests` 22 + `UnitAnimControllerCoverHideTests` 2); PlayMode targeted `CoverShowcasePlayModeTests` `20261229-011715` — **9/9 Long**; первый прогон `20261229-011510` 8/9 — падение нового теста из-за неверного ожидания `CurrentRightIkWeight ≤ 0.02` в Aiming (норма ~0.14), ожидание убрано. `Tools/test-tiers.json` — full **1006/438**, quick **1006/241**, long **0/197**.

## Follow-up 2026-12-29 — перезарядка в Blind/Hide (репорт владельца: «пострелял ~2 с в „Вслепую“ и перестал стрелять»)

- **Причина:** reload/bolt-клипы играют на слое `Aim_Point_U90-D90` (`UnitWeaponReloadController.AimReloadLayerName` = `UnitWeaponAiming.m_AimLayerIndex`), завершение — по AnimationEvent. В Blind/Hide `UnitWeaponAiming.UpdateUnguarded` каждый кадр вызывал `ResetAimAnimatorParameters()` → `SetAimLayerWeights(0f)` и после `ApplyReloadAnimatorLayerWeightsIfBusy()` (order 54) обнулял вес слоя → события перезарядки не приходили, `IsReloadBusy` оставался `true` навсегда (`HandIk=Reload:0/0`, `busy=Reload`, `cannot=noAmmo`); тот же дефект был в обычном Hide.
- **Фикс:** suppression-ветка `UnitWeaponAiming` вызывает `ResetAimAnimatorParameters(ShouldHoldAimLayerForAction())`; при активной reload/bolt/throw/rocket-презентации вес слоя = 1 (аналогично обычной ветке `ApplyAnimatorAimParameters`), после завершения — снова 0. В Blind reload-клип играет под слоем `CoverHide`/`Overhead` (поза не меняется, патроны/затвор восстанавливаются), затем огонь возобновляется: замер временным PlayMode-зондом (`20261229-013605`): магазин пуст на ~4.0 с, reload завершён на ~6.0 с, огонь в Blind снова идёт на ~6.5 с (`ammo=26`, `FiringAllowed=true`), выход в Aiming и стрельба работают.
- **Тесты/проверки:** новый Long-тест `CoverShowcasePlayModeTests.BlindMode_EmptyMagazine_ReloadsAndResumesFireWithoutLeavingBlind` (Aiming→Blind-огонь до 0 патронов → автоперезарядка в Blind → попадание после reload, сохранение `Overhead`/Blind/`HandIk=Hold`/`RequireBarrelAlignedToFire=false`, стена 2.5 не стреляет); PlayMode targeted `CoverShowcasePlayModeTests` `20261229-014206` — **10/10 Long**; `Tools/test-tiers.json` — full **1006/439**, quick **1006/241**, long **0/198**. Полный/quick gate и ручная приёмка не выполнялись.
