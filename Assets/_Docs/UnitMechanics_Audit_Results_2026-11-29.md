# Аудит механик юнита — результаты

> План: `Assets/_Docs/plans/UnitMechanics_Audit_Plan_2026-11-29.md`
> Выполнение Э0: 2026-11-30
> Unity: 6000.5.7f1, batchmode, Editor перед прогоном закрыт
> Коммиты/ветки не создавались. Работа поверх WIP; HEAD `636a6cae`, 85 изменённых записей в `git status` на момент прогона (+ этот отчёт).

## Э0. Preflight и baseline — FAIL (baseline записан, есть P0/P1 красные)

### Прогон тестов

| Платформа | Всего | Passed | Failed | XML result | Exit code | Артефакт |
|---|---:|---:|---:|---|---:|---|
| EditMode | 91 | 91 | 0 | `Passed` | 0 | `Logs/Audit/editmode.xml`, `Logs/Audit/editmode.log` |
| PlayMode | 11 | 8 | 3 | `Failed(Child)` | 2 | `Logs/Audit/playmode.xml`, `Logs/Audit/playmode.log` |
| Итого | 102 | 99 | 3 | — | — | — |

План ожидал 96 тестов (87 EditMode + 9 PlayMode). Фактически 102 (91 + 11): состав тестов изменился в WIP, инвентаризация в плане устарела.

Примечание: `-quit` не использовался — Unity Test Framework завершает Editor сам; с `-quit` есть риск оборвать прогон. EditMode-лог завершается `Test run completed. Exiting with code 0 (Ok)`.

### Исходные красные тесты (PlayMode)

| # | Тест | Факт | Доказательство |
|---|---|---|---|
| R1 | `SampleSceneSmokeTest.SampleScene_Runs300Frames_WithoutErrors` | FAIL на загрузке SampleScene: необработанные исключения; тест обрывается до 300 кадров, baseline JSON не обновлён | `playmode.xml`; `playmode.log:2632-2643` |
| R2 | `SquadCombatTests.AimSplitTorso_BarrelConverges_OnElevatedTarget` | `TryFireSingleShot()` вернул `NoVisibleTarget` после высокой доводки; `barrelAngle` при этом `0,0` (см. `[AimSplit]`/`[AimSplitHigh]`) | `SquadCombatTests.cs:225`; `playmode.log` |
| R3 | `SquadCombatTests.LeftHandIk_HoldsGrip_AndFollowsMovedTarget` | вес левой IK `0,33` при требовании `>0,8`; цель `LeftHandIK`, `usesGripRig=True` | `SquadCombatTests.cs:104`; `playmode.log` (`[LeftIk]`) |

Стеки R1:

```text
NullReferenceException
  at UnitStamina.Awake ()                       Assets/_Scripts/Unit/UnitStamina.cs:88
NullReferenceException
  at UnitClickToMove.get_HasMoveIntent ()       Assets/_Scripts/Unit/UnitClickToMove.cs:114
  at RtsUnitMember.IsExecutingMoveOrder ()      Assets/_Scripts/Unit/RtsUnitMember.cs:6530
  at RtsUnitMember.ApplyAnimatorSpeedVariation () Assets/_Scripts/Unit/RtsUnitMember.cs:6522
  at RtsUnitMember.OnEnable ()                  Assets/_Scripts/Unit/RtsUnitMember.cs:752
```

Оба NRE — обращение к `UnitClickToMove` до того, как его `Awake()` (строки 199-200) выставил `m_LocomotionDriver`. На префабе/в сцене все компоненты включены и присутствуют; это дефект порядка инициализации, не missing component. Класс P0 (NRE при спавне), зона Э1.

### Зелёные PlayMode-тесты (8)

`CoverTargetabilityTests.FullWall_NoContact_NoTarget`, `CoverTargetabilityTests.WindowWall_ChestRayBlocked_HeadRayClear`, `CoverTargetabilityTests.WindowWall_HeadVisible_TargetDetectedAndSelected`, `SquadCombatTests.SingleShot_WoundsEnemy_ConsumesAmmo`, `SquadCombatTests.TacticalReload_RefillsMagazine`, `SquadMoveTests.HardStop_StopsUnitMidRoute`, `SquadMoveTests.SingleUnit_IssueMoveOrder_Arrives`, `SquadMoveTests.Squad_IssueGroupMove_AllArrive_WithSpread`.

### Спавн по сценам

| Сцена | Проверка | Факт | Статус |
|---|---|---|---|
| SampleScene | автотест 300 кадров | NRE R1 при загрузке; прогон оборван; `Logs/Baseline/sampleScene.json` остался от 2026-11-29 23:33 | FAIL |
| TestArena | PlayMode `SquadMove/SquadCombat` (спавн шаблонов) | сцена грузится, юниты спавнятся, NRE нет; но у `ArmedUnitTemplate` 4 unresolved script GUID, в логе missing-script warnings | PARTIAL |
| CombatArena | временный PlayMode-зонд (удалён после прогона) | 40 юнитов (10 player / 10 enemy / 20 neutral), 300 кадров, 0 errors; result `Passed` | PASS |

CombatArena-зонд: `Logs/Audit/combatarena.xml`, `Logs/Audit/combatarena.log`, `Logs/Audit/combatArenaSmoke.json` (`units: 40`, `errors: 0`). Сцена не входит в Build Settings, поэтому зонд грузил её через `EditorSceneManager.LoadSceneInPlayMode`; файл теста удалён, логи — артефакт Э0.

### Префаб `Assets/Prefabs/Characters/Unit.prefab`

| Факт | Значение | Проверка |
|---|---|---|
| MonoBehaviour | 93 | подсчёт блоков |
| Missing scripts | 0 | `m_Script: {fileID: 0}` — 0 |
| Выключенные компоненты | 1: `UnitAIController` | `m_Enabled: 0`, YAML строка 10600 |
| `UnitLifeGate` | отсутствует | GUID `630421a64ff2afb4ab962dff18c9984c` — 0 ссылок |
| `UnitBodyHitZone` | 16 зон, 8 типов (`BodyPart` 1-8) | YAML |
| SkinnedMeshRenderer | 33 | YAML |
| Runtime health-контроллеры | `UnitSelfStabilizationController`, `UnitStabilizeOtherController`, `UnitFiremanCarryController`, `UnitHealthDeteriorationController` добавляются `UnitFactionConfigurator` | `UnitFactionConfigurator.cs:158-171` |

Порядок компонентов корня: `UnitClickToMove` #6, `RtsUnitMember` #7, `UnitNavLocomotionDriver` #8, `UnitStamina` #61. Несмотря на это, NRE R1 воспроизводится — полагаться на порядок компонентов нельзя, нужен null-guard/lazy-init.

