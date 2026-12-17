# Отчёт пакета `D-02` — закрытие исходных падений baseline

**Состояние:** выполнен — правки, точечные прогоны, независимое ревью (`PASS`) и полный `Tools/gate.ps1` (`TestResults/gate/20261217-211243/`) завершены; EditMode 815/815, PlayMode 328/328, `success=true`, `D-02` и `Q-02` закрыты.
**HEAD / baseline:** `b31b4801`; исходный baseline `TestResults/gate/20261217-133653`; перед пакетом полный gate `20261217-201103` (EditMode 815/813 — только 2 падения `D-02`, PlayMode 328/328); коммит пакета — `5b682a3c`.
**План и пункты контракта:** `_Docs/OPEN_ITEMS.md` (`D-02`, `Q-02`), решение владельца 2026-12-17: вариант C по `Q-02` и порядок «ID шаблонов → флейк затвора → звук».
**Изменённые файлы:**
- `Assets/GameData/Profile/EquipmentTemplateLibrary.asset`;
- `Assets/_Tests/EditMode/DetectionProcessorChangeSemanticsTests.cs`;
- `Assets/_Tests/PlayMode/SampleSceneSmokeTest.cs`;
- `_Docs/reports/D02-Fix-Report.md`, `_Docs/reviews/D02-review.md`, `_Docs/DECISIONS.md`, `_Docs/OPEN_ITEMS.md`, `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md`.

## Реализованное поведение

- **Уникальные ID шлемов:** в 24 шаблонах `EquipmentTemplateLibrary.asset` повторявшийся `head.item.helmet.kevlar_1` заменён на уникальный `<templateId>.head.item.helmet.kevlar_1` (например, `builtin.ak47.head.item.helmet.kevlar_1`); изменены только 24 строки `m_TemplateEntryId`, количество шаблонов и остальные поля не тронуты.
- **Контракт звука (`ADR-0005`, `Q-02` → C):** звуковые события по-прежнему коалесятся до планового maintenance-тика 4 Гц (`OnSoundEventsApplied` → `MarkContactsChanged`, `RaiseContactsChanged` на `Advance`/тике). Публичный контракт: `PerceptionRevision` и событие `ContactsChanged` выдаются при рассылке (`RaiseContactsChanged`), а не в момент постановки в очередь. Тест `SoundConfidenceDecay_DoesNotRaiseContactsChanged_UntilEvidenceExpires` теперь явно проверяет: до звука и сразу после `ApplySyntheticSound` ревизия и счётчик `ContactsChanged` не меняются; один плановый тик `Advance(0f, 0f)` даёт ровно `+1` к ревизии и `1` событие; затухание ревизию и счётчик не меняет; истечение срока даёт `+1` и `2` события. Это ловит и немедленную рассылку (B), и немедленный инкремент ревизии (A). Продакшн-код `DetectionProcessor` не менялся.
- **Флейк `ManualBoltCycle_Crouch_UsesPresentationCrossFades`:** причина — проверка `IsInTransition` после целого кадра могла не застать переход (0.14 с вход / 0.22 с выход) при длинном кадре; сам crossfade в коде правильный. Тест теперь замораживает масштаб времени на один кадр перед каждой проверкой перехода (`Time.timeScale = 0f` → `yield return null` → `Time.timeScale = 1f`), поэтому Animator успевает активировать переход, но не успевает его завершить; `SetUp`/`TearDown` возвращают `Time.timeScale = 1f`. Проверки не ослаблены: при подмене crossfade на мгновенный `Animator.Play` тест падает (mutation-check).

## Модель обновления и покой

Не применимо: пакет меняет данные шаблонов и тесты; продакшн-механики и покадровые пути не изменялись. Коалесинг звука и модель обновления `DetectionProcessor` сохранены без изменений.

## Перф-полоса

`cold`: изменены только ассет данных и тесты, runtime-код не менялся; замеры не требуются.

## Таблица AC → доказательство

