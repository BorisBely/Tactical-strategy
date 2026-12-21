# План закрытия остатка: `VisionService` (блок 3 §3.1)

**Статус:** зафиксирован 2026-12-21; не начат — продолжение на другой машине. Трек 1 — формальное закрытие (ревью/AC-8/приёмка/доки), трек 2 — follow-up `D-13` (не блокер, приоритет ниже блока 4).
**База / HEAD:** `main` / `b3997cf7`; код и тесты `VisionService` — в коммите `701d2118` (`a2b9de01..701d2118`).
**Основание:** вопрос владельца 2026-12-21 «как будем закрывать остаток?» и поручение зафиксировать план в документах; решения владельца 2026-12-21: `D-13` — не блокер и ниже блока 4, `D-10` — дефолты бюджетов не менять.
**Связанные документы:** `_Docs/design/VisionService_Contract_2026-12-18.md`, `_Docs/plans/VisionService_Plan_2026-12-18.md`, `_Docs/reports/VisionService-Report.md` (§4–8), `_Docs/reviews/VisionService-review.md`, `_Docs/OPEN_ITEMS.md` (`D-13`), `_Docs/Metrics/VisionService/`, `_Docs/DECISIONS.md` (`ADR-0015`), `_Docs/plans/Roadmap_2026-12-12.md` (§3.1), `_Docs/design/Infantry_Fire_Control_Concept.md` (блок 4).
**Рабочее дерево (на момент фиксации):** незакоммичены пакет `CoverTestArena` и эти доки; посторонний/чужой WIP — `Assets/Animations/UnitAnimController.controller`, `Assets/_Scripts/Editor/UnitAnimControllerWeaponHoldSetup.cs`, `Assets/_Scripts/Inventory/UnitEquippedWeaponPose.cs`, `Assets/_Tests/EditMode/WeaponHoldStateMappingTests.cs`, `Assets/_Tests/PlayMode/CoverPoseMeasurementPlayModeTests.cs`, `Tools/_tmp_*` — не трогать и не коммитить. Для продолжения на другой машине перенести рабочее дерево целиком (или закоммитить/запушить своим пакетом по отдельной команде владельца); перед стартом сверить `git status --short` и `_Docs/CURRENT_STATE.md`.
**Артефакты на другой машине:** `TestResults/` в `.gitignore`; если raw-прогонов нет локально — использовать сводку `_Docs/Metrics/VisionService/full-gate-20261221-024101-summary.json` и перезапустить нужные тесты.

---

## 1. Что уже сделано (не переделывать)