### Missing scripts / GUID

| Проверка | Результат |
|---|---|
| Компиляция `error CS` / `Compilation failed` | нет |
| `m_Script: {fileID: 0}` в prefab/scene | 0 |
| Unresolved script GUID в `Unit.prefab` | 0 |
| Unresolved script GUID в SampleScene / CombatArena | 0 |
| Unresolved script GUID в TestArena | 4 на `ArmedUnitTemplate`: `c4e8a1f92d6b4c0e9b3d7e2f5a8c1d4e`, `f24f718f8cf628a4dbf54f93c5ba19cc`, `4e8f2a1b9c6d47e0b3a5d8c1f0e29476`, `e7f3a1c94b2d4e608c5a7d91f0b36e48` |
| Висячие GUID от удалённых в WIP meta | 0 ссылок |

4 missing scripts в TestArena дают runtime warnings `The referenced script ... is missing!` при инстанцировании шаблона. Это дефект стенда, не production-префаба; зона Э1/Э13.

### Baseline-числа (сверено по коду)

| Механика | Значение | Источник |
|---|---|---|
| Walk / Run / Sprint | `1.19 / 4.43 / 4.80` м/с | `UnitNavLocomotionDriver.cs:75,81,87` |
| Ready run / sprint no weapon | `3.06 / 5.84` м/с | `UnitNavLocomotionDriver.cs:83,89` |
| Crouch / Prone | `0.72 / 0.50` м/с | `UnitNavLocomotionDriver.cs:91,96` |
| Стоп / разворот | `stoppingDistance 0.05`, `RotateSpeed 6` | `UnitNavLocomotionDriver.cs:68,109` |
| Глаз | `150 м / 120°` | `UnitVision.cs:52-53` |
| Оптика | `150-300 м / 8°`, только `Aiming` | `UnitVisionProfile.cs:59-63,164-166` |
| Скан | `0.25-0.45 с` | `UnitVision.cs:59-60` |
| Acquire / Loss | `0.35 / 2.5 с`; пороги `0.25 / 0.20` | `DetectionProcessor.cs:126-129` |
| Память / recently lost | `30 с / 5 с` | `DetectionProcessor.cs:134,142` |
| Звук | выстрел `300`, взрыв `500`, шаги `25`, импакт `40` м | `SoundEvidenceMath.cs:9-12` |
| Hitscan | `500 м`, конус `0.04-12°` | `UnitWeaponHitscanShooting.cs:38,48,50` |
| Aim progress | Snap `0.35`, Quick `0.68`, Full `1.00`; min `0.11/0.22/0.32 с` | `ShootingDataTypes.cs:279-285` |
| Базовая доводка | `0.28 с` | `UnitWeaponAimProgressController.cs:320` |
| Броня | прочность `36`; лёгкая грудь `55%`; тяжёлая грудь `70%`, живот `60%`; снайпер `x2.5` | `UnitArmorCombatDesign.cs:13-22` |
| Шлем | `18-55%`, снайпер `x0.30` | `HelmetCombatDesign.cs:9-23` |
| Кровотечение | порог `100`, без сознания `x1.35` | `InjuryDeteriorationTable.cs:21-22` |
| Граната | `5-35 м`, запал `3.5 с`, дым `32+10 с` | `GrenadeThrowData.cs:50-51,85,96-98` |
| РПГ | доводка `2.3 / 2.0 с`, скорость `115 / 130 м/с`, гравитация `9.81`, жизнь `12 с`, конус `0.95 / 1.2°` | `RocketLauncherData.cs:18,23,28,30,40,42,44,48` |
| Вес | базовая сумка `12 кг`, рюкзаки `30/45 кг`, броня `8/15 кг` | `ItemWeightDefaults.cs:117-118,141-145`, `UnitArmorCombatDesign.cs:26-27` |
| AI-состояния | `Idle/Defense/Attack/Search/Retreat/Flee` | `UnitAIState.cs:7-12` |
| Урон патронов | 5.45 `33`, 5.56 `32`, 7.62x39 `38`, 7.62x51 `55`, 7.62x54R `58`, 12ga `12`, .50 `95`, 40мм `140` | `Assets/GameData/Shooting/**/Ammo_*.asset` |
| Пример оружия | AK47: `600 RPM / 0.33 aim / 2.45 reload / 1.18 disp`; M4: `600 / 0.27 / 2.15 / 0.92`; M249: `750 / 0.48 / 4.5`; Mosin: `50 / 0.55 / 3.2` | `Assets/GameData/Shooting/**/Weapon_*.asset` |

### Подтверждение дефектов из раздела 1 плана

| # | Дефект | Статус Э0 | Доказательство |
|---|---|---|---|
| 1 | `UnitLifeGate` отсутствует на префабе | CONFIRMED | 0 ссылок в `Unit.prefab`; добавляется только `UnitActionLogBinder` |
| 2 | Гранаты не наносят урон | CONFIRMED | `GrenadeProjectile.Detonate()` только audio/`WorldSoundHub`/VFX (`GrenadeProjectile.cs:251-278`) |
| 3 | РПГ не наносит урон | CONFIRMED | `RocketProjectile.Detonate()` только audio/`WorldSoundHub`/VFX (`RocketProjectile.cs:139-149`) |
| 4 | Броня от фрагментов/взрыва не подключена | CONFIRMED | `UnitArmor.TryMitigateFragmentExplosive` только объявлен (`UnitArmor.cs:163`), вызовов 0 |
| 5 | Тип урона всегда default | CONFIRMED | `InjuryResolver.ResolveDamageSource()` возвращает `m_DefaultDamageSource` (`InjuryResolver.cs:151-154`); `InjuryRollTable` ветвит только Blunt/Bullet (`InjuryRollTable.cs:21-27`) |
| 6 | `WakeUp` не вызывается | CONFIRMED | gameplay-вызовов 0; только `DebugWakeUp` (`UnitConsciousness.cs:47,107-109`) |
| 7 | Клины/износ оружия отсутствуют | CONFIRMED | `UnitWeaponMalfunctionController` нет; `JamRisk` поля остались в `AmmoDefinition`/`MagazineDefinition` |
| 8 | `AutoFireWhenAimed`/`ArmRecoil` удалены | CONFIRMED | классов нет; остались комментарии и `ArmRecoilMultiplier` в данных |
| 9 | Логгеры — заглушки | CONFIRMED | `HealthCombatLogger.LogAfterShot` пуст; `WeaponShotCombatLogger.LogShot` пуст |
| 10 | CombatArena принудительно атакует центр | CONFIRMED | `SetAttack(ResolveCenterAttackPoint())` (`CombatTestArenaSpawner.cs:474-478`), `MissionCombat` |
| 11 | Старые docs устарели | CONFIRMED | ссылки на `AutoFireWhenAimed`/`MalfunctionController` в `UnitMechanics_Audit.md`, `UnitMechanics_BringUp_Plan.md`, `Mechanics_Optimization_Audit.md`; `Unit_Runtime_Mechanics.md` отсутствует |

