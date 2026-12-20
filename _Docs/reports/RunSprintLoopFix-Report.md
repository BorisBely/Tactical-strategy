# Отчёт: Run/Sprint — петли анимаций, слои Animator и IK

**Дата:** 2026-12-18  
**План:** `_Docs/plans/archive/RunSprint_Loop_Animator_Fix_Plan_2026-12-17.md`  
**Ревью:** `_Docs/reviews/RunSprintLoopFix-review.md`  
**Коммит:** `47ad3e38` (merge с `origin/main`, см. `_Docs/SESSION_LOG.md`)

## 1. Итог

Пакет выполнен по плану: убрана порча правой руки (незамкнутые рампы в `Run_F` и `SprintFwdLoop`), руки/ключицы переведены в константную позу переноски `Walk_F_Loop` (оружие в руках, без размаха), торс/голова приведены в согласованные пороги, устранены LOD-дефекты слоёв `Aim_Point_U90-D90`/`AimPitchTorso` и Sprint-IK, `Magazine_Loading_Hands.defaultWeight` снят в 0. Добавлено 8 автотестов (5 EditMode + 3 PlayMode); финальный полный gate зелёный, перф-бриф `hot` снят (baseline HEAD → after, разница в пределах шума), замечания независимого ревью закрыты.

## 2. Красные прогоны (до фиксов, финальные версии тестов)

| Прогон | Результат | Артефакт |
|---|---|---|
| EditMode `RunSprintClipAuditTests` (финальная версия, клипы HEAD) | 5/5 Failed | `TestResults/gate/red-run-sprint-audit-final/out.xml` |
| PlayMode `RunSprintLayerProbePlayModeTests` (финальная версия, runtime HEAD) | 3/3 Failed | `TestResults/gate/red-run-sprint-probe-final/out.xml` |

Причины падений (подтверждены ассертами):
- `AllCurvesExceptRootForward_AreCyclic`: `Right Arm Down-Up` seam jump 0.325 (Run) / 0.344 (Sprint), `Right Arm Front-Back` 0.108 / 0.141, `Right Hand IK T/Q` до 0.129, `RootT.x` 0.645 (Sprint), хвостовые дрейфы ног/кистей.
- `CyclicCurves_HaveNoTangentKinksOrSeamBreaks`: изломы наклона ключиц 4.0–4.6/с (Run), 9.8–10.8/с (Sprint), разрыв на стыке петли 6.4–7.4/с.
- `TorsoHeadAndShoulders_StayWithinAmplitudeThresholds`: Run боковой наклон до -0.503 (односторонний), twist ±0.81, голова 0.226; Sprint Spine LR ±0.196, голова 0.699, шея 0.286.
- `ArmsHoldCarryPose_AreConstantAndMatchWalkReference`: плечи Run range 0.809/0.796, Sprint 0.832/0.802; Sprint левая рука машет (Arm FB 0.05..0.86), кисти/пальцы Sprint не совпадают с Walk.
- `LoopSeam_SampledBonePoses_DoNotJump` (Hand_R, Hand_L, Head, Spine_03 относительно Hips, порог 1.5×): скачок поворота `SprintFwdLoop Hand_R` 18.77° > 14.26° и др.
- `Near_SteadyState_ClearsOverrideLayers_AndSprintUsesLeftIkFull`: `Sprint_NotReady_Near: hand IK mode Hold, expected SoftHold`.
- `NormalAndFar_HipFireToRun_ClearsOverrideLayers`: `Sprint_HipFire_Normal: hand IK mode Hold, expected SoftHold`.
- `VeryFar_HipFireToRun_DoesNotLeaveAimLayerActive`: `Run_HipFire_VeryFar: layer[1] Aim_Point_U90-D90 weight 1.000 must be 0 in Run/Sprint`.

Более ранние красные прогоны `red-run-sprint-audit`/`red-run-sprint-probe` сняты на первых версиях тестов (до усиления порогов/набора костей) и заменены финальными.

