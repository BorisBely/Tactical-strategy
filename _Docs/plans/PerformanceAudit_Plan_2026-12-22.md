# План: аудит механик и нагрузки (`PerformanceAudit`)

**Статус:** этапы 1–4 выполнены 2026-12-22/23; блок 0 по работам закрыт (оптимизации в блок не входили). Открыто: `Q-01` (решение владельца, предложение в `_Docs/PERFORMANCE_AUDIT.md` §6), `D-13`/`D-16`/`D-17`, `M-05`/`M-06`; deep Unity Profiler capture не снимался (`M-05`).
**Ревизия:** 2026-12-22 — уточнения по итогам обсуждения: тонкий реестр/timebox этапа 1; ранний диагностический baseline до расширения инструментации; раздельные CPU/alloc-проходы и проверка overhead `PerfDiagCpu`; обязательный full-frame прогон с AI и HUD/оверлеем (не только синтетический `Combat`); выход аудита — 3–5 ранжированных узких мест и 3–5 пакетов оптимизации, а не энциклопедия. 2026-12-22/23 (выполнение): этапы 0–2 закрыты; на этапе 3 добавлены 10 бакетов/HUD-инструментация, `SquadSystem` в `TestArena`, `FullFrameCombat` HUD on/off + отряды, полная матрица `baseline-20261222-stage3` (96 прогонов) и alloc `alloc-20261222-stage3` (18), P1 targeted; этап 4 — ранжированные 5 узких мест/5 пакетов (§6 реестра), `Q-01`-предложение, `D-01` закрыт, `D-16`/`D-17`/`M-05`/`M-06` заведены. Ограничения: `AiCombat`/`FullFrameCombat` с `SetInvulnerable(true)`, deep Profiler не снят, `N=1` только для `Idle`/`Move` (для боевых `N=2`).
**База / HEAD:** `main` / `902fcea1` + коммиты этапа 3/4 (код стенда `d58ba8ec`/`902fcea1`, build `20261222-233131`); рабочие файлы по содержимому = HEAD (статус-шум CRLF при `core.autocrlf=true` — не коммитить).
**Основание:** запрос владельца 2026-12-22 (низкий FPS при большом числе юнитов; нужен аудит всех механик, документ с нагрузкой и план замеров). Ответы владельца: масштаб — не меньше 100 юнитов, машины пока не закладываем; standalone Development build разрешён; реестр заполняем по всем механикам сразу, замеры — по приоритету; WIP закоммитить и продолжать; инструментация — как рекомендовано.
**Место в дорожной карте:** `_Docs/plans/Roadmap_2026-12-12.md` §0 — первый невыполненный блок.
**Связанные документы:** `AGENTS.md`, `_Docs/process/PerformancePolicy.md`, `_Docs/process/ProjectCoordination.md`, `_Docs/process/TestTierPolicy.md`, `_Docs/Metrics/README.md`, `_Docs/OPEN_ITEMS.md` (`Q-01`, `D-01`, `D-13`), `_Docs/plans/Roadmap_2026-12-12.md`, `_Docs/plans/archive/UnitMechanics_Audit.md`, `_Docs/plans/archive/Mechanics_Optimization_Audit.md`, `_Docs/reports/VisionService-Report.md`, `_Docs/reports/HUD-01-Report.md`, `_Docs/reports/MissionPrepFullList-Report.md`, `_Docs/reports/CoverArena-Report.md`, `_Docs/design/VisionService_Contract_2026-12-18.md`.
**Артефакты:** `_Docs\PERFORMANCE_AUDIT.md` v1.0, `Tools\perf-audit.ps1` (`-Check` + `-Build/-SkipBuild/-Profile`), `_Docs\Metrics\PerformanceAudit\<tag>\` (`smoke-20261222-stage2`, `overhead-20261222-stage2`, `early-20261222-stage2`, `baseline-20261222-stage3`, `alloc-20261222-stage3`), доработки `PerfBench*`/`PerfDiag*` (54 бакета), `SquadSystem` в `TestArena`; `PerformanceIsolation` без изменений, мёртвые флаги зафиксированы.

---

## 1. Цель и согласованные рамки

- **Цель:** получить воспроизводимую картину того, какие механики реально работают в рантайме и сколько CPU/GC/рендера они потребляют при масштабе ≥100 юнитов; найти и ранжировать узкие места, которые объясняют низкий FPS. Оптимизации в этот пакет не входят — только аудит, инструментация и baseline.
- **Масштаб:** не меньше **100 юнитов**, **без машин** (машины в текущую цель не закладываются). По конвенции стенда `PerfBenchRunner` (`-perfBenchUnits`) 100 = суммарно 50×50; добавляем **144 = 72×72** как запас/проверку суперлинейности. Если владелец уточнит «100 на сторону», матрица и машинное время вырастут примерно в 4 раза.
- **Стенд:** основной — standalone Windows Development build (`PerfBench`); batchmode PlayMode — быстрые CPU-срезы и точечные подсистемы. В Editor FPS не является эталоном.
- **Охват:** реестр заполняется по всем подсистемам, но **тонко** (см. §3): горячие runtime-механики — подробно, холодные/редакторские/спорные — одной строкой. Замеры — по приоритету: P0 — полный боевой кадр юнитов на 100/144 (без машин), обязательно с проверкой полного AI и активных HUD/оверлея (не только синтетический `Combat`); P1 — укрытия/тактический AI, VFX/звук, MissionPrep-UI и остальные боевые подсистемы; P2 — UI/лагерь/техника (строки в реестре есть, замер позже по необходимости).
- **Бюджеты:** `Q-01` остаётся открытым. Общий ориентир `AGENTS.md` §4: 60 FPS обычно (p95 ≤ 16.7 мс), ≥30 FPS в стрессе (p95 ≤ 33.3 мс). Для первого рубежа на полном кадре 100 юнитов по итогам baseline предложить владельцу реалистичную планку — рассмотреть **≥30 FPS (p95 ≤ 33.3 мс)** как первый стресс-рубеж; **60 FPS (p95 ≤ 16.7 мс)** — отдельная следующая цель, не обещать до baseline. Конкретные пороги фиксирует владелец.
- **Опорный контекст (не baseline полного кадра):** изолированный `VisionServicePerfPlayModeTests` after-final на 100 юнитах давал Idle 12.84 / Move 10.52 / CombatCover 7.79 / AimSweep 16.57 / Scope 28.34 мс/кадр (с отключёнными scene roots, свой `UnitVisionRegistry`). Полный бой с HUD/стрельбой/боевыми событиями будет дороже; не выдавать эти числа за FPS игры и не рассчитывать на одну «волшебную» правку.
- **Ограничения:** геймплей не меняем; только measurement-only код под существующими флагами/dev build. Heavy-запуски — под локом `D:\UnityProjects\.opencode-lock\owner.json` (`_Docs/process/ProjectCoordination.md`), один Unity-процесс за раз, открытый Editor блокирует batchmode. Полный gate — только по прямому запросу владельца.

---

## 2. Что понимается под «всеми механиками»

> **Тонко и с timebox.** Это карта горячих runtime-механик, а не энциклопедия проекта. Этап 1 ограничен одной light-сессией/пакетом и не должен задерживать smoke и ранний baseline. Глубоко описываются только механики, которые могут потреблять кадр на 100 юнитах; холодные/редакторские/редкие — одной строкой, спорные/неподтверждённые — `unknown`/`dead/legacy` с доказательством или условием проверки. Код/дизайн/архитектуру не пересказывать — ссылаться на существующие документы.

Стартовый чек-лист (проверять активность по текущему коду, а не по старым отчётам; старые аудиты — только как источник списка):

- **Prefab/runtime-матрица (обязательна в этапе 1):** для `Unit.prefab` и активных сцен — какие компоненты реально включены по умолчанию (player / AI / selected / trailing), какие `Update/FixedUpdate/LateUpdate` работают всегда, какие `GameObject`/рендереры/аниматоры активны по LOD, кто читает старые/новые слои. Это карта «что реально тикает», а не описание кода.
- **Ядро юнита:** lifecycle-компоненты, `Update/LateUpdate/FixedUpdate`, `AIScheduler`, `UnitPerformanceLOD`, `UnitVisualLod`, презентационные хабы/планировщики, `RuntimeSchedulerHost`, `RtsUnitSelectionManager`.
- **Движение/навигация:** `UnitNavLocomotionDriver`, `UnitClickToMove`, `RtsUnitMember`, маршруты/вейпоинты/facing, `UnitNavMoveCommand`, `RtsRouteMaintenanceScheduler`, формации и движение отряда, NavMesh-запросы, покрытия/укрытия как навигация.
- **Позы/анимация/IK:** стойки (`UnitAnimatorStance`), `UnitAnimatorWeaponMode`, `UnitEquippedWeaponPose`, `AnimatorHandIk`, `UnitWeaponAiming`, `UnitSpineHorizontalAim`/`UnitSpineLean`, `UnitBusyState`, ragdoll/позиции лежачего, процедурные позы.
- **Восприятие/цель:** `UnitVision`/`VisionService` (уже есть замеры), `DetectionProcessor`, `UnitPerception`, `WorldSoundHub`, `WorldAllyReportHub`, `TargetSelector`, `EngagementDecisionController`, `UseOfForceEvaluator`, `ImmediateThreatSource`, лучи/кэш LOS/слоты бюджета.
- **Тактический AI:** `UnitAIController`, укрытия (`Cover`), `ZonePosition`, `ThreatDirection`, `Readiness`, группы/ранги (проверить активность/мёртвость), поиск, UnderFire, реакции на ранения/угрозы.
- **Стрельба/снаряды:** `UnitWeaponRuntime`, `UnitWeaponFireController`, дисциплина огня, доводка, hitscan, перезарядка, отдача, клины (если живы), VFX/звук выстрела/гильз, гранаты, РПГ/одноразки, взрывы/урон по площади, `CombatEvents`/шины.
- **Здоровье:** `UnitHealth`, `InjuryResolver`/`InjuryRollTable`, броня/шлем, сознание, ухудшение, стабилизация/медицина, переноска/перетаскивание, `DamageableTarget`.
- **Инвентарь/экипировка:** `CharacterInventory`, `UnitEquipment`, стартовый лоадаут, моды/оптика/глушитель, подбор/обмен, визуал экипировки.
- **Отряды:** `SquadRepository`/`SquadCommandService`, команды и preview/undo, staging в лагере, `SquadSystem`, HUD-карточки отрядов, UI-редактор U.
- **HUD/UI/камера:** мировой HUD, `SquadCombatOverlayController`, action bar, тултипы/маркеры/маршрут-меню, MissionPrep (список снаряжения, доска отрядов, спавнер), инвентарь/обмен, пауза/слоты, RTS/FreeFly/Camp-камеры, Canvas rebuild/raycast.
- **BaseCamp/профиль/сохранение:** профиль, слоты, staging, камера лагеря, загрузка/сохранение.
- **Машины/техника (в реестр, вне текущего масштабного замера):** `VehicleController`, `VehiclePhysics`, турели/боеприпасы/перезарядка, пассажиры/места, двери/стёкла, вождение/навигация, урон/взрывы по машине.
- **Общие подсистемы кадра:** спавн/деспавн, пулы VFX/звука, `AudioSource`/шаги, физика (коллайдеры/raycast/симуляция), аниматоры, рендер/URP (SMR/тени/материалы/вершины), GC/аллокации, Canvas/UI, тулзы (`UnitActionLog`, debug draw, runtime tuner — проверить, не попали ли в билд).

Для каждой механики в реестре фиксируется: активна ли она в текущем билде/сценах, кто её вызывает и с какой каденцией, что происходит в покое, чем измеряется и где доказательство.

---

## 3. Живой документ `PERFORMANCE_AUDIT.md`

Создаётся в `_Docs\PERFORMANCE_AUDIT.md` (UTF-8 без BOM). Разделы:

1. **Правила и свежесть:** статусы строк, когда строка устаревает, как обновлять при изменении кода и при отдельном замере.
2. **Стенды, сценарии, масштабы, метрики, команды** (сводка §5–6 этого плана).
3. **Сводка по масштабу:** для каждого сценария/масштаба — p50/p95/p99/max кадра, CPU main/render, GPU, GC/кадр, top-бакеты/доли, кривые роста и признаки суперлинейности.
4. **Реестр механик по подсистемам.** Строка = механика; поля:
   - `ID` (`MECH-<группа>-<NN>`), подсистема, короткое название;
   - активный путь: классы/файлы, кто владелец;
   - триггер и каденция: `Update/LateUpdate/FixedUpdate`, событие, планировщик/интервал, что делает в покое;
   - инструментация и счётчики (бакеты/`PerfDiagWork`/юнит-тесты/абляция; чего нет);
   - замер: `ms/кадр` при N, `ms/юнит`, доля main-thread, `вызовы/кадр`, `B/кадр`, метод атрибуции (бакет/абляция/профайлер/оценка);
   - статус и доказательство (дата, коммит, тег прогона, ссылка на артефакт).
5. **Покрытие инструментацией и пробелы:** какие бакеты/счётчики есть, какие механики не покрыты, какие флаги `PerformanceIsolation` реальны/мертвы.
6. **Узкие места и очередь:** ранжированный список с числами и гипотезами, ссылки на follow-up `D-*`.
7. **Журнал измерений:** таблица прогонов/тегов с условиями (машина, сборка, commit, сценарий, N, повторы) и ссылками на `_Docs\Metrics\PerformanceAudit\<tag>\`.

**Тонкость реестра (обязательно):**
- горячие runtime-механики — полная строка (путь, триггер/каденция, инструментация, замер, статус);
- холодные/редакторские/редкие/чисто событийные — одна строка `event-only/cold` без описания кода;
- спорные/неподтверждённые — `unknown`, `dead/legacy` — с доказательством (где проверено) или условием проверки;
- не дублировать `README`/дизайн/архитектуру/старые аудиты; ссылки на них допустимы;
- приоритет глубины — то, что может съедать кадр на 100 юнитах; полный «паспорт всех 600+ файлов» не цель аудита.

**Статусы строк:** `measured` (есть числа, метод и доказательство), `partially` (часть сценариев/масштабов), `not measured`, `unknown` (активность/стоимость не подтверждена), `event-only/cold` (не в покадровом hot-path), `dead/legacy` (проверено, читателей/активных путей нет), `outside target` (вне текущей цели масштаба, напр. машины/лагерь).

**Правило свежести:** строка обновляется в том же коммите, что и изменение активного пути/триггера/каденции. Если код изменился, а замер не переснимался — строка получает `stale` с коммитом изменения; числа не переписываются «на глаз». Числа меняются только отдельным замером с новым тегом и доказательством (baseline не перезаписывается).

---

## 4. Подключение к правилам работы

После этапа 0 (когда WIP-доки будут согласованы/закоммичены или рабочее дерево приведено в порядок):

- `AGENTS.md` §4: короткая строка о живом реестре `PERFORMANCE_AUDIT.md` (обновлять строку механики при изменении её активного пути; замеры — отдельно, с датой/коммитом; `stale` при расхождении).
- `AGENTS.md` §7: обновление реестра в том же коммите при изменении поведения/механики; ссылка на `_Docs/process/PerformancePolicy.md` для протокола.
- `AGENTS.md` §8: при наличии — `perf-audit.ps1 -Check` для лёгкой проверки (без Unity); heavy-замеры — по локальному координационному протоколу.
- `_Docs/process/PerformancePolicy.md`: протокол аудита/замеров (реестр, стенд, сценарии, масштабы, 3 повтора, медиана, baseline не перезаписывать, raw в `TestResults`, сводки в `_Docs\Metrics\PerformanceAudit\`, абляция, `stale`), ссылка на реестр; без дублирования таблиц.
- `_Docs/README.md` (карта документов), `_Docs/process/Navigation.md` (маршрут «аудит/замеры/узкие места»), `Tools/check-docs.ps1` (обязательный файл `_Docs\PERFORMANCE_AUDIT.md`).
- `_Docs/OPEN_ITEMS.md`: по итогам — закрыть `D-01` (стресс/перф-скрипты) после появления раннера; предложение по `Q-01`; новые `D-*`/`M-*` по найденным узлам/мёртвому коду. `Q-01` не закрывать без решения владельца.
- `Tools\perf-audit.ps1 -Check` (лёгкий, без Unity): структура документа/уникальность ID/наличие обязательных полей и ссылок; сверка списка покадровых компонентов активных префабов/сцен (`Unit.prefab`, сцены) с реестром; предупреждения `stale` по `git log` после измеренного коммита; код возврата ≠0 только на структурные ошибки, `stale` — предупреждение.

---

## 5. Стенд, инструментация и раннер

### 5.1. Что уже есть (использовать как базу)

- `Assets/_Scripts/Perf/PerfBenchRunner.cs` + `Assets/_Scripts/Editor/PerfBenchBuild.cs`: standalone Development build (`Builds/PerfBench`, сцена `TestArena`), запуск по `-perfBench`; режимы `Idle/Move/Combat/AiCombat`; аргументы `-perfBenchMode`, `-perfBenchUnits` (суммарно), `-perfBenchWarmup`, `-perfBenchMeasure`, `-perfBenchOutput`, `-perfBenchSamplers`; JSON: `frameMs/cpuMs/gpuMs/mainThreadMs/renderThreadMs/presentWaitMs` (p50/p95/p99/max), GC/frame, SMR/материалы/вершины/тени, `perfDiag` строкой, счётчики выстрелов.
- `Assets/_Scripts/Unit/Debug/PerfDiagCpu.cs`, `PerfDiagAlloc.cs`, `PerfDiagWork.cs`, `PerfDiagBucket.cs`, `PerformanceIsolation.cs` — CPU/alloc сэмплеры по бакетам, счётчики, A/B-флаги отключения подсистем.
- Существующие точечные перф-тесты: `VisionServicePerfPlayModeTests`, `SquadHudPerfPlayModeTests`, `MissionPrepAvailableEquipmentPerformanceTests`, `CoverPoseMeasurementPlayModeTests` (Long; запуск через `Tools/gate.ps1 -Filter`, heavy).
- История: `_Docs/Metrics/VisionService/`, `_Docs/Metrics/HUD-01/`, `_Docs/reports/*` — учитывать как контекст, но не смешивать с новым baseline (иные сцены/условия).
- **Проверено на этапе 2:** `PerfBenchRunner.BuildStarterLoadout` читает приватные поля `m_WeaponItem`/`m_MagazineItem` через reflection — поля на месте; smoke 24 (4 сценария) подтвердил вооружение 24/24, `shotsFired` 478 (`Combat`) / 866 (`AiCombat`), `AiTicks>0`, `armed/alive`; `Combat` синтетический (`RequireBarrelAlignedToFire=false`, `RequireVisibleTarget=false`, `RequireReady=false`; цели `SetInvulnerable(true)`) и не равен полному бою; `AiCombat` — с `SetInvulnerable(true)` для непрерывного 20-секундного окна (иначе бой затухает до конца прогрева — поймано smoke/validated). Сборка (`20261222-224146`) и запуск проверены.

### 5.2. Доработки (measurement-only, без изменения геймплея)

- `PerfBenchRunner`:
  - структурированный JSON вместо строки `perfDiag`: объекты/массивы по бакетам (`calls`, `msTotal`, `msPerFrame`, `msPerCall`, `bytesTotal`, `bytesPerFrame`) и счётчикам (`PerfDiagWork`, вызовы/кадр);
  - **раздельные сэмплеры:** `CpuSampler` и `AllocSampler` включаются независимо (в `PerfBenchRunner`/`perf-audit.ps1` — отдельные флаги `-CpuSampler`/`-AllocSampler`; старый `-perfBenchSamplers` оставить совместимым или задокументировать). Базовая CPU-матрица идёт **только с `CpuSampler=1, AllocSampler=0`**; alloc-проход — отдельно на меньшем наборе сценариев;
  - метаданные прогона: commit/build hash (через аргумент или `Application.version`), фактический экран/качество/vSync, сценарий, N, длительность, число кадров, состояние `CpuSampler/AllocSampler`;
  - проверка/сбор `ProfilerRecorder` по категориям (Scripts/Physics/Animation/Rendering/UI/Audio), если счётчики валидны в Development standalone; если нет — не выдумывать, зафиксировать `n/a` и делать deep-dive через Unity Profiler/отдельный захват;
  - сценарии не ломать; при необходимости добавить сценарий укрытий/тактического AI (см. §6) и убедиться, что машины/лагерь в P0-стенд не попадают.
- Инструментация (минимальные coarse-скоупы только вокруг существующих фаз/вызовов; не в inner-loop на каждый юнит; при `CpuSampler/AllocSampler=false` — ранний выход):
  - **не добавлять все недостающие бакеты до первых цифр:** сначала ранний диагностический baseline на существующих бакетах (этап 2), затем добирать только те пробелы, которые объясняют необъяснённые топ-бакеты;
  - при подтверждённых пробелах `PerfDiagBucket`: презентация/IK/аниматор, HUD/мировой оверлей, отряды/команды, урон/взрывы/health, спавн, камера, тактический AI/укрытия, формации/маршруты, звук/VFX-пулы, диспетчер планировщиков/`RuntimeSchedulerHost` (список уточнить по фактическому коду);
  - при подтверждённых пробелах `PerfDiagWork` (перестройки HUD, события отрядов, спавны, урон/взрывы, презентационные dirty/applies и т.п. — только дешёвые инкременты);
  - проверить, что `PerformanceIsolation`-флаги реально гейтят активный код; мёртвые/неподключённые флаги задокументировать (или починить только привязку, не поведение);
  - **overhead `PerfDiagCpu`:** на 100 юнитах тысячи `Begin/End` со `Stopwatch` могут сами влиять на кадр — до доверия разбивке обязательно A/B `CpuSampler 0 vs 1` (сначала на 24, затем на 100); при заметном overhead сократить число скоупов/добавлять их только на границах фаз;
  - **alloc-проход отдельно:** `PerfDiagAlloc` использует `GC.GetTotalMemory` на каждый скоуп — не включать `AllocSampler` одновременно с CPU-матрицей; запускать на меньшем наборе (`Idle/Combat/AiCombat`, N=24/100), отдельно замерять его overhead и помечать шумность;
  - замерить overhead сэмплеров: одинаковый сценарий/масштаб `Samplers 0` vs `CpuSampler` vs комбинации; в реестре и выводах разделять «чистое время кадра», «с CPU-сэмплерами» и «с alloc-сэмплером».
- **Абляция — только грубая оценка сверху, не точная атрибуция:** флаги `PerformanceIsolation` отключают группы систем и меняют поведение; по ним нельзя выводить точные ms/долю механики. Точную атрибуцию дают бакеты/под-бакеты/счётчики/профайлер; абляция нужна лишь чтобы понять порядок величины подсистемы и проверить, что флаг вообще работает.

### 5.3. Раннер `Tools\perf-audit.ps1` (новый)

- `-Check` — лёгкая проверка реестра/покрытия/`stale` (без Unity).
- `-Build [-Tag ...]` — сборка standalone Development через `Unity.exe -batchmode -executeMethod PerfBenchBuild.BuildWindows`; вывод в gitignored `TestResults\perf-audit\build\` (не в `Builds/`, иначе добавить в `.gitignore`; артефакты не коммитить). Перед сборкой/прогонами — взять лок `D:\UnityProjects\.opencode-lock\owner.json`, heartbeat, отпустить в `finally`; при чужом/неистёкшем локе — не запускать.
- `-SkipBuild` — использовать существующий билд.
- Профили запуска: `-Profile Smoke` (24 юнита, проверка вооружения/выстрелов/AI/режимов), `-Profile Early` (ранний диагностический baseline 100/144 на существующих бакетах), `-Profile Full` (полная CPU-матрица), `-Profile Alloc` (отдельный alloc-проход).
- `-Scenario All|Idle|Move|Combat|AiCombat`; `-Units 1,24,48,100,144`; `-Repeats 3`; `-WarmupSeconds 5`; `-MeasureSeconds 20`; `-CpuSampler On|Off`; `-AllocSampler On|Off`; `-Tag <tag>`.
- Запуск exe последовательно с `-perfBench*`; фиксированные разрешение/качество/vSync/`targetFrameRate` как в стенде; логи stdout/stderr и JSON каждого прогона — в `TestResults\perf-audit\<timestamp>\`.
- Валидация каждого JSON: `unitsSpawned == requested`, `frames > 0`, для `Combat/AiCombat` есть выстрелы/тики/счётчики; для smoke дополнительно проверить, что юниты вооружены (не «unarmed»), выстрелы реально идут, `AiCombat` завершается; ошибки — fail прогона, не «успех по exit code». Помнить, что `Combat` синтетический; выводить по нему «FPS полного боя» нельзя.
- Агрегация: медианы по повторам для p50/p95/p99/max, CPU/GPU/main/render, GC, бакетов/счётчиков; сводка `summary.json` + `summary.md`; сводки копировать в `_Docs\Metrics\PerformanceAudit\<tag>\` (только малые файлы; baseline-теги не перезаписывать).
- Для P1-подсистем отдельные heavy-команды через `Tools\gate.ps1` с `-Filter` (Long включается), результаты и условия — в реестр.

---

## 6. Методика замеров

**P0-сценарии** (машины/нейтралы не добавляются; `TestArena`):

| Сценарий | Что нагружает |
|---|---|
| `Idle` | N вооружённых юнитов без приказов/целей: фон анимации/поз/планировщиков/зрения/GC |
| `Move` | многократные приказы движения по NavMesh (маршруты/формации/поворот/анимация) |
| `Combat` | синтетическая скриптовая стрельба по диагностическим целям (`RequireBarrelAlignedToFire=false`): стресс hit-scan, VFX, звука, перезарядки; **не полный боевой путь** |
| `AiCombat` | автономный AI обеих сторон в бою (восприятие, решения, движение, огонь); основной кандидат на «полный бой» |
| `FullFrameCombat` (обязательная проверка) | `AiCombat` + активные HUD/оверлей и камера: убедиться, что оверлей/канвас реально строится (если в стенде/сцене его нет — включить/добавить); сравнить HUD on/off абляцией или отдельным прогоном |

- **Полный кадр обязателен:** выводы о FPS/долях нельзя делать только по синтетическому `Combat`; до закрытия P0 нужен хотя бы один прогон 100 (и 144, если позволяет время) с полным AI и активными HUD/оверлеем. Укрытия/тактический AI — P1 (или добавить в full-frame, если доступно без блокировки P0); `Combat` остаётся стрессом VFX/hitscan/оружия.
- **Масштабы:** 1 (эталон на юнита), 24 и 48 (стыковка с прошлыми замерами), **100** (цель), **144** (запас/суперлинейность). N — суммарно.
- **Ранний диагностический baseline (этап 2, до расширения инструментации):** `Idle/Move/Combat/AiCombat` × {100, 144} × 3 повтора на существующих CPU-бакетах; `CpuSampler=1, AllocSampler=0`; плюс чистый кадр `Samplers Off` 4×{100,144}×3 = 24 прогона; ориентир ~20–30 мин heavy (уточнить на smoke). По результатам — какие пробелы инструментации реально нужны.
- **Полная матрица (этап 3, после точечных доборов):**
  - CPU-проход (`CpuSampler=1, AllocSampler=0`): 4 сценария × масштабы `1/24/48/100/144` × 3 повтора = 60 прогонов + `FullFrameCombat` на 100 (и 144 при возможности);
  - чистый кадр (`CpuSampler=0, AllocSampler=0`): 4 сценария × {100,144} × 3 = 24 прогона;
  - alloc-проход отдельно (`AllocSampler=1, CpuSampler=0`): `Idle/Combat/AiCombat` × {24,100} × 3 = 18 прогонов (шумный срез; не смешивать с CPU-матрицей);
  - общий ориентир полной матрицы — ~40–55 мин + сборка; уточнить фактически; не запускать всё до smoke и раннего baseline.
- **Условия:** одна машина/сборка/сессия для baseline; зафиксировать CPU/GPU, разрешение (1024×768), качество, vSync off, targetFrameRate 0; 3 повтора, медиана; шум/троттлинг фиксировать в примечаниях. Если кадров в окне мало (<200) — увеличить окно и записать это.
- **Метрики:** frame p50/p95/p99/max; CPU/GPU/mainThread/renderThread/presentWait; ms/кадр по CPU-бакетам, ms/вызов, вызовы/кадр, доля main-thread (только CPU-проход); ms/юнит (`ms/кадр / N`); GC B/кадр и B/событие — только из отдельного alloc-прохода (и `PerfDiagAlloc`); счётчики (сканы, тики, выстрелы, VFX/звук, IK, HUD и т.п.); SMR/материалы/вершины/тени; масштабирование `N=100/144` относительно `N=24` (линейно/суперлинейно).
- **Хранение:** сырые JSON/логи — `TestResults\perf-audit\...` (gitignored); малые сводки/медианы — `_Docs\Metrics\PerformanceAudit\baseline-<timestamp>\`; baseline не перезаписывать; новый прогон — новый тег/папка.
- **P1 (после P0, по приоритету):** сценарий укрытий/тактического AI (фиксированный набор укрытий; отдельно от P0-матрицы), `SquadHudPerfPlayModeTests` (детальный HUD/сквад-оверлей на 5×9), `MissionPrepAvailableEquipmentPerformanceTests`, при необходимости `VisionServicePerfPlayModeTests`; условия и результаты — отдельными строками реестра/метрик.
- **P2 (позже/по запросу):** машины/турели, BaseCamp/сохранение, инвентарь/меню; в реестре — строки и статус `outside target`, без включения в P0-стенд.

---

## 7. Этапы работ

| Этап | Работы | Выход и проверки |
|---|---|---|
| **0. Координация и WIP** | Закрыт 2026-12-22: revert cover `bd6bd1ff` и план (`cd649e23`) уже в HEAD; содержательных diff в дереве нет (1600 `M` — только CRLF при `core.autocrlf=true`), untracked нет; `Tools/_tmp_*` не трогаем. Коммитить только явные файлы этапов | База `cd649e23`; дерево по содержимому = HEAD |
| **1. Тонкая карта + правила (timebox 1 light-сессия)** — выполнено 2026-12-22 (реестр v0 53 строки/13 групп, правила, `perf-audit.ps1 -Check` OK) | Инвентаризация по всем подсистемам, но **тонко**: prefab/runtime-матрица (`Unit.prefab`/активные сцены: какие компоненты/`Update`-методы/рендереры реальны для player/AI/selected/LOD), горячие runtime-механики — полная строка, холодные/редакторские/спорные — одной строкой (`event-only/cold`/`unknown`/`dead/legacy`), без пересказа кода. Создан `_Docs\PERFORMANCE_AUDIT.md` v0 (без выдуманных чисел). Обновить `AGENTS.md`, `_Docs/process/PerformancePolicy.md`, `_Docs/README.md`, `_Docs/process/Navigation.md`, `Tools/check-docs.ps1`; добавить лёгкую часть `perf-audit.ps1 -Check` (сборка/раннер — этап 2) | Документ+правила; `Tools/check-docs.ps1` и `perf-audit.ps1 -Check` — OK; отдельный коммит (light, без Unity). Не затягивать: карта не блокирует smoke/ранний baseline дольше одной сессии |
| **2. Стенд-минимум, smoke и ранний baseline (heavy №1)** — выполнено 2026-12-22 | `PerfBenchRunner`: структурированный JSON (`schemaVersion: 2`), метаданные (commit/buildId/экран/качество/сэмплеры/armed/alive/invulnerable), раздельные `-perfBenchCpuSampler/-perfBenchAllocSampler`, `work` из `PerfDiagWork`, `cpuBuckets`/`allocBuckets`; `PerfBenchBuild` → `TestResults/perf-audit/build`; `PerfDiagWork.AppendJson`, `PerfDiagAlloc.GetCalls`; `Tools/perf-audit.ps1`: lock+heartbeat, `-Build`, `-SkipBuild`, `-Profile Smoke|Early|Overhead|Full|Alloc`, ad-hoc, валидация JSON (units/frames/armed/alive/shots/AI/invulnerable/sampler), медианы, `summary.json/md`, копирование в `_Docs/Metrics/PerformanceAudit/<tag>` без перезаписи; тесты `PerfDiag*` +2 (10/10 EditMode) | Build OK (`20261222-224146`); smoke 24: 4/4 сценария, 0 warnings, shots 0/0/478/866, armed 24/24 (`smoke-20261222-stage2`); A/B overhead `CpuSampler` 24/100: без систематического overhead (`overhead-20261222-stage2`); ранний baseline 48 прогонов (4 сценария × {100,144} × 3 × {CPU,clean}): AiCombat 100 58.03/70.24, 144 77.21/101.82 ms p50/p95; Idle/Move/Combat 100 14.12/16.15/28.99 p50 (`early-20261222-stage2`); лок взят/отпущен; коммиты `b5d233cf`, `edde8846`, `f587e33a` + доки |
| **3. Точечные доборы и полная матрица** — выполнено 2026-12-22/23 (`d58ba8ec`, `902fcea1`, `7d1a29f5`) | Добавлены 10 подтверждённых бакетов/обёрток (`squadHud`, `presentationScheduler`, `lodScheduler`, `combatLifecycleScheduler`, `rtsSelection`, `animatorWeaponMode/animatorStance/equippedWeaponPose/weaponReadyHands`, `visualLod`), `SquadSystem` в `TestArena` (`PerfBenchBuild.EnsureTestArenaSquadSystem`), `FullFrameCombat` HUD on/off + отряды игрока, `spawnMs`, `-perfBenchHud`; профиль `Full` (96 прогонов, `N=1` только Idle/Move, боевые с `N=2`), `Alloc` (18). P1: `SquadHudPerfPlayModeTests`, `MissionPrepAvailableEquipmentPerformanceTests`, `CoverPoseMeasurementPlayModeTests`; регрессия TestArena (34/34 + 18/18) | Build `20261222-233131`; `baseline-20261222-stage3` 96/96, 32 группы, 0 failed/skipped; `alloc-20261222-stage3` 18/18; EditMode `PerfDiag` 10/10 (`20261222-233631`); P1 5/5 (`20261223-005910`); deep Unity Profiler не снимался (`M-05`); frame-сценария укрытий/тактического AI на 100 нет (`M-05`); лок отпущен; коммиты этапа |
| **4. Атрибуция, решения и закрытие** — выполнено 2026-12-23 | Бакеты/счётчики/alloc-разложение топ-узлов, суперлинейность/плотность, HUD-дельта, 5 ранжированных узких мест и 5 пакетов оптимизации — `_Docs/PERFORMANCE_AUDIT.md` §6; `Q-01`-предложение (≥30 FPS p95≤33.3 ms на `FullFrameCombat` 100; 144 stress guard p95≤50 ms; 60 FPS — далее; не закрыт); заведены `D-16`/`D-17`/`M-05`/`M-06`, `D-01` закрыт; обновлены `OPEN_ITEMS`/`CURRENT_STATE`/`SESSION_LOG` | Реестр v1.0 актуален, числа с доказательствами; ранжированный список и пакеты есть; `check-docs`/`perf-audit -Check` OK; отдельный коммит; полный gate не запускался |

**Правила коммитов:** один логический пакет — отдельный коммит; только явные файлы; не включать `TestResults`, `Builds`, `Tools/_tmp_*`, чужие WIP-файлы; `git reset/checkout --/restore/clean/stash/rebase` без прямой команды владельца запрещены. Heavy — только под локом, один запуск за раз.

---

## 8. Definition of Done (этого пакета)

- [x] `_Docs\PERFORMANCE_AUDIT.md` создан, подключён к `AGENTS.md` §4/§7, `PerformancePolicy.md`, `README.md`, `Navigation.md`, `check-docs.ps1`; `-Check` работает.
- [x] Реестр тонкий: горячие runtime-механики описаны с активным путём, триггером/каденцией, инструментацией, замером/статусом; холодные/редакторские/спорные — одной строкой (`event-only/cold`/`unknown`/`dead/legacy`); покрыты все подсистемы §2; пересказа кода/дизайна нет; мёртвое/неизвестное отмечено честно.
- [x] Стенд воспроизводим: `Tools\perf-audit.ps1` собирает/запускает `PerfBench`, пишет структурированный JSON с метаданными, считает медианы и валидирует JSON; `CpuSampler` и `AllocSampler` раздельны; raw не в git, сводки в `_Docs\Metrics\PerformanceAudit\`.
- [x] Проверки до доверия выполнены: smoke 24 (вооружение/выстрелы/`AiCombat`/режимы), A/B overhead `PerfDiagCpu` (`0/1`), overhead/шум alloc-прохода зафиксированы; `PerformanceIsolation`-абляция используется только как грубая оценка.
- [x] Ранний диагностический baseline 100/144 (CPU only + чистый кадр) снят до широкой инструментации; полная матрица позже — CPU-проход (1/24/48/100/144 + `FullFrameCombat` с AI и активными HUD/оверлеем), чистый кадр и отдельный alloc-проход; p50/p95/p99/max, CPU/GPU, GC, бакеты/счётчики. Фактически: `N=1` для Idle/Move, `N=2` для Combat/AiCombat; deep Unity Profiler не снимался (`M-05`).
- [x] По итогам: 3–5 ранжированных узких мест с долей/уверенностью и 3–5 конкретных пакетов оптимизации (что/ожидаемый эффект/проверка); предложение владельцу по `Q-01`/первому рубежу (≥30 FPS как первый стресс-ориентир, 60 FPS — отдельная цель, без самовольного закрытия); заведены follow-up `D-*`/`M-*`; `D-01` закрыт после рабочего раннера.
- [x] `check-docs` OK; targeted-тесты/сборка/smoke зелёные; лок отпущен; чужие WIP и `Tools/_tmp_*` не тронуты; полный gate не запускался без прямого запроса.

**Не входит:** оптимизации и удаление мёртвого кода (отдельные пакеты после аудита, с `PERF_LOG.md` и before/after), исправление FPS как таковое, замеры техники/лагеря/меню (P2), полный gate, ручная приёмка геймплея.

---

## 9. Риски и открытые вопросы

- `SquadSystem` в `TestArena` (решение владельца) — реализовано на этапе 3 (`d58ba8ec`); ранний baseline снят без HUD, полный `FullFrameCombat` с HUD on и отрядами игрока — в `baseline-20261222-stage3` (сравнение с `AiCombat` HUD-off: +2.0–2.7 ms p50 / +4.2–4.3 ms p95 clean). `AiCombat`/`FullFrameCombat` — `SetInvulnerable(true)` (непрерывный бой; урон/смерть не нагружены → `M-06`); `Combat` — `RequireReady=false` (синтетический стресс).
- «100 юнитов» трактуются как суммарно (50×50); при трактовке «на сторону» матрица/время ×~4.
- `Q-01` не зафиксирован: рекомендуемый первый рубеж — ≥30 FPS (p95≤33.3 мс) на полном кадре 100; 60 FPS (p95≤16.7 мс) — отдельная следующая цель; окончательные значения после baseline и решения владельца.
- `PerfBench` (standalone Development, build `20261222-233131`) собран/проверен; reflection-загрузка лоадаута проверена smoke (armed 24/24); `TestArena` содержит `SquadSystem`; HUD on только в `FullFrameCombat` (отряды игрока ≤9/отряд), в остальных сценариях HUD off. `Combat` синтетический, не равен полному бою; `AiCombat`/`FullFrameCombat` — `SetInvulnerable(true)`; реальный урон/смерти — `M-06`; deep Profiler/категории — `M-05`.
- Overhead сэмплеров/`PerfDiagAlloc` (`GC.GetTotalMemory` на скоуп) может искажать кадр: A/B `CpuSampler` выполнен (систематического overhead не видно), alloc — отдельный проход `alloc-20261222-stage3`; разброс pass-ов до ~20% (`Move` 100), heap-delta шумен/вложен — доли бакетов ориентировочные, `gcDeltaPerFrame` не использовать.
- Шум/троттлинг CPU: 3 повтора, медиана, одна сессия для baseline; при большом разбросе — больше повторов и пометка в реестре.
- Сценарий укрытий/тактического AI в P1 требует решения по масштабу (нативная арена 10+10+20 или масштабируемый набор укрытий на 100); не блокирует P0.
- Изолированный `VisionService` after-final на 100 уже даёт 7.8–28.3 мс/кадр в зависимости от сценария (без полного HUD/боя); полный кадр будет дороже — 60 FPS на полном 100 юнитов считать дальней целью, а не ожиданием первых правок.

---

## 10. Быстрый старт новой сессии

1. Прочитать `AGENTS.md`, `_Docs/CURRENT_STATE.md`, этот план и `_Docs/plans/Roadmap_2026-12-12.md` §0; проверить `git status --short`, `git log --oneline -5`.
2. Этап 0 закрыт (см. §7; `Tools/_tmp_*` не трогать).
3. Этап 1: тонкая карта `PERFORMANCE_AUDIT.md` + правила + `perf-audit.ps1 -Check`; `Tools/check-docs.ps1`; коммит (timebox — не задерживать замеры).
4. Этап 2: `PerfBench` минимум/метаданные/раздельные сэмплеры/раннер; smoke 24 + overhead; ранний baseline 100/144 (CPU+clean) под локом; коммит. Затем этап 3 — точечные доборы, alloc-отдельно, полная матрица + full-frame AI+HUD и P1; этап 4 — 3–5 узких мест + 3–5 пакетов оптимизации, `Q-01`-предложение, follow-up, доки/журналы. Один heavy-прогон за раз; полный gate — только по прямому запросу.
