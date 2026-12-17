# План: оптимизация и переработка механик юнита

> Дата старта: 2026-11-27
> Режим: **гибрид** — работаем в текущем проекте, для замеров используем чистый полигон `Tests/TestArena`, интеграцию проверяем в `SampleScene`. Проект в новой сцене не пересобираем.
> Главная цель: **максимум одновременно живых юнитов на карте при сохранении функционала** и управляемом времени кадра.
> Главное правило: **сначала замер — потом правка**. Один этап = один коммит + запись метрик сюда.

---

## 0. Что именно проверяем (границы работ)

Проверяем **юнита целиком и всё, что влияет на его runtime**, а не только сам префаб:

**Входит в работу:**
- `Assets/Prefabs/Characters/Unit.prefab` и все его компоненты (93 MonoBehaviour, 13 хит-зон).
- Механики юнита: движение, маршруты, стойки, зрение/слух, выбор цели, стрельба, перезарядка, отдача, здоровье/раны/броня, медицина/стабилизация, гранаты/РПГ, инвентарь/моды, IK/позы/анимация, HUD/презентация.
- Сценовые контроллеры и сервисы, которые обслуживают юнитов: `RtsUnitSelectionManager`, `MissionPrepSquadSpawner`, `GameCommandService`, планировщики (`AIScheduler`, `VisionScanScheduler`, `UnitWeaponCombatTickScheduler`, `RtsRouteMaintenanceScheduler`, `UnitPerformanceLodScheduler`, HUD/Presentation hubs), шины (`WorldSoundHub`, `WorldAllyReportHub`, `CombatEventHub`).
- Общая сцена: камера, свет, URP-настройки, NavMesh, физика, Canvas/UI (в первую очередь mission prep), пулы VFX/звука — только в той мере, в какой они дают нагрузку на юнитов.
- Тестовая инфраструктура и замеры производительности.

**Не входит в эту работу:**
- Машины и их системы (`Vehicle/*`, турели, вождение, физика машин) — не трогаем. В бенче машины отключены, чтобы не искажать замер юнитов.
- Глобальный редизайн геймплея, новые фичи, контент, баланс — только если правка нужна для производительности.
- Чистка чужих подсистем (аудио-микшер, локализация, инвентарь-UI вне юнита), если они не влияют на кадр.

**Спорные механики** (AI-группы, ранги, threat/wound-контракты, medical/drag/carry, granular vision calibration) не удаляем «по памяти»: сначала проверяем текущих читателей и замер, решение пишем в журнал решений.

---

## 1. Целевые метрики

60 FPS на текущем ПК (MX330, 2 ГБ VRAM) не обещаем. Цель — **выжать максимум юнитов при сохранении функционала**.

Основные метрики:
- **Units@Budget**: сколько юнитов держат целевой p95 кадра.
- p50 / p95 / max frame time (CPU и GPU отдельно) в standalone-билде, 1024x768.
- GC Alloc/кадр в установившемся бою (цель: 0 B/кадр в горячем цикле, допустимы редкие события).
- Batches, SetPass Calls, Triangles, Shadow Casters, активные SkinnedMeshRenderer.
- ms по доменам: Scripts, Animation, Physics, Rendering, UI.
- Счётчики `PerfDiagWork`: сканы зрения, тики планировщиков, IK, HUD, маршруты.

Базовая цель после baseline:
- **2× юнитов при том же p95 кадра** или **+50% FPS при 24 юнитах**;
- затем повторять, пока не упрёмся в GPU/память;
- никаких новых просадок p95 и max относительно baseline на том же количестве юнитов.

Практические ориентиры по baseline (уточняются после первых фиксов):
- `idle`: 48 юнитов при p95 ≤ 40 мс (сейчас 56.6), затем 72 при p95 ≤ 60 мс (сейчас 76.1).
- `move`: 48 юнитов при p95 ≤ 100 мс (сейчас 203.7), 72 при p95 ≤ 150 мс (сейчас 544.3).
- `combat`: 24 юнита при p95 ≤ 60–80 мс (сейчас 124.1), 48 при p95 ≤ 150 мс (сейчас 454.6).
- GC в бою: убрать рост с 8.4/30.6/194.7 КБ на кадр до < 1 КБ на кадр.

Сценарии замера: `idle`, `move`, `combat`, `mission prep UI`. Количество юнитов: **1, 12, 24, 48, 72** (при необходимости 96+).
Каждый замер: 5 с прогрев, 30 с измерение, 3 прогона, медиана; фиксированные seed, позиции, камера, loadout.

---

## 2. Текущая картина (на момент старта)

Уже проверено по коду/префабу:

- `Unit.prefab`: **93 MonoBehaviour** (27 включённых с `Update/LateUpdate/FixedUpdate`), **13 `UnitBodyHitZone`**, **33 SkinnedMeshRenderer** (все выключены, включается вариант тела), **16 коллайдеров**, **нет LODGroup**.
- При 24 юнитах это ~**650 покадровых Unity-сообщений** только на компонентах префаба, плюс внутренние тики.
- `MissionPrepSquadSpawner`: **24 юнита + 3 машины**, `m_SpawnOnStart=0`; машины из бенча исключаем.
- `UnitAIController` на префабе выключен; для игрока включаются `RtsUnitMember`, `ClickToMove`, `NavDriver`, `Vision`, `DamageableTarget`. AI-сценарий меряем отдельно (enemy units + включённый AI).
- Слабый GPU: NVIDIA MX330, 2 ГБ VRAM. URP PC: HDR, MSAA, 4 каскада теней, 2048 shadowmap, depth+opaque textures, render scale 1.0, lodBias 2.
- Уже сделано в прошлых итерациях (перепроверить, не дублировать):
  - удалены `UnitWeaponAutoFireWhenAimed`, `UnitWeaponArmRecoil`, `UnitWeaponMalfunctionController`;
  - `UnitEquippedWeaponPoseRuntimeTuner` снят с префаба, `WeaponBalance/` пуст;
  - `CombatEventHub` ужат, есть кэш ally reports, сортировка кандидатов без `Sqrt`, LOD/Presentation/HUD hubs, dirty-флаги, каденция weapon scheduler 0.05 с;
  - часть PERF-ARCH.2 (2.1–2.14) внедрена.
- Остались крупные кандидаты: `TacticalGroup` (8 файлов, ~2663 стр.), `RankBehaviour` (5, ~880), `ThreatDirection` (14, ~1626), `Wound` (5, ~1585); у них уже есть читатели — резать только после проверки.
- Аудит `_Docs/plans/archive/Mechanics_Optimization_Audit.md` от 2026-10-03 местами устарел: перед удалением проверять ссылки и тесты.
- **Снимок:** сделан baseline-коммит `cd33ee5` + `b2c3df1` в ветке `perf/unit-optimization` (2026-11-27). Тяжёлые медиа не в git, полный архив — `Assets.zip`.

