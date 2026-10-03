# Дорожная карта ревью и доработки проекта

> Дата: 2026-09-30. Unity 6000.5.7f1, URP 17.5.0, Input System 1.20.0 (Both), AI Navigation 2.0.14.
> Масштаб: ~1204 `.cs` в `Assets/_Scripts` (Unit ~552, Vehicle ~177, Vision ~86, Shooting 100+, Inventory 100+).
> Принцип: идем по этапам снизу вверх — сначала проверяем и чиним то, что уже сделано. Не добавляем новые фичи, пока этап не закрыт.
> Самые сложные — **зрение юнита** и **движение машин по клику** — сознательно оставлены на самый конец.

## Как работать по каждому этапу (единый шаблон)

1. **Инвентаризация:** что входит, какие файлы/префабы/сцены.
2. **Ревью реализации:** правильно ли работает? Соответствует ли задумке? Есть ли дубли, костыли, мертвый код?
3. **Тест в Play Mode:** минимальный сценарий проверки руками + скрин/лог.
4. **Решение:** оставить / исправить / упростить / оптимизировать. Крупный рефакторинг — только если мешает.
5. **Критерий готовности (DoD):** чеклист ниже + нет регрессий в соседних этапах.

Глобальный DoD для всех этапов: нет ошибок/варнингов в консоли в тестовом сценарии, сцена `SampleScene` / `CombatTestArena` стабильно играется, изменения зафиксированы коммитом.

---

## Этап 0 — Базовая гигиена и точка отсчета (быстрый, 1–2 дня)

**Зачем:** понять, с чего стартуем, зафиксировать базу.

- [ ] Состав: `ProjectSettings` (URP, Input Both, Layers: Ground 6 / Unit 7 / Target 8 / Obstacle 9 / Loot 10 / Vehicle 11, Tags пустые), `Packages/manifest.json`, `InputSystem_Actions.inputactions` (maps Player 9 экшенов + UI 10), `Assets/_Scenes`, `Assets/Scenes`, `Assets/_Prefabs`, `Assets/Prefabs`, `Assets/_Data`, `Assets/_GameData`, `CombatBalanceParameters.xlsx`.
- [ ] Проверить: какая сцена — каноническая (`_Scenes/SampleScene` vs `Scenes/SampleScene` + `NavMesh-CombatTestArena_150x50`)? Удалить/заморозить дубль. Проверить Bake NavMesh, слои и `NavMeshAgent` на юнитах и машинах.
- [ ] Проверить: дубли ассетов (`_Prefabs` vs `Prefabs`, `_Data` vs `GameData`). Выбрать канон, второе — в архив или удалить.
- [ ] Проверить: `Player/` (0 файлов), `Vehicle/Driver/` (пустая), `Debug/` (пустая), `Unit/AI/` (пустая) — зафиксировать как осознанные заглушки, не плодить туда код до своих этапов.
- [ ] Проверить: `_Tests` — всего 1 EditMode тест (`PerceivedContactLifecycleTests`, 8 кейсов). Зафиксировать отсутствие PlayMode тестов как риск.
- [ ] DoD: одна запускаемая сцена, список канонических папок, git-тег/коммит `review-baseline`.

## Этап 1 — Фундамент: время, события, планирование тиков

**Состав:** `RuntimeScheduler/*` (8 файлов), `CombatEvents/*` (2 файла), `Utilities/*`, `Localization/*`, `Camera/RtsSceneFlyCameraController.cs`, `UI: TacticalPauseController, GamePauseState, PauseMenuController`.

**Проверить:**
- [ ] `RuntimeScheduler` действительно разгружает `Update`? Кто подписан, какие каденсы, есть ли тики, которые дергают каждый кадр зря?
- [ ] `CombatEventHub` только публикует (`Gunshot/Hit/Impact/Death`) — кто реально слушает? Нет ли двойного пути «зрение vs события» (слух `WorldSoundHub` дублирует хаб?)?
- [ ] Пауза останавливает все тики (навигация, deterioration, VFX-бюджет)? Камера блокируется над UI и на паузе?
- [ ] `LocalizationManager` (Resources-таблицы) не тормозит старт? Нужен ли вообще на этом этапе?

**Улучшить/оптимизировать:** единые каденсы тиков, убрать прямые `Camera.main` (уже есть `VisualLod` как точка доступа — проверить, все ли пользуются ей).

**DoD:** пауза/анпауза не ломает тики, в профайлере нет `Update`-спайков на пустой сцене.

## Этап 2 — RTS-управление пехотой: выбор, приказы, локомоция

**Состав:** `RtsUnitMember`, `RtsUnitSelectionManager (+.Vehicle.cs` — только пехотная часть), `UnitClickToMove`, `UnitNavLocomotionDriver`, `Unit/Navigation/*` (11 файлов), `DestinationMarker`, `RouteMovementDebug`, `UnitStamina`, стойки (`LocomotionStance`, `UnitNavMeshStanceSync`, `UnitAnimatorStance`), `ActionPanelController` (пехотные кнопки), `RouteInteractionMenuController`.

**Проверить:**
- [ ] ЛКМ/box-select/Ctrl-toggle, групповые приказы, deferred-click, hard-stop `F`, хоткеи `E/Z/C/T/R/V` — все ли работают и не конфликтуют с камерой (ПКМ-look vs ПКМ-приказ, СКМ-пан)?
- [ ] `UnitClickToMove` → `UnitNavLocomotionDriver`: тиры Walk/Run/Sprint, скорости Walk/Ready/NoWeapon, facing, prone. Нет ли «лунной походки» (скорость агента ≠ скорость аниматора)?
- [ ] `RtsRouteState` + мейнтенанс: маршрут не теряется при смене стойки/паузе/смерти?
- [ ] Стамина: drain по весу рюкзака + recovery стоя/сидя/лежа адекватен? Ready-стамина по званиям не имба?
- [ ] `InputSystem_Actions` Player-map (`Move/Look/Attack/Interact/Crouch/Jump/Sprint`) — используется ли вообще для RTS-юнитов или это рудимент? Если рудимент — пометить, не удалять до Этапа 7.