## 3. Что изменено

### 3.1. Runtime (hot path, O(1), без новых Update/аллокаций)

- `Assets/_Scripts/Inventory/UnitWeaponAiming.cs`: `FadeStationaryAimOverlay()` больше не выходит по `IsMovingForAimOverlay()`/`IsPoseBlendAnimating` для `NotReady`/fast-lock; добавлен `ShouldForceAimLayerOff()` (`m_ReadyHands.IsFastMoveReadyLocked || IsRunOrSprintMoveNow() || ResolveAimPointPose() == NotReady`). Веса `Aim_Point_U90-D90` и `AimPitchTorso` гаснут каждый кадр (шаг `dt/0.08`) до гейта `hub.TryBeginAim()`, т.е. на всех LOD, включая VeryFar, где aim-evaluation не запускается. Reload/throw/rocket по-прежнему удерживают слой (`ShouldHoldAimLayerForAction`). В покое при нулевых весах — ранний выход без записей в Animator.
- `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`: `MarkAimPresentationDirty()` в `BeginFastMoveReadySuppression` и `EndFastMoveReadySuppression` — переход из/в fast-move сразу помечает Aim/Weapon dirty для `UnitPresentationHub`.
- `Assets/_Scripts/Inventory/AnimatorHandIk.cs`: `Running = IsRunningNow() || IsSprintingNow()` — Sprint идёт в `SoftHold` с `RunLeft = 1.0`, `RunRight = 0` (левая рука на цевье 1.0 в обоих режимах, как решил владелец).
- `Assets/Animations/UnitAnimController.controller`: `Magazine_Loading_Hands.defaultWeight: 1 → 0`.

### 3.2. Клипы (Editor-скрипт + применённый результат)

- `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs` (меню `Polygone/Animation/Rework Run-Sprint Loop Clips`, batch `RunSprintLoopClipRework.ReworkBatch`): идемпотентная переработка muscle-кривых через `AnimationUtility.GetCurveBindings/GetEditorCurve/SetEditorCurve`; синхронно обновлены `m_FloatCurves` и `m_EditorCurves` (проверено: значения совпадают).
- Применено к `Assets/Animations/Rifle/Stand/Run_F.anim` и `Assets/Animations/Rifle/Stand/SprintFwdLoop.anim`:
  - руки/предплечья/кисти/пальцы/ключицы — константы позы переноски `Walk_F_Loop`/`Rifle Idle`; `RightHandT/Q` — константы Walk; `LeftHandT/Q` замкнуты;
  - торс/голова: Run — боковой наклон центрирован и масштабирован, twist уменьшен; Sprint — Spine Left-Right уменьшен, Chest/UpperChest остались 0; Head/Neck Turn центрированы и уменьшены;
  - `RootT.x` обнулён (боковой дрейф root motion); `RootT.y`, `RootQ`, ноги, foot/hand IK закрыты по петле и пересчитаны на периодические C1-наклоны (центральные разности); `RootT.z`, длительности, `m_SampleRate=30`, `m_LoopTime=1`, события `Footstep`, GUID/имена не тронуты;
  - форма ключей: новые `Keyframe(time, value, inTangent, outTangent)` без унаследованного `tangentMode` (иначе Unity пересчитывала наклоны как auto — ловушка записана в `_Docs/TROUBLESHOOTING.md`).

Метрики до/после (30 fps ключи, 121 сэмпл/цикл; «сумма» = Spine+Chest+UpperChest):