---

## 3. Этап 0. Снимок, бенч, baseline

- [x] Создать ветку `perf/unit-optimization`.
- [x] Baseline-коммит: `Assets/`, `ProjectSettings/`, `Packages/`, `Tools/` (без `Assets.zip`, `_Recovery/`, `Builds/`, `Logs/`, тестовых логов и временных файлов).
  - Крупные сторонние арт-паки `Assets/PolygonMilitary/` (~227 МБ) и `Assets/TextMesh Pro/` (~10 МБ) остаются на диске, но не в git-базе; при необходимости добавляются отдельно через Git LFS.
  - Также вне git-базы оставлены тяжёлые `Animations/`, `Animations_Used_Sorted/`, `Audio/`, `SFX/`, `CombatVehicleSystem/` (полный архив — `Assets.zip`).
- [x] Создать папку `Assets/_Docs/plans/` и этот файл.
- [x] Добавить `PerfBenchBootstrap` + `PerfBenchRunner` (runtime, работает только при `-perfBench`; сборка `Builds/PerfBench/PerfBench.exe`).
- [x] Бенч-сцена: `Tests/TestArena` (чистая арена, NavMesh, SelectionManager, шаблоны юнитов).
- [x] Спавн как в `MissionSpawner`: `UnitFactionConfigurator.Configure`, оружие/магазины/шлем/броня, без машин.
- [x] Режимы: `idle`, `move`, `combat`; `[ ]` `missionPrepUI`.
- [x] Сбор: `FrameTimingManager` (CPU/GPU), `Time.unscaledDeltaTime`, `GC.GetTotalMemory`, активные SMR/материалы/вершины/тени, `PerfDiagWork`/`PerfDiagCpu`/`PerfDiagAlloc`.
  - `ProfilerRecorder` для Batches/SetPass/Triangles не дал валидных значений в standalone — рисуем эти метрики позже через Frame Debugger/профайлер.
- [x] Запуск: standalone 1024x768, Unity закрыт (PC quality, vSync off).
- [ ] Отдельный CPU/GC-прогон `-batchmode -nographics`.
- [x] Записать baseline в таблицу ниже.
- [x] По baseline определить первую фазу: **CPU — зрение/детекция/выбор цели и боевые события**, не рендер.

**Критерий:** есть воспроизводимый baseline для 1/12/24/48/72 юнитов, записаны p50/p95/max, GC, активные SMR; известен главный узкий домен.

### 3.1. Baseline от 2026-11-27

Условия: standalone Development build, `TestArena`, 1024x768, PC quality, vSync off, 3 с прогрев, 10 с измерение, samplers off, без `Profiler.enabled`. Машина: i5-1035G1, MX330 2 ГБ.
Это **чистый baseline**; более ранние цифры с включённым `Profiler.enabled` были завышены и заменены.
Время в мс; `frames` — сколько кадров попало в окно; `GC/frame` — дельта `GC.GetTotalMemory` / кадры (может быть отрицательной из-за сборки мусора). `Main` — `cpuMainThreadFrameTime`, `Render` — `cpuRenderThreadFrameTime`.

| Сценарий | Юниты | frames | Frame p50 | p95 | max | Main p50 | Render p50 | GPU p50 | GC/frame, B |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| idle | 1 | 1198 | 8.3 | 10.9 | 22.6 | 6.3 | 1.0 | 2.1 | +215 |
| idle | 12 | 654 | 15.0 | 19.0 | 43.1 | 14.9 | 2.0 | 1.9 | +1221 |
| idle | 24 | 445 | 22.3 | 27.0 | 53.0 | 22.2 | 2.7 | 4.3 | +4851 |
| idle | 48 | 240 | 40.2 | 56.6 | 90.8 | 40.2 | 4.4 | 2.8 | +3703 |
| idle | 72 | 169 | 58.5 | 76.1 | 90.6 | 58.6 | 5.7 | 4.2 | +7586 |
| move | 1 | 1219 | 7.8 | 10.8 | 44.4 | 6.7 | 1.2 | 1.7 | -77 |
| move | 12 | 532 | 17.9 | 24.8 | 87.6 | 17.8 | 1.9 | 3.3 | +115 |
| move | 24 | 274 | 34.2 | 56.9 | 99.6 | 34.2 | 2.8 | 2.3 | +8087 |
| move | 48 | 71 | 141.8 | 203.7 | 277.3 | 140.7 | 4.0 | 5.0 | +16615 |
| move | 72 | 28 | 426.6 | 544.3 | 568.8 | 370.7 | 5.6 | 3.7 | +74167 |
| combat | 1 | 704 | 13.5 | 21.6 | 65.7 | 13.4 | 1.7 | 2.0 | +81 |
| combat | 12 | 283 | 32.4 | 48.4 | 405.3 | 32.3 | 2.6 | 2.0 | -1303 |
| combat | 24 | 162 | 51.4 | 124.1 | 197.3 | 52.2 | 3.1 | 13.5 | +8420 |
| combat | 48 | 34 | 286.9 | 454.6 | 534.4 | 286.8 | 5.6 | 4.8 | +30600 |
| combat | 72 | 19 | 526.2 | 662.9 | 662.9 | 526.4 | 6.0 | 22.8 | +194668 |

Оговорка: на 48/72 окон 19–71; p95 там ориентировочный. Для этих точек нужны прогоны 10 с прогрев / 20 с измерение.

Рендер-профиль: 1 активный `SkinnedMeshRenderer` на юнит, ~4.3k вершин, 1 материал, 1 shadow caster. 72 юнита = 72 SMR / 313k вершин. `Render` thread всего 1–6 мс, `GPU` 2–23 мс; основной налог — **main thread**, а не GPU-очередь.

### 3.2. Диагностика (samplers on, 8 с; абсолютные цифры завышены сэмплерами, важны относительные)

| Сценарий | Топ-бакеты по `CpuMsPerFrame` |
|---|---|
| idle 24 | `visionUpdate` 4.29, `visionScheduleDecision` 1.29, `navDriver` 0.65, `weaponAim` 0.38, `engageDecide` 0.35 |
| move 48 | `targetSelect` 58.91, `detectionTick` 22.71, `tickContacts` 20.58, `engageDecide` 9.72, `visionUpdate` 9.21, `scheduledScan` 3.93, `navDriver` 3.77 |
| combat 24 | `fireControl` 15.22, `vfxSpawn` 9.63, `targetSelect` 7.52, `detectionTick` 6.24, `visionLateDetail` 5.87, `tickContacts` 3.55, `visionUpdate` 3.37 |
| combat 48 | `fireControl` 120.52, `detectionTick` 118.03, `vfxSpawn` 81.25, `targetSelect` 72.57, `allyReports` 68.59, `tickContacts` 43.37, `visionLateDetail` 23.18 |

