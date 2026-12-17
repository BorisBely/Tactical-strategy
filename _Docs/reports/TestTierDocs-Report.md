# Отчёт пакета: документация по приёмке и тирам тестов + git-права (2026-12-17)

**Состояние:** выполнен (только документация/конфигурация; механика тиров — следующий пакет `D-03`).
**HEAD / baseline:** `git pull --ff-only` `d456edc4..98522df4` (подтянуты фиксы `D-02`/позы и зелёный полный gate `TestResults/gate/20261217-211243`: EditMode 815/815, PlayMode 328/328, skipped 0, `success=true`, см. `_Docs/reports/D02-Fix-Report.md`); коммит пакета — `4134b873`.
**План и пункты контракта:** решения владельца по тирам тестов (2026-12-17): Long — фикстуры + отдельные тесты ≥15 с; EditMode Long не размечается; каденция полного прогона — каждые 5 пакетов/коммитов; `D-02` закрыт владельцем.
**Изменённые файлы:** `AGENTS.md`, `README.md`, `opencode.json`, `.opencode/rules.md`, `.opencode/agents/reviewer.md`, `.opencode/commands/{gate,start,handoff,audit,review}.md`, `_Docs/process/TestTierPolicy.md` (новый), `_Docs/process/PlanExecutionPolicy.md`, `_Docs/DECISIONS.md` (`ADR-0006`), `_Docs/OPEN_ITEMS.md` (`D-03`, `D-04`, `M-02`), `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/README.md`, `_Docs/Metrics/README.md`, `_Docs/GLOSSARY.md`, `Tools/check-docs.ps1`, `_Docs/reports/TestTierDocs-Report.md` (этот файл).

### Реализованное поведение

- Зафиксирована политика тиров (`_Docs/process/TestTierPolicy.md`): `quick` — full минус явно помеченные `Long`, `full` — канонический набор, `targeted` — `-Filter` без исключения `Long`; тесты не пропускаются и не ослабляются; скрипт `gate.ps1` по умолчанию `full`, рабочий цикл — `quick` после `D-03`.
- Зафиксирована разметка Long по замерам и решению владельца: 6 PlayMode-фикстур (fixture-level) + 8 отдельных тестов ≥15 с (test-level); параметризованный `SampleSceneSmokeTest.MagazineAndTubeWeapons_DrainReloadAndFireAgain` остаётся quick; EditMode Long не размечается.
- Зафиксированы защита от слепых зон (карта «путь/модуль → Long-тесты», изменённые/новые Long-тесты всегда targeted, полный прогон по каденции 5 пакетов/коммитов и триггерам), обязательные поля `summary.json`/отчёта/`CURRENT_STATE` (`tier`, `excludedCategory`, `lastFullGate`, `quick + long == full`, сравнение counts только с тем же tier) и проверки ревьюера/аудита.
- DoD, шаблон отчёта, `AGENTS.md`, команды opencode и инструкция ревьюера обновлены под новые правила; до внедрения механики тиров (`D-03`) явно требуется полный `Tools/gate.ps1` (нельзя имитировать quick через Long/skip).
- В `opencode.json → permission.bash` добавлено широкое правило `git *: allow` первым, сужающие `ask` для разрушительных команд (`reset`, `clean`, `restore`, `checkout --`, `stash`, `rebase`, force-push) оставлены после него; `git add/commit/pull/push` больше не требуют подтверждения. Для применения правил в opencode нужен перезапуск.
- `_Docs/OPEN_ITEMS.md`: `D-03` (внедрение раннера/карты/разметки/пер-тир baseline), `D-04` (пилот и аудит после `D-03`), `M-02` (пилотные замеры).

### Модель обновления и покой

Не применимо: пакет меняет только документацию, правила агента и конфигурацию opencode; игровой рантайм, тесты и скрипт gate не изменялись.

### Перф-полоса

`cold`: изменения документации/конфигурации, runtime-пути не затронуты; замеры производительности не требуются.

### Таблица AC → доказательство