| Метрика | Run_F до | Run_F после | Sprint до | Sprint после |
|---|---|---|---|---|
| Боковой наклон, сумма (min..max) | -0.503..+0.104, mean -0.201 | -0.199..+0.200, mean -0.001 | Spine -0.189..+0.196, mean 0.007 | -0.090..+0.087, mean 0.000 |
| Скручивание, сумма (min..max) | -0.810..+0.674 | -0.405..+0.420 | -0.058..+0.118 | -0.058..+0.118 |
| Head Turn, диапазон | 0.226 | 0.130 | 0.699 | 0.130 |
| Neck Turn, диапазон | 0.049 | 0.049 | 0.286 | 0.130 |
| Плечи Front-Back, диапазон L/R | 0.809 / 0.796 | 0 / 0 | 0.832 / 0.802 | 0 / 0 |
| Right Arm Down-Up, скачок на стыке | 0.325 | 0 | 0.344 | 0 |
| Right Arm Front-Back, скачок на стыке | 0.108 | 0 | 0.141 | 0 |
| `RootT.x` (min..max) | -0.004..0.059 | 0..0 | -0.646..-0.002 | 0..0 |
| Изломы наклона на ключах (макс) | 4.0–10.8/с | 0.000/с | 4.0–10.8/с | 0.000/с |
| Разрыв наклона на стыке петли (макс) | 6.4/с | 0.000/с | 7.4/с | 0.000/с |

## 4. Diff тестов

- Добавлено: `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs` (5 тестов: цикличность; C1/стык; амплитуды торса/головы/плеч; поза переноски рук; `SampleAnimation`-непрерывность стыка `Hand_R`/`Hand_L`/`Head`/`Spine_03` относительно `Hips` + поворот `Hips` относительно корня, порог шага на стыке ≤ 1.5× максимального внутрициклового шага), `Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs` (3 теста: Near — Run/Sprint из `NotReady`/`HipFire`; Normal+Far — HipFire→Run/Sprint; VeryFar — HipFire→Run/Sprint; в каждом: веса всех 9 слоёв и base weight 1 при допуске 0.001, base state без перехода, `AnimatorHandIk` режим `SoftHold`, `LeftIkIntent=WeaponHold`, `RightIkIntent=MovementRelaxation`, левая IK target 1.0/current ≥0.95, правая 0).
- Изменено/удалено существующих тестов: нет.

## 5. Доказательства по AC

| AC | Доказательство |
|---|---|
| AC-1.1 (красные тесты) | `TestResults/gate/red-run-sprint-audit-final/out.xml` (5/5 Failed), `TestResults/gate/red-run-sprint-probe-final/out.xml` (3/3 Failed) |
| AC-2.1 (runtime слои/IK) | `TestResults/gate/p2-run-sprint-probe/out.xml` (2/2 Passed до переработки клипов); финальный полный gate `20261218-184443`: `RunSprintLayerProbePlayModeTests` 3/3 Passed; существующие тесты в полном gate зелёные |
| AC-2.2 (hot no-regression) | §7: baseline HEAD → after в пределах шума; запись в `_Docs/PERF_LOG.md` |
| AC-3.1 (аудит клипов) | `TestResults/gate/p3-run-sprint-audit3/out.xml` — 5/5 Passed; полный gate `20261218-184443/editmode.xml` — 5/5 Passed |
| AC-3.2 (PlayMode-проба на новых клипах) | `TestResults/gate/p3-run-sprint-probe2/out.xml` — 3/3 Passed; полный gate `20261218-184443/playmode.xml` — 3/3 Passed |
| AC-3.3 (ручная приёмка) | Не выполнена (human-only, визуальная проверка в редакторе) — остаётся владельцу; см. §8 |
| AC-4.1 (gate/ревью/доки) | Полный `Tools/gate.ps1` `TestResults/gate/20261218-184443/summary.json`: EditMode 836/836 passed, 0 failed, 0 skipped; PlayMode 335/335 passed, 0 failed, 0 skipped; `testsDecreased=false`, `success=true`. Ревью: `_Docs/reviews/RunSprintLoopFix-review.md` (первый проход `NEEDS_WORK` → замечания закрыты → `PASS`). |

## 6. Gate