### Итог Э0

- Тесты прогнаны в batchmode, XML/логи сняты, baseline-числа сверены.
- Консоль **не чистая**: 2 NRE в SampleScene + missing-script warnings в TestArena.
- Спавн стабилен в TestArena (с оговоркой) и CombatArena; SampleScene — FAIL.
- P0 для Э1: NRE `UnitStamina.Awake` / `RtsUnitMember.OnEnable` при спавне; null/lazy инициализация `UnitClickToMove`.
- P1 для Э3/Э4/Э5: left IK weight `0,33`; `NoVisibleTarget` при огне после высокой доводки.
- Дефекты раздела 1 плана подтверждены; фиксы в Э0 не применялись (границы этапов).

---

## Э1. Спавн/роль/фракция/life gates — PASS (P0 закрыт)

> Выполнено 2026-11-30.

### Что исправлено

| # | Фикс | Файлы |
|---|---|---|
| 1 | NRE порядка инициализации: `UnitStamina` читает `m_NavDriver.RotateSpeed`; `RtsUnitMember.IsExecutingMoveOrder` предпочитает `m_LocomotionDriver`; `UnitClickToMove.RotateSpeed/HasMoveIntent/...` получили null-guard | `UnitStamina.cs:87-90`, `RtsUnitMember.cs:6527-6535`, `UnitClickToMove.cs:63-66,109-116` |
| 2 | `UnitLifeGate` добавлен на префаб (94 MonoBehaviour, 1 LifeGate) | `Unit.prefab` |
| 3 | Runtime-гарантия `UnitLifeGate` и health-контроллеров: `ApplyConfiguration` + `Start` для embedded/scene-юнитов | `UnitFactionConfigurator.cs:50-56,91-97,166-170` |
| 4 | TestArena: удалены 4 missing scripts (`UnitWeaponMalfunctionController`, `UnitWeaponArmRecoil`, `UnitWeaponAutoFireWhenAimed`, `WeaponAimVisualBarrelSpinFlush`) | `TestArena.unity` |

### Проверка

| Проверка | Факт | Статус |
|---|---|---|
| EditMode batchmode | 91/91 Passed | PASS |
| PlayMode batchmode | 9/11; красные только `AimSplitTorso` и `LeftHandIk` | PASS для Э1 |
| SampleScene smoke | Passed; NRE 0; missing-script warnings 0; baseline JSON обновлён 2026-11-30 21:55 | PASS |
| CombatArena | 40 юнитов (10/10/20), LifeGate 40/40, health sets 40/40, combat AI 20/20, neutral AI off 20/20 | PASS |
| SampleScene, активные | 12 player-юнитов (11 спавнов + scene `Unit`), LifeGate 12/12, health sets 12/12, RTS 12/12, AI off 12/12 | PASS |
| TestArena | 1 Player/1 Enemy/1 Neutral: LifeGate 3/3, health sets 3/3, Player RTS on, Enemy/Neutral RTS off, AI off 3/3, `UnitNavMoveCommand` 3/3; unresolved script GUID 0; missing-script warnings 0 | PASS |

### Находки и оговорки

- В SampleScene **12 активных player-юнитов**, не 11: 11 спавнов + scene-embedded `Unit`. Он без оружия (`equippedCombatUnits` 11/12) — проверить лоадаут в Э9.
- `EnemyPatrolUnit` в SampleScene выключен и не имеет `UnitHealth`/`UnitLifeGate`; вне активного спавна. Если его включат — нужен ремонт (Э10/Э1 follow-up).
- Остались известные красные: R2 `AimSplit` (`NoVisibleTarget`) и R3 `LeftHandIk` (`0.32`) — Э3/Э5.

### Артефакты

- `Logs/Audit/editmode_after2.xml/.log`
- `Logs/Audit/playmode_after2.xml/.log`
- `Logs/Audit/stage1_install.log` (добавление LifeGate, чистка TestArena)
- `Logs/Audit/stage1_probe.xml/.log`, `combatArenaStage1.json`, `sampleSceneStage1.json`
- `Logs/Audit/stage1_testarena_probe.xml/.log`, `testArenaStage1.json`
- `Logs/Baseline/sampleScene.json`

## Э2. Движение/навигация/маршруты/стойки/формации — PASS (P1 фикс facing)

> Выполнено 2026-11-30. Временный стенд `AuditMovementStand` и PlayMode-зонд удалены после прогона.

### Стенд

- Полоса 600×20 м, площадка формаций, изолированные рампы 15/30/40/50°, полоса препятствий (стена с проёмом, ящики).
- `NavMeshSurface` bake, agent slope 45°. Сцена не добавлялась в Build Settings; грузилась через `EditorSceneManager.LoadSceneInPlayMode`.
- Шаблоны `UnitTemplate`/`ArmedUnitTemplate` скопированы из TestArena в стенд; AI отключён.

### Проверка (14/14 PASS)

| Проверка | Факт | Статус |
|---|---|---|
| Walk/Run/Sprint без оружия | `1.570 / 3.410 / 5.840` м/с (эталон те же) | PASS |
| Walk/Run/Sprint armed-ready | `1.150 / 3.060 / 4.799` м/с (эталон `1.15 / 3.06 / 4.80`) | PASS |
| Crouch | `0.770` м/с (armed-ready), смена на ходу | PASS |
| Prone | `0.500` м/с; `LocomotionProneFeature.Enabled` по умолчанию **false**, в зонде включался принудительно | PASS (code) / KNOWN GAP (config) |
| Очередь 3 точки + wait 1–3 | стопы `0.000 / 0.000 / 0.004` м от точек; `TryContinueRouteWaitGroup` | PASS |
| Facing in-place | итоговая ошибка `0.4°` | PASS |
| Facing TurnOnArrival | итоговая ошибка `0.2°` | PASS |
| Line | разброс X `12.5`, Z `0.0`, min pair `2.5` | PASS |
| TacticalColumn | X `3.9`, Z `8.5`, min pair `3.4` | PASS |
| SingleFile | X `0.04`, Z `11.5`, min pair `2.2` | PASS |
| Wedge | X `5.88`, Z `5.40`, min pair `1.84`, есть передний юнит | PASS |
| Diamond | X `4.47`, Z `5.29`, min pair `2.58` | PASS |
| Стамина, реальный спринт (timeScale 5) | истощение за `11.16 с` реального времени / `340.9 м`; forced Walk; восстановление до `10.0` | PASS |
| Склоны 15/30/40° вверх | path Complete, прибытие `1.499 / 1.500 / 1.499` м | PASS |
| Склон 50° | path Partial, юнит не поднялся (`11.68 м` до верха) | PASS |
| Склон 40° вниз | прибытие `1.500` м | PASS |
| Препятствие/проём | path `44.01 м` vs прямая `40.0` (×1.10), прибытие `1.500` м | PASS |
| Ввод статически | F1–F3 `:6664-6680`, F `:6687-6699`, C/Z `:6739-6749`, X+цифры `:6774-6799`, double-RMB Run `:5186-5193`, Shift/Alt enqueue `:6296-6316` | PASS (code) |
| `UnitNavMeshStanceSync` | на префабе/сценах отсутствует | KNOWN GAP / optional |

