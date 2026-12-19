# Отчёт пакета `CampSavesMissionDrop`

**Состояние:** выполнен (изменения в рабочем дереве поверх HEAD `4024bf85`; коммит не создавался)
**HEAD и baseline:** `4024bf85`; последний полный gate — `TestResults/gate/20261219-014722/summary.json`
**План и пункты контракта:** запрос владельца 2026-12-19: убрать кнопку сохранения в лагере и перенести плашку статуса вниз по центру; в «Загрузить» показывать кнопку удаления справа в каждой строке; «Новая игра» сразу создаёт новый слот без выбора; «Сохранить» даёт выбрать новый слот или перезаписать существующий (включая текущий), выбранный слот становится текущим, без лимита количества; drop юнита в свободную область колонки «на задание» под кнопкой «Создать отряд» создаёт новый отряд без подсветки, включая юнита из существующего отряда.
**Изменённые файлы:** `_Docs/reports/CampSavesMissionDrop-Report.md`, `_Docs/DECISIONS.md`, `_Docs/OPEN_ITEMS.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/reviews/CampSavesMissionDrop-review.md`, `Assets/_Scripts/Camp/CampSaveIndicatorController.cs`, `Assets/_Scripts/Camp/CampProfileCaptureService.cs`, `Assets/_Scripts/Profile/GameProfileService.cs`, `Assets/_Scripts/Profile/ProfileSaveDataCopy.cs` (+ `.meta`), `Assets/_Scripts/UI/PauseMenuController.cs`, `Assets/_Scripts/UI/PauseMenuController.Ui.cs`, `Assets/_Scripts/UI/PauseMenuSessionActions.cs`, `Assets/_Scripts/UI/Squads/MissionPrepSquadBoardController.cs`, `Assets/Resources/Localization/russian.json`, `Assets/Resources/Localization/english.json`, `Assets/_Tests/EditMode/ProfileSlotsTests.cs`, `Assets/_Tests/PlayMode/PauseMenuPlayModeTests.cs`, `Assets/_Tests/PlayMode/BaseCampLegacyIntegrationPlayModeTests.cs`, `Assets/_Tests/PlayMode/MissionPrepSquadBoardPlayModeTests.cs`, `Tools/test-tiers.json`.
**Координация/блокировки:** лок `D:\UnityProjects\.opencode-lock\owner.json` брался на heavy-прогоны (targeted, quick + auto-targeted Long) и освобождён после проверки.
**Tier / последний полный прогон:** `quick` `20261219-031301`: EditMode 845/845, PlayMode 216/216, auto-targeted Long 62/62, `excludedCategory=Long`, `durationSeconds=536.088`, `tierIntegrity.verified=true`, `testsDecreased=false`, `success=true`; последний full `20261219-014722` (842/842, 360/360), пакетов после full: 3/5 (`commitsSinceLastFull=3`, `fullGateDue=false`).

## Реализованное поведение
- В `BaseCamp` у `CampSaveIndicatorController` больше нет кнопки «Сохранить» и связанных полей/обработчика; ручное сохранение доступно через меню паузы. Плашка статуса (`Indicator`) перенесена вниз по центру (якоря `x 0.31..0.69`, `y 0.035..0.09`), статусы «Сохранено»/несохранённые изменения/ошибки/recovery сохранены.
- «Загрузить» показывает кнопку «Удалить» справа в каждой строке слота: у не-текущего активна, у текущего видима и disabled (активный слот по-прежнему защищён).
- «Новая игра» больше не открывает выбор слота: после подтверждения создаёт новый слот с автоименем «Кампания N» и перезагружает сцену; перезапись через «Новую игру» из UI убрана.
- «Сохранить» открывает выбор слотов: сверху «Новый слот» (автоимя), ниже все существующие слоты. Выбор нового или текущего сохраняется сразу, выбор другого существующего — после подтверждения перезаписи с сохранением backup. После успеха целевой слот становится текущим (`profileId`, `active_profile.txt`), исходный слот не меняется, сцена не перезагружается, `IsDirty` сбрасывается.
- `ProfileSaveDataCopy.CloneForSlot` глубоко копирует профиль через JSON и задаёт целевые `profileId`/`displayName`/метаданные; `GameProfileService.SaveActiveProfileToSlot` пишет копию в целевой каталог, обновляет активный id и события; при ошибке активный профиль не меняется. Генератор имён без фиксированного предела, количество слотов не ограничено.
- `MissionPrepSquadBoardController`: свободная область колонки «на задание» (`MissionColumnDropZone` на `Viewport`) добавляется в allowed targets для ячеек резерва и юнитов из отрядов, но без создания overlay-подсветки. Создание отряда из юнита, уже состоящего в отряде, разрешено (команда переносит юнита, пустой исходный отряд в editor-контексте остаётся draft по семантике `CleanupSquad`). Подгруппы, конкретные ячейки и техника в свободную область не расширялись.