| ID | Что доказываем | Как проверено | Артефакт | Статус |
|---|---|---|---|---|
| D1 | Все ID записей шаблонов уникальны, шаблонов 24 | Красный `EquipmentTemplateMigrationTests` до правки → зелёный после | Red `TestResults/gate/20261217-204944` (9/7/2, оба `D-02`); green `20261217-205040` (`EquipmentTemplateMigrationTests` 6/6) | закрыто точечно |
| D2 | Контракт звука C: рассылка на плановом тике, затухание не шлёт, истечение +1; отвергнутые A/B ловятся | Обновлённый тест: ревизия и `ContactsChanged` не меняются сразу после `ApplySyntheticSound`, плановый тик даёт `+1`/`1`, затухание — без изменений, истечение — `+1`/`2`; ADR-0005, `Q-02` закрыт | Red `20261217-204944`; green `20261217-205836` и `20261217-211115` (`EquipmentTemplateMigrationTests;DetectionProcessorChangeSemanticsTests` 9/9) | закрыто точечно |
| D3 | Флейк затвора не зависит от длины кадра; снап по-прежнему ловится | 8 повторных прогонов подряд после фикса; mutation-check с `Animator.Play` → оба варианта падают; после отката мутации зелёный | До фикса: 7 изолированных зелёных (флейк не воспроизвёлся); промежуточные красные при отладке тайминга: `20261217-205539` (0/2, synchronous check до update Animator), `20261217-205656` (0/2, exit crossfade без ожидания кадра); после: `20261217-205746` и серия 8/8 зелёных (`205903`, `205930`, `205957`, `210023`, `210049`, `210115`, `210140`, `210207`); mutation-check red `20261217-210246` (0/2 passed, «snapped into its different starting grip without a crossfade»); возврат кода — green `20261217-210338` (2/2) | закрыто точечно |
| D4 | Независимое ревью и полный gate без падений | Ревью: первый проход `NEEDS_WORK` (тест звука не проверял ревизию до/после звука), после правок — `PASS`; полный gate | `_Docs/reviews/D02-review.md`; `TestResults/gate/20261217-211243/summary.json`: EditMode 815/815, PlayMode 328/328, skipped 0, `testsDecreased=false`, `success=true` | закрыто |

## Автотесты

- `Tools/gate.ps1 -EditModeOnly -Filter "EquipmentTemplateMigrationTests;DetectionProcessorChangeSemanticsTests"` (до правок) → `TestResults/gate/20261217-204944`: 9 total / 7 passed / 2 failed (`SoundConfidenceDecay...`, `TemplateLibrary_IdsAreUnique`).
- `Tools/gate.ps1 -EditModeOnly -Filter "EquipmentTemplateMigrationTests"` → `20261217-205040`: 6/6 passed.
- `Tools/gate.ps1 -EditModeOnly -Filter "EquipmentTemplateMigrationTests;DetectionProcessorChangeSemanticsTests"` → `20261217-205836` и после усиления проверки событий `20261217-211115`: 9/9 passed.
- `Tools/gate.ps1 -PlayModeOnly -Filter "ManualBoltCycle_Crouch_UsesPresentationCrossFades"`: до правки 7 прогонов зелёные (флейк не воспроизведён); промежуточные отладочные красные `205539` (0/2) и `205656` (0/2); после правки — `20261217-205746` 2/2 и серия из 8 прогонов 8/8 зелёных (`205903`, `205930`, `205957`, `210023`, `210049`, `210115`, `210140`, `210207`); mutation-check `210246` 0/2; после отката `210338` 2/2.
- Diff тестов: изменено — `DetectionProcessorChangeSemanticsTests.cs` (проверка коалесинга до/после планового тика, счётчик `ContactsChanged`, прежние проверки затухания/истечения сохранены), `SampleSceneSmokeTest.cs` (заморозка времени на кадр проверки перехода + сброс `Time.timeScale` в SetUp/TearDown, сообщения с диагностикой); добавлено/удалено тестов — нет, ассерты не ослаблены.
- Промежуточные артефакты полного gate до пакета: `20261217-201103` — EditMode 815/813 (2 `D-02`), PlayMode 328/328.

## Ревью

- `_Docs/reviews/D02-review.md`: первый проход `NEEDS_WORK` (major — тест звука снимал ревизию после `ApplySyntheticSound` и не отличал вариант C от A; minor — неполный список артефактов/файлов в отчёте); после правок — `PASS`, новых находок нет.

## Не проверено

- Ручная визуальная приёмка: анимация ручного затвора в приседе в реальном SampleScene, звуковое оповещение в бою — human-only.
- В рабочем дереве остаются не относящиеся к пакету модификации TMP fallback-ассета и `ProjectSettings/EditorBuildSettings.asset` (line-ending/stat без контентного диффа) — не трогать и не коммитить.

## Gate

- Выполнен: `Tools/gate.ps1` → `TestResults/gate/20261217-211243/summary.json`: EditMode 815 total / 815 passed / 0 failed / 0 skipped; PlayMode 328 / 328 / 0 / 0; `testsDecreased=false`; `success=true`. Изменённые тесты в gate: `DetectionProcessorChangeSemanticsTests.cs`, `SampleSceneSmokeTest.cs`.
- Точечные: EditMode `20261217-211115` 9/9; PlayMode `20261217-210338` 2/2 после возврата mutation-check и серия 8/8 зелёных.