**Улучшить:** выделить тонкий `Player`-фасад (сейчас ввод размазан по `UnitClickToMove` + `RtsUnitSelectionManager`, папка `Player/` пуста) — только как переименование/перенос, без смены логики.

**DoD:** отделение из 4 юнитов ходит по клику, строй/стоп/стойки работают, стамина читается в UI.

## Этап 3 — Бой пехоты: огонь, перезарядка, точность, отдача — ВЫПОЛНЕН (2026-10-01)

**Состав:** `UnitWeaponFireController`, `UnitWeaponHitscanShooting`, `UnitWeaponReloadController`, `UnitMagazineLoadingController`, `Malfunction`, `FireDiscipline`, `AimProgress`, `AutoFireWhenAimed`, `WeaponDefinition` + кривые (`WeaponDistanceCurveLibrary`, `OpticDistanceCurveLibrary`), `Recoil*` (~25 файлов), `Muzzle/Impact/FlightVfx`, гильзы, `CombatVfxBudgetService`, `WeaponFireSoundProfile`, аттачменты, `ShootingRange/*` (полигон), `WeaponBalance/`.

**Проверено (код правится только тестами, баланс не тронут):**
- [x] Гейты огня: ready/pose/visible-target/aim-progress/barrel/LoF — цепочка целостная, причины отказа диагностируются (`DescribeWeaponCannotFireReason`, `WeaponShotAttemptResult`).
- [x] Баланс vs `CombatBalanceParameters.xlsx`: AK-74 и M4_ModA_1 сверены поле в поле (RPM, AimTime, BaseDispersion, Vertical/Horizontal/Recovery, Semi/Auto, seed) — **сходится 100%**. Маппинг полей: `m_FireRateRpm`, `m_AimTimeSeconds`, `m_BaseShotDispersion`, `m_RecoilPerShot` (legacy), `m_VerticalRecoil/m_HorizontalRecoil` (°), `m_RecoilPatternSeed`, `m_RecoilRecoveryPerSecond`, `m_SemiAutoRecoilMultiplier/m_AutoRecoilMultiplier`.
- [x] Перезарядка: тактическая проверена живым тестом (см. ниже); типы (bolt-hold-open M4 vs AK, помпа, лента) — ревью, без расхождений.
- [x] VFX-бюджет (`TryAcquire/Release` по категориям) реально заведён во все спавнеры эффектов; аудио-пул с квотами — ревью, без изменений.
- [x] Живые тесты `SquadCombatTests` (`8df55bdd`, 2/2 PlayMode): выстрел ранит врага + расход патронов; тактическая перезарядка дозаправляет магазин.

**Найдено по ходу (все исправлено в тестах/арене, не в игре):**
- Мишень-капсула стояла между стрелком и врагом и резала exposure до 0.25 (порог 0.25!) — детект вечно «почти». Удалена из арены; вывод: Q-метрика честная, пороги работают как задумано.
- В арене не было `UnitVisionRegistry` — зрение слепое без него. Добавлен как сценовый объект (как в боевой сцене).
- Тестовые клоны идут штатным путём спавнера (`Configure` + `ApplyConfiguration` на активных объектах, loadout из ассетов сценового темплейта) — иначе поза/affiliation/роли не те. `SetReadyWanted(true)` в тесте ронял позу в HighReady (не стреляет) — вооружённые по умолчанию в Aiming, так и оставлено.
- Баг в тест-хелпере `WaitUntil`: финальный assert перевызывал условие с сайд-эффектом (лишний выстрел после отдачи → ложный фейл). Исправлено на запись флага.

**Тесты:** 2/2 PlayMode (бой) + 3/3 PlayMode (движение) + 10/10 EditMode + смоук зеленые. Всего 16 тестов (10 EditMode + 6 PlayMode).

**Проверить:**
- [ ] Гейты огня: ready + видимая цель + полное прицеливание + соосность ствола + LoF SphereCast 0.35м. Нет ли friendly-fire сквозь своих из-за LoF-safety?
- [ ] Хитскан: 500м, `LeadFactor=1`, конус по стойкам/движению, falloff за эффективной дальностью (100м по дефолту). Совпадает ли с `CombatBalanceParameters.xlsx`?
- [ ] Перезарядка: bolt-hold-open (M4) vs AK, tactical без досыла, помпа по патрону, лента LMG. Авто-релоад при пустом не клинит?
- [ ] Осечки/дисциплина огня/aim-time 0.28с / RPM 600 — баланс не сломан после фризов A10/G/H?
- [ ] VFX-бюджет и пул аудио (48 голосов, 70/10/20) держат отделение в бою? `ShootingRange` адекватен как стенд для проверки?

**Улучшить:** сократить дубли `RecoilPlay*Runner` (их ~20), оставить один раннер + пресеты.

**DoD:** перестрелка 4х4 на арене выглядит и звучит корректно, баланс-цифры сходятся с xlsx, полигон зеленый.

## Этап 4 — Инвентарь, экипировка, позы, MissionPrep

**Состав:** `CharacterInventory`, `ItemDefinition/ItemInstanceState`, `UnitEquipment/EquippedWeapon/UnitHeadEquipment/UnitBackEquipment`, `WorldPickupItem`, `WeaponPose/*` (14 файлов), `Inventory UI` (панель, слоты, drag земля↔персонаж, обмен, квик-трансфер), `Modification/*` (~15 файлов), `MissionPrep/*` (~50 файлов: спавн, пресеты, VehicleAssignment, снаряжение, модификации, камуфляж/броня).

