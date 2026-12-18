---
description: Run sequential EditMode + PlayMode gate and report artifacts
---

Запусти `Tools/gate.ps1` $ARGUMENTS. Дождись завершения, разбери `TestResults/gate/<время>/summary.json` и XML. Покажи: tier, excluded category, total/passed/failed/skipped и длительность по EditMode и PlayMode, `quick + long == full` (если применимо), Long-тесты затронутой области/изменённые Long-тесты, список изменённых тест-файлов, падение числа тестов (если есть), `lastFullGate` и пути артефактов. При ненулевом коде, падениях или skipped не объявляй успех; перечисли причины. Правила тиров и каденции — `_Docs/process/TestTierPolicy.md` (`D-03` внедрён: `-Tier quick|full`, `-Filter` targeted, авто-targeted Long по `Tools/test-tiers.json`).