- Задачи 1–5 плана `VisionService`: ядро `VisionService`/`VisionObserverState`, `VisionLink`/`VisionLinkTable`, `VisionSpatialGrid`, `VisionProbeQueue`, `VisionServiceBudgetSettings`/телеметрия; `VisionOccluderGrid`/`VisionDynamicOccluder` (бюджетный трекер 16 проверок/кадр); версии позы/тела; hot-path кэши; дельта-контакты `ApplyVisionDelta`/`OnVisionDeltaApplied`; оптика/спецпути; `UnitVision` — фасад без собственных циклов; legacy `VisionCandidateProvider`/`VisionLosCache` удалены.
- Full gate `Tools/gate.ps1 -Tier full` — `TestResults/gate/20261221-024101` (сводка `_Docs/Metrics/VisionService/full-gate-20261221-024101-summary.json`): EditMode 903/903, PlayMode 377/377 (long=154), skipped 0, `tierIntegrity.verified=true`, `success=true`.
- Ревью `reviewer` (read-only, свежий контекст): два прохода `NEEDS_WORK` без блокеров; major/minor исправлены (`_Docs/reviews/VisionService-review.md`); третий проход не запускался. После правок зелёные: EditMode 903/903, targeted PlayMode 40/40 + 7/7, after-final ×3, full gate.
- Статусы AC (`_Docs/reports/VisionService-Report.md` §6): AC-1…AC-7, AC-10 — выполнены; AC-9 — выполнено, перф-цель частично (`D-13`); AC-8 — частично; AC-11 — выполнено с оговоркой (третий проход ревью, ручная приёмка).
- Замеры (`_Docs/Metrics/VisionService/`): baseline ×3 `20261220-232511|232734|232942`, after-final ×3 `20261221-023419|023627|023835`. 100 юнитов, ms/кадр baseline→after-final: Idle 13.69→12.84 (×1.07), Move 14.63→10.52 (×1.39), CombatCover 9.08→7.79 (×1.17), AimSweep 21.45→16.57 (×1.29), Scope 30.93→28.34 (×1.09); p95 все сценарии ниже baseline; `allocSyncScanBytes=0`; 48 юнитов ×0.97–1.30, 24 юнита +0.04–0.17 ms/кадр; разброс серий: AimSweep 12.85→11.44→16.57 ms/кадр. Телеметрия after-final: `dirtyNew` 20–514, `dirtyTtl` 3.3–7.7 тыс., `dirtyCorridor` 1261 в AimSweep / 0 в остальных, `pendingMaxWaitSec` ~4.0–4.2, `pendingStarved` 5.4–26.8 тыс., `occluderTrack` 0.09–0.17 ms/кадр, новые бакеты `visionLinkValidate`/`visionProbe`/`visionDeltaApply` в логе.
- Закрыто: `D-10` (дефолты 8 Detail-слотов 6/2/0, 160 лучей/кадр, 6 scope LOS не меняются; настройка/сброс/телеметрия готовы), `M-03` (baseline/after).

---

## 2. Остаток 3.1

| ID | Пункт | Статус | Чем закрывается |
|---|---|---|---|
| R-1 | Третий проход ревью `reviewer` после правок 2-го прохода | не запускался (два прохода `NEEDS_WORK` → исправления) | трек 1 |
| R-2 | AC-8 «покой/аллокации»: `VisionServiceIdlePlayModeTests` 90 кадров 0/0/0/0 B, но на 100 юнитах с противниками — TTL-driven detail-репробы | частично | трек 1: решение владельца о формулировке и фиксация |
| R-3 | Перф-цель `D-13`: ≥1.5× в плотном бою не достигнута (CombatCover ×1.17, Move ×1.39, AimSweep ×1.29, Scope ×1.09, Idle ×1.07); «0 новых лучей» AimSweep на 100 юнитах недостижимо при TTL 0.3 с и насыщении слотов; рост на 24 юнитах +0.04–0.17 ms/кадр | open, не блокер | трек 2 (отдельный пакет оптимизаций) |
| R-4 | Ручная приёмка в Unity (human-only) | не проводилась | трек 1 (владелец) |

---

## 3. Трек 1 — формальное закрытие 3.1 (без изменений ядра, ~1 сессия)

1. **Вход:** `AGENTS.md`, `_Docs/CURRENT_STATE.md`, этот план, `_Docs/reports/VisionService-Report.md` §6–8, `_Docs/reviews/VisionService-review.md`. Правка доков — light (лок не нужен); любой запуск Unity/gate — heavy под локом (см. §6).
2. **R-1, третий проход ревью:** `/review` (субагент `reviewer`, read-only, свежий контекст) по диффу пакета `git diff a2b9de01 701d2118` (плюс актуальные доки/эти правки). Фокус — правки после 2-го прохода: pending/`WaitingSince`/`PendingMaxWaitSeconds`/`PendingStarved`, occluder-трекер/`OnGridCleared`/`MaxOccluderChecksPerFrame`, аллокации `VisionOccluderGrid.Update`, `TacticalTransparency`-кэш, `bodyVersion`/stale-null, телеметрия/бакеты, AC-8-формулировка.
   - `PASS` → дописать третий проход в `_Docs/reviews/VisionService-review.md`; AC-11 по ревью закрыт.
   - `NEEDS_WORK` → исправить findings; новые/изменённые тесты запустить; при существенных правках кода — targeted EditMode/PlayMode, затем `Tools/gate.ps1 -Tier full` под локом; повторить проход ревью. Тесты не ослаблять/не пропускать.
