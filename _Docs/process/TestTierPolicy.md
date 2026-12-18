# Политика тиров тестов и приёмки (стоимость запуска)

**Статус:** принято 2026-12-17 (`ADR-0006`); механика тиров внедрена 2026-12-18 (`D-03` closed): `Tools/gate.ps1 -Tier quick|full` и `-Filter` (targeted), `Tools/test-tiers.json` (карта областей→Long и пер-тир baseline/expected counts), разметка `[Category("Long")]` по §2, авто-targeted Long по изменённым путям/тестам, `tierIntegrity`/`lastFullGate`/каденция в `summary.json`. Доказательства — `_Docs/reports/D03-TestTiers-Report.md`, `TestResults/gate/20261218-103921` (quick), `20261218-110031` (full), `20261218-115551` (quick + авто-targeted Long), `20261218-131030` (второй подряд quick) и `_Docs/Metrics/D-03/`; полный `Tools/gate.ps1` (`-Tier full`, default) остаётся каноническим. Открыты `D-04` (пилот/аудит) и `M-02` (пилотные замеры) в `_Docs/OPEN_ITEMS.md`; в проекте, где `-Tier` ещё не внедрён, действует полный gate, `D-03` остаётся открытым (quick не имитировать `[Ignore]`/пропуском). Координация heavy-запусков (общий лок системы) — `_Docs/process/ProjectCoordination.md`.

**Назначение:** управлять частотой прогона тестов по стоимости запуска, не пропуская и не ослабляя проверки. Дешёвые и широкие тесты идут часто, тяжёлые — по каденции и триггерам; тест не пропускается (`[Ignore]`/skip запрещены), меняется только расписание.

---

## 1. Принципы

1. **Тест не пропускается, а переносится по расписанию.** Тяжёлые тесты помечаются явной категорией `Long`; полный набор остаётся каноническим.
2. **Сначала измерить, потом делить.** Разметка опирается на фактические длительности, долю в общем времени, внешние ресурсы и wall-clock-ожидания. После каждого full-прогона фиксируется топ медленных тестов; новый медленный тест без метки — задача на разметку.
3. **Порог — по стоимости и риску, а не по названию.** Микро-перф и correctness-тесты, не создающие существенной нагрузки, остаются в quick.
4. **Quick — рабочий tier по умолчанию, full — канонический.** Скрипт `gate.ps1` по умолчанию запускает `full` (обратная совместимость); в рабочем цикле пакета используется quick, полный — по каденции и триггерам.
5. **Защита от слепых зон:** карта «путь/модуль → тяжёлые тесты»; изменение покрытого пути или изменённый/новый Long-тест обязывают запустить соответствующие Long-тесты targeted в этом же пакете.
6. **Tier не ослабляет проверки:** `quick` — полный набор платформы минус явно помеченные `Long`; проверяется `quick_count + long_count == full_count`.
7. **Полный прогон обязателен по триггерам и каденции:** конец этапа/вехи; каждые **5 пакетов/коммитов** (совмещается с shakedown/аудитом каждые 3–5 пакетов); перед ручной приёмкой/релизом/merge; после крупного общего рефакторинга; по запросу владельца.
8. **Учёт последнего full обязателен:** в `_Docs/CURRENT_STATE.md` и отчёте пакета — дата, коммит, артефакт и результат последнего полного прогона. Просрочка — открытый `D-`/`M-`, а не «забыли». Красный полный прогон блокирует приёмку этапа.
9. **Изменённые и новые тесты гоняются всегда:** не-Long попадает в quick автоматически; Long — targeted (или full) в том же пакете.
10. **Флаки не прячутся в Long.** Перевод в Long — расписание, а не карантин; флак ведётся отдельным `D-`, лечится детерминированными метриками/допусками.
11. **Честный статус:** в `summary.json` пишутся tier, исключённая категория, число тестов, длительность, изменённые файлы/тесты, фильтр, `last_full_gate`; сравнение «число тестов не уменьшилось» — только с предыдущим прогоном того же tier/baseline.
12. **Правило действует только когда записано в DoD и проверяется ревьюером.**

---

## 2. Замер и принятая разметка Long (решение владельца 2026-12-17)

Замер по baseline `TestResults/gate/20261217-133653` (PlayMode: 325 тестов, 3029 с тестов, полный прогон ~54–55 мин; EditMode: 768 тестов, 14 с тестов при ~1 мин старта Unity):

