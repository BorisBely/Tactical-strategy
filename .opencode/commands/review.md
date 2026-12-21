---
description: Independent read-only review of the current diff
agent: reviewer
---

Проведи независимое ревью текущего диффа: $ARGUMENTS. Следуй `.opencode/agents/reviewer.md`: изучи дифф (первым — тесты), сверь с задачей/AC, проверь доказательства проверок, hot-path/модель обновления и git-гигиену. Верни `PASS` или `NEEDS_WORK` с находками по severity и `file:line`. Файлы не изменяй; итог — в чате (файл `_Docs/reviews/<пакет>-review.md` — только по запросу).