| ID | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| AC-1 | `git pull --ff-only` выполнен, фиксы `D-02` и актуальные журналы подтянуты | fast-forward `d456edc4..98522df4`, `git status`/`git log` | вывод pull; `_Docs/reports/D02-Fix-Report.md`; `_Docs/CURRENT_STATE.md` | выполнено |
| AC-2 | Политика тиров и приёмки зафиксирована и согласована с решениями владельца | создан `_Docs/process/TestTierPolicy.md`, `ADR-0006`, обновлены DoD/шаблон отчёта/ревьюер/команды/README/Metrics/GLOSSARY/check-docs | `_Docs/process/TestTierPolicy.md`, `_Docs/DECISIONS.md`, `_Docs/process/PlanExecutionPolicy.md`, `.opencode/agents/reviewer.md` | выполнено |
| AC-3 | Разделение «документация готова / механика тиров ещё нет» честное | `D-03`/`D-04`/`M-02` в `_Docs/OPEN_ITEMS.md`; в AGENTS/DoD/ревьюере до `D-03` требуется полный gate | `_Docs/OPEN_ITEMS.md`, `_Docs/CURRENT_STATE.md` | выполнено |
| AC-4 | `git push/commit/pull` не спрашивают подтверждения, разрушительные команды остаются `ask` | обновлён `opencode.json` (`git *: allow` + узкие `ask` после); JSON валиден | `opencode.json`, `AGENTS.md` §11, `.opencode/rules.md` | выполнено (для загрузки правил перезапустить opencode) |
| AC-5 | Ссылки/документы консистентны | `Tools/check-docs.ps1` | вывод запуска в этом отчёте | выполнено |

### Автотесты

- Не запускались: пакет меняет только документацию/конфигурацию; по `_Docs/process/PlanExecutionPolicy.md` для такого изменения тестовый gate не требуется. Последний полный gate `D-02` (`20261217-211243`) зелёный по pulled-отчёту.
- Проверки: `Tools/check-docs.ps1` → `Scanned files: 65; path references checked: 440; check-docs: OK`; статическая проверка `opencode.json` через `ConvertFrom-Json` → OK.
- Diff тестов: тесты не изменялись (`0`).

### Ревью

- Независимое ревью не проводилось: пакет документации/конфигурации; решение о тирах/приёмке зафиксировано владельцем (`ADR-0006`). Механика тиров будет проходить ревью в пакете `D-03`.

### Ручная проверка

- [ ] Перезапустить opencode и убедиться, что `git push/commit/pull` выполняются без запроса подтверждения.

### Производительность

- Не требуется: `cold` (документация/конфигурация, runtime-код не менялся).

### Документация и журналы

- `_Docs/process/TestTierPolicy.md`, `_Docs/process/PlanExecutionPolicy.md`, `AGENTS.md`, `_Docs/DECISIONS.md` (`ADR-0006`), `_Docs/OPEN_ITEMS.md` (`D-03`, `D-04`, `M-02`), `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`, `_Docs/README.md`, `_Docs/Metrics/README.md`, `_Docs/GLOSSARY.md`, `.opencode/agents/reviewer.md`, `.opencode/commands/*`, `.opencode/rules.md`, `README.md`, `opencode.json`, `Tools/check-docs.ps1`, этот отчёт.

### Отклонения от плана / упрощения

- В этом пакете реализована только документация/правила/права; `Tools/gate.ps1`, разметка `[Category("Long")]` и карта `Tools/test-tiers.json` не создавались — они вынесены в `D-03`, чтобы не оставлять документацию, обещающую несуществующие флаги раннера.
- Добавлены `D-04` и `M-02` для пилота/замеров после `D-03`.

### Не проверено

- Работа `-Tier quick|full`, авто-targeted, `quick + long == full`, пер-тир baseline и Long-разметка — не реализованы (`D-03`), не проверялись.
- Доставка/применение новых `opencode.json` permission-правил в текущей сессии до перезапуска opencode не проверена (конфиг читается при старте).
- Локальные артефакты полного gate `20261217-211243` в `TestResults/gate/` (gitignored) в этой рабочей копии отсутствуют; факт берётся из pulled-отчёта `_Docs/reports/D02-Fix-Report.md`.

### Известные ограничения

- До завершения `D-03` действует полный `Tools/gate.ps1`; новые правила приёмки по тирам вступают в силу после внедрения механики.
- `git push` остаётся без подтверждения только для обычного сценария; force-push и разрушительные команды по-прежнему требуют явного разрешения.

### Gate

- Тестовый gate не запускался (только docs/config; запрет на ложные утверждения соблюдён).
- `Tools/check-docs.ps1` — `Scanned files: 65; path references checked: 440; check-docs: OK` (exit 0).
- `opencode.json` — валидный JSON.