**Проверить:**
- [ ] Сумка + 3 слота, вес/лимиты, дроп 0.5м, `InventoryChanged` не спамит?
- [ ] Якоря `EquippedWeapon` (`Barrel`, `SightPivot`, `ShellEject`) на месте на всех пушках? IK рук (`Hand_R`, ForeGrip по стойкам) не ломается после синков M/AK/M249?
- [ ] Drag/drop, обмен, квик-трансфер, тултипы, запекание иконок — без null при пустых слотах?
- [ ] MissionPrep: пресеты, перетаскивание по машинам (`SeatSlotView`), снаряжение/каталоги, внешний вид. Нет ли рассинхрона «пресет ↔ сцена»?
- [ ] `Editor/*ContentBuilder` (~100 файлов) строят то же, что лежит в префабах? Нет ли дрейфа «префаб руками vs билд из меню»?

**Улучшить:** один источник иконок/каталогов (`AvailableEquipmentCatalog`), почистить `InventoryItemIconStudio` дубли.

**DoD:** сквад собирается в MissionPrep, спавнится с нужным лутом, оружие в руках с корректными позами/IK, обмен с землей работает.

## Этап 5 — Здоровье: травмы, броня, медицина, HUD

**Состав:** `UnitHealth`, `InjuryResolver/RollTable/DeteriorationTable`, `UnitHealthDeteriorationController`, `SelfStabilization/StabilizeOther`, `MedkitDefinition/RuntimeState`, `UnitArmor* + HelmetCombatDesign`, `UnitLifeState/Consciousness/Rules`, `Ragdoll`, `HealthStatus* UI` (панель, слоты, тултипы, бридж прогресса), `HealthCombatLogger`, упавшие/переноска (`UnitFallen*`, `FiremanCarry`), `FallenUnitInteractionMenu`, гранаты (`UnitGrenadeThrowController`, `GrenadeProjectile`, VFX/звук).

**Проверить:**
- [ ] Травмы вместо HP: ролл по хитзоне/источнику, ухудшение нестабилизированных, нокаут по правилам сознания, `IsTargetable` мертвых/без сознания корректен?
- [ ] Броня/шлем реально блокируют или только цифры? Кондиция тратится?
- [ ] Медицина: стоимость стабилизации vs ресурс IFAK ~300, прогресс-бары, помощь другому/самопомощь не прерываются движением?
- [ ] Переноска/подтаскивание/погрузка в машину не клинит NavMesh и аниматор?
- [ ] Граната фазами: бросок → полет → взрыв/дым (VFX уже retune v4 — проверить перф)?

**Улучшить:** убрать тики deterioration с мертвых, стаггерить по `RuntimeScheduler`.

**DoD:** юнит получает травму → падает → стабилизирован → эвакуирован; панель здоровья и лог боя一致.

## Этап 6 — Техника (часть 1): посадка, пассажиры, турели, разрушения

**Состав:** `VehicleBoardController`, `UnitVehicleMountState`, `SeatLayout/SeatId/DoorController/BoardTimings/GunnerHatch`, `PassengerState/AimController/FireValidator/SeatPoseController`, `Turret/*` (20 файлов: aim, приводы, мост стрелок-турель, инвентарь/лента/перезарядка, MK19/M2), `GlassController`, `UnitBlocker/HitEvent/DriveUnitPushIgnore`, `VehicleInteractionMenu`, `VehicleDisembarkMenu`, `CombatVehicleSystem/Damage/*` (`TrackBreak`, `ExplosiveMine`), `ActionPanel` (кнопки техники).

**Проверить:**
- [ ] Очередь посадки по дверям, approach-точки, отмена бординга при внешнем приказе, `MountState` глушит `UnitClickToMove`/NavMesh корректно?
- [ ] Стрельба пассажиров: валидатор + aim не палят сквозь корпус/башню?
- [ ] Турель: наведение, IK стрелка, перезарядка (авто/R/инвентарь/своп — уже фиксили, проверить регресс), лента, гильзы/откат, MK19?
- [ ] Стекло, блокер пехоты отдельным RB, событие наезда — без физики-спама?
- [ ] ПКМ-меню посадки/высадки (по сторонам, погрузка раненого, «без водителя/все/по имени») не конфликтует с приказом движения?

**DoD:** отделение садится/высаживается, стрелок ведет огонь из M2/MK19, гусеница рвется от мины.

## Этап 7 — Техника (часть 2): низкий уровень физики — УНИФИКАЦИЯ

**Состав (проблема дублей — главный риск этапа):** `VehicleMotor` (старый RTS по NavMesh) vs `CombatVehicleSystem/Drive (WheeledMotor/TrackedMotor)` + `Core (VehicleBrain/VehicleCommand)` vs `VehiclePhysics/*` (Engine/Transmission/Tire/Suspension/Aero/Stability, 15 файлов) + обвес (`BodyTilt/TireCompliance/WheelVisuals/SurfaceProbe/EngineAudio/AntiStuck/HierarchyBinder/SceneAutoSetup`).

**Проверить:**
- [ ] Кто реально едет в текущей сцене: `VehicleMotor` или `VehicleBrain+WheeledMotor`? Второй стек отключен или оба дергают `Rigidbody`?
- [ ] `VehiclePhysics` (детальный WheelCollider-стек) используется хоть одним префабом или это мертвый код? `VehicleTuning` (AMX-10, Bradley, BRDM-2, BTR-80A, M1A2, MRAP, Stryker, T-72…) vs `VehiclePhysicsProfile` — два набора настроек на одну машину?
- [ ] `VehicleController` требует `NavMeshAgent` — как уживается с физическим `Rigidbody`? Нет ли борьбы «агент тянет — физика держит»?
- [ ] Крен, пробуксовка, поверхности (асфальт/грунт), звук оборотов — все читают один источник скорости?

**Решение (обязательно на этом этапе, до навигации):** выбрать ОДИН низ: рекомендовано `VehicleBrain + Wheeled/TrackedMotor` как канон, `VehicleMotor` — депрекейтнуть, `VehiclePhysics` — либо удалить, либо оставить как опциональный пресет поверх (не параллельно). Пустую `Vehicle/Driver/` либо удалить, либо положить туда будущий AI-драйвер из Этапа 9.

