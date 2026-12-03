# Текущая последовательность работ — 2026-12-02

> Статус: рабочий план на сейчас. Заменяет приоритеты `Archive/Roadmap_2026-11-27.md`; старый roadmap остаётся справочником по архитектурному долгу.
> База: HEAD `b5e8fca2`, 93 EditMode + 11 PlayMode = 104 постоянных теста зелёные, аудит `../Archive/UnitMechanics_Audit_Results_2026-11-29.md` закрыт (Э0–Э7 и Э11–Э13 — PASS; Э8 — P0 gap; Э9–Э10 — audit only).
> Правило: один этап = одна ветка/коммит; сначала baseline/замер, потом правка; после этапа — тесты; поведение не ухудшаем; спорные изменения — за флагом. Unity закрыт во время batch-прогонов.

## 0. Зачем такой порядок

1. **Зрение и слух** — вход для наведения, целеуказания, укрытий и AI. Если менять их после движения/AI, придётся перепроверять всё заново.
2. **Движение и группировка** — слой управления. От него зависят бой, укрытия, посадка в технику и перестроения.
3. **Урон взрывов** — относительно изолированный блок, но он опирается на здоровье/броню/травмы, которые уже проверены.
4. **Автономный AI** — потребитель восприятия, движения, укрытий, стрельбы и взрывов. Его логично делать последним, когда входные слои стабильны.

После Этапа 0 план пересматривается: если проверка зрения/слуха выявит необходимость правок, они входят в Этап 0 отдельными коммитами, а состав Этапов 1–3 фиксируется уже по фактическим результатам.

---

## Этап 0. Зрение и слух — повторная проверка и решение

**Цель:** зафиксировать фактическое поведение, найти дефекты и решить, что менять до переработки движения.

### 0.1. Область проверки

- `Assets/_Scripts/Unit/Vision/UnitVision.cs`
- `Assets/_Scripts/Unit/Vision/UnitVisionProfile.cs`
- `Assets/_Scripts/Unit/Vision/VisibilityChecker.cs`
- `Assets/_Scripts/Unit/Vision/VisionScanScheduler.cs`
- `Assets/_Scripts/Unit/Vision/VisionRayBudget.cs`
- `Assets/_Scripts/Unit/Vision/VisionLosCache.cs`
- `Assets/_Scripts/Unit/Vision/ScopeScanController.cs`
- `Assets/_Scripts/Unit/Vision/DetectionProcessor.cs`
- `Assets/_Scripts/Unit/Vision/PerceptionWorkStagger.cs`
- `Assets/_Scripts/Unit/Vision/TargetSelector.cs`
- `Assets/_Scripts/Unit/Vision/EngagementDecisionController.cs`
- `Assets/_Scripts/Unit/AI/Perception/AIPerceptionSensor.cs`
- `Assets/_Scripts/Unit/Vision/WorldSoundHub.cs`
- `Assets/_Scripts/Unit/Vision/SoundEvidenceMath.cs`
- `Assets/_Scripts/Unit/Vision/SoundKnowledgeMath.cs`
- `Assets/_Scripts/Unit/Vision/AllyReportDelivery.cs`
- `Assets/_Scripts/Unit/UnitFootsteps.cs`
- `Assets/_Scripts/Shooting/UnitWeaponFireAudio.cs`
- `Assets/Prefabs/Characters/Unit.prefab`, `Assets/Scenes/SampleScene.unity`, `Assets/Scenes/Tests/TestArena.unity`

### 0.2. Матрица сценариев

