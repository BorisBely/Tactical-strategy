# Ревью пакета Run/Sprint loop fix (`RunSprintLoopFix`)

**Исполнитель:** субагент `general`, read-only по роли `.opencode/agents/reviewer.md`.
**Дата:** 2026-12-18.
**Область:** `Assets/_Scripts/Inventory/UnitWeaponAiming.cs`, `Assets/_Scripts/Inventory/AnimatorHandIk.cs`, `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`, `Assets/Animations/UnitAnimController.controller`, `Assets/Animations/Rifle/Stand/Run_F.anim`, `Assets/Animations/Rifle/Stand/SprintFwdLoop.anim`, `Assets/_Scripts/Editor/RunSprintLoopClipRework.cs`, `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs`, `Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs`, план/отчёт/`CURRENT_STATE`/ADR-0009/`TROUBLESHOOTING`/`PERF_LOG`.
**Параллельные незакоммиченные изменения других задач и два посторонних файла рабочего дерева в область ревью не входили.**

## Первый проход: `NEEDS_WORK`

### Находки (major)

1. **Перф-бриф полосы `hot` не выполнен.** План (`_Docs/plans/archive/RunSprint_Loop_Animator_Fix_Plan_2026-12-17.md:162`) требует замер `PerfDiagCpu` bucket `WeaponAim` (+`HandIk`) и GC alloc в устоявшемся Run/Sprint на `TestArena` с baseline на HEAD тем же методом; `_Docs/process/PerformancePolicy.md` для `hot` обязывает замер до/после тем же методом + профилирование, DoD (`AGENTS.md` §12) — baseline/after и запись в `_Docs/PERF_LOG.md`. Отчёт признавал, что замер не запускался, `PERF_LOG.md` не изменён. AC-2.2 не доказан.
2. **Тест стыка петли не соответствует утверждённому контракту §5 п.8 и не имеет красного прогона в финальной версии.** `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs` использовал коэффициент допуска `maxStep * 2f + ...` вместо утверждённого `≤ 1.5`; кости `Hand_R, Hand_L, Head, Spine_02` вместо `Hand_R, WeaponRoot, Hand_L, Spine_03` (в `Unit.prefab` нет `WeaponRoot` — замена обоснована, но не отражена; `Spine_03` есть); позиции считались относительно `Hips`, а не мировые (иначе `RootT.z` 2.81/3.73 м не даёт тесту пройти; сам план §5 п.8 внутренне противоречив). Красный артефакт снят на прежней версии теста; для финальной Hips-относительной проверки красный прогон не зафиксирован.

### Находки (minor)

3. **`Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs`:** допуск весов `0.01` при контракте `≤ 0.001`; проверяются только Near и VeryFar (нет Normal/Far), только 3 из 9 слоёв, не проверяется `AnimatorHandIk.LeftIntent`.
4. **Преждевременные статусы в документах:** план отмечал `[x]` «ревью PASS» и «коммит/push» до их выполнения; `CURRENT_STATE` содержал заглушку о `check-docs.ps1`; `SESSION_LOG`/файл ревью отсутствовали.

### Проверено первым проходом

- Diff тестов: изменённых/удалённых существующих тестов нет; оба новых файла без `[Ignore]`/skip и «если тест»; ожидания по §5 п.1–6 совпадали; `MissionPrepSquadBoardPlayModeTests.cs` — параллельная задача, вне области.
- Артефакты: красные `red-run-sprint-audit` (5/5 Failed) и `red-run-sprint-probe` (2/2 Failed); зелёные `p2-run-sprint-probe`, `p3-run-sprint-probe` (2/2), `p3-run-sprint-audit2` (5/5); полный gate `20261218-001737` (EditMode 836/836, PlayMode 334/334, `success=true`) — наши тесты Passed.
- Runtime: `UnitWeaponAiming.cs:528-578` — затухание до гейта `TryBeginAim`, ранний выход при нулевых весах до записей, O(1), без аллокаций/LINQ/строк/`GetComponent`; reload/throw/rocket удерживают слой; `MarkAimPresentationDirty` на Begin/End fast-move; `AnimatorHandIk.cs:458` Sprint → `Running` → `SoftHold` (`RunLeft=1.0`, `RunRight=0`); `Magazine_Loading_Hands.m_DefaultWeight: 1 → 0`; новых `Update`/`LateUpdate`/корутин нет.
- Клипы и Editor-скрипт: свежие `Keyframe` без `SetKey*TangentMode`; центральные разности с wrap-around корректны; идемпотентно; `m_FloatCurves == m_EditorCurves`; `RootT.z` побайтно совпадает с HEAD; `RootT.y` замкнут, `RootT.x=0`; константы рук/плеч/пальцев равны `Walk_F_Loop`; торс/голова в порогах; `m_StopTime`/`m_LoopTime`/`m_SampleRate`/`m_WrapMode`/`m_Events`/GUID не изменены; `Walk_F_Loop.anim` не тронут.
- Документы: ADR-0009 и две записи `TROUBLESHOOTING` соответствуют коду/замерам; числа в отчёте и `CURRENT_STATE` совпадали с артефактами; ручная визуальная приёмка честно указана как невыполненная (human-only); `D-03` не внедрён → полный gate обязателен (на момент ревью пакета; в `origin/main` к merge `D-03` уже внедрён — см. `_Docs/CURRENT_STATE.md`).

### Не проверено первым проходом