3. **R-2, AC-8 — решение владельца (зафиксировать письменно):** варианты:
   - (а) **закрыть с уточнённой формулировкой:** покой = одиночный/без событий (idle-тест 90 кадров: 0 сканов/лучей/проб/перестроений/0 B); 100-юнитовая формация с противниками — не покой: плановые membership/RangeFov проходы и TTL-driven detail-репробы (TTL 0.3 с, насыщение 8 Detail-слотов) предусмотрены контрактом, регрессии/утечек нет; при желании — ссылка на трек 2;
   - (б) **оставить «частично»** до результатов трека 2 (`D-13`).
   Обновить `_Docs/reports/VisionService-Report.md` §6, `_Docs/plans/VisionService_Plan_2026-12-18.md` (шапка статуса и §9), `_Docs/CURRENT_STATE.md`.
4. **R-4, ручная приёмка владельцем (human-only):** пройти чек-лист §4 в Unity Editor; результат (дата, замечания/findings) вписать в `_Docs/reports/VisionService-Report.md` §3/§8 и строку `_Docs/SESSION_LOG.md`. Без приёмки AC-11 остаётся с оговоркой.
5. **Доки и проверка:** обновить статусы в `_Docs/plans/VisionService_Plan_2026-12-18.md`, `_Docs/plans/Roadmap_2026-12-12.md` (§3.1), `_Docs/README.md` (карта), `_Docs/process/Navigation.md` (при необходимости), `_Docs/CURRENT_STATE.md`, `_Docs/SESSION_LOG.md` (одна строка на пакет); `Tools/check-docs.ps1` — OK (light).
6. **Коммит:** только по отдельной команде владельца; явный список файлов; не включать `CoverTestArena`, `UnitAnimController`/WeaponHold, `Tools/_tmp_*` и прочий WIP.

**Критерий выхода трека 1:** третий проход ревью зафиксирован (`PASS` или исправления + повторный `PASS`), решение по AC-8 записано, ручная приёмка отмечена, доки согласованы, `Tools/check-docs.ps1` OK, после любых правок кода — зелёный full gate.

---

## 4. Чек-лист ручной приёмки (R-4, human-only, Unity Editor)

Проверить на сценах с боевым зрением (`CombatArena` и/или `CoverTestArena` — спавн 10+10, точка интереса, укрытия); PlayMode-тесты это не заменяют.

- [ ] **Контакт/потеря:** юнит замечает противника в секторе/на дистанции, теряет за укрытием/вне сектора; нет мигания и ложных потерь при скоплении 10+ юнитов.
- [ ] **Укрытия/LOS:** стена/фундамент/окно/дверь перекрывают обзор; из-за укрытия стреляют только при реальной видимой части; `AimPoint`/части тела (грудь/голова/фланг) и поведение укрытий прежние.
- [ ] **Позы:** стоя ↔ присед на месте меняет AimPoint/видимую часть/`Q` (время захвата/удержания) без залипания старой геометрии.
- [ ] **Оптика:** активная оптика (8°, 150–300 м) и sweep работают; переключение aim/готовности/оптики/пассажира не залипает и не теряет контакт.
- [ ] **Динамические препятствия:** машина/дверь/юнит, пересекающие линию глаз-цель, меняют видимость без ожидания TTL; вне коридора лишних пересчётов/просадок нет.
- [ ] **Покой/нагрузка:** на арене без движения и ввода нет фоновой нагрузки/микрофризов; 10+10 юнитов в бою идут стабильно (60 FPS обычно, ≥30 FPS в стрессе — `Q-01`).
- [ ] **Спецпути/регрессия:** нейтральные наблюдатели, турели/пассажиры, цели стрельбища, звук/доклады/память контактов работают как раньше; debug/gizmo и `UnitActionLog` (если включены) не сломаны.
- [ ] **Замечания:** оформить в `_Docs/OPEN_ITEMS.md` (новый `D-`/дополнение к `D-13`), при критичном — отдельный фикс-пакет до закрытия 3.1.