| # | Сценарий | Что проверить |
|---|---|---|
| V1 | Открытое поле, 150 м | контакт, дистанция, FOV-край, цель за спиной |
| V1a | Эффективный конус 120° | углы 0/30/45/50/55/60/65/70/75/85°; 10/50/100/150 м; standing/crouch/run; ready/not-ready и selected/not — поведение должно быть одинаковым; нет «зомби-целей» 60–75° |
| V1b | Край и 150 м | где реально начинается/заканчивается обнаружение; время до `Detected`; нет захвата за 60° half |
| V2 | Оптика 150–300 м, 8° | только `Aiming`, включение/выключение, scan tier |
| V2a | LOD и дальняя оптика | юнит на 30/80/150 м от камеры, враг на 150/250/300 м; выбранный/невыбранный; tier, detail-slot, frequency band, observation/detection |
| V3 | Полная стена | контакта нет, нет ложных отрицаний кэша |
| V4 | Окно | грудь закрыта, голова видна, `VisiblePart=Head` |
| V5 | Угол/частичное укрытие | виден фланг, `CoverState=Partial` |
| V6 | Crouch/prone, eye height | высота глаз, FOV, дистанция |
| V7 | Acquire/loss/reacquire | 0.35 / 2.5 / 5 с, пороги 0.25/0.20 |
| V8 | Память и recently lost | 30 / 5 с, затухание, повторный контакт |
| V9 | Звук: выстрел/взрыв/шаг/импакт | 300/500/25/40 м, confidence, границы |
| V10 | Подавленный выстрел | уменьшается ли слышимость (сейчас гипотеза: нет) |
| V11 | Звук через стену | есть ли окклюзия (сейчас гипотеза: нет) |
| V12 | Свои/союзники, ally reports | same-team ignore, shared confidence |
| V13 | 12/24/48 юнитов | сканы, лучи, denied, аллокации, кадр |

### 0.3. Известные гипотезы для проверки

1. Звук не имеет окклюзии стен: слышно через стену на полный радиус.
2. Подавленный выстрел всё равно публикует `Gunshot` на 300 м; `SuppressedFireVolume` влияет только на аудио.
3. ~~`MinHalfFovDegreesWhenWeaponNotReady=70` может давать FOV шире заявленных 120°.~~ **Закрыто 2026-12-02:** FOV зафиксирован на 120°, ready/not-ready и selected/not-selected больше не влияют.
4. `AIPerceptionSensor.Rebuild` вызывается каждый `LateUpdate`.
5. AI и `TargetSelector` могут выбирать разные цели (target authority mismatch).
6. На 48 юнитах возможен дефицит лучей/слотов сканирования.
7. `UnitNavMeshStanceSync` отсутствует на префабе/сценах — проверить, нужен ли он для stance sync.

### 0.4. Решение по звуку

После матрицы выбрать один вариант:

- **A. Оставить как есть** — дешево и предсказуемо; исправить только suppressed range и спам событий.
- **B. Добавить одну окклюзию на событие** — луч от источника к слушателю; стена снижает confidence, но не создаёт ложный контакт.
- **C. Полный акустический тракт** — не для прототипа.

Рекомендация: **B**, если стены/здания — основа карты; иначе **A**.

### 0.5. Артефакты и критерий выхода

- Матрица «сценарий → ожидание → факт → статус».
- Метрики: сканы/кадр, лучи/кадр, denied, LOS-cache hit, контакты, target switches, acquire/loss, sound deliveries, аллокации, frame ms.
- Список дефектов P0/P1/P2 и решение «оставить/изменить».
- Ключевые сценарии покрыты постоянными EditMode/PlayMode-тестами; временные пробники удаляются после прогона.
- P0 нет; контракт зрения/слуха описан; план Этапов 1–3 пересмотрен.

### 0.6. Принято сейчас (2026-12-02)