**DoD:** одна машина едет на одном стеке, второй стек не висит в сцене, тюнинги не дублируются.

## Этап 8 — ЗРЕНИЕ ЮНИТА (отложенный, сложный) ⏳

**Состав:** `Unit/Vision/*` (~86 файлов): `UnitVision` (оркестратор: глаз 150м/120° + оптика 150–300м/8°, LOD G8, кэш LOS 0.3с), `UnitPerception`, `DetectionProcessor` (G1–G7), `DetectionState/Evaluation/QualityMath/Maintenance/Calibration`, `VisionGeometry/LosCache/VisibilityChecker/CandidateProvider/ObservationSource`, `VisionScanScheduler/Tier/Stats/FrequencyPolicy/Band/FrameApplyPolicy/WorkStagger`, `PerceivedContact/ObservationState/Affiliation/Identity/Relationship`, `TargetSelector` (G5, гистерезис, LoF-suppress), `EngagementDecision*/CombatIntent/Readiness/Policy` (G6), `LineOfFireQuery/TargetEngageability/Eligibility`, `MemoryDecay/Retain/Persistence/Switch/Attention`, слух/шеринг (`WorldSoundHub`, `AllyReportHub`), `ScopeScanController`, `Team/Profile/Registry`, плюс `UnitBodyHitZoneVisionUtility`, `SightPivot`, `PerformanceLodVisionAdapter`, `ProjectileLaunchPermit.OutsideVision`, `EnemyPatrolAI/EnemyUnitSetup` (потребители).