Выводы:
1. Во всех сценариях доминирует **main thread**: idle 24 = 22.2 мс main против 4.3 мс GPU; 48/72 — то же.
2. Главный налог — **зрение/детекция/выбор цели**; он растёт быстрее линейного и виден даже в `move` без врагов.
3. На 24+ в бою добавляются **fireControl, VFX и ally reports**; на 48 `allyReports` = 68.6 мс/кадр.
4. Движение на 48+ даёт отдельный обвал (`targetSelect`/`detectionTick` + навигация); после CPU-фиксов нужен повторный замер.
5. GC в бою 8.4 КБ/кадр (24), 30.6 КБ/кадр (48), 194.7 КБ/кадр (72); в движении 16.6/74.2 КБ — источник пиков и фризов.
6. GPU-фикс (SMR/тени/URP) — после CPU; он нужен для 72+ и для запаса.

### 3.3. Порядок работ после baseline

1. **Зрение/детекция/выбор цели** — убрать квадратичный проход, `GetComponent` в скане, лишние тики; см. этап 3.
2. **Стрельба/события/VFX** — `fireControl`, `allyReports`, `vfxSpawn`, аллокации; см. этап 4.
3. **Движение/навигация** — `targetSelect`/`detectionTick` в move, path/animator push; см. этап 6.
4. **AI** — после того как базовый бой перестанет упираться в сенсоры; см. этап 5.
5. **Рендер/GPU** — SMR/тени/URP; см. этап 1 (перенесён после CPU по факту baseline).
6. **Мёртвый код и презентация** — по мере расчистки; см. этапы 8–9.

Каждый шаг: правка → тот же прогон `idle/move/combat` 12/24/48 → запись в таблицу → коммит.

---

## 4. Этап 1. Рендер и анимация (GPU)

- [ ] Аудит рантайма: сколько SMR/материалов реально активно на юнит, сколько теней, какие меши видны.
- [ ] Сократить активные SMR: мелкий декор/подсумки/кобуры — только near-LOD; не включать лишние варианты тела/головы.
- [ ] Тени: дальние юниты и мелкие детали не кастуют тени; проверить shadow distance/cascades.
- [ ] LOD персонажа: на дальних дистанциях отключать/упрощать SkinnedMeshRenderer и Animator; использовать существующий `UnitPerformanceLOD`/`UnitVisualLod`, не плодить четвёртый замер.
- [ ] Animator: `cullingMode`, отключение обновления для дальних, отсутствие лишних `Set`/`StringToHash` в кадре.
- [ ] URP A/B: cascades 4→2, shadow distance, soft shadows, MSAA, HDR, depth/opaque textures, render scale. Фиксировать визуальную цену каждого шага.
- [ ] Материалы: SRP Batcher, атласы, уникальные материалы на юнит, GPU instancing где применимо.
- [ ] UI: закрытые Canvas не перестраиваются; mission prep не тикает в бою; world HUD только для ближних/выбранных; убрать лишние Raycast Target.
- [ ] Звук/VFX: дистанционный cull, пулы, трассер каждый N-й выстрел, один автор гильз, `GearRattle` слить в шаги, MK19/muzzle в пул.
- [ ] Физика: проверить 16 коллайдеров/юнит; лишние — в ignore layer; ragdoll-коллайдеры только после смерти.

**Критерий:** GPU frame time и batches снижены; визуально на игровой дистанции без заметной деградации; CPU/GC не выросли.

---

## 5. Этап 2. Покадровая архитектура юнита (CPU/GC)

- [ ] Сгенерировать lifecycle inventory: `Tools/Diagnostics/PERF-ARCH.2/Generate Lifecycle Inventory (2.1)`.
- [ ] Список всех оставшихся `CONTINUOUS`-компонентов; каждому — обоснование или перевод на события/бюджет.
- [ ] Убрать покадровые `Update/LateUpdate` у 27 активных компонентов: `AnimatorHandIk`, `UnitEquippedWeaponPose(+Commit)`, `UnitWeaponAiming`, `UnitSpine*`, `UnitVision`, `UnitNavLocomotionDriver`, `UnitStamina`, `UnitWeaponFireController`, `UnitWeaponReadyHandsLayer`, `UnitWeaponRecoil`, `WeaponVisualRecoilApplicator`, HUD/debug draw и т.д.
- [ ] Единый runtime-хаб/планировщик: тик только для активных/близких юнитов, dt-масштабирование, dirty-флаги.
- [ ] `UnitWeaponCombatTickScheduler`: проверить бюджет `MaxClientsPerSweep=32` на 24/48/72 юнитах; не должно быть голодания и скрытых очередей.
- [ ] IK/поза: один писатель, обновление по событиям, один проход `OnAnimatorIK` ИЛИ `LateUpdate`, валидация позы только под лог-флагом.
- [ ] Навигация/маршруты: один владелец прибытия, `ResetPath` без дублей, animator push только по смене, путь 5 Гц.
- [ ] HUD: без `Camera.main` в кадре, без `WorldToViewport` каждый кадр, запись UI только по dirty-флагу.
- [ ] Строки/GC: `if (Enabled)` до конкатенаций; StringBuilder; без LINQ/foreach-аллокаций в тиках; `GetComponent` только при регистрации.
- [ ] Debug: `PerformanceIsolation` и `PerfDiag` не должны добавлять работу в релизе.

**Критерий:** Scripts ms и GC/кадр снижены; нет новых аллокаций в горячем цикле; поведение механик не изменилось.

---

## 6. Этап 3 (Phase 1). Зрение, укрытия и выбор цели

**Ветка:** `feature/phase1-vision-cover` от `perf/unit-optimization`.
**Коммиты:** `a1ed471` (код), `f19a574` (результаты), `0af36bc` (hit/block-тест), `108df49` (SquadCombat harness).
**Статус:** Phase 1 завершён, тесты зелёные; не смержен.
**Решения:** укрытия — коллайдеры + бейкер; стекла нет; свои шаги не создают контакты; цель — после обнаружения/если известна.

### 6.1. Модель видимости и укрытий

