# Ревью пакета `RocketLauncherFix`

**Ревьюер:** субагент `reviewer` (read-only, чистый контекст), 2026-12-19.
**Проверено:** рабочее дерево поверх HEAD `210281db` (дифф + untracked тесты), `_Docs/reports/RocketLauncherFix-Report.md`, `_Docs/DECISIONS.md` (`ADR-0011`), `_Docs/CURRENT_STATE.md`, `Tools/test-tiers.json`, артефакты `TestResults/gate/20261219-*`.

## Первый проход — `NEEDS_WORK`

### blocker
Нет.

### major
1. **Route-меню «Зарядить гранатомёт» не гарантирует reload-only при исполнении приказа на якоре маршрута.** `RtsUnitMember.cs:3475-3480` для `RocketLauncherRouteOrder` с `HasTargetPosition == false` вызывал общий `TryStartOrder(bagIndex)`; при уже заряженном РПГ-7 (или `m_DebugHoldBeforeFire`) он уходил в `Aiming` и мог авторизовать/выстрелить по выбранной цели либо завершиться `Failed` вместо reload-only. Тест проверял только постановку в очередь, не исполнение на якоре.
   - **Исправлено:** `RtsUnitMember.TryActivateReachedRocketLauncherOrder` для `!HasTargetPosition` вызывает `TryStartReloadOrder(bagIndex, out _)`; если РПГ уже заряжен — приказ пропускается без aim/выстрела. Добавлен PlayMode-тест `EmptyRpg_RouteReloadOrder_ExecutesAtAnchorWithoutAimOrFire` (reload пустого на якоре без aim/выстрела; пропуск уже заряженного без aim/выстрела). Красный `TestResults/gate/20261219-014209` → зелёный `20261219-014340`, targeted зоны с Long `20261219-014515` (14/14, long=6).
2. **Выброшенный одноразовый мог остаться неактивным (невидимым, без симуляции физики), тест это маскировал.** `UnitDisposableLauncherHandler.DiscardLauncherVisual` (`:25-49`) отвязывал корень и добавлял `Rigidbody`, но не активировал его; `UnitRocketLauncherOrderController.ApplyVisualLod` (`:330-336`) / `VisualLodMath.ApplyGameObject` (`:51-54`) могли выключить hand-визуал по дистанции (`HolsterHideMeters = 45f`), а после выброса ссылка `m_HandLauncherInstance` обнулялась. Тест проверял только `activeSelf` частей и `isKinematic`.
   - **Исправлено:** `DiscardLauncherVisual` активирует корень (`_handInstance.SetActive(true)`) до отвязки/включения физики; PlayMode-тест `Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` снова проверяет `activeInHierarchy` всех 4 частей, наличие `Rigidbody` и `isKinematic=false`. Красный `20261219-014209` → зелёный `20261219-014340`.

### minor
1. **Отчёт называл `20261219-003054` зелёным прогоном.** `summary.json` этого прогона: PlayMode 1/2 Failed (`Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher`).
   - **Исправлено:** в отчёте прогон отнесён к промежуточным red до уточнения проверки LOD-корня; зелёные — `20261219-003237`/`003340` и последующие.
2. **Нет автотестов ветки «пустой РПГ-7 без ракеты» для `H`/кнопки и route-меню.**
   - **Исправлено:** добавлен PlayMode-тест `EmptyRpg_WithoutRocket_DoesNotEnterAimOrQueueOrder` (H и route-меню: нет aim-режима, нет приказа, фаза `None`).
3. **Не зафиксирован `Tools/check-docs.ps1` и отсутствовал файл ревью.**
   - **Исправлено:** файл ревью создан; результат `check-docs` фиксируется ниже после финального обновления доков.