## Модель обновления и покой
- Новые `Update`/подписки не добавлялись. Выбор слотов и сохранение работают по нажатию; drag/drop — по событиям указателя. `CampSaveIndicatorController.Update` существовал ранее и оставлен без изменений (только таймеры статуса).

## Таблица AC → доказательство
| AC | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | В лагере нет кнопки сохранения, плашка внизу по центру | `BaseCampLegacyIntegrationPlayModeTests.LegacyInventoryAndProfileCapture_PersistUnitAndVehicleChanges` проверяет отсутствие `Button` в `CampSaveIndicatorCanvas`, нижние якоря и центровку по X, сохранение через `SaveNow()` | quick `20261219-024640` (auto-targeted Long 62/62) | выполнено |
| AC-2 | В «Загрузить» у каждой строки есть delete справа; текущий защищён | `PauseMenu_LoadList_DeletesOnlyNonCurrentSlot` (кнопка есть у обеих строк, sibling index справа, у текущей `interactable=false`, у не-текущей активна), EditMode `PauseMenuSessionActions_SaveLoadNewDelete_EnforceSlotRules` | quick `20261219-024640`, EditMode 845/845 | выполнено |
| AC-3 | «Новая игра» создаёт новый слот без списка слотов | `PauseMenu_NewGame_CreatesNewSlotsDirectlyWithoutSlotPicker`, Long `PauseMenu_LoadSlotAndNewGame_ReloadBaseCampWithSelectedProfile` | quick `20261219-024640` + auto-targeted Long | выполнено |
| AC-4 | «Сохранить»: новый/текущий/другой слот, переключение активного, backup, без лимита, ошибка не ломает состояние | `PauseMenu_Save_WritesCurrentSlot_AndBlockedSaveDisablesButton`, `PauseMenu_SavePicker_NewSlotAndOverwriteOther_SwitchCurrentSlotAndKeepSource`, EditMode `GameProfileService_SaveActiveProfileToSlot_*`, `PauseMenuSessionActions_TrySaveToSlot_NewAndExistingTargets` | quick `20261219-024640`, EditMode 845/845 | выполнено |
| AC-5 | Drop юнита (резерв или из отряда) в свободную область под кнопкой создаёт новый отряд; подсветки нет; подгруппа/ячейка не меняются | `Board_UnitDragFromSquad_ToMissionFreeArea_CreatesNewSquadWithoutHighlight` (реальный raycast в точку под `CreateSquadCard`), `ReserveCellDropToMissionFreeArea_CreatesSquad_WithoutHighlight`, `BoardUnitDropToMissionColumn_FromSquad_CreatesNewSquad`, существующий `Board_SubgroupDragToMissionColumn_DoesNotCreateSquad` | quick `20261219-024640` + auto-targeted Long | выполнено |

