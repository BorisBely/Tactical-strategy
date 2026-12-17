---
description: Run sequential EditMode + PlayMode gate and report artifacts
---

Запусти `Tools/gate.ps1` $ARGUMENTS. Дождись завершения, разбери `TestResults/gate/<время>/summary.json` и XML. Покажи: total/passed/failed/skipped по EditMode и PlayMode, список изменённых тест-файлов и падение числа тестов (если есть), пути артефактов. При ненулевом коде, падениях или skipped не объявляй успех; перечисли причины.