### Проверено без замечаний (первый проход)
- Diff тестов: только добавления/усиление, удалений/`[Ignore]`/skip/ослабления ожиданий нет; красный `20261219-002847` падает на новых/усиленных проверках.
- Артефакты: `20261219-003430` (12/12, long=6), `20261219-005730` (full: EditMode 842/842, PlayMode 358/358, long=145, skipped 0, `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=false`, `success=true`), `20261219-003602` XML (842/842, 213/213).
- `Tools/test-tiers.json` был согласован с full gate; модель обновления — событийная, без новых `Update`/подписок/аллокаций в покое; дифф ограничен объёмом пакета; чужие изменения TMP/`EditorBuildSettings.asset` не тронуты; лок освобождён.
- Не проверено ревьюером: ручная приёмка в игре (human-only), прошлые heartbeat лока (командных артефактов нет), `check-docs` (ревьюеру bash ограничен git-командами), полный построчный просмотр `playmode.log` (проверены XML/`summary.json`).

## Повторный проход — `PASS`

**Вердикт:** `PASS`; blocker/major/minor, блокирующих коммит, нет.

- **major 1 (route reload-only) — закрыт:** `RtsUnitMember.cs:3480` для `!HasTargetPosition` вызывает `TryStartReloadOrder(bagIndex, out _)`; красный `20261219-014209` падал у нового теста на `Expected: None, But was: Aiming` (уже заряженный РПГ), зелёный `20261219-014340` (3/3), зона с Long `20261219-014515` (14/14, long=6), финальный full `20261219-014722` (842/842, 360/360). Тест проверяет reload пустого на якоре и пропуск уже заряженного без aim/выстрела.
- **major 2 (LOD-корень при выбросе) — закрыт:** `UnitDisposableLauncherHandler.cs:38-40` активирует корень до отвязки/физики; `RocketLauncherAlignmentPlayModeTests.cs:199` проверяет `activeInHierarchy` 4 частей + `Rigidbody`/`isKinematic=false`; красный `20261219-014209` падал на `:199`, зелёный `20261219-014340` прошёл; отчёт/`TROUBLESHOOTING`/`ADR-0011` и ручной пункт обновлены.
- **minor 1 — закрыт:** `_Docs/reports/RocketLauncherFix-Report.md` относит `20261219-003054` к промежуточному red (PlayMode 1/2 Failed), зелёные — `003237`/`003340` и далее.
- **minor 2 — закрыт:** `EmptyRpg_WithoutRocket_DoesNotEnterAimOrQueueOrder` проверяет H и route-меню без ракеты (нет aim/приказа, фаза `None`), входит во все прогоны.
- **minor 3 — закрыт:** файл ревью создан; `Tools/check-docs.ps1` — `Scanned files: 87; path references checked: 995; check-docs: OK` (итоговый прогон после merge `origin/main`), `CURRENT_STATE.md` 11 943 байт (зафиксировано в отчёте и `SESSION_LOG.md`).
- **Новые проверки:** diff тестов второго прохода — только добавления/усиление (`activeSelf` → `activeInHierarchy`), удалений/`[Ignore]`/skip/ослабления нет; `Tools/test-tiers.json` согласован с full (`842/360`, quick `842/215`, long `0/145`, `tierIntegrity.verified=true`, `testsDecreased=false`, `fullGateDue=false`, `success=true`); `git diff --check` без пробельных ошибок; дифф ограничен объёмом пакета, чужие TMP/`EditorBuildSettings.asset` не тронуты, лок освобождён; модель обновления событийная, без новых `Update`/подписок/аллокаций в покое.

### Что не проверено повторным проходом и почему
- Ручная приёмка в игре (H/кнопка, route-меню, выброшенный одноразовый при камере >45 м и у AI вне кадра) — human-only, ревьюер не запускает Unity/игру.
- История удержания/продления лока во время gate — лок сейчас свободен, прошлые heartbeat/логи командными артефактами не подтверждаются.
- Самостоятельный запуск `check-docs` и точный байтовый размер `CURRENT_STATE.md` — ревьюеру разрешены только git-команды; зафиксированный вывод согласуется с числом файлов (85 + отчёт + ревью = 87).
- Полный построчный просмотр `playmode.log` (~551 тыс. строк) — проверены `summary.json`, XML-заголовки, новые тесты и результаты; ошибки вне XML-отчётов не сканировались.
