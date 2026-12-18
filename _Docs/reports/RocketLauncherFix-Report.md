# Отчёт пакета `RocketLauncherFix` — перезарядка пустого РПГ без прицеливания и визуал выброшенного одноразового

**Дата:** 2026-12-19
**Состояние:** код, тесты, targeted/quick/full gate, документация; независимое ревью — `_Docs/reviews/RocketLauncherFix-review.md` (первый проход `NEEDS_WORK` → исправления → повторный проход — см. `Ревью`); коммит пакета — один коммит после ревью (`_Docs/SESSION_LOG.md`).
**Запрос владельца:** (1) при незаряженном гранатомёте не входить в прицеливание, а сразу перезаряжать без ожидания клика; (2) при выбросе одноразового спавнить весь визуал, а не один маленький элемент.
**Решение/контракт:** `ADR-0011` в `_Docs/DECISIONS.md`.

## 1. Что было сломано

- **Пустой РПГ-7 и режим прицеливания.** `RtsUnitSelectionManager.CommandSelectedRocketLauncher()` проверял `NeedsReloadBeforeFirstShot()`, но даже при пустом РПГ-7 с ракетой в сумке вызывал `TryEnterRocketAimMode()`: включался маркер прицеливания и ожидался ЛКМ. Только `ConfirmRocketAim()` → `TryStartManualPointOrder()` запускал `ReloadOnlyRoutine`. В route-меню пункт «Зарядить гранатомёт» вёл в `BeginRouteRocketPlanningFromMenu()` → `BeginRocketAimMode()`, тоже требуя клик по цели; `payload` с `bagIndex` не использовался. При исполнении route-приказа `HasTargetPosition == false` `RtsUnitMember` вызывал общий `TryStartOrder(bagIndex)`, который при уже заряженном РПГ-7 уходил в aim/fire вместо reload-only.
- **Визуал выброшенного одноразового.** `RocketLauncherVisualUtility.ApplyLoadedRocketVisual()` в fallback искал подстроки `Rocket`/`Missile` в именах дочерних объектов. У `Equipped_DisposableLauncher.prefab` нет `RocketSocket`, а меши называются `SM_Wep_RocketLauncher_01`, `SM_Wep_RocketLauncher_Handle_01`, `SM_Wep_RocketLauncher_Handle_02`: при `ApplyLoadedRocketVisual(..., false)` в `UnitDisposableLauncherHandler.DiscardLauncherVisual()` и после выстрела (`UnitRocketLauncherOrderController.TrySpawnProjectile`) скрывались все три, оставался только `polySurface801` — «один маленький элемент». Дополнительно `DiscardLauncherVisual` не включал корень, если `ApplyVisualLod` успел выключить hand-визуал по дистанции: выброшенная труба оставалась невидимой и физически неактивной. Проблемы — из исходной реализации гранатомётов (`e1b2e454`), не из последних merge/пакетов.

## 2. Изменения

**Игровая логика:**
- `Assets/_Scripts/Unit/RocketLaunchers/UnitRocketLauncherOrderController.cs`: `TryStartReloadOrder(...)` — проверка фазы/busy, валидности `Rpg7`, незаряженности и ракеты в сумке, затем `TryStartOrderInternal(..., _forceReloadOnly: true)` → существующий `ReloadOnlyRoutine` (`Reloading`, без aim/выстрела). `CanReloadLauncher(int)` — проверка возможности перезарядки конкретного слота для route-меню. `TryStartOrderInternal` получил флаг `_forceReloadOnly`, который гарантирует reload-only даже при включённом debug-hold. `RocketLauncherOrderPhase.cs`: deny-код `AlreadyLoaded = 8`.
- `Assets/_Scripts/Unit/RtsUnitSelectionManager.cs`: `CommandSelectedRocketLauncher()` для пустого РПГ-7 с ракетой отменяет move-preview/rotate и сразу вызывает `TryStartReloadOrder()`, без `TryEnterRocketAimMode()`, маркера и клика; без ракеты — прежнее сообщение; заряженный РПГ и одноразовый — прежний aim-flow. Route-меню: `TryQueueRouteRocketReloadOnly()` по `payload`-`bagIndex` для пустого РПГ-7 сразу ставит `RocketLauncherRouteOrder` с `HasTargetPosition = false` (reload-only в точке маршрута), без aim/клика; нет ракеты — сообщение; заряженный/одноразовый — прежнее планирование цели. Подсказка aim-режима больше не содержит ветку «первый клик — зарядка».
- `Assets/_Scripts/Unit/RtsUnitMember.cs`: при достижении якоря для `RocketLauncherRouteOrder` с `HasTargetPosition == false` вызывается `TryStartReloadOrder(bagIndex, out _)` (а не общий `TryStartOrder(bagIndex)`): reload-only приказ всегда остаётся reload-only; если РПГ уже заряжен — приказ пропускается без aim/выстрела.
- `Assets/_Scripts/Unit/RocketLaunchers/UnitDisposableLauncherHandler.cs`: `DiscardLauncherVisual()` перед отвязкой/физикой активирует корень (`_handInstance.SetActive(true)`), чтобы LOD-выключенный hand-визуал после выброса был видим и симулировался `Rigidbody`.
- `Assets/_Scripts/Unit/RocketLaunchers/RocketLauncherVisualUtility.cs`: `IsRocketPartName()` / `ContainsStandaloneToken()` — совпадение `Rocket`/`Missile` только как отдельного токена (границы — не буквы/цифры); общий helper используется и fallback’ом, и редакторским `RocketLauncherEquippedIkSetup.EnsureRocketSocket()`. `SM_Wep_RPG_Rocket_01` по-прежнему скрывается без заряда, `SM_Wep_RocketLauncher_*` — нет. Префабы и `RocketSocket` не менялись; явный `RocketSocket` остаётся приоритетным.

