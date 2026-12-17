---
description: Shakedown audit: wiring, dead code, test integrity, docs freshness
---

Проведи «встряску» по `_Docs/process/PlanExecutionPolicy.md`: подключение нового кода к активному пути, мёртвый код, покрытие изменённых модулей, diff тестов на ослабления/подгонку, свежесть документации и ссылок (`Tools/check-docs.ps1`), сборка/дым. Дополнительно по `_Docs/process/TestTierPolicy.md`: актуальность Long-разметки и карты областей, медленные тесты без метки после последнего full, соблюдение каденции 5 пакетов/коммитов, `quick + long == full`, отсутствие `Long`-карантина. Дай отчёт с находками по severity и ссылками `file:line`. Объём/фокус: $ARGUMENTS
