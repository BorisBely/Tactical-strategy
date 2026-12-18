# Отчёт: «Унификация инструкций, проверок и координации»

**Состояние:** выполнен (docs/config, light-пакет)
**Дата:** 2026-12-18
**Базовый HEAD:** `28a7209a` (до пакета; коммит пакета — HEAD после коммита)
**Границы:** изменены только `AGENTS.md`, `README.md`, `opencode.json`, `.opencode/agents/*`, `.opencode/commands/*`, удалён `.opencode/rules.md`, `_Docs/**`, `Tools/check-docs.ps1`. `Assets/**`, `ProjectSettings/**`, `Packages/**`, `Tools/gate.ps1`, тесты, сцены и ассеты не менялись. Чужой WIP не тронут (в рабочем дереве остаются посторонние untracked `Tools/_tmp_*`, не входят в коммит).

## 1. Что изменено и куда перенесено

- `AGENTS.md` сжат и приведён к единой структуре из 16 разделов (`§1…§16`), лимит ≤220 строк/≤22 000 байт выполнен. Сохранены проектные факты (Unity `6000.5.7f1`, URP/Input/AI Navigation/Test Framework, пути кода/тестов/сцен, ключевые планы, команды, перф-ориентиры `Q-01`). Детали перенесены в процессные документы со ссылками.
- `§2` — координация heavy/light и общий лок `D:\UnityProjects\.opencode-lock\owner.json` — вставлен дословно; полный текст и практика — в новом `_Docs/process/ProjectCoordination.md`.
- `§10` — гигиена контекста и скорости — вставлен дословно; перекрёстные ссылки в `PlanExecutionPolicy.md`/`reviewer.md`/командах.
- `§11` — единый стиль C#/Unity — вставлен дословно. Полезные технические правила из удалённого `.opencode/rules.md` (`TryGetComponent`, `[SerializeField]`, TextMeshPro, пулинг, hot-path без аллокаций/LINQ/делегатов, модель обновления) перенесены сюда; требования `m_`/`c_`/`s_` и `#region` не переносились (явно указано, что они не являются требованием).
- Полная таблица маршрутизации вынесена из `AGENTS.md` в новый `_Docs/process/Navigation.md`; в `AGENTS.md` §3 — компактный список и ссылка.
- `.opencode/rules.md` удалён; убран из `opencode.json → instructions`, `AGENTS.md`, `README.md`, `_Docs/README.md`, `Tools/check-docs.ps1`. Исторические упоминания в append-only журналах/отчётах прошлых пакетов не переписывались.
- `opencode.json`: `instructions: ["_Docs/CURRENT_STATE.md"]`; права `permission.bash` (`git *: allow` + сужающие `ask` для destructive/force-push) и `permission.external_directory` для `D:\UnityProjects\.opencode-lock\*`; `mcp.unity` сохранён. JSON валиден.
- `Tools/check-docs.ps1`: убран `.opencode\rules.md` из обязательных/сканируемых; добавлены обязательные `_Docs\process\ProjectCoordination.md`, `_Docs\process\Navigation.md` (тиры, reviewer, команды уже были в списке); лимиты `AGENTS.md` — ≤220 строк/≤22 000 байт (fail); `CURRENT_STATE.md` — >12 000 байт (warning).
- `_Docs/process/TestTierPolicy.md`: статус приведён к факту проекта (`D-03` closed — тиры внедрены; `D-04`/`M-02` открыты; для проекта без `-Tier` — полный gate и открытый `D-03`); явный критерий Long (фикстура/тест ≥15 с, EditMode Long нет, guard-тесты остаются quick); поля `summary.json` (`failedTests`/`skippedTests` — в `platforms.*`); ссылка на координацию/лок.
- `_Docs/process/PlanExecutionPolicy.md`: ссылки на `ProjectCoordination.md`/`Navigation.md`; координация heavy/light в правилах; проверка координации/гигиены в ревью; `Координация/блокировки` и `lastFullGate` в шаблоне отчёта; DoD дополнен координацией/локом, одной сессией и гигиеной контекста.
- `.opencode/agents/reviewer.md`: убран `rules.md`; проверки дополнены `summary.json` (tier, counts, `failedTests`/`skippedTests`, `tierIntegrity`, `lastFullGate`), координацией/локом, гигиеной, границами пакета и валидностью `opencode.json` для docs-пакета.
- `.opencode/commands/{start,gate,review,handoff,audit}.md`: приведены к единому процессу — `/start` (состояние, лок, git, маршрут, каденция, A2), `/gate` (лок, тиры, summary/XML, Long, `lastFullGate`), `/review` (reviewer, отчёт в `_Docs/reviews/`), `/handoff` (черновики, diff до записи, освобождение лока, новая сессия), `/audit` (shakedown, покрытие, diff тестов, свежесть, координация/гигиена).
- `README.md`, `_Docs/README.md`: убраны ссылки на `rules.md`, добавлены `ProjectCoordination.md`/`Navigation.md`, обновлён протокол handoff (лок/новая сессия).
- `_Docs/CURRENT_STATE.md`: сокращён до ≤12 000 байт; добавлены `**Координация/блокировки:**` и `**Последний полный gate:** ... пакетов после full: N/5`; сохранены актуальные открытые пункты/ловушки/следующие шаги.
- `_Docs/SESSION_LOG.md`: добавлена одна строка о пакете. `_Docs/OPEN_ITEMS.md`: проверено — `D-03` (closed), `D-04` (open), `M-02` (open) на месте; изменений не потребовалось.

## 2. Размеры до/после