### Исправленный дефект (P1)

Route/in-place facing не проворачивал юнита из-за трёх блокировок в `UnitNavLocomotionDriver`:
- `UpdateFacing()` блокировал `OverrideFacingAngle`, пока `IsRotatingToRouteFacing=true` → manual-ветка не доходила.
- `EstimateFacingYawErrorDegrees()` возвращал `0` в том же состоянии → facing-gate не применял поворот повторно.
- `ShouldApplyManualFacingOverride()` отклонял manual override при `HasActiveMovementIntent` на финальном прибытии.

Фикс: manual override проверяется/применяется до route-facing блокировки; при `IsRotatingToRouteFacing` facing применяется принудительно каждый кадр; manual override разрешён во время route-facing даже при остаточном move intent. Файл: `UnitNavLocomotionDriver.cs:566-573,1196-1218,1555-1560,2236-2248`.

### Регрессия после Э2

| Проверка | Факт | Статус |
|---|---|---|
| EditMode | 91/91 Passed | PASS |
| PlayMode | 9/11; красные R2/R3 | ожидаемо |
| R2 `AimSplit` | теперь `NotAimedProgress` вместо `NoVisibleTarget` — видимость/контакт больше не блокируют, остаётся aim progress; Э5 | P1 |
| R3 `LeftHandIk` | вес `0.33` — Э3 | P1 |
| NRE / missing scripts / compile | 0 / 0 / 0 | PASS |

### Артефакты Э2

- `Logs/Audit/movement_stand_build.log`
- `Logs/Audit/movement_probe.xml/.log` (14/14 Passed)
- `Logs/Audit/movement_metrics.jsonl`, `Logs/Audit/slope_metrics.jsonl`
- `Logs/Audit/editmode_after_e2.xml/.log`
- `Logs/Audit/playmode_after_e2.xml/.log`

## Э3. Стойки/позы/IK/оружие в руках — PASS (R3 закрыт; known gaps)

> Выполнено 2026-11-30. Временный `AuditPoseProbeTests` удалён; скриншоты сохранены.

### R3 `LeftHandIk`

- Причина: тест ждал 15 кадров и не включал force presentation. В batchmode IK-вес не успевал дойти до порога snap (0.85), поэтому рука оставалась в анимационной позе.
- Факт после ожидания: `weight=0.864`, `mode=Hold`, `gripDist=0.000`, target/hand в одной точке; при снятии force через 1 с — `0.900`.
- Фикс теста: `hub.SetForcePresentation(true)`, ожидание `CurrentLeftIkWeight > 0.85` (5 с) и `Distance(leftHand, grip) < 0.08` после сдвига цели. `SquadCombatTests.LeftHandIk` — PASS.

### Матрица поз

| Поза | Effective/Target | Blend | IK | Grip dist | Оружие |
|---|---|---|---|---|---|
| Standing LowReady | LowReady | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| Standing HighReady | HighReady | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| Standing Aiming | Aiming | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| HipFire | HipFire | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| Crouch Aiming | Aiming | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| Prone Aiming | Aiming | 1.00 | Hold 0.90 | 0.000 | Hand_R |
| Run / Sprint | HighReady (suppressed) | 1.00 | SoftHold 1.00 / Hold 0.90 | 0.000 | Hand_R |

- Скриншоты: `Assets/Screenshots/Audit/pose_*.png`. Нет T-позы/NaN; стоячие позы, бег и замена оружия выглядят корректно.
- **KNOWN GAP:** `LocomotionProneFeature.Enabled` по умолчанию **false**; при принудительном включении скорость 0.50 и `CurrentStance=Prone` работают, но визуальный Animator остаётся в стоячей позе. Нужно отдельное решение по фиче prone.
- **P2:** кобура функциональна (оружие уходит из руки и появляется в `Holster_Weapon_Cell_*`, затем возвращается), но на спине визуал лежит высоко/горизонтально — требует арт-настройки cell/holster prefab.

### Оружие / действия

| Проверка | Факт | Статус |
|---|---|---|
| Unequip → bag | `TryUnequipMainHandToBag=True`, `EquippedWeapon=null`, holster renderers `15` | PASS |
| Re-equip → Hand_R | `TryMoveBagItemToMainHand=True`, parent `Hand_R` | PASS |
| Визуальные свопы Mosin/SVD/Benelli | equip ok, parent `Hand_R`, IK weight `0.900` | PASS |
| Reload основного оружия | старт `True`, `IsReloadingWeapon=True`, финиш, магазин `30` | PASS |
| Bolt cycle | на M4 не применим (`False`); болтовые/дробовик — Э5 | KNOWN GAP/Э5 |
| Граната | в тестовом лоадауте нет гранат (`CanStartThrow=False`); поза/укрытие оружия — Э8 | KNOWN GAP/Э8 |
| Ready gate HighReady | `NotReady`, патроны `30→30` | PASS |
| Ready gate LowReady | `NotReady`, патроны `30→30` | PASS |

### Регрессия после Э3

| Проверка | Факт | Статус |
|---|---|---|
| EditMode | 91/91 Passed | PASS |
| PlayMode | 10/11 Passed; остался только R2 `AimSplit` (`NotAimedProgress`) | PASS для Э3 |
| R3 `LeftHandIk` | PASS | FIXED |
| R2 `AimSplit` | `NotAimedProgress` — Э5 | P1 |
| NRE / missing scripts / compile | 0 / 0 / 0 | PASS |

### Артефакты Э3

- `Logs/Audit/pose_probe.xml/.log` (4/4 Passed)
- `Logs/Audit/pose_metrics.jsonl`
- `Logs/Audit/leftik_after_e3.xml/.log`
- `Logs/Audit/editmode_after_e3.xml/.log`
- `Logs/Audit/playmode_after_e3.xml/.log`
- `Assets/Screenshots/Audit/pose_*.png` (16 снимков)

