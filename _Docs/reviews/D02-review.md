# Ревью пакета `D-02` — закрытие исходных падений baseline

**Ревьюер:** субагент `general` в чистом контексте по правилам `.opencode/agents/reviewer.md` (read-only).
**Дата:** 2026-12-17.
**Предмет:** правки `D-02` в рабочем дереве поверх `b31b4801` (ассет шаблонов, два теста, документы).
**Вердикт первого прохода:** `NEEDS_WORK`.
**Вердикт повторного прохода:** `PASS`.

## Первый проход (`NEEDS_WORK`)

### major

1. **`Assets/_Tests/EditMode/DetectionProcessorChangeSemanticsTests.cs:32-37` — тест не доказывал коалесинг варианта C.** `revisionBeforeMaintenance` снимался после `ApplySyntheticSound`, поэтому тест не отличал вариант C от отвергнутого A (немедленный инкремент ревизии в `MarkContactsChanged` + ещё один на maintenance-тике). Отчёт утверждал проверку «применение звука не меняет ревизию мгновенно», которой не было.

### minor

2. **`_Docs/reports/D02-Fix-Report.md:32,40`** — не отражены промежуточные красные прогоны `20261217-205539` и `20261217-205656` при отладке тайминга флейка.
3. **`_Docs/reports/D02-Fix-Report.md:10`** — `CURRENT_STATE.md` и `SESSION_LOG.md` указаны как изменённые до их фактического обновления (ожидаемо после gate).

### Проверено без замечаний

- Ассет: ровно 24 замены `head.item.helmet.kevlar_1` → `<templateId>.head.item.helmet.kevlar_1`, все уникальны, структура YAML цела.
- `SampleSceneSmokeTest.cs:29,38,115-140`: заморозка `Time.timeScale = 0f` на один кадр перед проверками `IsInTransition`, сброс в `SetUp`/`TearDown`, ассерты усилены диагностикой; mutation-check с `Animator.Play` (`20261217-210246`, 0/2) падает, после возврата кода `20261217-210338` 2/2.
- Продакшн-код не менялся: `git diff -- Assets/_Scripts` пуст.
- Артефакты `204944` (9/7/2), `205040` (6/6), `205836` (9/9), `210246` (0/2), `210338` (2/2), серия 8 зелёных прогонов подтверждены.

## Повторный проход (`PASS`)

Закрыто:
- **major по звуку:** `DetectionProcessorChangeSemanticsTests.cs:32-60` — ревизия и подписка на `ContactsChanged` фиксируются до `ApplySyntheticSound`; сразу после звука проверяются неизменность `PerceptionRevision` и `contactsChangedCount == 0`; `Advance(0f, 0f)` даёт `+1` к ревизии и `1` событие; затухание ничего не меняет; истечение срока даёт `+1` и `2` события. Тест ловит и A, и B; прежние проверки сохранены, ослаблений нет. Продакшн-код не менялся. Артефакт `TestResults/gate/20261217-211115` (9/9).
- **minor по отчёту:** добавлены промежуточные красные `205539`/`205656`, полный список 8 зелёных прогонов, `CURRENT_STATE`/`SESSION_LOG` вынесены в обновление после gate; ссылки на `211115` и проверку счётчика событий согласованы в отчёте, ADR-0005 и `OPEN_ITEMS.md`.

На момент повторного прохода не проверено:
- Финальный полный gate (запущен после вердикта; артефакт ожидается `TestResults/gate/20261217-211243/`).
- `Tools/check-docs.ps1` (read-only ревьюер не запускал).
- Ручная визуальная приёмка затвора/звука — human-only.
- Посторонние модификации TMP fallback-ассета и `ProjectSettings/EditorBuildSettings.asset` не оценивались.

## Закрытие после gate

Финальный полный gate `TestResults/gate/20261217-211243/summary.json`: EditMode 815/815 passed, PlayMode 328/328 passed, skipped 0, failed 0, `testsDecreased=false`, `success=true`. `D-02` закрыт; подробности — `_Docs/reports/D02-Fix-Report.md`.