- **Глазной FOV — всегда 120° (half 60).** `m_FieldOfViewDegrees` — единственный источник; ready/not-ready, выбранная цель и `+15°` больше не влияют.
- **Оптика остаётся отдельной:** 8° / 150–300 м, только `Aiming`; это не часть глазного конуса.
- **Единый контракт:** `UnitVisionProfile.BaseFovDegrees = 120`, `BaseHalfFovDegrees = 60`; `DetectionProcessor` для глаза считает `Q` от `ResolveHalfFovDegreesForScan()`.
- **Фликер лечим поворотом, не конусом:** если цель видима и выбрана, корпус доворачивается к ней даже с опущенным оружием; добавлена мёртвая зона **2.5°** (`m_EngageFacingDeadZoneDegrees`).
- **Приоритет доворота:** `ShouldRotateRootTowardVisionTarget` и `RtsUnitMember.ShouldYieldRouteFacingToCombatTarget` считают видимую выбранную цель приоритетнее маршрутного facing.
- **Компиляция:** полный Roslyn-прогон 1204 скриптов против Unity 6000.5.7 — без ошибок. Unity batchmode/PlayMode прогнаны после закрытия Editor: 93/93 EditMode, 11/11 PlayMode.

### 0.7. Результаты быстрых проверок (2026-12-02)

Постоянная регрессия после правок: **93/93 EditMode**, **11/11 PlayMode**. Временный probe `Stage0VisionProbeTests` после снятия цифр удалён.

**Эффективный конус глаза (synthetic observation, halfFov=60, standing, 6 с симуляции):**

| Дистанция | 0° | 30° | 45° | 50°+ |
|---:|---|---|---|---|
| 10 м | Detected, 0.1 с | Detected, 0.5 с | Detected, 1.4 с | нет |
| 50 м | Detected, 0.1 с | Detected, 0.5 с | Detected, 1.5 с | нет |
| 100 м | Detected, 0.3 с | Detected, 0.9 с | нет | нет |
| 150 м | Detected, 1.3 с | нет | нет | нет |

Вывод: **сканирующий конус 120°, но эффективный конус обнаружения уже** — на близкой дистанции примерно до 45–50°, на 100 м — до ~30–45°, на 150 м — только центр. Это следствие `FovFactor` (центр 1.0, край 0.15) и порогов 0.25/0.20, а не нового бага. Если нужен именно «обнаруживает в пределах 120°», придётся отдельно решать: поднимать `FovEdgeFactor`, снижать порог или принимать, что 120° — это скан, а не гарантия обнаружения.

**LOD и дальний сенсор (UnitVision, 300 м, цель 120 м, unselected/selected):**

| Юнит от камеры | Unselected | Selected |
|---:|---|---|
| 20 м | Detected; importance Normal, band Normal | Detected; importance High, band Combat |
| 50 м | **нет**; importance Low, band Far, range/fov 0 | Detected; importance High, band Combat |
| 100 м | **нет**; importance Far, band Far, range/fov 0 | Detected; importance High, band Combat |

Вывод: **LOD-гейт реально отключает detail-детекцию у невыбранных юнитов в 50–100 м от камеры**. Выбранный юнит получает `High → Combat` и видит цель на 120 м. Это подтверждает риск «дальняя оптика работает только у выбранных/близких к камере». Тест шёл через 300-м сенсор как прокси дальней оптики; активация самой оптики 8°/Aiming проверена в E4.

Артефакты: Logs/Audit/fov_editmode_final.xml (93/93), Logs/Audit/fov_playmode_final.xml (11/11), Logs/Audit/fov_stage0_probe2.log (cone matrix), Logs/Audit/fov_lod_probe7.log (LOD selected/unselected).

---

## Этап 1. Перемещение и группировка

**Цель:** один предсказуемый владелец движения и стабильные групповые построения без потери текущих 14/14 movement-проверок.

### 1.1. Baseline

TestArena, 1/4/8/12 юнитов; формации Line, TacticalColumn, SingleFile, Wedge, Diamond, DoubleFile, WideReconWedge; move/run/sprint; crouch; очередь и wait; facing; hard stop; склоны/препятствия; узкий проход; перестроение после боя; смешанные стойки.

Метрики: время прибытия, ошибка прибытия, минимальная дистанция между юнитами, ошибка слота, длина пути к прямой, стабильность назначения слотов, дрожание на остановке, GC.

### 1.2. Работы