## Автотесты
- Команда targeted: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools\gate.ps1 -Filter 'ProfileSlotsTests;PauseMenuPlayModeTests;MissionPrepSquadBoardPlayModeTests;BaseCampLegacyIntegrationPlayModeTests'`.
- XML/лог/summary первого targeted: `TestResults/gate/20261219-023705/summary.json` — EditMode 7/7, PlayMode 66/68 (2 падения: `LegacyInventoryAndProfileCapture_PersistUnitAndVehicleChanges` — проверка кнопок захватывала посторонние дочерние Button, `BoardUnitDropToMissionColumn_FromSquad_CreatesNewSquad` — ожидал удаление пустого draft-отряда); исправления тестов; повторный targeted `TestResults/gate/20261219-024426/summary.json` — 2/2 passed.
- Targeted после ревью-правок: `TestResults/gate/20261219-031207/summary.json` — EditMode 7/7, PlayMode 8/8 (`PauseMenuPlayModeTests` + `ProfileSlotsTests`), skipped 0, `success=true`.
- Команда quick: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools\gate.ps1 -Tier quick`.
- XML/лог/summary финального quick: `TestResults/gate/20261219-031301/summary.json`, `editmode.xml`, `playmode.xml`, `playmode-targeted.xml` (предыдущий quick до ревью-правок — `20261219-024640`, тот же результат).
- Tier / excluded category / длительность: `quick`, `Long`, 536.088 s (EditMode 7.253 s, PlayMode 373.071 s, auto-targeted Long 99.111 s).
- Всего / passed / failed / skipped: EditMode 845/845/0/0; PlayMode quick 216/216/0/0; auto-targeted Long 62/62/0/0; `quick + long == full`: 845 + 0 = 845 (EditMode), 216 + 146 = 362 (PlayMode); `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=false`, `commitsSinceLastFull=3`.
- Long затронутой области: `BaseCampLegacyIntegrationPlayModeTests`, `CampRosterPlayModeTests.PresetScreen_ShowsRosterAndTemplates_AndAppliesTemplate`, `MissionPrepSquadBoardPlayModeTests`, `SquadHudPerfPlayModeTests` — 62/62 passed; изменённые Long-тесты (`BaseCampLegacyIntegrationPlayModeTests`, `MissionPrepSquadBoardPlayModeTests`) входят в targets.
- Красный прогон до фикса: отдельный предреализационный red не зафиксирован (тесты и реализация внесены одним пакетом); первый targeted после реализации `20261219-023705` зафиксировал 2 падения обновлённых тестов, оба закрыты.
- Diff тестов: добавлено 5 тестов (3 EditMode: `GameProfileService_SaveActiveProfileToSlot_CopiesIntoNewAndOverwritesExistingWithBackup`, `GameProfileService_SaveActiveProfileToSlot_HasNoSlotLimit_AndFailedSaveKeepsActiveSlot`, `PauseMenuSessionActions_TrySaveToSlot_NewAndExistingTargets`; 1 PlayMode `PauseMenu_SavePicker_NewSlotAndOverwriteOther_SwitchCurrentSlotAndKeepSource`; 1 PlayMode `ReserveCellDropToMissionFreeArea_CreatesSquad_WithoutHighlight`); изменены названия/ожидания существующих тестов (2 MissionPrep `...FromSquad...`, PauseMenu Save/NewGame/Delete, BaseCamp indicator/Long NewGame, `Board_UnitDragFromSquad_ToMissionFreeArea_CreatesNewSquadWithoutHighlight` заменяет прежний no-op тест); удалённых/`[Ignore]`/skip нет.
- Новые негативные сценарии: ошибка записи слота сохраняет активный профиль и `active_profile_id`; blocked recovery запрещает save-as; текущий слот нельзя удалить (кнопка disabled); drop подгруппы в колонку не создаёт отряд; free-area drop проверяется через raycast, отсутствие overlay на `Viewport`; выбор текущего слота не открывает подтверждение перезаписи.
- Tools/test-tiers.json: full 845/362, quick 845/216, long 0/146.

## Ревью
- `_Docs/reviews/CampSavesMissionDrop-review.md`: вердикт `PASS` (blocker/major нет, 5 minor). Minor закрыты: зафиксировано отклонение по red-прогону (принятие владельцем), обновлены доки/`CURRENT_STATE` и зафиксирован `check-docs`, добавлена проверка `{0}` в `BuildNewSlotName` с fallback, задокументирована частичная запись при отказе `SaveActiveProfileId`, добавлены прямые проверки автоимён и повторного сохранения после save-as; после правок targeted `20261219-031207` (7/7, 8/8) и quick `20261219-031301` зелёные.