- Финальный полный `Tools/gate.ps1` (без фильтра): `TestResults/gate/20261218-184443/summary.json` — EditMode 836 total / 836 passed / 0 failed / 0 skipped; PlayMode 335 / 335 / 0 / 0; `testsDecreased=false`; `success=true`; наши 5 EditMode и 3 PlayMode теста Passed. На момент прогона `D-03` ещё не был внедрён в базе `9332dc04`; тиры внедрены в `origin/main` и влиты merge-коммитом — в объединённом дереве `Tools/test-tiers.json` `expectedCounts` обновлены (EditMode 824, PlayMode 352, Long 145 без изменений); gate на объединённом дереве не запускался (light-интеграция, конфликты только в 3 доках). В работу gate входили и незакоммиченные изменения других параллельных задач в рабочем дереве (MissionPrep/Inventory — 9 файлов в `changedTestFiles`); файлы данного пакета к началу прогона (18:44) уже были в финальном состоянии.
- Предыдущий полный gate `20261218-001737` (EditMode 836/836, PlayMode 334/334, `success=true`) снят на более ранней версии PlayMode-пробы (2 теста) и заменён финальным `20261218-184443`.
- Точечные прогоны пакета: см. §2, §5.

## 7. Перф-полоса (`hot`, no-regression)

- Клипы и Editor-скрипт: `cold` — замеры не требуются, доказательство — EditMode-аудит, `SampleAnimation` и PlayMode-проба.
- Runtime-правки (`UnitWeaponAiming`, `UnitWeaponReadyHandsLayer`, `AnimatorHandIk`): полоса `hot`. Правки вносятся в существующие `Update`/обработчики событий; новых `Update`/`LateUpdate`/корутин нет; в `UnitWeaponAiming.FadeStationaryAimOverlay` при нулевых весах — ранний выход без записей в Animator; аллокаций/LINQ/строк/`GetComponent` нет.
- Перф-бриф (7 полей):
  1. **Метрика:** `PerfDiagCpu` бакеты `weaponAim` (`UnitWeaponAiming.Update`+`LateUpdate`, 2 вызова/кадр) и `handIk` (`AnimatorHandIk.LateUpdate`, 1 вызов/кадр), ms/кадр; `GC.GetTotalMemory(false)` вокруг 10 с.
  2. **Бюджет/критерий:** нет роста времени бакетов сверх шума (≤ ~5%) относительно HEAD-скриптов при том же сценарии; регрессия = откат (здесь правка функциональная — Sprint IK `SoftHold` и VeryFar Aim-вес, поэтому «keep» при отсутствии регрессии).
  3. **Сценарий:** PlayMode batchmode `-force-d3d11`, `TestArena`, armed-юнит, LOD Near, `PerformanceIsolation.CpuSampler=true`; 3 повтора × 10 с в устоявшемся Run и 3 × 10 с в Sprint (движение по квадрату 7 м, fast-lock/NotReady/веса 0); ~18 300 кадров/10 с.
  4. **Точная команда:** `Unity.exe -batchmode -force-d3d11 -projectPath "<project>" -runTests -testPlatform PlayMode -testFilter TempRunSprintPerfProbeTests ...` (временный зонд, удалён после замера; артефакты — `TestResults/gate/perf-run-sprint-baseline` и `perf-run-sprint-after`).
  5. **Baseline:** HEAD-версии 4 runtime-файлов (`UnitWeaponAiming.cs`, `AnimatorHandIk.cs`, `UnitWeaponReadyHandsLayer.cs`, `UnitAnimController.controller`) при тех же клипах/сцене/сборке (последняя правка после — только тесты).
  6. **Запрещённые обходы:** не кэшировать веса без инвалидации, не пропускать тик затухания, не менять сценарий/данные/пороги зонда.
  7. **Критерий готово:** разница в пределах шума, 0 новых аллокаций/вызовов на кадр, веса слоёв в замере 0.000.

