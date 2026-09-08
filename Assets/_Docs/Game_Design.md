# Game Design

**Версия:** 1.98 (FROZEN #17.3 Wound Safety Response)
**Дата:** 3 сентября 2026.
**Назначение:** единственный канонический дизайн-документ проекта. Описывает **что это за игра**, **как устроены слои**, **что уже работает**, **что заморожено**, **что сознательно не решено**. Документ самодостаточен для анализа вне репозитория.

**Источник правды:** код, префаб `Assets/Prefabs/Characters/Unit.prefab`, сцена `Assets/Scenes/SampleScene.unity` (корень `CombatTestArena_150x50`), Play-отчёты регрессии. Если реализация расходится с этим файлом — либо меняется код, либо сначала revision этого документа (версия + дата + что изменилось), не «тихо в коде».

**Продолжение работы:** **#17.3 FROZEN.** **#17.2 FROZEN.** **#17.1 FROZEN.** **#17.0 FROZEN.** **#16 Group + CQB FROZEN** (`.0–.5` + full regression). **`#16.6` не существует / не открывать.** `#17.4 UnderFire Safety Response` не открывать. Threat / ImmediateThreat / Suppression / Wound не смешивать. Suppression остаётся read-only pressure.

**Файл:** `Assets/_Docs/Game_Design.md`.  
**Прежние имена (сняты):** `Дизайн_игры.md`, `Пехота_зрение_бой_AI.md`, `Пехота_система_дизайн.md`, `Пехота_дорожная_карта.md` и отдельные контракты слоёв. Их содержание сверено с кодом 29.08.2026; устаревшее не переносилось.

**Логи не входят в этот файл.** Сырые прогоны: `Assets/_Docs/Logs/Runtime/` (папки `Infantry_*`) и `Assets/_Docs/Logs/Tests/` (`*_LAST.txt`). Диагноз Play = этот документ + папка сессии.

**Пометки пробелов:** блоки `заполним позже` — тема есть в коде или в замысле, но игрового/продуктового описания ещё нет. Не выдумывать.

---

## Как читать

Три контура **не смешиваются**. Диагностика всегда ищет **первый разрыв** цепочки.

```text
плохо увидел  ≠  плохо понял кто это  ≠  плохо выбрал  ≠  плохо решил стрелять  ≠  плохо пошёл искать
```

```text
Perception  ≠  Combat  ≠  Tactical AI
AI никогда не стреляет напрямую
Engage ≠ Fire
ImmediateThreat ≠ Fire
RoE Allow ≠ Fire
звук ≠ Observed ≠ AimPoint ≠ Fire
приказ задаёт намерение, не каждое физическое действие
```

Цикл этапа: DESIGN → CONTRACT → IMPLEMENT → **EditMode** → **Play fixture** → **40-unit** → FREEZE.  
Library PASS изолирует алгоритм. Scene/Play PASS проверяет wiring, physics, NavMesh, execution order, serialization и реальные компоненты. Без Play этап **не закрыт** и **не FROZEN**, даже при EditMode 100/0.  
После FREEZE слой не переписывают ради «умнее AI», пока тест не доказал дефект **этого** слоя.

---

## Что это за игра

**заполним позже:** жанр, фантазия игрока, кампания / режимы, победа и поражение, тон, сеттинг, мультиплеер.

**Что уже ясно из работающей системы (не маркетинг):**

- Игрок и AI используют **одного и того же солдата**: те же лучи, те же Track / Aim / Fire, та же отдача, та же дисциплина огня, те же позы и lean. Разница — в **решениях** (задача, RoE, тактика, позиция), не в читерском боевом контуре.
- Сейчас живой полигон — тактический CQB-бой пехоты на арене 150×50 м плюс отдельный контур техники и RTS-маршрутов игрока. Это ещё не «готовый продукт», это исполняющий солдат и связанный с ним мир.
- Противник после отпора **должен** переоценивать ситуацию (фазы V–VI). Сейчас одиночка идёт, занимает слот и стреляет по RoE; штурм объекта vs оборона объекта vs захват — нет.

---

## Статус слоёв (снимок 31.08.2026)

| Блок | Статус |
|------|--------|
| Зрение, память, идентификация (perception этапы 1–18) | **CLOSED / FROZEN** — Final Perception **PASS 49/0** |
| Боевой контур G6 + оружие + hitscan | **FROZEN** |
| A10 — стрельба и отдача (`RecoilOffset`) | **CLOSED 24.08.2026** — G/H/RecoilContract **PASS** |
| CombatIntent (этап 2) | **FROZEN** — Play **PASS 31/0** |
| Search / Attack / Retreat / Flee (этапы 3–4) | **FROZEN** |
| Игровые приказы (этап 6.1–6.4) | **CLOSED** |
| Use of Force / RoE | **FROZEN** — Play **PASS 107/0**; ImmediateThreat **#7 CLOSED 24.08.2026** |
| Combat events / sound в мир (#8) | **CLOSED 25.08.2026** — Play **36/0** |
| Звук и доклад в AI snapshot (#9) | **CLOSED 25.08.2026** — Play **20/0** |
| Search 2.0 (#10) | **CLOSED / FROZEN 26.08.2026** — Play **22/0** |
| Command priority (#11) | **CLOSED / FROZEN 26.08.2026** — EditMode **18/0**; Play **18/0** |
| Target + fire calibration (#12) | **CLOSED / FROZEN 26.08.2026** — EditMode **18/0**; Play **26/0**; регрессия **62/0** + **114/0** |
| Dynamic Cover (#13) | **CLOSED / FROZEN 27.08.2026** — legacy point-based production. Выбор / occupancy / CoverScore не reopen. После **#13.2G** production path снимается |
| **#13.2B** Extended Cover Position Bake | **CLOSED** как scene point-bake. Детекторы — library / tests, не будущая геометрия |
| **#13.2C** Protection Geometry Bake | **OPEN / CURRENT** — карта физической защиты. Не WallEnd/FreeEnd/PeekPoint. Юнит позицию не выбирает |
| **#13.2D** Zone Position Solver | **#13.2D.1–.5 LIBRARY PASS.** **#13.2D.6–.12 FROZEN.** **#13.2D.12** — EditMode **468/0**, Play fixture **16/0**, 40-unit `Infantry_20260830_231553` PASS. Слой `.0–.12` завершён. **#13.2E FROZEN.** Не **#13.3** |
| **#13.2E** Hidden / Peek / Exposed | **FROZEN** — EditMode **497/0** (validation **29/0**), Play fixture **25/0**, 40-unit `Infantry_20260830_234717` PASS. Actual vs Expected; mismatch не reposition. Не тип геометрии |
| **#13.2F** Zone → Tactical Integration | **#13.2F.6 FROZEN** — Final Tactical Integration. EditMode **725/0** (integration **17/0**), Play fixture **38/0**, 40-unit `Infantry_20260831_155802` PASS. Eligible Attack/Defense → solver → Destination → Reservation → #14 → Occupied. `DesiredPosition == Destination` на `ZONE_POSITION_LIFECYCLE`. Zone + None → никогда silent C0. Арена **ExpectedZoneTacticalIntegration=1**, **ExpectedZoneReservationIntegration=1**, **ExpectedZoneLifecycleIntegration=1** (Actual=1). Search/Retreat/Flee/RTS — legacy. **#13.2G.0 FROZEN.** #13/#14 не reopen |
| **#13.2G** Legacy Cover Removal | **#13.2G.0 FROZEN** — Inventory / Ownership. EditMode **CoverPathOwnershipTests 20/0** (контракт **745/0**), Play **15/0** `CoverPathInventoryPlay`, 40-unit `Infantry_20260831_170242` PASS. Attack/Defense → Zone dest, Search → Legacy. Overlay CoverCandidate — MIGRATE_LATER. **REMOVE пуст.** Не удаляет legacy. **#13.2G.2 CLOSED/FROZEN 31.08.2026** — Legacy Boundary Verification: PathOwner (Zone/Legacy/None), guard, emergency только explicit-allow, failure → None, violations=0. EditMode **LegacyBoundaryTests 35/0**, Play **28/0** `ZoneLegacyBoundaryPlay`, 40-unit `Infantry_20260831_224754` violations=0. **#13.2G.3 CLOSED/FROZEN 01.09.2026** — Remove Production CoverCandidate Consumers: overlay-потребление (Tactical/Emergency/Peek) выключено на migrated states, `ResolveCoverAwareGoal` zone-ветка структурно без cover-derived reads, `CoverCandidate` помечен LEGACY_TEST_ONLY (переименование — в .4). Счётчики `LEGACY_CONSUMER Attack=0 Defense=0` в 40-unit `Infantry_20260901_000846`, Search=18266 жив. EditMode **LegacyRemovalTests 15/0** (архитектурные reflection-сканы), Play **34/0**. **#13.2G.4 CLOSED/FROZEN 01.09.2026** — Legacy TEST_ONLY Quarantine: `CoverCandidate` → **`LegacyCoverCandidate`** (131 файл, машинный rename), reference-scan — Zone production sources = 0 legacy references, allowed-consumer матрица, guard без silent repair, tooling доступен. EditMode **LegacyQuarantineTests 20/0**, Play **36/0**, 40-unit `Infantry_20260901_004426` violations=0, Attack/Defense consumer=0, Search=35256, Occupied=17. **#13.2G.5 CLOSED/FROZEN 01.09.2026** — Final Legacy Removal Verification: один canonical production path (`ProtectionGeometry → ZonePositionSolver → ZoneTacticalDestination → #14`), машинный scan всех `_Scripts` production — 0 undocumented legacy references, path-owner матрица без смешанных Zone+Legacy, C0-продюсеры Zone=0/Unknown=0, shared utilities (Driver/Issuer/Executor/MoveCommand) без legacy-членов, `ResolveCoverAwareGoal` zone-ветка structural scan + runtime hold, `POSITION_PRODUCTION_PATHS zone>0 legacy only Search/Retreat/Flee unknown=0`, `C0_PRODUCE Zone=0 Unknown=0`. EditMode **LegacyFinalRemovalTests 26/0** (полный пакет **923/922**, единственный фейл pre-existing E2), Play **43/0**, 40-unit `Infantry_20260901_104629` violations=0, Attack/Defense consumer=0, Search=7614, zone=36/legacy=199/unknown=0, Occupied=13, бой selections=886/shots=111. **#13.2G.6 CLOSED/FROZEN 01.09.2026 — Final Migration Freeze, #13.2G целиком FROZEN.** Freeze-матрица `Attack=Zone Defense=Zone Search=Legacy Retreat=Legacy Flee=Legacy Rts=Legacy` зафиксирована тестом и Play-чеком. Новые счётчики `ExpectedZoneProductionPath=1 ActualZoneProductionPath=1`. EditMode **FinalMigrationFreezeTests 12/0** (полный пакет **935/934**, единственный фейл pre-existing E2), Play **51/0** (+8 G6-чеков: Attack/Defense→Zone, Search→Legacy, Zone failure→None без legacy move, single path). **Дефект G.6: 40-unit `Infantry_20260901_114246` дал violations=3 (P07/P09/P05, MissionPoint-move после ZoneFailure → owner=None) — root cause: stale #14-route Keep (gate-cooldown) при переходе goal mission→hold, hop обходил hold. Fix: `ResolvePointMovementHop` пиннит hop к hold-goal при `IsZoneTacticalRequest && !HasReadyZoneTacticalDestination` (#14 не переписан, overlay тикает).** Повторный 40-unit `Infantry_20260901_152502`: violations=0, zone=44/legacy=314/unknown=0, C0_PRODUCE Zone=0 Unknown=0, occupied=30 (выше исторических 13..17 — больше reached→acquire→occupy циклов в hold-окнах после pin, не дефект), бой selections=648/shots=67, GATE/LOF baselines 0. **#13.2G.1 не открыт (overlay-disable покрыт .3). M2 = Tactical Individual COMPLETE.** |
| Tactical Movement (#14) | **CLOSED / FROZEN 27.08.2026** — EditMode **178/0**; Play **157/0**. Destination позже от #13.2D |
| Occupy слота на массовой арене | **#13.2F.6 FROZEN** — `Infantry_20260831_155802` ZONE_LIFECYCLE Occupied=15. **#13.2G.0 FROZEN** карта dest, не occupy. **#13.2G.2 FROZEN** boundary. **#13.2G.3 FROZEN** consumer removal (`Infantry_20260901_000846` Occupied=15). Search/RTS legacy. **#13.2G.1 не открыт** |
| Readiness State (#14B) | **CLOSED / FROZEN 01.09.2026** — 14B.0 Freeze Validation на migrated zone path. EditMode **ReadinessZoneRegressionTests 23/0** (полный G-пакет **958/957**, единственный фейл pre-existing E2), Play `ReadinessZoneIntegrationPlay` **29/0**, 40-unit `Infantry_20260901_191122` — readiness на zone path жив (stimulusTransitions=19, HostileVisible→Aim=10, Gunshot→LowReady=9), violations=0, SHOT только от G6, zone=24/legacy=167/unknown=0. Thresholds не ретюнились, #14 executor не переписан |
| Threat Direction Knowledge (#14C) | **CLOSED / FROZEN 01.09.2026** — 14C.0 Freeze Validation на zone path. EditMode **ThreatDirectionZoneRegressionTests 34/0**, Play `ThreatDirectionZoneIntegrationPlay` **21/0**, 40-unit `Infantry_20260901_202905` cross-layer (Expected→AllyReport→Sound→zone moves; resolves=203 << notifications=574; violations=0). Не ретюнилось, слой не переписан |
| Ранги (5 пресетов навыков) | Готово на префабе (`UnitCombatStats`); **#15B FROZEN** (`.0–.3`) |
| Оружие по дистанции (классы, E, WorkingRange) | Готово, A3/A9/A10 CLOSED; тактические роли — **#15A FROZEN 02.09.2026** |
| Группа / CQB #16, адаптивный бой #17–#23, командир/planner #24–#26 | **#16 Group + CQB FROZEN.** `#16.6` не существует. **#17.0 FROZEN.** **#17.1 FROZEN.** **#17.2 FROZEN.** **#17.3 FROZEN.** `#17.4` не открыт. |

```text
████████████████████  ФАЗА I   #1–#6 + Perception + A10     CLOSED
████████████████████  ФАЗА II  #7–#12                       CLOSED / FROZEN
████████████████████  #13 Dynamic Cover (legacy points)     CLOSED / FROZEN 27.08
▓░░░░░░░░░░░░░░░░░░░  #13.2C Protection Geometry Bake       OPEN / CURRENT
▓░░░░░░░░░░░░░░░░░░░  #13.2D Zone Position Solver           13.2D.12 FROZEN
                      ├ 13.2D.0 Contract + DTO              LIBRARY PASS
                      ├ 13.2D.1 Surface Solver              LIBRARY PASS
                      ├ 13.2D.2 Surface End Solver          LIBRARY PASS
                      ├ 13.2D.3 Same Surface, situation     LIBRARY PASS
                      ├ 13.2D.4 CornerPocket Solver         LIBRARY PASS
                      ├ 13.2D.5 Obstacle Solver             LIBRARY PASS
                      ├ 13.2D.6 Opening Solver              FROZEN
                      ├ 13.2D.7 Window Solver               FROZEN
                      ├ 13.2D.8 DesiredFacing               FROZEN
                      ├ 13.2D.9 ExposureMode                FROZEN
                      ├ 13.2D.10 Surface End suitability    FROZEN
                      ├ 13.2D.11 Shared geometry / cheap    FROZEN
                      └ 13.2D.12 Event-driven re-solve      FROZEN
████████████████████  #13.2E Hidden / Peek / Exposed        FROZEN
████████████████████  #13.2F Zone → Tactical Integration    13.2F.6 FROZEN
                      ├ 13.2F.0 Contract + adapter          FROZEN
                      ├ 13.2F.1 DesiredPosition → Dest      FROZEN
                      ├ 13.2F.2 Reservation                 FROZEN
                      ├ 13.2F.3 Multiple units / Surface    FROZEN
                      ├ 13.2F.4 Arrival / Acquired / Occup  FROZEN
                      ├ 13.2F.5 Failure / fallback          FROZEN
                      └ 13.2F.6 Final tactical integration  FROZEN
████████████████████  #13.2G Legacy Cover Removal           #13.2G FROZEN
                      ├ 13.2G.0 Inventory / ownership       FROZEN
                      ├ 13.2G.2 Legacy Boundary Verif.      FROZEN
                      ├ 13.2G.3 Prod. Consumer Removal      FROZEN
                      ├ 13.2G.4 Legacy TEST_ONLY Quarantine FROZEN
                      ├ 13.2G.5 Final Removal Verification  FROZEN
                      └ 13.2G.6 Final Migration Freeze      FROZEN
████████████████████  #14 Tactical Movement                 CLOSED / FROZEN 27.08
████████████████████  #14B Readiness freeze                 FROZEN 01.09
████████████████████  #14C Threat Direction freeze          FROZEN 01.09
████████████████████  #15A.0 WeaponTact.Prof contract      FROZEN 01.09
████████████████████  #15A.1 Profile → Position pref      FROZEN 02.09
████████████████████  #15A.2 Runtime weapon selection     FROZEN 02.09
████████████████████  #15A.3 Position selection           FROZEN 02.09
████████████████████  #15B.0 Rank Behaviour Contract      FROZEN 02.09
████████████████████  #15B.1 Rank → Decision Quality      FROZEN 02.09
████████████████████  #15B.2 Rank → Fallback Discipline   FROZEN 02.09
████████████████████  #15B.3 Rank × Weapon Integration    FROZEN 02.09
████████████████████  #16.0 Group Contract                 FROZEN 02.09
████████████████████  #16.1 Formation Distribution         FROZEN 02.09
████████████████████  #16.2 Formation Bias                 FROZEN 02.09
████████████████████  #16.3 Group Cohesion / Movement      FROZEN 02.09
████████████████████  #16.4 CQB Entry Contract             FROZEN 02.09
████████████████████  #16.5 CQB Position Distribution      FROZEN 02.09
████████████████████  #16 FREEZE                           FROZEN 02.09
████████████████████  #17.0 Under Fire + Wound Contract    FROZEN 02.09
████████████████████  #17.1 Under Fire Signal              FROZEN 03.09
████████████████████  #17.2 Suppression Contract           FROZEN 03.09
████████████████████  #17.3 Wound Safety Response          FROZEN 03.09
░░░░░░░░░░░░░░░░░░░░  #17.4 UnderFire Safety Response      not open
░░░░░░░░░░░░░░░░░░░░  ФАЗА V   #17–#23 Adaptive
░░░░░░░░░░░░░░░░░░░░  ФАЗА VI  #24–#26 Commander / Planner
```

**Сейчас открыто:** **#17.3 FROZEN.** **#17.4 не открыт.** **#17.2 FROZEN.** **#17.1 FROZEN.** **#17.0 FROZEN.** **#16 FROZEN.** **#16.5 FROZEN.** **#16.4 FROZEN.** **#16.3 FROZEN.** **#13.2C Protection Geometry Bake OPEN / CURRENT.** **#15A FROZEN.** **#15B FROZEN.** **#16.0 FROZEN.** `#16.6` не существует. `#17.4` не открывать. Group/CQB = intent + spatial context, не второй Movement/Combat executor. Point-based `#13` не улучшать. Acquire disk **0.60** и stuck **0.05** не крутить. `CanFireThrough` ≠ Combat Fire. `ThreatDirection ≠ DesiredFacing`. `ThreatDirection ≠ Target/Fire/Aim`. `Corner ≠ Peek`. `Surface end ≠ Edge`. Shared geometry ≠ Group AI. Solve() не каждый кадр. Mismatch экспозиции не меняет DesiredPosition. Adapter не пишет MOVE_REQUEST. Issuer пишет MOVE_REQUEST только при Ready `ZoneDesiredPosition`. NoDesiredPosition не маскируется C0. Occupied ≠ Reached ≠ Acquired. Reservation не 16 слотов и не вся Surface. Solver не резервирует. Solver не знает все units. Distribution не Formation. Reservation до MOVE. Occupied только после occupancy confirm. Zone failure ≠ silent C0. Production path = ровно 1 (`POSITION_PRODUCTION_PATHS unknown=0`, `ExpectedZoneProductionPath=1 ActualZoneProductionPath=1`); legacy только Search/Retreat/Flee/RTS; zone-hold pin не даёт #14-обход hold; ThreatDirection только knowledge (Move/Facing/Fire/Aim — не его выходы); WeaponTacticalProfile = preference (movement/G6/Readiness/RoE — не его выходы).

**Defect / Diagnostics Track (1.17–1.62):** Stage 0 / M.3 / D-15 / D-01 / D-08B B2 PASS. **R-14NAV.2 Play PASS.** **#13.2D.1–.5 LIBRARY PASS.** **#13.2D.6–.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.0–.6 FROZEN.** **#13.2G.0 FROZEN.** **1.58: #13.2G.2 FROZEN — Legacy Boundary Verification. PathOwner (Zone/Legacy/None) + `LegacyBoundaryGuard`, канал `LEGACY_COVER_BOUNDARY`, emergency на Zone-owned только explicit-allow, zone failure → owner None, silent repair запрещён. EditMode `LegacyBoundaryTests` 35/0; Play `ZoneLegacyBoundaryPlay` 28/0; 40-unit `Infantry_20260831_224754` violations=0, ExpectedLegacyBoundary=1/Actual=1.** **1.59: #13.2G.3 FROZEN — Remove Production CoverCandidate Consumers. Overlay-потребление (TacticalCover/EmergencyCover/Peek) выключено на zone-eligible states; `ResolveCoverAwareGoal` zone-ветка структурно без cover-derived reads (advance к точке приказа сохранён); `CoverCandidate` помечен LEGACY_TEST_ONLY (rename в .4). Счётчики `LEGACY_CONSUMER Attack=0 Defense=0 Search>0`. EditMode `LegacyRemovalTests` 15/0 (reflection-сканы Zone×CoverCandidate); Play `ZoneLegacyBoundaryPlay` 34/0; 40-unit `Infantry_20260901_000846` violations=0, AttackLegacyConsumer=0, ZoneC0=0, Occupied=15.** **1.60: #13.2G.4 FROZEN — Legacy TEST_ONLY Quarantine. Машинный rename `CoverCandidate` → `LegacyCoverCandidate` (131 файл). Reference-scan Zone production = 0 legacy references. EditMode `LegacyQuarantineTests` 20/0; Play 36/0; 40-unit `Infantry_20260901_004426` violations=0, Search=35256, Occupied=17.** **1.61: #13.2G.5 FROZEN — Final Legacy Removal Verification. Один canonical production path; машинный scan всех `_Scripts` production = 0 undocumented legacy references; path-owner матрица без смешанных; C0-продюсеры `C0_PRODUCE Zone=0 Unknown=0`; `POSITION_PRODUCTION_PATHS zone>0 legacy only allowed consumers unknown=0`; shared utilities без legacy-членов; `ResolveCoverAwareGoal` structural + runtime hold. EditMode `LegacyFinalRemovalTests` 26/0; Play 43/0; 40-unit `Infantry_20260901_104629` violations=0, zone=36/legacy=199/unknown=0, Occupied=13.** **1.62: #13.2G.6 FROZEN — Final Migration Freeze, #13.2G FROZEN. Freeze-матрица + `ExpectedZoneProductionPath=1`. Дефект: 40-unit `114246` violations=3 (stale #14-route Keep при goal mission→hold, hop обходил zone-hold). Fix: `ResolvePointMovementHop` pin `zoneHold → hop=goal` (#14 не переписан). EditMode `FinalMigrationFreezeTests` 12/0 (пакет 935/934, только pre-existing E2); Play 51/0; повторный 40-unit `Infantry_20260901_152502` violations=0, zone=44/legacy=314/unknown=0, C0_PRODUCE Zone=0/Unknown=0, occupied=30 (больше hold-циклов после pin, не дефект), бой selections=648/shots=67. M2 = Tactical Individual COMPLETE.** Не закрывать #13.2C из-за `zoneCount=507`.

---

## Философия и конечное видение

**Цель** — тактическая сила уровня «один солдат = исполняющий контур», не «умный бот в вакууме». Каждый слой отвечает на свой вопрос; слои соединяются узкими контрактами.

Конечный результат (не вся текущая реализация):

- солдат **видит и понимает** ситуацию (восприятие, память, звук, доклады);
- **получает задачу** и умеет её менять при сопротивлении;
- **выбирает позицию** (укрытие, маршрут, готовность, lean);
- **ведёт бой** через общий combat executor;
- **адаптируется**, когда первый план не сработал;
- на высоком уровне **командир** распределяет задачи между группами, а planner выбирает **что попытаться сделать**, не как нажать спуск.

Игрок не должен выучить «болванчиков на точках».

Принцип разработки: сначала заморозить слой приёмкой (EditMode + Play), потом открывать следующий. Не чинить AI ретюном зрения. Не добавлять BT / GOAP / HTN, пока не работает цепочка `Decision → Command → State → Execution` для одного юнита. Planner — только **#26**.

---

## Центральный цикл

```text
                 МИССИЯ / ПРИКАЗ
                        ↓
              СИТУАЦИЯ / ЗНАНИЕ
         (Perception + Sound + Reports + Memory)
                        ↓
                    ТАКТИКА
         (State, RoE, Search, Cover, Movement, Group)
                        ↓
                   ПОЗИЦИЯ
         (укрытие, маршрут, exposure, fire lane)
                        ↓
                  ГОТОВНОСТЬ
         (ReadinessState: NotReady … Aim;
          не поза оружия, не G6 Aim/Fire)
                        ↓
                    COMBAT
         (Target, G6, Discipline, Weapon, Hitscan)
                        ↓
                    ACTION
              (выстрел, движение, граната…)
                        ↓
              МИР ИЗМЕНИЛСЯ
                        ↓
                  PERCEPTION
```

Приказ задаёт **намерение**, не каждый физический шаг. Локальные решения (укрыться, lean, сменить позу) допустимы в рамках задачи и RoE.

---

## Три контура

```text
┌─────────────────────────────────────────────────────────┐
│ PERCEPTION — что солдат знает о мире                    │
│   Vision, Detection, Memory, Identity, Relationship     │
│   Sound, Ally Report → Perception Snapshot              │
│   Не ходит. Не стреляет.                                │
└─────────────────────────────────────────────────────────┘
                        ↓ read-only snapshot
┌─────────────────────────────────────────────────────────┐
│ COMBAT — как солдат стреляет, если разрешено            │
│   TargetSelector → G6 Track/Aim/Fire → Discipline       │
│   → Weapon → Hitscan / Projectile                       │
│   На префабе всегда. Не читает приказы AI.              │
└─────────────────────────────────────────────────────────┘
                        ↑ gates (RoE, CombatIntent, Readiness pose)
┌─────────────────────────────────────────────────────────┐
│ TACTICAL AI — задача, намерение, тактика                │
│   UnitAIState, Commands, Hold/Engage, RoE, Search       │
│   Cover, Movement, Readiness, ThreatDirection, Group    │
│   Не жмёт спуск.                                        │
└─────────────────────────────────────────────────────────┘
```

**Префаб.** Боевой контур на `Unit.prefab` всегда. `UnitAIController` **стоит на префабе и выключен** (`m_Enabled: 0`). Арена включает его у Player/Enemy; Neutral остаётся без AI. Спавнер **не** делает `AddComponent`. `CombatReadinessController` добавляется, когда AI стартует.

### Нерушимые равенства

```text
увидел           ≠  выбран
выбран           ≠  можно целиться
можно целиться   ≠  решение Fire
решение Fire     ≠  выстрел ушёл
разрешена сила   ≠  стрелять
Engage (AI)      ≠  Fire (G6)
Hold (AI)        ≠  выключить Combat (Track остаётся)
ImmediateThreat  ≠  ThreatLevel.High
ImmediateThreat  ≠  Fire
RoE Allow        ≠  Fire
звук             ≠  Observed
звук             ≠  AimPoint
звук             ≠  Fire
доклад           ≠  увидел
AI.EngageTarget  ≠  Combat.SelectedTarget   (#12: наблюдаемый факт, не auto-merge)
Readiness.Aim    ≠  G6.Aim  ≠  Fire  ≠  поза Aiming
ThreatDirection  ≠  точная позиция врага
Cover overlay    ≠  Move  ≠  Fire
Destination      ≠  Route
Acquired         ≠  Occupied
Nav Reached      ≠  Cover acquired
Weapon Role      =  preference, not restriction
```

---

## Правило работы

Нумерация **#1–#16 не ломается**. Она отражает зависимости. #13–#16 расширяются подэтапами. После #16 идут **#17–#26** — продолжение той же машины.

Старые ярлыки «#13 отряд / #14 командир / #15 укрытие / #16 planner» были заглушками. После закрытия одиночного контура (#12) содержание уточнено: сначала индивидуальная тактика, затем группа. Командир и planner — #24–#26.

Канон укрытия с 1.15: **bake = где физически есть защита**, **runtime = можно ли и как использовать её сейчас**. Пригодность торца/края Surface **не** задача bake. Point-based `#13` / `#13.2B` — доказанный legacy, не улучшать. Runtime-слой — **#13.2D Zone Position Solver**, не `#13.3`.

| # | Слой | Статус |
|---|------|--------|
| 1 | Vision | **FROZEN** |
| 2 | Identity | **FROZEN** |
| 3 | CombatIntent (Hold / Engage) | **FROZEN** |
| 4 | Search locomotion | **FROZEN** |
| 5 | Attack / Retreat / Flee | **FROZEN** |
| 6 | Game commands 6.1–6.4 | **CLOSED** |
| 7 | ImmediateThreat + живой RoE | **CLOSED 24.08.2026** |
| 8 | Combat events / sound в мир | **CLOSED 25.08.2026** |
| 9 | Звук и доклад в AI snapshot | **CLOSED 25.08.2026** |
| 10 | Search 2.0 | **CLOSED / FROZEN 26.08.2026** |
| 11 | Приоритет / отмена приказов | **CLOSED / FROZEN 26.08.2026** |
| 12 | Калибровка цели и огня | **CLOSED / FROZEN 26.08.2026** |
| 13 | Dynamic Cover (13.0–13.8) | **CLOSED / FROZEN 27.08.2026** — legacy points; снять production в **#13.2G** |
| 13.2B | Extended Cover Position Bake | **CLOSED** как scene point-bake; library/tests |
| 13.2C | Protection Geometry Bake | **OPEN / CURRENT** |
| 13.2D | Zone Position Solver | **.1–.5 LIBRARY PASS.** **.6–.12 FROZEN.** |
| 13.2E | Hidden / Peek / Exposed | **FROZEN** |
| 13.2F | Zone → Tactical Integration | **.0–.6 FROZEN** |
| 13.2G | Legacy Cover Removal | **#13.2G FROZEN.** .0 inventory; .2 boundary; .3 consumer removal; .4 quarantine; .5 final removal verification; .6 final migration freeze (violations=0, single path, `ExpectedZoneProductionPath=1`). **#13.2G.1 не открыт (overlay-disable покрыт .3)** |
| 14 | Tactical Movement + Lean (14.0–14.10) | **CLOSED / FROZEN 27.08.2026** |
| 14B | Readiness State | **FROZEN 01.09.2026** — freeze validation на migrated zone path (EditMode 23/0, Play 29/0, 40-unit readiness жив) |
| 14C | Threat Direction Knowledge | **FROZEN 01.09.2026** — freeze validation на zone path (EditMode 34/0, Play 21/0, 40-unit cross-layer); knowledge ≠ Cover/Move/Aim подтверждено |
| 15 | Weapon role + Rank behaviour (15A, 15B) | **#15A FROZEN 02.09.2026.** **#15B FROZEN 02.09.2026** (`.0–.3`). |
| 16 | Group + CQB (16A, 16B) | **#16 FROZEN 02.09.2026** (`.0–.5` + full regression). `#16.6` не существует. |
| 17 | Under Fire + Wound | **#17.0 FROZEN** — WoundState / CanContinueFighting. **#17.1 FROZEN** — incoming Gunshot → UnderFire window. **#17.2 FROZEN** — Suppression01 / TacticalSafetyPressure. **#17.3 FROZEN** — Injured → safety movement intent |
| 18 | Suppression | не открыт |
| 19 | Reposition | не открыт |
| 20 | Adaptive Attack | не открыт |
| 21 | Flank / alternative route | не открыт |
| 22 | Fire & Maneuver | не открыт |
| 23 | Grenades / special actions | не открыт |
| 24 | Commander | не открыт |
| 25 | Squad tactics | не открыт |
| 26 | High-level planner (HTN / GOAP / Utility / BT) | не открыт |

### Шесть фаз

| Фаза | Этапы | Смысл |
|------|-------|--------|
| **I** | #1–#6 + Perception + A10 | Честный одиночный солдат: видит, понимает, двигается, стреляет, принимает приказ |
| **II** | #7–#12 | Живой боец: угроза, RoE, звук в мире и в AI, поиск, приоритет приказов, калибровка цели |
| **III** | #13–#15 | Индивидуальная тактика: зоны укрытия → solver позиции → движение → готовность → роль оружия / competence |
| **IV** | #16 | Группа и CQB |
| **V** | #17–#23 | Адаптивный бой |
| **VI** | #24–#26 | Командир, тактика отряда, planner |

### Канон укрытия (фаза III)

Ключевой принцип:

> **Bake описывает, где физически существует возможность защиты. Runtime определяет, можно ли и как именно использовать её сейчас.**

Нельзя мыслить:

```text
Bake → Edge → «это пригодный торец» → runtime
```

Канон:

```text
Bake → Surface + геометрические концы
     → runtime solver
     → конкретный юнит + ThreatDirection
     → «этот конец сейчас пригоден / не пригоден»
```

Было (legacy #13, FROZEN до #13.2G, не улучшать):

```text
Geometry → points → CoverCandidate → Classify → Score → Occupy point
```

Становится:

```text
WORLD GEOMETRY
      ↓
ProtectionGeometry
      ↓
BAKE                                        ← #13.2C
      ↓
 Surface / Opening+Jambs / Window
 CornerPocket / Obstacle
      ↓
ThreatDirection + Unit + NavMesh            ← #14C + солдат
      ↓
ZONE POSITION SOLVER                        ← #13.2D
      ↓
DesiredPosition / DesiredFacing / ExposureMode
      ↓
Tactical Movement                           ← #14, не reopen
      ↓
Navigation → Arrival → Acquired
      ↓
Hidden / Peek / Exposed                     ← #13.2E
```

`Surface` — непрерывная защитная поверхность, не «много CoverPoint». Зона делится между бойцами только когда это нужно, не заранее слотами.

Дорогая геометрия — один раз. Конкретная позиция — дешёвый runtime solve по событию, не 60 Гц. Десять юнитов шарят одну Surface, не десять сканов стен.

Рабочий порядок (строгий):

```text
1. Закончить #13.2C                         ← сейчас
2. #13.2D  «где именно этому бойцу стоять внутри этой зоны?»
3. #13.2E  «он сейчас Hidden / Peek / Exposed?»
4. #13.2F  передать позицию существующему Movement
5. #13.2G  удалить point-based production
6. Freeze #14B Readiness + #14C Threat Direction
7. #15A Weapon Tactical Profiles
8. #15B Rank Behaviour
9. #16 Group + CQB
```

После #13.2G в production нет параллели `ProtectionZone + CoverCandidate`. `CoverCandidate` — только `LEGACY_TEST_ONLY` / migration / editor. Не тащить старую архитектуру дальше.

### Канон Weapon Tactical Profile (#15A.0)

Контракт FROZEN 01.09.2026 (v1.67). Один и тот же AI начинает учитывать характер оружия как **предпочтение**, не ограничение: `Weapon Role = preference, not restriction`.

```text
Weapon
    ↓
WeaponTacticalProfile (read-only, deterministic)
    ↓ предпочтения
дистанция / сектор / стабильность LOS / CQB / open / стабильность позиции / exposure
    ↓
Zone Position Solver / Tactical choice   ← 15A.1 preference layer (ranking only; solver frozen)
```

Нерушимые правила:

- **Отдельный слой.** Профиль не смешивается с `WeaponDefinition`, `WorkingRange`, `EffectiveRange`, `OpticRange`, G6, FireDiscipline, Rank. `WorkingRange = 220 м` — физико-боевая дисциплина; `LMG PreferredDistance = Far` — тактическое предпочтение (band, не метры).
- **Role ≠ Class.** `WeaponDefinition.WeaponClass → WeaponTacticalRole` — one-way маппинг (`WeaponTacticalProfiles.FromWeapon`); тот же тип оружия может нести другой профиль. Классы: Shotgun→ShotgunCqb; LMG/HMG/AGL→LmgSupport; SniperRifle/Dmr/Marksman→SniperDmr; остальное→GenericRifle; null→Neutral.
- **PreferenceStrength** 0..1: 0 = почти безразлично, 1 = сильное предпочтение. `strength=1` — не запрет других позиций.
- **Default = Neutral** (GenericRifle для стволов без спецпрофиля). `missing profile ≠ NoPosition ≠ Fire disabled`.
- **Immutable + deterministic.** Readonly-структура, разделяемые канонические инстансы; runtime unit не меняет профиль.
- **Rank НЕ вход** (#15B). Одинаковый профиль даёт одинаковое предпочтение независимо от rank.
- **Zone — dependency contract only.** Профиль совместим с Zone/DesiredPosition/Exposure/ThreatDirection, но .0 не меняет Zone Solver; передача в tactical layer без вызова movement.
- **Не подключено:** G6, Fire, Aim, RPM, AimProgress, Readiness, RoE. Телеметрия `WEAPON_TACTICAL_PROFILE` — описание preference, не решение.

Профили первой версии:

| Role | Предпочтение |
| ---- | ------------ |
| GenericRifle | Mid дистанция, Standard сектор, универсальность (слабое предпочтение) |
| LmgSupport | Far + Wide сектор + стабильная позиция (support) |
| SniperDmr | Far + узкий сектор + стабильная LOS (0.9), избегает exposure |
| ShotgunCqb | Near + CQB corners/rooms (0.9) |
| Neutral | без предпочтения (strength 0) |

Приёмка #15A.0: EditMode `WeaponTacticalProfileTests` **26/0**; Play `WeaponTacticalProfilePlay` **16/0** (MOVE=0, DESTINATION=0, FIRE=0, Zone untouched); 40-unit — `WEAPON_TACTICAL_PROFILE profilesLoaded=0 Expected=0 Actual=0` (production не обязан менять тактику на этапе контракта).

### Канон Weapon Position Preference (#15A.1)

Этап FROZEN 02.09.2026 (v1.69). Профиль **ранжирует** допустимые позиции после Zone Solver — **не запрещает** их. `strength=1 ≠ запрет`.

```text
ProtectionZone
    ↓
ZonePositionSolver (FROZEN)
    ↓
Candidate / Position options
    ↓
WeaponPositionPreferenceEvaluator / WeaponTacticalZonePreference
    ↓
selection (reservation после ranking)
```

Нерушимые правила:

- **Solver не трогаем.** `ZonePositionSolver` остаётся генератором «где физически можно стоять».
- **Нет HugeTacticalCoverScore.** Только небольшой профильный preference layer (`DistanceFit`, `SectorFit`, `LOSFit`, `CQBFit`, `StabilityFit`).
- **strength=1 ≠ запрет.** Unavailable preferred → next ranked candidate, не `NoPosition`.
- **Rank НЕ вход** (#15B). **ThreatDirection / DesiredFacing / Exposure / G6 / Readiness не мутируются.**
- **Production .1:** `EmitWeaponPositionPreference` на ready zone destination. Полный loop ranking→reservation — **#15A.2**.
- **Арена .1:** emit мог быть Neutral (`weapon=none`) без runtime bind — закрыто в #15A.2.
- **SampleScene:** `TacticalWorld.m_EnableZoneTacticalIntegration=1` обязателен для zone path / emit.
- **Телеметрия:** `WEAPON_POSITION_PREFERENCE` + `_index` `WEAPON_TACTICAL_INTEGRATION Expected=1 Actual=1`.
- **Приёмка:** EditMode `WeaponPositionPreferenceTests` **33/0** (повтор 02.09 в общем пакете 78/0 после LOS/stability lerp); Play `.1` freeze `14/0`; 40-unit `.1` `Infantry_20260902_112916`. Neutral-on-arena без bind — закрыто в #15A.2.

### Канон Runtime Weapon Tactical Preference Selection (#15A.2)

Этап **FROZEN 02.09.2026** (v1.72). Runtime identity оружия доходит до immutable `WeaponTacticalProfile` через `WeaponTacticalProfiles.FromWeapon`. Preference **ранжирует** физически допустимые solver-опции **до** reservation.

```text
WeaponDefinition
    ↓ FromWeapon (единственный mapping)
WeaponTacticalProfile
    ↓
ZonePositionSolver (valid options only)
    ↓
Rank (deterministic)
    ↓
Reservation (preferred denied → next)
```

Нерушимые правила:

- **Solver не меняем.** Preference не создаёт позиции и не превращает кандидата в `NoPosition`.
- **Evaluator не знает M4/M249/SVD/Benelli** — только профиль. Mapping централизован.
- **strength=1 ≠ restriction.** Rank не вход (#15B).
- **Reservation после ranking.** Denied preferred → next ranked valid.
- **Телеметрия `_index`:** `WEAPON_POSITION_PREFERENCE profilesApplied / neutralFallback / weaponDistinctProfiles` плюс `WEAPON_TACTICAL_INTEGRATION Expected=1`. Armed Neutral fallback должен быть 0; unarmed Neutral (faction) не считается fallback.
- **Не трогаем:** G6, Fire, RoE, Readiness, ThreatDirection, DesiredFacing, WorkingRange/EffectiveRange, CoverCandidate, #16.
- **Приёмка:** EditMode `WeaponTacticalRuntimePreferenceTests` в пакете **78/0**; Play `WeaponTacticalPreferencePlay` **32/0** (`WeaponTacticalPreferencePlay_LAST.txt`); 40-unit `Infantry_20260902_131847` — `profilesApplied=20 neutralFallback=0 weaponDistinctProfiles=4`; timeline armed `weapon≠none` (M4 GenericRifle, M249 LmgSupport, SVD/Sniper762 SniperDmr, BenelliM4 ShotgunCqb). `WEAPON_TACTICAL_PROFILE weapon=none` на t=0 до bind — не armed Neutral fallback.

### Канон Tactical Position Selection (#15A.3)

Этап **FROZEN 02.09.2026** (v1.72). Preference ranking становится **выбранной зарезервированной позицией**. Профиль влияет только на `PreferenceScore`, не является tactical decision.

```text
valid candidates → preference rank → reserve in order → Selected
```

- `WeaponTacticalPositionSelection`: Candidate / PreferenceScore / Rank / ReservationResult / Selected.
- Нет `weapon role → NoPosition`. Нет CoverScore/SafetyScore/CombatScore.
- Конкуренция: одинаковый valid set, разные профили, разный ranking, один candidate не делят если reservation запрещает.
- Телеметрия `WEAPON_POSITION_SELECTION` (не каждый кадр) + `_index` selectionCount / reservationFallbackCount.
- **Приёмка:** EditMode `WeaponTacticalPositionSelectionTests` в пакете **78/0**; Play occupied preferred → next + `WEAPON_POSITION_SELECTION`; 40-unit `selectionCount=1584 reservationFallbackCount=0 selectionDeniedAll=0`, `selected=1` на armed units. Fallback на арене не обязателен (часто `candidateCount=1`); конфликт/DeniedNext закрыт Play fixture.

### Канон Rank Behaviour Contract (#15B.0)

Этап FROZEN 02.09.2026 (v1.74). Rank — **модификатор competence**, не новый solver и не вход в `#15A`. G6 / fire не менялись.

```text
Zone → valid positions → WeaponTacticalProfile → Weapon Position Preference
  → Rank Behaviour (contract only on .0)
  → Selection / Decision   ← .0 ещё не подключен
```

`RankBehaviourProfile` (readonly): Kind + DecisionConsistency / PositionPreferenceConfidence / RepositionDiscipline / FallbackQuality / TacticalCommitment (все 0..1).

Mapping централизован: `UnitCombatRankDefinition` / asset index → Kind.

| Asset | DisplayName | Kind |
|-------|-------------|------|
| Rank_Recruit | Recruit | Recruit |
| Rank_Soldier | Soldier | Soldier |
| Rank_Veteran | Corporal | Corporal |
| Rank_Specialist | Veteran | Veteran |
| Rank_Elite | Elite | Elite |
| null / unknown | — | Neutral |

- **Weapon → что предпочитает. Rank → насколько качественно.** M249+Recruit и M249+Corporal оба `LmgSupport`.
- **Default Neutral:** missing/unknown ≠ `NoPosition` ≠ поломка selection.
- **Evaluator отделён:** `RankBehaviourEvaluator.Evaluate` → `RankBehaviourEvaluation` (CompetenceScore). Не Select / не reservation.
- **Production .0:** `UnitRankBehaviourProfile` на юните, emit `RANK_BEHAVIOUR` (unit/rank/profile). Selection/G6/Readiness/RoE/ThreatDirection/Zone не меняются.
- **Телеметрия `_index`:** `RANK_BEHAVIOUR profilesLoaded ExpectedRankBehaviour=1 ActualRankBehaviour=1`.
- **GATE checklist `.0`:** сырой `NoVisibleTarget` — диагностическая телеметрия, не freeze-gate. Gate = `InvalidNoVisibleTarget=0` (`visibleNow=1` AND `gateResult=NoVisibleTarget`). `visibleNow=0` AND `NoVisibleTarget` = expected G6 refusal (`ExpectedNoVisibleTarget`). Не маскировать отказ (`if !visibleNow → не считать событие`) и не крутить G6 ради нуля сырого счётчика.
- **Приёмка:** EditMode `RankBehaviourContractTests` **31/0**; Play `RankBehaviourPlay` **22/0**; 40-unit `Infantry_20260902_140117` (~423 с). **FROZEN.**

```text
#15B.0 — FROZEN

Arena: Infantry_20260902_140117

RANK_BEHAVIOUR: PASS 1/1
NoWeapon: 0
Invalid vis1+NoVisibleTarget: 0

Raw NoVisibleTarget: 1
Expected refusal: 1

P02 / Player M249 / Soldier:
visibleNow=0, los=1, lof=1, aimPointValid=1,
g6State=Aim → NoVisibleTarget, fire=0.

Interpretation:
No G6 contract violation.
Raw NoVisibleTarget is diagnostic telemetry, not a gate failure,
when visibleNow=0.
```

### Канон Rank → Decision Quality (#15B.1)

Этап FROZEN 02.09.2026 (v1.76). Rank впервые влияет на выбор: **качество решения** между уже допустимыми кандидатами. Не новые тактические возможности.

```text
Zone valid candidates
        ↓
Weapon Tactical Preference     ← #15A, не пересчитывается
        ↓
Rank Behaviour / RankDecisionEvaluator
        ↓
final ranking / selection
        ↓
Reservation                    ← контракт не меняется
```

- **Weapon говорит, что предпочтительно. Rank — насколько последовательно это используется.**
- **Нельзя:** Rank → position type (`Recruit только Near`). Нельзя создавать/запрещать physically valid position. Нельзя менять Zone Solver, `WeaponTacticalProfile`, Readiness, Fire/G6, RoE.
- **Математика `.1`:** `PreferenceAdherence` = `PositionPreferenceConfidence`; `DecisionStability` = `DecisionConsistency`; `FallbackDiscipline` = `FallbackQuality`. Indifference band `max(0, 0.18 − adherence×0.28)`: внутри band — listed-order tie-break (низкий rank менее различает близкие weapon scores); вне band — weapon score. Neutral = identity. Hold = `DecisionStability×0.12` на current candidate.
- **Weapon ranking не дублируется.** `RankDecisionEvaluator` принимает уже посчитанный weapon score; нет Distance/CQB/LOS/sector.
- **Deterministic.** Одинаковые weapon+rank+candidates+context → одинаковый порядок. Random нет.
- **Reservation:** Rank меняет порядок обхода, не отменяет denied→next. Все available остаются кандидатами.
- **Телеметрия** `RANK_DECISION` (не каждый кадр) + `_index` `ExpectedRankDecision=1 ActualRankDecision=1` + `rankDistribution` / `rankProfileApplied` / `rankInfluenceApplied`.
- **GATE:** `InvalidNoVisibleTarget=0`. Сырой `NoVisibleTarget` не failure.
- **Не вводить:** morale, suppression, panic, leadership, squad, CQB, особые правила стрельбы.
- **Приёмка:** EditMode `RankDecisionQualityTests` **34/0**; Play `RankDecisionPlay` **21/0**; 40-unit `Infantry_20260902_144533`. **FROZEN.**
- **Дальше:** `#15B.2 Rank → Fallback / Reposition Discipline` — OPEN (v1.78).

### Канон Rank → Fallback / Reposition Discipline (#15B.2)

Этап FROZEN 02.09.2026 (v1.79). Rank влияет на **качество повторного выбора** после потери текущей тактической позиции. Не создаёт новых tactical possibilities. Не squad / morale / CQB.

```text
текущая позиция больше недоступна
        ↓
re-evaluation   ← существующие причины, без новой event-системы
        ↓
Weapon Preference + Rank Behaviour
        ↓
next valid candidate
```

- **Причины потери (уже существующие):** reservation denied; candidate invalid; tactical position unavailable; текущий movement/goal требует re-evaluation. Новой event-системы нет.
- **FallbackDiscipline + DecisionStability** из `.0/.1`. Низкий rank быстрее уходит с идеального варианта на валидный fallback; высокий лучше держит intent и меньше лишних reposition. **Не random bad decision.**
- **Hard restriction запрещён:** любой physically valid candidate доступен любому Rank. Различается selection order / re-evaluation / fallback discipline.
- **Reservation:** denied → next. Rank не перепрыгивает контракт.
- **Decision stability (минимальная policy, не hysteresis-система):** `NoiseBand = 0.012 + DecisionStability×0.05`. Если current всё ещё available и gain challenger `< NoiseBand` — держать current (tiny 0.80 vs 0.81 не даёт A→B→A→B). Neutral band = floor 0.012. Event-driven / coalesced; **не** re-rank каждый кадр. `same tactical situation → no pointless reposition`.
- **Production:** `CommitRankedSolve` передаёт `RankDecisionContext(CurrentCandidateId)` из `UnitRankFallbackState`; `WeaponTacticalPositionSelector.ApplyStabilityHold` ставит current первым в reservation walk при keep.
- **Телеметрия:** `RANK_FALLBACK` (`unit rank weapon fromCandidate failureReason selectedFallback fallbackRank reEvaluation`) на реальном loss; `RANK_REEVALUATION` только на decision event, не каждый кадр. `_index`: `ExpectedRankFallback / ActualRankFallback`, `fallbackCount`, `repositionCount`, `oscillationCount` (**ожидание 0**), `reEvaluation`.
- **GATE:** `InvalidNoVisibleTarget=0`. Сырой `NoVisibleTarget` не failure.
- **Не вводить:** morale, suppression, panic, leadership, squad rank, command authority, CQB, Rank→Fire/G6/Readiness/speed/weapon role, `Corporal can enter / Recruit cannot`.
- **Приёмка:** EditMode `RankFallbackDisciplineTests` **39/0**; Play `RankFallbackPlay` **41/0**; 40-unit `Infantry_20260902_153738`. **FROZEN.**
- **Дальше:** `#15B.3 Rank × Weapon Integration / Freeze` — OPEN (v1.80).

### Канон Rank × Weapon Integration / Freeze (#15B.3)

Этап FROZEN 02.09.2026 (v1.81). Не новый поведенческий механизм. Собрать `#15A` + `#15B.0–.2`, проверить совместную работу, заморозить параметры. **#16 CQB не открыт.**

```text
Zone valid candidates
        ↓
WeaponTacticalProfile
        ↓
Weapon Position Preference
        ↓
RankBehaviourProfile
        ↓
Rank Decision Quality
        ↓
Fallback / Decision Stability
        ↓
Reservation
        ↓
Selected Tactical Position
```

- **Главный вопрос:** Rank меняет качество/дисциплину выбора, Weapon меняет тактическое предпочтение; слои не поглощают друг друга. `final decision = f(Weapon, Rank, candidates, context)`.
- **Матрица:** 4 weapon roles (GenericRifle / LmgSupport / SniperDmr / ShotgunCqb) × 5 ranks. Runtime обязан разрешать каждую комбинацию. Не 20 уникальных gameplay-сценариев.
- **Baseline:** сначала только Weapon ranking; затем Weapon+Rank. Rank модифицирует в Frozen rules; LMG preference не становится Sniper/Shotgun.
- **Особые оси:** один Rank + разные Weapons сохраняет `#15A`; одно Weapon + разные Ranks подтверждает `#15B`.
- **No hard ban:** никто не делает valid→invalid и не порождает NoPosition из preference.
- **Reservation:** ranking → reservation, не наоборот. Denied → next.
- **Re-evaluation:** tiny 0.80 vs 0.81 keep; clear 0.80 vs 0.85 — Frozen DecisionStability/FallbackDiscipline. oscillationCount=0.
- **Новых параметров нет.** Freeze-цифры Weapon/Rank/`NoiseBand` аудируются тестами; fail → contract, не подкрутка коэффициента.
- **Телеметрия:** `WEAPON_RANK_POSITION_DECISION` (unit weapon weaponRole rank rankProfile candidateCount selectedCandidate weaponPreference rankInfluence reEvaluation reservationResult). Старые каналы сохранены.
- **40-unit structural:** WEAPON_TACTICAL_INTEGRATION 1/1, RANK_BEHAVIOUR 1/1, RANK_DECISION 1/1; weaponProfilesApplied>0; rankProfilesApplied>0; armed neutralWeaponFallback=0; combat Neutral rank=0; oscillationCount=0. Не требовать долю Sniper/LMG позиций.
- **GATE:** `InvalidNoVisibleTarget=0`. Сырой `NoVisibleTarget` не failure.
- **Приёмка:** EditMode `WeaponRankIntegrationTests` **34/0**; Play `RankWeaponIntegrationPlay` **46/0**; 40-unit `Infantry_20260902_161206`. **FROZEN.** **#15B FREEZE.**
- **Дальше:** `#16.0 Group Contract` — OPEN (v1.82). CQB не открыт.

### Канон Group Contract (#16.0)

Этап FROZEN 02.09.2026 (v1.83). Минимальный Group layer поверх замороженного одиночного бойца. **Не CQB.** Не Combat/Movement executor.

```text
Group
 ├─ Leader
 ├─ Members
 ├─ Formation
 ├─ Spacing
 ├─ Role
 └─ Sector

Group decision → individual tactical choice → Zone / Weapon / Rank → Movement / Combat
```

- **Leader** задаёт только direction / tempo / objective / formation. Не `MoveTo` / `TurnTo` / `Fire`. Не Transform-follow. Не микроменеджмент каждого бойца.
- **Membership:** `GroupId` + Leader + Member list + Role. Один member — одна группа. Лидер не дублируется. Потеря лидера не ломает collection: acting leader = lowest remaining unitId, integrity Degraded (contract fallback, не тактика смены командования). Enumeration deterministic.
- **Formation = данные/intent, не точки:** Column / Line / Wedge / CompressedColumn. Relative offsets + spacing policy + direction. Не заранее испечённые formation points. **Formation ≠ reservation.** Конкретная позиция — individual Zone solver (#16.1+).
- **Spacing:** Compact / Normal / Wide — relative intent, не collision/path/slots/terrain.
- **Role:** Leader / Member. Assault/support/cover/reserve — #24 Commander, не #16.0.
- **Sector:** group-level direction + angular sector. `ThreatDirection ≠ Group Sector`. ThreatDirection остаётся knowledge.
- **Contact:** FormationIntact / FormationDegraded / FormationBroken. Формация может распасться; individual AI pipeline жив. Полноценная реакция на огонь — #17–#22.
- **Телеметрия:** `GROUP_CREATED` / `GROUP_FORMATION` / `GROUP_INTENT` (groupId leader memberCount formation spacing direction sector). Не позиционные данные каждый кадр. `_index` `GROUP_CONTRACT Expected/Actual`.
- **Не вводить:** CQB Stack, entry order, jambs, slice-the-pie, dead space, breach, fire & maneuver, suppression, squad doctrine.
- **Приёмка:** EditMode `GroupContractTests` **35/0**; Play `GroupContractPlay` **56/0**; 40-unit `Infantry_20260902_164922`. **FROZEN.**
- **Дальше:** `#17.3 FROZEN`. **`#16.6` не существует.**

### Канон Formation Distribution (#16.1)

Этап FROZEN 02.09.2026 (v1.85). Formation влияет на **какие candidate positions получает конкретный боец**. Group по-прежнему не владеет Transform, не резервирует точки и не двигает юнитов.

```text
GroupContract (formation intent)
        ↓
FormationDistribution (relativeOffset / preferredWorldPosition)
        ↓
Individual Candidate Generation (tactical + formation-biased)
        ↓
existing selection / decision
```

- **FormationDistribution не выбирает победившего кандидата.** Только preferred geometry для member index.
- **Offsets детерминированы:** `GetRelativeOffset(formation, memberIndex, memberCount)`. Одинаковый вход → одинаковый offset. Зависят от stable membership order + current count, не от мировой позиции бойца.
- **Formation candidate** = `leaderPosition + rotated(relativeOffset)` по Group `direction`. Это желаемая позиция, не hard lock. Дальше существующий pipeline может выбрать другой candidate.
- **Не movement mode.** Нет `SetPosition`, reservation, slot ownership, CQB, pathing override, collision shaping, member swapping.
- **Телеметрия:** `FORMATION_DISTRIBUTION` на invalidation (formation / membership / leader / direction), не каждый кадр. `_index`: `formationCandidatesGenerated>0`, `formationTransformWrites=0`, `formationReservations=0`.
- **Приёмка:** EditMode `FormationDistributionTests` **32/0**; Play `FormationDistributionPlay` **63/0**; 40-unit `Infantry_20260902_191546`. **FROZEN.**
- **#16.2 FROZEN** — Formation Bias / candidate scoring.

### Канон Formation Bias (#16.2)

Этап FROZEN 02.09.2026 (v1.87). Formation получает право **повлиять на предпочтительность уже существующих кандидатов**, но не право принудительно выбрать позицию.

```text
GroupContract
    ↓
FormationDistribution
    ↓
existing tactical candidates (+ Source=Formation)
    ↓
Formation Bias / scoring
    ↓
existing Selection
    ↓
Reservation
```

- **Bias, не solver.** `Candidate + distance/alignment → FormationBias`. Не `Formation position → guaranteed winner`.
- **Узкий третий сигнал** рядом с Weapon preference и Rank behaviour. Не UniversalTacticalScore / CoverScore / CombatScore / FormationScore / SafetyScore.
- **Геометрия только из #16.1:** расстояние до `PreferredWorldPosition`, alignment к relative offset, сторона относительно лидера. Falloff = `2 × BaseSpacingMeters` (существующий spacing, не новый порог контракта).
- **Не валидирует** NavMesh / protection / exposure / LOS / Zone / reservation. Invalid preferred = unused preference, не resurrect.
- **`Source=Formation` — origin, не priority.**
- **Только Generated → Scored.** Reservation / Occupied не трогает. Transform / Force Move / fixed slots запрещены.
- **Influence:** `0` → Weapon wins; `DefaultInfluence=0.20` может склонить близкие scores, но не hard override большого Weapon gap; `StrongInfluence=0.40` доказывает, что ordering может сдвинуться.
- **Event-driven:** `FORMATION_BIAS` на formation / membership / leader / direction, не каждый кадр.
- **Приёмка:** EditMode `FormationBiasTests` **38/0**; Play `FormationBiasPlay` **38/0** (1+3, Formation×Weapon conflict, influence levels, Column→Line reorder, MOVE=0 FIRE=0, transformWrites=0, reservations=0); 40-unit `Infantry_20260902_202255`: FORMATION_BIAS emitted=1034 formationBiasApplied=1248 formationTransformWrites=0 formationReservations=0 Expected/Actual=1/1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0 (WEAPON_RANK_POSITION_DECISION). **FROZEN.**

- **#16.3 FROZEN** — Group Cohesion / Tactical Movement.
- **#16.4 FROZEN** — CQB Entry Contract.

### Канон CQB Entry Contract (#16.4)

Этап FROZEN 02.09.2026 (v1.91). Группа получает **формальный контракт входа** в Opening. Individual movement/combat остаются владельцами действий.

```text
Group → Opening → ThreatDirection → Entry Contract
    → кто / с какой стороны / в каком порядке может войти
```

- **Геометрия существующая:** Opening + LeftJamb + RightJamb + CornerPocket. Новый bake-тип не создавать. Jamb — геометрия Opening, не CoverPoint.
- **`CqbEntryContract`:** OpeningId, EntrySide (`Left`/`Right`), LeadMember, Sequence. `Inside` не введён.
- **ThreatDirection** задаёт preferred side относительно Opening frame. Не Target, не Fire, не Aim.
- **Lead:** group leader, иначе current member order, иначе stable tie-break. Weapon/Rank не mandatory first.
- **Sequence** — логический порядок, не teleport. Unavailable member пропускается; группа не invalid.
- **CornerPocket** — tactical context, не reservation slot.
- **Не резервирует jambs.** Существующий reservation contract — единственный occupancy owner.
- **Не пишет Transform, не MoveTo/SetPosition, не Fire, не мутирует Zone.**
- **Formation** может временно переопределить порядок, но контракт не formation solver и переживает потерю member.
- **Не на .4:** slice-the-pie, dead space, room search, muzzle collision, angle allocation, breach, grenade, stairs/vertical CQB, CQB Stack, `#16.5` DesiredPosition.
- **Приёмка:** EditMode `CqbEntryContractTests` **37/0**; Play `CqbEntryContractPlay` **42/0** (threat left→Right, mirror Right→Left, Opening frame ≠ world East, member B skip); 40-unit `Infantry_20260902_214743`: CQB_ENTRY_CONTRACT emitted=115 Expected/Actual=1/1, 2 groups openingId 338 vs 341; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; formationTransformWrites=0; formationReservations=0; directGroupMoveCalls=0; directTransformWrites=0; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **FROZEN.**

- **#16.5 FROZEN** — CQB Position Distribution.

### Канон CQB Position Distribution (#16.5)

Этап FROZEN 02.09.2026 (v1.93). `CqbEntryContract` → preferred poses вокруг Opening. Не Destination, не reservation, не room-clearing.

```text
CqbEntryContract → CqbPositionDistribution → candidate → existing selection
```

- **Роли:** Lead / Left / Right / Follow. Frame Opening, не world East/West. Поворот Opening меняет `PreferredWorldPosition`, не логическую роль.
- **Lead preferred** — approach/entry pose, не приказ немедленно войти.
- **CornerPocket** — geometry для Left/Right, не forever slot / ownership.
- **Formation Distribution не переписывается.** CQB — отдельный source `TacticalCandidateSource.Cqb` внутри local decision.
- **Weapon + Rank** остаются существующим selection. CQB preference не hard ban.
- **Invalid/occupied CQB preferred не force-select.** Reservation только существующая система.
- **Не пишет Transform, не MoveTo, не Fire, не CQB reservation.**
- **Не на .5:** slice-the-pie, dead space, room search, breach, muzzle safety, grenade, multi-room, vertical/stair CQB, полноценный Stack, `#16.6`.
- **Приёмка:** EditMode `CqbPositionDistributionTests` **36/0**; Play `CqbPositionDistributionPlay` **34/0** (left→Right, mirror Right→Left, Opening rotate, unavailable skip, MOVE=0 FIRE=0 reservations=0 transformWrites=0); 40-unit `Infantry_20260902_221615`: CQB_POSITION_DISTRIBUTION emitted=25 positionCandidatesGenerated=1121 transformWrites=0 cqbReservations=0 Expected/Actual=1/1; groups 1/2 openings 338 vs 341; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **FROZEN.**

### Канон #16 FREEZE (Group + CQB)

Этап FROZEN 02.09.2026 (v1.94). Полная цепочка `.0–.5` одновременно. Новой механики нет.

```text
Group Contract → Formation Distribution → Formation Bias → Group Cohesion
    → CQB Entry Contract → CQB Position Distribution
    → individual candidate / selection → existing Movement / Combat
```

- **Group/CQB = intent + spatial context.** Не второй Movement executor. Не второй Combat executor. Не `#16.6`.
- **Mirror:** Threat Left → EntrySide Right; Threat Right → EntrySide Left. Opening frame, не world East/West.
- **Broken / unavailable:** остальные members живы, CQB contract валиден, Transform не пишется.
- **Weapon + Rank** сохраняют ownership. CQB candidate — не hard ban.
- **Reservation:** existing selector only. `cqbReservations=0`, `cqbTransformWrites=0`, `cqbMoveCalls=0`.
- **oscillationCount == 0** — freeze gate.
- **Приёмка:** EditMode `GroupCqbFullRegressionTests` **37/0** + suites `.0–.5` **216/0**; Play `GroupCqbFullRegressionPlay` **64/0**; 40-unit `Infantry_20260902_224009`. **FROZEN.**

### Канон Under Fire + Wound Contract (#17.0)

Этап FROZEN 02.09.2026 (v1.95). Попадание становится **фактом жизни/боеспособности**, который Tactical AI может читать. `.0` не выбирает Cover / Move / Retreat / Flee / Fire.

```text
existing Shot / Damage
        ↓
existing UnitHealth / InjuryResolver
        ↓
TacticalWoundContract (WoundState + CanContinueFighting)
        ↓
tactical consequence = signal only
```

- **Не второй damage pipeline.** `OnDamage` → `InjuryResolver` / `UnitHealth` → `Observe`. `UnitLifeState` (Alive / Unconscious / Dead) не менялся.
- **WoundState:** `NotInjured` / `Injured` / `Incapacitated`. Incapacitated = существующий Unconscious/Dead, не медицинская модель.
- **CanContinueFighting:** healthy + Injured → true; Incapacitated → false. Не «injured → retreat / cover / flee».
- **UnderFire ≠ Wound.** Snapshot несёт `UnderFire` как независимый вход; production `Observe` читает `#17.1` `TacticalUnderFireContract.IsActive`. Не смешивать Threat / ImmediateThreat / Suppression / Wound.
- **Combat:** ранение не выключает G6 / TargetSelector / Fire, пока существующий `UnitLifeGate` не требует этого для Unconscious/Dead. `CanContinueFighting=true` ≠ Fire. Wounded ≠ Engage.
- **Rank / Weapon:** read-only context. Нет «Recruit flees / Elite continues».
- **Телеметрия:** `WOUND_STATE_CHANGE` только при смене (unit / previousState / newState / damage / source / canContinueFighting). `_index` `WOUND_INTEGRATION Expected/Actual`, `woundEvents>0`, `validWoundTransitions>0`. Не каждый кадр.
- **Не на .0:** suppression, pain, morale, panic, retreat/cover on wound, return fire, reposition, adaptive attack, flank, grenade, penetration / bleed / shock.
- **Приёмка:** EditMode `WoundContractTests` **30/0**; Play `WoundContractPlay` **22/0** (controlled hit, Injured+CanContinue, incapacitation через existing life-state, repeated hits, MOVE=0 FIRE=0, UnderFire=0); 40-unit `Infantry_20260902_234722`: WOUND_INTEGRATION 1/1 woundEvents=1 validWoundTransitions=1 invalidWoundTransitions=0; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; CQB_POSITION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; ZONE_TACTICAL 1/1; InvalidNoVisibleTarget=0; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **FROZEN.**
- **Дальше:** `#17.3 FROZEN`. `#17.4` не открывать.

### Канон Under Fire Signal (#17.1)

Этап FROZEN 03.09.2026 (v1.96). `UnderFire` — **факт входящего огня**, не ImmediateThreat, не Wound, не Suppression, не Fire.

```text
CombatEvent.Gunshot (aimed at unit)
        ↓
TacticalUnderFireContract
        ↓
UnderFire = true  (window)
        ↓
decay → false
```

- **Источник:** существующий `CombatEventHub` / `ShotFired` hitscan. Не второй polling-контур. Miss тоже UnderFire, если выстрел направлен на юнита (`SelectedTarget` / aim context). Hit не единственный источник.
- **Не любой ShotFired в мире.** Выстрел в другого / без target / stale / unknown source / self (same `UnitTeam` root) → false.
- **Identity:** `UnitActionLogIdentity.ResolveUnitRoot`, не `transform.root` (юниты сидят под одним scene root).
- **Окно:** `UnderFireActiveWindow` = 1.5s. Burst coalesced (`lastIncomingShotTime` refresh). Несколько стрелков: true пока есть хотя бы один свежий shot.
- **Faction/RoE не входят в bool.** Incoming fire — факт, не «надо ли считать врагом».
- **Не вызывает** TargetSelector / Engage / Fire / Cover / Retreat. `#14` overlay `UNDER_FIRE` (ImmediateThreat movement) остаётся отдельным payload (`decision=` vs `reason=enter|exit`).
- **Телеметрия:** `UNDER_FIRE` на enter/exit; `UNDER_FIRE_SHOT` на каждый валидный incoming gunshot. `_index` `UNDER_FIRE Expected/Actual underFireEnter underFireExit`. Не каждый кадр.
- **Не на .1:** suppression accumulation, return fire, seek cover, morale, panic, wound response.
- **Приёмка:** EditMode `UnderFireSignalTests` **32/0**; Play `UnderFireSignalPlay` **21/0** (miss→UF+NotInjured, hit→UF+Injured, burst coalesced, expiry); 40-unit `Infantry_20260903_002252`: UNDER_FIRE 1/1 underFireEnter=22 underFireExit=20 underFireShot=158; WOUND_INTEGRATION 1/1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; CQB_POSITION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; ZONE_TACTICAL 1/1; InvalidNoVisibleTarget=0; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **FROZEN.**
- **Дальше:** `#17.3 FROZEN`. Затем `#17.4 UnderFire Safety Response` (не открыт).

### Канон Suppression Contract (#17.2)

Этап FROZEN 03.09.2026 (v1.97). `Suppression` — **накопленное давление входящего огня**, не UnderFire, не Wound, не ImmediateThreat, не движение.

```text
CombatEvent.Gunshot
        ↓
#17.1 UnderFire
        ↓
#17.2 Suppression
        ↓
read-only TacticalSafetyPressure
        ↓
будущий UnderFire / Wound Safety Response (не .2)
```

- **Единственный вход:** валидный `#17.1` shot (`TacticalUnderFireContract.Apply` → `ApplyStimulus`). `.2` не ищет стрелка и не пересчитывает incoming fire. `RealBlocker` / LoF suppressed ≠ Suppression.
- **UnderFire ≠ Suppression.** UnderFire = свежий факт (окно 1.5s). Suppression01 = bounded 0..1 + уровни None / Low / Medium / High. Допустимо UF=true+Low и UF=false+Medium во время decay.
- **Stimulus:** каждый directed shot (miss и hit) `+= 0.15`, clamp 0..1. Burst и несколько стрелков копят **одну** шкалу юнита, не per-shot / per-shooter FSM.
- **Decay:** timestamp + `SweepIfDue` **0.25s** на `TacticalUnderFireTicker` (не per-frame Tick). Явный `Tick(delta)` только в тестах. После cease fire шкала спадает к 0. UnderFire может истечь раньше Suppression.
- **Независимость:** Wound (`#17.0`) не увеличивает Suppression и наоборот. Rank / Weapon не меняют raw stimulus на `.2`.
- **Не двигает юнита.** Нет MoveToCover / Retreat / Fire / ChangeTarget. `TacticalSafetyPressure` = read-only context (`UnderFire` + `Suppression01`). `#17.3` читает только WoundState, не Suppression.
- **Телеметрия:** `SUPPRESSION_STIMULUS` на shot; `SUPPRESSION_CHANGE` на смену уровня; `SUPPRESSION_DECAY` только на переход уровня. `_index` `SUPPRESSION Expected/Actual stimulusCount suppressedUnits peakSuppression decayCount`.
- **Не на .2:** Wound Safety Response, UnderFire Safety Response, Rank/Weapon behaviour under fire, baked HighWall/Crouch cover points.
- **Приёмка:** EditMode `SuppressionContractTests` **37/0**; Play `SuppressionContractPlay` **26/0** (miss→UF+suppression+NotInjured, burst накапливает одну шкалу, cease fire → UF off / suppression remains then decay, hit→Injured независимо, multi-shooter, оси UF/Suppression/Wound разделены, FIRE=0 MOVE=0 select=0); 40-unit `Infantry_20260903_102248`: SUPPRESSION 1/1 stimulusCount=22 suppressedUnits=6 peakSuppression=1000 decayCount=3; UNDER_FIRE 1/1 enter=7 exit=4 shot=22; WOUND_INTEGRATION 1/1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; CQB_POSITION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; ZONE_TACTICAL 1/1; InvalidNoVisibleTarget=0; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **FROZEN.**
- **Дальше:** `#17.3 FROZEN`. Затем `#17.4 UnderFire Safety Response`. `#17.5 Suppression → Behaviour` не открывать раньше `#17.4`.

### Канон Wound Safety Response (#17.3)

Этап FROZEN 03.09.2026 (v1.98). Ранение впервые становится **tactical movement intent**, не Transform/Nav ownership.

```text
TacticalWoundContract.WoundState
        ↓
TacticalWoundSafetyContract
        ↓
MoveToSafety / SafetyDesiredPosition / SafetyExposureMode
        ↓
Zone Position Solver candidates
        ↓
существующий Movement / Navigation
```

- **Единственный триггер:** `WoundState`. Не UnderFire, не Suppression, не TargetSelector, не ImmediateThreat, не RoE.
- **Injured:** `MoveToSafety=true`, выбрать строго более безопасный reachable candidate. Hidden / полная защита > Peek (Partial/Crouch runtime) > Exposed. Equal/worse → reject / hold.
- **NotInjured:** нет safety response. **Incapacitated:** нет ordinary safety movement; life gate существующий.
- **Не телепорт:** valid + reachable + strictly safer. Hysteresis держит destination. Replan только по event (wound change, invalid dest, reached, material protection change) + cooldown 1.25s. Не per-frame SetDestination.
- **Combat:** Injured может `CanContinueFighting=true` параллельно с safety intent. Слой не пишет Fire / Target / RoE / Rank / Weapon.
- **Не Retreat.** Не baked cover points. Не `#17.4`.
- **Телеметрия:** `WOUND_SAFETY_SELECT` / `WOUND_SAFETY_REJECT` / `WOUND_SAFETY_MOVE_REQUEST` (не каждый кадр). `_index` `WOUND_SAFETY Expected/Actual injuredUnits safetyResponses safetyMovesStarted invalidSafetyPositions safetyOscillation`.
- **Приёмка:** EditMode `WoundSafetyResponseTests` **41/0**; Play `WoundSafetyResponsePlay` **23/0**; 40-unit `Infantry_20260903_114528`: WOUND_SAFETY 1/1 injuredUnits=1 safetyResponses=1 safetyMovesStarted=2 invalid=0 oscillation=0 eval=21 replan=18 setDestination=2; SUPPRESSION 1/1; UNDER_FIRE 1/1; WOUND_INTEGRATION 1/1; GROUP/FORMATION/CQB/WEAPON/RANK/ZONE 1/1; InvalidNoVisibleTarget=0; unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0; oscillationCount=0. `SuppressionContractTests` **37/0**. **FROZEN.**

### Канон Group Cohesion (#16.3)

Этап FROZEN 02.09.2026 (v1.89). Группа поддерживает **связность при движении** через intent, не Transform-follow.

```text
Group intent → Formation Distribution → Formation Bias
    → individual selection → DesiredPosition → existing #14
```

- **CohesionState:** Aligned / Strained / Broken. Сравнивает member world pose с `#16.1` PreferredWorldPosition.
- **GroupMovementIntent:** tempo / direction / objective. Не `member.speed = X`.
- **Не пишет Transform, не SetPosition, не MoveTo, не reservation.** Движение только через существующий DesiredPosition → #14.
- **Один отставший = Strained**, без teleport. **Один unavailable = Broken**, остальные members живы.
- **Event-driven** `GROUP_COHESION` / `GROUP_MOVEMENT_INTENT`.
- **Приёмка:** EditMode `GroupCohesionTests` **38/0**; Play `GroupCohesionPlay` **30/0** (1+4, Column move via #14, North→East, lagging=Strained без teleport, unavailable=Broken, остальные живы, FIRE=0, transformWrites=0, reservations=0, directGroupMoveCalls=0); 40-unit `Infantry_20260902_210346`: GROUP_COHESION emitted=4 groupMovementIntentEmitted=2 Expected/Actual=1/1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; formationTransformWrites=0; formationReservations=0; directGroupMoveCalls=0; directTransformWrites=0; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=1 (как #16.0/#16.1, не новый fail-gate). **FROZEN.**

### Контрольные milestones

| Веха | После | Наблюдаемый результат |
|------|-------|------------------------|
| M1 Autonomous Gunfighter | #7–#12 | видит, понимает угрозу, слышит, реагирует, выбирает, стреляет по RoE |
| M2 Tactical Individual | #13.2C–#13.2G + #14 | зоны, DesiredPosition, Movement, один production path; freeze 14B/14C |
| M3 Competent Soldier | #15 | Recruit ≠ Veteran ≠ Elite по поведению |
| M4 Tactical Group | #16 | группа движется, входит, распределяется, поддерживает |
| M5 Adaptive Combatant | #17–#22 | сопротивление → смена плана |
| M6 Tactical Force | #24–#26 | командир ведёт бой через группы |

### Соответствие этапа дизайн-документу

Перед открытием #N — сверка с разделом ниже. Перед FREEZE — «не нарушает замороженные принципы».

| Этап | Раздел | Критерий |
|------|--------|----------|
| #7 | ImmediateThreat и RoE | флаг живой; RoE различаются; ≠ Fire |
| #8 | События и звук | события в мире; event ≠ knowledge |
| #9 | События и звук | Sound/Report в snapshot; Defense/Attack + hostile → Search |
| #10 | Search 2.0 | без нового AI-состояния Investigate |
| #11 | Приоритет приказов | приказ ≠ каждый шаг |
| #12 | Цель и огонь | калибровка выбора; не крутить G6/perception |
| #13 | Dynamic Cover (legacy) | shared cache; local query; Cover ≠ Move; не будущая геометрия |
| #13.2B | Extended Cover Bake | CLOSED point-bake; детекторы library |
| #13.2C | Protection Geometry Bake | Surface/Opening/Jamb/Window/CornerPocket/Obstacle; **нет** WallEnd/FreeEnd/PeekPoint; Play читает bake |
| #13.2D | Zone Position Solver | место внутри зоны для этого юнита; пригодность конца Surface — runtime |
| #13.2E | Position State | Hidden / Peek / Exposed — фактический режим, не тип зоны |
| #13.2F | Zone integration | DesiredPosition → Destination #14; occupancy не reopen формул; reservation не фиксировать заранее |
| #13.2G | Legacy removal | один production path; CoverCandidate = LEGACY_TEST_ONLY |
| #14 | Tactical Movement | Destination ≠ Route; production Normal; dest позже от #13.2D |
| #14B | Readiness | независим; HostileVisible → Aim без обязательных ступеней; Aim ≠ Fire; **FROZEN 01.09.2026 на migrated zone path** |
| #14C | Threat Direction | knowledge ≠ Cover/Move/Aim; overlay ≠ CoverScore |
| #15 | Weapon / Rank | preference; один AI + competence; **#15A FROZEN**; **#15B FROZEN** |
| #16 | Group / CQB | **#16 FROZEN** (`.0–.5`); `#16.6` не существует |
| #17–#23 | Adaptive | `#17.0` FROZEN; `#17.1` FROZEN (UnderFire); `#17.2` FROZEN (Suppression); `#17.3` FROZEN (Wound Safety); Threat / ImmediateThreat / Suppression / Wound раздельно |
| #24–#26 | Commander | командир ≠ микро; planner ≠ combat |

---

## Замороженные принципы

Считать не обсуждаемым до явного revision этого документа:

```text
три контура Perception / Combat / Tactical AI
AI не стреляет напрямую
Engage ≠ Fire, Hold не выключает Track
Weapon Role = preference, not restriction
Dynamic cover, no pre-authored CoverPoints
геометрия укрытия = ProtectionZone; позиция солдата не печётся
пригодность торца Surface = runtime (#13.2D), не bake WallEnd / FreeEnd / PeekPoint
point-based #13 не улучшать; снять production в #13.2G
crouch cover + standing cover + partial/corner как возможности, не как CoverPoint
lean подключается, не переписывается
NavMesh + Tactical Movement (два разных вопроса)
формация может распасться в бою
один AI + rank competence (не 5 AI)
Readiness ≠ WeaponPose ≠ G6; Aim готовности ≠ Fire; HostileVisible может сразу в Aim
ThreatDirection ≠ точная позиция врага; knowledge ≠ Cover/Move/Aim
UnderFire ≠ Wound ≠ ImmediateThreat ≠ Suppression
Wound = life/capability signal; Wounded ≠ Fire / Retreat / Cover
гранаты после adaptive combat, как tactical action
planner только на #26
конверт зрения 150/300 и замороженная Q
```

## Что сознательно не решаем сейчас

Точные формулы появляются на своём этапе, не из раннего митинга:

```text
резервируется runtime-точка или участок зоны (#13.2F)
точная формула CoverScore на зональной модели
точная формула CoverDirectionScore относительно ThreatDirection
точная формула TacticalPathScore
пороги поз оружия (HipFire / PointAim / Aiming) как баланс
секунды Aim-transition / decay (#14B прототип, не freeze)
правила CQB entry, slice-the-pie, dead space
распределение углов в комнате
состав и переключение формаций в деталях
поведение Squad Leader в частностях
модель suppression (числа)
модель тяжести ранения
flanking utility formula
мораль
детальная система гранат
выбор HTN vs GOAP vs BT
вертикальный CQB / этажи
```

---

## Пробелы продукта (заполним позже)

Эти системы в коде есть кусками или задуманы дорожной картой, но **игрового описания ещё нет**. Не заполнять выдумкой.

| Тема | Что есть сейчас | Что заполнить |
|------|-----------------|---------------|
| Фантазия / жанр / кампания | нет | кто игрок, зачем бой, режимы |
| UI / MissionPrep | скрипты UI есть | экраны, поток миссии |
| Инвентарь и обвес как продукт | данные оружия и модулей живые | экономика, прогрессия, UX |
| Управление игроком | RTS-маршрут + арена-спавн + HUD приказов | канон камеры, TPS vs RTS, кто «главный» |
| Гранаты как тактика | `UnitGrenadeThrowController` на префабе | #23 |
| Ранения сверх Alive/Unconscious/Dead | health / consciousness / ragdoll | #17B |
| Аудио как продукт | шины знания + клипы + аудит громкости 01.09.2026; целевая модель — **§A.13 (design OPEN)** | реализация микса по §A.13, голос, радио |
| Техника как геймплей | навигация + CombatVehicleSystem + VisionSource пассажир/турель | посадка, бой из машины, AI водителя |
| Карты кроме арены 150×50 | полигон / G-regression | большие карты, этажи |
| Мультиплеер | нет | — |

---

# ЧАСТЬ A. ВОСПРИЯТИЕ

Зрение отвечает: **что этот солдат знает о мире прямо сейчас**. Не куда идти. Не стрелять ли. Знание **локально**.

В логе: `SCAN` (бюджет кадра), `VISION` (контакт). Пропуск LOD ≠ потеря цели.

## A.1 Кого сканируют

Сторона мира: Player / Enemy / Neutral. Реестр регистрирует всех. Кандидаты:

- игрок смотрит только врагов;
- враг смотрит только игроков;
- нейтралы регистрируются и **никогда не попадают в кандидаты** (нейтрала нельзя обнаружить этим сканом).

Мишени тира видит только игрок. Это фильтр существования, не «кто враг по мнению солдата».

## A.2 Откуда смотрит

Точка глаз: 1.6 м от корня, либо прицел оружия в high-ready. Источник сам не знает целей.

Источники зрения (Stage 13 **CLOSED PASS 35/0**): `InfantryEye` / `Passenger` / `Turret`. Пассажир из окна = пехота на земле (глаз 150, оптика до 300). Окно режет LOS, не метры. Турель без позы Aiming: `treatAsAlwaysAimed` когда gunner bound; `OpticVisionRange` если задан (>150), иначе 150. Live M2/MK19 без оптики = 150.

## A.3 Скан

Один проход: собрать оппонентов в грубом радиусе (текущий обзор + 4 м) → бюджет LOD → на полном проходе грубый FOV, кэш LOS, лучи по hit-зонам → если точка прицела в конусе и дальности, записать наблюдение. Список наблюдений заменить целиком. Пропущенный скан **не** пишет пустой список.

Наблюдение — только физика кадра. Нет прогресса, личности, команды, памяти.

Поля: цель, позиция корня, AimPoint и флаг, квадрат дистанции, угол, Exposure (доля видимых hit-зон). Веса зон: грудь важнее ног.

## A.4 Бюджет скана

| Уровень | Что делает | Пишет кадр зрения? |
|---------|------------|---------------------|
| Idle | спит | нет |
| Cheap | считает кандидатов | нет |
| RangeFov | грубый конус (половина FOV + 8°) | нет |
| Detail | лучи, кэш, полный кадр | **да, только он** |

На полный проход сразу: принудительный скан, уже выбранная цель, свежая потеря, очередь детализации. Иначе: ≥ 0.5 с без полного → грубый конус; ≥ 1.5 с без состава → Cheap; иначе Idle.

Полных проходов на весь кадр игры не больше **8**. LOD **не штрафует** качество обнаружения. Observed может держаться на последнем удачном луче.

Интервал скана на префабе: 0.25–0.45 с × коэффициент уровня (Idle ×3, Cheap ×1.75, RangeFov ×1, Detail ×0.75). Ранг задаёт свой диапазон `VisionScanInterval`.

## A.5 Контакт

Контакт — знание **одного** наблюдателя про **одну** цель. Каналы:

- зрение (наблюдение, прогресс, личность, память места);
- звук (уверенность и точка, горизонт **3 с**);
- доклад союзника (уверенность и точка, горизонт **8 с**, дальность **80 м**).

Звук и доклад **не** пишут визуальное наблюдение, **не** ставят Observed, **не** создают AimPoint. Личность из звука/доклада не коммитится. LastKnown звук/доклад могут сдвинуть, только если цель сейчас **не** Observed.

**Актуально 29.08.2026:** звук и доклад в продакшене публикуются. `CombatEventHub` (Gunshot / Hit / Impact / Death) и `WorldSoundHub` (Gunshot / Explosion / Footstep / Impact) — **разные шины**. Hitscan публикует Gunshot/Hit/Impact. #9 копирует Sound/Report в `AIPerceptionFrame`. Старая формула «в продакшене никто не шлёт» **снята**.

## A.6 Обнаружение

```text
Q = Distance × FOV × Exposure × Movement
```

Movement всегда ≥ 1. Стоячая цель = 1. Ходьба/бег цели помогают её заметить. Движение наблюдателя в Q не входит.

| Параметр | Значение |
|----------|----------|
| Дальность глаза | **150 м** |
| Конус глаза | **120°** (половина 60°) |
| Оптика в Aiming | своё поле **150…300 м**, конус **8°** |
| Кривая FOV для Q | половина 60°, край 0.15 |
| Дистанция для Q | t = d/resolvedRange; хвост t=0.82/0.90/0.96/1.00 → **0.50 / 0.38 / 0.32 / 0.30** |
| Порог заметить | **0.25** |
| Порог потерять | **0.20** |
| Время Detected при Q=1 | **0.35 с** |
| Exponent накопления | **3.8** |
| Сброс прогресса | **2.5 с** |
| Бонус движения цели | idle 1.00 / walk 1.15 / run 1.35 / потолок 1.50 (пороги 0.6 и 3.2 м/с) |

Гистерезис: Q > 0.25 растёт; 0.20 < Q ≤ 0.25 держится; Q ≤ 0.20 падает. Состояния: Undetected / Detecting / Detected.

Пока цель в кадре: ObservationState = Observed, LastSeen = сейчас, LastKnown = корень, LastSeenConfidence = 1. Пропал из **реального** кадра: Q обнуляется, Observed → RecentlyLost. LastSeen/LastKnown **замораживаются**. Нет экстраполяции по скорости.

Attention / Facing (Stage 15 **PASS 44/0**): множитель скорости Detection, **не** фактор Q и не второй FOV. Cap 2.5 @0°; ≥45° = 1.0.

## A.7 Закон конверта (закрыто этапами 1–9)

```text
без кратности / HipFire / коллиматор / 1×     →  150 м, конус 120°
кратный прицел в Aiming                       →  своё поле 150…300 м, конус 8°
дальше текущего обзора                        →  нет Observation, нет AimPoint, нет Fire
длина hitscan                                 →  min(запас луча на префабе, текущий обзор)
retain reload/misfire                         →  текущий ResolvedMaxRange источника
```

Запас луча на префабе часто **650 м** — потолок железа, не игровой мир. Оптика читается **абсолютными метрами**, не «×1.2 к 150». У боевых прицелов Range× урона = **1.0**. Глушитель **1.1** — физический модуль. Бонус кратности только в **Aiming**. Переменный прицел в runtime держит **высокий** режим (переключателя игроку нет, A8 закрыто решением).

Урон — отдельная шкала внутри того же конверта:

```text
E = min(дальность ствола × физические модули, дальность патрона)
d ≤ E        →  урон × 1
E < d < 2E   →  линейно к нулю
d ≥ 2E       →  урон × 0
```

Выстрел не запрещён EffectiveRange. Если E = 225, ноль урона на 450, но луч туда не долетит: обзор режет раньше.

## A.8 Живые прицелы

Кратность — **класс**, не `150 × zoom`. Шкала: 150 → 175 → 200 → 210 → 220 → 250 → 260 → 280 → 300. Снайперский класс с **6×**. Штурмовой 1–6× высокий = **250**. Только Scope9 = 300. Приёмка этапа 8 **PASS 29/0**.

| Класс | Обзор | Примеры |
|------:|------:|---------|
| 1× коллиматор / голограф | 150 | Reddot1/2/3, RDC, AK_Reddot4_Rail |
| 2× | 175 | Aimpoint |
| гибрид низкий | 150 | G33, ACOG_RMR, ELCAN, Vortex |
| 3× | 200 | Scope1_3x; G33 высокий |
| 3.5× | 210 | Mosin_Scope8; ACOG_RMR высокий |
| 4× | 220 | ACOG, SUSAT, AK_Scope11; ELCAN высокий |
| штурмовой 6× | 250 | Vortex высокий |
| снайпер 6× / 8× / 10× | 260 / 280 / 300 | Scope4 / Scope5 / Scope9 |

AimTime× прицелов — старые плоские множители 0.95…1.56, **не** пересчитаны из обзора. ЛЦУ — не прицел (красная точка 50 м, бонус PointAim).

## A.9 Живые стволы и патроны (E)

Приёмка этапа 9 **PASS 53/0**. Колонка «было» — историческая шкала 275–1200, не закон.

| Ствол | Роль | E | Край пояса |
|-------|------|--:|-----------:|
| BenelliM4 | дробовик | 40 | 40 |
| AK74U | CQB | 100 | 150 |
| MK18 | CQB | 105 | 150 |
| AK74UMOD1 | CQB | 110 | 150 |
| AK47S | CQB | 115 | 150 |
| M4_ModA_1 / AK47 | штурм | 140 | 200 |
| AK47_1 / AK74 | штурм | 145 | 200 |
| M4_ModA_2 / AK47MOD1 | штурм | 150 | 200 |
| AK74MOD1 | штурм | 155 | 200 |
| M16A_ModA_1 | штурм | 160 | 200 |
| RPK47 / M249 | LMG | 150 | 200 |
| RPK47MOD1 / RPK74 | LMG | 155 | 200 |
| RPK74MOD1 | LMG | 160 | 200 |
| PKM | LMG | 160 | 200 |
| M16A4_ModA_2 / SVD | marksman | 175 | 225 |
| MK12 / Mosin | marksman | 200 | 250 |
| Sniper762x51 | снайпер | 225 | 300 |
| M2Browning_127 | HMG | 225 | 300 |
| MK19 | AGL | 300 | потолок замысла, не live-falloff |

Патрон — второй потолок `min(ствол, патрон)`: 12 Gauge 40; 5.45/7.62×39 **250**; 5.56 / 7.62×51 / 7.62×54R / 12.7 / 40×53 **300**.

РПГ — не hitscan. Permit: Observed AimPoint внутри `ResolvedMaxRange`. Ракета **115–130 м/с × 12 с** может лететь дальше обзора. MK19: **240 м/с × 25 с**. Stage 12 **PASS 30/0**. Подствольный гранатомёт: слот в данных есть, боевого контента со своей дальностью нет; когда появится — тот же закон 150 / до 300.

## A.10 Память места

```text
0–5 с     RecentlyLost
5–30 с    Lost             уверенность падает
≥ 30 с    Lost, conf = 0   забыл место; контакт не удаляется
```

```text
conf(t) = (1 − t / 30)^1.5     при старте 1
```

Полезность для AI: LastSeenConfidence **> 0.25**. Stale: 0 < conf ≤ 0.25. Forgotten: conf = 0. Повторный взгляд: conf = 1, тот же контакт, личность сохраняется. LastKnown = LastSeen, пока Observed. Нет экстраполяции скорости. Память не удлижается из-за перезарядки.

Retain при reload/misfire = `ResolvedMaxRange` (A7 **PASS 31/0**). Поле 18 м снято.

## A.11 Кто это, отношение, угроза

Личность: `Unknown / Friendly / Neutral / Hostile`. Relationship из **закоммиченной** личности. Угроза только при Hostile.

Улика: `VisualIdentityEvidence` на цели (look Player / Enemy / Civilian). Спавн пишет look отдельно от `UnitTeam`. Наблюдатель маппит look **относительно своей стороны**. `UnitTeam` в знание не копируется.

| Кто смотрит \ look | Player | Enemy | Civilian |
|--------------------|--------|-------|----------|
| Player | Friendly | Hostile | Neutral |
| Enemy | Hostile | Friendly | Neutral |
| Neutral | Neutral | Neutral | Neutral |

Калибровка при Q=1: IdentifyTime **4.0 с**, commit **0.50** (≈ 2 с взгляда). Threat High ≤ **25 м**, Medium ≤ **80 м**, Low дальше 80 м. Дистанция угрозы — из последнего **визуального** наблюдения. Потеря LOS личность не сбрасывает. Detected + Unknown — норма. Этап 1 **FROZEN**, Play mapping **PASS 49/0**.

## A.12 Звук и доклад (C1 / C2 / #8 / #9)

Дальности звука (BAKED, не VisionRange):

| Тип | Range | Strength |
|-----|------:|---------:|
| Gunshot | 300 | 1 |
| Explosion | 500 | 1 |
| Footstep | 25 | 0.35 |
| Impact | 40 | 0.5 |

`confidence = Clamp01(strength * (1 - d/range))`. Occlusion raycast нет. Свой юнит своё событие не слышит.

```text
VISUAL  → Observed / AimPoint
SOUND   → SoundContact / SoundPosition
SHARED  → SharedEvidence / SharedPosition / SharedIdentity
```

Доклад **не** копирует Contact A → Contact B. Stage 16 **PASS 47/0**. Stage 17 **PASS 72/0**.

Канон AI (#9):

```text
Defense + heard hostile  → Search
Attack  + heard hostile  → Search
Idle    + heard hostile  → ничего
```

`event ≠ automatic knowledge`. ImmediateThreat читает боевые события, не звуковую шину как Fire.

## A.13 Аудио: целевая модель громкости и слышимости (design, не текущие значения)

Источник данных для этого блока — аудит громкости от 01.09.2026 (`AudioAudit/Аудит_громкости_аудио_и_предложения.md`): замерены 885 файлов (Peak/RMS/LUFS, EffectiveLUFS по категориям, текущие настройки volume). **Текущие volume/LUFS не являются целевыми** и не принимаются как баланс. Этот блок задаёт продуктовую модель, а не фиксирует конкретный gain каждого wav.

**Статус: PRODUCT AUDIO DESIGN — OPEN, не FROZEN. Код и ассеты не менялись.**

### A.13.1 Базовый принцип

Звук должен сообщать игроку **событие, масштаб и близость**, а не просто быть громче/тише по категории. Для нашей компактной арены 50×150 м используем слегка сжатую относительно реального мира акустическую шкалу: выстрел слышен заметно дальше типичной дистанции боя, но не должен иметь искусственный «полигонный» радиус 600+ м. Обзор остаётся отдельным конвертом: глаз 150 м, оптика до 300 м; WorkingRange — дисциплина огня, а не потолок слышимости.

Три независимых понятия:

```text
Источник звука → насколько громок вблизи
MaxAudibleDistance → до какой дистанции событие имеет смысл игроку
Rolloff → насколько быстро оно уходит по мере удаления
```

Нельзя компенсировать слишком большую MaxDistance только громкостью и наоборот.

### A.13.2 Иерархия громкости

Якорь — обычный выстрел из карабина/винтовки. От него строится остальная сцена:

| Категория | Целевой уровень относительно обычного выстрела | Смысл на слух |
|---|---:|---|
| Взрыв гранаты / РПГ | **+6…+9 дБ** | мощнее одиночного выстрела, краткий импульс |
| Выстрел | **0 дБ (якорь)** | главный боевой foreground |
| Громкий impact (металл/бетон) | **−3…−7 дБ** | читаемый, но не перекрывает стрелка |
| Тихий impact (дерево/земля) | **−6…−10 дБ** | локальная деталь |
| Перезарядка | **−8…−12 дБ** | слышна рядом, но не как бой |
| Fire-mode / bolt / malfunction | **−10…−14 дБ** | близкая механика, не перекрывает выстрел |
| Шаги | **−12…−16 дБ** | заметны на близкой дистанции |
| Gear / снаряжение | **−15…−20 дБ** | фон движения |
| Гильзы | **−20…−25 дБ** | локальный фоли |
| UI | **−18…−25 дБ** относительно выстрела, но non-spatial | интерфейс не должен конкурировать с боем |

Важно: одинаковый тип звука допускает разные клипы и тембры, но **категория не должна сама по себе иметь разброс 10+ дБ**, иначе игрок будет слышать «громкость записи», а не материал/оружие.

### A.13.3 Выстрелы: слышимость с учётом дальностей игры

В игре глаз = 150 м, оптика = 150…300 м, WorkingRange: Shotgun 50, Rifle 200, LMG 220, Sniper 250–300, HMG/AGL 300. Эти числа используются как контекст, но звук специально распространяется чуть иначе — чуть компактнее реального мира, но шире визуального контакта.

Целевая **игровая** слышимость выстрела:

| Класс | MaxAudibleDistance | Что должно ощущаться |
|---|---:|---|
| Pistol / SMG | **120–160 м** | бой рядом, но звук может прийти раньше визуального контакта |
| Shotgun | **120–160 м** | короткая близкая угроза; не дальнобойный маяк |
| Rifle / Carbine | **180–220 м** | основной боевой звук; слышен на всей арене |
| LMG | **200–240 м** | чуть дальше/стабильнее rifle из-за роли в открытом пространстве |
| Sniper / DMR | **230–280 м** | слышен издалека, но не бесконечно |
| HMG | **250–300 м** | очень заметный открытый огонь |
| AGL / RPG / тяжёлый гранатомёт | **250–300 м** для выстрела, **280–350 м** для взрыва | отдельный тяжёлый класс события |

Это **не физическая таблица реального оружия**. Это сжатый игровой конверт под карту 150×50 м: один выстрел должен быть слышен на значительной части полигона, но за пределами разумной тактической зоны быстро становиться фоном. Текущие 625–650 м для части gunshot profiles считаем слишком большими для игрового микса.

### A.13.4 Громкость выстрелов между оружиями

Не делаем SVD на 10 дБ громче AK только потому, что wav записан иначе (в аудите текущий разброс между стволами 10.8 дБ: SVD −20.4 против AK74U −31.2 EffectiveLUFS). Разница должна быть **небольшой и художественно управляемой**:

```text
обычный rifle/carbine = 0 dB
LMG                  = 0…+2 dB
Sniper/DMR           = +1…+3 dB
HMG                  = +2…+4 dB
Shotgun              = +1…+3 dB
SMG/Pistol           = −1…−3 dB
```

Смысл: игрок узнаёт класс оружия главным образом по тембру, attack/decay и хвосту, а не по огромной разнице loudness.

### A.13.5 Suppressed

Подавленный выстрел не должен становиться «почти бесшумным кликом». Он остаётся боевым событием, просто существенно ближе по loudness и заметно короче по акустическому радиусу.

```text
обычный выстрел      = 0 dB
suppressed           = −10…−16 dB
suppressed max range = примерно 70–130 м
```

Для крупного/мощного оружия верхнюю границу можно немного поднять, но **никогда не оставлять suppressed-профиль равным обычному** только из-за отсутствия отдельного multiplier. (В аудите: SVD/Sniper suppressed-профили сейчас ×1.0 — подавленный выстрел равен обычному; глушители AK/M4 ×0.35 дают −39.8…−42.5, почти неслышно. Оба полюса неверны, цель — середина.)

### A.13.6 Остальные боевые звуки — целевая слышимость

| Звук | MaxAudibleDistance | Роль |
|---|---:|---|
| Bullet impact | **25–45 м** | локальная информация о месте попадания |
| Reload | **15–25 м** | близкая механика |
| Footstep | **12–22 м** | противник может услышать рядом, не через весь полигон |
| Gear rattle | **8–15 м** | ещё ближе шагов |
| Infantry casing | **6–10 м** | локальный фоли |
| Turret casing | **10–20 м** | крупнее/ярче, но всё ещё локально |
| Fire-mode click / bolt / malfunction | **8–15 м** | оружейная механика рядом |
| Grenade pin / lever | **6–12 м** | очень близкая информация |
| Smoke loop | **8–15 м** | атмосферный локальный звук |
| 40 mm projectile flight | **25–40 м от пролёта/слушателя** | короткий fly-by cue |
| Gunshot tail / report tail | **30–80 м** в зависимости от оружия | помогает отличить открытый выстрел и не должен жить бесконечно |
| Vehicle engine idle | **150–220 м** | техника — крупный постоянный источник |
| Vehicle engine start | **180–250 м** | краткий мощный event |

### A.13.7 Rolloff

Для боевого мира не используем одну и ту же кривую для всех категорий (сейчас — одна общая custom-кривая `lerp(0.08→1, (1−d/max)^1.35)` плюс отдельная для прямых AudioSource). Минимально нужны три семейства:

```text
Gunshot / Explosion
→ слышимость долго сохраняется
→ плавное затухание

Footstep / Reload / Gear / Casing
→ быстрое затухание
→ короткий локальный пузырь

Vehicle Engine
→ среднее, но стабильное затухание
→ отдельная continuous-source логика
```

Так игрок не получает странную ситуацию, когда шаг на 100 м «теоретически» ещё имеет тот же характер, а потом внезапно обрывается.

### A.13.8 Почему это соответствует масштабу игры

Арена 50×150 м, боевая линия примерно Z≈5–145 м. Поэтому:

- выстрел Rifle/LMG должен быть слышен практически через всю карту; это создаёт правдоподобный фон боя и даёт AI/игроку звуковую информацию о направлении события;
- Shotgun не должен иметь 300 м звукового пузыря только потому, что его `WorkingRange=50`;
- Sniper/HMG могут иметь самый дальний акустический след;
- шаги, reload и handling должны быть локальными и не конкурировать с огнём;
- взрыв должен пересекать значительную часть арены и ощущаться крупнее выстрела.

Это намеренно **сжатый игровой масштаб**, а не попытка симулировать реальные децибелы и атмосферное распространение в метрах.

### A.13.9 Что обязательно исправить кроме громкости (из аудита)

Эти дефекты не решаются ползунком громкости:

- `Bullet Whiz` не подключён вообще (все 15 клипов `Audio/Combat/Bullet/Whiz/` с RefCount = 0; `m_WhizClips` в `CameraBulletWhizListener` пуст).
- `Gun Tail` не подключён (`m_TailClips` пуст у всех оружий).
- idle engine почти теряется относительно startup (−42.6 против −19.2 LUFS, разница 23 дБ).
- пехотные гильзы слишком тихие относительно башенных (−42.1 против −32.8).
- GearRattle практически отсутствует (−37.2).
- часть turret audio не подключена (30 файлов).
- 40 мм fly-by почти не слышно (−46.7).

### A.13.10 Acceptance для будущей аудиоправки

При реализации проверять:

1. median effective loudness по категориям соответствует иерархии выше;
2. разница между оружиями не определяется громкостью исходного wav;
3. Gunshot maxDistance находится внутри класса, а не 625–650 м по умолчанию;
4. suppressed заметно тише и ближе обычного;
5. explosions > gunshot > impacts > footsteps > handling > casing;
6. UI не конкурирует с боевым foreground;
7. свист пули и gunshot tails действительно подключены;
8. engine start/idle имеют согласованный уровень;
9. `c_MinAudibleVolume` и maxDistance не создают резких «рубильников» на краю слышимости;
10. после изменения повторно запускается `Polygone → Audio → Audit → Collect Audio Loudness Report` и сравниваются median EffectiveLUFS + distance gates.

### A.13.11 Поэтапная реализация (roadmap AUDIO-01…AUDIO-08)

Не лезть сразу в тонкую настройку каждого wav. Данных аудита достаточно, чтобы идти поэтапно и получить управляемый результат. **Не делать всё одним PR.**

#### Этап 1 — привести в порядок иерархию (AUDIO-01)

Сначала исправляем самые очевидные перекосы — нормализуем **основные категории**, эффекты пока не трогаем:

```text
Выстрел        ← главный якорь
Взрыв          ← выше выстрела
Impact         ← ниже выстрела
Reload         ← ниже
Steps          ← заметно ниже
Clicks         ← ниже
Gear           ← фон
Shell          ← фон
UI             ← отдельно
```

В текущем аудите именно эти нарушения: шаги местами громче выстрелов (−27.9 vs −28.8 EffectiveLUFS, max шага −19.5 громче любого выстрела), металл-impact перекрикивает стрельбу (−17.9), malfunction громче выстрела (−22.5 при vol=1).

#### Этап 2 — выровнять сами стволы (AUDIO-02)

Сейчас разброс между оружием ~**10.8 дБ** (AK74U −31.2 … SVD −20.4). Целевая разница по оружию **≈ 3–5 дБ максимум**. Различие должно ощущаться главным образом через тембр, длину хвоста, резкость атаки, низкие частоты, характер механики: SVD должен **звучать как SVD**, а не просто быть вдвое громче AK.

#### Этап 3 — правильные радиусы (AUDIO-03)

Система сейчас считает звук слишком широко: gunshot-профили до **625–650 м** при игровом конверте 150 м глазом / до 300 м оптикой и WorkingRange 50–300 м. Целевые дальности:

| Звук | Целевая дальность |
|------|------------------:|
| Pistol / SMG | 120–160 м |
| Shotgun | 120–160 м |
| Rifle | 180–220 м |
| LMG | 200–240 м |
| Sniper / DMR | 230–280 м |
| HMG | 250–300 м |
| AGL / RPG | 250–300 м |
| Explosion | 280–350 м |

Звук немного выходит за визуальный бой, но не превращает всю карту в общий звуковой эфир.

#### Этап 4 — локальные звуки действительно локальные (AUDIO-06)

```text
Footsteps     12–22 м
Gear           8–15 м
Reload        15–25 м
Clicks         8–15 м
Shells         6–10 м
Grenade pin    6–12 м
```

Ты слышишь, что **рядом кто-то есть**, но не слышишь перезарядку бойца за полкарты. Текущие `Footstep 18 м`, `Reload 45 м`, `NonFire 40 м` — **не целевые значения**.

#### Этап 5 — добавить отсутствующие звуки (AUDIO-05)

Не вопрос баланса громкости:

```text
Bullet Whiz   → подключить   (клипы готовы, m_WhizClips пуст)
Gun Tail      → подключить   (m_TailClips не заполнены ни у одного оружия)
```

Эти два эффекта сильнее всего изменят субъективное ощущение стрельбы.

#### Этап 6 — suppressed (AUDIO-04)

```text
обычный выстрел → suppressed ≈ −10…−16 дБ
```

Но **не** «почти исчез». Обязательно привести SVD/Sniper к той же логике — сейчас suppressed SVD звучит почти как обычный выстрел (профиль ×1.0, −20.4).

#### Этап 7 — техника (AUDIO-07)

Отдельная калибровка: Engine Start / Engine Idle / Vehicle Pass / Vehicle Fire. Сейчас startup и idle расходятся на **23 дБ** (−19.2 vs −42.6) — не воспринимается как один источник. Модель:

```text
старт   → громкий transient
idle    → стабильный средний уровень
дальше  → быстрое пространственное затухание
```

#### Разбивка работ и ворота

```text
AUDIO-01  Loudness hierarchy
AUDIO-02  Gun normalization
AUDIO-03  Distance/hearing ranges
AUDIO-04  Suppressed
AUDIO-05  Missing Whiz/Tail
AUDIO-06  Small foley
AUDIO-07  Vehicle audio
AUDIO-08  Final Play / A-B
```

Ворота каждого этапа — канонический цикл + аудио-специфика:

```text
Audit
→ EditMode
→ Play fixture
→ 40-unit
→ слуховая проверка
→ Freeze
```

Это то же `DESIGN → CONTRACT → IMPLEMENT → EditMode → Play fixture → 40-unit → FREEZE` с добавленной обязательной слуховой проверкой (аудио нельзя принять только по логам).

**С чего начать прямо сейчас: AUDIO-01 (Loudness Hierarchy + Gun Normalization).** Пока не выровнены сами выстрелы и базовые категории, точная настройка дальностей бессмысленна — будем компенсировать неправильную громкость неправильным `maxDistance`. После AUDIO-01 уверенно подбирается акустическая дальность каждого класса оружия относительно его WorkingRange, не трогая сами игровые дальности стрельбы.

## A.14 Кадр для тактического AI

Снимок **не** содержит Q, DetectionProgress, UnitTeam, Combat.SelectedTarget.

| Флаг | Правило |
|------|---------|
| VisibleNow | Detected **и** Observed |
| HasUsefulMemory | LastSeenConfidence > 0.25 |
| MemoryStale | 0 < conf ≤ 0.25 |
| Hostile / Friendly / Neutral | по Relationship |
| IdentityUnknown | Identity == Unknown |

VisibleNow у AI строже, чем у боя: бой может выбрать цель ещё в Detecting при Observed + луче. AI считает видимым только Detected+Observed.

Stage 18 Final Perception **PASS 49/0**.

## A.15 Замороженные числа зрения

```text
конус глаза 120°, кривая FOV 60° / 0.15; оптика Aiming 8°
acquire 0.25 за 0.35 с, lose 0.20 за 2.5 с, exponent 3.8
хвост DistanceCurve 0.82/0.90/0.96/1.00 → 0.50/0.38/0.32/0.30
память 5 с / 30 с / форма 1.5 / stale 0.25
личность 4.0 с / commit 0.50
угроза 25 м / 80 м
глаз 150 м (до 300 с кратным прицелом)
EffectiveRange ≠ разрешение выстрелить
HipFire игнорирует оптику в обзоре, конусе и AimTime
Range× оптики = 1.0
```

Если «AI плохо ищет или плохо стреляет» — это не повод менять эти числа.

---

# ЧАСТЬ B. БОЕВОЙ КОНТУР

То, чем юнит на префабе **уже стреляет**. Тактический AI здесь не участвует, пока контроллер не включён.

Лог: `SELECT` → `G6` → `DISC` → `GATE` → `SHOT` / `PROJECTILE`.

Порядок кадра (execution order):

```text
−200  списки восприятия
   0  скан зрения
  10  тик знания
  20  выбор цели
  30  Track / Aim / Fire / Ignore
  50  поза / визуальная отдача
  54  огневая дисциплина
  55  патрон / RPM
  56  ворота выстрела
  57  hitscan + прогресс прицела
  58  игровой RecoilOffset
  65  IK / ствол к точке прицела
```

## B.1 Выбор цели

Кандидаты — контакты знания. Отсекают: нет цели / нет знания / мёртв / без сознания / Friendly / Neutral личность. Unknown **можно** выбирать. Stale по умолчанию можно.

Очки (G5, **не переписывать**): +10 Observed; уверенность ×2; (Threat/High)×1; +0.5 Hostile; +1/(1+дистанция до LastKnown); −3 если stale. LastKnown — только подсказка дистанции.

AimPoint только если Observed и в последнем наблюдении есть видимый AimPoint. Иначе цель может быть **выбрана без прицела**.

| Понятие | Условие |
|---------|---------|
| Selected | победил в очках |
| Engageable | Selected + LOS-прицел + жив |
| Fire | отдельное решение G6 |

Retain reload/misfire = текущий `ResolvedMaxRange`. Нет AimPoint → нет Fire. Дружеский/нейтральный корпус на линии ствол→прицел (сфера 0.35 м) глушит цель ≈ 0.15 с.

Упреждение: сглаживание AimPoint, проекция не дальше 0.5 с. Это не LastKnown.

## B.2 Калибровка выбора (#12 CLOSED / FROZEN)

Selection ≠ Fire. Hysteresis: `NewScore > CurrentScore + SwitchThreshold`, **SwitchThreshold = 0.45**.

Weapon suitability — нюдж, не роли: Shotgun/Pistol/SMG ближняя ↑; Sniper дальняя ↑; Rifle/LMG мягкий пик ~0.45×E. `WeaponSuitabilityWeight = 0.35`. Mission `TargetEntity` бонус **0.6**. `AI.EngageTarget` и `Combat.SelectedTarget` не сливаются. Play **26/0**.

## B.3 G6 — Track / Aim / Fire / Ignore

```text
нет выбранного / нет знания / Friendly / Neutral / мир запретил  → Ignore
нет LOS-прицела                                                 → Track
оружие/поза/прицел не готовы                                    → Aim
иначе                                                           → Fire
```

Угроза **не** открывает Fire. Unknown **может** получить Fire. Память без луча → Track. Observe / Suppress / Report в enum есть, политики нет.

Aim или Fire = держим огневой контакт. Выстрел только при **Fire**.

## B.4 Кто жмёт спуск

`UnitWeaponFireDisciplineController` (order 54). План серии: патроны, пауза, режим, порог Aim — по `distance / workingRange` класса, hysteresis **0.08**. Пояса Close / Near / Mid / Far / VeryFar. Старые метры 25/70/140/220 сняты как шкала мира.

Полы AimProgress (GATE / A3): HipFire **0.35**, PointAim **0.68** (в части pose-кода встречается 0.65 — не ретюнить как «баг 0.03»), Aiming **1.0**. PreAim не стреляет. Stage 11 **PASS 21/0**.

Другие источники спуска: RTS игрока, тесты. AI спуск **не** вызывает.

## B.5 Ворота одного выстрела

Намерение Fire. Сознание. Оружие (патрон, не осечка, RPM, не reload). Поза: только HipFire / HipFireWalk / HipFireCrouchWalk / PointAim / Aiming. Во время бленда **обе** позы стрелковые. Не спринт. Ствол в AimPoint с допуском позы (Aiming стоя ≈ 3°). Линия огня не в союзника/нейтрала.

После успеха: hitscan, затем kick RecoilOffset. Kick **этого** выстрела на **этот** луч не действует.

## B.6 Куда летит пуля

В AimPoint + упреждение + конус θ вокруг направления **после** текущего RecoilOffset. Запасного прицела в LastKnown / коллайдер **нет**. Длина hitscan = текущий обзор. E режет **урон**, не разрешение.

## B.7 Стрельба и отдача (A10 CLOSED)

Три канала:

| Канал | Что |
|-------|-----|
| `θ` | полуугол intrinsic-конуса, градусы |
| `Offset` | yaw/pitch °, сдвиг цели **до** конуса, cap **12°** |
| Visual punch | картинка; в hitscan при выбранной цели **не** пишется |

```text
aim = ApplyOffsetToDirection(toTarget, Offset)
затем конус θ вокруг aim
kick после успешного луча
каждый кадр Offset → 0 со скоростью recovery
```

θ **не** зависит от накопленной отдачи. Старый `RecoilPerShot` на ассетах лежит, в пулю не входит.

```text
raw = BaseShotDispersion × ammo.Spread × DistanceDispersion × модули
    × стойка × навык × черты × IncompleteAim × поза × BaseSpreadToDegrees(0.35)
θ = clamp(raw, 0.04°, 12°)
```

Поза θ×: Aiming **1**, PointAim **1.5**, PreAim **1.75**, HipFire **2.5**.

Kick: fireMode × ammo × attachments × RecoilControl × stance × pose. Паттерн: два синуса 0.73 / 1.31. На паузе recovery ×1; курок зажат ×0.7. `StopFiring` снимает только visual punch.

Tuning вне A10 (не открывать как баг AI): Benelli θ, M2 recoil stack, Review AK-74/PKM/MK12/SVD.

Код: `WeaponRecoilMath`, `UnitWeaponRecoilController`.

## B.8 Поза, hold, lean, голова

Позы оружия: NotReady / LowReady / HighReady / HipFire / PointAim / Aiming (и walk-варианты). Это **не** ReadinessState.

**заполним позже:** полная матрица hold/IK/AimPitch как продуктовый UX. Заморожено по коду: нет weapon-local aim correction; визуальная отдача через `WeaponVisualRecoilApplicator` на `Hand_R` (order 200); AimPitch ≠ residual cancel.

**Lean / peek.** Юнит не шагает корнем. Peek = roll `Spine_01` / `Spine_02`. Уровни Quick / Smooth / Deep. StandingIdle порядка **42°**, CrouchIdle **38°**, правая сторона ×**1.18**. Блоки: ragdoll / vehicle / prone / sprint. Тактика подключает существующий `UnitSpineLean` (`SetLeanLevel`) — #13.7 peek из Occupied, #14.8 moving lean. Не второй LeanController. Lean ≠ Fire.

**заполним позже:** перепись HeadLookAround (есть диагностика, не канон поведения).

## B.9 Что боевой контур не знает

Не читает Q, DetectionProgress, LOD. Угроза в контексте решения есть и **игнорируется**. LastKnown не цель. Приказы AI не читает.

---

# ЧАСТЬ C. ТАКТИЧЕСКИЙ AI

Слой **задачи**, не выстрела. Лог: `INPUT` → `GAMECMD` → `CMD` → `AI` → `MOVE`. AI не пишет `SHOT`.

## C.1 Шесть состояний

| Состояние | Смысл |
|-----------|--------|
| Idle | нет задачи, сам тактику не начинает |
| Defense | держать место / сектор |
| Attack | добиться результата в точке / зоне / по объекту |
| Search | искать по области улики |
| Retreat | уйти на другую позицию управляемо |
| Flee | бросить задачу, уйти от угрозы |

Не состояния: Observe, Track, Investigate, Engage, Chase, Suppress, Patrol.

Переходы приказом:

```text
Idle     → Defense, Attack, Search, Flee
Defense  → Attack, Retreat, Idle, Search, Flee
Attack   → Defense, Retreat, Idle, Search, Flee
Search   → Attack, Defense, Idle, Retreat, Flee
Retreat  → Defense, Idle, Flee
Flee     → Idle
```

Запрещено: Idle→Retreat; Retreat→Attack/Search; Flee куда угодно кроме Idle. Писатель состояния — только `UnitAIController`.

## C.2 Hold / Engage

```text
Defense или Attack + Hostile + VisibleNow  → Engage
Defense или Attack + иначе                 → Hold
Idle / Search / Retreat / Flee             → None → CombatIntent Hold
```

Engage-цель = max Threat среди Hostile+VisibleNow. Engage **не** вызывает TargetSelector, навигацию, подъём оружия, выстрел. Idle + видимый враг → остаётся Idle. Unknown не Hostile → Hold.

`CombatIntent` Hold: Aim/Fire → Ignore; Track жив.

## C.3 Search 2.0 (#10 FROZEN)

Старт только из Defense/Attack, нет Hostile VisibleNow, есть улика: полезная visual memory **или** hostile combat sound **или** hostile report. Источники не сливаются. Приоритет: Visual LastKnown > SoundPosition > Report. Idle сам не начинает. Stale visual не стартует Search.

```text
SearchArea snapshot (радиус 15 м = граница области, не arrival)
        ↓
кандидаты generate → filter → score → cache (cap 6, не каждый тик)
        ↓
Walk candidate (arrival 1.5 м) → STOP / LOOK / EVALUATE ~1 с
        ↓
Found: Hostile+VisibleNow → ReturnState + Engage
Exhausted / Expired → ReturnState
ImmediateThreat не завершает Search (amendment 28.08.2026)
        → RoE + EmergencyCover, state остаётся Search
New order отменяет Search
```

Search **не** пишет Memory / LastKnown. Destination — снимок на входе. Новый звук во время Search area не двигает. Play **22/0**.

Attack→Search: visual dwell **1.5 с** (`LastHostileVisibleAt`) **или** Search 2.0 gunshot/report сразу. Search→Attack Found: только `HostileVisible`.

## C.4 Attack / Defense / Retreat / Flee

Один обработчик `UnitAIPointNavigationHandler` на Attack **и** Defense.

```text
приказ Attack(P)     → Attack   Destination=P        Walk к P или к cover slot
приказ Defense(P)    → Defense  Anchor=P, радиус 10 м Walk к якорю или к слоту
ImmediateThreat      → RoE + EmergencyCover; state не меняется
потерял контакт      → Search 2.0, ResumeState = Attack или Defense
```

Приход Attack/Defense: диск **0.60 м**. Search / Retreat / Flee dest-only: **1.50 м**. **Tolerance 0.60 не поднимать.**

**Актуально:** Defense **ходит** к якорю. Старые формулировки «Defense якорь не ходит» / контракт 6.4 «Defense no Walk» **устарели относительно кода**.

На арене обе стороны получают только **Attack** в центр `(0, 0, 75)`. `SetDefense` спавнер не выдаёт. Захват (`Capture`) нет — это **#24**.

Cover mission: Attack чуть ближе к **врагу**, Defense чуть дальше; якорь и радиус 10 м в `CoverSituation` не передаются. Сектор Defense из 13.5 **не реализован**. WeaponScore / Rank в cover — нюдж; спавнер `BindCoverProfile` не вызывает.

Retreat / Flee: Walk к snapshot точки. Attack/Defense/Retreat после прихода Stop и остаются в состоянии. Flee после прихода Stop → Idle. Play этапа 4 **36/0**.

## C.5 RoE и ImmediateThreat (#7 CLOSED)

По умолчанию на новом контроллере: **SelfDefense**. Смена — любой уровень в любой, не лестница.

| Level | Смысл |
|-------|--------|
| SelfDefense | сила только против Hostile при **ImmediateThreat=true** |
| RestrictedDefense | сила против Hostile (зона позже; матрица как MissionCombat) |
| MissionCombat | сила против Hostile |
| FullEngagement | сила против Hostile |
| NoFriendlyFire | сила против всех, кто не Friendly |

| Policy | Friendly | Neutral | Unknown | Hostile без threat | Hostile + ImmediateThreat |
|--------|----------|---------|---------|--------------------|---------------------------|
| SelfDefense | NO | NO | NO | NO | YES |
| RestrictedDefense | NO | NO | NO | YES | YES |
| MissionCombat | NO | NO | NO | YES | YES |
| FullEngagement | NO | NO | NO | YES | YES |
| NoFriendlyFire | NO | YES | YES | YES | YES |

RestrictedDefense / MissionCombat / FullEngagement в коде — **одна матрица**. Зон нет.

Разрешено ≠ выстрел. Evaluator не стреляет. Читает Relationship выбранного **боевого** контакта и bool ImmediateThreat. Denied + Aim/Fire → Ignore; Track не трогать.

**Источник ImmediateThreat.** Production: `ImmediateThreatSource` по событию боя (TTL SerializeField, на префабе **4 с**). Источники #7: (A) враг выстрелил, боевая цель = этот юнит, даже промах; (B) hitscan/снаряд попал в `DamageableTarget`, атакующий Hostile по **UnitTeam**; (C) `NotifyHostileAttack` — stub API. Геометрический «мимо, но рядом» и дружеский огонь — нет. Perception / TargetSelector / evaluator флаг **не** ставят.

Нюанс кода: публичный setter `UnitAIController.ImmediateThreat` пишет флаг напрямую (тесты/smokes). Это не второй production-источник мира.

На арене спавнер ставит RoE **MissionCombat**. Повесили AI и оставили SelfDefense без threat → Aim/Fire режутся, юнит «перестал стрелять». Это RoE, не баг зрения.

Play: Immediate Threat Live **18/0**, Use of Force **107/0**.

## C.6 Команды (6.1–6.4 CLOSED, #11 FROZEN)

Внешний приказ ≠ состояние. Вход: `IssueCommand(TacticalCommand)`. Типы: Defense / Attack / Search / Retreat / Flee / Cancel. Команда не стреляет, не пишет Vision/RoE, не выбирает цель.

Цепочка: `GameCommandInput` → `GameCommandService` → `IssueCommand`. Нет AI → `NoAI`. Neutral исключён из игрового ввода.

Полосы приоритета: **Emergency > High > Mission > Tactical > Routine**. ImmediateThreat не меняет state на Flee (HoldState, включая Search). Search — тактический overlay. Play #11 **18/0**.

Три канала на арене:

1. Спавн: enable AI + `SetAttack` (debug `TryIssue`), не `GameCommandService`.
2. HUD: production `IssueCommand`.
3. RTS-клик: второй путь на `UnitNavLocomotionDriver`, **минуя** #13/#14.

## C.7 Атака vs оборона vs захват (сверка)

**Сделано (одиночка):** приказ Attack/Defense, Hold/Engage, Search из обоих, динамические слоты, Stay/Reposition, emergency под огнём, бронь слота, peek из Occupied, hop к слоту.

**Сделано тонко:** Attack/Defense различаются одним слагаемым MissionScore относительно врага, не зоны.

**Не сделано и по карте не сейчас:** захват объекта, оборона как миссия группы, роли assault/support, CQB-углы, оружейные позиции, адаптивный штурм.

Диагноз арены: обе команды **штурмуют одну точку**. Это не тест «захват vs оборона».

---

# ЧАСТЬ D. УКРЫТИЯ И ДВИЖЕНИЕ

## D.1 Принцип

Укрытия **не расставляет дизайнер**. Нет `CoverPoint_001`. Солдат читает геометрию мира.

Канон с 1.15: bake хранит **где есть защита**, не точку стояния и не «пригодный торец». Точку и пригодность края считает runtime (#13.2D) от зоны + `ThreatDirection` + юнит + NavMesh.

```text
существует ли защитная геометрия?     ← #13.2C bake (Surface / Opening / Corner / …)
какого она геометрического типа?      ← ProtectionGeometry, не CoverType AI
где мне стоять в этой зоне сейчас?    ← #13.2D library; SCENE/PLAY PASS ещё нет
пригоден ли геометрический конец?     ← #13.2D, не bake Edge
Stay / RepositionRequest              ← overlay, не Move
hop / Walk                            ← #14
Reserved → Acquired → Occupied        ← board; что резервировать — #13.2F
```

Десять юнитов не делают десять раз один анализ стен: одна shared geometry, десять дешёвых solve. Одна Surface не нарезается заранее на CoverPoint; бойцы расходятся по длине только когда solver так решает.

**Сейчас в Play** солдат ещё занимает legacy `#13` point-slot. Это production до #13.2F/G, не будущая модель. Не улучшать этот path.

## D.2 Поиск и bake (legacy #13, FROZEN)

Это **действующий** point-path до #13.2F/G, не канон будущей геометрии. Канон bake — **D.7**. Scene baker уже пишет Protection Zones; точечные records — leftover / inject.

Регион — клетка **16 м**. Cap **16** слотов на клетку (spatial diversity, не «лучшие 16»). Occupancy ключ = `(RegionX, RegionZ, CandidateId)`. `C1` в разных клетках — разные слоты.

Конвейер (legacy generate): OverlapBox → грани (отсев trigger/персонаж/техника/крыша) → сэмплы шаг **2 м**, standoff **0.45 м** → NavMesh 1.2 м → якорь в стену → capsule 0.28×1.8 → dedup 0.75 м → cap 16 → `CoverClassifier`.

Классификация относительно `Normal` геометрии, не врага E01. Сегменты Head/Torso/Pelvis/Legs. **#13 FROZEN** приоритет типа: Corner → Standing → Crouch → Partial → None. **#13.2B** когда-то расширял точечные типы; сцена больше не печёт этот набор как будущую систему. Пороги классификации — **прототип, не freeze**.

Play **не** сканирует стены для #13: leftover `BakedCoverCandidateSource` → `SharedCoverSpatialCache` → occupancy. Smoke #13 может генерировать в рантайме.

Выбор #13 смотрит **одну клетку**, где стоит юнит. Главная дыра: слот в 2 м за швом сетки 16 м не виден. #14 для стен может спросить до трёх клеток — это не расширяет выбор укрытия.

Сдвинул проп без Bake — Play ходит к старым точкам. Destroy в рантайме слот не убивает (GeometryVersion руками). Нет этажей / окон / внутренних полостей.

#13 целиком (выбор / occupancy): EditMode **169/0**, Play **18/0**. Формулы CoverScore **не крутить**. Будущая геометрия — **#13.2C**, раздел D.7. Снятие point-path — **#13.2G**.

## D.3 Occupancy (не reopen #13/#14)

Board: Available / Reserved / Occupied.

```text
Reserved → Approaching → Acquired (dist ≤ 0.60) → Occupied (только ConfirmOccupied)
```

`Acquired ≠ Occupied`. `cover=0` в логе — dest-only, не jersey. `cover=C1` — реальный слот.

Пока Reserved и путь жив — heartbeat TTL. Release: path invalid, cover invalid, timeout, Unconscious, Death, смена приказа. Occupied + valid + LOS: Stay Committed, не свап по score. OccupancyVersion **не** ключ переоценки.

`OutOfTolerance` часто = dest центра vs слот 10–13 м, **не** повод поднимать 0.60.

Occupy на массовой арене **не FROZEN**. Play 28.08: `Infantry_20260828_163640` — 15 Occupied; `Infantry_20260828_204049` — 13 Occupied / 10 юнитов, `Search→Attack ImmediateThreat` = 0. Карточки юнитов — в папках Runtime, не здесь.

## D.4 Tactical Movement (#14 FROZEN)

NavMesh = физический путь. Tactical route = путь с меньшим риском. Overlay **не** Move и не Fire. Evaluator не Walk. Executor Walks выбранный hop.

Режимы: Normal / Tactical / Emergency. Direct dest — baseline. Cover-to-cover hops из кэша #13. Urban: предпочтение коридора вдоль стен, не hug-wall. Exposure profile сегмента (peak / duration), не скорость. Replan по событию, не каждый кадр. Under fire: Continue / Replan / EmergencyCover / Hold — не новый UnitAIState, не Flee.

**Production Attack/Defense на арене:** hop часто **Normal / Direct** к слоту или центру. Mode в профиле может быть Tactical; формулы PathScore не крутить.

Arrival: Nav Reached ≠ Cover acquired. EditMode **178/0**, Play **157/0**.

## D.5 Дыры поиска (не чинить CoverScore)

```text
нет слотов в Play          → bake / NavMesh / wiring
слоты есть, AI не идёт     → overlay / reservation / hop
идёт не туда               → individual score / SwitchingCost
двое в одном слоте         → occupancy board
не стреляет из укрытия     → G6 / RoE / Readiness, Cover ≠ Fire
снайпер слишком близко     → #15, не CoverPoint
```

## D.6 #13.2B Extended Cover Position Bake (**CLOSED** как scene point-bake)

Детекторы и точечный `CoverCandidateGenerator` остаются **library / EditMode / inject #13**. Это не будущая геометрическая система. **Scene baker пишет #13.2C ProtectionGeometry.**

```text
Этап A — найти геометрию (когда-то точки, теперь зоны).   ← #13.2B CLOSED; #13.2C CURRENT
Этап B — юнит выбирает место внутри зоны.                 ← #13.2D, не #13.3
```

**#13 остаётся FROZEN** как действующий point-based выбор / occupancy / CoverScore до **#13.2G**. #13.2B не расширяет механику солдата и не reopen #13.

### Позиция

`CoverCandidate` — геометрически валидная тактическая позиция из мира. Ещё не значит: лучшее укрытие, сюда идти, стрелять, присесть, выглянуть.

Одна позиция = один candidate. Не печь `EdgePeekLeft` / `OpeningStand` отдельными точками. Runtime этапа B решит, как открываться.

### Геометрические типы (PrimaryType)

```text
Edge
Crouch
Opening
Window
Partial
Corner
```

`Standing` **больше не тип позиции**. `StandingProfile` остаётся профилем защиты стоящего человека, не `CoverType`. Высокая стена без Edge/Opening/Window/Corner запекается как `CoverType.None` (не selectable). Enum `Standing=2` сохранён для старого bake / #13 inject.

Приоритет PrimaryType (не score): `Window > Opening > геометрический Corner > Edge > legacy Corner > Crouch (без StandingValid) > Partial`. Доп. флаги и профили не выкидываются.

| Тип | Смысл bake | Сейчас делает |
|-----|------------|---------------|
| **Edge** | полностью скрытая база у края стены/проёма | точка + EdgeDirection + `CanPeek` (геометрия); peek/step/lean runtime нет |
| **Crouch** | полезная защита в приседе, standing не набран | `CrouchProfile`; primary только если `CrouchValid && !StandingValid` |
| **Opening** | позиция у открытого проёма | одна база, OpeningWidth / OpeningAxis / OpeningCenter; флаги `CanStepLeft/Right`, `CanOpen/Close` — геометрия, не действие юнита |
| **Window** | проём + оконная конструкция / стекло | Opening + pane; `CanObserveThrough` / `CanFireThrough`; OpeningValid и opening metadata сохраняются; Vision/Fire runtime нет |
| **Partial** | часть тела закрыта, standing/crouch не набраны | fallback PrimaryType, не AI-score |
| **Corner** | реальный угол двух поверхностей; защита сзади/сбоку, открытый сектор спереди | пара поверхностей + `CornerFacing`; не конец одной стены; legacy A5 classify-only остаётся Corner |

Целочисленные значения enum: `None=0 Crouch=1 Standing=2 Partial=3 Corner=4` **не сдвигать** (старый bake). `Standing=2` — legacy слот; новые: `Edge=5 Opening=6 Window=7`.

### Protection ≠ Type

```text
ProtectionProfile
├── Standing   (StandingProfile)
├── Crouch     (CrouchProfile)
└── Partial    (PartialValid)
```

### Bake record

Как сейчас: Position, Normal, CoverType, StandingProfile, CrouchProfile, NavMeshValid, Region, GeometryVersion.

Для новых типов, только если уже есть из геометрии:

```text
SecondaryDirection / EdgeDirection
LeftOffset
RightOffset
OpeningWidth
OpeningAxis
OpeningCenter
WindowCenter
WindowAxis
WindowWidth
HasFrame
HasTransparentPane
CornerFacing
CornerNormalA
CornerNormalB
CornerOrientation
Capabilities   (CanPeek, CanFireThrough, …) — флаги позиции, не действие юнита
```

Не хранить: PeekState, CurrentExposure, CurrentFacing, ChosenTarget, Occupancy (occupancy по-прежнему на board).

Несколько классификаций на одном месте **не выкидывать**: `PrimaryType` + `Capabilities` / Valid-флаги (`EdgeValid`, `OpeningValid`, …).

Иерархия Edge → Crouch → Opening/Window → Partial → Corner — **рекомендация для будущего score**, не формула CoverType и не CoverScore.

### Pipeline

Тот же конвейер. Классификация **один раз** в Editor / Generate. Play читает готовый тип, геометрию заново не ищет.

```text
Physics geometry → raw collider faces → MERGE logical surfaces (#13.2B.5A) → samples → NavMesh → clearance → classification → Edge/Opening tag → Window tag → Corner tag → CoverCandidate → BakedCoverCandidateRecord
```

**#13.2B.5A** склеивает коллинеарные грани до Edge/Opening/Corner. Стык префабов / AABB seam — продолжение стены, не дыра. Дверь — внутренний разрыв уже слитой стены. `CoverClassifier` и cap 16 не трогаем: сначала убрать ложную геометрию.

Стекло **не** создаёт Opening. Window = уже найденный Opening + прозрачная панель. Маркер: компонент `TacticalTransparent` (не имя материала). В extract/occlusion/clearance стекло пропускается: Frame блокирует, Glass — tactical passthrough только как семантика bake. Vision/Fire не подключены.

Corner **не** создаётся из конца одной стены. Нужны две сходящиеся поверхности, inset от вершины, открытый фронт (`CornerFacing`). `Inner` / `Outer` — ориентация, не новый `CoverType`. Классификатор A5 (стена продолжается с одной стороны) не ломаем.

### Подэтапы

| Подэтап | Содержание | Статус |
|---------|------------|--------|
| **13.2B.0** | Модель данных: новые типы, Standing только как protection, bake roundtrip | **PASS** |
| **13.2B.1** | Edge: концы поверхностей, скрытая база, без peek-точек | **PASS** |
| **13.2B.2** | Opening: разрыв между поверхностями, одна база на проём | **PASS** EditMode; Play читает bake, геометрию не ищет |
| **13.2B.3** | Window: Opening + рама/прозрачная плоскость; `TacticalTransparent`; один candidate | **PASS** |
| **13.2B.4** | Corner: стык двух поверхностей, не конец одной стены; Facing / Inner/Outer | **PASS** |
| **13.2B.5** | Final CoverType vs ProtectionProfile; mid-wall = `None` + StandingProfile, не selectable; capabilities как геометрия | **PASS** |
| **13.2B.5A** | Logical wall reconstruction: merge collider faces, seam ≠ Opening, дверь после merge, Edge на концах logical surface | **PASS** |
| **13.2B.6** | Dedup / PrimaryType + Capabilities, детерминизм | вошло в детекторы и 13.2B.5 |
| ~~13.3~~ | Runtime выбор точки | **снят как имя.** Канон: **#13.2D** |

Матрица PrimaryType (одна геометрия → один тип; флаги и профили не выкидываются):

| Геометрия | PrimaryType |
|-----------|-------------|
| Длинная стена, середина | `None` (StandingProfile, non-selectable) |
| Край длинной стены | Edge |
| Низкое присадное укрытие | Crouch |
| Дверной проём | Opening |
| Окно со стеклом | Window (`OpeningValid` остаётся) |
| L-образный угол (две поверхности) | Corner (бьёт Edge) |
| Частичная защита | Partial |

Приоритет PrimaryType: `Window > Opening > геометрический Corner > Edge > legacy Corner > Crouch > Partial > None`. `Standing` классификатор не пишет.

Существующие тесты 13.1 / 13.2 / cover smoke должны остаться PASS. Новые типы — отдельные проверки. Одна геометрия → Bake #1 и Bake #2 одинаковый порядок типов.

### Debug

На bake: `C123 Edge` / `C124 Crouch` / `C125 Opening` / `C126 Window` / `C127 Corner` / `C128 Partial`. `Standing` как подпись типа не пишем. При выделении: Protection S/C и Capabilities. Mid-wall рисуется тусклее.

### Что #13.2B НЕ делает

```text
❌ юнит не выбирает эти позиции
❌ не резервирует и не двигается к ним
❌ не поворачивается, не peek, не lean
❌ не открывается/закрывается
❌ не стреляет через Opening/Window
❌ нет нового tactical scoring и нет ArmFatigue
❌ нет CoverPoint_* руками
```

Этап B = **#13.2D Zone Position Solver**, отдельно: runtime `ProtectionZone + ThreatDirection + unit → DesiredPosition`, затем Hidden↔Exposed. Не открывать из 13.2C. Имя **#13.3** больше не используется.

---

## D.7 #13.2C Protection Geometry Bake (**OPEN**)

Смена модели генерации. Не новая система выбора. Не набор боевых позиций.

> Bake сообщает форму и возможности укрытия. Он не ставит солдата и не выбирает «лучшую сторону». Конкретную точку внутри геометрии считает **#13.2D** от `ThreatDirection` + юнит + NavMesh.

#13 selection / occupancy / CoverScore **FROZEN**. `CoverType` runtime (#13) не расширяем отсюда. Point-based `#13` / `#13.2B` **не улучшать**.

```text
Geometry → ProtectionGeometry → Bake                    ← #13.2C сейчас
ProtectionGeometry + ThreatDirection + unit → DesiredPosition  ← #13.2D library; production wiring — SCENE/PLAY PASS
DesiredPosition → Move → Occupy → Hidden / Peek / Exposed
```

### Что bake знает / не знает

```text
ЗНАЕТ                         НЕ ЗНАЕТ
Surface (непрерывная стена)   «эта сторона сейчас выгодна»
Opening / Window              DesiredPosition
CornerPocket                  ThreatDirection
Obstacle (силуэт + OBB)       стойка юнита
Height / Depth / Normal       CoverType для AI
Capabilities (геометрия)      peek / fire как действие
```

Середина глухой стены — защитная поверхность, не слот «стояние №123» и не ряд CoverPoint:

```text
не так:  C1 C2 C3 C4 C5 C6 C7 C8
так:     Surface S01  ████████████████████████████
```

Runtime позже может взять **любое** место вдоль Surface, **включая геометрические концы** `Center ± Axis * Width/2`. Пригодность торца для peek решает #13.2D по юниту и угрозе, а не отдельная bake-зона. Зона делится между бойцами только когда это нужно.

### ProtectionGeometry

Запись bake. Не точка. Не CoverType.

Код сериализует прежние int (`Wall=0`, `Edge=1`, …). Смысл:

| GeometryType (код) | Имя в модели | Смысл |
|-----|--------|--------|
| **Wall** | **Surface** | открытая вертикальная защитная грань, включая физический end-cap. Не позиция AI. Концы = геометрия сегмента |
| **Edge** | **Boundary** | только `OpeningJamb` у выреза проёма. `WallEnd` больше не печётся |
| **Opening** | Opening | один физический проход через толщину стены; не две стороны |
| **Window** | Window | Opening + `TacticalTransparent` |
| **Corner** | CornerPocket | только защищённый внутренний карман двух поверхностей; не внешний угол и не точка |
| **Obstacle** | Obstacle | замкнутый проп. OBB = 4 границы + 4 угла. Не 4 Crouch + 4 Corner |

`EdgeKind` int сохранены (`WallEnd=1` … `OpeningJamb=4`) ради старых bake-записей. Генератор пишет только `OpeningJamb`.

`CornerPocket` существует, только если обе поверхности:

- сходятся точным segment intersection (в т.ч. X-стык, когда обе стены проходят насквозь), endpoint-to-segment T-стыком или L;
- имеют достаточно длинные полезные плечи от вершины;
- образуют один вогнутый открытый сектор;
- независимо подтверждают защиту по двум направлениям (rear + side).

Внешний угол и короткий выступ остаются `Surface`. Bake хранит `CornerVertex`, два плеча, `CornerFacing` и допустимый сектор `CornerMinRadius..CornerMaxRadius + CornerHalfAngleDegrees`. Фиксированную точку `O` не хранить.

Торец стены **не** отдельная `Edge/WallEnd`-зона. Здесь два разных факта:

1. У каждой боковой Surface есть геометрические левый и правый концы. Peek/lean у них проверяет runtime #13.2D.
2. Если у стены физически открыта вертикальная торцевая грань, сама эта грань — обычная короткая **Surface** со своей нормалью. Это реальная защита, поэтому bake не должен выкидывать её порогом пригодности бойца.

Внутренний end-cap между составными collider-модулями физически закрыт соседним модулем и удаляется. Открытый внешний end-cap сохраняется даже при ширине меньше 0.8 м; текущий extraction noise floor Protection Geometry = **0.35 м**. Legacy point-source без зонального прохода сохраняет прежний фильтр **0.8 м**. Global dedup не имеет права схлопывать разные близкие Surface только по расстоянию центров: дубликат требует совпадения плоскости, оси и фактического перекрытия сегментов.

Шов, угол, T/X и край проёма не классифицируются заранее как «хороший/плохой торец». Не вернуть bake-систему WallEnd, снятую в 13.2C.14.

`Opening` — пустой разрыв в `Surface`. Через проход нет Surface-линии; существуют только два отдельных `OpeningJamb` на краях.

`Partial` / `Crouch` не геометрические типы. Высота + профили. **ThreatDirection не запекается.**

`NavMeshValid` — метаданные доступности, а не фильтр существования геометрии. Surface / OpeningJamb / Corner остаются в bake даже без готовой точки стояния; конкретное место проверяет #13.2D.

### Surface vs Edge vs Obstacle

```text
Logical Surface
   ├── концы сегмента         геометрия Surface; не отдельная зона
   ├── exposed physical cap   короткая Surface; internal module cap удаляется
   ├── Boundary (OpeningJamb) торец у выреза проёма
   ├── Opening / Window
   └── CornerPocket           защищённый внутренний карман (L / T / X)

Obstacle
   └── OBB: 4 границы + 4 угла внутри записи
       отдельные Edge/Corner зоны не плодятся
```

Порог «стена ≥ 3 м» для bake-зон снят. Полезность края относительно угрозы — не bake, а #13.2D: solver смотрит концы Surface, без обязательной классификации FreeEnd.

Квадратный ящик: одна Obstacle. Не 8 точек. Сторону выбирает runtime от `ThreatDirection`. Два соседних пропа (например jersey ~1 м) остаются двумя Obstacle; collapse только если центры ≤ 0.25 м и оси почти совпадают.

### Pipeline

```text
Small closed colliders → silhouette Obstacle
→ Physics faces; readable non-convex MeshCollider → vertical triangle contour
→ удалить внутренние торцы составных collider-модулей → MERGE
→ сохранить открытые физические end-cap грани как короткие Surface (≥ 0.35 м)
→ face-cluster Obstacle только для non-physics/test fallback
→ side openings → один physical Opening + два OpeningJamb
→ точный segment/T/X topology → только защищённые inner CornerPocket
→ Surface spans (минус проёмы); геометрические концы остаются на Surface
→ WallEnd не эмитится (старый CollapseWallEnds не вызывается)
→ Window tag → NavMesh/clearance как метаданные, не удаление геометрии
→ height/profile → GLOBAL dedup → BakedProtectionZoneRecord
```

Узкий jersey (~0.73×2.05×0.94): **#13.2C.10**, одна Obstacle до фильтра граней. Высокий `Barrier_Tall` (~0.776×1.758×3.31 м) идёт в Surface merge: две длинные стороны + только физически открытые торцевые Surface; внутренние торцы цепочки не остаются.

Обычный открытый gap не получает `CanOpen/CanClose`: для этого нужен отдельный semantic door marker.

Gizmo: Surface — тонкий wire-volume (концы сегмента видны по длине Axis); OpeningJamb — короткий маркер у края проёма; CornerPocket — вершина, два плеча и кольцевой сектор; Opening — пустой разрыв с двумя jamb без сплошной линии; Obstacle — OBB. Cyan WallEnd-прямоугольник рисуется только если в bake ещё лежит старая запись `EdgeKind.WallEnd`; после re-bake исчезает. Не оливковые шары каждые 2 м.

Play: `TacticalWorld` → `BakedProtectionZoneSource`. Геометрию заново не ищет.

### Подэтапы

| Подэтап | Содержание | Статус |
|---------|------------|--------|
| **13.2C.0–.9** | Модель зон, Surface/Opening/Window/Corner, Obstacle-кластер, gizmos, Play source | в коде |
| **13.2C.10** | Silhouette Obstacle для узких пропов (`Barrier_01`) | в коде |
| **13.2C.11** | Surface ≠ позиция; Center на геометрии; `EdgeKind` для jamb (и leftover WallEnd) | в коде |
| **13.2C.12** | Топология арены: внутренние швы, physical Opening, только защищённый inner CornerPocket | **PASS**; WallEnd band снят в 13.2C.14 |
| **13.2C.13** | Контур readable non-convex MeshCollider; `Ruins_02` как составные Surface | в коде; voxel fallback отдельно при необходимости |
| **13.2C.14** | WallEnd не печётся; peek у края Surface решает #13.2D; X-стык даёт inner CornerPocket; Obstacle overlap не схлопывается на 1.1 м | в коде; нужен re-bake |
| **13.2C.15** | Открытая физическая торцевая грань = короткая Surface; Protection threshold 0.35 м, legacy point threshold 0.8 м; internal module caps удаляются; nearby distinct Surface не схлопываются dedup | в коде; нужен re-bake |

После полной приёмки bake на арене: **#13.2C = CLOSED**. До тех пор слой **OPEN / CURRENT**. Не открывать #13.2D из незакрытого bake.

### Что ещё нужно для CLOSED

Bake — только **карта физической защиты**. Должен уметь:

```text
Surface  Opening  OpeningJamb  Window  CornerPocket  Obstacle
```

и хранить: height, depth, normal, axis, bounds, corner geometry, opening geometry, capabilities, geometry version.

Не становятся отдельными baked zones:

```text
WallEnd  FreeEnd  PeekPoint  StandingPoint  OpeningStandPoint
```

Приёмка арены (геометрия, не солдат):

- logical wall merge;
- X / T / L junction → только защищённые inner CornerPocket;
- проёмы: один Opening + два Jamb, без Surface-bridge;
- окна = Opening + `TacticalTransparent`;
- Obstacle = силуэт, соседние пропы не схлопываются ложно;
- открытые физические торцевые грани сохранены как Surface, внутренние торцы модулей удалены;
- нет `WallEnd`;
- детерминированный bake;
- Play читает готовый bake, геометрию заново не ищет.

### Что #13.2C НЕ делает

```text
❌ юнит не выбирает геометрию и не идёт
❌ не считает DesiredPosition / DesiredFacing / ExposureMode
❌ не peek / lean / open / fire
❌ не трогает CoverScore / occupancy / CoverType #13
❌ нет CoverPoint_* руками
❌ Wall/Edge не становятся CoverType для AI
❌ не печёт WallEnd / FreeEnd / PeekPoint / StandingPoint как отдельную зону
```

---

## D.8 #13.2D–G — переход на зоны (**не открывать раньше номера**)

Имя **#13.3 Individual Evaluation** снято: в старой модели это был score фиксированных candidates. Новая функция — **Zone Position Solver**.

После полного PASS **#13.2C** геометрический solver становится следующим рабочим этапом. **R-14NAV.2 Play PASS.** **#13.2D.1–.5 LIBRARY PASS.** **#13.2D.6–.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.0–.6 FROZEN.** **#13.2G.0 FROZEN.**

### Приёмка production-подэтапа (канон с 1.34)

Значимый production-подэтап #13.2D имеет **четыре ворота**. Library не заменяет Play fixture. Play fixture не заменяет 40-unit. Freeze только в конце.

```text
EditMode
   ↓
Play fixture / real scene
   ↓
40-unit regression
   ↓
Freeze
```

Сейчас:

```text
#13.2D.0–.5  LIBRARY PASS
#13.2D.6     FROZEN
             EditMode 242/0
             Play fixture 49/0  ZonePositionOpeningPlay
             40-unit Infantry_20260830_185942 PASS
#13.2D.7     FROZEN
             EditMode 292/0
             Play fixture 60/0  ZonePositionWindowPlay
             40-unit Infantry_20260830_194353 PASS
#13.2D.8     FROZEN
             EditMode 323/0
             Play fixture 51/0  ZonePositionFacingPlay
             40-unit Infantry_20260830_204655 PASS
#13.2D.9     FROZEN
             EditMode 361/0
             Play fixture 20/0  ZonePositionExposurePlay
             40-unit Infantry_20260830_212904 PASS
#13.2D.10    FROZEN
             EditMode 400/0
             Play fixture 51/0  ZonePositionSurfaceEndPlay
             40-unit Infantry_20260830_215959 PASS
#13.2D.11    FROZEN
             EditMode 428/0
             Play fixture 34/0  ZonePositionSharedGeometryPlay
             40-unit Infantry_20260830_222543 PASS
#13.2D.12    FROZEN
             EditMode 468/0
             Play fixture 16/0  ZonePositionEventDrivenPlay
             40-unit Infantry_20260830_231553 PASS
#13.2E       FROZEN
             EditMode 497/0 (validation 29/0)
             Play fixture 25/0  ZonePositionExposureValidationPlay
             40-unit Infantry_20260830_234717 PASS
#13.2F.0     FROZEN
             EditMode 529/0 (adapter 32/0)
             Play fixture 16/0  ZoneTacticalDestinationPlay
             40-unit Infantry_20260831_001443 PASS
#13.2F.1     FROZEN
             EditMode 547/0 (issuer 18/0)
             Play fixture 21/0  ZoneTacticalMovementPlay
             40-unit Infantry_20260831_004441 PASS
#13.2F.2     FROZEN
             EditMode 582/0 (reservation 35/0)
             Play fixture 17/0  ZoneReservationPlay
             40-unit Infantry_20260831_010919 PASS
#13.2F.3     FROZEN
             EditMode 623/0 (distribution 41/0)
             Play fixture 21/0  ZoneSurfaceDistributionPlay
             40-unit Infantry_20260831_104319 PASS
#13.2F.4     FROZEN
             EditMode 667/0 (lifecycle 44/0)
             Play fixture 28/0  ZoneTacticalLifecyclePlay
             40-unit Infantry_20260831_115709 PASS
#13.2F.5     FROZEN
             EditMode 708/0 (failure 41/0)
             Play fixture 31/0  ZoneTacticalFailurePlay
             40-unit Infantry_20260831_143538 PASS
#13.2F.6     FROZEN
             EditMode 725/0 (integration 17/0)
             Play fixture 38/0  ZoneTacticalLifecyclePlay
             40-unit Infantry_20260831_155802 PASS
#13.2G.0     FROZEN
             Inventory / ownership; no delete
             EditMode CoverPathOwnershipTests 20/0 (contract 745/0)
             Play CoverPathInventoryPlay 15/0 (2026-08-31 16:54:46)
             40-unit Infantry_20260831_170242 PASS
             Attack/Defense Zone; Search Legacy; Retreat/Flee/RTS no arena hits
#13.2G.1     не открыт
```

Не называть этап закрытым по одному EditMode. Play SampleScene / `173555` с `DesiredPosition=0` **не** Play fixture `.6`.

Play fixture — не «AI хорошо занял позицию». Это:

> отдельная сцена отдаёт тому же solver тот же тип геометрии и получает корректный runtime result.

```text
PLAY FIXTURE  #13.2D.6
Сцена: Assets/Scenes/Tests/ZonePositionOpeningPlay.unity
Меню: Tools/Tests/Run Zone Position Opening (Play)
Отчёт: Assets/_Docs/Logs/Tests/ZonePositionOpeningPlay_LAST.txt

Input:
  Wall + Opening + LeftJamb + RightJamb + NavMesh + 1 Unit
  Threat East/West/North/South markers

Expected:
  ProtectionZoneType=Opening
  ZONE_POSITION_SOLVE > 0
  result=Success или explicit NoPosition
  zoneId = baked Opening
  DesiredPosition != OpeningCenter без причины
  DesiredPosition не внутри стены

Forbidden:
  MoveRequests = 0
  DestinationWrites = 0
  Reservation = 0
  Occupancy = 0
  CoverScore calls = 0
  Fire = 0
  Door actions = 0

Telemetry:
  ZONE_POSITION_SOLVE unit= zoneId= zoneType=Opening threat= result=
  desiredPosition= desiredFacing= exposure= reason=
```

```text
PLAY FIXTURE  #13.2D.7
Сцена: Assets/Scenes/Tests/ZonePositionWindowPlay.unity
Меню: Tools/Tests/Run Zone Position Window (Play)
Отчёт: Assets/_Docs/Logs/Tests/ZonePositionWindowPlay_LAST.txt

Input:
  Wall + Window + Frame + TacticalTransparent pane + NavMesh + 1 Unit
  Threat East/West/North/South markers

Expected:
  ProtectionZoneType=Window (Opening-derived = 1)
  Opening leftover = 0
  Jambs = 2
  Surface bridge = 0
  ZONE_POSITION_SOLVE > 0
  result=Success или explicit NoPosition
  canObserveThrough / canFireThrough in telemetry
  Fire = 0

Forbidden:
  MoveRequests = 0
  DestinationWrites = 0
  Reservation = 0
  Occupancy = 0
  CoverScore calls = 0
  Fire = 0
  G6 = 0
```

```text
PLAY FIXTURE  #13.2D.8
Сцена: Assets/Scenes/Tests/ZonePositionFacingPlay.unity
Меню: Tools/Tests/Run Zone Position Facing (Play)
Отчёт: Assets/_Docs/Logs/Tests/ZonePositionFacingPlay_LAST.txt

Input:
  Surface + CornerPocket + Obstacle + Opening + Window + NavMesh + 1 Unit
  контролируемый ThreatDirection (East)

Expected:
  Baked zone → Position Solver → DesiredPosition → Facing Solver → DesiredFacing
  ZONE_POSITION_SOLVE > 0
  Success → normalized world-space planar facing
  FacingSolver не меняет DesiredPosition
  ThreatDirection не копируется как универсальный facing

Forbidden:
  Move = 0
  Destination = 0
  Reservation = 0
  Occupancy = 0
  CoverScore = 0
  Fire = 0
  G6 = 0
  Lean / SetLeanLevel = 0
```

```text
PLAY FIXTURE  #13.2D.9
Сцена: Assets/Scenes/Tests/ZonePositionExposurePlay.unity
Меню: Tools/Tests/Run Zone Position Exposure (Play)
Отчёт: Assets/_Docs/Logs/Tests/ZonePositionExposurePlay_LAST.txt

Input:
  one Surface + NavMesh + 1 Unit + threat marker
  3 runtime plants: Hidden / Peek / Exposed

Expected:
  Bake → Position Solver → DesiredPosition → Facing → Exposure
  Hidden / Peek / Exposed соответствуют fixture
  ZONE_POSITION_SOLVE > 0
  EXPOSURE_EVALUATION > 0
  Corner ≠ Peek как тип зоны

Forbidden:
  Move = 0
  Destination = 0
  Occupancy = 0
  Reservation = 0
  CoverScore = 0
  Fire = 0
  G6 = 0
  Lean = 0
```

```text
PLAY FIXTURE  #13.2D.10
Сцена: Assets/Scenes/Tests/ZonePositionSurfaceEndPlay.unity
Меню: Tools/Tests/Run Zone Position Surface End (Play)
Отчёт: Assets/_Docs/Logs/Tests/ZonePositionSurfaceEndPlay_LAST.txt

Input:
  one Surface + left/right end obstacle variants + NavMesh + 1 Unit + threat marker

Expected:
  Left invalid / Right valid → DesiredPosition at Right
  Left valid / Right invalid → Left
  both valid → deterministic interior (не произвольный конец)
  Bake: Surface present; Edge_Left / Edge_Right / PeekPoint / WallEnd = 0
  ZONE_POSITION_SOLVE > 0
  SURFACE_END_EVALUATION > 0

Forbidden:
  Move = 0
  Destination = 0
  Occupancy = 0
  Reservation = 0
  CoverScore = 0
  Fire = 0
  G6 = 0
  Lean = 0
```

Solver подключён к bake. Adapter **#13.2F.0**, issuer **#13.2F.1**, reservation board **#13.2F.2**, surface distribution **#13.2F.3**, lifecycle **#13.2F.4**, failure/fallback **#13.2F.5** и arena bind **#13.2F.6** — **FROZEN**. Арена **ExpectedZoneTacticalIntegration=1**, **ExpectedZoneReservationIntegration=1**, **ExpectedZoneLifecycleIntegration=1**. Search / Retreat / Flee / RTS без eligibility остаются legacy. **#13.2G.0 FROZEN** — карта владения, не удаление.

**40-unit** (`CombatTestArena_150x50`) — регрессия frozen-слоёв **и** `#13.2F.6` integration. 0 Opening/Window/Facing/Exposure/SurfaceEnd/SharedGeometry/EventDriven/ExposureValidation solves допустимо, если Expected*Integration=0. **`.6` FROZEN** по `Infantry_20260830_185942`. **`.7` FROZEN** по `Infantry_20260830_194353`. **`.8` FROZEN** по `Infantry_20260830_204655`. **`.9` FROZEN** по `Infantry_20260830_212904`. **`.10` FROZEN** по `Infantry_20260830_215959`. **`.11` FROZEN** по `Infantry_20260830_222543`. **`.12` FROZEN** по `Infantry_20260830_231553`. **#13.2E FROZEN** по `Infantry_20260830_234717`. **#13.2F.0 FROZEN** по `Infantry_20260831_001443`. **#13.2F.1 FROZEN** по `Infantry_20260831_004441`. **#13.2F.2 FROZEN** по `Infantry_20260831_010919`. **#13.2F.3 FROZEN** по `Infantry_20260831_104319`. **#13.2F.4 FROZEN** по `Infantry_20260831_115709`. **#13.2F.5 FROZEN** по `Infantry_20260831_143538`. **#13.2F.6 FROZEN** по `Infantry_20260831_155802`. **#13.2G.0 FROZEN** по `Infantry_20260831_170242`. Attack/Defense bind; `ExpectedZoneTacticalIntegration=1`.

Порядок для следующих production-подэтапов (начиная с **#13.2G**, когда откроют):

```text
EditMode
    → Play fixture (не SampleScene)
    → 40-unit regression
    → Freeze
```


### Главное правило #13.2D

Solver не спрашивает «какой CoverPoint выбрать?». Он спрашивает:

> **какое место внутри этой защитной геометрии пригодно для этого конкретного бойца прямо сейчас?**

```text
ProtectionGeometry + ThreatDirection + unit + NavMesh
        → DesiredPosition + DesiredFacing + ExposureMode
```

Одна и та же зона даёт разные точки, если угроза с другой стороны или юнит другой (снайпер / пулемёт / стрелок). Десять юнитов: одна shared geometry, десять cheap solves — не десять сканов.

### Подэтапы #13.2D (смысл, не формулы)

| Подэтап | Содержание |
|---------|------------|
| **13.2D.0** Contract + DTO | **LIBRARY PASS.** `ZonePositionResult`. `Solve()` read-only. Success запрещает `ExposureMode.None` |
| **13.2D.1** Surface Solver | **LIBRARY PASS / EditMode 42/0.** Непрерывный interval вдоль Axis → DesiredPosition. SCENE/PLAY — когда solver в production |
| **13.2D.2** Surface End Solver | **LIBRARY PASS / EditMode 19/0.** Левый/правый геометрический конец — runtime derivative, не bake-зона |
| **13.2D.3** та же геометрия, разные ситуации | **LIBRARY PASS / EditMode 31/0.** Одна Surface + разный ThreatDirection / UnitContext. Не #15A |
| **13.2D.4** CornerPocket Solver | **LIBRARY PASS / EditMode 27/0.** Vertex + два плеча + sector. Не точка O, не SurfaceEnd |
| **13.2D.5** Obstacle Solver | **LIBRARY PASS / EditMode 33/0.** Одна Obstacle = одна baked zone. Четыре runtime-стороны |
| **13.2D.6** Opening Solver | **FROZEN.** EditMode **242/0**, Play fixture **49/0**, 40-unit `185942` PASS. Production не wired |
| **13.2D.7** Window Solver | **FROZEN.** Opening + `TacticalTransparent`; `CanFireThrough` ≠ Fire |
| **13.2D.8** DesiredFacing | **FROZEN.** Куда ориентироваться из уже выбранной `DesiredPosition`. `ThreatDirection ≠ DesiredFacing`. #14C не пишет CoverScore и не пишет Move |
| **13.2D.9** ExposureMode | **FROZEN.** Hidden / Peek / Exposed как runtime classification уже выбранной позиции, не тип геометрии и не animation |
| **13.2D.10** Runtime suitability of end | **FROZEN.** Bake содержит только Surface; LeftEnd unsuitable / RightEnd suitable → solver берёт правый. Нет `Edge_Left` / `Edge_Right`. End suitability ≠ interior sampling |
| **13.2D.11** Shared geometry / cheap solve | **FROZEN.** 10 солдат + 1 Surface = 1 geometry + 10 solves. Не result cache. Не Group AI |
| **13.2D.12** Event-driven | **FROZEN.** Re-solve при ThreatDirection / Target / Command / GeometryVersion / Capabilities / CurrentPosition invalid. Не каждый кадр. Не 50° #14C |

Отдельной bake-зоны «торец стены» нет. `OpeningJamb` — геометрия края проёма, не «пригодный peek-слот».

### #13.2D.0 Contract + DTO (**LIBRARY PASS**)

Контракт результата. Геометрия Surface — **#13.2D.1**.

```text
ProtectionZone + ThreatDirection + UnitGeometry + NavMesh query
        → ZonePositionResult { Status, DesiredPosition, DesiredFacing, ExposureMode, Reason }
```

`ThreatDirection` — вход solver из knowledge-слоя (#14C), не новое состояние укрытия.

`Solve()`: read-only, deterministic, без Move / Destination / occupancy / CoverScore / reservation.

`ZonePositionResult` — production DTO. Телеметрия — канал `ZONE_POSITION_SOLVE`, не поля DTO.

`DesiredPosition` валиден только при `Success`: мировая стойка юнита в зоне при данной угрозе. Не center зоны, не CoverPoint, не mission dest, не Nav destination.

`DesiredFacing` — world-space. `ThreatDirection ≠ DesiredFacing`.

`ExposureMode` Hidden / Peek / Exposed — значение контракта, не #13.2E.

Status: `Success` | `NoPosition`. Причины контракта: `NoZone` / `InvalidZone` / `NoNavMesh` / `NoUnitFit` / `NoValidRegion` / `NoCandidatePosition`. Детали Surface Solver — в `.1`.

На `.0` контракт зафиксирован. Валидный Surface без `.1` больше не остаётся на `NoCandidatePosition`: **#13.2D.1** считает точку.

Ownership: bake = `ProtectionGeometry`; solver result = `#13.2D`; Destination = `#13.2F` / #14; Occupied = occupancy board.

### #13.2D.1 Surface Solver (**LIBRARY PASS**)

Только `ProtectionZoneType.Wall` (Surface). Не Opening / Window / Corner / Obstacle. Концы Surface — **#13.2D.2**.

```text
Surface + ThreatDirection + UnitContext + NavContext
        → DesiredPosition + DesiredFacing + provisional ExposureMode
```

Модель: непрерывный сегмент `Center / Axis / Width / Normal / Depth`. Допустимый interval `[tMin, tMax]` после inset (`capsule radius` + profile end margin). Не `Edge_Left` / `CoverPoint`.

Standoff: `surfacePoint + Normal * sign * outsideOffset`. Знак — protection side от ThreatDirection (`Dot(threat, Normal) > 0` → противоположная сторона). Standoff — **параметр** `ZonePositionSurfaceProfile`, не freeze roadmap. Prototype default 0.45 м как bake `StandOffMeters`.

Выбор `t` на interior: `ISurfacePositionSampler` (сейчас midpoint). Не CoverScore. Не competence. Не fallback на край, если концы не нужны.

NavMesh: валидность точки (`IZonePositionNavSampler`), не маршрут. Capsule: `IZonePositionClearanceProbe` → `NoUnitFit`.

`DesiredFacing` смотрит в стену со стойки. `ThreatDirection ≠ DesiredFacing`. Success → `ExposureMode.Hidden` (провизорно, не #13.2E).

Play для `.1` не был SCENE/PLAY PASS: production solver не подключён. Library: EditMode **42/0**. Play `165515` / `171849` / `173137` с `DesiredPosition=0` — ожидаемо, не оценка алгоритма.

### #13.2D.2 Surface End Solver (**LIBRARY PASS**)

Геометрические концы одной Surface. Не новые `ProtectionZone`. Surface остаётся одной непрерывной зоной.

```text
SurfaceEnd { Side: Left|Right, Position, Axis, Normal, Tangent }
Position = Center ± Axis * Width / 2
стойка конца = inset tMin / tMax + тот же standoff, что у interior
```

Пригодность каждого конца отдельно: NavMesh, capsule/interval, clearance, protected side (общий stance sign), ThreatDirection (угроза со стороны торца: `Dot(threat, outwardTangent) > 0.1` → конец непригоден).

Выбор:

```text
Left valid, Right invalid  → left stance
Left invalid, Right valid  → right stance
оба invalid                → NoPosition (даже если interior был бы валиден)
оба valid                  → interior sampler (midpoint), не край
```

На fixture Axis=+X: Threat East обнажает Right → Left; West обнажает Left → Right. Orthogonal (North) оба конца threat-ok → midpoint. Это свойство этой геометрии, не правило «угроза всегда меняет сторону».

Rifleman vs WideUnit: тот же Surface, разный unit context. Не bake-классификация конца.

`SurfaceInteriorCandidate` / `SurfaceEndCandidate` — internals solver, не две baked-зоны. Тип bake после solve остаётся `ProtectionGeometry: Surface` (`Wall`). Нет `Edge_Left` / `Edge_Right` / `FreeEnd` / `PeekPoint`.

Нет Move / Destination / occupancy / CoverScore. **LIBRARY PASS.** Production path не подключён. SCENE/PLAY PASS — отдельный уровень после wiring.

### #13.2D.3 Same Surface, Different Situation (**LIBRARY PASS**)

Одна `ProtectionZone` + разный runtime context → solver **может** дать разные `DesiredPosition`. Surface остаётся одной baked-зоной.

```text
ThreatDirection + UnitContext (capsule / clearance / preferred standoff)
        → DesiredPosition + DesiredFacing + ExposureMode
```

Rifleman / LMG / Sniper здесь — **физические** `ZonePositionUnitContext`, не #15A weapon doctrine и не rank. Нет требования «снайпер дальше / LMG шире / стрелок в центре».

Если context меняет геометрическую пригодность — результат имеет право измениться. Нет искусственного A≠B на любой fixture. На текущей SurfaceFixture East/West различаются из-за `.2` (угроза с торца); Rifleman/LMG/Sniper различаются из-за radius/clearance/standoff.

`ZonePositionSolveSignature` — диагностическая идентичность входа (SurfaceId, GeometryVersion, ThreatDirection/State, unit physical fields, NavContextVersion). Не production log. `SURFACE_CONTEXT_MATRIX` — test-only Format. `Solve()` по-прежнему не пишет лог.

Порядок solve не влияет. Surface не мутируется. ThreatDirection не записывается в зону. ExposureMode остаётся Hidden (не #13.2E Peek/Exposed). Нет CoverScore / weapon role / rank.

**LIBRARY PASS.** Production path не подключён. SCENE/PLAY PASS — отдельный уровень после wiring.

### #13.2D.4 CornerPocket Solver (**LIBRARY PASS**)

Только runtime для уже запечённого `CornerPocket`. Не новые geometry records. Не точка `O`.

```text
CornerVertex + ShoulderA + ShoulderB + CornerFacing / sector
+ ThreatDirection + Unit + NavMesh
        → DesiredPosition + DesiredFacing
```

`CornerPositionDomain`: `CornerMinRadius ≤ r ≤ CornerMaxRadius`, угол ∈ valid sector (± HalfAngle вокруг Facing). Затем unit inset, NavMesh, capsule/clearance. Rear+side — физика кармана (два плеча, угроза не из открытого конуса), не CoverScore.

ThreatDirection выбирает часть сектора или `NoPosition` (открытый фронт). DesiredFacing считается от стойки в сектор; **не** обязательное равенство `CornerFacing`. UnitContext только физический (capsule/clearance/standoff), не #15A.

Конец одной Surface не становится Corner. Bake не мутируется. Нет Move / Destination / occupancy / CoverScore / Peek behaviour. **LIBRARY PASS.** Production path не подключён. **#13.2D.5** — отдельный этап.

### #13.2D.5 Obstacle Solver (**LIBRARY PASS**)

Одна физическая `Obstacle` остаётся **одной** `ProtectionZone`. OBB (`Center / Axis / Extents`, четыре границы и четыре угла) — вход solver. Не печём 4 Edge, 4 Corner и 8 CoverPoint.

```text
ProtectionZoneType.Obstacle + ThreatDirection + UnitContext + NavContext
        → DesiredPosition + DesiredFacing
```

Четыре стороны (`North / East / South / West`) — **runtime candidates** относительно OBB (`North = +Axis`, `East = +Cross(up, Axis)`), не baked zones. Каждая сторона: `normal`, `tangent`, interval после capsule/clearance inset. Pipeline: unit fit → clearance → NavMesh → threat suitability.

ThreatDirection выбирает **защищённую** сторону: `Dot(threat, outwardNormal) < -0.1` (lee). Не формула `East == всегда West` в мировых осях — зависит от ориентации OBB. Если валидны несколько сторон: сначала threat-compatible, затем фиксированный порядок **North → East → South → West**. Если ни одна: `NoPosition` (`NoNavMesh` / `NoUnitFit` / `NoCandidatePosition`), не `Obstacle.Center` и не CoverPoint.

DesiredPosition — снаружи OBB, standoff от выбранной грани. DesiredFacing смотрит в препятствие (`-side.Normal`); это не `Obstacle.SurfaceNormal` и не копия ThreatDirection. UnitContext только физический. Bake не мутируется. Нет Move / Destination / occupancy / CoverScore. Dispatcher: Surface → Surface, Corner → Corner, Obstacle → Obstacle.

**LIBRARY PASS.** Production path не подключён. SCENE/PLAY PASS — отдельный уровень после wiring. **#13.2D.6–.12 FROZEN.**

### #13.2D.6 Opening Solver (**FROZEN**)

Один физический `Opening` остаётся **одной** `ProtectionZone`. Два `OpeningJamb` — геометрические края проёма, не CoverPoint и не отдельные solver-зоны.

```text
ProtectionZoneType.Opening + ThreatDirection + UnitContext + NavContext
        → DesiredPosition + DesiredFacing
```

Четыре runtime-слота: `Left` / `Right` (возле jamb, вне рамы) и `Inside` / `Outside` (в створе проёма по разные стороны плоскости). Не bake-зоны. Не «кто входит первым» и не slice-the-pie.

ThreatDirection отсекает геометрически открытый слот (`Dot` с outward jamb / normal), без правила `East == Left`. Если валидны несколько: **Left → Right → Inside → Outside**. Все невалидны → `NoPosition`, не `OpeningCenter`. Capsule не проходит в ширину проёма → `NoUnitFit`.

`CanStepLeft/Right` ограничивают Left/Right как геометрию. `CanOpen/Close` остаются флагами bake: solver не вызывает OpenDoor/CloseDoor. Fire через проём не появляется. DesiredFacing смотрит в плоскость проёма, не копия ThreatDirection / OpeningAxis. Success → `Hidden` (не #13.2E). Opening не становится Surface-мостом.

**LIBRARY:** EditMode обязателен до Play fixture. Это **не** закрытие `.6`.

**PLAY FIXTURE:** отдельная сцена `Assets/Scenes/Tests/ZonePositionOpeningPlay.unity`. Меню `Tools/Tests/Run Zone Position Opening (Play)`. Не SampleScene. Solver читает bake, не пишет Destination. Отчёт `ZonePositionOpeningPlay_LAST.txt`.

**40-unit:** только после Play fixture PASS. `ExpectedOpeningIntegration` / `ActualOpeningIntegration` в index. 0 solves не дефект solver, если Expected=0.

**FREEZE `.6` (30.08.2026):** EditMode **242/0** + Play fixture **49/0** (`ZonePositionOpeningPlay_LAST.txt`) + 40-unit `Infantry_20260830_185942` PASS. Production Opening **не** wired в AI movement (`ExpectedOpeningIntegration=0`, `OpeningSolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~100 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=5  Reached=5
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0
```

`POSITION Reached=6` при `PositionAcquire=5` — один `POSITION_STATE Reached` у P02 (`SearchEvidence`, C0 dest-only) без `POSITION_ACQUIRE`. Это не Opening solver и не нарушение R-14NAV.2 (`PositionAcquire == NAV.Reached`).

East → Left / West → Right на fixture `ZonePositionOpeningPlay` — геометрия той сцены, **не** глобальное правило solver. `East == Left` запрещено.

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.7 FROZEN.** **#13.2D.8 FROZEN.** **#13.2D.9 FROZEN.** **#13.2D.10 FROZEN.** **#13.2D.11 FROZEN.** **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.7 Window Solver (**FROZEN**)

Window — не новый bake-тип «окно как дверь». Это **Opening + `TacticalTransparent`**: та же проёмная геометрия, pane/frame semantics, исходный Opening metadata сохраняется.

```text
Opening + TacticalTransparent
        → Window
CanFireThrough  ≠  Fire
```

Стекло само по себе не делает Wall окном. Frame блокирует; glass — `TacticalTransparent`, не вторая Opening-зона. Solver читает `CanObserveThrough` / `CanFireThrough` как **capabilities геометрии**, не вызывает Fire / G6 / AimPoint. Те же runtime-слоты Opening: Left / Right / Inside / Outside. Нет `WindowLeftPoint` / `WindowRightPoint`. Dispatcher: Window → Opening-slot path, не Surface / Corner / Obstacle. Success → `Hidden` (не Peek/Exposed; это #13.2E). UnitContext только Capsule / Clearance / Standoff. East≠Left как глобальное правило.

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.7` (30.08.2026):** EditMode **292/0** (Window **50/0**) + Play fixture **60/0** (`ZonePositionWindowPlay_LAST.txt`) + 40-unit `Infantry_20260830_194353` PASS. Production Window **не** wired в AI movement (`ExpectedWindowIntegration=0`, `WindowSolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionWindowPlay.unity`. Меню `Tools/Tests/Run Zone Position Window (Play)`. Не SampleScene. Bake: Window=1, Opening=0, Jambs=2, Surface bridge=0. `ZONE_POSITION_SOLVE=7`, `zoneType=Window`, `canFireThrough=1` в telemetry, Fire/G6/Move/Destination/Occupancy/CoverScore=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~117 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=8  Reached=8
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0
```

`WINDOW zones=0` на арене — нет `TacticalTransparent` pane; gaps остаются Opening. Это не дефект solver.

East → Left / West → Right на fixture `ZonePositionWindowPlay` — геометрия той сцены, **не** глобальное правило solver.

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.8 FROZEN.** **#13.2D.9 FROZEN.** **#13.2D.10 FROZEN.** **#13.2D.11 FROZEN.** **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.8 DesiredFacing (**FROZEN**)

`.1–.7` отвечают «где стоять». `.8` отвечает только:

> **куда этому бойцу ориентироваться из уже выбранной `DesiredPosition`?**

```text
ProtectionZone + ThreatDirection + UnitContext
        → existing DesiredPosition
        → DesiredFacing
```

`DesiredFacing = ThreatDirection` не универсальное правило. `DesiredFacing = Zone.Normal` тоже не общий контракт. Position Solver не запускается повторно. NoPosition → facing отсутствует.

Surface: смотреть из-за защитной поверхности (сторона stance). Corner: через открытый сектор выбранной позиции, не копия baked `CornerFacing`. Obstacle: от выбранной runtime-стороны (`-outward`), не повторный OBB-solve. Opening/Window: слот inside/outside/left/right; capabilities только геометрия. `.8` не вызывает Fire / G6 / AimPoint / Lean / Move.

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.8` (30.08.2026):** EditMode **323/0** (Facing **31/0**) + Play fixture **51/0** (`ZonePositionFacingPlay_LAST.txt`) + 40-unit `Infantry_20260830_204655` PASS. Production Facing **не** wired в AI movement (`ExpectedFacingIntegration=0`, `FacingSolve=0`, `DesiredFacing=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionFacingPlay.unity`. Меню `Tools/Tests/Run Zone Position Facing (Play)`. Не SampleScene. Surface / Corner / Obstacle / Opening / Window Success; `ZONE_POSITION_SOLVE=5`. Move/Fire/G6/Lean=0. Library vs play — семантический parity (нормализация, не ThreatDirection), не byte-exact.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~203 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=10  Reached=10
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`DesiredFacing=0` на арене при `ExpectedFacingIntegration=0` — не FAIL. Arena integration не включалась.

Не полный aim/facing system. Lean / WeaponPose / Aiming — другие слои. **#13.2D.9 FROZEN.**

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.9 FROZEN.** **#13.2D.10 FROZEN.** **#13.2D.11 FROZEN.** **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.9 ExposureMode (**FROZEN**)

`.1–.7` отвечают «где стоять». `.8` — «куда смотреть». `.9` отвечает только:

> **насколько уже выбранная `DesiredPosition` реально открывает бойца при этой ThreatDirection?**

```text
ProtectionZone + DesiredPosition + DesiredFacing
        + ThreatDirection + UnitContext
        → ExposureMode { Hidden, Peek, Exposed }
```

Это runtime classification текущего положения, не «хотим peek» и не тип зоны. `Corner ≠ Peek`. Плохая экспозиция → `Exposed`, позиция не меняется. Репозиционирование — не этот слой.

Hidden: щит геометрии к угрозе. Peek: частичное раскрытие (вдоль стены, открытый сектор, рост выше защиты, facing от стены). Exposed: защиты нет. Пороги — геометрические полосы (`ShieldAlignment` GoodDot/BadDot из #14C), не новые balance constants. UnitContext только capsule/height. Rank / weapon role / CoverScore / mission не входы. `CanFireThrough` не Fire. NavMesh не превращает NoNavMesh в Exposed (`InvalidPosition`).

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.9` (30.08.2026):** EditMode **361/0** (Exposure **38/0**) + Play fixture **20/0** (`ZonePositionExposurePlay_LAST.txt`) + 40-unit `Infantry_20260830_212904` PASS. Production Exposure **не** wired в AI movement (`ExpectedExposureIntegration=0`, `ExposureSolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionExposurePlay.unity`. Меню `Tools/Tests/Run Zone Position Exposure (Play)`. Не SampleScene. Одна Surface + 3 runtime plants Hidden/Peek/Exposed. `ZONE_POSITION_SOLVE=1`, `EXPOSURE_EVALUATION=4`. Move/Fire/G6/Lean=0. Library vs play — семантический parity режимов.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~170 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=5  Reached=5
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
EXPOSURE solves=0 ExpectedExposureIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`ExposureSolve=0` на арене при `ExpectedExposureIntegration=0` — не FAIL. Arena integration не включалась.

Не animation / Lean / Fire. **#13.2D.10 FROZEN.**

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.10 FROZEN.** **#13.2D.11 FROZEN.** **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.10 Runtime suitability of Surface End (**FROZEN**)

`.1` отвечает «где стоять на Surface». `.2` дал runtime-геометрию концов. `.10` отвечает только:

> **пригоден ли конкретный геометрический конец этой Surface для этого бойца прямо сейчас?**

Это расширение Surface Solver, не новый `SurfaceEndSolver : ProtectionZone`. Одна Surface остаётся одной непрерывной зоной. Концы — `Center ± Axis * Width / 2` с тем же inset, что у `.1/.2`. Нет `Edge_Left` / `Edge_Right` / `FreeEnd` / `PeekPoint`. `Surface end ≠ Edge`. End suitability ≠ WallEnd bake record.

```text
End → geometric → Unit fit → Clearance → NavMesh → ThreatDirection
        → valid / invalid + reason
```

Выбор:

```text
Left valid, Right invalid  → Left
Left invalid, Right valid  → Right
оба invalid                → NoPosition
оба valid                  → interior sampling (существующий midpoint), не произвольный конец
```

End suitability и normal Surface sampling не смешиваются: оба конца invalid при валидной середине **не** дают interior. Exposed **не** переключает на другой конец.

ThreatDirection / UnitContext (capsule/clearance) пересчитывают пригодность. Rank / weapon / CoverScore / mission не входы. `Solve()` не пишет лог. Телеметрия `SURFACE_END_EVALUATION`.

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.10` (30.08.2026):** EditMode **400/0** (End suitability **39/0**) + Play fixture **51/0** (`ZonePositionSurfaceEndPlay_LAST.txt`) + 40-unit `Infantry_20260830_215959` PASS. Production **не** wired в AI movement (`ExpectedSurfaceEndIntegration=0`, `SurfaceEndSolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionSurfaceEndPlay.unity`. Меню `Tools/Tests/Run Zone Position Surface End (Play)`. Не SampleScene. Left blocked → Right (`t=3.72`); Right blocked → Left (`t=-3.72`); both clear → interior `t=0` deterministic. Bake WallEnd=0, нет Edge_Left/PeekPoint. `ZONE_POSITION_SOLVE=3`, `SURFACE_END_EVALUATION=6`. Move/Fire/G6/Lean=0. Library vs play — семантический parity.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~227 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=4  Reached=4
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
EXPOSURE solves=0 ExpectedExposureIntegration=0
SURFACE_END solves=0 ExpectedSurfaceEndIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`SurfaceEndSolve=0` на арене при `ExpectedSurfaceEndIntegration=0` — не FAIL. Arena integration не включалась.

Следующий открываемый номер — **#13.2D.12 Event-driven**.

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.11 FROZEN.** **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.11 Shared geometry / cheap solve (**FROZEN**)

`.11` отвечает только за вычислительную архитектуру:

```text
10 бойцов + 1 Surface + 1 ProtectionGeometry
        → 1 shared geometry
        + 10 дешёвых independent runtime solves
```

Не 10 повторных scans и не 10 копий геометрии. Shared geometry: ProtectionGeometry / Surface / Corner / Obstacle / Opening / Window. Individual solve context: ThreatDirection / UnitContext / NavContext / CurrentPosition. `UnitId`, угроза и runtime state не кладутся в shared geometry.

Кешируется **geometry** (`SharedProtectionGeometryView` + `GeometryVersion`). Не кешируется `DesiredPosition` / `DesiredFacing` / `ExposureMode`. ThreatDirection и UnitContext не мутируют snapshot. Порядок Rifleman→LMG→Sniper ≡ reverse. Deterministic. Не Group AI / Formation / Spacing / Rank / Squad / Movement / reservation.

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.11` (30.08.2026):** EditMode **428/0** (Shared geometry **28/0**) + Play fixture **34/0** (`ZonePositionSharedGeometryPlay_LAST.txt`) + 40-unit `Infantry_20260830_222543` PASS. Production **не** wired в AI movement (`ExpectedSharedGeometryIntegration=0`, `SharedGeometrySolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionSharedGeometryPlay.unity`. Меню `Tools/Tests/Run Zone Position Shared Geometry (Play)`. Не SampleScene. 1 Surface + 10 units. `prepareCount=1` `solves=10`. `ZONE_POSITION_SOLVE=10` `SHARED_GEOMETRY=1`. Move/Fire/G6/CoverCandidate=0. Library vs physical — одна подготовка, десять независимых solves.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~238 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=46  Reached=46
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
EXPOSURE solves=0 ExpectedExposureIntegration=0
SURFACE_END solves=0 ExpectedSurfaceEndIntegration=0
SHARED_GEOMETRY solves=0 ExpectedSharedGeometryIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`SharedGeometrySolve=0` на арене при `ExpectedSharedGeometryIntegration=0` — не FAIL. Arena integration не включалась.

Не #16 CQB. Destination от зоны — **#13.2F**. **#13.2D.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.1 FROZEN.** **#13.2F.2 FROZEN.** **#13.2F.3 FROZEN.** **#13.2F.4 FROZEN.**

### #13.2D.12 Event-driven re-solve (**FROZEN**)

`.12` отвечает только **когда** повторять расчёт, не что считать:

```text
ProtectionGeometry + runtime context
        → Zone Position Solver
        → DesiredPosition / DesiredFacing / Exposure
```

Не `Solve()` каждый кадр. Solver остаётся чистой read-only функцией `.0–.11`.

```text
Event source
        → PositionSolveInvalidation
        → scheduler (coalesce)
        → Solve()
```

Две стадии: `ChangeDetected` ≠ `ReSolveRequested`. Score 2.15→2.16 и Δangle < 2° — шум, не solve. Target A→B — да. Attack→Defense / Stay→Reposition — да, без выбора команды и без Move. GeometryVersion и in-place bake-поля (`.11`) делают snapshot устаревшим. Capabilities (CanFireThrough 0→1, CanStepLeft 1→0) — отдельный reason. CurrentPosition invalid — вне envelope 0.35 м от последней world-позиции solve, не 0.001 м. Нет previous result → `InitialSolve`. Несколько reasons за тик → один Solve. 100 notifications ≠ 100 Solve.

Телеметрия: `ZONE_POSITION_RESOLVE_REQUEST` (unit / zoneId / geometryVersion / reasons / coalescedCount / previousSolveId), существующий `ZONE_POSITION_SOLVE`, агрегат `ZONE_POSITION_SOLVE_SUMMARY` (requests / coalescedRequests / actualSolves / skippedNoChange). Solver эти каналы не пишет.

Не Group AI / Formation / 50° #14C / movement / #13.2F.

Четыре ворота: EditMode → Play fixture → 40-unit → Freeze.

**FREEZE `.12` (30.08.2026):** EditMode **468/0** (Event-driven **40/0**) + Play fixture **16/0** (`ZonePositionEventDrivenPlay_LAST.txt`) + 40-unit `Infantry_20260830_231553` PASS. Production **не** wired (`ExpectedEventDrivenIntegration=0`, `EventDrivenSolve=0` — не FAIL). Occupied / DesiredPosition на арене не требуются. Слой **#13.2D.0–.12 завершён.**

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionEventDrivenPlay.unity`. Меню `Tools/Tests/Run Zone Position Event Driven (Play)`. Не SampleScene. 1 Surface + 1 Unit. InitialSolve → 1; Threat / Target / Command → +1 каждый; три изменения в том же tick → +1; minor noise → +0. Итого 5 solves. `ZONE_POSITION_RESOLVE_REQUEST` / `ZONE_POSITION_SOLVE` / `ZONE_POSITION_SOLVE_SUMMARY`. Move/Fire/G6/CoverCandidate=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~221 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=11  Reached=11
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
EXPOSURE solves=0 ExpectedExposureIntegration=0
SURFACE_END solves=0 ExpectedSurfaceEndIntegration=0
SHARED_GEOMETRY solves=0 ExpectedSharedGeometryIntegration=0
EVENT_DRIVEN solves=0 ExpectedEventDrivenIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`EventDrivenSolve=0` на арене при `ExpectedEventDrivenIntegration=0` — не FAIL. Arena integration не включалась.

**#13.2E FROZEN.** **#13.2F.0–.6 FROZEN.** Legacy CoverCandidate снимается только в **#13.2G**.

Не #16 CQB. **#13.2G.0 FROZEN.** **#13.2G.1 не открыт.**

### Автотесты #13.2D (library; SCENE/PLAY — отдельный уровень)

```text
Surface → valid position
same Surface, Enemy East → A; Enemy West → B
same Surface, Sniper → A; LMG → B
left end bad, right end good → right
both ends valid → deterministic choice
both ends invalid → no DesiredPosition
one Obstacle → choose side
CornerPocket → position inside valid sector
zone exists, no usable NavMesh → reject
geometrically valid, capsule doesn't fit → reject
```

Именно runtime несёт ответственность за пригодность. Bake не подменяет эти тесты заранее помеченными Edge.

### #13.2E Hidden / Peek / Exposed (**FROZEN**)

`.9` отвечает: какой ExposureMode у выбранной DesiredPosition. **`.2E` отвечает:** когда юнит фактически в мире, совпадает ли Actual с Expected. Не новый position solver. Не reposition.

```text
Solver: DesiredPosition + DesiredFacing + ExpectedExposureMode
        ↓ юнит реально в этой точке (или нет)
Actual Exposure
        ↓ Expected == Actual  |  mismatch
```

```text
Hidden   — полностью закрыт
Peek     — частично открывается
Exposed  — защита потеряна
```

Corner — свойство зоны. Peek — режим использования. Не смешивать. Surface end ≠ Edge.

**13.2E.1** Position state validation: берёт готовый результат `.9` + ActualPosition / ActualFacing. Hidden vs Exposed и Peek vs Hidden → `EXPOSURE_VALIDATION_MISMATCH`. Reason: `PositionError` / `FacingError` / `ProtectionRayMismatch`. Mismatch **не** меняет DesiredPosition и не пишет Destination / occupancy / reservation.

**13.2E.2** Dynamic end state: тот же геометрический конец Surface — Threat East → Hidden, Threat West → Exposed. Bake не мутируется. Конец не становится Edge.

Телеметрия: `EXPOSURE_VALIDATION` (unit / zoneId / expected / actual / poses / facing / threat / geometryVersion / reason). Validate() лог не пишет.

**FREEZE `.2E` (30.08.2026):** EditMode **497/0** (validation **29/0**) + Play fixture **25/0** (`ZonePositionExposureValidationPlay_LAST.txt`) + 40-unit `Infantry_20260830_234717` PASS. Production **не** wired (`ExpectedExposureValidationIntegration=0`, matches=0 mismatches=0 — не FAIL). Occupied / DesiredPosition на арене не требуются.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZonePositionExposureValidationPlay.unity`. Меню `Tools/Tests/Run Zone Position Exposure Validation (Play)`. Не SampleScene. 1 Surface + 1 unit + 1 threat. A Hidden=Hidden PASS; B Hidden vs Exposed MISMATCH; C threat change → Actual recalculated; DesiredPosition frozen. Move/Destination/Reservation/Occupancy/CoverScore/Fire/G6=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~225 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=8  Reached=8
OPENING zones=39 solves=0 ExpectedOpeningIntegration=0
WINDOW zones=0 solves=0 ExpectedWindowIntegration=0
FACING solves=0 ExpectedFacingIntegration=0
EXPOSURE solves=0 ExpectedExposureIntegration=0
SURFACE_END solves=0 ExpectedSurfaceEndIntegration=0
SHARED_GEOMETRY solves=0 ExpectedSharedGeometryIntegration=0
EVENT_DRIVEN solves=0 ExpectedEventDrivenIntegration=0
EXPOSURE_VALIDATION matches=0 mismatches=0 ExpectedExposureValidationIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DesiredFacing=0
```

`EXPOSURE_VALIDATION=0` на арене при `ExpectedExposureValidationIntegration=0` — не FAIL. Arena integration не включалась.

**#13.2E FROZEN.** **#13.2F.0–.6 FROZEN.** Контракты #14 не переписываются. Legacy CoverCandidate снимается только в **#13.2G**.

Не #16 CQB. **#13.2G.0 FROZEN.** **#13.2G.1 не открыт.**

### #13.2F Zone → Tactical Integration

```text
ProtectionZone → DesiredPosition → Destination → #14 → Arrival → Acquired → Occupied
```

#13 и #14 **не reopen**. Меняется **источник destination**, не Stay / Reposition / Emergency / CoverScore / movement algorithm.

```text
старый вход: 16 baked points / C0 / MissionDestination
новый вход:  runtime DesiredPosition from zone
```

Запреты на всём #13.2F: CoverScore как новый source; fixed 16 points; C0 как tactical position; CoverCandidate как новый production source; новая reservation-формула заранее; новый movement algorithm. CoverScore может остаться **поверх** результата. Arrival ≠ Acquired ≠ Occupied.

#### #13.2F.0 Integration contract + adapter (**FROZEN**)

Adapter `ZonePositionResult → ZoneTacticalDestination`. Это payload, не MOVE_REQUEST.

```text
Success + HasDesiredPosition → Ready
  Destination == DesiredPosition
  source = ZoneDesiredPosition
Rejected / NoDesiredPosition | NoZone
  Destination = zero
  не C0, не MissionPoint, не CoverCandidate
Adapt() не пишет лог, не Bump, не ConfirmAcquire, не Move, не Occupy
```

Телеметрия: `ZONE_TACTICAL_DESTINATION` (unit / zoneId / desiredPosition / destination / destinationSource / destinationVersion / arrival=none / acquired=0 / occupied=0). На `.0` arrival/acquired/occupied всегда none/0.

**FREEZE `.2F.0` (31.08.2026):** EditMode **529/0** (adapter **32/0**) + Play fixture **16/0** (`ZoneTacticalDestinationPlay_LAST.txt`) + 40-unit `Infantry_20260831_001443` PASS. Production **не** wired (`ExpectedZoneTacticalIntegration=0`, ready=0 rejected=0 — не FAIL). DummyC0 на арене остаётся: legacy #13 ещё production path.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneTacticalDestinationPlay.unity`. Меню `Tools/Tests/Run Zone Tactical Destination (Play)`. Не SampleScene. Origin **10100**. A Ready dest==desired source=ZoneDesiredPosition, не center, не C0. B Rejected, Destination=zero, не C0. C два независимых DesiredPosition; token version не Bump; Move/Fire/G6/CoverCandidate=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~231 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=11  Reached=11
ZONE_TACTICAL ready=0 rejected=0 ExpectedZoneTacticalIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1513
```

`ZONE_TACTICAL=0` на арене при `ExpectedZoneTacticalIntegration=0` — не FAIL. Adapter не вызывается из production.

**FREEZE `.2F.0` остаётся.** Issuer — **#13.2F.1**.

#### #13.2F.1 DesiredPosition → Destination → #14 (**FROZEN**)

Issuer `ZoneTacticalDestination → TacticalNavigationExecutor`. Тот же #14 executor / route / arrival / NavMesh. Не новый mover.

```text
Ready → Tick(#14) → MOVE_REQUEST destinationSource=ZoneDesiredPosition
        Destination == DesiredPosition
        DestinationVersion bump (R-14NAV.2)
Rejected / NoDesiredPosition | NoZone
        нет MOVE_REQUEST
        Destination = zero
        не C0, не MissionDestination
```

Attack / Move / RTS без bind остаются mission path. `.1` не включает solver и не решает, когда Solve(). Occupied не меняется. Reservation не открыта.

Телеметрия: `ZONE_TACTICAL_DESTINATION` + `MOVE_REQUEST` (`zoneId` / `desiredPosition` / `destination` / `destinationSource` / `destinationVersion`). Cover identity для zone dest = `ZoneDesiredPosition`, не C0.

**FREEZE `.2F.1` (31.08.2026):** EditMode **547/0** (issuer **18/0**) + Play fixture **21/0** (`ZoneTacticalMovementPlay_LAST.txt`) + 40-unit `Infantry_20260831_004441` PASS. Fixture Expected=1 Actual=1 (walk + Reached). Арена **ExpectedZoneTacticalIntegration=0**: Attack не переключён на zone destination. DummyC0 остаётся. Occupied=0.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneTacticalMovementPlay.unity`. Меню `Tools/Tests/Run Zone Tactical Movement (Play)`. Не SampleScene. Origin **10200**. NavMesh + existing #14. A Ready dest==desired source=ZoneDesiredPosition, version bump, Reached, Occupied=0, MOVE_REQUEST source=ZoneDesiredPosition. B Rejected dest=zero, не C0, не Move. Fire/G6/CoverCandidate/Solve=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~252 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=1  Reached=1
ZONE_TACTICAL ready=0 rejected=0 requests=0 ExpectedZoneTacticalIntegration=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1476
```

`ZONE_TACTICAL=0` на арене при `ExpectedZoneTacticalIntegration=0` — не FAIL. Arena Attack не bind'ится на zone destination (чтобы не сменить все Attack на zone).

#### #13.2F.2 Reservation Semantics (**FROZEN**)

`DesiredPosition` — куда хочет встать unit. `Reservation` — какой runtime-участок временно защитить от конфликта. Они связаны, не идентичны.

```text
Surface S01
→ DesiredPosition + unit footprint + radius
→ ReservationBoard Grant / Deny
```

Не `Reserve(вся Surface)`. Не `SurfaceSlot_01…16`. Не `CandidateId`. Solver остаётся чистой функцией: `Solve()` не Grant и не меняет occupancy.

```text
Ready request → Granted + ReservationId + ZoneId + GeometryVersion + DestinationVersion + footprint
NoDesiredPosition / invalid → Denied, dest не изобретается
overlap same zone → first sequence wins; второй DeniedOverlap
non-overlap same Surface → оба Granted
разные ZoneId → не конфликтуют
```

Arbitration: sequence, затем UnitId (детерминированно, не random). Invalidation: GeometryVersion, DestinationVersion, death, command, path invalid, timeout. Не каждый шаг 0.01 м. Lifecycle Reserved → Approaching → Acquired → Occupied — только на zone-board; **CoverOccupancyBoard не пишется**. Occupied side effects нет. CoverScore / Move / Destination не создаются.

**FREEZE `.2F.2` (31.08.2026):** EditMode **582/0** (reservation **35/0**) + Play fixture **17/0** (`ZoneReservationPlay_LAST.txt`) + 40-unit `Infantry_20260831_010919` PASS. Fixture Expected=1 Actual=1 (left/center/right Granted; same-center один DeniedOverlap). Арена **ExpectedZoneReservationIntegration=0**: `ZONE_RESERVATION granted=0` не FAIL. DummyC0 остаётся. Occupied=0.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneReservationPlay.unity`. Меню `Tools/Tests/Run Zone Reservation (Play)`. Не SampleScene. Origin **10300**. 1 Surface 10 м + 3 unit. A left/center/right все Granted, не 16 слотов. B same center: один Granted, один Denied. Solver DesiredPosition не меняется. Нет Move / Destination bump / Fire / G6 / CoverCandidate. Occupied=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~266 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=9  Reached=9
ZONE_TACTICAL ready=0 rejected=0 ExpectedZoneTacticalIntegration=0
ZONE_RESERVATION granted=0 denied=0 ExpectedZoneReservationIntegration=0 Actual=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1459
```

`ZONE_RESERVATION=0` на арене при `ExpectedZoneReservationIntegration=0` — не FAIL. Production Attack не вызывает `ZoneReservationBoard`.

#### #13.2F.3 Multiple Units on one Surface (**FROZEN**)

Несколько бойцов на одной непрерывной Surface не должны сходиться в центр. `.2` отвечает «можно ли занять этот участок?»; `.3` — «как распределить конфликтующие индивидуальные позиции». Это **не** Group AI / Formation / #16.

```text
P01 → Solve → Position A → Reserve A → Granted
P02 → Solve → Position A → Reserve A → DeniedOverlap
P02 → PositionExclusion → Solve SAME Surface → Position B → Reserve B → Granted
```

Четыре сущности разделены: `DesiredPosition` ≠ `ReservationFootprint` ≠ `AlternativePosition` ≠ `Occupied`. `.3` не превращает Reservation в Occupancy.

SurfaceSolver остаётся индивидуальным. Reservation Board сообщает conflict. `ZoneSurfaceDistribution` запрашивает альтернативу и снова вызывает individual solve. Контракт `.11` (одна shared geometry + много independent solves) сохраняется.

`PositionExclusion { zoneId, reservedFootprint(s) }` — runtime input, не occupancy: не предлагай позицию, пересекающуюся с активными reservations. Surface остаётся одной зоной, не Slot0…SlotN.

Spacing только из уже существующих `unit footprint / reservation radius / clearance`. Нет тактического «2.0 м потому что красиво». Нет места → `NoPosition` + `NoSpaceOnSurface` / `DeniedNoSpace`, не C0, не MissionDestination, не reuse чужой reservation.

Arbitration: `sequence → UnitId`, детерминированно. Порядок входного списка не меняет итог. Own reservation не конфликтует с собой. Release → reuse. `GeometryVersion` / `DestinationVersion` как в `.2`.

**FREEZE `.2F.3` (31.08.2026):** EditMode **623/0** (distribution **41/0**) + Play fixture **21/0** (`ZoneSurfaceDistributionPlay_LAST.txt`) + 40-unit `Infantry_20260831_104319` PASS. Fixture: A 3 granted distinct non-overlap; B preferred then alternative; C N>capacity `NoSpaceOnSurface` / `DeniedNoSpace`, не C0. Арена **ExpectedSurfaceDistributionIntegration=0**: `SURFACE_DISTRIBUTION granted=0` не FAIL. DummyC0 остаётся. Occupied=0.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneSurfaceDistributionPlay.unity`. Меню `Tools/Tests/Run Zone Surface Distribution (Play)`. Не SampleScene. Origin **10400**. 1 Surface, 3–5 units, NavMesh ground, один ThreatDirection. A — 3 granted, distinct, non-overlap. B — preferred then alternative. C — N > capacity → `NoSpaceOnSurface`, не C0. Нет Move / Fire / G6 / CoverCandidate / occupancy mutation.

Телеметрия: `SURFACE_DISTRIBUTION` (zone / unit / attempt / preferredPosition / exclusions / selectedPosition / reservation / reason) и `SURFACE_DISTRIBUTION_SUMMARY` (zone / units / granted / denied / capacity).

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~190 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=5  Reached=5
ZONE_TACTICAL ready=0 rejected=0 ExpectedZoneTacticalIntegration=0
ZONE_RESERVATION granted=0 denied=0 ExpectedZoneReservationIntegration=0 Actual=0
SURFACE_DISTRIBUTION granted=0 denied=0 alternative=0 noSpace=0 ExpectedSurfaceDistributionIntegration=0 Actual=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1499
```

`SURFACE_DISTRIBUTION=0` на арене при `ExpectedSurfaceDistributionIntegration=0` — не FAIL. Production Attack не вызывает `ZoneSurfaceDistribution`.

Запреты `.3`: Formation / Leader / Squad roles / Column / Line / Wedge / CQB / commander / weapon doctrine / Rank / «раскидать всех равномерно по стене» если это не следует из geometry+reservation.

**FREEZE `.2F.3` остаётся.** Occupancy lifecycle — **#13.2F.4 FROZEN**.

#### #13.2F.4 Arrival / Acquired / Occupied (**FROZEN**)

Связывает уже готовые слои в один жизненный цикл **реального zone-derived destination**. Semantics слоёв не меняются. Не Group AI / Formation / #16. Не CoverScore redesign. #14 остаётся executor.

```text
DesiredPosition
→ ZoneTacticalDestination
→ Reservation Granted
→ MOVE_REQUEST
→ Path
→ POSITION_ACQUIRE
→ Reached
→ Acquired
→ Occupancy Confirm
→ Occupied
```

Состояния не синонимы:

```text
Reserved → Approaching → Reached → Acquired → Occupied
Reached ≠ Acquired ≠ Occupied
```

`Reached` — navigation/arrival факт. `Acquired` — тактическое принятие результата при актуальном `DestinationVersion`. `Occupied` — подтверждение occupancy board (`TryConfirmOccupied` внутри reserved footprint), не Reached. CoverOccupancyBoard / CandidateId не пишутся. `CurrentTacticalPosition.Occupied` не меняется этим номером.

Reservation **до** MOVE_REQUEST. Denied → нет zone movement, не C0. Stale destination / GeometryVersion invalidation: старый arrival не Acquired. Occupancy reject → Acquired может остаться, Occupied=0 + явная причина. Release (death / command / destination / geometry) снимает reservation и Occupied, не сбрасывая весь AI state.

Телеметрия: `ZONE_POSITION_LIFECYCLE` (zone / unit / reservation / destinationVersion / desiredPosition / destination / reserved / approaching / reached / acquired / occupied / failureReason). Индекс: `ZONE_LIFECYCLE` + `ExpectedZoneLifecycleIntegration` (арена default **0**).

**FREEZE `.2F.4` (31.08.2026):** EditMode **667/0** (lifecycle **44/0**) + Play fixture **28/0** (`ZoneTacticalLifecyclePlay_LAST.txt`) + 40-unit `Infantry_20260831_115709` PASS. Fixture: A Reserve→Move→Reached→Acquired→Occupied (порядок); B P01 granted+move, P02 denied, не C0; C occupancy denied, Occupied=0, Acquired kept. Арена **ExpectedZoneLifecycleIntegration=0**: `ZONE_LIFECYCLE reached=0 acquired=0 occupied=0` не FAIL. DummyC0 остаётся. Occupied=0.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneTacticalLifecyclePlay.unity`. Меню `Tools/Tests/Run Zone Tactical Lifecycle (Play)`. Не SampleScene. Origin **10500**. 1 Surface, 2 units, NavMesh, reservation board, #14 executor. A — P01 Desired A → Reserve → Move → Reached → Acquired → Occupied (порядок наблюдаем). B — P01 и P02 хотят A: P01 reservation+move, P02 denied, не C0. C — Reached → Acquired → occupancy denied → Occupied=0 + причина. `ZONE_POSITION_LIFECYCLE=19`. Fire/G6/CoverCandidate=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~99 с):

```text
GATE NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=6  Reached=6
ZONE_TACTICAL ready=0 rejected=0 ExpectedZoneTacticalIntegration=0
ZONE_RESERVATION granted=0 denied=0 ExpectedZoneReservationIntegration=0 Actual=0
SURFACE_DISTRIBUTION granted=0 denied=0 alternative=0 noSpace=0 ExpectedSurfaceDistributionIntegration=0 Actual=0
ZONE_LIFECYCLE reached=0 acquired=0 occupied=0 failures=0 ExpectedZoneLifecycleIntegration=0 Actual=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1491
```

`ZONE_LIFECYCLE=0` на арене при `ExpectedZoneLifecycleIntegration=0` — не FAIL. Production Attack не вызывает `ZonePositionLifecycle`.

**FREEZE `.2F.4` остаётся.** Failure / fallback — **#13.2F.5 FROZEN**.

#### #13.2F.5 Failure / Fallback (**FROZEN**)

Все неудачные ветки зональной цепочки заканчиваются явно. Failure ≠ Fallback. Unknown failure запрещён.

```text
Zone path failed
        ↓
explicit failure
        ↓
явно определённый fallback, если он разрешён
        ↓
НИКОГДА silent C0
```

Классификация (не сводить к `NoPosition`):

```text
NoZone
NoDesiredPosition
ReservationDenied
DestinationInvalid
PathInvalid
PathCancelled
ArrivalFailed
AcquireFailed
OccupancyRejected
GeometryStale
DestinationStale
```

`FallbackPolicy`: `None` / `MissionDestination` / `LegacyCoverCandidate` / `Stop`. Для zone tactical request по умолчанию **None**. Legacy Attack может остаться на MissionDestination. Zone request **не** превращается в legacy path автоматически.

`ZoneTacticalExecutionResult`: Status / FailureReason / Fallback / ZoneId / DesiredPosition / Destination / ReservationId. OccupancyRejected сохраняет Reached + Acquired, Occupied=0.

Телеметрия: `ZONE_TACTICAL_FAILURE` (reason ≠ Unknown, fallbackAllowed, fallbackUsed) и `ZONE_TACTICAL_FALLBACK`. Индекс: `ZONE_FAILURE` + `C0 LegacyMissionDestination / ZoneFallback / ExplicitRequestedFallback / Unknown` + `ExpectedZoneFailureIntegration` / `ExpectedZoneFallbackPolicy` (арена default **0**). DummyC0 с CoverDestination классифицируется как LegacyMissionDestination.

**FREEZE `.2F.5` (31.08.2026):** EditMode **708/0** (failure **41/0**) + Play fixture **31/0** (`ZoneTacticalFailurePlay_LAST.txt`) + 40-unit `Infantry_20260831_143538` PASS. Fixture: NoZone / NoDesired / ReservationDenied / PathInvalid / DestChanged / OccupancyRejected — все без C0; OccupancyRejected хранит Acquired. Арена **ExpectedZoneFailureIntegration=0**: `ZONE_FAILURE failures=0 unknown=0` не FAIL. DummyC0 классифицирован `LegacyMissionDestination`. `ZoneFallback=0` `Unknown=0`. Production Attack не вызывает failure coordinator.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneTacticalFailurePlay.unity`. Меню `Tools/Tests/Run Zone Tactical Failure (Play)`. Не SampleScene. Origin **10600**. Сценарии: NoZone, NoDesiredPosition, ReservationDenied, PathInvalid, DestinationChanged, OccupancyRejected. Zone + None → C0=0. `ZONE_TACTICAL_FAILURE=6`. Fire/G6=0.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~94 с):

```text
GATE vis1+NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV PositionAcquire=2  Reached=2
ZONE_FAILURE failures=0 unknown=0 ExpectedZoneFailureIntegration=0 Actual=0
C0 LegacyMissionDestination=1446 ZoneFallback=0 ExplicitRequestedFallback=0 Unknown=0
ZONE_POSITION_SOLVE=0  Occupied=0  DesiredPosition=0  DummyC0=1446
```

`ZONE_FAILURE=0` на арене при `ExpectedZoneFailureIntegration=0` — не FAIL. Агрегат `GATE NoVisibleTarget=1` у P06 `visibleNow=0` — не vis1-контракт. Production Attack не bind.

**FREEZE `.2F.5` остаётся.** Final tactical integration — **#13.2F.6 FROZEN**.

#### #13.2F.6 Final Tactical Integration (**FROZEN**)

Впервые zone path работает в production-арене. Legacy CoverCandidate не удаляется — это **#13.2G**.

```text
ProtectionZone
→ ZonePositionSolver
→ DesiredPosition
→ DesiredFacing
→ Exposure
→ ZoneTacticalDestination
→ Reservation
→ #14
→ Reached
→ Acquired
→ Occupied
```

```text
legacy C0  ≠  zone destination
```

**Eligibility:** Attack / Defense + `TacticalWorld.EnableZoneTacticalIntegration` + UseCover. Search / Retreat / Flee / RTS Move остаются legacy. Zone request не смешивается с legacy request.

**Invariant:** для zone-integrated unit `DesiredPosition == Destination`, `source=ZoneDesiredPosition`. Контракт читается с `ZONE_POSITION_LIFECYCLE`, не с overlay `MOVE_REQUEST` (там destination может быть in-flight Search/Mission). Zone + `FallbackPolicy=None` → destination zero, никогда silent C0. Failure explicit (`ZONE_TACTICAL_FAILURE`). `Reached >= Acquired >= Occupied` — равенство не требуется.

Арена: `ExpectedZoneTacticalIntegration=1`, `ExpectedZoneReservationIntegration=1`, `ExpectedZoneLifecycleIntegration=1`. Нули больше не «ещё не bind». `ExpectedZoneFailureIntegration` остаётся 0: failure на арене допустим, если reason ≠ Unknown и не C0.

Индекс: `ZONE_LIFECYCLE` (solves / destinations / reservations / moves / reached / acquired / occupied / failures / fallbacks) + `ZONE_REQUEST zone= legacy=` + `C0 ZoneIntegrated` (должен быть 0).

Не оцениваем kill/death, RPM, formation, CQB. Occupied на арене — факт цепочки, не #16 spacing.

**FREEZE `.2F.6` (31.08.2026):** EditMode **725/0** (integration **17/0**) + Play fixture **38/0** (`ZoneTacticalLifecyclePlay_LAST.txt`) + 40-unit `Infantry_20260831_155802` PASS. Fixture A/B/C + D (3 units, real solver, dest==desired, Occupied, NoC0). Арена Expected Tactical/Reservation/Lifecycle=1 Actual=1. `ZONE_POSITION_LIFECYCLE` dest==desired **9864/9864**. DummyC0=101 — Search/RTS `LegacyMissionDestination`, не zone. `Infantry_20260831_155519` — Play fixture leak, не 40-unit.

**PLAY FIXTURE:** сцена `Assets/Scenes/Tests/ZoneTacticalLifecyclePlay.unity`. Меню `Tools/Tests/Run Zone Tactical Lifecycle (Play)`. Не SampleScene. Origin **10500**. Сценарии A/B/C (F.4) + D: 3 units, real solver, distinct dest, source=Zone, Occupied, C0=0. Stamp `2026-08-31 15:55:21`. `ZONE_POSITION_LIFECYCLE=30 occupiedA=1`.

40-unit baseline (`CombatTestArena_150x50`, Player=10 Enemy=10 Neutral=20, ~207 с):

```text
SPAWN Player=10 Enemy=10 Neutral=20
ZONE_TACTICAL Expected=1 Actual=1 destinations=1791 reached=53
ZONE_RESERVATION Expected=1 Actual=1 granted=1791
ZONE_LIFECYCLE Expected=1 Actual=1 solves=3669 destinations=1791 reservations=1791 moves=1791 reached=53 acquired=53 occupied=15 fallbacks=0
ZONE_REQUEST zone=3669 legacy=101
ZONE_FAILURE failures=1878 unknown=0 noDesired=1878 fallbacks=0 Expected=0 Actual=0
C0 LegacyMissionDestination=101 ZoneFallback=0 ExplicitRequestedFallback=0 Unknown=0 ZoneIntegrated=0
GATE vis1+NoVisibleTarget=0  NoWeapon=0
KEEP + none = 0
HigherScore + none = 0
GATE visibleNow=1 + NoContact = 0
LOF Unknown=0  WorldGeometry=0  SampleSceneGeometry=0  MaskError=0
NAV Reached=15  PositionAcquire=12  (legacy acquire; zone acquired=53)
DummyC0=101 DestOnly=101
```

**FREEZE `.2F.6` остаётся.** Inventory leftover Cover path — **#13.2G.0 FROZEN**. **#13.2G.1 не открыт**.

#### #13.2G.0 Inventory / Ownership (**FROZEN**)

Не удаление. Полная карта: кто ещё читает CoverCandidate / C0 / point-path, для какой команды, какой статус.

```text
Attack      → Zone     KEEP_PRODUCTION     ZoneTacticalIntegration
Defense     → Zone     KEEP_PRODUCTION     ZoneTacticalIntegration
Search      → Legacy   MIGRATE_LATER       UnitAISearchHandler
Retreat     → Legacy   MIGRATE_LATER       UnitAIRetreatHandler
Flee        → Legacy   MIGRATE_LATER       UnitAIFleeHandler
RTS         → Legacy   KEEP_PRODUCTION     UnitClickToMove (не CoverCandidate, не ZoneSolver)
```

`TacticalCoverOverlay` всё ещё крутится на Attack/Defense (Stay/Reposition, dest не пишет) — **MIGRATE_LATER**, это **#13.2G.1**, не баг `.0`. CoverScore / occupancy board / peek / bake / EmergencyCover / CoverClassifier / CoverCandidateGenerator — **KEEP_PRODUCTION**. Search/Retreat/Flee — **MIGRATE_LATER**. Test smokes — **TEST_ONLY**. **REMOVE пуст.** CoverPoint как тип не существует: legacy point = `CoverCandidate`.

C0: ZoneIntegrated запрещён. LegacyIntegrated допустим. Producers: DummyC0 diagnostic, COVER_DESTINATION label, MissionPoint/SearchEvidence MOVE_REQUEST, ClickToMove, failure fallback (zone policy None не создаёт). Каталог: `CoverPathOwnership.C0Sites` / `CandidateSites`.

Телеметрия: `ZONE_COVER_USE` / `LEGACY_COVER_USE` + индекс `COVER_PATH_MAP` / `COVER_PATH`. Boundary: `ZonePositionSolver` не принимает CoverCandidate; `ZoneTacticalDestination` без CandidateId; legacy Search не вызывает solver.

**FREEZE `.2G.0` (31.08.2026):** EditMode `CoverPathOwnershipTests` **20/0** (контракт **745/0**) + Play `CoverPathInventoryPlay` **15/0** stamp **2026-08-31 16:54:46** + 40-unit `Infantry_20260831_170242` PASS (10/10/20, ~124 с). `COVER_PATH` zoneAttack=78 zoneDefense=0 legacySearch=69. Attack никогда LEGACY; Search никогда ZONE. Retreat/Flee/RTS на арене 0 — маршрут Play. C0 ZoneIntegrated=0. DummyC0=74 LegacyMissionDestination. GATE vis1+NoVisibleTarget=0; NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0. `ZONE_POSITION_LIFECYCLE` dest==desired **4774/4774**. Expected CoverPathInventory=1 Actual=1. PositionAcquire=7 NAV Reached=8 — known split, не FAIL `.0`. `Infantry_20260831_165442` — leak Play-фикстуры, не арена.

**Не удалять** CoverCandidate / C0 / Search / Retreat / Flee / RTS.

**#13.2G.1 не открыт.**

### #13.2G Legacy Cover Removal

Обязательный этап, не косметика. После миграции и интеграционных тестов из **production** убрать:

```text
point-based scene CoverCandidate bake
старый runtime point generator как путь сцены
production path «16 фиксированных points»
дублирующий geometry scan
неиспользуемые bridges двух систем
```

Временно оставить regression / migration / editor diagnostics с явной пометкой **LEGACY_TEST_ONLY**. Не оставлять две канонические системы. Не улучшать старый `#13`, пока он жив как compatibility.

Не удалять: ProtectionGeometry, BakedProtectionZoneSource, Zone Position Solver, #14, occupancy board, lean, ThreatDirection, Readiness.

После #13.2G — freeze **#14B** и **#14C** (код уже жив; проверять уже на зональной системе). Затем **#15A** (weapon profile работает с Zone + runtime positions, не с CoverPoint #17), **#15B** (один AI, разная competence выбора места/facing/exposure), **#16** (группа распределяется по Surface; CQB читает Opening + jambs + CornerPocket + ThreatDirection).

---

# ЧАСТЬ E. ГОТОВНОСТЬ И НАПРАВЛЕНИЕ УГРОЗЫ

## E.1 Readiness (#14B OPEN, не FROZEN)

Независимая ось. Не поза. Не G6. Не задача AI.

```text
NotReady / Patrol / LowReady / HighReady / PreAim / Aim
```

Это **уровни**, не обязательный линейный workflow. `ReadinessState.Aim ≠ G6.Aim ≠ WeaponPose.Aiming`. **Aim ≠ Fire.** `RequestsFire == false` всегда.

Начальное спокойное: Recruit → NotReady; Soldier+ → Patrol.

Стимулы: HostileVisible, GunshotHeard, CombatActivity, HostileLost / CombatActivityExpired.

```text
Gunshot
 ├─ Perception / AI  → Search (Defense/Attack)
 └─ Readiness        → LowReady (Recruit/Soldier) или HighReady (Corporal+)
```

Звук **не** ставит Aim и не Fire.

```text
любое спокойное / промежуточное
            ↓ HostileVisible
           Aim
```

Прямые переходы разрешены (Patrol→Aim). Промежуточные `CurrentState` не посещаются. Разница рангов — **скорость**, не отдельный AI.

Приоритет: HostileVisible > CombatActivity (hold) > GunshotHeard > Calm.

Decay вниз по одному rung: Aim → PreAim → HeardThreatState → CalmState. Запрещено Aim→Patrol одним шагом. Прототип hold (не freeze): Aim ~6 с, PreAim ~4 с, Low/HighReady ~10 с; полный Aim→Calm порядка **15–25 с**. Instant-тесты 14B.0–14B.3: hold 1 с.

14B.2: Readiness → pose request → существующий CombatReadiness / ReadyHands. Hold не ломает intent. Engage не создаёт второй Auto поверх Readiness.

**ArmFatigue** (14B.6 ✅): 0..1, не ReadinessState. Load под нагрузкой / огнём, recovery без нагрузки. Влияет: AimTime ↑, RecoilControl ↓, TurnToTargetTime ↑ (и RecoilRecovery ↓ в 14B.7). Не двигает Readiness / G6 / RoE / Cover / Movement. Instant 14B.0–14B.5: load=0. Пороги лога 0.25 / 0.50 / 0.75. Rank load multipliers сейчас **1**.

14B.7 ✅: Perception → Readiness → ArmFatigue → боевые AimTime/Turn/Recoil. Новой механики нет.

Приёмка слоя: EditMode **252/0**, Play `Readiness_LAST.txt` **90/0**. #14B **не FROZEN**; freeze — после #13.2G, уже на зональной системе. #15 не открывать.

## E.2 Threat Direction Knowledge (#14C OPEN, не FROZEN)

Вопрос: **в каком направлении относительно меня, скорее всего, угроза?** Не точная позиция врага.

Состояния: None / Expected / Known / Stale.  
Источники: Visual LastKnown > Sound > AllyReport > InitialEstimate.

Снимок: Direction (XZ), Compass N…NW (**+Z = North, +X = East**), Confidence, Uncertainty°, Age, Source, State.

Прототип (не freeze): Expected **0.5 / 45°**; Visual **0.9 / 15°**; Sound **0.7 / 30°**; Report **0.6 / 35°**. Visual stale→Expected **8 с**. Sound Known→Stale **4 с**, Stale→Expected **4 с**. Expected **не** истекает до конца сессии.

Expected один раз при старте боя: `Normalize(EnemySpawnCenter − OwnSpawnCenter)` из существующих `CombatTestSpawnMarker` / точек спавнера. Новые scene objects не создавать. Neutral без Expected. Player и Enemy получают противоположные направления.

Обновление **по событиям** (Spawn, HostileVisible, HostileLost, Gunshot, AllyReport, Expiry), не polling.

Потребители (не CoverScore, не Move):

| Подэтап | Что |
|---------|-----|
| 14C.1 | overlay ориентации: стена между юнитом и угрозой = bonus; facing в центр сектора; deadband **12°** |
| 14C.2 | confidence/uncertainty масштабируют вес cover/facing |
| 14C.3 | `TacticalPositionPreference` поверх CoverScore; Occupied Stay Committed |
| 14C.4 | SignificantChange (≥ **50°** и conf ≥ **0.4**) → facing + CoverThreatFit; Occupied не сбрасывается; fatigue замедляет turn |
| 14C.5 | FaceOnly / Stay / RepositionAllowed. Δangle < **80°** или conf < **0.75** → FaceOnly. Fit Poor + лучший Good → RepositionAllowed. Occupied не снимается без флага. #13 исполняет только по флагу |

#14C по смыслу завершён (knowledge + overlay-потребители #13). **Не FROZEN.** Канон потребления после миграции:

```text
Perception / Sound / Report → ThreatDirection → #13.2D Zone Position Solver
```

не `ThreatDirection → CoverScore`. Freeze — после #13.2G. #13/#14 не reopen. #15 не открывать.

---

# ЧАСТЬ F. РАНГИ И ОРУЖИЕ

## F.1 Пять рангов

Не тактическая должность. Пресет навыков `UnitCombatRankDefinition` → `UnitCombatStats`. Ассеты: `Assets/GameData/Combat/Ranks/Rank_*.asset`.

Цикл: **Recruit → Soldier → Corporal → Veteran → Elite**.

| Asset | DisplayName | Marksmanship | Handling | Recoil Control | Реакция, с | Скан, с |
|-------|-------------|-------------:|---------:|---------------:|-----------:|--------:|
| Rank_Recruit | Recruit | 35 | 40 | 35 | 0.38–0.65 | 0.65–0.90 |
| Rank_Soldier | Soldier | 50 | 50 | 50 | 0.32–0.50 | 0.45–0.60 |
| Rank_Veteran | **Corporal** | 58 | 56 | 58 | 0.27–0.40 | 0.28–0.42 |
| Rank_Specialist | **Veteran** | 61 | 68 | 60 | 0.23–0.32 | 0.22–0.35 |
| Rank_Elite | Elite | 65 | 63 | 66 | 0.20–0.26 | 0.16–0.28 |

Шкала 0–100, **50 = нейтральные множители**. Marksmanship → θ ×1.25…×0.75. Handling → AimTime ×1.25…×0.75. Recoil Control → накопление ×0.8…×1.2 и обратное восстановление.

`UnitIndividualTraits`: ±10% к навыкам на сессию, не сохраняется. Внешность головы — `HeadAppearanceRankTable`.

Ранг **не** меняет RoE, CombatIntent, состояние AI, класс оружия. На арене 150×50 combat-спавн (Player/Enemy) назначает ранг **циклически** по слоту: Recruit → Soldier → Corporal → Veteran → Elite (`UnitCombatRankCycle.ArenaCombatRankSlot`). Neutral не трогает combat rank. Не Random: 10+10 пинов дают по 4 каждого ранга.

Поведенческий слой (позиция, CQB, экспозиция) — **#15B FROZEN**. **#16.0 FROZEN.** Один AI, разный competence. Не пять AI.

## F.2 Три дальности (не смешивать)

| Понятие | Смысл |
|---------|--------|
| Обзор / hitscan | куда видит и куда луч: глаз 150, оптика до 300 |
| EffectiveRange (E) | падение урона; за 2E урон 0; **не запрет** |
| WorkingRange | дисциплина очереди, не потолок зрения |

## F.3 Классы и WorkingRange

| Класс | Примеры | Профиль дисциплины | WorkingRange |
|-------|---------|--------------------|-------------:|
| Pistol / SMG | — | CQB | 150 |
| Shotgun | Benelli M4 | Shotgun | 50 |
| Rifle | M4, AK-74, AK-47, M16 | Assault | 200 |
| LMG | M249, PKM, RPK | LMG | 220 |
| SniperRifle | SVD, Mosin, MK12 | Marksman/Sniper | 250–300 |
| HMG | M2 | Heavy | 300 |
| AGL | MK19 | Grenade | 300 |

Balance-kind задаёт кривые θ / AimTime / auto-spread по метрам (CqbShort, ShotgunCqb, Carbine, Intermediate545, Dmr, Support762, …). Ствол вне роли не запрещён.

На арене 150×50 (~140 м между дворами): Benelli — CQB комнаты; M4/AK — коридор; PKM/M249 — center knot; SVD/Mosin/MK12 — дальние маркеры; MK19/M2 — открытые участки.

AI выбор ствола «под дистанцию» как доктрина — **#15A, не открыт**. #12 даёт только маленький suitability-нюдж.

## F.4 Дизайн #15 (не открывать)

Weapon Role = **предпочтение, не запрет**. Снайпер может штурмовать. Приказ и миссия сильнее предпочтения.

| Роль | Предпочитает |
|------|----------------|
| Sniper | дистанция, overwatch, стабильная LOS |
| LMG | широкий сектор, support, стабильное укрытие |
| Rifle | универсальная тактика |
| Shotgun / CQB | близко, углы, комнаты |

Ранг как поведение (наблюдаемое, не отдельный FSM): Recruit — первое приемлемое место; Veteran — ThreatDirection, лучший участок, facing, exposure; Elite — минимум экспозиции, сектор, угол, устойчивость. Один AI, разная competence. Не пять AI.

#15 работает с **Zone + runtime positions**, не с `CoverPoint #17`. Rifleman может взять середину Surface; LMG — широкий сектор; снайпер может проиграть ту же Surface дальней observation. Не открывать раньше #13.2G.

---

# ЧАСТЬ G. ЖИЗНЬ ЮНИТА

Не UnitAIState. Источник: `UnitHealth` + `UnitConsciousness`. Координатор `UnitLifeGate`.

```text
Alive         → все контуры
Unconscious   → тело / визуал / Health остаются
                AI / nav / G6 / SELECT / SCAN / Fire / cover — стоп
                reservation — Released
Dead          → то же; объект не Destroy
```

`UnitVision` **не** disable (соседи держат цель в реестре). Scan в Update не идёт. NavMeshAgent: `isStopped` + `ResetPath`, компонент не выключаем.

**Сверка 29.08.2026:** чеклист wiring ожидает `UnitLifeGate` на префабе. В сохранённом `Unit.prefab` компонента **нет**; Install / `UnitActionLogBinder` могут добавить в рантайме. Это дыра wiring, не дыра модели состояний.

Лог: `LIFE life=Unconscious was=Alive …`. После unconscious не должно быть новых MOVE / COVER_* / SCAN / VISION / SELECT / G6 / SHOT.

**заполним позже:** медицина, drag, тяжёлые ранения (#17B).

---

# ЧАСТЬ H. ТЕСТОВАЯ ПЛОЩАДКА 150×50

`CombatTestArena_150x50` в SampleScene. Изолированный CQB-полигон. Не замена harness G-тестов.

| Параметр | Значение |
|----------|----------|
| Пол | **50 м (X) × 150 м (Z)** |
| Периметр | закрыт, без обходных флангов |
| Ось | Player yard Z≈5–18 → Center knot Z≈54–96 → Enemy yard Z≈132–145 |
| Центр атаки | локально **(0, 0, 75)** |
| Постройка | `Polygone/Combat Test/Build 150x50 Arena (SampleScene)` |

Маркеры: 10 Player + 10 Enemy + 20 Neutral. Neutral: без AI, без оружия. Боевые: AI enable + Attack к центру + RoE MissionCombat. Авто-волны опционально каждые 30 с.

Префаб: `Assets/Prefabs/Characters/Unit.prefab`. Прямое WASD выключено. `UnitClickToMove` есть. После `Polygone/Tactical AI/Install Arena Editor Wiring`: `UnitAIController` выключен, профили мира/тактики, debug draw. **Не** вешать на солдата `SharedCoverSpatialCache` / `CoverOccupancyBoard`.

### Чеклист Inspector (wiring 28.08.2026)

Play **не** создаёт тактическую инфраструктуру.

| Пункт меню | Что делает |
|------------|------------|
| `Polygone/Tactical AI/Install Arena Editor Wiring` | SO-профили, AI на префабе, child `TacticalWorld`, bake |
| `Polygone/Tactical AI/Bake Cover (TacticalWorld)` | повторный bake |
| `Polygone/Tactical AI/Validate Unit Prefab` | PASS/FAIL |
| `Polygone/Tactical AI/Validate Arena Wiring` | PASS/FAIL |

Rebuild арены уничтожает `TacticalWorld` → Install снова.

`TacticalWorld`: Profile = тот же `CombatArenaWorldProfile`; Bake Bounds local center `(0, 1, 75)`, size `(50, 4, 150)`; baked > 0.

`InfantryDefaultTacticalProfile`: UseCover, reservation, movement mode. Overlay: есть cover request → hop = слот; иначе hop к Destination приказа. Attack context overlay не переписывает (Cover ≠ Move).

G-regression Play спавн арены пропускает (`DetectionHarnessPlayMode`).

Что площадка **не** заменяет: G1–G8 числа, RecoilContract replay, #13/#14 smoke формул, H-баланс, зоны RestrictedDefense.

---

# ЧАСТЬ I. ИГРОК И RTS-МАРШРУТ

**заполним позже:** канон «как игрок ведёт бой» (камера, выделение, приказы vs рисование пути, техника от первого лица).

Сейчас в коде два параллельных контура пехоты:

1. **Тактический AI** (#13/#14): Attack/Defense → overlay → `TacticalNavigationExecutor` → `UnitNavLocomotionDriver.Walk`.
2. **RTS-маршрут игрока:** `RtsUnitSelectionManager` → `RtsUnitMember` (очередь waypoint + сегментные приказы Reload/Grenade/RPG, facing arrows, wait groups) → `UnitClickToMove` (Walk/Run/Sprint). Этот путь **минует** cover overlay.

Не смешивать: клик по земле игрока ≠ Search AI и ≠ Cover hop.

---

# ЧАСТЬ J. ТЕХНИКА

**заполним позже:** посадка/высадка, бой десанта, AI водителя vs стрелок, разрушение, мины как геймплей миссии.

Что уже есть и сверено как архитектура, не как игровой дизайн:

**Навигация техники (проектный контур).** `VehicleNavigation` → Feedback → `VehicleOrderQueue` → `DriverFSM` → Path/Driving/Maneuver planners → Pursuit → `MotionController` → `VehicleCommand` → `VehicleController`. Это движение по NavMesh/маневрам, не пехотный #14.

**Пакет CombatVehicleSystem** (`Assets/CombatVehicleSystem/`): drop-in URP, колёса/гусеницы, турель, оружие. Внешнее управление через `VehicleBrain.SetCommand`. Документация пакета живёт **рядом с пакетом**, не в этом файле (тюнинг 8 машин, FX).

**Зрение из техники:** пассажир и турель — Stage 13, тот же perception pipeline. Потолок «100 м из окна» снят.

Пехотный cover generator технику как геометрию укрытия **пропускает**.

---

# ЧАСТЬ K. БУДУЩИЕ СЛОИ (дизайн, не реализация)

Не открывать раньше номера. Детали формул — на этапе.

Ближайшее после текущего bake: закрыть **#13.2C**, затем **#13.2D–G** (раздел D.8), freeze **#14B/#14C**, затем **#15A/#15B**. #16+ ниже.

### #15A / #15B (после #13.2G)

Weapon profile выбирает место внутри зоны, не CoverPoint. Rank competence — качество того же solver, не другой AI.

### #16 Group и CQB

Group: Leader, Members, Formation, Spacing, Role, Sector. Формации: Column, Line, Wedge, Compressed Column; позже CQB Stack. Лидер задаёт direction / tempo / objective / formation — не Transform-follow. В контакте формация **может распасться**.

Группа распределяется по одной Surface разными DesiredPosition, без заранее нарезанных CoverPoint.

CQB рамка: Opening + left/right jamb + CornerPocket + ThreatDirection → кто входит первым, кто держит левый/правый угол. Не решать заранее slice-the-pie, dead space, вертикальный CQB.

### #17–#23 Adaptive combat

Понятия **не смешивать:** Threat, ImmediateThreat, Suppression, Wound.

Under Fire: return fire | cover | move-to-cover — зависит от rank, weapon, distance, cover, mission. Wound: hit → can fight? → cover/continue или emergency. Suppression снижает risk tolerance. Reposition только если новая позиция **достаточно лучше**. Adaptive attack: ATTACK → RESISTANCE → ASSESS → continue | change plan. Grenade — tactical action в ряду Shoot/Move/Suppress/Flank/Withdraw, не отдельная вселенная.

На префабе уже есть throw controller — это не открытие #23.

### #24–#26 Commander и Planner

Commander: Attack / Defend / Flank / Withdraw / Search / Hold / Capture — **не** «поверни на 13°». Squad: assault / support / cover / reserve. Planner решает **что попытаться сделать**. Не управляет спуском.

```text
Decision → Command → State → Execution
```

---

# ЧАСТЬ L. ОПТИМИЗАЦИЯ (сквозное)

Не отдельный этап.

| Уровень | Частота | Примеры |
|---------|---------|---------|
| Continuous | каждый кадр | movement, weapon, animation, critical combat |
| Fast | часто | perception, target, aim |
| Tactical | по событию | cover eval, reposition |
| Strategic | редко | squad, commander, planner |

O1 event-driven. O2 локальные query. O3 сужение кандидатов. O4 cache. O5 тактика не на Update 60 Гц. O6 группа шарит геометрию. O7 LOD по дистанции до игрока.

## L.1 Visual LOD (юнит + VFX)

Не perception LOD (G8) и не tactical LOD (#14.9). Это **отрисовка**: сколько мешей и частиц видно с камеры.

**Правило:** мелкое на экране **прячем целиком** (`SetActive`). Крупный силуэт **оставляем** и режем треугольники через Unity Mesh LOD. Не путать: Mesh LOD не убирает draw call, только индексы одного меша.

### Один вход

| Слой | Класс | Что делает |
|------|--------|------------|
| Камера / дистанция / пороги VFX | `VisualLod` | Active camera, `IsWithin`, кэш, `ActivePolicy`. Единственный `Camera.main` |
| Пороги | `VisualLodPolicy` | `Assets/GameData/VisualLod/VisualLodPolicy.asset` — декор **и** combat VFX |
| Юнит | `UnitVisualLod` | Один чек ~0.2 с на префабе, hysteresis 1.15 |
| Частицы / выстрел | `WeaponVfxUtility` → `VisualLod` | Камера и пороги из policy; `WeaponVfxProfile` — fallback, если policy ещё нет |
| Математика | `VisualLodMath` | Hide/show без камеры. EditMode tests |

`WeaponVfxUtility.ResolveActiveCamera` / `IsWithinDistance` — обёртки над `VisualLod`. Менять камеру в двух местах нельзя. Вспышка / гильзы / трассер **не** отдельная система: те же `VisualLod` + `VisualLodPolicy`.

### Что прячем (код)

Два источника: спавн на костях (декор) и дети префаба / инстансы в руках. `UnitVisualLod` не трогает тело, шлем, ствол в руках, **магазин в стволе**, волосы, шапки, рюкзак.

| Объект | Система | Скрывать с |
|--------|---------|------------|
| Очки / солнечные | `UnitCharacterBodyDecorations` | 18 м |
| Рация | body deco, `Spine_03` | 22 м |
| Гранаты на `Attach_Grenade_Cell_*` | inventory deco | 22 м |
| Борода | `UnitCharacterHeadAppearance` | 22 м |
| Шея/повязка повстанца, ghillie-маска, шарф подрядчика | `UnitBodyMeshSelector` дети префаба | 22 м |
| Магазин в руке (reload / зарядка) | `UnitWeaponReloadController`, `UnitMagazineLoadingController` | 22 м |
| Аптечка в руке | `UnitSelfStabilizationController`, `UnitStabilizeOtherController` | 22 м |
| Ракета в левой руке (приказ ГП) | `UnitRocketLauncherOrderController` | 22 м |
| Walkie-подсумок | body deco | 28 м |
| Гранатные подсумки L/R | inventory deco | 28 м |
| Маг-подсумок 12-gauge | inventory deco (5 рендереров) | 28 м |
| Боковые / грудной подсумки | inventory deco | 32 м |
| Модули на оружии в руках (оптика, ДТК, рукоятка, rail) | `EquippedWeapon` attachment instances | 32 м |
| Маг-подсумки default / M4 / AK | inventory deco | 35 м |
| Оружие за спиной | `UnitBackWeaponHolsterVisuals` | 45 м |
| Труба гранатомёта в руках | `UnitRocketLauncherOrderController` | 45 м |

Солдат получает полный декор; не-солдат — только гранаты (`OnlyGrenades`). Шлем и ствол не в таблице. Магазин, вставленный в оружие, **всегда включён** (после переноса из руки снова `SetActive(true)`).

Лента турели: свой порог 25 м, камера уже через `VisualLod`.

### Combat VFX (тот же policy)

Канон на `VisualLodPolicy` (те же числа, что раньше жили только в профиле): вспышка 50 м, трассер 40 м, импакт 30 м, декаль 20 м, физические гильзы Hybrid 12 м, near/mid quality 15/35 м. `WeaponVfxProfile` остаётся источником префабов и множителей; дистанции профиля — fallback до первого `UnitVisualLod.OnEnable`.

### Что режем треугольниками (Mesh LOD)

Импорт FBX: `generateMeshLods = true`. Генератор стартует от **256 треугольников**, каждый уровень ≈ половина, стоп около 64. `SkinnedMeshRenderer` всё равно считает кожу по LOD0.

Включено на:

- `Assets/PolygonMilitary/Models/Characters.fbx` — тела (солдат ~2090–2996 tri → `lodCount` 7; ghillie 5329 → 8)
- крупные причёски (`SM_Chr_Attach_Hair_*` ≥ 256 tri)
- рюкзак 1 (`SM_Chr_Attach_Backpack_01`)
- стволы `Equipped_*` в `Assets/Prefabs/Weapons` (≥ 256 tri)

Меню: `Polygone/Visual Lod/Enable Character Mesh LOD`, `Setup Policy And Unit Prefab`.

Шлем **не** подключен. Мелкий декор Mesh LOD не получает: очки/рация/аттачи шеи ниже 256 tri; подсумки и модули прячутся кодом.

### Чего это не делает

- Не G8 scan budget, не tactical overlay LOD
- Не low-poly авторский меш тела (это следующий шаг, если авто-LOD поедет на костях)
- Не скрывает HUD / `UnitWorldCombatHud`

---

# ЧАСТЬ M. ДИАГНОСТИКА

Логировать **смену решений**, не каждый кадр. Editor Play сам пишет папку `Infantry_*`.

```text
Infantry_YYYYMMDD_HHMMSS/
  _index.txt
  _timeline.log
  Player/P01_….log
  Enemy/…
  Neutral/…
```

Порядок чтения: `_index` → `_timeline` (кто кого задел) → файл юнита. Первый разрыв цепочки = виновный слой.

Существующие теги:

```text
VISION  SELECT  G6  DISC  CADENCE  GATE  SHOT  PROJECTILE
SCAN    SOUND
MOVE    AI      CMD  GAMECMD  INPUT  SNAP  DEATH  LIFE
COVER_* POSITION_*  COVER_STATE  COVER_HEARTBEAT
READINESS*  ARM_FATIGUE*
THREAT_DIRECTION*  FACING_*  TACTICAL_POSITION  THREAT_REPOSITION
```

Цепочки:

```text
VISION → SELECT → G6 → DISC → GATE → SHOT / PROJECTILE
INPUT → GAMECMD → CMD → AI → MOVE
NeedCover → COVER_DECISION → MOVE_COVER → POSITION_ACQUIRE → Occupied
Perception → READINESS_TRANSITION → ARM_FATIGUE → боевой AimTime/Recoil
```

Поля, которые нельзя путать: `AI.EngageTarget` vs `Combat.SelectedTarget`; `cover=0` vs `cover=C1`; `life=` vs `ai=`; ImmediateThreat vs Threat High; Readiness.Aim vs G6.Aim vs поза Aiming.

Harness-меню: `Tools/Tests/Run Regression (Play)` / `(EditMode)`. Одиночные слои — соответствующие `Run … (Play|EditMode)`. Актуальные `*_LAST.txt` лежат в `Assets/_Docs/Logs/Tests/`.

## M.2 Regression / Diagnostic Track — дыры боевой арены

Этот трек **не** новый AI-слой и **не** меняет нумерацию #1–#26. **Не** открывает #13.2D.

Назначение: наблюдаемый дефект из Play-лога должен иметь:

```text
SYMPTOM
→ FIRST BREAK
→ OWNER LAYER
→ FIX STAGE
→ REQUIRED TEST
→ REQUIRED LOG
→ ACCEPTANCE
```

Диагностический принцип:

```text
не чинить симптом в соседнем слое;
сначала найти первый разрыв цепочки;
замороженный слой не reopen без воспроизводимого дефекта именно его контракта.
#13.2D.6–.12 FROZEN. #13.2E FROZEN. #13.2F.0–.6 FROZEN. #13.2C не CLOSED из-за zoneCount. Library PASS ≠ закрытие функции. Play `DesiredPosition=0` без wiring не оценивает solver. NoDesiredPosition не маскируется C0. Occupied ≠ Reached ≠ Acquired. Reservation ≠ CandidateId / 16 slots. CanFireThrough ≠ Fire. ThreatDirection ≠ DesiredFacing. Corner ≠ Peek. Surface end ≠ Edge. Shared geometry ≠ Group AI. Solve() не каждый кадр. Exposure mismatch не reposition.
```

Каждый D-xx имеет одно из трёх состояний:

```text
FIXED
DEFERRED_BY_DESIGN
NOT_REPRODUCED
```

`DEFERRED_BY_DESIGN` допускается только если будущий владелец уже в roadmap (#13.2D, #15A, #16, #17–#23, #24–#26). Не допускается «AI тупит / потом поправим» без первого разрыва.

Источник снимка: Play `Infantry_20260830_112245` (~64 с, 40 клонов, арена 150×50).

### Владельцы группами (не разносить по случайным этапам)

| Группа | D-xx | Смысл | Сейчас |
|--------|------|--------|--------|
| 1 Позиция | D-01 D-02 D-07 D-08 D-08B D-09 | ProtectionZone → DesiredPosition, не target feet | **D-01 diag PASS**; **D-08B PASS B2**; fix **DEFERRED_BY_DESIGN → #13.2D/#13.2F** |
| 2 Интеграция с #14 | D-03 D-05 D-06 D-14NAV | DesiredPosition → Destination → Arrival; acquire/stuck не крутить | **R-14NAV.2 PASS**; issuer **#13.2F.1 FROZEN**; reservation **#13.2F.2 FROZEN**; distribution **#13.2F.3 FROZEN**; occupancy lifecycle **#13.2F.4 FROZEN**; failure **#13.2F.5 FROZEN**; arena bind **#13.2F.6 FROZEN**; inventory **#13.2G.0 FROZEN** |
| 3 Target / Fire | D-13…D-18 D-20 D-21 D-23 D-25 | трасса AI target → Combat target → AimPoint → G6 → Disc → Gate → Shot; **не сливать** цели | расследование / telemetry; не твиковать числа |
| 4 Identity / RoE | D-10 D-11 D-12 D-29 | VisualEvidence → Identity → Relationship → RoE | diagnostic gate; не менять Vision numbers |
| 5 Observability | D-24 D-26…D-28 D-30 D-31 | counters, timeline, SNAP ложь | **можно делать сейчас** без открытия слоёв |
| 6 Search crowding | D-04 | одна evidence point на всех | diag сейчас; групповой deconfliction = **#16** |
| 7 Weapon role | D-22 | Benelli на Mid | **#15A**, не combat envelope |

### M.2.1 Индекс D-01…D-31

| ID | Наблюдение (сессия 112245) | Первый разрыв | Этап-владелец | Status |
|----|----------------------------|---------------|---------------|--------|
| D-01 | Идут почти в точку врага, 0–2 м; C0; Occupied=0 | destination = mission / dummy C0; occupancy не замыкается | **D-01 diagnostic PASS** `145157`; fix #13.2D → #13.2F | **PASS** (diag); fix DEFERRED |
| D-02 | На 1.2 / 0.4 м ствол вне допуска | close-range destination / facing | #13.2D; Combat только если доказан дефект GATE | DEFERRED_BY_DESIGN |
| D-03 | Attack ↔ Search десятки раз/мин | LostCurrentTarget у плохой позиции | #13.2D/#13.2F; Search frozen | DEFERRED_BY_DESIGN |
| D-04 | Search сходится к одной evidence | нет deconfliction | diag сейчас; #16 группа | DEFERRED_BY_DESIGN (#16) |
| D-05 | PathComplete и remaining=inf | navigation completion | **R-14NAV.2** atomic acquire | **R-14NAV.2 OPEN** |
| D-06 | Route почти всегда ShorterDistance | нет usable alternative | #14 defect validation | расследование frozen |
| D-07 | UnderFire CONTINUE / NoAlternativeFallback | нет пригодной позиции | #13.2D → #13.2F | DEFERRED_BY_DESIGN |
| D-08 | COVER_CACHE candidates=0 / EmergencyCover=None | source защиты не даёт zone | **#13.2C** bake exists; **D-08B** почему 0 usable | **D-08B PASS B2**; #13.2C не CLOSED |
| D-08B | zoneCount=507 usableNow=0 без подпричины | Geometry/Nav ok, нет runtime position; legacy source | diagnostic PASS B2 `151250`; solver = #13.2D | **PASS** (B2) |
| D-09 | Attack/Defense на фиктивный C0 | нет zone-derived dest | #13.2F / #13.2G | DEFERRED_BY_DESIGN |
| D-10 | Unknown живёт слишком долго | identity не коммитится | Perception vs Identity vs RoE | diagnostic gate |
| D-11 | RoE UnknownNotAllowed при LOS | Identity ≠ доступность | Identity / RoE | diagnostic gate |
| D-12 | index: все team=Player look=Unknown | spawn wiring **или** лог | **M.3.3 SPAWN telemetry** | SPAWN_SUMMARY PASS; file path WIRED (`<side>/<Callsign>_<UnitId>.log`) |
| D-13 | SELECT 8.6 переключений/с; KEEP+none+−∞ | цель не удерживается; некорректный KEEP | **M.3.1 TargetSelectionResult** | Play PASS: KEEP+null=0, HigherScore+null=0 |
| D-14 | AI target ≠ G5 target (496 mismatch) | два решения цели | #12; не сливать | расследование frozen |
| D-14NAV | PathComplete + remaining=inf; Reached=0 | PathComplete ≠ Reached; SNAP misses acquire | diagnostic PASS C; **R-14NAV.1 Play FAIL** `153625`; **R-14NAV.2** | **R-14NAV.2 OPEN** |
| D-15 | LoFSuppressed → доп. смены | союзник на луче **или** ложный blocker | Combat / Target | **PASS** Play `142612`: RealBlocker=Friendly/Neutral; Self/World/Mask=0 |
| D-16 | aimReady≈3%, G6 почти не Fire | mismatch readiness / disc / G6 | #14B + G6 diag | diagnostic gate |
| D-17 | 100% SHOT из Aiming | близкие Fire poses не берутся | #14B / Combat diag | diagnostic gate |
| D-18 | HighReady в Search режет fire | Search ≠ Fire | #14B validation | diagnostic gate |
| D-19 | Первый Observed 27.4 с | Attack до knowledge | Perception / Readiness diag | diagnostic gate |
| D-20 | MK18/M16 в CombatTestArena mesh | AimPoint ≠ линия выстрела | Combat regression | diagnostic gate |
| D-21 | zone=Unknown у большинства SHOT | hit-body telemetry | Combat telemetry | **можно сейчас** |
| D-22 | Benelli на Mid 22–27 м | нет weapon-role restriction | **#15A** | DEFERRED_BY_DESIGN |
| D-23 | Disc needAim < GATE AimProgress | два порога | #14B / Combat; не сливать | diagnostic gate |
| D-24 | 30/40 юнитов без SHOT | итог многих разрывов | session counters | **можно сейчас** |
| D-25 | ArmFatigue поднимает AimTime | ожидаемо | #14B validation | DEFERRED_BY_DESIGN (не баг) |
| D-26 | scheduler budget=20 / 40 юнитов | intentional budget | Optimization track | diagnostic gate |
| D-27 | COVER_CACHE = 72% timeline | шумный channel | Diagnostics only | **можно сейчас** |
| D-28 | GATE fail нет в timeline | session неполный | Diagnostics only | **можно сейчас** |
| D-29 | det=Detecting, нет Detected | detection commit | Perception diagnostic | diagnostic gate |
| D-30 | SNAP gate=NoWeapon 4237/5000 | LastShotAttempt default | Diagnostics first | **можно сейчас** |
| D-31 | Нет DecisionId на цепочке SELECT→SHOT | observability | Diagnostics only | **можно сейчас** |

### M.2.2 Карточки (симптом → разрыв → класс → этап → тест → лог → PASS)

**D-01 Схождение в корпус / Position Convergence Diagnostic**  
Симптом: Attack ведёт к z≈73/центру; `candidate=C0`; Reached=0 Occupied=0; союзники <1 м на LoF.  
Первый разрыв: **доказан Play `Infantry_20260830_145157`.** (1) Attack dest = mission point `ArenaCenterLocal.z=75`, overlay Stay `NoCandidate`. (2) `zoneCount=507`, `usableNow=0`, `legacyPointCount=0`, `RealCoverSlot=0` — ветка **B**, не A. (3) Reserved никогда; `Reached=0`, ArrivalCheck=1; dest-only Acquired один раз, Occupied=0. (4) `sameCover=0`, `sameMissionPoint` / crowding → LoF.  
Класс: `UnitAIPointNavigationHandler`, `TacticalCoverOverlay`, occupancy board. **Не #16.**  
Этап: diagnostic **PASS**. Solver / standoff — #13.2D → #13.2F, не открывать сейчас. Production navigation — **R-14NAV.2**, затем #13.2D.0–.1.  
Автотест: `Attack_Command_Destination_IsMissionPoint`, `TacticalOverlay_DestinationIsSeparateFromMissionPoint`, `NoCoverResult_DoesNotPretendToHaveCoverPosition`; C0 ≠ RealCoverSlot.  
Лог: `POSITION_DECISION` `COVER_DESTINATION` `MOVE_REQUEST` `POSITION_STATE` `ARRIVAL_FAILURE` `COVER_QUERY` `SPATIAL_CONVERGENCE` `COMBAT_RANGE`.  
PASS диагностики: Play ответил на четыре вопроса. Цепочка: Attack → MissionDestination ✅ → CoverRequest → ProtectionGeometry ✅ → legacy CoverCandidate=0 → DesiredPosition нет → C0. Это **не** ошибка bake.  
Status: **PASS** (diagnostic). Fix destination — `DEFERRED_BY_DESIGN`.

**D-02 Ствол вне допуска в упор**  
Симптом: GATE `NotAimed fail=barrel` 10–70° при 3–8°.  
Первый разрыв: геометрия позиции/facing, не RPM.  
Класс: `UnitWeaponFireController.IsBarrelAlignedEnoughToFire` (симптом); владелец позиции — будущий solver.  
Этап: #13.2D; Combat reopen **только** если при валидной позиции GATE врёт.  
Автотест: не ослаблять допуск «чтобы стреляли в 0.4 м».  
Лог: уже `CADENCE barrel=err/max dist=`; плюс `POSITION desiredFacing`.  
PASS: на 15–30 м barrel в допуске; 0–2 м либо шаг назад, либо CQB-поза — не silent fail.  
Status: `DEFERRED_BY_DESIGN`.

**D-03 Attack ↔ Search**  
Симптом: `AI_TRANSITION` Attack→Search `LostCurrentTarget` ×97, обратно `HostileVisible` ×64.  
Первый разрыв: потеря VisibleNow из-за движения в плохую точку, не «Search слишком нервный» как первый вывод.  
Класс: `UnitAIController` (причина `LostCurrentTarget`); `UnitAISearchHandler`.  
Этап: позиция #13.2D/#13.2F; Search #10 **frozen**, hysteresis отдельно и только после воспроизведения на хорошей позиции.  
Автотест: существующие `UnitAISearchTests` / `UnitAISearchExecutionTests` не ослаблять.  
Лог: `SEARCH_TRANSITION` / `SEARCH_EXIT` (M.2.5).  
PASS: на стабильном рубеже с VisibleNow нет пилы >N переходов/мин (N задать после diag).  
Status: `DEFERRED_BY_DESIGN`.

**D-04 Search-стадо**  
Симптом: много юнитов `SEARCH source=AllyReport` в одну `area`.  
Первый разрыв: SearchArea корректна как улика; нет распределения.  
Класс: `UnitAISearchPlanner`, `UnitAISearchSession`.  
Этап: diag сейчас; fix группы = **#16**.  
Автотест: не менять #10 ради crowding.  
Лог: `SEARCH_TRANSITION evidenceType= candidateCount= selectedCandidate= previousSearchId=`.  
PASS: одиночка всё ещё идёт к своей улике; толпа не обязана расходиться до #16.  
Status: `DEFERRED_BY_DESIGN` (#16).

**D-05 PathComplete + remaining=inf**  
Симптом: SNAP `path=PathComplete remaining=inf`; Play `145157`: PathComplete=1146, remainingInf=377, Reached=0, ArrivalCheck=1.  
Первый разрыв: completion ≠ finite remaining. **Не** `PathComplete => Reached`.  
Класс: `UnitNavLocomotionDriver`, `UnitActionLog.AgentRemaining`.  
Этап: **R-14NAV.2** (atomic acquire). Disk 0.60 и stuck 0.05 **не менять**.  
Автотест: `TacticalNavCompletionTests`; `TacticalNavAcquireTests` (`Acquire_EmitsReachedBeforePathReset`, `Acquire_OldDestinationAfterChange_IsRejected`).  
Лог: `POSITION_ACQUIRE` `NAV_RESET`.  
PASS: Reached следствие POSITION_ACQUIRE до Stop; PathComplete+inf не acquire.  
Status: **R-14NAV.1 Play FAIL Reached=0** `153625`. **R-14NAV.2 OPEN**.

**D-06 Только ShorterDistance**  
Симптом: `ROUTE_SELECT reason=ShorterDistance`.  
Первый разрыв: нет валидной тактической альтернативы (часто потому что нет зон).  
Класс: `TacticalCoverToCoverPlanner`, `TacticalCoverToCoverFilter`.  
Этап: #14 validation; альтернативы появятся после #13.2D.  
Автотест: существующие `TacticalCoverToCoverTests` — не крутить PathScore.  
Лог: `ROUTE viable= alternativeCount=`.  
PASS: tactical route выбирается **только** если alternative валидна; иначе честный Direct.  
Status: расследование frozen.

**D-07 UnderFire CONTINUE**  
Симптом: `UNDER_FIRE decision=CONTINUE reason=NoAlternativeFallback`.  
Первый разрыв: нет DesiredPosition.  
Класс: `TacticalUnderFireMath`.  
Этап: #13.2D → #13.2F. Тесты: `TacticalUnderFireTests`.  
Лог: `POSITION usableCandidateCount=`.  
PASS: при наличии usable zone EmergencyCover ≠ None.  
Status: `DEFERRED_BY_DESIGN`.

**D-08 Нет usable zone в cache**  
Симптом: COVER_CACHE `candidates=0`, `EMERGENCY_COVER result=None`, `COVER_DECISION Stay reason=NoCandidate`.  
Первый разрыв: production source (legacy points vs Protection Geometry) не кормит runtime. Play `145157`: `zoneCount=507`, `usableNow=0`, `legacyPointCount=0`. Bake **существует**. Это **не** ошибка bake и **не** основание закрыть #13.2C (нужны topology, нет WallEnd, детерминизм, Play читает bake).  
Класс: cover cache (`TacticalCoverSolver` / overlay), bake #13.2C.  
Этап: **D-08B** — какой фильтр делает 507 зон unusable. Не крутить CoverScore. Не считать DesiredPosition.  
Автотест: `ProtectionGeometry_Exists_WithoutCoverCandidate`; bake counts на `CombatTestArena_150x50`.  
Лог: `COVER_QUERY` `ZONE_USABILITY_CHECK` `ZONE_USABILITY_SUMMARY`.  
PASS: если bake зон >0, runtime видит zoneExists; `NoZone` vs `ZoneExists_NoUsablePosition` + **подпричина**.  
Status: **D-08B OPEN**. #13.2C остаётся OPEN / CURRENT.

**D-08B Zone → Usability diagnostic**  
Симптом: `zoneCount=507` `usableNow=0` без объяснимого `usable`.  
Первый разрыв: **Play `Infantry_20260830_151250` → B2.** ZONE: 507 зон, NoNavMesh=2, NoCapsuleFit=0, NoClearance=0, Other=505 (`NoRuntimePosition`: geometry+nav metadata ok). COVER_QUERY 111/111 `ZoneExists_NoUsablePosition` + `unusableReason=NoCandidateSource`. Capsule/Clearance = NotEvaluated. Это **не** ошибка bake. Legacy `CoverCandidate` не потребляет ProtectionGeometry.  
Класс: `UnitDiagnosticZoneUsability`. **Не #13.2D:** diagnostic не считает DesiredPosition.  
Этап: diagnostic **PASS B2**. Solver — #13.2D после R-14NAV.1 Play.  
Автотест: `ZoneExists_WithValidGeometry`, `ZoneExists_WithNoNavMesh`, `ZoneExists_WithInvalidCapsuleFit`, `ZoneExists_WithNoClearance`, `ZoneExists_DoesNotBecomeNoZone`, `ProtectionGeometry_Exists_WithoutCoverCandidate`. `Unknown` запрещён после классификации.  
Лог: `ZONE_USABILITY_CHECK` (unit/zoneId/zoneType + geometry/nav/capsule/clearance/threat + usable/reason); `COVER_QUERY unusableReason=`; index `ZONE zones usable NoNavMesh NoCapsuleFit NoClearance Other`.  
PASS Play: **B2** (geometry+nav ok, нет concrete position). Aggregate `ZoneExists_NoUsablePosition` без подпричины не допускается.  
Status: **PASS** (B2). #13.2C не CLOSED. #13.2D.2 не открыт из этого этапа.

**D-14NAV Path completion diagnostic**  
Имя **не** D-14 (D-14 = AI≠G5 target). Это диагностика D-05.  
Симптом: `PathComplete=1146 remainingInf=377 Reached=0 ArrivalCheck=1`.  
Первый разрыв: **Play `151250` → C.** PathComplete (Unity `pathStatus`) ≠ Reached. PathCompleteInf=65; ArrivalEligible=67 remaining p50 **19.4 м** (не ≤0.35); Reached=0. C0 ARRIVAL planar **0.59–0.60** → overlay Acquired, Occupied=0 (dest-only). InvalidCompletion: ArrivalNotEvaluated / DestinationChanged / AgentStopped.  
Класс: `UnitDiagnosticNav`, `TacticalNavCompletionMath`. Acquire disk **0.60** и stuck **0.05** не крутить.  
Этап: diagnostic **PASS C**. **R-14NAV.1 Play `153625` FAIL Reached=0:** overlay Acquired при C0 0.59, SNAP после Stop (`hasPath=0 remaining=inf`). **R-14NAV.2:** `POSITION_ACQUIRE` (planar≤0.60 + finite remaining + DestinationVersion) до Stop; Reached с этого события; `NAV_RESET reason=Reached`. DestinationChanged сбрасывает старый PathComplete, не подтверждённый acquire.  
Автотест: `TacticalNavAcquireTests`.  
Лог: `POSITION_ACQUIRE` `NAV_RESET` `NAV_TRANSITION` `NAV_INVALID_COMPLETION`.  
PASS Play: `Reached > 0` при overlay acquire; `count(POSITION_ACQUIRE) ≈ count(Reached)`; PathCompleteInf может остаться для invalid completion.  
Status: **diagnostic PASS C**. **R-14NAV.1 Play FAIL**. **R-14NAV.2 OPEN**. #13.2D не открывать.

**D-09 Фиктивный C0**  
Симптом: ARRIVAL / COVER `candidate=C0`.  
Первый разрыв: нет zone-derived destination.  
Класс: `TacticalCoverOverlay`, occupancy.  
Этап: #13.2F / #13.2G.  
Автотест: после F — dest не C0 если есть DesiredPosition.  
Лог: `POSITION source=DummyC0|Zone`.  
PASS: C0 не production dest.  
Status: `DEFERRED_BY_DESIGN`.

**D-10 Unknown слишком долго**  
Симптом: VISION `id=Unknown` 1108 vs `Hostile` 110; первый Hostile t=36.3, первый SHOT t=35.4.  
Первый разрыв: не доказано, Perception vs Identity commit vs нехватка evidence.  
Класс: `IdentityKnowledgeMath` (`IdentityCommit=0.50`), Vision contact.  
Этап: не менять Q / IdentifyTime «чтобы умнее».  
Автотест: `IdentityKnowledgeMathTests`; новый Play: time-to-commit при Q>порога.  
Лог: `IDENTITY` (M.2.7).  
PASS: цепочка evidence→progress→commit видна; Unknown≠Friendly.  
Status: diagnostic gate.

**D-11 RoE UnknownNotAllowed при LOS**  
Симптом: G6 `roe=Denied/UnknownNotAllowed` ×867 при `los=1`.  
Первый разрыв: Relationship/Identity ≠ луч. Контракт RoE может быть **верен**.  
Класс: `UseOfForceEvaluator`, `ForcePermissionReason.UnknownNotAllowed`.  
Этап: Identity/RoE; тесты `UseOfForcePolicyTests` не ослаблять.  
Лог: `ROE identity= relationship= los= result=`.  
PASS: reject читается как Identity, не как «нет луча».  
Status: diagnostic gate.

**D-12 index team=Player look=Unknown**  
Симптом: `_index.txt` 40× Player, нет Enemy/.  
Первый разрыв: **не доказан** spawn vs лог identity. Не объявлять корнем.  
Класс: `CombatTestArenaSpawner`, `UnitActionLogIdentity`, `UnitTeam`.  
Этап: diagnostics first; authority = SPAWN (M.3.3), не `_index` bind.  
Автотест: `SpawnTelemetryContractTests`.  
Лог: SPAWN + SPAWN_SUMMARY.  
PASS: по SPAWN можно отличить стороны; index не authority для look/team.  
Status: SPAWN_SUMMARY Play PASS (`Infantry_20260830_135027` 10/10/20). Canonical file `<side>/<Callsign>_<UnitId>.log`; буфер строк до NoteSpawn, без `Unit(Clone)`.

**D-13 SELECT 8.6/с**  
Симптом: P15 304 смены / 35.5 с; `HigherScore` 1000.  
Первый разрыв: удержание текущей vs порог 0.45 в куче равных Unknown.  
Класс: `TargetSelector`.  
Этап: **M.3.1**; SwitchThreshold не крутить.  
Автотест: `TargetSelectionResultTests` (Keep/Switch/Clear).  
Лог: `TARGET_SWITCH` Decision= Keep|Switch|Clear; `TARGET_CLEAR` oldTarget+reason; Clear ≠ HigherScore.  
PASS: KEEP никогда не пишет none; none только Clear с NoEligibleTarget/….  
Status: Play PASS (`Infantry_20260830_135027`: KEEP+null=0, HigherScore+null=0). Hold p50=79 ms остаётся — это D-15, не SwitchThreshold.

**D-14 AI ≠ G5 target**  
Симптом: `mismatchReason=AiHostileVisibleMaxThreat_vs_G5Hysteresis` ×496.  
Первый разрыв: два решения, **не баг слияния**. Не путать с **D-14NAV** (навигация).  
Класс: `UnitAIController` EngageTarget; `TargetSelector`; `EngagementDecisionController`.  
Этап: #12; **не сливать**.  
Автотест: Play 26/0 калибровки не ломать.  
Лог: `AI_TARGET_COMBAT_TARGET_MISMATCH` + оба id.  
PASS: расхождение объясняется, не «исправлено слиянием».  
Status: расследование frozen.

**D-15 LoF Integrity & Target Retention**  
Симптом: Play `135027` — 974 `TARGET_CLEAR reason=LoFSuppressed` (136 при `visibleNow=1`); `targetHoldTime` p50=79 ms.  
Первый разрыв: **не доказан**. `LoFSuppressed` ≠ «LoF врёт». Нужно: виден → LOS → LoF → кто blocker.  
Класс: `LineOfFireQuery` (явный LayerMask), `TargetSelector.CheckAndSuppressBlockedTarget` (Clear на первом suppress — текущий контракт).  
Этап: **D-15 diagnostics**. Не IdentifyTime, не SwitchThreshold, не Search, не RPM, не #13.2D, не hysteresis 0.5 с.  
Автотест: `LineOfFireContractTests` T1–T8, own body/weapon, mask, transient flicker (фиксирует текущий Clear, не меняет его).  
Лог: `LOF_CHECK` (blockerEntity/Relationship/Distance/Layer, targetBehindBlocker, selfHitIgnored); `LOF_STATE`; `TARGET_CLEAR` копирует blocker; index `LOF RealBlocker TransientBlocker SelfCollider WorldGeometry MaskError`.  
PASS: каждый `TARGET_CLEAR LoFSuppressed` отвечает кто/где/какой collider/layer; `visibleNow=1 + LOS=1 + valid target` не становится необъяснимым NoContact.  
Play `Infantry_20260830_142612`: checks=1846 Clear=158 Suppressed=1688; RealBlocker=1688; Self/World/SampleScene/Mask=0; Friendly 1606 Neutral 82; blockerDistance p50=0.79 м. LoF не врёт. Retention hysteresis не открывать.  
Status: **PASS** (observability). Следующий слой — D-08B / D-14NAV.

**D-16 aimReady≈3% / G6 не Fire**  
Симптом: G6 `aimReady=1` 77/2611; final Fire 38.  
Первый разрыв: разные пороги Readiness / Disc / G6 / поза.  
Класс: `EngagementDecisionMath`, `UnitWeaponFireDisciplineController`, `UnitWeaponAimProgressController`.  
Этап: #14B + G6 diagnostic. Не ретюнить G6.  
Автотест: `EngagementDecisionMathTests`.  
Лог: одна строка `SHOT_ATTEMPT` (M.2.8) с needAim disc vs GATE vs aimReady.  
PASS: видно, какой порог зарезал Fire.  
Status: diagnostic gate.

**D-17 Все выстрелы из Aiming**  
Симптом: SHOT pose=Aiming 174/174; HipFire/PointAim не используются.  
Первый разрыв: pose selection vs дистанция.  
Класс: готовность/поза (`READINESS_POSE`), `UnitWeaponReadyHandsLayer`.  
Этап: #14B / Combat diagnostic. Не снижать Aiming threshold вслепую.  
Автотест: Play: на dist<8 м доля не-Aiming >0 **или** явный reason почему Aiming обязателен.  
Лог: pose + dist на CADENCE.  
PASS: путь выбора позы трассируется.  
Status: diagnostic gate.

**D-18 HighReady в Search**  
Симптом: abort `pose=HighReady`; SNAP Search + HighReady + intent=Hold.  
Первый разрыв: Search не обязан стрелять; путаница Search с Fire.  
Класс: Readiness + `UnitAISearchHandler`.  
Этап: #14B validation.  
Автотест: Search+Hold ⇒ G6 не Fire (канон).  
Лог: READINESS vs G6 vs ai=Search.  
PASS: HighReady в Search не считается багом огня; баг только если HostileVisible+Engage и всё ещё HighReady без причины.  
Status: diagnostic gate.

**D-19 Первый Observed 27.4 с**  
Симптом: VISION Observed с t=27.4; Attack принят t=0.020.  
Первый разрыв: не доказано (геометрия подхода vs scan vs envelope).  
Класс: Vision scan, `CombatTestArenaSpawner` точки.  
Этап: Perception/Readiness diagnostic. Не ретюнить дальность.  
Автотест: counters spawn→scan→detect→identity→fire.  
Лог: session summary timestamps.  
PASS: четыре timestamp в `_index`.  
Status: diagnostic gate.

**D-20 Пули в меш арены**  
Симптом: SHOT HitOther `CombatTestArena_150x50` ×114; MK18 52/52 в мир.  
Первый разрыв: AimPoint / смена цели / отдача на ходу — не RPM.  
Класс: `UnitWeaponHitscanShooting`, `TargetSelector` AimPoint.  
Этап: Combat regression.  
Автотест: Play: HitTarget/(HitTarget+HitWorld) по стволу; MK18 не 0%.  
Лог: `SHOT_ATTEMPT aimPointAge= hitEntity=`.  
PASS: DecisionId связывает SELECT→G6→AimPoint→SHOT.  
Status: diagnostic gate.

**D-21 zone=Unknown**  
Симптом: 150/174 SHOT zone=Unknown.  
Первый разрыв: hit collider без `UnitBodyHitZone` / BodyPart Unknown.  
Класс: `UnitBodyHitZone`, `DamageableTarget`.  
Этап: Combat telemetry (не Identification).  
Автотест: попадание в префаб Unit ⇒ zone ≠ Unknown.  
Лог: `hitBodyZone=` отдельно от `id=`.  
PASS: HitTarget на юните имеет Torso/Head/…  
Status: можно чинить telemetry сейчас.

**D-22 Benelli на Mid**  
Симптом: дробовик series на 22–27 м, pellets в меш.  
Первый разрыв: нет tactical weapon role.  
Класс: `WeaponFireDisciplinePlanner` (стреляет по контракту); роль — #15A.  
Этап: **#15A**. Не резать MaxFireRange.  
Автотест: позже policy #15A.  
Лог: `weaponClass= workingRange= band=`.  
PASS: до #15A поведение честно логируется как mismatch.  
Status: `DEFERRED_BY_DESIGN`.

**D-23 Disc needAim < GATE**  
Симптом: plan needAim 0.61, GATE needAim 1.00 (пол Aiming).  
Первый разрыв: два порога **по канону** (B.4). UX-дефект не доказан отдельно от D-16.  
Класс: `PreAimPoseUtility`, discipline override, `HasRequiredAimProgress`.  
Этап: #14B / Combat diagnostic. Не сливать пороги.  
Автотест: FireDiscipline contract tests.  
Лог: `disciplineNeedAim=` `gateNeedAim=` `poseFloor=`.  
PASS: оба числа в одной строке.  
Status: diagnostic gate.

**D-24 30/40 без выстрела**  
Симптом: SHOT только у 10 актёров.  
Первый разрыв: составной (D-01, D-10, D-16, D-18, D-19).  
Класс: session summary, не один скрипт.  
Этап: counters.  
Автотест: `_index` `UnitsFired / Units`.  
Лог: M.2.9.  
PASS: доля стрелявших объясняется разрывами, не «NoWeapon у всех».  
Status: можно сейчас (сводка).

**D-25 ArmFatigue**  
Симптом: `ARM_FATIGUE_EFFECT` aimMultiplier до 1.41.  
Первый разрыв: нет — ожидаемо #14B.  
Класс: `ArmFatigueMath`.  
Этап: #14B validation. Не nerf.  
Автотест: `ReadinessBalanceTests`.  
Лог: корреляция fatigue × time-to-first-shot.  
PASS: telemetry есть; баланс не трогать без отдельной команды.  
Status: `DEFERRED_BY_DESIGN` (не баг).

**D-26 Scheduler budget=20**  
Симптом: `TACTICAL_SCHEDULER budget=20 used=20` при 40 юнитах.  
Первый разрыв: intentional LOD. Не путать с AI bug.  
Класс: `TacticalLodMath`.  
Этап: Optimization. Тесты: `TacticalLodTests`.  
Лог: starved unit ids + tick latency.  
PASS: видно, кто отложен.  
Status: diagnostic gate.

**D-27 COVER_CACHE затопил timeline**  
Симптом: 40529/56193 строк.  
Первый разрыв: кадровая запись без смены решения.  
Класс: `UnitActionLog.CoverCache`, cover cache writer.  
Этап: Diagnostics only.  
Автотест: timeline share COVER_CACHE < порога (напр. 5%) или только SUMMARY.  
Лог: `COVER_CACHE_SUMMARY` за период.  
PASS: timeline = decision changes.  
Status: **можно сейчас**.

**D-28 GATE fail не в timeline**  
Симптом: timeline GATE только Success; fail в unit-файлах.  
Первый разрыв: `LogGate` timeline только на success.  
Класс: `UnitWeaponFireController.LogGate`.  
Этап: Diagnostics only.  
Автотест: session counters NotAimed / NoVisibleTarget.  
Лог: aggregate в `_index`; optional timeline на **смену** reject.  
PASS: сессия отвечает, сколько reject и каких.  
Status: **можно сейчас**.

**D-29 Detecting не становится Detected**  
Симптом: VISION `det=Detecting` 293, `Undetected` 925; Detected в счётчике нет.  
Первый разрыв: detection commit vs logging (пишем только переходы?).  
Класс: detection math / `UnitVision`.  
Этап: Perception diagnostic. Не ретюнить Q.  
Автотест: контакт с Q стабильно высоким → Detected за T.  
Лог: `det=` + `p=` + commit.  
PASS: Detected либо появляется, либо лог явно говорит «Detecting-only channel».  
Status: diagnostic gate.

**D-30 SNAP NoWeapon — ложный default**  
Симптом: SNAP `gate=NoWeapon` 4237/5000 при живых стволах у стрелявших.  
Первый разрыв: `LastShotAttemptResult` default `NoWeapon`, SNAP его печатает.  
Класс: `UnitWeaponFireController` (`m_LastShotAttemptResult`), SNAP writer.  
Этап: Diagnostics first.  
Автотест: SNAP различает `neverAttempted` vs `NoWeapon`.  
Лог: `lastAttempt=` `hasWeaponDef=`.  
PASS: молчание 30 юнитов не объясняется одним NoWeapon.  
Status: **можно сейчас**.

**D-31 Нет DecisionId на цепочке**  
Симптом: SELECT / G6 / DISC / GATE / SHOT не склеить одним id; AimPoint «чей» неясно (D-13, D-14, D-20).  
Первый разрыв: observability, не gameplay.  
Класс: `UnitActionLog` / `UnitActionLogSession`.  
Этап: Diagnostics only.  
Автотест: Play: хотя бы один эпизод Fire с одним DecisionId на SELECT→SHOT.  
Лог: M.2.11 поле `DecisionId`.  
PASS: можно пройти цепочку без ручного join по времени.  
Status: **можно сейчас**.

### M.2.3 Navigation diagnostic

```text
NAV
unit= command= destination= destinationSource=
pathStatus= pathComplete= hasPath= hasValidRemaining=
remaining= velocity= arrivalState= failureReason=
```

Запрещено: `PathComplete == true` ⇒ `remaining` конечен. `remaining=inf` = `NAV_REMAINING_INVALID`, не arrival.

### M.2.4 Tactical position diagnostic

```text
POSITION
unit= zoneId= zoneType= source=
candidateCount= usableCandidateCount=
threatDirection= desiredPosition= desiredFacing= exposureMode=
navValid= capsuleValid= reason=
```

Различать: `NoZone` | `ZoneExists_NoUsablePosition` | `DesiredPositionValid` | `DestinationSent` | `NavReached` | `PositionAcquired` | `Occupied`. Не сводить в `cover=0`.

`C0` классифицируется отдельно: `RealCoverSlot` | `DestOnlySentinel` | `MissionDestination` | `NullFallback`. C0 никогда не RealCoverSlot. Поля Destination / CoverPosition / TargetPosition / MissionDestination не сливать.

```text
POSITION_DECISION unit= request= source= target= zone= candidate=
desiredPosition= destination= coverPosition= targetPosition=
missionDestination= distanceToTarget= distanceToDestination= reason=
COVER_DESTINATION unit= coverRequest= coverSource= coverId= coverValid=
coverIdentity= desiredPosition= destination= fallback= fallbackReason=
legacyCoverCandidateId= region= candidatePosition= candidateSource=
COVER_QUERY unit= region= geometryVersion= zoneCount= surfaceCount=
openingCount= cornerCount= obstacleCount= usableNow= reason=
MOVE_REQUEST unit= command= destinationSource= destination=
currentPosition= distanceToDestination= distanceToEnemy=
distanceToMissionPoint= destinationIsNearEnemy=
POSITION_STATE unit= state= previous= source= destination= distance= cover=
ARRIVAL_FAILURE reason=   (Unknown запрещён, если вход классифицирован)
SPATIAL_CONVERGENCE unit= nearestAlly= sameDestination= sameCover=
sameMissionPoint= nearestAllyOnFireRay= alliesWithin1m= alliesWithin2m=
COMBAT_RANGE kind=FireCandidate|Los|Aim|GateValid|Shot distanceToEnemy=
```

Occupancy events: Requested Reserved Approaching NavReached Acquired Occupied Released Invalidated. `Acquired ≠ Occupied`. Термин **SPATIAL_CONVERGENCE**, не formation (#16 закрыт).

### M.2.5 Search diagnostic

```text
SEARCH_TRANSITION unit= from= to= reason= evidenceType=
evidencePosition= areaCenter= areaRadius= candidateCount=
selectedCandidate= distanceToCandidate= previousSearchId=
SEARCH_EXIT reason= HostileVisible|Exhausted|Expired|NewCommand|Emergency
```

Отличить завершённый Search от пилы Search→Attack→LostCurrentTarget.

### M.2.6 Target diagnostic

```text
TARGET_SWITCH unit= oldTarget= newTarget= oldScore= newScore=
delta= switchThreshold= reason=
aiEngageTarget= combatSelectedTarget=
visibleNow= aimPointValid= los= lofSuppressed=
```

Счётчик `AI_TARGET_COMBAT_TARGET_MISMATCH`. Причины: `NewTargetHigherScore` `TargetInvalid` `TargetLostLOS` `LOFSuppressed` `RelationshipChanged` `IdentityChanged` `MissionTargetChanged`.

### M.2.7 Identity / RoE diagnostic

```text
IDENTITY unit= target= previousIdentity= newIdentity=
visualEvidence= identityProgress= commitThreshold= relationship=
ROE unit= target= policy= relationship= identity=
immediateThreat= result= reason=
```

Unknown ≠ Friendly. UnknownNotAllowed ≠ NoContact.

### M.2.8 Fire diagnostic

Один `SHOT_ATTEMPT` (или обогащённый CADENCE+GATE) на попытку:

```text
unit= target= aimPoint= aimPointAge= distance=
weapon= weaponClass= resolvedRange= workingRange=
readiness= weaponPose= aimProgress= disciplineNeedAim=
g6State= relationship= roe= los= lof= friendlyBlock=
barrelAngle= barrelTolerance= gateResult= gateReason=
result= hitTarget= hitOther= hitEntity= hitBodyZone=
DecisionId=
```

### M.2.9 Сессионные counters в `_index.txt`

Counts и rates (`per_unit` / `per_minute` / `per_shot` / `per_engagement`):

```text
Units Shots HitsTarget HitsWorld
TargetSwitches TargetSwitchesPerUnit AICombatTargetMismatch
AttackSearchTransitions SearchStarts SearchExits
InvalidNavigationState PathCompleteRemainingInf
NoDesiredPosition NoCoverZone EmergencyCoverNone
UnknownVisible HostileVisible IdentityCommits ROEDenied
G6Track G6Aim G6Fire
GateDenied NotAimed NoVisibleTarget NoWeapon
HighReadyDuringSearch ReadinessAim AimProgressBelowGate
FriendlyLoFBlocks UnitsFired
FirstScanAt FirstObservedAt FirstIdentityCommitAt FirstFireAt
```

### M.2.10 Timeline не dump

`_timeline.log` — смена состояния и важные reject. Не каждый COVER_CACHE query.

```text
COVER_CACHE_SUMMARY region= queries= hits= misses=
candidateCount= rebuilds= invalidations=
```

одной строкой за период / событие.

### M.2.11 Новые диагностические идентификаторы

Минимальная трасса эпизода — одно `DecisionId` на:

```text
SELECT → G6 → READINESS → POSITION → DISC → GATE → SHOT
```

Поля: UnitId SessionId Time TargetId AI.EngageTarget Combat.SelectedTarget Relationship Identity Threat VisibleNow HasUsefulMemory ThreatDirection DesiredPosition DesiredFacing CurrentPosition DistanceToTarget DistanceToDesired Readiness WeaponPose AimProgress G6State DisciplineDecision GateResult ShotResult.

## M.3 Target Continuity & Contact Consistency (SELECT/GATE PASS, D-15 PASS)

Stage 0 закрыт как диагностика. SELECT/GATE Play `Infantry_20260830_135027`: KEEP+null=0, HigherScore+null=0, `NoVisibleTarget=0`, SPAWN_SUMMARY 10/10/20. D-15 Play `Infantry_20260830_142612`: LoF честный; retention не корень. Cover solver (**#13.2D**) не открывать. Следующий слой — **D-01**.

Источник: Play `Infantry_20260830_124651` → wiring → `135027`. Порядок:

```text
STAGE 0 Diagnostic Foundation                 ✅ PASS (observability)
    ↓
M.3.1 D-13 SELECT Keep | Switch | Clear       ✅ Play PASS (KEEP+null / HigherScore+null)
    ↓
M.3.2 GATE FireDecisionContext snapshot       ✅ Play PASS (NoVisibleTarget=0, vis1+NoContact=0)
    ↓
M.3.3 D-12 authoritative SPAWN                ✅ SPAWN_SUMMARY; canonical file WIRED
    ↓
M.3.5 D-15 LoF Integrity                      ✅ PASS Play 142612 (fork E: свои на луче)
    ↓
M.4   D-01 Position Convergence Diagnostic    ✅ PASS `145157` (B+C)
    ↓
D-08B Zone usability                          ✅ PASS B2 `151250`
D-14NAV Path completion diagnostic            ✅ PASS C `151250`
    ↓
R-14NAV.1 PathComplete / ArrivalEligible      ✅ counting PASS; Reached FAIL `153625`
    ↓
R-14NAV.2 POSITION_ACQUIRE → Reached          ← СЕЙЧАС (до Stop; диск 0.60 не крутить)
    ↓
40-unit Play                                  Reached>0; POSITION_ACQUIRE ≈ Reached
    ↓
#13.2D.1–.5 LIBRARY PASS; #13.2D.6 FROZEN (242/0 + 49/0 + 40-unit 185942)
    ↓
#13.2D.7 Window Solver FROZEN (292/0 + 60/0 + 40-unit 194353; CanFireThrough ≠ Fire)
    ↓
#13.2D.8 DesiredFacing FROZEN (323/0 + 51/0 + 40-unit 204655; ThreatDirection ≠ DesiredFacing)
    ↓
#13.2D.9 ExposureMode FROZEN (361/0 + 20/0 + 40-unit 212904; Corner ≠ Peek)
    ↓
#13.2D.10 Surface End suitability FROZEN (400/0 + 51/0 + 40-unit 215959; Surface end ≠ Edge)
    ↓
#13.2D.11 Shared geometry FROZEN (428/0 + 34/0 + 40-unit 222543; 1 geometry + 10 solves)
    ↓
#13.2D.12 Event-driven FROZEN (468/0 + 16/0 + 40-unit 231553; не каждый кадр)
    ↓
#13.2E Actual Exposure Validation FROZEN (497/0 + 25/0 + 40-unit 234717; mismatch ≠ reposition)
    ↓
#13.2F.0 ZoneTacticalDestination adapter FROZEN (529/0 + 16/0 + 40-unit 001443; не Move / не C0)
    ↓
#13.2F.1 ZoneDesiredPosition → #14 FROZEN (547/0 + 21/0 + 40-unit 004441; Occupied не меняется)
    ↓
#13.2F.2 Reservation footprint FROZEN (582/0 + 17/0 + 40-unit 010919; не 16 слотов / не CandidateId)
    ↓
#13.2F.3 Multiple units / Surface FROZEN (623/0 + 21/0 + 40-unit 104319; не Group AI)
    ↓
#13.2F.4 Arrival / Acquired / Occupied FROZEN (667/0 + 28/0 + 40-unit 115709; Reached ≠ Acquired ≠ Occupied)
    ↓
#13.2F.5 Failure / Fallback FROZEN (708/0 + 31/0 + 40-unit 143538; zone + None → никогда C0)
    ↓
#13.2F.6 Final Tactical Integration FROZEN (725/0 + 38/0 + 40-unit 155802; Attack/Defense bind; Expected*=1)
    ↓
#13.2G.0 Inventory / Ownership FROZEN (20/0 + Play 15/0 + 40-unit 170242; Attack Zone; Search Legacy; no delete)
    ↓
#13.2G.1 не открыт; CoverScore / point-path не улучшать
```

Заморожено: IdentifyTime 4.0, commit 0.50, SwitchThreshold 0.45, G6, Search 2.0, RPM, #13.2D, слияние `AI.EngageTarget` и `Combat.SelectedTarget`, «держать цель ещё 0.5 с».

D-11 (RoE `UnknownNotAllowed` при LOS) **не reopen**: при Identity=Unknown контракт верен. GATE-противоречие `visibleNow=1` + `NoContact` чинится M.3.2: `HasEngageableVisibleTarget` больше не равен G6 Fire; GATE читает `FireDecisionContext` того же DecisionId.

### M.3.1 SELECT result contract

Production: `SelectFromContactsUnguarded` возвращает `TargetSelectionResult`. LoF, который обнуляет цель после HigherScore, становится **Clear / LoFSuppressed**, не KEEP+HigherScore+none.

```text
TargetSelectionResult
{
    Decision: Keep | Switch | Clear
    PreviousTarget
    SelectedTarget
    PreviousScore
    SelectedScore
    Reason
    DecisionId
}

Keep   => SelectedTarget != none
Switch => SelectedTarget != PreviousTarget
Clear  => SelectedTarget == none
         SelectedScore = −∞ (явный Clear)
         Reason ∈ NoEligibleTarget | CurrentTargetInvalid | LoFSuppressed | TargetLost | …
         Reason ≠ HigherScore
```

`TARGET_CLEAR` пишет oldTarget + reason. `TARGET_RELATION` наблюдает aiTarget/combatTarget без merge.

Код: `TargetSelectionResult` / `TargetSelectionResultMath` / `TargetSelector`. EditMode: `Diagnostics.Tests.TargetSelectionResultTests`, `TargetClearLogTests`, `TargetRelationTests`. Меню: `Tools/Tests/Run Target Continuity (EditMode)`.

### M.3.2 FireDecisionContext / GATE

Факт Stage 0: `SHOT_ATTEMPT visibleNow=1 los=1 identity=Hostile` и `gate=NoContact/NoVisibleTarget`, потому что контактный GATE требовал G6 Fire.

```text
FireDecisionContext { DecisionId, EngagementId, TargetId, VisibleNow, AimPointValid, LOS,
                      Identity, Relationship, ImmediateThreat, AimPoint, AimPointAge }
visibleNow=1 + target valid + LOS=1 + Hostile  →  NoContact невозможен
```

GATE не выбирает новый контакт. G6 Fire по-прежнему условие выстрела через discipline / `HasFireContactIntent`, не через «есть ли цель».

Код: `FireDecisionContext`, `FireContactConsistencyMath`, `CombatContactBinding`, `UnitWeaponFireController`. Тесты: `FireContactConsistencyTests`, `CombatContactBindingTests`.

### M.3.3 D-12 SPAWN

`_index` больше не пишется в `GetOrCreateWriter` до конфига. Authority = SPAWN (`side/team/look/weapon/ai/roe/rank/spawnMarker`), затем index row, на Close — `SPAWN_SUMMARY Player= Enemy= Neutral=`. Файл юнита: `<side>/<Callsign>_<UnitId>.log` после NoteSpawn; строки до SPAWN буферизуются. Код: `SpawnTelemetryContract`, `UnitActionLogSession.NoteSpawn`. Тесты: `SpawnTelemetryContractTests`.

### M.3.4 NAV PathComplete+inf

Уже: `UnitDiagnosticNav` → `InvalidNavigationState`, не arrival. Тесты `PathComplete_WithInfiniteRemaining_IsInvalid`. **#14 movement не менять.**

### M.3.5 D-15 LoF Integrity

`LineOfFireQuery` — SphereCast с **явным LayerMask**. Own body/weapon игнорируются (`selfHitIgnored`). Friendly и Neutral на луче → `Suppressed` (не `NoContact`). Мир без `UnitBodyHitZone` не режет цель (current contract). SELECT по-прежнему Clear на первом suppress — это измеряется (`LOF_STATE` consecutiveSuppressedTicks), не чинится hysteresis.

Play должен разложить `TARGET_CLEAR LoFSuppressed` на `RealBlocker | TransientBlocker | SelfCollider | WorldGeometry | SampleSceneGeometry | MaskError | BlockerInvalid | Unknown`.

Код: `LineOfFireQuery`, `UnitDiagnosticLineOfFire`. Тесты: `LineOfFireContractTests`, `LineOfFireLogTests`.

### M.3 Play acceptance (та же арена 40 юнитов)

```text
KEEP + null                              → 0
HigherScore + null                       → 0
visibleNow=1 + los=1 + Hostile + NoContact → 0
visibleNow=1 + NoVisibleTarget           → 0
ложный NoWeapon                          → 0
SPAWN: Player=10 Enemy=10 Neutral=20          ✅ 135027
каждый TARGET_CLEAR LoFSuppressed имеет blockerEntity/Layer/Relationship
```

После D-15 Play — развилка A–E (ложный blocker / mask / ray / агрессивный Clear / реальная линия). Не открывать #13.2D.

---


# ЧАСТЬ N. ЧТО НЕ ДЕЛАТЬ СЛЕДУЮЩИМ ШАГОМ

- ретюнить Q / память 5/30 / IdentifyTime / Threat 25/80 «чтобы AI стал умнее»;
- чинить кривые, РПГ или дисциплину увеличением обзора или E;
- целиться или стрелять в LastKnown;
- считать Threat High приказом огня;
- сливать `AI.EngageTarget` и `Combat.SelectedTarget`;
- reopen #13 выбор / occupancy / CoverScore; не улучшать point-based `#13` как будущую систему;
- reopen #14 ради Readiness, ThreatDirection, occupy или solver;
- открывать **#13.2G.1** без явного запроса; не удалять CoverCandidate / C0 / Search / Retreat / Flee / RTS на `.0`; не reopen **#13.2G.0** / **#13.2F.6**; не называть runtime-слой **#13.3**; не считать issuer occupancy; не возвращать 16 фиксированных Surface slots; не маскировать zone failure silent C0; не смешивать zone request и legacy C0;
- считать LIBRARY / EditMode закрытием функции, пока нет SCENE/PLAY PASS;
- оценивать solver по Play с `DesiredPosition=0`, пока production path не подключён;
- превращать East→Left / West→Right fixture-сцены в глобальное правило solver;
- смешивать `CanFireThrough` и Combat Fire;
- чинить симптомы арены твиком RPM / GATE / Search hysteresis / CoverScore / SwitchThreshold 0.45 «чтобы не сходились»;
- вернуть bake WallEnd / FreeEnd / PeekPoint / StandingPoint как зоны;
- оставлять две production-системы `ProtectionZone` + `CoverCandidate` после #13.2G;
- открывать #15 / группу / командир / planner, пока не сказано;
- поднимать диск occupy 0.60 из-за `OutOfTolerance` dest≠slot;
- одновременно чинить обнаружение, личность, выбор и стрельбу;
- добавлять CoverPoint_* руками;
- держать цель «ещё 0.5 с» после LoF, пока Play не доказал, что blocker transient, а не реальный.

Повесили AI и нет огня: сначала RoE (SelfDefense без ImmediateThreat), не Q.

---

# ЧАСТЬ O. КАРКАС ОДНОЙ ФРАЗЫ

Солдат видит честно в 150/300, помнит место, понимает кто это, выбирает цель сам, стреляет через RecoilOffset и дисциплину, получает задачу Attack/Defense/Search, ищет по области улики, использует **запечённые зоны укрытия** (а не авторские CoverPoint и не заранее пригодные торцы), поднимает готовность до Aim отдельно от спуска, знает направление угрозы отдельно от позиции врага, и **никогда не жмёт спуск из тактики**.

Конкретную точку runtime считает **#13.2D**. **#13.2D.1–.5 LIBRARY PASS.** **#13.2D.6–.12 FROZEN.** **#13.2E FROZEN.** **#13.2F.0–.6 FROZEN**. **#13.2G.0 FROZEN** — карта dest Attack/Defense Zone, Search Legacy; C0 на zone запрещён. **#13.2G.1 не открыт.** Production movement — **R-14NAV.2 PASS**. #13.2C не CLOSED из-за `zoneCount=507`.

---

## Журнал этого документа

| Версия | Дата | Изменение |
|--------|------|-----------|
| 1.98 | 03.09.2026 | **#17.3 FROZEN — Wound Safety Response.** Injured → MoveToSafety intent через Zone Position Solver; trigger = WoundState only. Hidden > Peek > Exposed; strictly safer; replan/cooldown; no Transform/Nav ownership. EditMode `WoundSafetyResponseTests` **41/0**; Play `WoundSafetyResponsePlay` **23/0**; 40-unit `Infantry_20260903_114528`: WOUND_SAFETY 1/1 moves=2 eval=21 osc=0; SUPPRESSION/UNDER_FIRE/WOUND_INTEGRATION 1/1; GROUP/FORMATION/CQB/WEAPON/RANK/ZONE 1/1; InvalidNoVisibleTarget=0; unknown=0; Attack/Defense=0; LoF errors=0; oscillationCount=0. `#17.4` не открыт. |
| 1.97 | 03.09.2026 | **#17.2 FROZEN — Suppression Contract.** UnderFire-only stimulus → Suppression01 0..1 (None/Low/Medium/High). Miss/hit/burst/multi-shooter на одной шкале; decay sweep 0.25s (не per-frame). Rank/Weapon/Wound не меняют raw stimulus. Не двигает юнита. EditMode `SuppressionContractTests` **37/0**; Play `SuppressionContractPlay` **26/0**; 40-unit `Infantry_20260903_102248`: SUPPRESSION 1/1 stimulus=22 units=6; UNDER_FIRE 1/1; WOUND_INTEGRATION 1/1; GROUP/FORMATION/CQB/WEAPON/RANK/ZONE 1/1; InvalidNoVisibleTarget=0; unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF errors=0; oscillationCount=0. G6/Readiness/TargetSelector/RoE/ThreatDirection не менялись. **`#17.3` OPEN next.** |
| 1.96 | 03.09.2026 | **#17.1 FROZEN — Under Fire Signal.** `CombatEvent.Gunshot` aimed at unit → decaying `UnderFire` (1.5s, coalesced). Miss≠Wound. Identity=`ResolveUnitRoot`. EditMode `UnderFireSignalTests` **32/0**; Play `UnderFireSignalPlay` **21/0**; 40-unit `Infantry_20260903_002252`: UNDER_FIRE 1/1 enter=22 exit=20 shot=158; WOUND_INTEGRATION 1/1; GROUP/FORMATION/CQB/WEAPON/RANK/ZONE 1/1; InvalidNoVisibleTarget=0; unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF errors=0; oscillationCount=0. G6/Readiness/TargetSelector/RoE/ThreatDirection не менялись. **`#17.2 Suppression Contract` OPEN.** |
| 1.95 | 02.09.2026 | **#17.0 FROZEN — Under Fire + Wound Contract.** Existing Shot/Damage → UnitHealth/InjuryResolver → `TacticalWoundContract`. EditMode `WoundContractTests` **30/0**; Play `WoundContractPlay` **22/0** (hit→Injured+CanContinue, incapacitation via existing life-state, no retreat/cover/Fire, UnderFire≠Wound); 40-unit `Infantry_20260902_234722`: WOUND_INTEGRATION 1/1 woundEvents=1 validWoundTransitions=1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; CQB_POSITION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; ZONE_TACTICAL 1/1; InvalidNoVisibleTarget=0; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. Rank/Weapon/G6/Readiness не менялись. **`#17.1 Under Fire Signal` OPEN.** Suppression не открыт. |
| 1.94 | 02.09.2026 | **#16 FROZEN — Full Group + CQB Regression.** EditMode `GroupCqbFullRegressionTests` **37/0**; frozen suites `.0–.5` **216/0**; Play `GroupCqbFullRegressionPlay` **64/0** (2 groups, openings 338/341, 4 formations, Threat L/R, Broken/unavailable, MOVE=0 FIRE=0, cqbTransformWrites=0 cqbMoveCalls=0 cqbReservations=0, oscillationCount=0); 40-unit `Infantry_20260902_224009`: GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; CQB_POSITION_DISTRIBUTION 1/1 emitted=18 positionCandidatesGenerated=1003 cqbTransformWrites=0 cqbMoveCalls=0 cqbReservations=0; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; ZONE_TACTICAL 1/1; InvalidNoVisibleTarget=0; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **`#16.6` не существует.** **`#17.0` OPEN.** |
| 1.93 | 02.09.2026 | **#16.5 FROZEN — CQB Position Distribution.** EditMode `CqbPositionDistributionTests` **36/0**; Play `CqbPositionDistributionPlay` **34/0** (left→Right, mirror, Opening-frame rotate, unavailable skip, MOVE=0 FIRE=0 transformWrites=0 reservations=0); 40-unit `Infantry_20260902_221615`: CQB_POSITION_DISTRIBUTION 1/1 emitted=25 positionCandidatesGenerated=1121 transformWrites=0 cqbReservations=0; groups 1/2 openings 338/341; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; CQB_ENTRY_CONTRACT 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **`#16 FREEZE` следующий; `.6` не открывать.** |
| 1.92 | 02.09.2026 | **#16.5 OPEN — CQB Position Distribution.** Preferred Lead/Left/Right/Follow around Opening. Не Destination/reservation/Transform. Не slice-the-pie. EditMode `CqbPositionDistributionTests`; Play `CqbPositionDistributionPlay`. **Не FROZEN** до EditMode/Play/40-unit. **`#16 FREEZE` не открыт.** |
| 1.91 | 02.09.2026 | **#16.4 FROZEN — CQB Entry Contract.** EditMode `CqbEntryContractTests` **37/0**; Play `CqbEntryContractPlay` **42/0** (left→Right, mirror Right→Left, Opening-frame ≠ world axes, unavailable B); 40-unit `Infantry_20260902_214743`: CQB_ENTRY_CONTRACT 1/1 emitted=115 transformWrites=0 reservations=0 directGroupMoveCalls=0; groups 1/2 openings 338/341; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; GROUP_COHESION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. **#16.5 не открыт.** |
| 1.90 | 02.09.2026 | **#16.4 OPEN — CQB Entry Contract.** Opening + jambs + CornerPocket + ThreatDirection → immutable `CqbEntryContract` (side/lead/sequence). Не Move/Fire/Aim/reservation/Transform. Не slice-the-pie. EditMode `CqbEntryContractTests`; Play `CqbEntryContractPlay`. **Не FROZEN** до EditMode/Play/40-unit. **#16.5 не открыт.** |
| 1.89 | 02.09.2026 | **#16.3 FROZEN — Group Cohesion / Tactical Movement.** EditMode `GroupCohesionTests` **38/0**; Play `GroupCohesionPlay` **30/0** (Column/#14 move, North→East, Strained без teleport, Broken без corruption); 40-unit `Infantry_20260902_210346`: GROUP_COHESION 1/1 emitted=4 intent=2 transformWrites=0 reservations=0 directGroupMoveCalls=0; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; FORMATION_BIAS 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=1 (как #16.0/#16.1). **#16.4 / CQB не открыты.** |
| 1.88 | 02.09.2026 | **#16.3 OPEN — Group Cohesion / Tactical Movement.** CohesionState + GroupMovementIntent. Не Transform-follow, не #14 rewrite, не CQB. EditMode `GroupCohesionTests`; Play `GroupCohesionPlay`. **Не FROZEN** до EditMode/Play/40-unit. |
| 1.87 | 02.09.2026 | **#16.2 FROZEN — Formation Bias / Candidate Scoring.** EditMode `FormationBiasTests` **38/0**; Play `FormationBiasPlay` **38/0** (Formation×Weapon conflict, influence 0/default/strong, invalid/reservation/formation-change, MOVE=0 FIRE=0, transformWrites=0, reservations=0, FORMATION_BIAS=2); 40-unit `Infantry_20260902_202255`: FORMATION_BIAS emitted=1034 formationBiasApplied=1248 formationTransformWrites=0 formationReservations=0 Expected/Actual=1/1; GROUP_CONTRACT 1/1; FORMATION_DISTRIBUTION 1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=0. Formation bias не override, не validity, не Transform, не reservation. **#16.3 / CQB не открыты.** |
| 1.86 | 02.09.2026 | **#16.2 OPEN — Formation Bias / Candidate Scoring.** Узкий score signal поверх #16.1 geometry. Не override, не validity, не reservation, не Transform, не CQB. EditMode `FormationBiasTests`; Play `FormationBiasPlay`. **Не FROZEN** до EditMode/Play/40-unit. |
| 1.85 | 02.09.2026 | **#16.1 FROZEN — Formation Distribution.** EditMode `FormationDistributionTests` **32/0**; Play `FormationDistributionPlay` **63/0** (1+4, Column/Line/Wedge/CompressedColumn + North→East, Transform delta=0, MOVE=0 FIRE=0, reservation=0, GROUP_FORMATION=4, FORMATION_DISTRIBUTION=5); 40-unit `Infantry_20260902_191546` (~467 с): FORMATION_DISTRIBUTION emitted=2 formationCandidatesGenerated=1129 formationTransformWrites=0 formationReservations=0 Expected/Actual=1/1; GROUP_CONTRACT created=2 membersAssigned=10 membershipValid=1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=1 (как в #16.0; Rank не тюнился). Formation не пишет Transform и не резервирует. **#16.2 / CQB не открыты.** |
| 1.84 | 02.09.2026 | **#16.1 OPEN — Formation Distribution.** Formation intent → member-specific candidate preference. Не Transform, не reservation, не CQB, не selection winner. EditMode `FormationDistributionTests`; Play `FormationDistributionPlay`. **Не FROZEN.** **#16.2 / CQB не открыты.** |
| 1.83 | 02.09.2026 | **#16.0 FROZEN — Group Contract.** EditMode `GroupContractTests` **35/0**; Play `GroupContractPlay` **56/0** (1+4, Column/Line/Wedge/CompressedColumn, позиции не двигались, MOVE=0 FIRE=0); 40-unit `Infantry_20260902_164922` (~428 с): GROUP_CONTRACT created=2 formation=2 intent=2 membersAssigned=10 membershipValid=1 Expected/Actual=1/1; WEAPON_TACTICAL_INTEGRATION 1/1; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1; InvalidNoVisibleTarget=0; ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. oscillationCount=1 (один A→B→A, не цикл; Group не пишет Transform/Fire/selection). RTS FormationType не использован. **#16.1 / CQB не открыты.** |
| 1.82 | 02.09.2026 | **#16.0 OPEN — Group Contract.** Leader/Members/Formation/Spacing/Role/Sector как групповое намерение, не Transform-follow. Formation ≠ reservation. CQB не открыт. EditMode `GroupContractTests`; Play `GroupContractPlay`. Zone/Weapon/Rank/G6 не менялись. **Не FROZEN.** **#16.1 / CQB не открыты.** |
| 1.81 | 02.09.2026 | **#15B.3 FROZEN — Rank × Weapon Integration.** EditMode `WeaponRankIntegrationTests` **34/0** (матрица 4×5, freeze-audit профилей/NoiseBand/Indifference, no hard ban); Play `RankWeaponIntegrationPlay` **46/0** (Recruit+M249 selected=2 vs Soldier+M249=3 vs Elite+Benelli=1; SVD Far; MOVE=0 FIRE=0); 40-unit `Infantry_20260902_161206` (~432 с): WEAPON_TACTICAL_INTEGRATION 1/1 profilesApplied=20 neutralFallback=0 weaponDistinctProfiles=4; RANK_BEHAVIOUR 1/1; RANK_DECISION 1/1 emitted=1940 Recruit/Soldier/Corporal/Veteran/Elite>0 Neutral=0; WEAPON_RANK_POSITION_DECISION 1/1 emitted=1940 weaponProfilesApplied=20 rankProfilesApplied=1940 neutralWeaponFallback=0 neutralRankFallback=0 oscillationCount=0; InvalidNoVisibleTarget=0 (сырой NoVisibleTarget=1, visibleNow=0 P09 — expected refusal); ZONE_TACTICAL 1/1; POSITION_PRODUCTION_PATHS unknown=0; Attack/Defense consumer=0; LEGACY_BOUNDARY 0; LoF WorldGeometry/SampleScene/MaskError/Unknown=0. Параметры не тюнились. **#15B FREEZE.** **#16 не открыт.** |
| 1.80 | 02.09.2026 | **#15B.3 OPEN — Rank × Weapon Integration / Freeze.** Сборка `#15A`+`#15B.0–.2` без новых параметров. Телеметрия `WEAPON_RANK_POSITION_DECISION`. EditMode `WeaponRankIntegrationTests`; Play `RankWeaponIntegrationPlay`. G6/Readiness/RoE/Zone Solver/`WeaponTacticalProfile` values не менялись. GATE invalid vis1+NoVisibleTarget. **Не FROZEN.** **#16 не открыт.** |
| 1.79 | 02.09.2026 | **#15B.2 FROZEN — Rank → Fallback / Reposition Discipline.** EditMode `RankFallbackDisciplineTests` **39/0**; Play `RankFallbackPlay` **41/0** (M249 t0 A→t1 invalid→t3 B: Recruit 2→3, Soldier/Corporal 3→2; reservation DeniedNext; oscillation=0; MOVE=0 FIRE=0); 40-unit `Infantry_20260902_153738` (~425 с): RANK_BEHAVIOUR 1/1, RANK_DECISION 1/1 emitted=1765 rankDistribution Recruit/Soldier/Corporal/Veteran/Elite все >0 Neutral=0, RANK_FALLBACK Expected/Actual=1/1 emitted=0 fallbackCount=0 repositionCount=0 oscillationCount=0 reEvaluation=1745, InvalidNoVisibleTarget=0 NoWeapon=0, ZONE_TACTICAL 1/1, POSITION_PRODUCTION_PATHS unknown=0 Expected/Actual=1, LEGACY_CONSUMER Attack/Defense=0, LEGACY_BOUNDARY 0, LoF WorldGeometry/SampleScene/MaskError/Unknown=0. G6/Readiness/RoE/Zone Solver/`WeaponTacticalProfile` не reopen. **Дальше: #15B.3 — не открыт.** |
| 1.78 | 02.09.2026 | **#15B.2 OPEN — Rank → Fallback / Reposition Discipline.** `RankFallbackEvaluator` + `UnitRankFallbackState`: NoiseBand / keep-current / Classify существующих loss reasons. Production `ApplyStabilityHold` + `RANK_FALLBACK` / `RANK_REEVALUATION`. EditMode `RankFallbackDisciplineTests`; Play `RankFallbackPlay`. G6/Readiness/RoE/Zone Solver/`WeaponTacticalProfile` не менялись. GATE invalid vis1+NoVisibleTarget. **Не FROZEN.** **#15B.3 не открыт.** |
| 1.77 | 02.09.2026 | **Arena rank cycle.** `CombatTestArenaSpawner` назначает combat-юнитам ранг циклически по слоту (Recruit/Soldier/Corporal/Veteran/Elite), не Random. Neutral без cycle. EditMode `RankBehaviourContractTests` **34/0**. 40-unit `Infantry_20260902_150819`: rankDistribution Recruit/Soldier/Corporal/Veteran/Elite все >0, Neutral=0, InvalidNoVisibleTarget=0. `#15B.1` контракт не reopen. |
| 1.76 | 02.09.2026 | **#15B.1 FROZEN — Rank → Decision Quality.** EditMode `RankDecisionQualityTests` **34/0**; Play `RankDecisionPlay` **21/0** (M249 Recruit selected=2 vs Corporal/Soldier=3, role LmgSupport); 40-unit `Infantry_20260902_144533`: RANK_BEHAVIOUR 1/1, RANK_DECISION 1/1 emitted=1710 rankDistribution Soldier=1710 (арена без явного Recruit), InvalidNoVisibleTarget=0 NoWeapon=0, ZONE_TACTICAL 1/1, POSITION_PRODUCTION_PATHS unknown=0 Expected/Actual=1, LEGACY_CONSUMER Attack/Defense=0, LEGACY_BOUNDARY 0, LoF WorldGeometry/SampleScene/MaskError/Unknown=0, THREAT_DIRECTION violations=0. G6/Readiness/RoE/Zone Solver/`WeaponTacticalProfile` не reopen. **Дальше: #15B.2 — не открыт.** |
| 1.75 | 02.09.2026 | **#15B.1 OPEN — Rank → Decision Quality.** `RankDecisionEvaluator` поверх уже посчитанного weapon preference (`PreferenceAdherence` / `DecisionStability` / `FallbackDiscipline`). Neutral = identity. Production: `CommitRankedSolve` → rank order → reservation. Телеметрия `RANK_DECISION`. EditMode `RankDecisionQualityTests`; Play `RankDecisionPlay`. G6/Readiness/RoE/Zone Solver/`WeaponTacticalProfile` не менялись. GATE invalid vis1+NoVisibleTarget. **Не FROZEN.** **#15B.2 не открыт.** |
| 1.74 | 02.09.2026 | **#15B.0 FROZEN — Rank Behaviour Contract.** EditMode `RankBehaviourContractTests` **31/0**; Play `RankBehaviourPlay` **22/0**; 40-unit `Infantry_20260902_140117` (~423 с): `RANK_BEHAVIOUR 1/1`, NoWeapon=0, vis1+NoVisibleTarget=0. Сырой GATE `NoVisibleTarget=1` — P02 Player M249 Soldier, `visibleNow=0` `los=1` `lof=1` `aimPointValid=1` `g6State=Aim` → `NoVisibleTarget` `fire=0`: expected G6 refusal, не violation. G6/Rank не ретюнились. Housekeeping: `ExpectedNoVisibleTarget` / `InvalidNoVisibleTarget`; freeze-gate = только invalid. **Дальше: #15B.1 — не открыт.** |
| 1.73 | 02.09.2026 | **#15B.0 OPEN — Rank Behaviour Contract.** `RankBehaviourProfile` + `RankBehaviourProfiles` (Recruit/Soldier/Corporal/Veteran/Elite/Neutral) + `RankBehaviourEvaluator`. Mapping от существующих rank assets (`Rank_Veteran`=Corporal). Rank не меняет `WeaponTacticalProfile`. Missing → Neutral ≠ NoPosition. Production: `UnitRankBehaviourProfile` + `RANK_BEHAVIOUR`. Selection/G6/Readiness/RoE не подключены. EditMode `RankBehaviourContractTests`; Play `RankBehaviourPlay`. **Не FROZEN.** |
| 1.72 | 02.09.2026 | **#15A FROZEN (.0–.3).** Приёмка Unity MCP: EditMode `WeaponPositionPreferenceTests`+`WeaponTacticalRuntimePreferenceTests`+`WeaponTacticalPositionSelectionTests` **78/0**; Play `WeaponTacticalPreferencePlay` **32/0**; 40-unit `Infantry_20260902_131847` (~412 с): `WEAPON_TACTICAL_INTEGRATION 1/1`, `ZONE_TACTICAL 1/1`, `POSITION_PRODUCTION_PATHS zone=32 legacy=220 unknown=0 Expected=1 Actual=1`, Attack/Defense consumer=0, `LEGACY_BOUNDARY violations=0`, GATE NoVisibleTarget=0 NoWeapon=0, LoF WorldGeometry/SampleScene/MaskError/Unknown=0, THREAT_DIRECTION violations=0; `profilesApplied=20 neutralFallback=0 weaponDistinctProfiles=4`; `selectionCount=1584`; бой selections=1015/shots=121. Armed timeline: M4 GenericRifle, M249 LmgSupport, SVD/Sniper762 SniperDmr, BenelliM4 ShotgunCqb. Solver/G6/Readiness/ThreatDirection/DesiredFacing не reopen. **Дальше: #15B Rank Behaviour — не открыт.** |
| 1.71 | 02.09.2026 | **#15A.3 OPEN — Tactical Position Selection.** `WeaponTacticalPositionSelection` + `WeaponTacticalPositionSelector`: rank valid candidates then reserve; result = Candidate/PreferenceScore/Rank/ReservationResult/Selected (профиль не decision). Production `CommitRankedSolve` пишет `WEAPON_POSITION_SELECTION` и счётчики selectionCount / reservationFallbackCount. Нет CoverScore и нет role→NoPosition. EditMode `WeaponTacticalPositionSelectionTests`; Play selection + occupied preferred. **Прогоны НЕ ВЫПОЛНЕНЫ.** **#15B не открыт.** |
| 1.70 | 02.09.2026 | **#15A.2 OPEN — Runtime Weapon Tactical Preference Selection.** `WeaponTacticalRuntimeBinding` читает `UnitWeaponRuntime` / `UnitEquipment` и мапит через `FromWeapon`. `UnitWeaponTacticalProfile.SyncFromWeapon`. Production: solver options (до 4, exclusion) → deterministic Rank → reservation retry. Телеметрия `profilesApplied / neutralFallback / weaponDistinctProfiles`. EditMode `WeaponTacticalRuntimePreferenceTests`; Play fixture расширен (4 candidates + FromWeapon). Solver / G6 / Readiness / ThreatDirection / DesiredFacing / Rank не менялись. **Не FROZEN** — EditMode+Play+40-unit. |
| 1.69 | 02.09.2026 | **#15A.1 FROZEN — Profile → Tactical Position Preference.** Профиль ранжирует допустимые zone-позиции, не запрещает их (`strength=1 ≠ запрет`). Solver / CoverScore / ThreatDirection / DesiredFacing / Exposure / G6 / Readiness не менялись. Rank не вход. Production .1 — observation emit на ready zone destination (`EmitWeaponPositionPreference`); multi-candidate ranking перед reservation — evaluator + fixtures, полный loop отложен на **#15A.2 (не открыт)**. Приёмка: EditMode `WeaponPositionPreferenceTests` **33/0**; Play `WeaponTacticalPreferencePlay` **14/0**; 40-unit `Infantry_20260902_112916` — `WEAPON_TACTICAL_INTEGRATION emitted=88 Expected=1 Actual=1`, zone=53 unknown=0, Attack/Defense consumer=0, GATE/LoF/LEGACY_BOUNDARY чистые. Арена emit Neutral (`weapon=none`) без `FromWeapon` на loadout — как .0 `profilesLoaded=0`, не блокер freeze. SampleScene: `TacticalWorld.m_EnableZoneTacticalIntegration=1` (YAML restore 02.09). **Дальше: #15A.2 или #15B — не открыты.** |
| 1.68 | 02.09.2026 | **#15A.1 OPEN — Profile → Tactical Position Preference.** Введён чистый preference layer: `WeaponPositionCandidate`, `WeaponPositionPreference`, `WeaponPositionPreferenceEvaluator` (Evaluate + Select; strength 0 → neutral; strength 1 → preference not restriction; unavailable preferred → next ranked). `WeaponTacticalZonePreference` — тонкий bridge для ranking/telemetry. Production pass-through: `UnitAIController.EmitWeaponPositionPreference` на ready zone destination (observation only; multi-candidate ranking — в fixtures). Телеметрия `WEAPON_POSITION_PREFERENCE` + `WEAPON_TACTICAL_INTEGRATION Expected=1`. Timeline пишет preference channel. EditMode **WeaponPositionPreferenceTests ~33** (`Tools/Tests/Run Weapon Position Preference (EditMode)`). Play `WeaponTacticalPreferencePlay` origin 11200 (`Tools/Tests/Run Weapon Tactical Preference (Play)`). Zone Solver / ThreatDirection / DesiredFacing / Exposure / G6 / Readiness не тронуты. Rank НЕ вход (#15B). **Не FROZEN** — ожидается EditMode PASS + Play PASS + 40-unit `ExpectedWeaponTacticalIntegration=1`. |
| 1.67 | 01.09.2026 | **#15A.0 FROZEN — Weapon Tactical Profile Contract.** Введён отдельный `WeaponTacticalProfile` (readonly, deterministic): Role / PreferredDistance+Tolerance / PreferredSectorWidth / PreferredLOSStability / CQBSuitability / OpenAreaSuitability / PositionStabilityPreference / ExposureTolerance / PreferenceStrength. Role ≠ Class: `WeaponTacticalProfiles.FromWeapon(WeaponDefinition)` one-way (Shotgun→ShotgunCqb; LMG/HMG/AGL→LmgSupport; SniperRifle/Dmr/Marksman→SniperDmr; остальное→GenericRifle; null→Neutral). Default = Neutral (strength 0, missing profile ≠ NoPosition ≠ Fire disabled). Разделение физики и тактики: WorkingRange / EffectiveRange / OpticRange не тронуты. Rank НЕ вход (#15B). Zone/DesiredPosition/Exposure/ThreatDirection — только dependency contract, solver не меняется, movement не вызывается, G6/Readiness/RoE не затронуты. Телеметрия `WEAPON_TACTICAL_PROFILE` (описание preference, не решение) + `_index` линия `profilesLoaded / Expected=0 / Actual=0`. 4 базовых профиля: GenericRifle (Mid, универсальность, strength 0.35), LmgSupport (Far, Wide, stability 0.8, strength 0.7), SniperDmr (Far, Narrow, LOS 0.9, strength 0.9), ShotgunCqb (Near, CQB 0.9, strength 0.75). EditMode **WeaponTacticalProfileTests 26/0**; Play `WeaponTacticalProfilePlay` **16/0**; полный G-пакет **1018/1017** (единственный фейл pre-existing E2); 40-unit `Infantry_20260901_213727` — все baselines чисты + `WEAPON_TACTICAL_PROFILE profilesLoaded=0 Expected=0 Actual=0`. **Дальше: #15A.1 Profile → Tactical Position Preference (ranking, не запрет).** |
| 1.66 | 01.09.2026 | **#14C FROZEN — Threat Direction Knowledge Freeze Validation на zone path.** Контракт: None/Expected/Known/Stale; приоритет Visual > Sound > AllyReport > InitialEstimate (без усреднения направлений); Expected создаётся один раз из spawn context (Player/Enemy противоположны, Neutral — нет), не истекает; Visual LastKnown → Known, HostileLost → Stale (не None), Stale→Expected после прототипного окна; Sound/AllyReport → Known без Observed/AimPoint/Fire. Event-driven подтверждён счётчиками: `THREAT_DIRECTION resolves=203 << notifications=574` (coalescing), violations=0. EditMode **ThreatDirectionZoneRegressionTests 34/0** (изоляция в обе стороны reflection'ом: zone-цепочка без ThreatDirectionController-членов, threat-типы без zone-мутирующих членов; SameEvents_SameSnapshot; NoPollingResolve; BurstFrame; ZoneDoesNotMutateThreat). Play fixture `ThreatDirectionZoneIntegrationPlay` **21/0** (A Spawn Expected / B Visual Known / C Lost→Stale→Expected / D Sound / E Visual>Sound>Report / F Zone consumes threat — SHOT=0, G6Fire=0). Полный G-пакет **992/991** (единственный фейл pre-existing E2). 40-unit `Infantry_20260901_202905` — frozen baselines все чисты (violations=0, zone=66/legacy=260/unknown=0, Expected/ActualZoneProductionPath=1/1) + cross-layer цепочка в per-unit логах (Expected → AllyReport → Sound → zone moves ZoneDesiredPosition), бой selections=732/shots=94. Thresholds не ретюнились (Visual stale 8 с, Sound Known→Stale 4 с, Stale→Expected 4 с). **M2 = Tactical Individual COMPLETE (#13.2G + #14B + #14C FROZEN). Дальше: #15A Weapon Tactical Profiles / #15B Rank Behaviour (M3 Competent Soldier).** |
| 1.65 | 01.09.2026 | **#14B FROZEN — Readiness State Freeze Validation на migrated zone path.** Readiness ≠ WeaponPose ≠ G6 ≠ Fire ≠ AI task — подтверждено структурно (reflection: readiness-типы без zone-членов; zone-цепочка без readiness-членов) и runtime. EditMode **ReadinessZoneRegressionTests 23/0**: HostileVisible → Aim из всех 5 допустимых состояний одним переходом; Aim → RequestsFire=false, G6 ≠ Fire, SHOT=0; Gunshot → LowReady (Recruit/Soldier) / HighReady (Corporal+), никогда Aim/Fire; CombatActivity держит готовность и не заменяет intent; decay по одному rung (Aim→PreAim→HeardThreatState→CalmState), `Aim→Patrol` запрещён структурно; ArmFatigue меняет AimTime/RecoilControl/TurnTime, никогда ReadinessState; ZonePosition/movement не меняет Readiness, Readiness не запускает zone solve (в обе стороны); pose bridge совместим; Search жив. Полный G-пакет **958/957** (единственный фейл pre-existing E2). Play fixture `ReadinessZoneIntegrationPlay` **29/0** (1 unit + 1 zone + NavMesh: zone movement → readiness unchanged; HostileVisible → Aim при Fire=0; Gunshot → LowReady; combat activity hold; decay ladder реальными hold-таймингами; zone failure → readiness unchanged, owner None). 40-unit `Infantry_20260901_191122` — frozen baselines (violations=0, LEGACY_CONSUMER Attack=0/Defense=0, C0_PRODUCE Zone=0/Unknown=0, POSITION_PRODUCTION_PATHS zone=24/legacy=167/unknown=0, ExpectedZoneProductionPath=1/Actual=1, GATE/LOF 0) + readiness на zone path жив: stimulusTransitions=19, HostileVisible→Aim=10, Gunshot→LowReady=9, бой selections=1006/shots=103. Thresholds/durations не ретюнились (прототипные hold 6/4/10 с), #14 executor не переписан, Search/Retreat/Flee/RTS не мигрированы. **Дальше: #14C Threat Direction freeze validation.** |
| 1.64 | 01.09.2026 | **Аудио: roadmap реализации — §A.13.11 (AUDIO-01…AUDIO-08, OPEN).** Поэтапный план: не лезть сразу в тонкую настройку каждого wav; этапы — иерархия категорий (AUDIO-01: выстрел-якорь, взрыв выше, impact/reload/steps/clicks ниже, gear/shell фон, UI отдельно; эффекты пока не трогать), нормализация стволов (AUDIO-02: разница ≈3–5 дБ макс, сейчас 10.8; характер через тембр/хвост/атаку/низы, не через громкость), радиусы (AUDIO-03: Pistol/SMG/Shotgun 120–160, Rifle 180–220, LMG 200–240, Sniper 230–280, HMG 250–300, AGL/RPG 250–300, Explosion 280–350; текущие 625–650 м — не целевые), локальные звуки (AUDIO-06: steps 12–22, gear 8–15, reload 15–25, clicks 8–15, shells 6–10, pin 6–12; текущие Footstep 18/Reload 45/NonFire 40 — не целевые), Whiz+Tail подключить (AUDIO-05, не вопрос громкости), suppressed −10…−16 дБ (AUDIO-04, SVD/Sniper ×1.0 → к общей логике), техника (AUDIO-07: старт=transient, idle=стабильный средний, дальше быстрое затухание; сейчас разрыв 23 дБ), финальный Play/A-B (AUDIO-08). Один этап = один PR. Ворота: Audit → EditMode → Play fixture → 40-unit → **слуховая проверка** → Freeze. Начать с AUDIO-01: без выровненных выстрелов/категорий настройка дальностей компенсирует неправильную громкость неправильным maxDistance. Синхронизация §A.13.3: HMG и AGL/RPG 240–300 → **250–300 м** (последняя редакция замысла). Next-session указатель: следующий аудио-шаг AUDIO-01. Код и ассеты не менялись. |
| 1.63 | 01.09.2026 | **Аудио как продуктовый дизайн — §A.13 (OPEN, не FROZEN).** Зафиксирована целевая акустическая модель из аудита громкости 01.09.2026 (885 файлов, 266 используемых; EffectiveLUFS по категориям; текущая модель слышимости: общая custom-кривая `lerp(0.08→1, (1−d/max)^1.35)`, дистанции по категориям, полный cut на maxDistance). Целевая иерархия относительно якоря «обычный выстрел»: взрыв +6…+9 дБ; громкий impact −3…−7; тихий impact −6…−10; перезарядка −8…−12; щелчки/bolt/malfunction −10…−14; шаги −12…−16; gear −15…−20; гильзы −20…−25; UI −18…−25 non-spatial. Игровые радиусы слышимости: Pistol/SMG/Shotgun 120–160 м; Rifle 180–220; LMG 200–240; Sniper/DMR 230–280; HMG 240–300; AGL 240–300 (взрыв 280–350); impact 25–45; reload 15–25; footstep 12–22; gear 8–15; casing 6–10 (turret 10–20); bolt/malfunction/fire-mode 8–15; pin/lever 6–12; smoke 8–15; 40mm fly-by 25–40; gun tail 30–80; engine idle 150–220; engine start 180–250; suppressed −10…−16 дБ и 70–130 м. Разброс между стволами ≤ ±3 дБ по классу (сейчас 10.8 дБ: SVD −20.4 vs AK74U −31.2); текущие 625–650 м gunshot-профилей считаются вне игрового масштаба. Три семейства rolloff (gunshot/explosion; локальные фоли; engine). Разделены громкость и дальность: тихий звук не делается громким ради дальности. Fix-список вне громкости: whiz и gun tail не подключены, engine start/idle рассинхрон 23 дБ, гильзы пехоты vs башни, GearRattle отсутствует, часть turret audio не подключена, 40 мм fly-by неслышен. Acceptance A.13.10: перезапуск `Collect Audio Loudness Report` и сравнение median EffectiveLUFS + distance gates. **Код и ассеты не менялись; реализация отдельным этапом (A/B + Play).** Старый §A.13 (Кадр для тактического AI) → §A.14, §A.14 (Замороженные числа зрения) → §A.15. |
| 1.62 | 01.09.2026 | **#13.2G.6 FROZEN — Final Migration Freeze. `#13.2G` целиком FROZEN. M2 = Tactical Individual COMPLETE.** Freeze-матрица `Attack=Zone Defense=Zone Search=Legacy Retreat=Legacy Flee=Legacy Rts=Legacy` зафиксирована (`FinalMigrationFreezeTests` EditMode **12/0** + Play-чек `FREEZE_MATRIX`). Новые счётчики `ExpectedZoneProductionPath=1 ActualZoneProductionPath=1` (строка `POSITION_PRODUCTION_PATHS … marker=G5-V1`). Play `ZoneLegacyBoundaryPlay` **51/0** (+8 G6-чеков). Дефект G.6: 40-unit `Infantry_20260901_114246` violations=3 — stale #14-route `Keep` (gate-cooldown после MissionChanged при goal mission→hold) выдавал MissionPoint-move в zone-hold. Fix: `ResolvePointMovementHop` pin — при `IsZoneTacticalRequest && !HasReadyZoneTacticalDestination` hop=goal; #14 не переписан, overlay продолжает тикать. Полный G-пакет **935/934** (единственный фейл pre-existing E2). Повторный 40-unit `Infantry_20260901_152502`: violations=0, ExpectedZoneProductionPath=1/Actual=1, C0_PRODUCE Zone=0/Unknown=0, zone=44 legacy=314 unknown=0, occupied=30 (больше hold-циклов после pin, не дефект), бой selections=648/shots=67, GATE/LOF baselines 0, reservation granted=2326/denied=4600 (распределение живо), EVENT_DRIVEN coalesced=2210/skipped=10727. **Дальше: freeze #14B Readiness + #14C Threat Direction → #15A/#15B.** |
| 1.61 | 01.09.2026 | **#13.2G.5 FROZEN — Final Legacy Removal Verification.** Один canonical production path (`ProtectionGeometry → ZonePositionSolver → ZoneTacticalDestination → #14`). Машинный scan всех `_Scripts` production — 0 undocumented legacy references; allow-surface явная (Cover-домен / #14/#14C overlays / Debug / bake / ZonePosition whitelist / UnitAIController). Path-owner матрица без смешанных Zone+Legacy (`OwnershipCatalog_NoMixedOwner`). C0-продюсеры `C0_PRODUCE Zone=0 Legacy=allowed ExplicitFallback=policy Unknown=0`. `POSITION_PRODUCTION_PATHS zone>0 legacy allowed unknown=0` (new counter + classifier `LegacyFinalVerification`). Shared utilities (ZoneTacticalIntegrationDriver / ZoneTacticalDestinationIssuer / TacticalNavigationExecutor / UnitNavMoveCommand) — 0 legacy членов. `ResolveCoverAwareGoal` — structural source-scan (zone-ветка без cover-derived reads, emergency только explicit-allow) + runtime hold. EditMode **LegacyFinalRemovalTests 26/0**; полный G-пакет **923/922** (единственный фейл pre-existing E2); Play `ZoneLegacyBoundaryPlay` **43/0** (+7 G.5 чеков: маркер G5-V1, production paths, C0 producers, Attack/Defense legacy=0); все Zone Play fixtures регресс PASS; 40-unit `Infantry_20260901_104629` violations=0, Attack/Defense consumer=0, Search=7614, POSITION_PRODUCTION_PATHS zone=36 legacy=199 unknown=0, C0_PRODUCE Zone=0 Unknown=0, Occupied=13, бой selections=886/shots=111. **#13.2G.6 не открыт (финальный freeze-прогон).** |
| 1.60 | 01.09.2026 | **#13.2G.4 FROZEN — Legacy TEST_ONLY Quarantine.** Машинный rename `CoverCandidate` → `LegacyCoverCandidate` (131 .cs файл). Reference-scan тест: Zone production sources = 0 legacy references (whitelist: diagnostics/PlaySmoke/frozen policy enum). Allowed-consumer матрица Search/Retreat/Flee/RTS vs Attack/Defense. Runtime guard без silent repair; editor/migration/test tooling доступны. EditMode `LegacyQuarantineTests` 20/0; Play `ZoneLegacyBoundaryPlay` 36/0; все Zone Play fixtures PASS; 40-unit `Infantry_20260901_004426` violations=0, Attack/Defense consumer=0, Search=35256, C0 ZoneFallback=0, Occupied=17, бой selections=1302/shots=173. **#13.2G.1 не открыт.** |
| 1.59 | 01.09.2026 | **#13.2G.3 FROZEN — Remove Production CoverCandidate Consumers.** Overlay-потребление (TacticalCover/EmergencyCover/Peek) выключено на zone-eligible states (`IsZoneEligibleState`); `ResolveCoverAwareGoal` zone-ветка структурно без cover-derived reads; advance к точке приказа сохранён; `CoverCandidate` помечен LEGACY_TEST_ONLY; счётчики `LEGACY_CONSUMER_<state>`. EditMode `LegacyRemovalTests` 15/0 + reflection-сканы; Play 34/0; 40-unit `Infantry_20260901_000846` violations=0, Attack/Defense consumer=0, Occupied=15. |
| 1.58 | 31.08.2026 | **#13.2G.2 FROZEN — Legacy Boundary Verification.** `LegacyBoundaryGuard` PathOwner (Zone/Legacy/None), канал `LEGACY_COVER_BOUNDARY`, emergency на Zone-owned только explicit-allow, zone failure → owner None, silent repair запрещён. EditMode `LegacyBoundaryTests` 35/0; Play `ZoneLegacyBoundaryPlay` 28/0; 40-unit `Infantry_20260831_224754` violations=0. |
| 1.57 | 31.08.2026 | **#13.2G.0 FROZEN.** Inventory / Ownership. EditMode CoverPathOwnershipTests 20/0 (контракт 745/0) + Play CoverPathInventoryPlay 15/0 + 40-unit `Infantry_20260831_170242` PASS (10/10/20, ~124 с). COVER_PATH zoneAttack=78 legacySearch=69. Attack никогда LEGACY; Search никогда ZONE. C0 ZoneIntegrated=0. DummyC0=74 LegacyMissionDestination. GATE vis1+NoVisibleTarget=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0. dest==desired 4774/4774. PositionAcquire=7 vs NAV Reached=8 — known split. Overlay CoverCandidate MIGRATE_LATER. **Не удаляет** CoverCandidate/C0/Search/RTS. **#13.2G.1 не открыт.** |
| 1.56 | 31.08.2026 | **#13.2G.0 OPEN.** Inventory / Ownership leftover Cover path. `CoverPathOwnership`: Attack/Defense → Zone dest, Search/Retreat/Flee/RTS → Legacy. Overlay CoverCandidate на Attack — MIGRATE_LATER (G.1), не баг. C0 на ZoneIntegrated запрещён, на Legacy допустим. Телеметрия `ZONE_COVER_USE` / `LEGACY_COVER_USE` + `COVER_PATH`. EditMode `CoverPathOwnershipTests` **20/0** (контракт **745/0**). Play `CoverPathInventoryPlay` **15/0** stamp 2026-08-31 16:54:46. **Не удаляет** CoverCandidate/C0/Search/RTS. 40-unit dest-map vs `155802` — ожидается. **Не FROZEN.** **#13.2G.1 не открыт.** |
| 1.55 | 31.08.2026 | **Visual LOD, продолжение L.1.** Аттачи `UnitBodyMeshSelector` (шея/повязка, ghillie-маска, шарф) и временные вещи в руках (магазин reload, аптечка, ракета; труба ГП с 45 м) прячутся тем же `UnitVisualLod`. Модули оружия — с 32 м; магазин в стволе не прячем. Вспышка/гильзы/трассер берут пороги из `VisualLodPolicy` через `VisualLod` (профиль — fallback). Mesh LOD на стволах `Equipped_*` ≥ 256 tri. Шлем по-прежнему не трогаем. |
| 1.54 | 31.08.2026 | **#13.2F.6 FROZEN.** EditMode 725/0 (integration 17/0) + Play fixture 38/0 (`ZoneTacticalLifecyclePlay`) + 40-unit `Infantry_20260831_155802` PASS (10/10/20, ~207 с). Eligible Attack/Defense → solver → Destination → Reservation → #14 → Occupied. `ZONE_POSITION_LIFECYCLE` dest==desired 9864/9864. Expected Tactical/Reservation/Lifecycle=1 Actual=1. ZONE_LIFECYCLE reached=53 acquired=53 occupied=15. C0 ZoneIntegrated=0. DummyC0=101 LegacyMissionDestination (Search/RTS). ZONE_FAILURE unknown=0 c0=None. GATE vis1+NoVisibleTarget=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0. Combat quality не оценивали. **#13.2G не открыт.** |
| 1.53 | 31.08.2026 | **Visual LOD.** Мелкий декор юнита прячется кодом (`UnitVisualLod` + `VisualLodPolicy`); крупное тело/причёска/рюкзак 1 — Unity Mesh LOD на импорте. Камера и дистанция для VFX выстрелов собраны в `VisualLod`; пороги частиц остаются в `WeaponVfxProfile`. Шлем и оружие в руках не трогали. Часть L.1. |
| 1.52 | 31.08.2026 | **#13.2F.6 OPEN.** Final Tactical Integration: eligible Attack/Defense → solver → Destination → Reservation → #14 → Reached → Acquired → Occupied. `DesiredPosition == Destination`, `source=ZoneDesiredPosition`. Zone + None → никогда silent C0. Арена `ExpectedZoneTacticalIntegration=1` / Reservation=1 / Lifecycle=1. Search/Retreat/Flee/RTS остаются legacy. Play — расширение `ZoneTacticalLifecyclePlay` (3 units, real solver). **Не FROZEN.** **#13.2G не открыт.** |
| 1.51 | 31.08.2026 | **#13.2F.5 FROZEN.** EditMode 708/0 (failure 41/0) + Play fixture 31/0 (`ZoneTacticalFailurePlay`) + 40-unit `Infantry_20260831_143538` PASS (10/10/20, ~94 с). `ZoneTacticalFailure`: Failure ≠ Fallback. Zone + None → никогда silent C0. Unknown запрещён. OccupancyRejected хранит Acquired. Fixture NoZone/NoDesired/ReservationDenied/PathInvalid/DestChanged/OccupancyRejected PASS, C0=0. `ZONE_FAILURE=0` на арене при `ExpectedZoneFailureIntegration=0` не FAIL. C0 LegacyMissionDestination=1446 ZoneFallback=0 Unknown=0. GATE vis1+NoVisibleTarget=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=2. DummyC0=1446. **#13.2F.6 / G не открыты.** |
| 1.50 | 31.08.2026 | **#13.2F.5 OPEN.** Failure / Fallback: `ZoneTacticalFailure` классифицирует NoZone / NoDesiredPosition / ReservationDenied / PathInvalid / DestinationStale / GeometryStale / OccupancyRejected и др. Failure ≠ Fallback. `FallbackPolicy` default None для zone request. Zone + None → никогда silent C0. Legacy fallback только для legacy request. OccupancyRejected сохраняет Acquired. Телеметрия `ZONE_TACTICAL_FAILURE` / `ZONE_TACTICAL_FALLBACK`. Индекс `ZONE_FAILURE` + `C0` (LegacyMissionDestination / ZoneFallback / ExplicitRequestedFallback / Unknown). Play fixture `ZoneTacticalFailurePlay` origin 10600. Арена `ExpectedZoneFailureIntegration=0`. **Не FROZEN.** **#13.2F.6 / G не открыты.** |
| 1.49 | 31.08.2026 | **#13.2F.4 FROZEN.** EditMode 667/0 (lifecycle 44/0) + Play fixture 28/0 (`ZoneTacticalLifecyclePlay`) + 40-unit `Infantry_20260831_115709` PASS (10/10/20, ~99 с). `ZonePositionLifecycle`: DesiredPosition → Reservation → #14 → Reached → Acquired → Occupied. Reached ≠ Acquired ≠ Occupied. Reservation до MOVE; denied → нет zone movement, не C0. Occupied только `TryConfirmOccupied` внутри footprint, не CoverOccupancyBoard. Stale `DestinationVersion` / `GeometryVersion` не Acquired. Fixture A/B/C PASS. `ZONE_LIFECYCLE=0` на арене при `ExpectedZoneLifecycleIntegration=0` не FAIL. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=6. DummyC0=1491. **#13.2F.5 / G не открыты.** |
| 1.48 | 31.08.2026 | **#13.2F.4 OPEN.** Arrival / Acquired / Occupied: `ZonePositionLifecycle` связывает DesiredPosition → Destination → Reservation → #14 → Reached → Acquired → Occupied. Reached ≠ Acquired ≠ Occupied. Reservation до MOVE; denied → нет zone movement, не C0. Occupied только `TryConfirmOccupied` внутри footprint, не CoverOccupancyBoard. Stale `DestinationVersion` / `GeometryVersion` не Acquired. Телеметрия `ZONE_POSITION_LIFECYCLE`. Play fixture `ZoneTacticalLifecyclePlay` origin 10500. Арена `ExpectedZoneLifecycleIntegration=0`. **Не FROZEN.** **#13.2F.5 / G не открыты.** |
| 1.47 | 31.08.2026 | **#13.2F.3 FROZEN.** EditMode 623/0 (distribution 41/0) + Play fixture 21/0 (`ZoneSurfaceDistributionPlay`) + 40-unit `Infantry_20260831_104319` PASS (10/10/20, ~190 с). `PositionExclusion` + `ZoneSurfaceDistribution`: conflict → alternative DesiredPosition на той же непрерывной Surface; overlap → DeniedOverlap затем alternative; нет места → `NoSpaceOnSurface` / `DeniedNoSpace`, не C0. Не 16 слотов, не CoverPoint, не Group/Formation, не occupancy. Arbitration sequence→UnitId. Fixture A/B/C PASS. `SURFACE_DISTRIBUTION=0` на арене при `ExpectedSurfaceDistributionIntegration=0` не FAIL. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=5. DummyC0=1499. **#13.2F.4 / G не открыты.** |
| 1.46 | 31.08.2026 | **#13.2F.3 OPEN.** Multiple units on one Surface: `PositionExclusion` + `ZoneSurfaceDistribution`. Solver остаётся индивидуальным; conflict → alternative DesiredPosition на той же непрерывной Surface; overlap → `DeniedOverlap` затем alternative; нет места → `NoSpaceOnSurface` / `DeniedNoSpace`, не C0. Не 16 слотов, не CoverPoint, не Group/Formation, не occupancy. Arbitration sequence→UnitId, order-independent. Play fixture `ZoneSurfaceDistributionPlay` origin 10400. Арена `ExpectedSurfaceDistributionIntegration=0`. **Не FROZEN.** **#13.2F.4 / G не открыты.** |
| 1.45 | 31.08.2026 | **#13.2F.2 FROZEN.** EditMode 582/0 (reservation 35/0) + Play fixture 17/0 (`ZoneReservationPlay`) + 40-unit `Infantry_20260831_010919` PASS (10/10/20, ~266 с). `ZoneReservationBoard`: footprint вокруг DesiredPosition, не CandidateId / не 16 слотов / не вся Surface. Non-overlap Granted; overlap DeniedOverlap; sequence+UnitId детерминированно. Solver read-only. DesiredPosition не меняется. Нет Move / Destination / CoverScore / Occupied side effects. GeometryVersion / DestinationVersion invalidation. Fixture Expected=1 Actual=1. `ZONE_RESERVATION=0` на арене при `ExpectedZoneReservationIntegration=0` не FAIL. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=9. DummyC0=1459. **#13.2F.3 / G не открыты.** |
| 1.44 | 31.08.2026 | **#13.2F.1 FROZEN.** EditMode 547/0 (issuer 18/0) + Play fixture 21/0 (`ZoneTacticalMovementPlay`) + 40-unit `Infantry_20260831_004441` PASS (10/10/20, ~252 с). Issuer `ZoneTacticalDestination → TacticalNavigationExecutor`: Ready dest==DesiredPosition source=ZoneDesiredPosition, DestinationVersion bump; Rejected dest=zero, не C0. Тот же #14 executor/route/arrival. Attack без bind не переключается на zone. Occupied не меняется. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=1. Fixture Expected=1 Actual=1. `ZONE_TACTICAL=0` на арене при `ExpectedZoneTacticalIntegration=0` не FAIL. DummyC0=1476. **#13.2F.2 / G не открыты.** |
| 1.43 | 31.08.2026 | **#13.2F.0 FROZEN.** EditMode 529/0 (adapter 32/0) + Play fixture 16/0 (`ZoneTacticalDestinationPlay`) + 40-unit `Infantry_20260831_001443` PASS (10/10/20, ~231 с). Adapter `ZonePositionResult → Destination` DTO: Ready dest==DesiredPosition source=ZoneDesiredPosition; Rejected dest=zero, не C0. Adapt() не Move / Bump / Acquire / Occupy / CoverScore / G6 / Fire / Solve. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=11. `ZONE_TACTICAL=0` при `ExpectedZoneTacticalIntegration=0` не FAIL. DummyC0=1513 — production ещё legacy #13. **#13.2F.1 / G не открыты.** |
| 1.42 | 30.08.2026 | **#13.2E FROZEN.** EditMode 497/0 (validation 29/0) + Play fixture 25/0 (`ZonePositionExposureValidationPlay`) + 40-unit `Infantry_20260830_234717` PASS (10/10/20, ~225 с). Actual Exposure vs Expected `.9`; Hidden/Peek/Exposed валидируются; mismatch диагностируется (`EXPOSURE_VALIDATION` / `_MISMATCH`: positionError / facingError / protectionRayMismatch) и **не** меняет DesiredPosition / Destination / occupancy / reservation. Dynamic end: тот же Surface end, Threat East=Hidden / West=Exposed, bake не мутируется, не Edge. Нет Move/Destination/Reservation/Occupancy/CoverScore/G6/Fire. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=8. `EXPOSURE_VALIDATION=0` при `ExpectedExposureValidationIntegration=0` не FAIL. **#13.2F/G не открыты.** |
| 1.41 | 30.08.2026 | **#13.2D.12 FROZEN.** EditMode 468/0 (Event-driven 40/0) + Play fixture 16/0 (`ZonePositionEventDrivenPlay`) + 40-unit `Infantry_20260830_231553` PASS (10/10/20, ~221 с). Re-solve только при semantic change: ThreatDirection / Target / Command / GeometryVersion / Capabilities / CurrentPosition invalid / InitialSolve. Шум score и Δangle < 2° не запускают Solve. Coalesce: несколько reasons за тик → один Solve. Solver read-only. Нет Move/Destination/Reservation/Occupancy/CoverScore/G6/Fire. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=11. `EventDrivenSolve=0` при `ExpectedEventDrivenIntegration=0` не FAIL. Слой **#13.2D.0–.12 завершён.** **#13.2E/F/G не открыты.** |
| 1.40 | 30.08.2026 | **#13.2D.11 FROZEN.** EditMode 428/0 (Shared geometry 28/0) + Play fixture 34/0 (`ZonePositionSharedGeometryPlay`) + 40-unit `Infantry_20260830_222543` PASS (10/10/20, ~238 с). 1 Surface + 10 units = 1 shared geometry prepare + 10 independent solves. Geometry immutable view; GeometryVersion invalidation; нет result cache DesiredPosition. Threat/UnitContext не мутируют geometry. Solve order независим. Нет Move/Destination/Reservation/Occupancy/CoverScore/G6/Fire/CoverCandidate. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=46. `SharedGeometrySolve=0` при `ExpectedSharedGeometryIntegration=0` не FAIL. Не Group AI / Formation / #16. **#13.2D.12 / #13.2E/F не открыты.** |
| 1.39 | 30.08.2026 | **#13.2D.10 FROZEN.** EditMode 400/0 (End suitability 39/0) + Play fixture 51/0 (`ZonePositionSurfaceEndPlay`) + 40-unit `Infantry_20260830_215959` PASS (10/10/20, ~227 с). Runtime suitability концов одной Surface: Left invalid / Right valid → Right. Нет Edge_Left / WallEnd bake. Оба valid → interior sampling, не произвольный конец. Оба invalid при валидной середине → NoPosition. Exposed не переключает конец. Solve() не пишет лог. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=4. `SurfaceEndSolve=0` при `ExpectedSurfaceEndIntegration=0` не FAIL. **#13.2D.11 / #13.2E/F не открыты.** |
| 1.38 | 30.08.2026 | **#13.2D.9 FROZEN.** EditMode 361/0 (Exposure 38/0) + Play fixture 20/0 (`ZonePositionExposurePlay`) + 40-unit `Infantry_20260830_212904` PASS (10/10/20, ~170 с). ExposureMode — runtime classification уже выбранной DesiredPosition; Corner ≠ Peek. Threat/Facing/UnitContext пересчитывают режим, bake не хранит его. NoNavMesh ≠ Exposed. Нет Move/Destination/Occupancy/CoverScore/G6/Fire/Lean. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=5. `ExposureSolve=0` при `ExpectedExposureIntegration=0` не FAIL. **#13.2D.10 / #13.2E/F не открыты.** |
| 1.37 | 30.08.2026 | **#13.2D.8 FROZEN.** EditMode 323/0 (Facing 31/0) + Play fixture 51/0 (`ZonePositionFacingPlay`) + 40-unit `Infantry_20260830_204655` PASS (10/10/20, ~203 с). DesiredFacing — runtime output из уже выбранной DesiredPosition; ThreatDirection не копируется. Position Solver не повторяется. Surface/Corner/Obstacle/Opening/Window Success на fixture. Normalized world-space, no Move/Destination/Occupancy/CoverScore/G6/Fire/Lean. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=10. `FacingSolve=0` / `DesiredFacing=0` при `ExpectedFacingIntegration=0` не FAIL. **#13.2D.9 / #13.2E/F не открыты.** |
| 1.36 | 30.08.2026 | **#13.2D.7 FROZEN.** EditMode 292/0 (Window 50/0) + Play fixture 60/0 (`ZonePositionWindowPlay`) + 40-unit `Infantry_20260830_194353` PASS (10/10/20, ~117 с). Window = Opening + `TacticalTransparent`; glass не делает Wall окном. `CanFireThrough` в telemetry, Fire/G6=0. GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; vis1+NoContact=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=8. `WindowSolve=0` при `ExpectedWindowIntegration=0` не FAIL. **#13.2D.8 / #13.2E/F не открыты.** |
| 1.35 | 30.08.2026 | **#13.2D.6 FROZEN.** EditMode 242/0 + Play fixture 49/0 + 40-unit `Infantry_20260830_185942` PASS (10/10/20, ~100 с). GATE NoVisibleTarget/NoWeapon=0; KEEP+none=0; HigherScore+none=0; LoF Unknown/WorldGeometry/SampleSceneGeometry/MaskError=0; PositionAcquire=NAV Reached=5. `OpeningSolve=0` при `ExpectedOpeningIntegration=0` не FAIL. Arena integration не включалась. East→Left на fixture — геометрия сцены, не правило solver. **#13.2D.7 OPEN** (Window; `CanFireThrough` ≠ Fire). **#13.2E/F не открыты.** |
| 1.34 | 30.08.2026 | **#13.2D.6 — четыре ворота:** EditMode → Play fixture (`ZonePositionOpeningPlay`, не SampleScene) → 40-unit regression → Freeze. Solver не CQB, не Move/Destination/Occupancy, не Fire. 0 Opening solves на 40-unit допустим при `ExpectedOpeningIntegration=0`. **.6 не FROZEN.** **.7 не открыт.** |
| 1.33 | 30.08.2026 | **#13.2D.6 Play-приёмка = Play SampleScene.** `ZonePositionPlayAcceptance` читает baked Opening + юнита + NavMesh, вызывает `ZonePositionSolver`, пишет `ZONE_POSITION_SOLVE` / `POSITION_DECISION`. Destination / occupancy / CoverScore / Move не трогает. Не Test Runner и не 40-unit occupy. Library 39/0 без изменений. **.6 не закрыт** до Play PASS. **.7 не открыт.** |
| 1.32 | 30.08.2026 | **Двухуровневая приёмка:** LIBRARY (EditMode) → SCENE/PLAY → FROZEN. Library ≠ закрытие функции. **#13.2D.1–.5 LIBRARY PASS** (production не подключён; Play `DesiredPosition=0` не оценка solver). **#13.2D.6 OPEN:** EditMode 39/0, Play acceptance обязателен после wiring; **.7 не открывать** до Play PASS `.6`. 40-unit regression — контрольные точки: `.6` / `.7` / `.10` / `.12` / #13.2F / #13.2G. Play `.6` проверяет wiring (zone found, solver called, result), не occupy. |
| 1.31 | 30.08.2026 | **#13.2D.5 library PASS.** **#13.2D.6 OPEN / EditMode 39/0** (suite **226/0**): один Opening = одна ProtectionZone; два jamb — geometry, не CoverPoint. Runtime-слоты Left/Right/Inside/Outside. ThreatDirection отсекает открытый слот, без East==Left. Tie-break Left→Right→Inside→Outside. CanStepLeft/Right — геометрические ограничения; CanOpen/Close не вызывают дверь. Нет FireThroughOpening / CQB / Move / Destination / occupancy / CoverScore. Play не требуется. **#13.2D.7 не открыт.** |
| 1.30 | 30.08.2026 | **#13.2D.4 library PASS.** **#13.2D.5 OPEN / EditMode 33/0** (suite **187/0**): одна Obstacle = одна ProtectionZone; OBB → четыре runtime-стороны (North/East/South/West). Сторону выбирает ThreatDirection (lee: `Dot(threat, normal) < -0.1`), не bake. Tie-break: North→East→South→West. DesiredFacing = `-side.Normal`, не SurfaceNormal и не копия ThreatDirection. All-invalid → NoPosition, не Center. Соседние Obstacle независимы. Dispatcher не путает Surface / Corner / Obstacle. Нет Move / Destination / occupancy / CoverScore. Play не требуется. **#13.2D.6 не открыт.** |
| 1.0 | 29.08.2026 | Слияние бывших пехотных доков, Closed-контрактов и каталогов в один канон по всей игре. Сверка с кодом: AI на префабе выключен; звук/доклад живые; Defense ходит к якорю; UnitLifeGate на ассете отсутствует; #14B/#14C OPEN. Пробелы продукта помечены. Play-карточки юнитов не переносились (живут в Logs). |
| 1.0 | 29.08.2026 | Файл переименован в `Game_Design.md`. |
| 1.1 | 29.08.2026 | **#13.2B OPEN** (этап A bake). Новые геометрические типы Edge/Opening/Window; Standing — protection, не CoverType. Выбор/occupancy #13 FROZEN. Поведение юнита — этап B, не сейчас. |
| 1.2 | 29.08.2026 | #13.2B.0–.1 в коде: Edge bake без peek-точек; Standing остаётся legacy CoverType до 13.2B.5. EditMode Extended Cover Bake 12/12; 13.1+13.2 52/52. |
| 1.3 | 29.08.2026 | **#13.2B.2 Opening PASS.** Один проём = одна база. Ложные gap между короткими пропами отсекаются. Следующий — Window. |
| 1.4 | 29.08.2026 | **#13.2B.3 Window PASS.** Opening без стекла остаётся Opening; Opening + `TacticalTransparent` = Window. Стекло не стена. Play читает bake. Следующий — Corner (две поверхности). |
| 1.5 | 29.08.2026 | **#13.2B.4 Corner PASS.** Пара поверхностей → один Corner с Facing в открытый сектор. Конец стены остаётся Edge. Legacy A5 classify-only не сломан. Следующий — 13.2B.5 типы. |
| 1.6 | 29.08.2026 | **#13.2B.5 PASS.** Standing больше не PrimaryType; mid-wall = None + StandingProfile. Этап A bake набора позиций закрыт. Runtime usage — отдельно. |
| 1.7 | 29.08.2026 | **#13.2B.5A PASS.** Logical wall merge до Edge/Opening/Corner. Стык префабов не Opening; дверь после merge. Cap 16 не поднимали. Нужен re-bake TacticalWorld. #13.3 не открыт. |
| 1.8 | 29.08.2026 | **#13.2C OPEN.** Bake = Protection Zones, не точки солдата. Scene baker пишет зоны; mid-wall кандидаты не пекутся. #13 selection/occupancy FROZEN. #13.3 не открыт. |
| 1.9 | 29.08.2026 | **#13.2C.10.** Узкий проп (`Barrier_01` 0.73×2.05) → одна Obstacle из силуэта коллайдера, без порога грани 0.8 м. Высокий Barrier_Tall остаётся в merge. Edge/Corner/mesh contour не открыты. |
| 1.10 | 29.08.2026 | **#13.2C = Protection Geometry.** Wall = Surface (не CoverType). Edge = Boundary + EdgeKind, не точка и не порог 3 м. Obstacle OBB несёт 4 границы. #13.3 не открыт. |
| 1.11 | 29.08.2026 | **#13.2C.12–.13 arena topology.** `Ruins_02` читает вертикальный mesh-контур вместо AABB; внутренние торцы модульных стен удаляются до merge; T-стык не создаёт Boundary внутри host-wall; проход = один Opening + два jamb; Corner хранится в вершине с двумя плечами; отсутствие NavMesh не удаляет ProtectionGeometry. Bake 534: Surface 159, Boundary 260, Opening 39, Corner 22, Obstacle 54. EditMode ProtectionGeometry 32/32. |
| 1.12 | 29.08.2026 | **#13.2C Protected Corners + Endcaps PASS.** Corner теперь только подтверждённый внутренний карман с двумя полезными плечами и rear+side protection; точка `O` заменена диапазоном сектора. Две стороны торца объединяются в один `WallEnd BoundaryBand`; Opening рисуется пустым gap с двумя jamb. Re-bake 473: Surface 159, Boundary 155 (`WallEnd` 77 + `OpeningJamb` 78), Opening 39, CornerPocket 66 (`non-inner=0`), Obstacle 54; Surface bridges через проёмы = 0, каждый проём имеет ровно два jamb. Cover EditMode 124/124. #13.3 не открыт. |
| 1.13 | 30.08.2026 | **Дорожная карта фазы III.** Point-based #13/#13.2B — legacy, не будущая геометрия. Канон: зона → #13.2D Zone Position Solver → #13.2E Hidden/Peek/Exposed → #13.2F интеграция в frozen #14 → **#13.2G обязательный cleanup** (одна система в production). Имя **#13.3** снято. Сейчас открыто только #13.2C; 14B/14C freeze после миграции; #15 не раньше. |
| 1.14 | 30.08.2026 | **#13.2C.14.** Bake больше не эмитит `WallEnd`: торец = конец Surface; peek/lean — #13.2D, без обязательного FreeEnd. `OpeningJamb` остаётся. X-стык (сквозное пересечение стен) даёт inner CornerPocket. Соседние Obstacle не схлопываются `ZoneDedupRadiusMeters=1.1`; duplicate только ≤ 0.25 м и соосные. Нужен re-bake Protection Geometry (cyan WallEnd исчезнет). |
| 1.15 | 30.08.2026 | **Roadmap после снятия WallEnd.** Канон: bake = физическая защита; runtime = пригодность сейчас. Нельзя Bake→Edge→«пригодный торец». Surface — непрерывная зона, не ряд CoverPoint. #13.2C CLOSED только после приёмки геометрии (нет WallEnd/FreeEnd/PeekPoint). #13.2D.1–.12: Surface, end suitability, Corner/Obstacle/Opening/Window, Facing, ExposureMode, shared cheap solve, event-driven + обязательные тесты конца. #13.2E.1–.2 validation и dynamic end. #13.2F не фиксирует reservation заранее. Point-based #13 не улучшать; #13.2G = LEGACY_TEST_ONLY. Freeze 14B/14C после #13.2G. |
| 1.16 | 30.08.2026 | **#13.2C.15 exposed physical end-caps.** Причина пропусков `SM_Prop_Barrier_Tall_01`: cap ≈0.776 м отбрасывался порогом 0.8 м; кроме того, global dedup ошибочно схлопывал разные близкие Surface по одному расстоянию центров. В Protection Geometry noise floor снижен до 0.35 м: внешняя физическая торцевая грань сохраняется как обычная Surface, internal collider cap удаляется; Surface-дубликат теперь требует совпадения плоскости, оси и перекрытия. Это не возврат `WallEnd`: пригодность геометрического конца для юнита остаётся #13.2D. Legacy point collect сохраняет 0.8 м. Нужен re-bake. |
| 1.17 | 30.08.2026 | **Defect / Diagnostics Track.** Часть M: карта D-01…D-31 по `Infantry_20260830_112245`. Нумерация #1–#26 не меняется. #13.2D не открыт: позиционные пункты — `DEFERRED_BY_DESIGN` до PASS #13.2C. Сейчас — observability + расследование frozen-контрактов, не тюнинг RPM/GATE. |
| 1.22 | 30.08.2026 | **D-01 diagnostic PASS** Play `145157` (B+C, не A/D). **D-08B** и **D-14NAV OPEN**, независимо, без solver и без смены #14. `ZONE_USABILITY_CHECK` / `NAV_TRANSITION` / `NAV_INVALID_COMPLETION`. #13.2C не CLOSED из-за zoneCount=507. #13.2D / #13.2F не открыты. |
| 1.23 | 30.08.2026 | **D-08B PASS B2** и **D-14NAV diagnostic PASS C** Play `151250`. Production **R-14NAV.1 OPEN**: PathComplete ≠ Reached; Reached = planar ≤ 0.60 + remaining finite; PathComplete+inf не finished и не reissue. #13.2D.0–.1 только после 40-unit Play. #13.2C не CLOSED. Occupancy / DesiredPosition→Destination не подключать. |
| 1.29 | 30.08.2026 | **#13.2D.3 library PASS.** **#13.2D.4 OPEN / EditMode 27/0** (suite **154/0**): CornerPocket = vertex + два плеча + runtime sector. ThreatDirection выбирает часть кармана или NoPosition (открытый фронт). DesiredFacing от стойки, не копия CornerFacing. Не точка O, не SurfaceEnd, не Edge. Unit capsule/clearance/standoff, не #15A. Нет Move / Destination / occupancy / CoverScore. Play не требуется. **#13.2D.5 не открыт.** |
| 1.28 | 30.08.2026 | **#13.2D.2 library PASS.** **#13.2D.3 OPEN / EditMode 31/0** (suite **127/0**): одна Surface + Threat East/West/North/South + Rifleman/LMG/Sniper как физический UnitContext (capsule/clearance/standoff), не #15A. Результат может зависеть от context; нет искусственного A≠B всегда. Signature + `SURFACE_CONTEXT_MATRIX` test-only; `Solve()` не логирует. Порядок/мутация Surface / ThreatDirection-в-зону запрещены. Нет Move / Destination / occupancy / CoverScore / Peek. Play не требуется. **#13.2D.4 не открыт.** Play `171849` не интеграция. |
| 1.27 | 30.08.2026 | **#13.2D.1 PASS.** **#13.2D.2 OPEN / EditMode 19/0** (suite **96/0**): `SurfaceEnd` = runtime geometry `Center ± Axis*Width/2`, не bake-зона. Один пригодный конец → его стойка; оба valid → interior midpoint; оба invalid → `NoPosition` (interior не fallback). Suitability: NavMesh / capsule / clearance / ThreatDirection / unit. Нет Edge_Left / PeekPoint / Move / Destination / occupancy / CoverScore. Play не требуется. **#13.2D.3 не открыт.** Play `165515` не FAIL. |
| 1.26 | 30.08.2026 | **#13.2D.1 OPEN / EditMode 42/0** (+ contract 35/0, suite **77/0**): Surface interval → DesiredPosition. Standoff — profile, не freeze. ThreatDirection выбирает protection side; East/West не обязаны давать разные точки. `ISurfacePositionSampler` midpoint. Success запрещает `ExposureMode.None`. Нет Move / occupancy / CoverScore. **#13.2D.2 не открыт.** Play не требуется. |
| 1.25 | 30.08.2026 | **R-14NAV.2 Play PASS** `155804` (PositionAcquire=Reached=5; Occupied=0 на C0). **#13.2D.0 OPEN / EditMode 33/0:** `ZonePositionResult` + read-only `Solve()` без точки. Ownership: bake / result / Destination / Occupied разделены. `ZONE_POSITION_SOLVE` — телеметрия, не DTO. **#13.2D.1 / #13.2F не открыты.** #13.2C не CLOSED. Диск 0.60 / occupancy / CoverScore не менять. |
| 1.24 | 30.08.2026 | **R-14NAV.1 Play FAIL Reached=0** `153625` (overlay Acquired, SNAP после Stop). **R-14NAV.2 OPEN:** `POSITION_ACQUIRE` до Stop; DestinationVersion на MOVE_REQUEST; Reached с события, не со следующего NAV_STATE. Диск 0.60 / stuck 0.05 / PathComplete / occupancy / #13.2D не менять. |
| 1.21 | 30.08.2026 | **D-01 Position Convergence Diagnostic OPEN.** D-15 Play `142612` PASS как observability (LoF честный, retention не корень). Каналы POSITION_DECISION / COVER_DESTINATION / MOVE_REQUEST / POSITION_STATE / ARRIVAL_FAILURE / COVER_QUERY / SPATIAL_CONVERGENCE / COMBAT_RANGE. C0 классифицируется. #13.2D / CoverScore / #16 не открыты. |
| 1.20 | 30.08.2026 | **D-15 LoF Integrity OPEN.** Play `135027`: SELECT/GATE PASS, hold p50=79 ms из-за 974 LoFSuppressed. `LineOfFireQuery` + `LOF_CHECK`/`LOF_STATE`; retention не менять. D-12 canonical `<side>/<Callsign>_<UnitId>.log`. IdentifyTime / SwitchThreshold / G6 / Search / RPM / #13.2D frozen. |
| 1.19 | 30.08.2026 | **M.3 Target Continuity WIRED.** `TargetSelectionResult` в `TargetSelector`; GATE читает `FireDecisionContext` (не G6 Fire как «есть цель»); SPAWN пишет `_index` и `SPAWN_SUMMARY`. SwitchThreshold 0.45 не трогать. #13.2D не открыт. Приёмка — повтор 40-unit Play. |
| 1.18 | 30.08.2026 | **M.3 Target Continuity OPEN.** Stage 0 (`Infantry_20260830_124651`) PASS как диагностика. Тесты Keep/Switch/Clear + FireContext + SPAWN до wiring `TargetSelector`/GATE. SwitchThreshold 0.45 не трогать. #13.2D не открыт. |
