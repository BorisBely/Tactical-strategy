# Cover Standing Hide + Overhead — этап M: импорт клипа и замеры позы

**Дата:** 2026-12-28
**Ветка / HEAD:** `main` / `10388980` (+ этот пакет доков; лок heavy снят)
**План:** `_Docs/plans/Cover_StandingHide_Overhead_Plan_2026-12-28.md` §5 (этап M)
**Статус:** этап M выполнен; **реализация этапов A–E не начата — остановка на утверждение владельцем** (шлюз §5.5).

## Что проверялось

- Импорт в Unity `Assets/Animations/New/Crouch_WeaponHold_Overhead.anim` (`guid: da7eecaa85ed4963ad92b908fd8790ae`) и фактические данные клипа.
- Замеры позы клипа на юните (`ArmedUnitTemplate` из `TestArena`, `Item_Weapon_M4_ModA_1`, корень `(0,0,0)`, `UnitAnimController`, 11 слоёв) во временном PlayMode-харнессе, не меняющем активный путь: клип проигран через `AnimatorOverrideController` в слое `CoverHide` (индекс 8), состояние `Crouch_Hide`, вес 1.00; база вес 1.00, `Stance=1`, `WeaponHold`/`CoverHideArms` — 0, игровые драйверы (`UnitAIController`, `AnimatorHandIk`, `UnitWeaponReadyHandsLayer`, `UnitEquippedWeaponPose`, `UnitAnimatorWeaponMode`, `UnitAnimatorStance`, `UnitSpineHorizontalAim`, `UnitSpineLean`, `UnitWeaponAiming`, `UnitNavLocomotionDriver`, `UnitClickToMove`, `NavMeshAgent`) отключены.
- Методика: 10×`Animator.Update(0.05)` на успокоение, затем 41 замер × `0.05 с` = полный цикл 2.0 с; высоты — локально от корня юнита (земля `y=0`).
- Временный харнесс `Assets/_Tests/PlayMode/CoverOverheadStageMMeasurementPlayModeTests.cs` в коммит не входит и после замеров удалён; активный путь, аниматор, сцены, тесты и существующие доки не менялись.

## 1. Импорт и данные клипа (Unity 6000.5.7f1)

Лог импорта: `Importing 'GUID: da7eecaa85ed4963ad92b908fd8790ae - Path: Assets/Animations/New/Crouch_WeaponHold_Overhead.anim' with importer (NativeFormatImporter)`; ошибок/warnings импорта по клипу в логе нет, `AssetDatabase.LoadAssetAtPath` вернул клип.

| Параметр | Значение |
|---|---|
| `name` | `Crouch_WeaponHold_Overhead` |
| Длительность / fps | `2.0000 с` / `30.000` |
| Loop | `isLooping=True`, `wrapMode=Loop`, `settings.loopTime=True`, `startTime=0`, `stopTime=2.0`, `cycleOffset=0` |
| Тип | `humanMotion=True`, `legacy=False`, `empty=False` |
| События | `0` |
| Root | `hasGenericRootTransform=False`, `hasMotionFloatCurves=False`, `hasMotionCurves=False`, `hasRootCurves=True` (humanoid `RootQ`/`RootT` в составе 130 каналов) |
| Доп. настройки | `heightFromFeet=False`, `keepOriginalPositionXZ=True` |
| Кривые | `floatBindings=130`, `uniqueBindings=130`, **`duplicateBindings=0`**, `animatorBindings=130` (humanoid-мышцы), `objectRefBindings=0`, `nullCurves=0`, `totalKeys=3190` |

**Про «дубли 130 каналов» из плана:** дублей нет. В YAML две секции — `m_FloatCurves` (130 уникальных кривых) и `m_EditorCurves` (130 уникальных, стандартная редакторская копия; у `Crouch_Hide.anim` так же). Unity импортирует 130 уникальных биндингов без дублей; чистить нечего, риск снят.

## 2. Замеры позы (Crouch_WeaponHold_Overhead, полный цикл 2.0 с)

Проверка применения: `stateOk=True`, `playingClip=Crouch_WeaponHold_Overhead`, `clipWeight=1.00`, `hideLayerWeight=1.00`, `baseLayerWeight=1.00`.