---

## 5. Трек 2 — `D-13`, follow-up пакет оптимизаций (не блокер; рекомендуется после блока 4)

**Ограничения:** контракт и инварианты не менять — FOV/зоны, лестница лучей (4 луча/пара), `Q`/пороги/таймеры/память, TTL 0.3 с, лимиты 8 Detail-слотов (6/2/0), 160 лучей/кадр, 6 scope LOS; дефолты — только по ADR и решению владельца; «одно изменение → замер»; шум/ухудшение/красный тест → откат; запись в `_Docs/PERF_LOG.md`; baseline не перезаписывать (новые серии — в `_Docs/Metrics/VisionService/`); heavy — под локом.

0. **Стабилизировать стенд и разложить стоимость.** Повторить after-серию ×3 (или ≥5 при разбросе) тем же `VisionServicePerfPlayModeTests`; зафиксировать методику (частота CPU/фон/seed/сцена) и разброс (AimSweep 12.85→11.44→16.57 ms/кадр слишком велик для решения keep/rollback). По логу разложить CPU по бакетам: `scheduledScan`, `rangeFovPass`, `cheapPass`, `scopeTick`, `visionLinkValidate`, `visionProbe`, `visionDeltaApply`, `visionOccluderTrack`, `detectionTick`, `applyFrame`, `targetSelect`, `smoothForward`, `refreshProfile`.
1. **Один проход по сетке в `CollectCulledCandidates`:** сейчас на каждый скан `QueryAllOpponents` (весь реестр) + `QueryOpponentsWithin` (радиус). Нужны `m_LastHasOpponent`/`m_LastNearestOpponentSq` и кандидаты в радиусе; свести к одному радиус-запросу + дешёвому признаку «есть противники» из реестра. Сохранить семантику band/priority (сейчас nearest считается по всем противникам, а не только в радиусе — проверить и при изменении закрыть тестом).
2. **Убрать повторный DDA-штамп и лишние вычисления на горячем пути:** `ComputeCorridorStamp`/`TryGetValid` для валидных пар — O(1)-проверка ревизий клеток по кэшу вместо повторного прохода; `root.GetEntityId().GetHashCode()` на каждого кандидата каждый скан — кэшировать id/hash (в `VisionCandidate`/`VisionObserverState`); `PruneNull()` каждый скан — по событию/реже без смены семантики.
3. **`dirtyCorridor` от поворота юнитов в AimSweep (1261):** `VisionDynamicOccluder` (0.25 м/2°) при повороте юнита меняет `Bounds` → `VisionOccluderGrid.Update` перерегистрирует клетки, инвалидируя пары. Для юнитов использовать консервативный footprint, не зависящий от yaw (или не обновлять клетки, если occupied-набор не изменился), чтобы поворот не сбрасывал кэш без реального перекрытия коридора; проверить `VisionDynamicOccluderGridTests` и `VisionServiceDynamicOccluderPlayModeTests` (+ новый тест «поворот юнита-окклюдера без смены occupied-клеток не инвалидирует пары»).
4. **Накладные расходы телеметрии/кэшей:** локальные счётчики с агрегацией раз в кадр/скан, убрать лишние чтения `Time.time`, повторные переборы `m_DetailDue`/`Contacts` в `ResolveObserverTier`/`ComputeDetailPriorityScore` (значения счётчиков и семантика не меняются).
5. **Стоимость `TryBuildObservation`/`ApplyScanDelta`/`m_LastEyeObservations` и выделений в hot-path:** проверить по замерам, оптимизировать только подтверждённые бакеты; аллокации — `GC.GetTotalMemory(false)` вокруг синхронных окон (`allocSyncScanBytes <= 4096` guard).
6. **Только по ADR владельца:** пересмотр TTL 0.3 с, Detail-слотов 8/6/2/0, 160 лучей, 6 scope LOS — главный рычаг для «0 лучей» AimSweep на 100 юнитах и ≥1.5×; без решения владельца не трогать.

