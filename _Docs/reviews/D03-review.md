# Ревью пакета `D-03` — механика тиров тестов и каденции

**Ревьюер:** субагент `reviewer` в чистом контексте по правилам `.opencode/agents/reviewer.md` (read-only).
**Дата:** 2026-12-18.
**Предмет:** коммиты `db33ebbd` (Long-разметка 14 PlayMode-файлов, `Tools/gate.ps1`, `Tools/test-tiers.json`), `83399ed2` (уточнение области `combat-reaction-events`) и последующие исправления/документация.
**Вердикт первого прохода:** `NEEDS_WORK` (3 major, 8 minor).
**Вердикт второго прохода:** `PASS` (2026-12-18; 3 major и 8 minor первого прохода закрыты, остаточные minor синхронизации документов закрыты финальной правкой).

## Первый проход (`NEEDS_WORK`)

### Major

1. **Частичные прогоны (`-EditModeOnly`/`-PlayModeOnly`) маскировались под full/quick и сбрасывали каденцию.** `New-TierIntegrity` пропускал неработавшую платформу с `verified=true`; `-EditModeOnly -Tier quick` при обязательном auto-targeted Long помечал `skipped`, но `success=true`; при `effectiveTier=full` безусловно обновлялись `lastFullGate`/`commitsSinceLastFull=0`/`fullGateDue=false`; `overallSuccess` не учитывал `ran=false`/пропущенный auto-targeted; частичные summary выбирались как `previousSummary` (пример: `20261218-103740`). **Исправлено:** добавлен `partial`, для частичных quick/full `tierIntegrity.applicable=false/verified=false`, `success=false`, `lastFullGate`/каденция не обновляются, `partial=true` исключается из `previousSummary`/`lastFullGate`; пропущенный обязательный auto-targeted даёт `autoTargeted.success=false`; проверены артефакты `134416` (full EditModeOnly), `134521` (quick EditModeOnly + asset-probe), `134625` (quick PlayModeOnly).
2. **Карта областей не покрывала связанные ассеты (слепая зона auto-targeted Long).** В `Tools/test-tiers.json` не было `Assets/Animations/**`, `Assets/Prefabs/**`, `Assets/Models/**`, `Assets/Audio/**`, `Assets/SFX/**`, `Assets/Materials/**`, `Assets/Settings/**`, `Assets/_Scripts/Editor/**`, корневых `Assets/_Scripts/*.cs`. **Исправлено:** пути добавлены в область `facing-movement-ai`; симуляция на временном `Assets/Animations/_d03_probe.txt` (`134521`) даёт `autoTargeted.required=true`, reason `map area 'facing-movement-ai'`, targets включают `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `RocketLauncherAnimationDiagnosticsPlayModeTests` и др.; probe-файл и `.meta` удалены.
3. **Документы фиксировали неподтверждённые `PASS`-ревью и запуск `check-docs` до артефактов.** **Исправлено:** этот файл содержит фактический первый вердикт `NEEDS_WORK`; после закрытия findings выполняется повторный проход; `Tools/check-docs.ps1` будет запущен после создания документов и его вывод фиксируется в `SESSION_LOG`/`CURRENT_STATE`; до повторного ревью формулировки о `PASS` убраны/уточнены.

### Minor (закрыты)

4. Неверное число областей (7 → фактически 5) — исправлено в `CURRENT_STATE.md`/отчёте.
5. Неточности AC-6/`maxUnmarkedTestSeconds`: отчёт исправлен (quick warm-up `ImmediateThreat...` 20.5/20.2 с при 2.2 с в full; `LmgWithoutSpareBox("Tune-M249")` 15.5 с quick / 13.97 с full / 13.49 с baseline — watch-list; full `ShiftAltFourthLeg_RunsWithoutWaitGroup` 15.36 с — watch-list; `MagazineAndTubeWeapons` — согласованное исключение quick); `maxUnmarkedTestSeconds=15` теперь формирует `unmarkedOverThreshold` в summary и описан в `TestTierPolicy.md` как информационный порог.
6. Убрана вопросительная пометка `PlanExecutionPolicy.md?` из списка файлов отчёта.
7. Атрибуция `D-06` для `HighReady_Idle_DoesNotUseAimLayer` исправлена: `022431` включал только `CampSpawnedArmedUnit...` и `ManualBoltCycle...("Tune-Bolt")`; `HighReady...` прошёл в `010102`/quick и упал в full `110031` с `timeout waiting: high ready pose settle` (иная формулировка, история `D-02`).
8. Для targeted `tierIntegrity.verified` теперь `false` (не читается как подтверждение).
9. `-BaseRef` проверяется через `git rev-parse --verify` до запуска Unity; неверный ref завершает gate ошибкой.
10. `AGENTS.md` дополнен: открыты также `D-01`/`Q-01`.
11. Метки времени в отчёте/политике уточнены: PlayMode-время тестов отдельно от `testsDurationSeconds` (включает EditMode).

## Второй проход (`PASS`)

Повторный проход субагента `reviewer` (read-only, чистый контекст) 2026-12-18:
- **Major 1 закрыт:** partial-прогоны (`-EditModeOnly`/`-PlayModeOnly`) помечаются `partial=true`, `tierIntegrity.applicable=false/verified=false`, `success=false` (кроме targeted), не обновляют `lastFullGate`/каденцию, не выбираются как baseline; пропущенный обязательный auto-targeted даёт `success=false`; проверены `134416` (full EditModeOnly), `134521` (quick EditModeOnly + asset-probe), `134625` (quick PlayModeOnly, 196/196), `135736` (full PlayModeOnly, 340/339/1 `D-06`).
- **Major 2 закрыт:** карта дополнена `Assets/Animations/**`, `Assets/Prefabs/**`, `Assets/Models/**`, `Assets/Audio/**`, `Assets/SFX/**`, `Assets/Materials/**`, `Assets/Settings/**`, `Assets/_Scripts/Editor/**`, `Assets/_Scripts/*.cs`; симуляция `134521` подтверждает reason/targets; probe-файл и `.meta` удалены.
- **Major 3 закрыт:** `D03-review.md` с фактическим первым вердиктом; `D-03` временно `open` до PASS; `check-docs` реально запущен и зафиксирован; PASS/closed синхронизированы в финальной правке.
- **Minor закрыты:** число областей 5; AC-6/watch-list (`ImmediateThreat` quick warm-up 20.47/20.21 с vs 2.2 с full; `Magazine...` — согласованное исключение; `LmgWithoutSpareBox("Tune-M249")` 15.5/15.1 quick vs 13.97 full/13.49 baseline; full `ShiftAltFourthLeg` 15.36 с — watch-list); `maxUnmarkedTestSeconds=15` → `unmarkedOverThreshold` (информационный порог); `PlanExecutionPolicy?` убран; `D-06`-атрибуция `HighReady...` исправлена; targeted `verified=false` (post-fix артефакт `20261218-144752`: 1/1, `partial=true`, `verified=false`); `-BaseRef` проверяется до Unity (`_Docs/Metrics/D-03/baseref-negative.txt`, exit 1); `AGENTS.md` дополнен `D-01`/`Q-01`; времена PlayMode vs `testsDurationSeconds` разделены; негативная валидация карты — `_Docs/Metrics/D-03/map-validation-negative.txt`.
- **Остаточные minor синхронизации** (запись `check-docs: OK` в `SESSION_LOG`/`CURRENT_STATE`, `D-03 closed`, второй проход PASS в журналах, список копий в отчёте) закрыты финальной правкой документов перед коммитом; `D-06` остаётся отдельным открытым пакетом.

Проверено без замечаний: инварианты Long-разметки (7 фикстур + 8 тестов = 144, quick 196, full 340, EditMode 815, `quick+long==full`), артефакты `110031`/`103921`/`115551`/`131030`, partial-артефакты и копии, отсутствие ослаблений тестов (diff `Assets/_Tests` только `[Category("Long")]` в `db33ebbd`), чистота `git status` от посторонних `Tools/_tmp_*` в коммите.