- 4 фикстуры из 38 (10.5%) дают ~72% времени PlayMode; явные диагностические/measurement-фикстуры — ещё ~1%; 8 отдельных тестов ≥15 с — ещё ~5%.
- **PlayMode Long (fixture-level `[Category("Long")]`):** `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `MissionPrepSquadBoardPlayModeTests`, `BaseCampLegacyIntegrationPlayModeTests`, `CombatReactionMeasurementPlayModeTests`, `RocketLauncherAnimationDiagnosticsPlayModeTests`, `SquadHudPerfPlayModeTests` (добавлена в `HUD-01`: замер 37–90 с > 15 с).
- **PlayMode Long (test-level, отдельные тесты ≥15 с вне этих фикстур):** `SampleSceneSmokeTest.SampleScene_Runs300Frames_WithoutErrors`, `RoutePlanHoldTests.PlannedRoute_WaitsAtStart_ThenReleasesByWaitGroups`, `SquadMoveTests.Squad_IssueGroupMove_AllArrive_WithSpread`, `FastMoveReadyPlayModeTests.InterruptThenNewFast_TakesFreshHipFireSnapshot`, `CampRosterPlayModeTests.PresetScreen_ShowsRosterAndTemplates_AndAppliesTemplate`, `AIUnitImmediateThreatPlayModeTests.ClearWindow_RemovesThreatImmediately`, `GroupFormationPlayModeTests.Wall_GroupReachesTargetAndStaysOnNavMesh`, `VisionPerceptionTests.PeripheralZone_61Degrees_RespectsRangeBoundary`.
- **Исключение по параметризации:** `SampleSceneSmokeTest.MagazineAndTubeWeapons_DrainReloadAndFireAgain` остаётся quick целиком (не дробим параметризованные кейсы; fire-regression guard остаётся в быстром контуре).
- **Критерий Long:** тяжёлая фикстура целиком или отдельный тест с замеренной длительностью ≥15 с по baseline; EditMode Long не размечается (запрещён валидацией карты); guard-тесты (например, `MagazineAndTubeWeapons`) остаются quick. Разметка — только по замеру, не по названию/предположению.
- **EditMode:** `Long` не размечается, quick EditMode = full. Причина: экономия ~8–9 с тестов не оправдывает потерю быстрых guard-тестов и оверхед старта Unity; пересмотреть при росте EditMode.
- Фактические counts после `D-03` (`Tools/test-tiers.json` → `expectedCounts`, проверено `tierIntegrity`): full EditMode 815 / PlayMode 340; quick EditMode 815 / PlayMode 196; Long EditMode 0 / PlayMode 144 (7 фикстур + 8 тестов); `quick(196)+long(144)==full(340)`. Замеры (PlayMode-время тестов; `testsDurationSeconds` включает EditMode): quick `20261218-103921` — PlayMode 683.9 с (всего 699.1 с), `115551` — PlayMode 560.4 с + авто-targeted Long 2/2 за 24.0 с (всего 606.7 с), `131030` — PlayMode 630.4 с (всего 655.4 с; ~14–15 мин с оверхедом); full `20261218-110031` — PlayMode 2830.9 с (~50 мин с оверхедом; всего 2844.6 с). Ускорение quick относительно full по времени тестов ~4×. Попутно подтверждено отсутствие ложного `testsDecreased`: второй quick `20261218-131030` сравнивался с предыдущим quick `20261218-115551` (196=196), а не с full.
- Новые фикстуры/тесты после 2026-12-17 (например, `UnitAnimatorWeaponModePerformanceTests`) остаются quick, пока замер не покажет превышение порога; микро-перф под порогом в Long не переводится.

---

## 3. Tier-ы и матрица запуска

- **`full`** — все тесты платформы; канонический набор; default `Tools/gate.ps1`.
- **`quick`** — все тесты платформы, кроме категории `Long` (`-testCategory "!Long"`); рабочий tier по умолчанию после `D-03`.
- **`targeted`** — конкретные тесты/классы через `-Filter`, **без** исключения `Long`.

| Ситуация | Запуск |
|---|---|
| Обычная правка | `quick` (после `D-03`) |
| Правка тестов / новый тест | `quick` + `targeted` изменённых Long-тестов (не-Long уже в quick) |
| Правка модуля/пути, покрытого Long-тестом | `quick` + `targeted` Long-тестов из карты областей |
| Конец этапа / каждые 5 пакетов / перед приёмкой | `full` |
| Флак-тест | отдельный карантин `D-`, не маскировать tier-ом |

После внедрения `D-03` (2026-12-18) применяются правила §3; запрещено имитировать quick, помечая падающие/флакующие тесты `Long` или пропуская их. Полный `Tools/gate.ps1` (`-Tier full`, default) остаётся каноническим.

---

## 4. Механика раннера (внедрена `D-03`)

- `Tools/gate.ps1 -Tier quick|full` (default `full`); `-Filter` — targeted без исключения Long; quick передаёт тест-раннеру `-testCategory "!Long"`.
- Автозащита quick: изменённые пути (`git diff HEAD`, untracked, `BaseRef..HEAD`) сверяются с картой `Tools/test-tiers.json`; изменённые/новые Long-тесты определяются по файлу/классу/атрибуту. При необходимости выполняется отдельный targeted-проход; в summary — причина, список тестов и результат.
- `summary.json` содержит: `tier`, `excludedCategory`, `durationSeconds`, `changedFiles`, `changedTestFiles`, `filter`, `lastFullGate`, `tierIntegrity` (`quick + long == full`), `testsDecreased` (только тот же tier/filter), топ медленных неразмеченных тестов; по платформам (`platforms.*`) — `total/passed/failed/skipped`, `failedTests`, `skippedTests`, `durationSeconds`.
- Защита от ошибок: `total > 0`, `skipped == 0`, `failed == 0`, `quick_count + long_count == full_count`; для quick — свой baseline/предыдущий quick-summary; для full — полный baseline.
- Карта областей покрывает `Assets/_Scripts`, `Assets/Scenes`, `Assets/GameData` и связанные ассеты (`Assets/Animations`, `Assets/Prefabs`, `Assets/Models`, `Assets/Audio`, `Assets/SFX`, `Assets/Materials`, `Assets/Settings`, `Assets/Resources`, `Assets/_Scripts/Editor`, корневые `Assets/_Scripts/*.cs`); изменение списка `Long` и карты — только через ревью/владельца. Валидация карты и ссылок на фикстуры выполняется при запуске gate. `maxUnmarkedTestSeconds=15` — информационный порог: gate пишет `platforms.*.unmarkedOverThreshold` и корневой `unmarkedOverThreshold` (не-Long тесты ≥ порога) для аудита/`M-02`, но не блокирует запуск и не переводит тесты в Long автоматически; решение о разметке — через ревью/владельца. Периферийные ассеты `Assets/PolygonMilitary/**`, `Assets/_Data/**`, `Assets/TextMesh Pro/**` осознанно не входят в карту областей (не защищаются Long-фикстурами проекта); при появлении таких Long-тестов карта обновляется через ревью/владельца.
- Частичные прогоны (`-EditModeOnly`/`-PlayModeOnly`) помечаются `summary.partial=true`: для них `tierIntegrity.applicable=false`/`verified=false`, `success=false` (кроме targeted `-Filter`), `lastFullGate`/каденция не обновляются, а частичные summary не выбираются как `previousSummary`/`lastFullGate`.
- Каденция: summary фиксирует `lastFullGate` (дата, коммит, артефакт), `commitsSinceLastFull`/`fullGateDue` (порог 5); ревьюер и `/audit` проверяют непросроченность.

---

## 5. Приёмка и ревью

- В отчёте пакета и `_Docs/CURRENT_STATE.md` обязательны: tier, `excludedCategory`, числа тестов, длительность, список изменённых тестов, дата/коммит/артефакт последнего полного прогона и `пакетов после full: N/5`; если full просрочен — открытый `D-`/`M-`. Формат отчёта — `_Docs/process/PlanExecutionPolicy.md`; перед каждым тяжёлым запуском проверяется/берётся общий лок (`_Docs/process/ProjectCoordination.md`).
- Ревьюер проверяет:
  1. tier в `summary.json` соответствует правилам и ситуации пакета;
  2. Long-тесты затронутой области и изменённые/новые Long-тесты прогнаны (targeted или full), причина и результат отражены в summary;
  3. полный прогон не просрочен (каденция 5 пакетов/коммитов и триггеры);
  4. тесты не удалены, не пропущены и не ослаблены; `Long` использован как расписание, не как карантин;
  5. `quick + long == full`, сравнение counts с baseline того же tier;
  6. для hot/budget/optimization — перф-бриф/baseline/after/`PERF_LOG` без изменений.
- `PASS` не заменяет ручную приёмку там, где она требуется. Аудит (`/audit`) каждые 3–5 пакетов дополнительно проверяет: новые медленные тесты без метки, актуальность карты, соблюдение каденции, отсутствие ослаблений.

---

## 6. Внедрение и пилот (через `D-03` / `M-02`)

1. `D-03` — **выполнен 2026-12-18**: раннер `-Tier quick|full`/`-Filter`, `Tools/test-tiers.json`, разметка `[Category("Long")]` по §2 (7 фикстур + 8 тестов PlayMode, EditMode без Long), пер-тир baseline/expected counts (full 815/340, quick 815/196, long 0/144), `summary.json` с `tier/excludedCategory/durationSeconds/changedFiles/lastFullGate/commitsSinceLastFull/fullGateDue/tierIntegrity/autoTargeted/slowestUnmarkedTests`, валидация карты, автозащита quick (карта + изменённые Long-тесты → отдельный targeted-проход). Доказательства: full `20261218-110031` (EditMode 815/815; PlayMode 340/338/2 — `D-06`; counts те же), quick `20261218-103921` (815/196), quick+авто-targeted `20261218-115551` (main 196, targeted Long `CombatReactionMeasurementPlayModeTests` 2/2), второй подряд quick `20261218-131030` (196; `testsDecreased=false`, сравнение с предыдущим quick), `_Docs/Metrics/D-03/`, `_Docs/reports/D03-TestTiers-Report.md`; ревью `_Docs/reviews/D03-review.md` (первый проход `NEEDS_WORK`, findings закрыты, повторный проход `PASS`).
2. `M-02`: пилот на 2–3 пакетах — замерить экономию, просрочку full, срабатывания карты; через 3–5 пакетов — аудит (`D-04`).
3. Основание решений: `ADR-0006` в `_Docs/DECISIONS.md`, `_Docs/OPEN_ITEMS.md` (`D-03` closed, `D-04`/`M-02` open), `_Docs/process/PlanExecutionPolicy.md` (DoD и шаблон отчёта).