**Порядок шагов:** после каждого шага — `Tools/gate.ps1 -PlayModeOnly -Filter "VisionServicePerfPlayModeTests"` (Long, ~102 с на прогон) + targeted `VisionService` EditMode/PlayMode; после серии — `Tools/gate.ps1 -Tier full` под локом, ревью `reviewer`, обновление `_Docs/reports/VisionService-Report.md`/`_Docs/PERF_LOG.md`/`_Docs/Metrics/VisionService/`/`_Docs/CURRENT_STATE.md`.
**Критерий закрытия `D-13`:** цель ≥1.5× в плотном бою (или иная планка, письменно согласованная владельцем) и/или «0 лучей» в AimSweep достигнуты, p95/p99 не хуже baseline, `allocSyncScanBytes=0`, full gate зелёный, ревью `PASS`; либо владелец пересматривает цель/закрывает `D-13` как принятый остаток.

---

## 6. Команды, лок и артефакты (напоминание)

- Targeted: `Tools/gate.ps1 -Filter "VisionService"` (EditMode+PlayMode; `-Filter` включает Long); EditMode-only: `Tools/gate.ps1 -EditModeOnly -Filter "VisionService"`; PlayMode-only perf: `Tools/gate.ps1 -PlayModeOnly -Filter "VisionServicePerfPlayModeTests"`.
- Quick/full: `Tools/gate.ps1 -Tier quick`, `Tools/gate.ps1 -Tier full` (full — только по прямому запросу владельца; для закрытия `D-13`/после правок кода — full).
- Heavy-лок: `D:\UnityProjects\.opencode-lock\owner.json` по `_Docs/process/ProjectCoordination.md`; один Unity-прогон за раз; открытый Editor блокирует batchmode; лок отпускать после прогона.
- Результат смотреть по `TestResults/gate/<время>/summary.json`/XML (`total/passed/failed/skipped`, списки падений), а не только по exit code; при падениях/`skipped` успех не объявлять.
- Доки: `Tools/check-docs.ps1` (UTF-8 без BOM, ссылки; light).
- Доказательства: `_Docs/Metrics/VisionService/` (baseline/after-final, сводка full gate), `_Docs/reports/VisionService-Report.md`, `_Docs/reviews/VisionService-review.md`, `_Docs/PERF_LOG.md`, `_Docs/SESSION_LOG.md`, `_Docs/OPEN_ITEMS.md`.

---

## 7. Порядок и DoD

1. Трек 1: R-1 (третий проход ревью) → R-2 (решение по AC-8) → R-4 (ручная приёмка) → доки/`Tools/check-docs.ps1` → коммит по отдельной команде.
2. Блок 4 «Ведение стрелкового боя» (`_Docs/design/Infantry_Fire_Control_Concept.md`) — основной следующий приоритет.
3. Трек 2 (`D-13`) — отдельным пакетом по решению владельца (рекомендуется после блока 4); при старте — заново прочитать §5 и `_Docs/process/PerformancePolicy.md`.

**DoD закрытия 3.1:** третий проход ревью `PASS` (или исправления + повторный `PASS`), решение по AC-8 зафиксировано, ручная приёмка отмечена, `_Docs/reports/VisionService-Report.md`/`_Docs/plans/VisionService_Plan_2026-12-18.md`/`_Docs/CURRENT_STATE.md`/`_Docs/SESSION_LOG.md` обновлены, `Tools/check-docs.ps1` OK, после любых правок кода — зелёный full gate, посторонний WIP не затронут.
