# Журнал решений (ADR)

> Append-only: прошлые записи не редактируются. Изменение решения оформляется новой записью со статусом `superseded`/`amends` у прежней. Одно решение — одна запись, коротко.

## Формат записи

```markdown
## ADR-NNNN — Краткое название

**Статус:** accepted | proposed | superseded by ADR-MMMM | rejected
**Дата:** YYYY-MM-DD
**Контекст:** что вынудило принять решение (ссылка на документ/раздел/дефект)
**Решение:** правило, которое можно проверить
**Отвергнутая альтернатива:** что рассматривали и почему отказались
**Доказательство:** тест/замер/документ
**Пересмотреть, если:** конкретный сигнал, при котором решение стоит пересмотреть
```

---

## ADR-0001 — Внедрение агентского процессного контура и обязательных проверок

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** в проекте `My project voxel rts` уже работает процесс для агентов (единый вход `AGENTS.md`, журналы `_Docs`, политики выполнения/производительности, независимый ревьюер, команды opencode, скрипты gate и проверки документации). В `My project 001` документация велась в `Assets/_Docs/plans` без журналов, baseline gate не было, конфигурация opencode не была зафиксирована.
**Решение:** перенести контур с адаптацией под проект: `AGENTS.md` в корне — роутер и ядро правил; `_Docs/` — журналы (`CURRENT_STATE`, `DECISIONS`, `OPEN_ITEMS`, `TROUBLESHOOTING`, `PERF_LOG`, `SESSION_LOG`), политики (`_Docs/process/PlanExecutionPolicy.md`, `_Docs/process/PerformancePolicy.md`), `_Docs/Metrics/README.md`, `_Docs/GLOSSARY.md`, `_Docs/ProjectVersions.md`, `_Docs/ideas/ideas.md`, `_Docs/sources/`; независимое ревью — read-only субагент `.opencode/agents/reviewer.md` и команды `.opencode/commands/*`; `opencode.json` с `instructions` на `_Docs/CURRENT_STATE.md` и `.opencode/rules.md`, правами `ask` на опасные git-команды и MCP Unity; `Tools/gate.ps1` (адаптирован под `Assets/_Tests` и baseline `_Docs/Metrics/baseline/`) и `Tools/check-docs.ps1` (проектный список обязательных файлов и старых путей).
**Отвергнутая альтернатива:** оставить процесс в виде набора правил в чате/старых планах и проверять вручную; либо копировать voxel-документы без адаптации (ссылки на несуществующие дизайн-доки и инструменты ломают маршрутизацию и check-docs).
**Доказательство:** `AGENTS.md`, `_Docs/README.md`, `_Docs/process/PlanExecutionPolicy.md`, `_Docs/process/PerformancePolicy.md`, `Tools/gate.ps1`, `Tools/check-docs.ps1`; отчёт `_Docs/reports/ProcessSetup-Report.md`.
**Пересмотреть, если:** сменится инструмент/агент, правила перестанут соблюдаться или появится другой источник истины для процесса.

## ADR-0002 — Перенос существующих планов и источников в `_Docs`

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** планы проекта лежали в `Assets/_Docs/plans` (с Unity `.meta`-файлами), исходники дизайна — в `design-sources/`, таблица боевого баланса — в `Assets/_Docs/CombatBalanceParameters.xlsx`. В `Assets/_Docs/Logs/` рантайм пишут редакторские утилиты (путь зашит в константах кода и gitignored).
**Решение:** активные планы перенесены в `_Docs/plans/`, архив (`Assets/_Docs/plans/Archive`) — в `_Docs/plans/archive/` (нижний регистр), `design-sources/` — в `_Docs/sources/design/`, `Assets/_Docs/CombatBalanceParameters.xlsx` — в `_Docs/sources/`; `.meta`-файлы планов удалены; `Assets/_Docs/Logs/` остаётся рантайм-путём (не документация); в планах поправлены ссылки на перенесённые пути, смысл истории не менялся.
**Отвергнутая альтернатива:** оставить планы в `Assets/_Docs/plans` и держать два корня документации (новый `_Docs/` только для процесса и новых планов) — хуже для маршрутизации, check-docs и навигации.
**Доказательство:** `_Docs/plans/`, `_Docs/sources/`, `Tools/check-docs.ps1` (OK), `git status` (переносы).
**Пересмотреть, если:** понадобится вернуть планы внутрь `Assets/` для инструментов Unity или подключить внешний просмотрщик документов с другим корнем.

## ADR-0003 — `opencode.json` версионируется, `.opencode/rules.md` — авто-инструкция

**Статус:** accepted
**Дата:** 2026-12-17
**Контекст:** `/opencode.json` был указан в `.gitignore` (файла в репозитории не было), поэтому права и инструкции не разделялись между машинами; `.opencode/rules.md` (стиль C#/Unity: префиксы `m_`/`c_`/`s_`, `#region`, `TryGetComponent` и т.д.) лежал без подключения к сессиям opencode.
**Решение:** убрать `/opencode.json` из `.gitignore`, создать и версионировать `opencode.json`; в `instructions` подключить `_Docs/CURRENT_STATE.md` и `.opencode/rules.md`; `Tools/check-docs.ps1` сканирует `.opencode/rules.md`.
**Отвергнутая альтернатива:** держать `opencode.json` локальным (настройки не воспроизводятся на другой машине), а стиль кода держать только в `AGENTS.md` (дублирование и риск расхождения).
**Доказательство:** `opencode.json`, `.gitignore`, `.opencode/rules.md`, `Tools/check-docs.ps1`.
**Пересмотреть, если:** в `opencode.json` появится машинно-зависимая конфигурация — вынести её в локальный файл/переменные окружения.
