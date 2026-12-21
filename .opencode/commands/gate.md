---
description: Run EditMode + PlayMode gate with args and report summary
---

Запусти `Tools/gate.ps1` $ARGUMENTS. Если аргументы не заданы — выбери соразмерный режим: `-Filter "<имя/область>"` (targeted) для мелкой правки или `-Tier quick` для широкой. Полный прогон (`-Tier full`) — только по прямому запросу владельца. Перед запуском проверь/возьми лок heavy `D:\UnityProjects\.opencode-lock\owner.json` (`_Docs/process/ProjectCoordination.md`); занят другим проектом — не запускать, сообщить. Дождись завершения, разбери `TestResults/gate/<время>/summary.json` и XML: покажи `tier`, `total/passed/failed/skipped` по EditMode и PlayMode, списки падений/skipped, длительность, пути артефактов. При падениях/skipped не объявляй успех; после прогона отпусти лок. Политика — `_Docs/process/TestTierPolicy.md`.