**Тесты (diff первым):**
- **Добавлено:** `Assets/_Tests/EditMode/RocketLauncherVisualUtilityTests.cs` (+ `.meta`) — 2 EditMode-теста: `Disposable_ApplyUnloaded_KeepsAllLauncherMeshPartsVisible` (все 4 меша одноразового активны после `ApplyLoadedRocketVisual(..., false)`), `Rpg7_ApplyLoadedState_TogglesRocketSocketAndKeepsBodyVisible` (сокет/ракета переключаются, корпус `SM_Wep_RPG_01` виден).
- **Изменено (усиление, без ослабления):** `Assets/_Tests/PlayMode/RocketLauncherAlignmentPlayModeTests.cs` — существующий `Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` дополнительно проверяет, что отброшенный корень не уничтожен, имеет активный `Rigidbody`, а все 4 визуальные части (`SM_Wep_RocketLauncher_01`, `Handle_01`, `Handle_02`, `polySurface801`) остаются `activeInHierarchy = true`.
- **Добавлено:** `Assets/_Tests/PlayMode/RocketLauncherReloadFirstShotPlayModeTests.cs` — 4 PlayMode-теста: `EmptyRpg_CommandSelectedRocketLauncher_StartsReloadWithoutAimModeOrClick` (H на пустом РПГ сразу `Reloading`, `IsRocketAimMode == false`, без выстрела, после завершения заряжен; заряженный РПГ входит в aim-режим и ждёт клик), `EmptyRpg_RouteMenuReload_QueuesReloadOnlyWithoutAimMode` (route-меню «Зарядить гранатомёт» ставит reload-only приказ без aim), `EmptyRpg_RouteReloadOrder_ExecutesAtAnchorWithoutAimOrFire` (исполнение reload-only route-приказа на якоре: reload без aim/выстрела; для уже заряженного РПГ приказ пропускается без aim/выстрела), `EmptyRpg_WithoutRocket_DoesNotEnterAimOrQueueOrder` (пустой РПГ без ракеты: H и route-меню не входят в aim и не ставят приказ). Существующие тесты файла не менялись.
- **Удалено/пропущено:** 0; `[Ignore]`/skip не добавлялись; ожидания существующих тестов не ослаблялись.
- `Tools/test-tiers.json`: `expectedCounts` — full EditMode **842** / PlayMode **360**, quick EditMode **842** / PlayMode **215**, Long 0 / **145** (`215 + 145 == 360`).

## 3. Доказательства (red → green)

| Этап | Артефакт | Результат |
|---|---|---|
| Красный targeted (до фикса) | `TestResults/gate/20261219-002847/summary.json` | EditMode 1/2: Failed `Disposable_ApplyUnloaded_KeepsAllLauncherMeshPartsVisible` («Disposable visual part 'SM_Wep_RocketLauncher_01' was hidden…»); PlayMode 0/2: Failed `Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` («Discarded disposable visual part…is hidden») и `EmptyRpg_CommandSelectedRocketLauncher_StartsReloadWithoutAimModeOrClick` («empty RPG must not enter aim mode»); `Rpg7_ApplyLoadedState…` Passed |
| Промежуточный red до уточнения теста LOD | `TestResults/gate/20261219-003054/summary.json` | EditMode 2/2 Passed; PlayMode 1/2 Failed: `Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` (проверка `activeInHierarchy` выявила неактивный корень) — не считается зелёным |
| Зелёный targeted | `20261219-003237`, `20261219-003340` | Visual EditMode 2/2; reload PlayMode 2/2; route-меню EditMode 2/2, PlayMode 1/1 |
| Зелёный targeted затронутой зоны, включая Long | `TestResults/gate/20261219-003430/summary.json` | EditMode 2/2; PlayMode 12/12 (long=6, включая `RocketLauncherAnimationDiagnosticsPlayModeTests`) |
| Основная часть quick | `TestResults/gate/20261219-003602/editmode.xml`, `playmode.xml` | EditMode 842/842, PlayMode quick 213/213; прогон был прерван владельцем на этапе авто-targeted Long, итоговый `summary.json` quick не сформирован |
| Красный targeted по замечаниям ревью | `TestResults/gate/20261219-014209/summary.json` | EditMode 2/2 Passed; PlayMode 1/3 Passed: Failed `Disposable_PointOrderFiresOnceAndAlwaysRemovesLauncher` (`activeInHierarchy`, LOD-корень) и `EmptyRpg_RouteReloadOrder_ExecutesAtAnchorWithoutAimOrFire` (route-приказ уходил в aim); guard без ракеты Passed |
| Зелёный targeted по замечаниям ревью | `TestResults/gate/20261219-014340/summary.json` | EditMode 2/2 Passed; PlayMode 3/3 Passed |
| Зелёный targeted затронутой зоны после ревью, включая Long | `TestResults/gate/20261219-014515/summary.json` | EditMode 2/2; PlayMode 14/14 (long=6) |
| **Финальный полный gate** | **`TestResults/gate/20261219-014722/summary.json`** | **EditMode 842/842; PlayMode 360/360 (long=145); skipped 0; `tierIntegrity.verified=true` (`quick 215 + long 145 == full 360`); `testsDecreased=false`; `fullGateDue=false`; `commitsSinceLastFull=0`; `success=true`** |