| Режим | `weaponAim` baseline → after, ms/кадр | `handIk` baseline → after, ms/кадр |
|---|---|---|
| Run | 0.0042 → 0.0043 | 0.0095 → 0.0097 |
| Sprint | 0.0042 → 0.0043 | 0.0096 → 0.0098 |

Медианы по валидным 10-с окнам (Run — 3/3; Sprint — 2/3: в обоих прогонах 3-й повтор Sprint завершился потерей fast-lock на углу квадрата, `state=unexpected`, `fastLock=False`, и в медиану не входит; при учёте всех 3 повторов медианы те же). Число вызовов/кадр не изменилось (`weaponAim` 2, `handIk` 1). `gcDeltaB` по валидным окнам: 38.7–41.0 MB (baseline) vs 38.6–40.7 MB (after) за 10 с (по всем повторам до 48.4 MB — невалидное окно) — общий heap-шум сцены, не атрибутируется скриптам (аллокаций в изменённом коде нет). Вердикт: `keep` (no-regression; правка функциональная). Запись — `_Docs/PERF_LOG.md`.

## 8. Замечания ревью и их закрытие

Первый проход ревьюера — `NEEDS_WORK`, 2 major + 2 minor; все закрыты:
- **major (hot-бриф):** снят baseline→after тем же методом (§7), запись в `PERF_LOG`, AC-2.2 доказан.
- **major (стык петли vs контракт §5 п.8):** тест приведён к порогу ≤1.5× (без аддитивных допусков), кость `Spine_02 → Spine_03`; измерение — относительно `Hips` + поворот `Hips` относительно корня (в `Unit.prefab` нет `WeaponRoot` — создаётся в рантайме; `RootT.z` — root motion и в игре не применяется); формулировка §5 п.8 плана уточнена; снят красный прогон финальной версии теста `red-run-sprint-audit-final`.
- **minor (строгость/покрытие PlayMode-пробы):** допуск весов `0.01 → 0.001` (= AC), проверяются все 9 слоёв и base weight 1, `LeftIkIntent`/`RightIkIntent`; добавлены LOD `Normal`/`Far` (отдельный тест) — покрыты Near/Normal/Far/VeryFar; снят красный прогон финальной версии `red-run-sprint-probe-final` (3/3).
- **minor (статусы/check-docs):** статусы приведены в соответствие, `check-docs.ps1` и коммит — в конце пакета; `SESSION_LOG` — в follow-up коммите с хэшем.

## 9. Не проверено / ограничения

- Ручная визуальная приёмка Run/Sprint в `SampleScene` (петля без рывка правой руки, посадка рук с оружием, отсутствие сильных наклонов корпуса; старт из Idle/Walk/Ready; близкая/средняя/дальняя камера) — human-only; автотесты доказывают геометрию/пороги/слои, но не субъективное восприятие.
- В рабочем дереве параллельно присутствуют незакоммиченные изменения других задач (MissionPrep/Inventory) и два посторонних изменённых файла (`LiberationSans SDF - Fallback.asset`, `ProjectSettings/EditorBuildSettings.asset`); они не входят в пакет и не коммитятся.

## 10. Ловушки

- Muscle-кривые `AnimationClip`: переиспользование `Keyframe` из `curve.keys` с последующим `SetKeyLeft/RightTangentMode(Free)` приводит к пересчёту наклонов как auto (изломы сохраняются). Нужны новые `Keyframe(time, value, inTangent, outTangent)` и `SetEditorCurve` без смены режима (подробнее — `_Docs/TROUBLESHOOTING.md`).
- Полный PlayMode gate идёт ~25–30 мин (доминирует `FacingBoneMatrixDiagnosticsTests.T2` ~7 мин); таймаут запуска должен быть больше.
- Параллельный запуск Unity на одном проекте: второй batchmode-инстанс выходит с кодом 1 и пустым/обрезанным логом; перед запуском проверять отсутствие других процессов Unity.