- Ручная визуальная приёмка в `SampleScene` — human-only, за владельцем.
- Unity не перезапускался (read-only ревью): отсутствие красного прогона финальной версии `LoopSeam_...` подтверждено только по числам/артефактам.
- Полный gate шёл на общем рабочем дереве с параллельными незакоммиченными изменениями (MissionPrep/Inventory).

## Повторный проход: `PASS`

### Закрыто: major 1/2, minor 3/4

- **major 1 (hot-бриф):** `_Docs/PERF_LOG.md` содержит строку по пакету; `_Docs/reports/RunSprintLoopFix-Report.md` §7 — 7-полевой бриф, таблицу baseline→after и пути артефактов. Логи `TestResults/gate/perf-run-sprint-baseline/playmode.log` и `perf-run-sprint-after/playmode.log` содержат `[RunSprintPerf]`: Run 3/3 валидных окна (`weaponAim` 0.0042 → 0.0043, `handIk` 0.0095 → 0.0097 ms/кадр), Sprint 2/3 (`0.0042 → 0.0043`, `0.0096 → 0.0098`; 3-й повтор `state=unexpected`, `fastLock=False` оговорён в отчёте и `PERF_LOG.md`, медианы по валидным и по всем 3 совпадают). Разница 0.0001–0.0002 ms/кадр (≈2%, в пределах шума), вызовы/кадр не изменились (`weaponAim` 2, `handIk` 1), веса слоёв 0.000; `gcDeltaB` по валидным окнам 38.7–41.0 → 38.6–40.7 MB (до 48.4 MB в невалидном окне) — heap-шум сцены, не атрибутируется скриптам; вердикт `keep` (no-regression). AC-2.2 доказан.
- **major 2 (стык петли, §5 п.8):** `Assets/_Tests/EditMode/RunSprintClipAuditTests.cs:81-89,303-398` — кости `Hand_R`, `Hand_L`, `Head`, `Spine_03`, `c_SeamStepRatioMax = 1.5f` без аддитивных допусков, позиции/повороты относительно `Hips` + поворот `Hips` относительно корня инстанса; §5 п.8 и §6 пакет 1 плана уточнены (нет `WeaponRoot` в `Unit.prefab`, `RootT.z` — root motion). Красный `TestResults/gate/red-run-sprint-audit-final/out.xml` (5/5 Failed) снят после правки теста и соответствует финальной версии (`limit x1,5`, скачки `Hand_R` position+rotation в Run и Sprint); зелёный `TestResults/gate/p3-run-sprint-audit3/out.xml` — 5/5 Passed.
- **minor 3 (PlayMode-проба):** `Assets/_Tests/PlayMode/RunSprintLayerProbePlayModeTests.cs:17` — `c_WeightEpsilon = 0.001f`; проверяются `layerCount == 9`, base weight 1, все слои 1..8 ≤ 0.001, `LeftIkIntent == WeaponHold`, `RightIkIntent == MovementRelaxation`, левая IK target 1.0 / current ≥ 0.95, правая 0; добавлен `NormalAndFar_HipFireToRun_ClearsOverrideLayers` → 3 теста (Near, Normal+Far, VeryFar). Красный `TestResults/gate/red-run-sprint-probe-final/out.xml` 3/3 Failed соответствует финальному тесту (`Hold vs SoftHold` на Near и Normal, VeryFar `layer[1]` weight 1.000 > 0.001); зелёный `TestResults/gate/p3-run-sprint-probe2/out.xml` — 3/3 Passed.
- **minor 4 (статусы/check-docs):** чекбоксы §9 плана: `[x]` только для подтверждённых артефактов, ревью/коммит — `[ ]` на момент ревью; отчёт, `CURRENT_STATE`, `ADR-0009`, `PERF_LOG` и §10 плана обновлены на 8 тестов (5 EditMode + 3 PlayMode; §10 — `(3)`, «всего 8 новых тестов») и финальные артефакты. `_Docs/CURRENT_STATE.md:11` переформулирован без конкретного отсутствующего пути; прогон `Tools/check-docs.ps1`: 6 падений, все в чужих файлах параллельного MissionPrep (`_Docs/SESSION_LOG.md:13`, план MissionPrep:3, отчёт MissionPrep:3,10,66,85), в наших 4 файлах (план, отчёт, ревью, `CURRENT_STATE`) битых `_Docs/`-ссылок 0.
- **Gate и артефакты:** `TestResults/gate/20261218-184443/summary.json` — EditMode 836/836, PlayMode 335/335, skipped 0, `testsDecreased=false`, `success=true`; в `editmode.xml`/`playmode.xml` все 8 наших тестов Passed.

### Остаточные примечания / не проверено

- Ручная визуальная приёмка Run/Sprint в `SampleScene` (петля, руки/оружие, корпус; старт из Idle/Walk/Ready; близко/средне/далеко) — human-only, за владельцем; в отчёте и плане отмечена как невыполненная.
- Полный gate `20261218-184443` шёл на общем рабочем дереве с параллельными незакоммиченными изменениями MissionPrep/Inventory (9 файлов в `changedTestFiles`) — отражено в отчёте/`CURRENT_STATE`; наши тесты Passed, но прогон не изолирован от чужих WIP-изменений.
- Запись `_Docs/SESSION_LOG.md` по пакету и коммит/push — после повторного ревью (HEAD на момент ревью `9332dc04`); не находка.
- «0 B managed alloc» подтверждено проверкой кода (нет аллокаций в изменённых путях), а не изолированным счётчиком аллокаций; `gcDeltaB` в замере — общий heap-шум сцены.