## Ручная проверка
- [ ] `BaseCamp`: вверху справа нет кнопки сохранения; после сохранения через паузу плашка «Сохранено» появляется внизу по центру.
- [ ] «Загрузить»: у каждой строки справа кнопка «Удалить»; текущий слот — неактивна, другой слот удаляется после подтверждения.
- [ ] «Новая игра»: сразу подтверждение и новый слот «Кампания N» без списка слотов.
- [ ] «Сохранить»: выбрать «Новый слот», затем перезаписать другой слот и текущий; проверить переключение маркера текущего слота и backup.
- [ ] Подготовка: перетащить ячейку резерва и юнита из отряда в свободное место под кнопкой «Создать отряд» — создаётся новый отряд, подсветки колонки нет; перетаскивание на конкретную ячейку/подгруппу работает как раньше.

## Производительность
- Не требуется: `cold` UI/сохранение по нажатию; в hot-path изменений нет; новых `Update`/аллокаций в покое не добавлено.

## Документация и журналы
- Обновлены `_Docs/DECISIONS.md` (`ADR-0012`), `_Docs/OPEN_ITEMS.md` (`D-08`), `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `Tools/test-tiers.json`, создан отчёт и файл ревью.

## Отклонения от плана / упрощения
- Коммит не создавался (не запрашивался явно); изменения остаются в рабочем дереве.
- Предреализационный красный прогон не зафиксирован: тесты и реализация внесены одним пакетом, первый targeted `20261219-023705` выявил 2 падения обновлённых тестов (исправлены); отклонение зафиксировано по ревью, требуется принятие владельцем.
- Пустой исходный отряд после переноса единственного юнита в editor-контексте остаётся draft (существующая семантика `SquadCommandService.CleanupSquad`), не удаляется; тест проверяет отсутствие юнита в источнике, а не удаление отряда.

## Не проверено
- Ручная приёмка в Unity Editor/собранной игре (human-only) — см. чек-лист выше.
- Полный `-Tier full` не запускался: каденция не просрочена (`fullGateDue=false`, 3/5), quick + auto-targeted Long затронутых зон и targeted-тесты зелёные; последний full остаётся `20261219-014722`.
- Независимое ревью — ожидает.

## Известные ограничения
- Слоты по-прежнему хранят только профиль лагеря, не состояние боя/позиций; переименование/фиксированные номера/главное меню остаются в `D-08`.
- Кнопка удаления текущего слота видима, но disabled по правилу защиты активного слота.
- Свободная область колонки «на задание» — только `UnitCell` и `SquadUnit`; техника в неё не расширялась.
- При отказе `ProfileFileStorage.SaveActiveProfileId` после успешной записи слоя в save-as целевой файл остаётся созданным/перезаписанным (прежние данные — в backup), а активный слот и `active_profile.txt` не меняются; это повторяет существующий паттерн `CreateNewGame`/`LoadProfile`, откат файла не реализован.

## Gate
- Targeted первый: `TestResults/gate/20261219-023705/summary.json` — EditMode 7/7, PlayMode 66/68 (2 исправленных падения тестов).
- Targeted повтор: `TestResults/gate/20261219-024426/summary.json` — PlayMode 2/2 passed.
- Targeted после ревью-правок: `TestResults/gate/20261219-031207/summary.json` — EditMode 7/7, PlayMode 8/8, skipped 0, `success=true`.
- Quick финальный: `TestResults/gate/20261219-031301/summary.json` — EditMode 845/845, PlayMode 216/216, auto-targeted Long 62/62, skipped 0, `excludedCategory=Long`, `durationSeconds=536.088`, `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=false`, `success=true` (предыдущий quick `20261219-024640` — тот же результат).
- Последний full: `TestResults/gate/20261219-014722/summary.json` — EditMode 842/842, PlayMode 360/360 (long=145), `success=true`; пакетов после full: 3/5.
- `Tools/check-docs.ps1`: `Scanned files: 89; path references checked: 1021; check-docs: OK` (после финального обновления доков).