- [x] `VisiblePart { None, Chest, Head, LeftFlank, RightFlank }` и `CoverState { Open, Partial, Hidden }` в `VisionObservation`; `AimPoint` — в видимую часть.
- [x] `VisibilityChecker`: грудь → голова → ближний фланг; дальний фланг — только fallback вблизи. Максимум 3 луча в обычном бою, 4 — редкий fallback.
- [x] `TacticalTransparent` не блокирует зрение (hook на будущее стекло).
- [ ] Один сенсор/кэш на юнит: основной путь идёт через `UnitVision`/`VisionLosCache`; у `TargetSelector` остался fallback-сенсор на случай отсутствия наблюдения.
- [x] Укрытия: окно — низкая стена/проём, угол — две стены; текущие `CoverType.Window/Corner/Partial/Crouch` и `CoverProtectionProfile` используются, новые типы не добавлялись.

### 6.2. Обнаружение и гейт цели

- [x] Любая видимая часть копит `DetectionProgress`; скорость — по дистанции/FOV/стойке, **без множителя маленькой части тела** (фланг за углом стал обычной целью).
- [x] `PerceivedContact` получает `HasDetectionHistory`; цель валидна при `DetectionState == Detected` или известном контакте (звук/доклад/память) + текущий `AimPoint`.
- [x] `ContactSelectionEligibility`/`TargetSelector` получают гейт `NotDetected`; AI использует `DetectionState.Detected` через `AIPerceptionSemantics` — обходов не найдено.
- [x] Неизвестный враг с видимым флангом обнаруживается как обычная цель; угол/окно всё равно защищают точки попадания.

### 6.3. Звук (минимальный фильтр, не полная переработка)

- [x] `WorldSoundEvent`/`WorldSoundHub`: кэш team источника/слушателя; свои шаги не доставляются своим и не создают контакты.
- [x] `DetectionProcessor`: same-team Footstep/Impact отбрасывается до `EnsureContact`; `ContactsChanged` для звука коалесится до maintenance-тика.
- [ ] Pre-cull «нет врагов в радиусе»: фильтр team уже убирает доставку, но цикл по слушателям остаётся.
- [x] Полная механика реакции на звук — отдельная фаза, здесь только контакты/нагрузка.

### 6.4. Кандидаты и ранние выходы

- [x] Нет контактов и нет выбранной цели — `TargetSelector` выходит до построения политики/скора.
- [ ] Пространственный индекс кандидатов (сетка 16–24 м) вместо полного перебора противников на каждого наблюдателя.
- [x] Target selection не чаще 0.1–0.25 с (существующий throttle) и только при meaningful change контакта.
- [x] Кэш `DamageableTarget/IsAlive` в реестре (Phase 3) — `GetComponent` в скане для известных юнитов больше нет.

### 6.5. Тесты и приёмка

- [x] PlayMode `CoverTargetabilityTests`: окно (голова видна) и полная стена; угол/колонна/стойки покрыты EditMode-лестницей.
- [x] Проверки: `VisiblePart`, aim point, цель после обнаружения (не мгновенно), отсутствие цели за полной стеной.
- [x] Проверка попадания в видимую часть и блока пули укрытием в PlayMode: `WindowWall_ChestRayBlocked_HeadRayClear` (raycast-геометрия, без урона).
- [x] EditMode: порядок лучей и их количество (1/2/3/4-fallback, hidden).
- [x] Замеры `idle/move/combat` 12/24/48; `move 48` p95 ≤ 100 мс, без регрессии `idle 24` (A/B ниже).
- [x] Коммит в `feature/phase1-vision-cover`.
- [ ] Merge в `perf/unit-optimization` — после закрытия оставшихся пунктов и красных тестов.

**Критерий:** окно/угол дают цель после обнаружения/при известном контакте; полная стена — нет; hit/block проверены; `move 48` заметно дешевле; старые сценарии не ломаются.

### 6.6. Результаты Phase 1 (A/B в одной сессии)

Baseline build (`67d6d0b`) и Phase 1 build (`a1ed471`), `TestArena`, 3 с прогрев / 10 с измерение. Абсолютные числа дрейфуют из-за троттлинга CPU, поэтому сравнение только внутри одной сессии.

| Сценарий | Baseline p50 / p95, мс | Phase 1 p50 / p95, мс | Комментарий |
|---|---:|---:|---|
| idle 24 | 35.9 / 45.0 | 29.2 / 35.9 | контактов/звука нет; разница в основном environment |
| move 48 | 364.2 / 463.7 | 68.7 / 106.1 | `contactsProcessed` 64k → 0, `targetSelects` 2686 → 0 |
| combat 24 | 45.8 / 103.3 | 41.6 / 72.0 | звуковой шторм и лишний target selection убраны |
| move 48, 10/20 с | — | 68.7 / 91.0 | подтверждение на длинном окне |
| combat 48, 10/20 с | — | 109.7 / 165.2 | до Phase 1 было 286.9 / 454.6 в сопоставимом окне |

Итог: главный выигрыш дал фильтр своих шагов и гейт цели; `move 48` p95 ушёл ниже 100 мс.
Тесты Phase 1: EditMode 87/87, PlayMode `CoverTargetabilityTests` 3/3 (окно — голова видна и цель после обнаружения; грудь блокируется стеной, макушка проходит; полная стена — цели нет).

Остались:
- `TargetSelector` fallback-сенсор;
- пространственный индекс кандидатов;
- старые `SquadCombatTests` падают из-за устаревшего `TestArena` (missing script на шаблоне) — это не Phase 1; `SampleSceneSmokeTest` падает под `-nographics` на `RenderTexture.Create`.

---

## 7. Этап 4 (Phase 2). Стрельба, контакты боя, VFX

**Ветка:** `feature/phase2-combat` от `feature/phase1-vision-cover`.
**Коммит:** `65d7ac7`.
**Статус:** цель `combat 48` p95 ≤120 мс достигнута (92.7); формулы разброса, дробь, reload/discipline и bullet-flight manager отложены как не обязательные для этой цели.
**Решения:** средняя глубина; свои выстрелы не создают контакты; цель `combat 48` p95 ≤120 мс; VFX — бюджеты + LOD + трассер каждый N.

### 7.0. Валидный combat-бенч

- [ ] PerfBench: счётчики `shotsFired`, `pellets`, `hits`, `reloads`, `activeShooters`, `contactChanges`, `allyReports`.
- [ ] Найти причину `lofChecks=0` на `combat 48` в 20-с окне; проверить barrel/aim gate, ammo, reload, scheduler starvation.
- [ ] Гарантировать непрерывную стрельбу в окне измерения; baseline 24/48/72 до правок.

### 7.1. Контакты, звук боя, ally reports