| Метрика | min / mean / max, м |
|---|---|
| Ствол (`muzzleY`) | 1.281 / 1.284 / 1.286 |
| Запас ствола над укрытием 1.25 (`muzzleY − 1.25`) | **0.031 / 0.034 / 0.036** |
| Прицел (`sightY`) | 1.330–1.332 |
| Верх тела (hit zones, max) | 1.372–1.373 |
| `Hand_R` | 1.230–1.232 |
| `Hand_L` | 1.211–1.214 |
| `muzzleLocal.x` | −0.018 |
| `muzzleLocal.y` | 1.281–1.286 |
| `muzzleLocal.z` (вынос вперёд) | 0.949 / 0.951 / 0.952 |
| `eyeY` (`UnitObservationSource`, фикс.) | 1.600 |

Верх по зонам тела (max за цикл): `RightArm=1.373`, `LeftArm=1.372`, `Head=1.126`, `Chest=1.082`, `Neck=1.026`, `Abdomen=0.939`, `LeftLeg=0.530`, `RightLeg=0.373`. Над верхом укрытия 1.25 выступают только руки/оружие — на `0.123 м` (1.373); голова (1.126) ниже верха. Разброс по циклу мал (ствол ±0.003 м, верх ±0.001 м) — поза стабильна.

**Сравнение с ориентирами (baseline-прогон `TestResults/gate/20261228-221857`):** `Crouch_Aiming` — ствол 0.835; `Crouch_Overhead` — 0.845–0.849 (mean 0.847); `Stand_Aiming` — 1.394. Новая поза выше присед-aiming на ~0.45 м, но ниже, чем нужно для 1.25 + 0.08.

## 3. Шлюз этапа M — вывод

- Ориентир плана §3.3/§7: ствол выше `1.25 + 0.08 = 1.33 м`. Факт: `1.281–1.286 м` (mean `1.284`), запас `0.031–0.036 м` — **ориентир 0.08 не выполнен**, дефицит `0.046 м` по среднему и `0.049 м` по минимуму (`clearanceOverGate(min) = −0.049`).
- Прицел (`1.331 м`) оказывается чуть выше 1.33, но критерий в контракте считается по стволу (`ArenaCoverSpec`/`FireClearanceMeters`).
- Выступание: руки/оружие над укрытием `0.123 м` (верх `1.373`), голова и торс ниже верха 1.25; юнит не полностью скрыт в этой позе (в отличие от обычного `Hide` по `ADR-0025`).
- **Решение владельца (стоп):** принять запас `~0.034 м` как достаточный или скорректировать клип/подход (поднять ствол минимум до `1.33`, т.е. ~`+0.05 м`, или пересмотреть высоту/схему) и повторить этап M. **До решения реализацию A–E не начинать.**

## 4. Проверки и артефакты

- `Tools/gate.ps1 -PlayModeOnly -Filter "CoverOverheadStageMMeasurement"` → `TestResults/gate/20261228-221755`: PlayMode **1/1 passed**, 0 failed/skipped, result `Passed` (6.018 с); строки `[OverheadMeasure]` — в `playmode.log`.
- Baseline-проверка среды: `Tools/gate.ps1 -PlayModeOnly -Filter "CoverPoseMeasurementPlayModeTests"` → `TestResults/gate/20261228-221857`: PlayMode **2/2 passed** (Long 2, 3.502 с); значения совпали с `ArenaCoverSpec` (`Crouch_Aiming` 0.835, `Crouch_Hide` 0.204, `Stand_Aiming` 1.394).
- История: первая попытка `TestResults/gate/20261228-221712` — ошибка компиляции временного харнесса (`CS1061 AnimationClipSettings.sampleRate`, убрано), тестов 0; исправлено и перезапущено.
- Heavy-лок `D:\UnityProjects\.opencode-lock\owner.json` взят перед прогоном и удалён после; Editor был закрыт, прогоны последовательные.
- `Tools/check-docs.ps1` — результат в журнале; полный/quick gate не запускались (только targeted).

## 5. Ограничения / не проверено

- Замер изолированный (харнесс, без активного пути): IK/aim/WeaponHold/HighReady и бой не запускались; видимость/поражаемость и поведение в бою не проверялись.
- Ручная визуальная приёмка позы владельцем не выполнялась (нужна после решения/подключения в этапах B–C).
- План не реализован: низкое укрытие, станции/кнопка-переключатель, тесты и ADR — на этапах A–E после утверждения.
