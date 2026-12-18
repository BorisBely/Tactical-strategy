---
description: Independent read-only review of the current diff against plan and AC
agent: reviewer
---

Проведи независимое ревью текущего пакета: $ARGUMENTS. Следуй своей инструкции ревьюера (`.opencode/agents/reviewer.md`): прочитай контракт/план/AC, изучи дифф и первым дифф тестов, проверь артефакт gate и `_Docs/process/TestTierPolicy.md` (tier в `summary.json`, targeted Long затронутой области/изменённых тестов, непросроченный full по каденции 5, отсутствие ослаблений), модель обновления/`_Docs/process/PerformancePolicy.md`, координацию и гигиену (`_Docs/process/ProjectCoordination.md`, `AGENTS.md` §10). Верни `PASS` или `NEEDS_WORK` с находками по severity и `file:line`. Файлы не изменяй; итог сохрани в `_Docs/reviews/<пакет>-review.md`.