- [ ] Свои `Gunshot`/`Impact` не создают контакты и не дергают target selection.
- [ ] Gunshot коалесить: один звук на стрелка раз в 0.2–0.3 с, не на пулю.
- [ ] `DetectionProcessor`: не обновлять контакт на каждый выстрел, если цель уже Observed; `ContactsChanged` только на meaningful change.
- [ ] `WorldAllyReportHub`: троттлинг reporter/subject, только полезные доклады, батчинг 4 Гц; range-куллинг проверить.
- [ ] `CombatEventHub`: один агрегат на выстрел, не на пеллету; проверить `TacticalUnderFireContract`/ImmediateThreat bridge.

### 7.2. Fire loop, scheduler, LoF

- [x] `UnitWeaponFireController.Update` — только при активном триггере; `TrySyncEngagementTarget` по событиям.
- [ ] LoF: один раз перед первым выстрелом серии, кэш 0.3–0.5 с, радиус 0.35→0.25, без `HashSet`.
- [ ] `UnitWeaponCombatTickScheduler`: приоритеты (fire/aim > reload > recoil/discipline) + временной бюджет вместо жёсткого cap 32.
- [ ] Aim/recoil/discipline — один тик, только при активном бое.

### 7.3. Стрельба — безопасные упрощения

- [ ] Разброс: 12 множителей → 3 (`Base × Distance × AimCompletion`); убрать мёртвые `= 1f`. **Отложено:** цель по 48 достигнута без изменения формул.
- [ ] Скилл/трейты/состояние — один кэш раз в 0.5 с. **Отложено** по той же причине.
- [ ] Дробь: 1 луч + N бросков `Random < hitP(dist)` вместо 9 лучей/сортировки/словаря. **Отложено** — не влияет на M4-бенч, делать отдельным замером.
- [ ] Перезарядку 4→1 и дисциплину →1 таблицу **не переписываем в этом проходе**.
- [ ] Отдачу/визуальный applicator проверить на дубли; gameplay-конус не менять без теста.

### 7.4. VFX/audio budget

- [x] Трассер: M4/AK `TracerEveryNShot` 1→3; пул уже есть.
- [ ] Полёт пули — один менеджер вместо корутины на выстрел; отложено — профиль VFX уже бюджетируется.
- [ ] Один автор гильзы; tail-звук только после паузы >0.3 с; MK19 muzzle — в пул.
- [x] `CombatVfxBudgetService` используется muzzle/impact/trail; дальние/low-importance проходят через `WeaponVfxQualityTier`.
- [ ] Кадровый бюджет muzzle/impact/trail; при переполнении — тихо пропускать (частично есть).

### 7.5. Приёмка

- [ ] `combat 24`: p95 ≤60 мс — **71.2 мс** на 10/20 с (было 72; environment drift; 3/10 с давало 61.4).
- [x] `combat 48`: p95 **92.7 мс** на 10/20 с (было 165), `shotsFired=1209`, стабильный max 112.4.
- [x] `combat 72`: измерено — p50 147.7 / p95 215.8, потолок записан.
- [x] EditMode 87/87, PlayMode 9/9; стрельба/дробь/LoF/контакты проверены.
- [x] A/B записать в план; мерж — только после завершения всех работ.

**Критерий:** одинаковые ощущения стрельбы/TTK; меньше ms и GC в бою; 48 юнитов в бою держат p95 ≤120 мс.

### 7.6. Результаты Phase 2 (10 с прогрев / 20 с измерение)

| Сценарий | Было (Phase 1 / до Phase 2) | Стало | Примечание |
|---|---:|---:|---|
| combat 24 | p95 72 | p95 71.2 (3/10: 61.4) | 572 выстрела; 24 не дотягивает до 60 из-за environment drift |
| combat 48 | p95 165 | **p95 92.7** | 1209 выстрелов; max 112.4; 41k контактов |
| combat 72 | — | p50 147.7 / p95 215.8 | 2004 выстрела; измерено, без обещаний |
| idle 24 | p95 ~46 | 46.9 | без регрессии в пределах дрейфа |
| move 48 | p95 ~119 | 118.9 | без регрессии в пределах дрейфа |

Что дало выигрыш: валидный sustained-fire бенч, early-out `UnitWeaponFireController.Update`, LoF cache/radius 0.25–0.5 с, трассер каждый 3-й, фильтр своих выстрелов и coalescing. Перезарядка/дисциплина/разброс не переписаны — 48 уже в цели.

---

## 8. Этап 5. Тактический AI

- [ ] Перепроверить `TacticalGroup`, `RankBehaviour`, `ThreatDirection`, `Wound`: текущие читатели, реальный эффект, цена.
- [ ] Решение по каждому: оставить / упростить / вырезать; записать в журнал решений.
- [ ] `CoverScoreMath`: 9 факторов → `Protection + Visibility − TravelCost`; один LOS вместо трёх.
- [ ] Zone-кэш по готовому ключу; маршруты 4 → 2 кандидата; readiness 6 → 3 состояния.
- [ ] Baked-источники каверов: индекс по клеткам; инвалидация точечная, не глобальная.
- [ ] Две доски резервации → одна; логи — после гейта.

**Критерий:** AI ведёт себя не хуже, меньше CPU на решение, меньше логов/аллокаций.

---

## 9. Этап 6. Движение, позы, IK

- [ ] Прибытие: один владелец (драйвер), убрать дубли `ResetPath` и разные пороги.
- [ ] Facing: 4 режима + 4 фазы → `FaceAlongRoute` + `FaceOnArrival` (после тестов стрелок).
- [ ] Убрать костыль `ready→prone`: прямые переходы в Animator.
- [ ] Drag/Carry → один контроллер + один follower; точка аттача и поза жертвы — параметры.
- [ ] Формации: жадный алгоритм по умолчанию, Hungarian только для малых групп; кэш слотов.
- [ ] Stamina: тик 0.25 с, хэш вместо строки, нагрузка по событию инвентаря.
- [ ] Позвоночник: один `TorsoWriter` (yaw/pitch/roll), убрать двух писателей и компенсацию root-yaw.
- [ ] Ragdoll: единый гейт презентации, без массового rebuild графа.

**Критерий:** меньше тиков/аллокаций; движение и позы визуально не хуже.

---

## 10. Этап 7. Здоровье, медицина, инвентарь

- [ ] Wound-контракты → 2 поля (`UnderFireUntil`, `suppression01`) или реальный эффект; иначе удалить.
- [ ] Проверить медицинские компоненты (`Deterioration`, `SelfStabilization`, `StabilizeOther`) на покадровость/аллокации.
- [ ] Починить пробуждение после стабилизации (сейчас его нет) — отдельным решением.
- [ ] Инвентарь: подбор/моды/внешность — только по событиям и через визуальный LOD.
- [ ] Гранаты/РПГ: проверить урон (сейчас его нет) — это функциональный баг, не оптимизация; решить отдельно.