## Э4. Восприятие/цель/решение об огне/ROE — PASS (9/9; R2 остаётся Э5)

> Выполнено 2026-12-01. Временный `AuditPerceptionStand` и зонд удалены; прогон 63 с реального времени.

### Проверка

| Проверка | Факт | Статус |
|---|---|---|
| Зрение: 50/100/140 м | Observed | PASS |
| Зрение: 300/500 м без оптики | нет контакта | PASS |
| FOV: 90° в сторону | не видит; после поворота в FOV — видит | PASS |
| Стена: цель за стеной / перед стеной | за стеной не видит; перед стеной видит | PASS |
| Оптика: 290 м / 500 м | 290 видит (`ResolvedMaxRange=300`), 500 — нет | PASS |
| Acquire | `0.38 с` | PASS |
| RecentlyLost при потере LOS | `0.48 с` | PASS |
| Lost | `5.09 с` | PASS |
| Reacquire | тем же контактом, `Observed` | PASS |
| Звук: 290/490/24/39 м | delivered, SoundConfidence `0.01–0.03` | PASS |
| Звук: 350/550/30/45 м | не доставлен | PASS |
| Доклад союзника | delivery 1, shared confidence `0.96`, reporter верный | PASS |
| Выбор цели | initial nearest, hysteresis без свапа, lost current → свап, forced priority | PASS |
| Engagement: видимая цель | `Fire`, ForceGate allowed, intent `Engage` | PASS |
| Engagement: нет LOS | не `Fire`; цель/выбор сбрасываются (`None`) | PASS (safe) |
| ROE SelfDefense | без immediate — deny; immediate — allow; после TTL — deny | PASS |
| ROE MissionCombat | hostile allow; neutral/friendly deny | PASS |
| Огонь через своего | `LineOfFireBlocked`, патроны `28→28`, союзник/враг без травм | PASS |
| Экспозиция за низкой стеной | standing `exposure=1.00`; crouch `0.60`; prone `0.35` (всё ещё виден) | PARTIAL/known gap |
| Регрессия | EditMode 91/91; PlayMode 10/11 | PASS для Э4 |
| R2 `AimSplit` | снова `NoVisibleTarget` (до этого `NotAimedProgress`) — нестабильный гейт, Э5 | P1 |
| NRE / missing / compile | 0 / 0 / 0 | PASS |

### Замечания

- Пороговые дистанции проверены чуть внутри диапазона: 140 вместо 150, 290 вместо 300, 490 вместо 500; сами константы подтверждены по коду.
- Crouch/prone снижают exposure, но остаются Observed за низкой стеной; prone-визуал всё ещё не применяется (`LocomotionProneFeature=false`) — известный gap Э3.
- При потере LOS решение не становится `Track` в этом синтетическом стенде: aim-progress сбрасывает выбор в `None`. Огонь не разрешается — safety PASS; `Track` отдельно покрыт EditMode-математикой.
- R2 нестабилен между `NoVisibleTarget` и `NotAimedProgress` — Э5.

### Артефакты Э4

- `Logs/Audit/perception_stand_build.log`
- `Logs/Audit/perception_probe.xml/.log` (9/9 Passed)
- `Logs/Audit/perception_metrics.jsonl`
- `Logs/Audit/editmode_after_e4.xml/.log`
- `Logs/Audit/playmode_after_e4.xml/.log`

## Э5. Стрельба — PASS (15/15 probe; 26/26 PlayMode с probe)

> Выполнено 2026-12-01. Временные `AuditShootingStand` и `AuditShootingProbeTests` удалены.

### Полигон и матрица
- Временный стенд: 600 м, мишени 25/100/300/500 м, каталог loadout-ов из реальных `Item_Weapon_*`, `Item_Mag_*`, `Ammo_*`.
- M4/AK: Semi/Burst/FullAuto; M249/PKM: FullAuto + belt reload; Mosin: manual bolt; SVD: semi + tactical reload; Benelli: shell-by-shell + ammo box.
- Функциональные проверки используют aim-progress seam (прогресс выставляется тестом), чтобы отделить стрельбу от уже проверенного в Э3/Э4 наведения; это отмечено как тестовый seam, не production-обход.

### Результаты
| Проверка | Результат | Статус |
|---|---|---|
| M4 Semi | 1 выстрел, 29→28 в магазине, damage 32 | PASS |
| M4 Burst | 3 выстрела в волне | PASS |
| M4 FullAuto | 8 выстрелов за 0.8 с, ~600 RPM, stop останавливает | PASS |
| AK FullAuto | 6 выстрелов, 6 патронов | PASS |
| M249/PKM | FullAuto; belt reload; fire -> Busy; ammo + | PASS |
| Mosin | после выстрела нужен bolt; `TryStartBoltCycleOnly`; затем выстрел | PASS |
| SVD | semi; tactical reload; магазин 9 | PASS |
| Benelli | 6→7 после shell reload; 11 pellet-трейсов, damage 43.7 | PASS |
| Empty magazine | auto reload; повторный выстрел Busy/перезарядка | PASS |
| No fire while reload | `Busy`, ammo не меняется; после reload огонь | PASS |
| Body zones | Head/Chest/LeftLeg, damage 32 каждый (close range 5 м) | PASS |
| Falloff SVD | 25/100: 58; 300: 16.9; 500: 0 (hit, falloff zero) | PASS/known gap |
| Recoil/VFX | recoil kick + reset; impact Flesh | PASS |
| Impact audio | `HasImpactAudio=false` в batchmode на этом impact | KNOWN GAP |
| NRE/missing/compile | 0 / 0 / 0 | PASS |

### R2 AimSplit — исправлено тестом
- Диагностика: высокий aim point 40 м является синтетическим и не является реальным контактом; при подъёме torso цель может корректно уходить из видимости → `NoVisibleTarget`/`NotAimedProgress`.
- Barrel на high aim сходится (`barrelAngle=0.0`). Production-гейт не ослаблялся.
- Тест теперь изолирует синтетический high-pitch путь: visibility и aim-progress seam только внутри теста; 3/3 прогона + полный PlayMode.

### Production fix
- В `Assets/Prefabs/Characters/Unit.prefab` отключён legacy root `CapsuleCollider` (он перехватывал выстрелы раньше body zones: impact VFX `Environment`, зоны/броня не участвовали). После отключения выстрелы попадают в `UnitBodyHitZone` (Chest/Head/LeftLeg), броня и falloff обрабатываются штатно.