| Файл / набор | До | После | Изменение |
|---|---:|---:|---:|
| `AGENTS.md` | 27 498 Б / 170 строк | 21 886 Б / 152 строки | −5 612 Б (−20%), лимиты ≤22 000 Б / ≤220 строк выполнены |
| `_Docs/CURRENT_STATE.md` | 15 587 Б | 11 683 Б | −3 904 Б (−25%), лимит ≤12 000 Б выполнен |
| `.opencode/rules.md` | 5 655 Б | удалён | −5 655 Б |
| **Суммарно авто-инструкции** (`AGENTS.md` + `CURRENT_STATE.md` + `rules.md`) | **48 740 Б** | **33 569 Б** | **−15 171 Б (−31%)** |

## 3. Проверки и доказательства

- `Tools/check-docs.ps1`: вывод — `Scanned files: 75; path references checked: 738; check-docs: OK` (exit 0; финальный прогон после создания этого отчёта).
- `opencode.json`: `ConvertFrom-Json` успешно; `instructions = _Docs/CURRENT_STATE.md`; `permission.external_directory` содержит обе записи лока; `permission.bash` соответствует стандарту.
- `.opencode/rules.md`: `Test-Path` → `False`; поиск упоминаний в `opencode.json`, `AGENTS.md`, `README.md`, `_Docs/README.md`, `Tools/check-docs.ps1` — пусто.
- `git status --short` / `git diff --stat`: изменены только файлы пакета; `Assets/**`, `ProjectSettings/**`, `Packages/**`, `Tools/gate.ps1` не менялись; тесты не менялись (`Assets/_Tests` вне диффа).
- Manual/статическая сверка: `AGENTS.md` содержит все 16 разделов, §2/§10/§11 дословно из стандарта; размеры/строки проверены `Get-Item`/`Get-Content`.

### AC → доказательство

| AC | Что проверяем | Доказательство | Статус |
|---|---|---|---|
| AC-1 | `AGENTS.md` ≤220 строк/≤22 000 Б, 16 разделов, §2/§10/§11 дословно, проектные факты и живые ссылки | `AGENTS.md` 152 строки/21 886 Б; разделы §1–§16; `check-docs: OK` (битых ссылок нет) | выполнено |
| AC-2 | `.opencode/rules.md` отсутствует; нет упоминаний в `opencode.json`/`AGENTS.md`/`README.md`/`_Docs/README.md`/`check-docs.ps1`; старые требования не перенесены; есть стиль C#/Unity | файл удалён; grep по перечисленным файлам пуст; `AGENTS.md` §11 содержит новые правила и оговорку о `m_`/`c_`/`s_`/`#region` | выполнено |
| AC-3 | `opencode.json` валиден; `instructions` только `_Docs/CURRENT_STATE.md`; git-правила и `external_directory` одинаковы | `ConvertFrom-Json` OK; содержимое `opencode.json` соответствует стандарту | выполнено |
| AC-4 | `TestTierPolicy.md`, `ProjectCoordination.md`, `Navigation.md` существуют и согласованы; `_Docs/README.md` обновлён; журналы обновлены; `D-03`/`D-04`/`M-02` в `OPEN_ITEMS.md` | новые файлы созданы; `_Docs/README.md` дополнен; `CURRENT_STATE.md`/`SESSION_LOG.md` обновлены; `_Docs/OPEN_ITEMS.md` содержит `D-03` closed, `D-04`/`M-02` open | выполнено |
| AC-5 | `reviewer.md`, команды, `PlanExecutionPolicy.md` приведены к единому процессу; `CURRENT_STATE.md` ≤12 КБ | файлы обновлены; 11 683 Б ≤12 000 Б | выполнено |
| AC-6 | `check-docs.ps1` обновлён и проходит; код/тесты/сцены/ассеты не менялись; чужой WIP не тронут; в коммите только файлы пакета | `Scanned files: 75; path references checked: 738; check-docs: OK` (exit 0); `git diff --name-only` — только файлы пакета; untracked `Tools/_tmp_*` не коммитятся | выполнено |
| AC-7 | Создан отчёт с изменениями, переносами, размерами, AC-таблицей, «не проверено» и следующими шагами | этот файл `_Docs/reports/InstructionsUnification-Report.md` | выполнено |

## 4. Не проверено

- Unity Editor, `Tools/gate.ps1`, EditMode/PlayMode-тесты, сборка, перф-замеры **не запускались**: пакет light (только документация/конфигурация/скрипт проверки доков), условия пакета запрещают запуск Unity/тестов/gate. Изменений кода игры, тестов, сцен и ассетов нет.
- Ручная визуальная приёмка `HUD-01` остаётся за владельцем (вне этого пакета).
- `permission.external_directory` и поведение лока в живом opencode не проверялись запуском (нужен перезапуск opencode для загрузки нового `opencode.json`); JSON-схема и ключ присутствуют, лок-папка `D:\UnityProjects\.opencode-lock` ещё не создана (создаётся при первом heavy-запуске).

## 5. Следующие шаги

1. Владельцу: перезапустить opencode (изменён `opencode.json`); при первом heavy-запуске создать папку/лок `D:\UnityProjects\.opencode-lock`; при необходимости проверить `external_directory` на практике.
2. Запустить пилот `M-02` (`D-04`): 2–3 реальных пакета на `-Tier quick` с общим локом (`_Docs/process/ProjectCoordination.md`), зафиксировать длительности/долю Long/срабатывания авто-targeted/`fullGateDue`; затем `/audit`.
3. В этом проекте `D-03` уже внедрён (`closed`); в проекте, куда стандарт переносится без тиров, до внедрения `-Tier` действует полный gate, `D-03` остаётся открытым (quick не имитировать `[Ignore]`/пропуском).