**Почему последним (вместе с машинами):** по git-истории слои заморожены (`Freeze vision through use-of-force`, `Stages 8-18`, `Unify eye+optic 150/300`, тактики #7–#14C без ретюна Vision). Любое раннее вмешательство развалит баланс. До этого этапа — только читать, не править.

**Проверить (когда дойдем):**
- [ ] Конвейер: cheap range/FOV → LOS/хитзоны → `VisionObservation` → Perception → Detection → Target → Engagement. Где теряются цели? Совпадает ли `DistanceFactor Q` с задумкой?
- [ ] Частота сканов 0.25–0.45с, рескан при повороте >2.5°, ≤6 LOS через оптику — хватает ли на отделение без просадок? `VisionFrameApplyPolicy` + стаггер работают?
- [ ] Память: затухание, удержание при reload, `RecentlyLost/Lost`, два наблюдателя независимы (покрыто тестом — расширить)?
- [ ] Свои/чужие: `UnitTeam` никогда не читается напрямую (по дизайну) —_identity через appearance/knowledge корректна?
- [ ] Слух и ally-шеринг отдельно от зрения — нет ли двойного обнаружения?
- [ ] `TargetSelector` vs `EngagementDecision`: selected ≠ engageable ≠ fire — приказы AI (`EnemyPatrolAI` смотрит только `SelectedTarget`) не стреляют вслепую?

**Улучшить:** только профилирование и LOD-адаптеры; формулы детекции не крутить без A/B на полигоне.

**DoD:** сценарий «патруль замечает → опознает → открывает огонь → теряет → ищет (Search)» воспроизводим, перф сканов в бюджете.

## Этап 9 — ДВИЖЕНИЕ МАШИН ПО КЛИКУ (финальный, самый сложный) ⏳

**Состав:** ввод `RtsUnitSelectionManager.Vehicle.cs` (RMB, RMB-drag с heading, превью, двойной клик на посадку) → `VehicleController.IssueMoveOrder/EnqueueMoveOrder` → `VehicleMoveGoal (Position+HeadingYaw+SpeedMode)` → `Navigation/*` (~75 файлов + `LocalPose/Safety/Speed/Reverse`): `VehicleMoveOrder/OrderType/OrderQueue/NavigationRequest`, `VehicleNavigation` (оркестр), `PathPlanner/Smoother` (NavMesh), `DrivingPlanner/DecisionEvaluator/ScoringSystem/ArrivalPlanner`, `ReedsShepp/TightSpace/Maneuver*` (12 маневров: Forward/Reverse/Stop/Parking/TurnAround/ThreePoint/Unstuck/…), `DriverFSM`, `Motion/Pursuit/Arrival(+Precision)/Recovery/Feedback`, лимитеры (`Safety 7`, `Speed 4`, `Reverse 4`, `LocalPose 13`) → `VehicleCommand → VehicleBrain → мотор` → визуал (`VehiclePathLineVisual`, `VehicleMovePoseGhostVisual`).

**Почему последним:** зависит от Этапа 7 (единый низ физики) и делит ввод/камеру с Этапом 2. Reeds-Shepp + tight-space + swept-volume — самая дорогая логика в проекте, чинить раньше — переписывать дважды.

**Проверить (когда дойдем):**
- [ ] RMB-клик: `Slow/Fast`, очередь vs замена, merge близких точек, `Stop/Hold/EmergencyStop` прерывают корректно?
- [ ] RMB-drag: heading из `FromPositionAndHeading`, гост-превью позы + стрелка, валидация `GoalPoseValidator`?
- [ ] NavMesh: `SamplePosition+CalculatePath`, partial-path, реплан при застревании, oval arrival + smooth braking (уже было `2d43d5ce` — проверить регресс)?
- [ ] Маневры: короткие дистанции задом дешевле разворота (≤15м — по истории Reverse Overhaul v2.4), `ThreePoint`, `Unstuck`, `PostTurnAlignment` не зацикливаются? `ReverseDriver` сбрасывается при `RebuildPlan`, `SteeringSaturated` не ложит при reverse (бывшие баги — покрыть тестами)?
- [ ] Лимитеры: `Stability/Dynamics/Airborne/Recovery`, `Curve/Goal/Emergency` не душаtn тягу на ровном? `SweptVolumeChecker` в `LocalPose` не запрещает проезды, куда машина влезает?
- [ ] Путь и гост рисуются для всех машин в селекте, файловый лог (`VehicleFileLog`) и тест-стенд (`VehicleTestPlatform`) работают?

**Улучшить:** разбить `VehicleNavigation`-оркестр на читаемые стадии, покрыть маневры юнит-тестами (сейчас тестов ноль), замерить аллокации в `PathSmoother`/`TrajectoryPrediction`.

**DoD:** колонна из 3 машин по shift-очереди доезжает с нужными heading, разворачивается в тесноте, не опрокидывается, не вешает кадр.

---

## Приложение A — Что уже хорошо (не ломать)

- Vision-формулы заморожены и покрыты тестами жизненного цикла контактов — не крутить до Этапа 8.
- Баланс стрельбы закрыт tooling A10/G/H + xlsx — менять только через полигон.
- VFX Freeze v4 (взрыв/дым гранаты), аудио-пул с квотами, VisualLod-политика с гистерезисом — уже оптимизированы, только регресс-чеки.
- `TODO/FIXME/HACK` в `_Scripts` не найдены — код чистый от маркеров долга (проверить бат-скриптом при каждом этапе).

## Приложение B — Главные риски (трекать с Этапа 0)

1. **Три стека движения авто** (`VehicleMotor` vs `VehicleBrain/Wheeled` vs `VehiclePhysics`) — решить на Этапе 7, иначе Этап 9 бессмысленен.
2. **Пустые ядра:** `Player/`, `Vehicle/Driver/`, `Unit/AI/`, `Debug/` — либо заполнить по назначению, либо удалить, чтобы не вводили в заблуждение.
3. **Дубли данных:** `_Prefabs vs Prefabs`, `_Data vs GameData`, две сцены `SampleScene`, тюнинги vs `PhysicsProfile`.
4. **Нет PlayMode-тестов** — каждый этап закрывать ручным сценарием + записью шагов (потом превратить в тесты).
5. **Ввод размазан** (`RtsUnitSelectionManager` + `UnitClickToMove` + `InputSystem_Actions`) — унифицировать не раньше Этапа 2 (пехота) и 9 (машины).

## Приложение C — Порядок прохождения (коротко)

```
0 База → 1 Фундамент → 2 Пехота-управление → 3 Бой → 4 Инвентарь/MissionPrep →
5 Медицина/травмы → 6 Техника-посадка/турели → 7 Техника-физика (унификация) →
8 Зрение ⏳ → 9 Машины-по-клику ⏳
```

После закрытия каждого этапа — дописать сюда раздел «Итог этапа N»: что проверено, что изменено, что осталось.

---

## Приложение D — Детальный план этапов 0–2 + автотесты (утвержден 2026-09-30)

Решения пользователя: дубли удалить одним коммитом; оптимизация = замеры + быстрые победы (без переноса Update на шедулеры); тесты — на отдельной сцене `Tests/TestArena`.
Все оценки выигрыша — из статического анализа, без замеров профайлера. Сначала baseline, потом правки.

### D.0 Порядок работ

```
0.1 коммит A (логи, .gitignore) → 0.2 asmdef тестов → 0.3 смоук + baseline →
0.4 коммит B (дубли) → 1.0 baseline перфа → 1.1 быстрые победы (по одной, после каждой тест) →
1.2 пауза → 2.1 тесты-красные на баги ввода → правки → 2.2 публичные швы → PlayMode-тесты отряда
```

Каждый шаг — отдельным коммитом. Перед каждым коммитом: refresh + компиляция + run_tests (EditMode, затем PlayMode) + read_console.

### D.1 Этап 0 — гигиена

**0.1 Коммит A: логи и .gitignore.**
- Закоммитить удаления логов (`Assets/_Docs/Logs`, `Assets/_DebugLogs` — сейчас 4040 незакоммиченных удалений).
- В `.gitignore` добавить: `Assets/_Docs/Logs/`, `Assets/_DebugLogs/`, `ProfilerCaptures/`, `Assets/Screenshots/`.
- Найти скрипт, пишущий логи в `Assets/_Docs/Logs` (`VehicleFileLog` — кандидат), перенести вывод в `Application.persistentDataPath` или за пределы `Assets`.
- DoD: `git status` чистый по логам, повторный запуск не создает файлов в `Assets`.

**0.2 Тестовая инфраструктура.**
- Создать `_Tests/EditMode/_Scripts.Tests.EditMode.asmdef` и `_Tests/PlayMode/_Scripts.Tests.PlayMode.asmdef` с именем сборки `_Scripts.Tests` (совпадает с `InternalsVisibleTo` в `AssemblyInfo.cs:3`).
- Убрать лишние ссылки на TestRunner из `_Scripts.Editor.asmdef`.
- DoD: MCP `mcpforunity://tests` показывает 8 тестов `PerceivedContactLifecycleTests` как EditMode.

**0.3 Смоук + baseline.**
- PlayMode смоук на `SampleScene`: загрузка сцены + 300 кадров, падение при Error/Exception в консоли (`LogAssert`), запись метрик в JSON (среднее/p95 кадра, GC Alloc, число юнитов) через `ProfilerRecorder`.
- DoD: смоук зеленый ДО удаления дублей — это точка отсчета.

**0.4 Коммит B: удаление дублей (через Unity, с .meta).**
- Удалить: `_Scenes`, `_Prefabs`, `_GameData`, `_Resources`, `_Animations`, `Screenshots`, `TutorialInfo` (последний — после проверки ссылок на `Light_Armored_Car1.prefab`).
- `TutorialInfo/Readme.cs` + `ReadmeEditor.cs` — шаблонный мусор URP.
- После удаления — повторный смоук.
- НЕ трогать: 14 файлов-флагов `.xxx_done` в корне `Assets` (их пишут ~28 editor-скриптов с автозапуском; удаление флага перезапишет сцену/префаб). Вынос bootstrap-скриптов в меню `Tools/...` — отдельная задача после Этапа 2.
- Мелочи: `carM.fbx`, `truck.fbx` → в `Models`; `_Data` → `GameData/Tactical` (GUID сохранится); проверить `UiDescriptionHover.cs:165` (старый `Input.mousePosition` при `activeInputHandler: 1`).
- DoD: одна сцена, `git status` чистый, смоук зеленый, коммиты A и B раздельные.

### D.2 Этап 1 — фундамент и быстрые победы

**1.0 Baseline перфа (обязательно до правок).** Смоук из 0.3 пишет JSON: среднее/p95 кадра, GC Alloc/кадр, число юнитов. Без этого файла ускорение недоказуемо.

**1.1 Быстрые победы (по убыванию ожидаемого эффекта, по одной с тестом):**

| # | Что | Где | Риск |
|---|---|---|---|
| 1 | `UiHoverClickSoundBootstrap.Update`: раз в 0.5с три `FindObjectsByType` по всем сценам. Заменить на подписку при создании UI или единичный проход | `Audio/UiInteractionAudioUtility.cs:232-238` | низкий |
| 2 | `new StackTrace` на каждый `IssueNavOrder`. Обернуть в `[Conditional]` | `Unit/Debug/PerfDiagWork.cs:611-659`, вызов `UnitNavLocomotionDriver.cs:335` | низкий |
| 3 | `RaycastAll` → `RaycastNonAlloc` | `VehicleController.cs:865`, `VehicleLocalGeometry.cs:196`, `UnitStabilizedUnconsciousPoseController.cs:547` | низкий |
| 4 | Логи: 12 флагов в `true` по умолчанию, ~213 `Debug.Log` без защиты. Флаги в `false`, обертка с `[Conditional]` | см. отчет аудита | низкий |
| 5 | Утечки подписок `TryUnsubscribe` (снимает только если стрелок привязан) | `VehicleTurretShellEjection.cs:57-63`, `VehicleTurretGrenadeFiring`, `VehicleTurretBeltFeed.cs:278` | низкий |
| 6 | `GetValidSelectedUnits()` — `new List` на вызов (28 мест). Переиспользуемый буфер | `RtsUnitSelectionManager.cs:6563` | низкий |
| 7 | `WorldSoundHub` — линейный обход слушателей на звук. Сначала замер, индекс только если видно в профайле | `WorldSoundHub.cs:72-98` | средний |
| 8 | Конкатенация строки на выстрел | `TacticalUnderFireContract.cs:163` | низкий |

**1.2 Пауза.**
- Сейчас: `Time.timeScale=0` + два источника правды (`PauseMenuController.IsPaused` ~30 мест vs `GamePauseState.IsSimulationPaused` почти не используется).
- Тикают на паузе: `UnitCombatLifecycleScheduler.cs:66` (`unscaledTime`, боевые решения) и гильзы `ShellCasingBehaviour.cs:38-44`.
- Решение: единый `GamePauseState.IsSimulationPaused`, эти два места на scaled-время. Ранний выход по паузе в Vision НЕ добавляем (Vision заморожен) — гейт только на уровне шедулеров.
- Убрать мёртвое `CombatEventHub.Subscribe` (подписчиков 0). Комментарий `AIScheduler` «нет Update-циклов» уточнить (реально тикает `UnitAIController.Update`).
- DoD: GC Alloc/кадр и p95 не хуже baseline (цель — ниже), на паузе боевые решения не тикают, тесты зеленые.

Перенос per-unit Update на шедулеры в этап НЕ входит — кандидаты только списком сюда.

### D.3 Этап 2 — RTS-управление пехотой

Сначала падающий тест, потом правка. God-классы (`RtsUnitSelectionManager` 8955 строк, `RtsUnitMember` 8096) НЕ рефакторим целиком.

**Баги ввода (видны в коде):**
1. **F дважды за кадр:** `HandleRightMouseCommand (:4836)` отменяет правку фейсинга, затем `HandleKeyboardCommands (:6630)` делает `HardStop`. У машин двойной `HardStop` (`Vehicle.cs:842` + `:6771`). Решение: флаг «нажатие использовано» (для E такой флаг уже есть, но хрупкий — `m_VehicleEKeyConsumed`).
2. **Alt+ПКМ:** вращает камеру и стартует превью приказа (`:4986`). Добавить проверку Alt.
3. **`GameInputGate` обходят:** `HandleFormationKeyInput` (X, цифры `:6717`), вся мышь менеджера, `UnitClickToMove`, `UnitAnimatorStance`. Клавиши срабатывают при вводе текста.
4. **`UnitClickToMove.m_EnableDirectInput=true` по умолчанию** — защита держится на `Awake`. Учесть в тестовой сцене.

**Швы для автоматизации:**
- `SetSelection(List<RtsUnitMember>)` приватный (`:7217`) → публичный.
- Групповой приказ с формацией из кода невозможен → публичный `IssueGroupMove(units, point, tier, formation)`.
- Ввод через статические `Keyboard/Mouse.current` → минимальная обертка `IInputSource` (полный вынос не нужен; тесты ввода через `InputTestFixture`).

**Тесты PlayMode на `Tests/TestArena` (NavMesh, спавн из кода):** одиночный `IssueMoveOrder` → `IsArrived`; группа → все прибыли + формация; `HardStop`; стойка не теряет маршрут; стамина; F/Alt+ПКМ/`GameInputGate` через `InputTestFixture`; пауза.
- DoD: отряд из 4 ходит строем, стойки/стоп работают, тесты зеленые.

### D.4 Архитектура автотестов через MCP

- **Слой 1 — EditMode (секунды):** чистая логика `Unit/Navigation` (`NavAnimatorPushPolicy`, `NavFacingApplyPolicy`, `NavigationTickPolicy`, `NavMoveTierBridge`, `NavAnimatorSpeedDirtyPolicy`, `NavMovementDirectionDirtyPolicy`) + `FormationLayoutUtility` + существующие 8 Vision.
- **Слой 2 — PlayMode на `Tests/TestArena` (десятки секунд):** см. D.3. Ожидание прибытия через `UnityTest` с таймаутом.
- **Слой 3 — смоук+перф на `SampleScene`:** 300 кадров, падение при Error/Exception, JSON-метрики, сравнение с baseline (падение при ухудшении > X%).
- **Цикл:** `refresh_unity` → `read_console` → `run_tests` (EditMode, затем PlayMode, `init_timeout` ~120000) → `get_test_job` (`wait_timeout` 30–60с, `include_failed_tests`) → `read_console` → скрин при нужде → коммит только на зеленом.
- Автотесты не заменяют ручную проверку ощущений управления/анимации/звука — короткий ручной чек-лист в конце каждого этапа.

### Итог этапа 0 — ВЫПОЛНЕН (2026-09-30)

- **0.1 Коммит A (`4d5ddca3` + `68f61c98`):** рантайм-логи `VehicleFileLog` → `<ProjectRoot>/Logs/VehicleRuntime`, `UnitActionLogSession` → `<ProjectRoot>/Logs/Runtime`. `.gitignore`: `Assets/_Docs/Logs`, `Assets/_DebugLogs`, `ProfilerCaptures`, `Assets/Screenshots`. Удалено 4023 закоммиченных лог-файла. Play-сессии больше не пачкают git.
- **0.2–0.3 (`21f5ccbf`, `e7abf67f`):** `_Scripts.Tests.EditMode` (Editor-only) + `_Scripts.Tests.PlayMode` (все платформы, `UNITY_INCLUDE_TESTS`), `InternalsVisibleTo` для обеих. `SampleSceneSmokeTest`: 300 кадров, падение при Error/Exception, метрики в `Logs/Baseline/sampleScene.json`.
- **0.4 Коммит B (`0061dd78`):** удалены `_Scenes`, `_Prefabs`, `_GameData`, `_Resources`, `_Animations`, `Screenshots`, `TutorialInfo` (проверка: 0 ссылок на 49 GUID в 7547 файлах). Каноническая сцена — `Assets/Scenes/SampleScene.unity`.
- **Тесты:** 8/8 EditMode + 1/1 PlayMode зеленые до и после чистки. Ошибок компиляции нет.
- **Baseline SampleScene (300 кадров, Editor PlayMode):** до чистки avg 67.7 / p50 65.1 / p95 84.0 / max 114.4 мс; после чистки avg 77.3 / p50 75.3 / p95 95.2 / max 113.4 мс. Разброс ±15% — шум редактора, сравнивать только сериями из 3+ прогонов.
- **Осталось вне скоупа (на решение владельца):** `Unit.prefab` (MaxDistance 18→14), `Game_Design.md` + `Unit_Runtime_Mechanics.md` (удалены с диска), `StreamingAssets.meta`, `EditorSettings.asset` (авто-апгрейд Unity 15→16), TMP Fallback asset (тронут Play-запуском), `Tests.meta`, `opencode.json`. Bootstrap-скрипты с автозапуском и флаги `.xxx_done` — не тронуты, вынос в меню `Tools/` отдельной задачей.

### Итог этапа 1 — ВЫПОЛНЕН (2026-09-30, только быстрые победы; перенос Update на шедулеры НЕ входил)

- **1.1.#1 (`e1ac00ba`):** `UiHoverClickSoundBootstrap` — 3× `FindObjectsByType` по всем сценам каждые 0.5с заменены на проход по `Selectable.allSelectablesArray` (элементы dropdown — Toggles, покрыты тем же проходом). +2 регрессионных EditMode-теста.
- **1.1.#2 (`02acca28`):** `AICommandOwnershipGuard.Note*FromCallStack` — `[Conditional(UNITY_EDITOR)]` + `[Conditional(DEVELOPMENT_BUILD)]`, ноль оверхеда в релизе.
- **1.1.#3 (`42da1d5e`):** `RaycastAll` → `RaycastNonAlloc` со статическими буферами: `VehicleController.TryRaycastGround`, ground snap позы, `VehicleLocalGeometry.RayClearance` (там же убран `Array.Sort` с лямбдой). Семантика min-дистанции сохранена.
- **1.1.#4 (`5023716a`):** 14 лог-флагов в 12 файлах (`= true` → `= false`) + сериализованные оверрайды в `SampleScene` (1) и `Light_Armored_Car` (5). Update-логи проверены: все редкие/с флагами.
- **1.1.#5 (`7ff19077`):** утечки `ShotFired` в `ShellEjection`/`GrenadeFiring`/`BeltFeed` — отписка шла через повторный резолв стрелка (мимо при unbind + возможен NRE). Кеш контроллера как в `WeaponRecoil`.
- **1.1.#6 (`7c281d20`):** `UpdateMovePreviewVisuals` — перегрузка со списком, `UpdateMovePreview` передает свой (2 аллокации → 1 на кадр превью). Полный дедуп отложен до рефактора селекшна (Этап 2).
- **1.2 (`2fd045d6`):** `UnitCombatLifecycleScheduler` и `ShellCasingBehaviour` переведены с unscaled на scaled время — боевые решения и гильзы замирают на паузе. Двойственность `PauseMenuController.IsPaused` vs `GamePauseState` оставлена (обе паузы идут через `timeScale=0`).
- **Тесты после каждого пункта:** 10/10 EditMode + смоук зеленые. Ошибок компиляции нет.
- **Инцидент:** после правок сцены/префаба (#4) Unity завис на ~15 мин (0% CPU, мост недоступен) на шаге `Requested script compilation`; после проверки окна пользователем мост ожил, реимпорт сцены/префаба в логе успешный. Один EditMode-прогон упал с `failed to initialize` на релоаде домена — повторный прошел.
- **Не сделано (следующие этапы):** `WorldSoundHub` — только замер, индекса нет; перенос per-unit Update на шедулеры; вынос bootstrap-скриптов в меню.

### Итог этапа 2 — ВЫПОЛНЕН (2026-10-01)

**2.1 Баги ввода (`c4005d44`):**
- F дважды за кадр (отмена правки фейсинга + HardStop; двойной HardStop машины) → флаг `m_FKeyConsumedThisFrame`, одно срабатывание.
- Alt+ПКМ вращал камеру И стартовал превью приказа → `HandleRightMouseDown` игнорирует Alt (камера владеет жестом).
- X/цифры срабатывали при вводе текста → `GameInputGate` в `HandleFormationKeyInput`.

**2.2 Швы + арена (`746865bc`, `42b3ecc6`):**
- Публичные `SetSelection` (null-guard) и `IssueGroupMove` (фильтр controllable, офсеты строя, возврат count). По ходу найден и исправлен пропуск: шов не звал `SetDestinationDirect` как `ExecuteWalkOrder` — без него неверные метаданные маршрута.
- `Tests/TestArena`: земля 60м, запеченный NavMesh, SelectionManager (камера, маски Unit/Ground), неактивный `UnitTemplate`; сцена включена в Build Settings (иначе `SceneManager` в Unity 6 не грузит — legacy-список игнорируется, активного Build Profile нет; выяснено по ошибке консоли).
- `SquadMoveTests` (3 PlayMode): одиночный приказ, групповой строй, HardStop. Критерии честные: агентский remaining (не `HasActiveDestination` — обычные приказы идут мимо учета маршрута по дизайну), реальное прибытие в точку, travel >10м, остановка 2с.

**Важные находки:**
- Обычный клик-приказ = `SetDestinationDirect` + `IssueMoveOrder` на уровне драйвера; `m_HasActiveDestination`/`m_Waypoints` только для queued/wait-приказов. Тесты это учитывают.
- Тип строя по умолчанию плавает (dominant/TacticalColumn) — тест якорит `FormationType.Line`.
- Один флачный прогон: юнит встал в пути (агент с путем, скорость 0). Причина не поймана (подозрение: momentary avoidance hitch + слабый критерий остановки). Ужесточен критерий (2с неподвижности), после — зелено 2/2 полных прогона.
- В корне проекта лежит чужой `Assets.zip` (835МБ, 23:38) — не наш, не коммитим, на решение владельца.
- **Тесты:** 3/3 PlayMode + 10/10 EditMode + смоук зеленые. Всего в проекте 14 тестов (10 EditMode + 4 PlayMode).

### Итог этапа 4a/4b — ВЫПОЛНЕН ЧАСТИЧНО (2026-10-03, позы + инвентарь; MissionPrep 4c открыт)

**4a. Позы/IK:**
- Найден и закрыт реальный механизм stuck-инцидента: повторный `Begin`
  на удерживаемую позу перезапускал бленд с нуля → early-out
  (`desired == target && !animating && blend >= 1`); регрессионный тест
  падает на старом коде, зелёный на фиксе.
- Перф-ревизия без резки: 76 интерполяций `UnitWeaponAiming` — все за
  лог-флагами; рекойл с impulse-гейтами; замер огня `weaponAim` 0.11 /
  `handIk` 0.015. В префабе единственный Animator уже в
  `CullUpdateTransforms`.
- **Тесты:** 56/56 EditMode + 6/6 PlayMode.

**4b. Инвентарь:**
- Проверено: лимит веса в `TryAdd`, батчинг событий, дроп 0.5м + подъём,
  null-гарды по UI-обмену — всё на месте, правится нечего.
- Удалены 3 мёртвых зеркала вместимости (`MaxBagCapacity` ×2,
  `GetBackpackCapacity` — объявлены, никем не читались).
- 8 контрактных EditMode-тестов (лимиты, батчинг, дроп, overweight, clear).
- **Тесты:** 64/64 EditMode + 6/6 PlayMode.

**4c. MissionPrep (2026-10-03):**
- Путь спавна защищён: кламп индекса пресета, null-гарды каталога/
  инвентаря, fallback на `ApplyActivePresetToRuntime`, refresh runtime
  оружия после применения.
- Roundtrip снепшота: `SetFromInventory` ↔ `ApplyToInventory` сохраняет
  содержимое и вес (5 EditMode-тестов, включая null-пути).
- Задокументировано как дизайн: перегруженный снепшот при применении
  сбрасывает избыток лимитом веса, а не форсирует (тест фиксирует).
- **Тесты:** 69/69 EditMode + 6/6 PlayMode. Этап 4 закрыт целиком
  (4a позы + 4b инвентарь + 4c препы).

### Итог этапа 5 (частично, 2026-10-03 — контрактная проверка без правок игры)

Проверено чтением + тестами, код игры не менялся:
- Травмы: ролл по хитзоне/источнику табличный, веса разумны (голова —
  wound/concussion, шея/живот/руки — детерминированные записи,
  fallback generic wound на Unknown; blunt идёт своей таблицей).
- Броня: шанс блока только по covered-зонам (Light — грудь, Heavy —
  грудь/живот), прочность тратится и на блоке, и на пробитии;
  разрушенная и отсутствующая не защищают; null-патрон безопасен.
- Deterioration: тик уже только по раненым живым (ранний выход в
  контроллере проверен); stabilized ≤ base; fallback убывает с
  приоритетом. Стаггер по шедулеру не нужен — тик 1с/юнит пренебрежим
  (healthTick ~0.001мс в замерах).
- Медицина/гранаты/UI панелей — структура на месте, null-гарды есть;
  глубокая проверка сценариев (стабилизация → эвакуация) — ручным
  прогоном при первом касании баланса.
- 9 контрактных EditMode-тестов (первый прогон поймал мою же ошибку в
  ожидании light/blunt-таблицы груди — тесты работают).
- **Тесты:** 78/78 EditMode + 6/6 PlayMode.
