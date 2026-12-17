---
description: Independent read-only review of the current diff against plan and AC
agent: reviewer
---

Проведи независимое ревью текущего пакета: $ARGUMENTS. Следуй своей инструкции ревьюера: прочитай контракт/план/AC, изучи дифф и первым дифф тестов, проверь артефакт gate и tier-правила (`_Docs/process/TestTierPolicy.md`: tier в summary, targeted Long затронутой области/изменённых тестов, непросроченный full по каденции 5, отсутствие ослаблений), верни `PASS` или `NEEDS_WORK` с находками по severity и `file:line`. Файлы не изменяй.
