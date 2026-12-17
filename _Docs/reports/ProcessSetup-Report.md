# Пакет: внедрение агентского процессного контура (2026-12-17)

**Состояние:** выполнен (не закоммичен — коммит по команде владельца)
**HEAD и baseline:** `cc660f60` + незакоммиченный WIP владельца (5 файлов, не трогался); baseline gate `TestResults/gate/20261217-133653`
**План:** внедрение контура из `My project voxel rts` с адаптацией (ADR-0001..0003)
**Изменённые файлы:** `AGENTS.md`, `README.md`, `opencode.json`, `.gitignore`, `.opencode/agents/reviewer.md`, `.opencode/commands/{start,gate,review,handoff,audit}.md`, `_Docs/**`, `Tools/gate.ps1`, `Tools/check-docs.ps1`; переносы: планы из старой папки документации в `Assets` → `_Docs/plans` (+ `archive/`), исходники дизайна → `_Docs/sources/design/`, таблица боевого баланса → `_Docs/sources/`

### Реализованное поведение
- Агентский вход и процесс: `AGENTS.md` (маршрутизация под проект, цикл пакета, запреты, DoD), журналы и политики в `_Docs/`, авто-инструкции opencode (`_Docs/CURRENT_STATE.md`, `.opencode/rules.md`), субагент `reviewer` и команды.
- Проверки: `Tools/gate.ps1` адаптирован под `Assets/_Tests`, baseline `_Docs/Metrics/baseline/` и устойчив к CRLF-предупреждениям git; `Tools/check-docs.ps1` проверяет проектный набор обязательных файлов, `.opencode/rules.md`, старые пути переноса и устойчив к stderr git.
- Документация проекта: старые планы/архив/источники перенесены в `_Docs`, `.meta` удалены, ссылки в активных планах поправлены; созданы README-карта, глоссарий, версии, идеи, отчёт.

### Модель обновления и покой
- Не применимо: пакет документации/инструментов/конфигурации, игровые механики и код не менялись.

### Таблица AC → доказательство
| AC | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | `_Docs`/`AGENTS.md`/`opencode.json`/`.opencode`/`Tools` созданы и согласованы между собой | `Tools/check-docs.ps1`: 0 failures | вывод check-docs (58 файлов, 280 ссылок, exit 0); этот отчёт | выполнено |
| AC-2 | Старые планы и источники перенесены, `.meta` удалены, ссылки в активных планах валидны | `Tools/check-docs.ps1`, `git status`, проверка ссылок | `_Docs/plans/` (4 активных + 24 в `archive/`), `_Docs/sources/` (5 файлов); вывод check-docs | выполнено |
| AC-3 | WIP владельца не изменён | `git diff --stat` по 5 файлам WIP | `+566/−67` — совпадает с исходным состоянием до пакета | выполнено |
| AC-4 | `Tools/gate.ps1` адаптирован и работоспособен | полный gate + фильтрованный smoke после фикса `changedTestFiles` | `TestResults/gate/20261217-133653/summary.json`; `TestResults/gate/20261217-143355/summary.json` | выполнено (с исходными падениями, см. «Gate») |
| AC-5 | Baseline сохранён для будущих сравнений (`M-01`) | полнота артефактов baseline | `_Docs/Metrics/baseline/editmode.xml`, `playmode.xml`, `_Docs/Metrics/ProcessSetup/summary.json` | выполнено |

### Автотесты
- Команда: `powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\check-docs.ps1` → `Scanned files: 58; path references checked: 280; check-docs: OK`.
- Команда: `Tools/gate.ps1` (полный, `TestResults/gate/20261217-133653`) → EditMode total=768 passed=766 failed=2 skipped=0; PlayMode total=325 passed=322 failed=3 skipped=0; `success=false`, `testsDecreased=false`.
- Команда: `Tools/gate.ps1 -EditModeOnly -Filter GroupFormationLayoutTests` (`TestResults/gate/20261217-143355`) → EditMode 19/19 passed, skipped 0, exit 0, `success=true`; `changedTestFiles` = `Assets/_Tests/EditMode/BaseCampSceneTests.cs`, `Assets/_Tests/PlayMode/CampCinematicCameraPlayModeTests.cs`.
- Diff тестов: пакетом тест-файлы не добавлялись/не изменялись/не удалялись (изменённые тест-файлы в diff — WIP владельца, не входят в пакет).