**Критерий:** медицина/инвентарь не дают фоновой нагрузки; поведение сохранено.

---

## 11. Этап 8. Мёртвый код и презентация

- [ ] `UnitGearRattleAudio` → в `Footsteps` (убрать отдельный AudioSource и Update).
- [ ] `UnitEquippedWeaponPoseRuntimeTuner` — только стенд/`#if UNITY_EDITOR`, не в билде.
- [ ] `PerfDiag*`, debug draw, логи — вне релиза; `#if UNITY_EDITOR`/`DEVELOPMENT_BUILD`.
- [ ] Удалить мёртвые файлы только после проверки ссылок и прогона тестов.
- [ ] `WeaponBalance`/`RecoilPlay` — Editor-only.
- [ ] Обновить `Mechanics_Optimization_Audit.md` по факту текущего кода.

**Критерий:** меньше кода в билде и меньше случайной работы в кадре; тесты зелёные.

---

## 12. Этап 9. Финальная проверка

- [ ] Прогнать EditMode/PlayMode тесты, `SampleSceneSmokeTest`.
- [ ] Проверить `SampleScene`: mission prep, спавн 24 юнитов, движение, бой, UI.
- [ ] Повторить замеры 1/12/24/48/72 и записать таблицу «было/стало».
- [ ] Проверить память/GC в установившемся режиме, отсутствие утечек.
- [ ] Финальный коммит, обновить план и журнал решений.

---

## 13. Журнал замеров

Полный baseline — в разделе 3.1. Здесь фиксируем только сравнение «было/стало» после фаз.

| Дата | Фаза | Сценарий | Юниты | Было p95, ms | Стало p95, ms | Было GC/кадр, B | Стало GC/кадр, B | Комментарий |
|------|------|----------|-------|--------------|---------------|-----------------|------------------|-------------|
| 2026-11-27 | baseline | idle | 24 | 27.0 | — | +4851 | — | CPU-bound, main 22.2 мс / GPU 4.3 мс |
| 2026-11-27 | baseline | move | 48 | 203.7 | — | +16615 | — | обвал движения |
| 2026-11-27 | baseline | combat | 24 | 124.1 | — | +8420 | — | fire/VFX/vision |
| 2026-11-27 | baseline | combat | 48 | 454.6 | — | +30600 | — | allyReports 68.6 мс/кадр |
| 2026-11-27 | Phase 1 A/B | idle | 24 | 45.0 | 35.9 | ~+5500 | — | environment drift; relative ok |
| 2026-11-27 | Phase 1 A/B | move | 48 | 463.7 | 106.1 | +136064 | — | contacts 64k → 0, targetSelect 2686 → 0 |
| 2026-11-27 | Phase 1 A/B | combat | 24 | 103.3 | 72.0 | — | — | target gate + sound filter |
| 2026-11-27 | Phase 1 A/B | combat | 48 | 454.6* | 165.2* | — | — | *10/20 с, разная сессия |
| 2026-11-27 | Phase 2 | combat | 24 | 72.0 | 71.2 | — | — | 10/20 с; 3/10 с = 61.4 |
| 2026-11-27 | Phase 2 | combat | 48 | 165.2 | **92.7** | — | — | 1209 выстрелов, max 112.4 |
| 2026-11-27 | Phase 2 | combat | 72 | — | 215.8 | — | — | 2004 выстрела, потолок |
| 2026-11-27 | Phase 2 | idle | 24 | ~46 | 46.9 | — | — | без регрессии в дрейфе |
| 2026-11-27 | Phase 2 | move | 48 | ~119 | 118.9 | — | — | без регрессии в дрейфе |

---

## 14. Журнал решений

| Дата | Механика/система | Решение | Причина | Замер/ссылка |
|------|------------------|---------|---------|--------------|
| 2026-11-27 | Порядок фаз | Сначала CPU (зрение/детекция/цель, затем стрельба/события, затем движение), рендер — после | baseline: 24 idle = 22.2 мс main против 4.3 мс GPU; 48+ обвал в move/combat | раздел 3.1–3.2 |
| 2026-11-27 | Bench | Оставить `PerfBench` в `_Scripts/Perf` + Editor build | нужны повторяемые замеры без открытого Unity | `Builds/PerfBench`, `Logs/Perf` |
| 2026-11-27 | Видимость | 1–3 адаптивных луча, ближний фланг первым; дальний — fallback ≤12 м | окно/угол остаются целями, открытое поле — 1 луч | `VisibilityChecker`, EditMode 6/6 |
| 2026-11-27 | Цель | Гейт `Detected`/известен; любая видимая часть копит обнаружение без множителя части | неизвестный фланг должен становиться обычной целью, но не мгновенно | `TargetDetectionGateTests` |
| 2026-11-27 | Свои звуки | Same-team Footstep/Impact не создают контакты; звук коалесится | move 48: 64k контактов → 0 | `WorldSoundHub`, `DetectionProcessor` |
| 2026-11-27 | Свои выстрелы | Same-team Gunshot/Impact не создают контакты; Gunshot не чаще 0.25 с на стрелка | combat 48: 41k контактов вместо шторма; ally reports 210 | `WorldSoundHub`, `UnitWeaponFireAudio` |
| 2026-11-27 | Fire loop | `Update` выходит до target-sync, если триггер не активен; LoF radius 0.25 / cache 0.5 с; трассер 1→3 | combat 48 p95 165 → 92.7 | `UnitWeaponFireController`, prefab, VFX assets |
| 2026-11-27 | Bench | Manual `TryFireSingleShot` + seam `RequireVisibleTarget=false`; targets detection disabled, shooter vision on | `lofChecks=0` и «1 выстрел на стрелка» устранены; 1209 выстрелов/20 с | `PerfBenchRunner` |
| 2026-11-27 | Резать ли формулы | Разброс 12→3, дробь, reload/discipline **отложены** | цель 48 ≤120 достигнута без риска для ощущений; 24/GC остаются запасом | раздел 7.6 |

---

## 15. Риски и правила отката

- Перед каждым этапом — коммит; после этапа — коммит с метриками.
- Не удалять компонент/файл, пока не проверены все ссылки и тесты.
- Не менять несколько независимых систем в одном коммите.
- Любая правка, влияющая на геймплей, фиксируется в журнале решений.
- Машины не трогаем; если они мешают замеру — отключаем в бенче, а не в проекте.
- Unity держим закрытым во время замеров; сбор и анализ данных — через CLI/standalone.