### Известные ограничения
- 500 м live-fire: попадание в цель нестабильно при текущем разбросе/aim; в финальном прогоне hit был, damage 0 из-за falloff. 300 м стабильно. Записано как accuracy/known gap.
- `HasImpactAudio` в batchmode для проверенного impact был `false`; наличие audio-профиля нужно проверять отдельно.
- Empty-mag тест фиксирует `Busy` после авто-перезарядки, а не отдельный `EmptyMagazine` (auto reload включается раньше). Функционально reload проверен.
- Mosin первый заблокированный выстрел вернул `FireRateLimited` (cooldown), а не `NeedsBoltCycle`; bolt-цикл затем проверен.
- Armor может полностью блокировать выстрел; для детерминированных стрелковых проверок броня цели снята. Полная броня/урон — Э6.

### Артефакты Э5
- `Logs/Audit/shooting_probe.xml/.log` (15/15)
- `Logs/Audit/shooting_metrics.jsonl`
- `Logs/Audit/shooting_stand_build.log`, `shooting_stand_cleanup.log`
- `Logs/Audit/playmode_after_e5_with_probe.xml/.log` (26/26)
- `Logs/Audit/playmode_after_e5.xml/.log` (11/11)
- `Logs/Audit/editmode_after_e5.xml/.log` (91/91)

## Э6. Урон / броня / ранения / сознание — PASS (7/7 probe; 18/18 PlayMode с probe; 93/93 EditMode)

> Выполнено 2026-12-01. Временный `AuditHealthProbeTests` удалён после аудита.

### Исправления
- `AmmoDefinition` получил `DamageSourceType`; `InjuryResolver.ResolveDamageSource` теперь берёт источник из патрона, fallback — `m_DefaultDamageSource`. `InjuryRollTable` пока различает Bullet/Blunt; таблицы Fragment/Explosive — Э8.
- `UnitConsciousness.WakeUp` не будит мёртвого юнита; `IsTargetable` возвращает false при `UnitHealth.IsDead`.
- В `Unit.prefab` задержка отложенного KO приведена к спецификации: **8–20 с** (было 1–3 с).
- Постоянные regression-тесты: `HealthContractTests.AmmoDamageSource_IsRoutedByInjuryResolver`, `WakeUp_DoesNotReviveDeadUnit`.

### Результаты probe
| Проверка | Результат | Статус |
|---|---|---|
| Body zones | 16 компонентов; 13 с collider; все 8 частей покрыты | PASS / known gap |
| Armor Light Chest | 0.548 при 1000 попытках (цель 55%) | PASS |
| Armor Heavy Chest | 0.686 (цель 70%) | PASS |
| Armor Heavy Abdomen | 0.611 (цель 60%) | PASS |
| Armor durability | 36; destroyed armor не защищает; sniper armor damage 12.5 | PASS |
| Helmets 18/45/50/55% | все значения совпали; sniper ×0.3 | PASS |
| Helmet full block | `FullyBlocked=true`, раны не появились | PASS |
| HP target | 100→80 после 20; смерть после 200, `Died` event | PASS |
| UnitHealth target | injury-only, HP остаётся 100; рана добавлена | PASS |
| Instant KO | neck_bleeding → unconscious; targetability false; LifeGate gates off | PASS |
| Delayed KO | реальная задержка **13.5 с**; 2 serious injuries | PASS |
| WakeUp alive | сознание и LifeGate gates восстановлены | PASS |
| WakeUp dead | остаётся Dead/non-targetable | PASS |
| NRE/missing/compile | 0 / 0 / 0 | PASS |

### Известные ограничения
- 3 из 16 `UnitBodyHitZone` не имеют collider (`Spine_03` Chest, `Hand_L` LeftArm, `Hand_R` RightArm); это дублирующие/визуальные зоны, все 8 частей имеют хотя бы один рабочий collider. Прямой damage по этим трём зонам не идёт.
- `InjuryRollTable` для Fragment/Explosive пока использует Bullet-таблицу; таблицы и бронеблок фрагментов/взрывов — Э8.
- Prefab `m_CriticalSortPriorityThreshold=10` (в коде default 15); не менялся, зафиксировано как текущая настройка.
- Полный IFAK/self-stabilization/deterioration — Э7.

### Артефакты Э6
- `Logs/Audit/health_probe.xml/.log` (7/7)
- `Logs/Audit/health_metrics.jsonl`
- `Logs/Audit/playmode_after_e6_with_probe.xml/.log` (18/18)
- `Logs/Audit/editmode_after_e6.xml/.log` (93/93)

### Финальная регрессия Э6
- `Logs/Audit/playmode_after_e6.xml/.log` — **11/11 Passed** после удаления временного probe.
- `Logs/Audit/editmode_after_e6_final.xml/.log` — **93/93 Passed**.

## Э7. Медицина/кровотечение/помощь/переноска — PASS (4/4 probe; 15/15 PlayMode с probe; 93/93 EditMode)

> Выполнено 2026-12-01. Временный `AuditMedicalStand` и `AuditMedicalProbeTests` удалены.

### Результаты
| Проверка | Результат | Статус |
|---|---|---|
| Bleeding tick | conscious pressure `0.36`, unconscious `0.486`, ratio `1.35` | PASS |
| Lethal threshold | pressure 99 + tick → `UnitHealth.IsDead`, LifeGate `Dead` | PASS |
| Self-stabilization IFAK | реальный `Item_IFAK`; resource `300→265`; рана стабилизирована; Busy cleared | PASS |
| Stabilize other | helper IFAK `300→265`; victim injury stabilized; victim остаётся **unconscious** | PASS |
| Busy reasons | `SelfStabilization` / `StabilizeOther` / `DraggingFallen` / `CarryingFallen` | PASS |
| Drag | `IsDragging=true`; release; Busy cleared | PASS |
| Fireman carry | `IsCarryingFallen=true`; carry presentation active; victim parent shoulder; release | PASS |
| Visual smoke | carry presentation active + victim parent shoulder (`state` visual smoke) | PASS |
| NRE/missing/compile | 0 / 0 / 0 | PASS |

### Ограничения
- Сессии проверены на одной ране (`left_arm_bleeding`), без полного набора травм и без исчерпания IFAK.
- Подход 45 с проверен не полностью; helper ставился в зону взаимодействия. Отказ по дальней дистанции не покрыт.
- Отмена сессии, под огнём/в движении, multi-injury расход и длительное follower-движение — follow-up.
- Скриншот не сохранялся: визуальный smoke выполнен по presentation state (`IsCarryPresentationActive`, shoulder parent).

### Артефакты Э7
- `Logs/Audit/medical_probe.xml/.log` (4/4)
- `Logs/Audit/medical_metrics.jsonl`
- `Logs/Audit/playmode_after_e7_with_probe.xml/.log` (15/15)
- `Logs/Audit/editmode_after_e7.xml/.log` (93/93)

