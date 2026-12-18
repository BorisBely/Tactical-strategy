---
description: Start session: read live state, check lock/worktree, route task
---

Выполни протокол старта сессии из `AGENTS.md` §1: прочитай `_Docs/CURRENT_STATE.md` и релевантные пункты `_Docs/OPEN_ITEMS.md`; проверь общий лок `D:\UnityProjects\.opencode-lock\owner.json` (занят чужим проектом — только light-часть, heavy отложить; `_Docs/process/ProjectCoordination.md`); выполни `git pull --ff-only` (если возможно), `git status --short`, `git diff --stat`, `git rev-parse --short HEAD`; чужой WIP не трогай. Определи маршрут по `AGENTS.md` §3/`_Docs/process/Navigation.md`. Проверь каденцию полного gate (5 пакетов/коммитов, `_Docs/process/TestTierPolicy.md`); при просрочке зафиксируй `D-`/`M-`. При неоднозначности A2 — стоп и `Q-` в `_Docs/OPEN_ITEMS.md`. Кратко доложи: состояние дерева/лока, активный пакет, статус последнего full/каденции, какой документ нужен, следующий шаг. Задача: $ARGUMENTS