## 4. Модель обновления и производительность

- Полоса: `cold` (правки в обработчиках команд/меню и в синхронизации визуала при спавне/выстреле/выбросе). Новых `Update`/`LateUpdate`/`FixedUpdate`, покадровых обходов, подписок и managed-аллокаций в покое нет. Проверка имени части выполняется только при `ApplyLoadedRocketVisual` (спавн/выстрел/выброс/обновление holster по событию). Замеры baseline/after не требуются; `_Docs/PERF_LOG.md` не менялся.

## 5. Координация / отклонения / ограничения

- Heavy-этапы (targeted, quick, full) выполнялись с общим локом `D:\UnityProjects\.opencode-lock\owner.json`; heartbeat/`expiresAt` продлевались; после завершения финального полного gate `20261219-014722` лок удалён. Оба полных gate шли в фоне, прогресс мониторился; Unity Editor не открывался. Light-этапы (код/тесты/доки, ревью) — без лока; один пишущий агент; посторонние изменения TMP fallback/`EditorBuildSettings.asset` не трогались.
- Первый quick-прогон после основной части перешёл в авто-targeted Long (изменены файлы зоны `facing-movement-ai`) и был прерван владельцем; вместо него выполнены targeted зоны с Long и полный gate. После исправлений по ревью быстрый/целевой прогон зоны с Long выполнен, финальный полный gate перезапущен на итоговом коде.
- В PlayMode-проверке выброшенного одноразового части проверяются по `activeInHierarchy`; `DiscardLauncherVisual` принудительно активирует корень, поэтому проверка ловит LOD-скрытие. Наличие `Rigidbody`, `isKinematic=false` и активность всех 4 частей проверены. Полная визуальная приёмка в сцене — human-only.
- Fallback `ApplyLoadedRocketVisual` остаётся по имени (с токенными границами); для новых префабов предпочтителен явный `RocketSocket`. Выбор конкретного заряженного ствола из route-меню при нескольких гранатомётах вне reload-only пути не менялся.
- `Tools/check-docs.ps1`: `Scanned files: 87; path references checked: 995; check-docs: OK` (после merge `origin/main` и обновления доков/ревью, `CURRENT_STATE.md` — 11 943 байт).

## 6. Ручная проверка (human-only — не выполнялась агентом)

- [ ] В игре: выделить юнита с пустым РПГ-7 и ракетой в сумке → `H` (или кнопка «Зарядить гранатомёт»): сразу начинается перезарядка, без маркера/прицеливания и без клика; выстрела нет; после перезарядки `H` открывает прицеливание, ЛКМ — выстрел.
- [ ] Пустой РПГ-7 без ракеты: `H` показывает сообщение, прицеливание не включается.
- [ ] Route-меню на маршруте → «Зарядить гранатомёт» для пустого РПГ-7: ставится reload-only приказ у точки маршрута, без выбора цели/клика; при достижении якоря РПГ заряжается без выстрела; заряженный/одноразовый по-прежнему открывают выбор цели.
- [ ] Одноразовый: после выстрела/выброса на земле оказывается полный визуал трубы (корпус + рукоятки + `polySurface801`) с физикой; у РПГ-7 ракета в трубе скрывается после выстрела и появляется после зарядки.
- [ ] Выброс одноразового при камере дальше 45 м (или у AI вне кадра): труба видима и падает с физикой (корень активируется в `DiscardLauncherVisual`).

## 7. Ревью

- `_Docs/reviews/RocketLauncherFix-review.md`: первый проход `NEEDS_WORK` — 2 major (route-приказ с `HasTargetPosition=false` мог уйти в aim/fire; выброшенный одноразовый мог остаться неактивным после LOD) и 3 minor (неверная запись `20261219-003054` как зелёного; нет тестов ветки «без ракеты»; не зафиксирован `check-docs`/отсутствовал файл ревью). Все замечания закрыты правками кода/тестов/отчёта; **повторный проход — `PASS`**, новых blocker/major/minor нет; `Tools/check-docs.ps1` — OK.