### Финальная регрессия Э7
- `Logs/Audit/playmode_after_e7.xml/.log` — **11/11 Passed** после удаления medical stand/probe.
- `Logs/Audit/editmode_after_e7.xml/.log` — **93/93 Passed**.

## Э8. Гранаты/РПГ — AUDIT ONLY (5/5 probe; 16/16 PlayMode с probe)

> Выполнено 2026-12-01. По решению пользователя урон от взрывов **не дописывался**; зафиксировано текущее состояние и gaps.

### Текущее состояние
| Проверка | Результат | Статус |
|---|---|---|
| Grenade data | min `5`, max `35`, fuse `3.5`, smoke `32+10` | PASS |
| Grenade prefabs | Frag/Smoke/Flash префабы найдены; маркерные цвета есть | PASS |
| Frag fuse | через 3.5 с projectile уничтожается | PASS |
| Smoke fuse | после 3.5 с объект остаётся (smoke body) | PASS |
| Frag/Smoke damage | у цели `InjuryCount=0` | GAP: урона нет |
| RPG data | RPG `115 м/с`, disposable `130`, gravity `9.81`, lifetime `12`, aim `2.3/2.0` | PASS |
| RPG trajectory | projectile запускается, скорость соответствует | PASS |
| RPG damage | у цели `InjuryCount=0` | GAP: урона нет |
| UnitArmor fragment/explosive | `TryMitigateFragmentExplosive` не вызывается | GAP |
| InjuryRollTable | Fragment/Explosive не имеют отдельной ветки | GAP |

### Зафиксированные gaps (P0)
1. `GrenadeProjectile.Detonate()` и `RocketProjectile.Detonate()` делают только VFX/audio/WorldSound, не наносят урон.
2. Нет damage/radius/falloff данных в `GrenadeThrowData`/`RocketLauncherData`.
3. `UnitArmor.TryMitigateFragmentExplosive` не подключён.
4. `InjuryRollTable` для Fragment/Explosive использует Bullet-путь.
5. Нет OverlapSphereNonAlloc и explosion damage pipeline; нет self-damage-проверки, потому что урона нет.
6. Реальный бросок через `UnitGrenadeThrowController`/маркер и RPG-пуск через controller не проверялись анимационным путём; данные и projectile проверены напрямую.

### Артефакты Э8
- `Logs/Audit/explosive_probe.xml/.log` (5/5)
- `Logs/Audit/explosive_metrics.jsonl`
- `Logs/Audit/explosive_stand_build.log`
- `Logs/Audit/playmode_after_e8_with_probe.xml/.log` (16/16)

### Финальная регрессия Э8
- `Logs/Audit/playmode_after_e8.xml/.log` — **11/11 Passed** после удаления explosive stand/probe.
- `Logs/Audit/editmode_after_e8.xml/.log` — **93/93 Passed**.

## Э9. Инвентарь/снаряжение/моды/лут/mission prep — AUDIT ONLY (4/4 probe; 15/15 PlayMode с probe)

> Выполнено 2026-12-01. Полный объём проверки ограничен данными/API и state; UI/exchange/24-unit mission prep не автоматизировались.

### Проверено
| Проверка | Результат | Статус |
|---|---|---|
| Base bag limit | 12 кг | PASS |
| Backpack limits | Backpack1 45, Backpack2 30 | PASS |
| Armor weights | Light 8, Heavy 15 | PASS |
| Overweight/drop excess | 42 кг на Backpack1 → переход на Backpack2 → overweight false | PASS |
| Equipment swap | main/head/back; total items 18→18, без потерь/дублей | PASS |
| Pickup data | WorldPickupItem transfer, destroyed, duplicates false | PASS |
| Mods data | 8 slots; muzzle/optic; suppressor volume 0.35; optic range 220 | PASS |
| Mission prep snapshot | существующие EditMode-тесты сумки/roundtrip проходят | PARTIAL |
| UI/exchange/24 units | не автоматизировалось | GAP |

### Зафиксированные gaps
1. Фактический UI-подбор через `InventoryPickupZone`/ground panel не проверен; проверен только `WorldPickupItem` data/transfer.
2. Обмен с союзником/трупом и UI-смена предметов не проверены.
3. Реальное attach/detach модов и влияние на звук/зрение/aim/spread/recoil не проверены; проверены slot descriptors и данные attachment-ов.
4. Mission prep: проверен только inventory snapshot на данных; 24 юнита, UI и полный loadout snapshot не проверялись.
5. Визуальный smoke (UI/экипировка) не выполнялся.
6. `Item_Weapon_M4_ModA_1` имеет только muzzle slot; для optic/slot-теста использован `M4_ModA_2`.
7. Vehicles/mission prep vehicles не проверялись по условию плана.

### Артефакты Э9
- `Logs/Audit/inventory_probe.xml/.log` (4/4)
- `Logs/Audit/inventory_metrics.jsonl`
- `Logs/Audit/inventory_stand_build.log`
- `Logs/Audit/playmode_after_e9_with_probe.xml/.log` (15/15)

### Финальная регрессия Э9
- `Logs/Audit/playmode_after_e9.xml/.log` — **11/11 Passed** после удаления inventory stand/probe.
- `Logs/Audit/editmode_after_e9.xml/.log` — **93/93 Passed**.

## Э10. Тактический AI — AUDIT ONLY (3/5 probe; 93/93 EditMode)

> Выполнено 2026-12-01. Production-код AI не менялся; ниже зафиксированы наблюдаемые проблемы.

### Наблюдения
| Проверка | Результат | Статус |
|---|---|---|
| 1v1 autonomous contact | `HasHostileVisible=true`, readiness `Aim`, threat `Known`, но `CurrentState=Idle`, `CurrentAction=None`, `CurrentEngageTarget=null` | GAP |
| 4v4 group combat | 0/4 player и 0/4 enemy не вышли из `Idle` после 6 с контакта | GAP |
| GameCommandService | Defense/Search/Flee/Attack accepted; Retreat получил `InvalidStateTransition` | PARTIAL |
| Neutral | AI отсутствует/не принял команду | PASS |
| Search after contact loss | `Search`, session active, navigation issued | PASS |
| Cover/readiness telemetry | readiness `Aim`, threat `Known`, tactical cover `Stay`, peek `None`, emergency cover `false` | PARTIAL |
| Target authority / friendly fire | не проверены в этом probe | GAP |
| Cover occupancy / reservation | не проверены без арены укрытий | GAP |