### Проверка исходных падений baseline
Полный gate `20261217-133653` (код/сцены/тесты пакетом не менялись) зафиксировал 5 падений, зарегистрированы как `D-02`:
- EditMode `DetectionProcessorChangeSemanticsTests.SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` — Expected 0, But was 1 (`Assets/_Tests/EditMode/DetectionProcessorChangeSemanticsTests.cs:41`);
- EditMode `EquipmentTemplateMigrationTests.TemplateLibrary_IdsAreUnique` — `Duplicate template entry id 'head.item.helmet.kevlar_1'` (`Assets/_Tests/EditMode/EquipmentTemplateMigrationTests.cs:48,130`);
- PlayMode `SampleSceneSmokeTest.ManualBoltCycle_Crouch_UsesPresentationCrossFades("Tune-Bolt762x54R")` — `crouch bolt snapped into its different starting grip without a crossfade` (`Assets/_Tests/PlayMode/SampleSceneSmokeTest.cs:125`);
- PlayMode `SquadCombatTests.HighReady_Idle_DoesNotUseAimLayer` — Expected < 0.1, But was 1.0 (`Assets/_Tests/PlayMode/SquadCombatTests.cs:441`);
- PlayMode `SquadCombatTests.LowReady_Idle_NoTarget_DoesNotUseAimLayer` — Expected < 0.1, But was 1.0 (`Assets/_Tests/PlayMode/SquadCombatTests.cs:491`).

Тесты не ослаблялись и не пропускались; разбор/исправление — отдельным пакетом.

### Ревью
- Независимое ревью не проводилось (пакет инфраструктурный; ревью — по решению владельца).

### Ручная проверка
- [ ] Не требуется для документации/скриптов; открытие `opencode.json` в opencode и работа команд/MCP Unity — проверяется владельцем.

### Производительность
- Не требуется: `cold` (документация, конфигурация, скрипты вне игрового цикла).

### Документация и журналы
- `_Docs/CURRENT_STATE.md`, `_Docs/DECISIONS.md` (ADR-0001..0003), `_Docs/OPEN_ITEMS.md` (`Q-01`, `D-01`, `D-02`, закрытый `M-01`), `_Docs/TROUBLESHOOTING.md`, `_Docs/SESSION_LOG.md`, `_Docs/README.md`, `_Docs/GLOSSARY.md`, `_Docs/ProjectVersions.md`, `_Docs/Metrics/README.md`, `_Docs/ideas/ideas.md`, `_Docs/process/*`, `_Docs/Metrics/baseline/*`.

### Отклонения от плана / упрощения
- В архиве планов 24 `.md` (в плане оценочно 28) — перенесены все файлы без исключений.
- В `Tools/check-docs.ps1` `_Docs/DECISIONS.md` добавлен в исключения проверки старых путей (как `TROUBLESHOOTING.md`): ADR-0002 по смыслу фиксирует старые пути переноса.
- После полного gate исправлен дефект адаптации `Tools/gate.ps1` (`changedTestFiles` пуст из-за CRLF-предупреждений git при `ErrorActionPreference=Stop`); аналогично укреплён блок `git status` в `Tools/check-docs.ps1`; исправление проверено фильтрованным прогоном `20261217-143355`. Запись — `_Docs/TROUBLESHOOTING.md`.

### Не проверено
- Причины 5 исходных падений baseline (`D-02`) не расследовались — вне объёма пакета.
- Повторный полный PlayMode gate после исправления `changedTestFiles` не запускался (проверено фильтрованным EditMode smoke).
- Открытие `opencode.json` в opencode, субагент `reviewer`, команды и MCP Unity — владельцем.

### Известные ограничения
- WIP владельца в 5 файлах остаётся незакоммиченным (изменены сцена `BaseCamp.unity`, `CampCinematicCameraController`, `BaseCampSceneBuilder` и два тест-файла) и учитывается в diff тестов.
- Полный PlayMode gate долгий (~54 мин) и оставляет большой XML/лог (`playmode.xml` ~10.8 МБ, `playmode.log` ~15 МБ).

### Gate
- Выполнен: `Tools/gate.ps1` → `TestResults/gate/20261217-133653/summary.json`; `success=false` из-за 5 исходных падений `D-02` (2 EditMode + 3 PlayMode), не связанных с пакетом. Копии: `_Docs/Metrics/baseline/` (`editmode.xml`, `playmode.xml`), сводка — `_Docs/Metrics/ProcessSetup/summary.json`.
- Smoke исправленного скрипта: `Tools/gate.ps1 -EditModeOnly -Filter GroupFormationLayoutTests` → `TestResults/gate/20261217-143355/summary.json`, 19/19 passed, exit 0.