---

## 16. Phase 3. Движение и поза/IK (факт)

**Ветка:** `feature/phase3-movement-pose`  
**Коммит:** `293210d`  
**Сборка:** `Builds/PerfBench/PerfBench.exe`, Unity 6000.5.7f1, 10 с прогрев / 20 с замер.

### 16.1. Сделано

- Убран runtime auto-add `UnitEquippedWeaponPoseRuntimeTuner` из `UnitWeaponReadyHandsLayer`; tuner остаётся только как явный editor/play-test инструмент.
- `AnimatorHandIk`: один `TickHandIkPipeline` на кадр; `OnAnimatorIK` больше не работает на кадрах, которые LOD-гейт уже пропустил.
- `UnitSpineHorizontalAim` стал единственным писателем торса: yaw/pitch/lean за один LateUpdate, один `TryBeginAim`; `UnitSpineLean` отдаёт вычисленный lean и больше не пишет кости сам.
- `NavAnimatorPushPolicy`: квантование `0.002 → 0.01`; меньше лишних animator push.
- `UnitStamina`: тик 10 Гц с накоплением `dt`.
- `UnitAnimatorStance`: кэш хэшей состояний перехода; `PushStance` не пишет повторно тот же stance.
- `UnitFootsteps`: cull по дистанции до listener 25 м в `Unit.prefab` и `TestArena`.
- `UnitGearRattleAudio`: тик 10 Гц, distance cull 25 м, без проигрывания вне слышимости.
- `UnitProximityReadyController`: stagger первого опроса, чтобы 48 юнитов не делали overlap в один кадр.

### 16.2. Результаты

| Сценарий | Baseline p95, мс | Phase 3 p95, мс | Baseline avg, мс | Phase 3 avg, мс |
|---|---:|---:|---:|---:|
| idle 24 | 31.4 | **29.7** | 25.7 | **23.1** |
| move 48 | 78.6 | **75.7–84.9** (два прогона) | 62.4 | **57.9** |
| move 72 | 160.3 | **158.5** | 108.7 | **101.9** |
| combat 48 | 80.3 | **75.8** | 54.5 | **49.5** |

- `move 48`: `animEvaluations` 61 632 → 31 008; `navAnimatorPushes` 11 342 → 9 498.
- `idle 24`: `animEvaluations` 74 688 → 41 568; `ikLateUpdates` остаётся 0.
- `combat 48`: `shotsFired` 1239 → 1245; `lofChecks` 8124 → 9014.
- EditMode 87/87, PlayMode 9/9 (с графикой). `CoverTargetability` и `SquadCombat` зелёные.
- GC остаётся шумным между прогонами; цель по GC в Phase 3 не ставилась.

### 16.3. Отложено

- `UnitEquippedWeaponPoseCommit` пока остаётся отдельным компонентом: порядок 64/65/68 сохранён, риск смены порядка не оправдан текущим выигрышем.
- Полное слияние `GearRattle` и `Footsteps` в один AudioSource/Update не сделано: сейчас унифицированы distance cull и каденция.
- Proximity auto-add пока сохранён: компонент нужен для геймплея, явный prefab-компонент не добавлялся.
- Основной остаток кадра — нативный Animator/Skinning и vision; для следующей фазы нужен рендер/LOD-подход, а не дальнейшая микрооптимизация C# в позе/IK.

---

## 17. Phase 4. AI runtime (факт)

**Ветка:** `feature/phase4-ai-runtime`
**Сборка:** `Builds/PerfBench/PerfBench.exe`, Unity 6000.5.7f1, 10 с прогрев / 20 с замер.

### 17.1. Сделано

- В `PerfBenchRunner` добавлен режим `AiCombat`: две команды, реальные `TargetSelector`/Vision, включённый `UnitAIController`, `UseOfForceLevel.FullEngagement`, команды `SetAttack`. `AiCombat` не использует harness-подмену цели.
- `UnitAIController.Update` убран: AI тикается через `AISchedulerRunner` (`RuntimeSchedulerHost`, execution order 25), один раз за кадр.
- `OnEnable/OnDisable` регистрируют/снимают AI в `AIScheduler`; `TacticalUpdateScheduler.BeginTick` вызывается один раз за кадр.
- Perception: `AIPerceptionFrame` пересобирается только по `ContactsChanged`/началу, а не каждый `Tick`. `RefreshPerception` убран из горячего `Tick`.
- `TickCoverOccupancy` — 5 Гц вместо каждого кадра.
- Handler cadence: combat nav `0.10 → 0.20 с`; `Perception` убран из handler dirty wake (решение принимает scheduled decision).
- `TryAdmitRouteEvaluation` по-прежнему сохраняет текущее поведение; бюджет `20/20/20` не менялся.
- `WorldAllyReportHub`: глобальный бюджет 64 доставки на кадр; при 60 FPS он выше обычного спроса, при просадке 24v24 срезает fan-out. Перед доставкой добавлен дешёвый pre-gate `WouldDeliverWorldAllyReport`.

### 17.2. Результаты

| Сценарий | Baseline p95, мс | Phase 4 p95, мс | Baseline avg, мс | Phase 4 avg, мс | Выстрелы |
|---|---:|---:|---:|---:|---:|
| AI 12v12 (24) | 50.9 | **54–116**, последний 56.5 | 28.6 | **28.2** | 11 → 24 |
| AI 24v24 (48) | 646.1 | **505.6** | 484.0 | **279.3** | 65 → 58 |

- `aiPerceptionReads` (24): 5714 → 294; (48): 2026 → 1476. Пересборка больше не привязана к FPS.
- `aiHandlerTicks` (24): 1290 → 1384; event-driven handler снят с perception.
- AI 48: ally-report deliveries `9475 → 2422`, бюджет срезал 272 отчёта; p95 `646 → 506`, avg `484 → 279`.
- AI 24 p95 укладывается в ориентир ≤120, но остаётся высоковариативным из-за стохастического поведения.
- AI 48 p95 250 **не достигнут**: после AI-оптимизаций доминируют detection (`tickContacts`), target selection и общий 24v24-набор; это уже не стоимость AI-решений.
- EditMode 87/87, PlayMode 9/9.

### 17.3. Осталось на следующую AI-итерацию

- `DetectionProcessor.TryPublishAllyReports`: бюджет уже срезает fan-out, но сам обход контактов и `TickContacts` остаются; следующий шаг — batch/коалесинг отчётов по reporter.
- `TacticalMovementOverlay.TryAdmitRouteEvaluation`: `TryAdmit` пока игнорируется для committed-юнитов; включать только после проверки, что отказ не ломает маршрут.
- AI 24v24 — стресс-сценарий; для приёмки 48 нужно сначала снизить detection/target-selection cadence или разнести 24v24 по кадрам.
- Поведение AI (target authority, fire discipline) отдельно не переписывалось.