- Один владелец: `UnitNavLocomotionDriver` исполняет, `RtsUnitMember` хранит маршрут/очередь, `RtsUnitSelectionManager` только выдаёт команды. Убрать прямые записи маршрута/позы из других слоёв.
- Стабильные слоты формации: юнит не перескакивает между слотами при повторных приказах; лидер/якорь; слот на NavMesh; при невалидном слоте — ближайший валидный, без наложений.
- Групповой move lifecycle: issue → preview → commit → move → arrive → hold/reform; синхронизация скорости; stagger старта; hard stop; сохранение очереди команд.
- Узкие проходы/препятствия: сжатие в колонну или fallback; объезд; anti-stuck; недостижимый слот — ждать в ближайшей достижимой точке и перестраиваться.
- Решить судьбу `TacticalGroup*`: для прототипа RTS-формация авторитетна; AI tactical group — read-only intent или архив. Не держать две системы построений.
- Prone: либо включить `LocomotionProneFeature.Enabled` и проверить скорость/анимацию/зрение, либо официально оставить выключенным.
- Боевой facing уже поправлен как предусловие: видимая выбранная цель приоритетнее маршрута, доворот работает без ready, мёртвая зона 2.5°. В Этапе 1 проверить это вместе с групповым движением и узкими проходами.

### 1.3. Тесты

- EditMode: `FormationLayoutUtilityTests` — детерминизм слотов, стабильные bindings, spacing, double/wide.
- PlayMode: `SquadGroupMoveTests` — 4/8 юнитов, узкий проход, reform, hard stop, facing, wait, mixed speed.
- Регрессия: текущие `SquadMoveTests` и 14/14 movement-проверок.

### 1.4. Критерии

- Текущие 14/14 movement-проверок проходят.
- Новые сценарии проходят; прибытие ≤1.5 м; нет наложений <1.2 м; нет застрявших >5 с.
- Нет managed-аллокаций в steady move; один владелец движения; слоты стабильны между приказами.

---

## Этап 2. Урон взрывов

**Цель:** гранаты и РПГ наносят урон, а не только VFX/audio.

### 2.1. Область

- `Assets/_Scripts/Unit/GrenadeProjectile.cs`
- `Assets/_Scripts/Unit/GrenadeThrowData.cs`
- `Assets/_Scripts/Unit/RocketLaunchers/RocketProjectile.cs`
- `Assets/_Scripts/Unit/RocketLaunchers/RocketLauncherData.cs`
- `Assets/_Scripts/Vehicle/Turret/VehicleTurretGrenadeProjectile.cs`
- `Assets/_Scripts/Health/UnitHealth.cs`, `UnitArmor.cs`, `InjuryResolver.cs`, `InjuryRollTable.cs`
- `Assets/_Scripts/Shooting/DamageableTarget.cs`, `UnitBodyHitZone.cs`
- данные `Assets/GameData/**` для гранат/РПГ

### 2.2. Работы

- Новый `ExplosionDamageProfile`: base damage, radius, falloff, minimum damage, penetration, self-damage, friendly-fire policy, LOS/cover attenuation.
- `GrenadeProjectile.Detonate` и `RocketProjectile.Detonate`: `OverlapSphereNonAlloc`, без аллокаций, применение урона по health/body zones.
- Броня/травмы: `UnitArmor.TryMitigateFragmentExplosive`, ветки `Fragment`/`Explosive` в `InjuryRollTable`, корректный `InjuryResolver`.
- Self-damage и friendly fire по ROE; дым без урона; flash — опционально.
- Техника: если есть HP/броня — урон и ранение экипажа; если нет — зафиксировать отдельный P1 и не смешивать с этим этапом.
- Проверить 3 зоны тела без коллайдеров, если они влияют на урон/взрывы.

### 2.3. Тесты

- EditMode: falloff, броня, self-damage, friendly fire, `Fragment`/`Explosive` ветки.
- PlayMode: граната 5/15/30 м, за стеной; РПГ direct/near; дым без урона; техника (если HP есть).