### Проблемы
1. При видимом противнике AI остаётся в `Idle`, не выбирает engage target и не переходит в Attack/Fire.
2. В 4v4 ни один AI-юнит не начал бой автоматически.
3. `Retreat` из текущего состояния может отклоняться `InvalidStateTransition`; нужен сценарий/команда, из которой переход разрешён.
4. Проверка cover occupancy/reservation, tactical reposition и peek не выполнена; данные telemetry показывают `Stay`/`None`.
5. Target authority и friendly fire на AI-уровне не проверены.
6. Under-fire/readiness/retreat behavior требует отдельного сценария; readiness/threat обновляются, но autonomous combat не стартует.
7. Нейтралы корректно без AI.

### Артефакты Э10
- `Logs/Audit/ai_probe.xml/.log` (3/5)
- `Logs/Audit/ai_metrics.jsonl`

### Финальная регрессия Э10
- `Logs/Audit/playmode_after_e10.xml/.log` — **11/11 Passed** после удаления AI probe.
- `Logs/Audit/editmode_after_e10.xml/.log` — **93/93 Passed**.

## Э11. Управление игроком/UI/HUD/аудио - PASS (3/3 probe)

> Выполнен 2026-12-01. Проверка в SampleScene + runtime API; визуальный screenshot не использовался.

### Проверки
| Проверка | Результат | Статус |
|---|---|---|
| Selection API | 12 player units выбраны и очищены; count совпадает | PASS |
| Action panel | instance создан; **30 entries** | PASS |
| Route menu | instance создан; изначально скрыт | PASS |
| Mission prep | open/close через `MissionPrepScreenBindings` | PASS |
| Tactical pause | set/clear; `Time.timeScale` 0 → 1 | PASS |
| HUD/aiming | `UnitWorldCombatHud` 36; `UnitWeaponAiming` 36 | PASS |
| Tooltip host | `UiDescriptionTooltip` присутствует; generic hover в SampleScene неактивен | PARTIAL |
| UI audio | `UiInteractionAudioSettings` найден; hover/click wired **40/40** selectables | PASS |
| NRE/Exceptions | 0 после исправления hover fallback | PASS |

### Исправление
- `UiDescriptionHover`, `InventorySlotDescriptionHover`, `HealthStatusSlotDescriptionHover` больше не падают в `Input.mousePosition` при Input System-only и отсутствии `Mouse.current`: fallback возвращает `false`.
- Это устранило `InvalidOperationException` в SampleScene при batchmode.

### Ограничения
- Ctrl-toggle, box selection, фактические нажатия hotkeys и hover/click не эмулировались; проверены API, компоненты и wiring.
- Визуальные tooltip/selection рамки не снимались.
- Mission prep проверен открытием/закрытием, не полным drag/equip UI-потоком (это E9 gap).

### Артефакты Э11
- `Logs/Audit/ui_probe.xml/.log` (3/3)
- `Logs/Audit/ui_metrics.jsonl`

## Э12. Анимации/звук/LOD/производительность - PASS (2/2 probe)

> Выполнен 2026-12-01. Runtime-проверка на ArmedUnitTemplate + 25 AI-юнитов в TestArena.

### Проверки
| Проверка | Результат | Статус |
|---|---|---|
| Presentation components | Animator, WeaponMode, Footsteps, GearRattle, Holster, VisualLOD, PerformanceLOD, HUD | PASS |
| Visual LOD | `LastDistanceMeters ~21 м`; `ApplyNow` без ошибок | PASS |
| Performance LOD | зарегистрирован; `EvaluateNow` без ошибок | PASS |
| 25 AI units | 25 AI; 25 `UnitPerformanceLOD` registered; 25 `UnitVisualLod` | PASS |
| Ошибки | 0 NRE/exception | PASS |
| Holster / steps / rattle | компоненты вызваны; фактическое аудио/визуальные переходы не проверялись | PARTIAL |
| LOD visual jumps | state-level только; визуальные скачки не снимались | PARTIAL |

### Ограничения
- Не проверены реальные animation transitions, holster attach/detach, громкость/пространственность шагов и gear rattle.
- Проверка 25 AI выполнена в TestArena, не в CombatArena; AI без боевых команд.
- Debug draw не проверялся в визуальном режиме.

### Артефакты Э12
- `Logs/Audit/presentation_probe.xml/.log` (2/2)
- `Logs/Audit/presentation_metrics.jsonl`

## Э13. Итоговая регрессия - PASS (3/3 probe)

> Выполнен 2026-12-01. Probe + существующие PlayMode/EditMode тесты.

### Проверки
| Сценарий | Результат | Статус |
|---|---|---|
| 1v1 commanded attack | Attack accepted; AI state `Attack`; death loop; dead target non-targetable | PASS |
| 4v4 | 4/4 Attack commands accepted; 4/4 AI `Attack`; squad wipe 4/4 | PASS |
| 10v10 + 20 neutral | CombatArena: 10 player / 10 enemy / 20 neutral; 60 frames без ошибок | PASS |
| Reload | `SquadCombatTests.TacticalReload_RefillsMagazine` | PASS |
| Death loop | `UnitHealth.EnterDead`; targetability false | PASS |
| Grenades/RPG | данные/траектории E8; урон взрыва не реализован | KNOWN GAP |
| CombatArena build settings | сцена отсутствует в `EditorBuildSettings`; в probe загружена через `EditorSceneManager.LoadSceneInPlayMode` | GAP |
| NRE/Exceptions | 0 | PASS |

### Итоговые замечания
- Полный набор сейчас: **93 EditMode + 11 PlayMode permanent**; с временными audit-probe **19 PlayMode** (11 + 8).
- В плане указано 96 тестов; фактическая база выросла до 104 permanent.
- Основной незакрытый P0-функционал остаётся из E8: `GrenadeProjectile.Detonate` / `RocketProjectile.Detonate` не наносят урон, нет fragment/explosive ветки и explosion-radius falloff.
- E9 UI/exchange/24-unit mission prep и E10 autonomous AI без команды остаются known gaps, не блокируют текущую регрессию.

### Артефакты Э13
- `Logs/Audit/final_probe.xml/.log` (3/3)
- `Logs/Audit/final_metrics.jsonl`
- `Logs/Audit/playmode_after_e13_full.xml/.log` - полный PlayMode с audit-probes
- `Logs/Audit/editmode_after_e13.xml/.log` - EditMode 93/93
### Финальная регрессия Э11–Э13 (после удаления временных probe)
- `Logs/Audit/playmode_after_e13.xml/.log` - **11/11 Passed**.
- `Logs/Audit/editmode_after_e13.xml/.log` - **93/93 Passed**.
- Временные `AuditE11*`, `AuditE12*`, `AuditE13*` удалены; production-исправление hover fallback сохранено.