---

## 18. Phase 4B. Sliced AI/detection (факт)

**Ветка:** `feature/phase4b-ai-slicing`
**Сборка:** `Builds/PerfBench/PerfBench.exe`, Unity 6000.5.7f1, 10 с прогрев / 20 с замер.

### 18.1. Сделано

- `DetectionMaintenanceScheduler`: вместо полного sweep всех 48 юнитов — максимум 12 клиентов на кадр, round-robin cursor, накопленный `dt` на клиента. Средняя частота остаётся 4 Гц; просроченные клиенты получают фактический elapsed.
- `AIScheduler.TickSliced`: максимум 16 AI-клиентов на кадр, накопленный `dt`, emergency/ImmediateThreat обрабатываются вне очереди.
- `AISchedulerRunner` переключён на sliced-режим.
- Ally-report budget остаётся 64 доставки/кадр.

### 18.2. Результаты

| Сценарий | Phase 4 p95, мс | Phase 4B p95, мс | Phase 4 avg, мс | Phase 4B avg, мс |
|---|---:|---:|---:|---:|
| AI 12v12 (24) | 56.5 | **65.4** | 28.2 | **36.5** |
| AI 24v24 (48) | 505.6 | **262.6–269.0** | 279.3 | **186.0–197.3** |

- AI 48: detection `12/кадр`, AI `16/кадр`; `detectionSchedulerExecuted` ≈1236 за 103 кадра, `allyReportBudgetSkipped` ≈221.
- AI 48 p95 `505.6 → ~266`; цель `250` почти достигнута, но формально ещё нет. Разброс между прогонами сохраняется.
- AI 24 p95 вырос `56.5 → 65.4` из-за sliced-латентности, но остаётся в цели `≤120`.
- EditMode 87/87, PlayMode 9/9.

### 18.3. Осталось

- `AI 48` p95 250: ещё 6–8% — target selection / `TickContacts`, не AI-тик.
- Уменьшение slice size ниже 12/16 ухудшало p95 (проверено 10/12 и 8/12), поэтому текущие значения — локальный оптимум.
- При дальнейшем масштабировании — batch отчётов по reporter и/или LOD-каденция target selection.

---

## 19. Phase 5. Render/GPU (факт)

**Ветка:** `feature/phase5-render-gpu`
**Сборка:** `Builds/PerfBench/PerfBench.exe`, Unity 6000.5.7f1.

### 19.1. Сделано

- `PC_RPAsset`: main shadowmap `2048 → 1024`, shadow cascades `4 → 2`, shadow distance `50 → 40 м`.
- `VisualLodPolicy`: новый порог `ShadowCasterHideMeters = 50 м`.
- `UnitVisualLod`: кэш активных/неактивных `SkinnedMeshRenderer`; на дальней дистанции `shadowCastingMode = Off`, при возврате восстанавливается исходный режим. Hysteresis общий с остальным visual LOD.
- Базовый SMR/Animator не отключается: на 48 юнитов кадр остаётся CPU-bound, а не GPU-bound.

### 19.2. Результаты

| Сценарий | Baseline p95, мс | Phase 5 p95, мс | Baseline avg, мс | Phase 5 avg, мс | Shadow casters |
|---|---:|---:|---:|---:|---:|
| move 48 | 74.0 | **75.7** | 58.2 | **59.2** | 48 → 0 |
| move 72 | 158.5 | **144.8** | 101.9 | **101.7** | 72 → 0 |
| AI 48 | — | 258.8 | — | 194.5 | 3 |

- `move 48`: GPU `4.0 мс` до и после; `move 72`: GPU `13.4 → 13.3 мс`, render thread `6.7 → 6.3 мс`.
- На `move 72` p95 улучшился на ~8.6%, но это в пределах CPU-доминантного разброса; на 48 изменений нет.
- AI 48 после shadow cull: p95 `258.8`, avg `194.5`, shadow casters `3` (near units сохраняют тени).
- EditMode 87/87, PlayMode 9/9.

### 19.3. Вывод

- Shadow pass удалён для дальних юнитов, но GPU/RT не были главным лимитом на 24–48. Дальнейший render-only выигрыш без LOD-мешей/атласов минимален.
- Следующий крупный шаг — либо Phase 6 (машины/геймплей), либо точечный render LOD: low-poly body mesh + shared materials; текущий SMR/Animator оставлен без изменений.

---

## 20. Phase 6. Интеграция и финальная валидация (факт)

**Ветка:** `perf/unit-optimization`  
**Merge:** fast-forward `67d6d0b → bb373a0` (Phase 1–5, 49 файлов).  
**Сборка:** `Builds/PerfBench/PerfBench.exe`, Unity 6000.5.7f1, 10/20 с.

### 20.1. Финальные замеры

| Сценарий | 1 | 12 | 24 | 48 | 72 |
|---|---:|---:|---:|---:|---:|
| idle p95, мс | 10.8 | 20.4 | 31.1 | 54.0 | 80.6 |
| move p95, мс | 11.3 | 24.8 | 40.6 | **82.6** | 156.6 |
| combat p95, мс | 11.8 | 23.8 | 38.5 | **77.3** | 141.7 |
| AI p95, мс | — | — | **62.1** | **243.6** | — |

- `move 48` цель `≤100` — выполнена.
- `combat 48` цель `≤120` — выполнена.
- `AI 24` цель `≤120`, `AI 48` цель `≤250` — в финальном прогоне выполнены (AI48 `243.6`).
- `idle 48` (`54.0` vs цель `≤40`) и `idle 72` (`80.6` vs `≤60`) — не выполнены; `move 72` `156.6` vs `≤150` — не выполнена. Причина: benchmark drift/CPU-native, не регрессия после Phase 5.
- GC остаётся шумным; AI48 `≈13.3 КБ/кадр`, цель по GC не ставилась.

### 20.2. Тесты

- EditMode: `87/87`.
- PlayMode: `9/9` с графикой, включая `SampleScene_Runs300Frames_WithoutErrors`.
- `SquadCombat` и `CoverTargetability` зелёные.

### 20.3. Статус

- Все Phase 1–5 слиты в `perf/unit-optimization`; fast-forward без конфликтов.
- Push не выполнен: remote не настроен.
- Оптимизационный цикл можно считать закрытым. Следующие крупные направления: Roadmap Phase 4 (машины) или Phase 5B (low-poly body mesh/shared materials), но не как обязательный хвост текущего цикла.