### 2.4. Критерии

- 5 м — тяжёлые травмы/смерть; 15 м — серьёзные; 30 м — лёгкие/нет.
- Стена блокирует урон; self-damage работает; friendly fire соответствует ROE.
- 104+ тестов зелёные; нет аллокаций в тике взрыва.

---

## Этап 3. Автономный AI

**Цель:** юниты и отряды вступают в бой без внешнего `SetAttack`.

### 3.1. Область

- `Assets/_Scripts/Unit/AI/Tactical/UnitAIController.cs`
- `Assets/_Scripts/Unit/AI/Tactical/UnitAISearchDecision.cs`
- `Assets/_Scripts/Unit/AI/Tactical/UnitAIActionResolver.cs`, state handlers, transition table
- `Assets/_Scripts/Unit/AI/Tactical/Command/GameCommandService.cs`
- `Assets/_Scripts/Unit/AI/Force/TacticalSideCommands.cs`
- `Assets/_Scripts/Unit/AI/Perception/AIPerceptionSensor.cs`
- `Assets/_Scripts/Unit/Vision/TargetSelector.cs`, `EngagementDecisionController.cs`
- `Assets/_Scripts/Shooting/UnitWeaponFireController.cs`, `UnitWeaponFireDisciplineController.cs`, `WeaponFireDisciplinePlanner.cs`
- `Assets/_Scripts/Unit/AI/Tactical/Cover/**`, `ZonePosition/**`, `Movement/**`

### 3.2. Работы

- `Idle/Defense → Attack` при видимом/обнаруженном враге; `Attack → Search` при потере LOS; `Search → Attack` при reacquire; hysteresis.
- Один target authority: AI `EngageTarget` из `TargetSelector`/`EngagementDecision`; fire/aim читают один target; mismatch = 0.
- Один fire FSM: убрать дубли `UpdateBurstFire`/override, оставить `WeaponFireDisciplinePlanner` + controller.
- Простой командир стороны (`TacticalSideCommands` или новый `MissionSideCommander`): Attack/Defense/Search на контакт, без микроменеджмента каждого юнита.
- Укрытия: одна ветка, occupancy 4 Гц, reservation; без смешанных legacy/zone запросов.
- Отладка только под флагом; никакого файлового I/O в бою.

### 3.3. Тесты

- PlayMode: 1v1 auto, 4v4 auto, loss LOS → Search, reload под огнём, retreat, friendly fire, target switch.
- EditMode: transition table, target authority, fire discipline.

### 3.4. Критерии

- 1v1 и 4v4 начинают бой без ручных команд за ≤2 с.
- Огонь только при цели/LOS; friendly fire = 0; mismatch = 0.
- Один fire FSM; 10v10+20 neutral без ошибок; 104+ тестов зелёные.

---

## Этап 4. Интеграционная регрессия

- Полный прогон 104+ тестов, SampleScene smoke, CombatArena 10v10+20 neutral, 48 юнитов.
- `CombatArena` — в Build Settings.
- Сверить статусы Э8/Э9/Э10 с `../Archive/UnitMechanics_Audit_Results_2026-11-29.md`.
- Зафиксировать замеры и решения в журнале.

**Критерий:** все тесты зелёные, P0 нет, сборка запускается, известные gaps перечислены.

---

## Контрольные точки

1. После Этапа 0 — отчёт по зрению/слуху и пересмотр плана.
2. После Этапа 1 — movement baseline и group-тесты.
3. После Этапа 2 — explosion-тесты.
4. После Этапа 3 — автономный бой.
5. После Этапа 4 — полная регрессия.

## Вне текущей последовательности

- HP/броня/уничтожение техники и AI-водитель — отдельный план после Этапа 4.
- Полный UI-инвентарь/обмен/24-unit mission prep — отдельный P1.
- Глубокий рефакторинг поз/IK и единый `UnitTorsoWriter` — после замыкания боевого цикла.
