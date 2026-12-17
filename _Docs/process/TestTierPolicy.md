# Политика тиров тестов и приёмки (стоимость запуска)

**Статус:** принято 2026-12-17 (`ADR-0006`); документация и правила приёмки обновлены. Механика тиров (`-Tier` в `Tools/gate.ps1`, карта областей, разметка `[Category("Long")]`, пер-тир baseline и проверки) внедряется отдельным пакетом `D-03` в `_Docs/OPEN_ITEMS.md`. До завершения `D-03` действует полный `Tools/gate.ps1`.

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
- **PlayMode Long (fixture-level `[Category("Long")]`):** `FacingBoneMatrixDiagnosticsTests`, `FacingContinuityTests`, `MissionPrepSquadBoardPlayModeTests`, `BaseCampLegacyIntegrationPlayModeTests`, `CombatReactionMeasurementPlayModeTests`, `RocketLauncherAnimationDiagnosticsPlayModeTests`.
- **PlayMode Long (test-level, отдельные тесты ≥15 с вне этих фикстур):** `SampleSceneSmokeTest.SampleScene_Runs300Frames_WithoutErrors`, `RoutePlanHoldTests.PlannedRoute_WaitsAtStart_ThenReleasesByWaitGroups`, `SquadMoveTests.Squad_IssueGroupMove_AllArrive_WithSpread`, `FastMoveReadyPlayModeTests.InterruptThenNewFast_TakesFreshHipFireSnapshot`, `CampRosterPlayModeTests.PresetScreen_ShowsRosterAndTemplates_AndAppliesTemplate`, `AIUnitImmediateThreatPlayModeTests.ClearWindow_RemovesThreatImmediately`, `GroupFormationPlayModeTests.Wall_GroupReachesTargetAndStaysOnNavMesh`, `VisionPerceptionTests.PeripheralZone_61Degrees_RespectsRangeBoundary`.
- **Исключение по параметризации:** `SampleSceneSmokeTest.MagazineAndTubeWeapons_DrainReloadAndFireAgain` остаётся quick целиком (не дробим параметризованные кейсы; fire-regression guard остаётся в быстром контуре).
- **EditMode:** `Long` не размечается, quick EditMode = full. Причина: экономия ~8–9 с тестов не оправдывает потерю быстрых guard-тестов и оверхед старта Unity; пересмотреть при росте EditMode.
- Ориентир после разметки: quick PlayMode ~183 теста / ~660 с тестов (~14–15 мин с оверхедом), Long ~143 теста (~78% времени), ускорение ~3.5–4× относительно full. Точные числа фиксируются после свежего full-прогона и обновления пер-тир baseline в рамках `D-03`.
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

До завершения `D-03` используется полный `Tools/gate.ps1` и `-Filter` для точечных прогонов; запрещено имитировать quick, помечая падающие/флакующие тесты `Long` или пропуская их.

---

## 4. Механика раннера (целевая, `D-03`)

- `Tools/gate.ps1 -Tier quick|full` (default `full`); `-Filter` — targeted без исключения Long; quick передаёт тест-раннеру `-testCategory "!Long"`.
- Автозащита quick: изменённые пути (`git diff HEAD`, untracked, `BaseRef..HEAD`) сверяются с картой `Tools/test-tiers.json`; изменённые/новые Long-тесты определяются по файлу/классу/атрибуту. При необходимости выполняется отдельный targeted-проход; в summary — причина, список тестов и результат.
- `summary.json` содержит: `tier`, `excludedCategory`, `total/passed/failed/skipped`, `durationSeconds`, `changedFiles`, `changedTestFiles`, `filter`, `lastFullGate`, `tierIntegrity` (`quick + long == full`), `testsDecreased` (только тот же tier/filter), топ медленных неразмеченных тестов.
- Защита от ошибок: `total > 0`, `skipped == 0`, `failed == 0`, `quick_count + long_count == full_count`; для quick — свой baseline/предыдущий quick-summary; для full — полный baseline.
- Карта областей покрывает `Assets/_Scripts`, `Assets/Scenes`, `Assets/GameData` и связанные ассеты; изменение списка `Long` и карты — только через ревью/владельца. Валидация карты и ссылок на фикстуры выполняется при запуске gate.
- Каденция: summary фиксирует `lastFullGate` (дата, коммит, артефакт), `commitsSinceLastFull`/`fullGateDue` (порог 5); ревьюер и `/audit` проверяют непросроченность.

---

## 5. Приёмка и ревью

- В отчёте пакета и `_Docs/CURRENT_STATE.md` обязательны: tier, `excluded_category`, числа тестов, длительность, список изменённых тестов, дата/коммит/артефакт последнего полного прогона; если full просрочен — открытый `D-`/`M-`.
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

1. `D-03`: раннер `-Tier quick|full`, `Tools/test-tiers.json`, разметка `[Category("Long")]` по §2, пер-тир baseline, обновление проверок, полный прогон (counts не изменились), quick (ожидаемые counts/время), два быстрых quick подряд без ложного `testsDecreased`, targeted Long, проверка автозащиты.
2. `M-02`: пилот на 2–3 пакетах — замерить экономию, просрочку full, срабатывания карты; через 3–5 пакетов — аудит.
3. Основание решений: `ADR-0006` в `_Docs/DECISIONS.md`, `_Docs/OPEN_ITEMS.md` (`D-03`, `M-02`), `_Docs/process/PlanExecutionPolicy.md` (DoD и шаблон отчёта).
