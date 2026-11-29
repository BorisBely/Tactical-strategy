# Аудит механик и архитектуры: что вырезать, что упростить, что не трогать

> Цель: перевести механики на проф. уровень — меньше мусора на кадр, меньше мертвого кода, та же игра.
> Метод: каждая механика судилась вопросом «стоит ли она своего места?» — цена (CPU/память/строки/поддержка) против видимого эффекта в бою.
> Все пункты сверены чтением тел методов. Ключевые обвинения перепроверены вручную: `CombatEventHub.Subscribe` — 0 вызывающих, `TacticalGroup.IntentFor/RelativeOffset` — 0 читателей, `EscapeScore → 0f` (`CoverScoreMath.cs:129`), `AcceptsAimCorrectionCompose → false` (`UnitEquippedWeaponPose.cs:739`), `AllowsWeaponLocalAimCorrection → false` (`UnitWeaponAiming.cs:810`), `AutoFireWhenAimed` сам себя гасит (`UnitWeaponAutoFireWhenAimed.cs:26,33`), `WeaponBalance*` из рантайма никто не зовет, `RankBehaviour` никто не читает, `Camera.main` дергается раньше кэша (`UnitPerformanceLOD.cs:214`), логи в проде всегда выключены (`UnitActionLogSession.cs:58-67`).
> Сопутствующие файлы: `UnitMechanics_Audit.md` (что есть), `UnitMechanics_BringUp_Plan.md` (порядок включения).

## 0. Коротко: главные цифры

- Мертвого/полумертвого кода под снос без эффекта на игру: **~6000+ строк** (группы 2421 +_arm recoil 752 + половина `UnitWeaponAiming` ~400 + Threat-наворот ~1300 + RankBehaviour 800 + клины ~400 + Wound-контракты ~1000 после сжатия).
- Главный кадр-налог: `UnitWeaponCombatTickScheduler` (свип оружия каждый кадр без каденции), 4 планировщика × N/кадр, O(n²)-перебор кандидатов зрения с `GetComponent` внутри.
- Главный спайк-генератор: шины событий без лимитов (выстрел дробью = до 9 публикаций × fan-out по всем слушателям с поисками компонентов).
- Самая избыточная точность: `DetectionQualityMath` (10-точечная кривая + экспонента 3.8 ради разницы 0.3с, которую игрок не видит).

---

## 1. ЗРЕНИЕ — избыточная точность калибровки

### 1.1 CUT: лишние математики и обертки
| Механика | Где | Почему вырезать |
|---|---|---|
| `AttentionMath` (фокус ×2.5, 6 knots) | `Unit/Vision/AttentionMath.cs` | Дублирует бонусы `DetailPriority (+4/+3/+8)`. Заменить константой 1.0. Ближний бой станет детектиться на ~0.2с медленнее — незаметно |
| `CombatRetainMath` (2 строки `Max`) | `Unit/Vision/CombatRetainMath.cs` | Обертка над `dist <= range`. Инлайн |
| `PerceptionContractMath`, `TargetCombatMismatch` (`AreAllowedToDiffer → true`, `TryMerge → false`), `VisionSystemContract`, `VisionDetectionTimingContract` (12 якорей) | `Unit/Vision/*.cs` (~170 строк) | Чистые форварды и тестовые якоря. Якоря — в тесты |
| `PerceivedContactLifecycleSimulator` (326 строк, зеркало `DetectionProcessor`) | `Unit/Vision/PerceivedContactLifecycleSimulator.cs` | Тестовый симулятор в прод-сборке, уже дрейфует (нет Sound/Shared/QuietGate). Вынести в `Tests/` или `#if UNITY_EDITOR` |
| Identity-цепочка 5 звеньев (`Mapping→Appearance[Obsolete]→Knowledge→Perceived→Evidence`, commit 4с) | `Unit/Vision/VisualAffiliationMapping.cs`, `IdentityAppearance.cs`, `IdentityKnowledgeMath.cs`, `PerceivedIdentity.cs`, `VisualIdentityEvidence.cs` | На вопрос «свой/чужой» `UnitTeam.AreHostile()` отвечает за 1 lookup (уже кешировано в `CandidateTeamCache`). Оставить только `Threat High/Med/Low` для приоритетов. Маскировки в игре нет (`DefaultLookForTeam` 1:1) |
| `VisionDetailPriorityMath` внимание-часть, `TargetPersistenceMath` сверх `LoFHold` | `Unit/Vision/*` | После удаления Attention — схлопнуть с hysteresis |

### 1.2 SIMPLIFY: точность, которую игрок не видит
| Механика | Где | Что сделать |
|---|---|---|
| `DetectionQualityMath`: D-кривая 10 точек + FOV SmoothStep + M 1.15/1.35 + `Q/(1+2.8(1-Q))` + exp 3.8 (**TOP-1**) | `Unit/Vision/DetectionQualityMath.cs:28-193` | Заменить на «вижу/не вижу + `Acquire 0.35с / Loss 2.5с`». Разница Eye75 0.5с vs Eye100 0.8с на 75м игроком не считывается. Уйдет ~150 строк + 12 якорей + вечные споры калибровки |
| 5 знаний → 1 уверенность | `MemoryDecayMath` + `SharedKnowledgeMath` + `SoundKnowledgeMath` (буквально один `Pow` с разными константами 30/8/3с) | Один `struct Knowledge{pos,conf,time}` + параметр `horizon`. Радиусы слышимости (300/500/25/40м) оставить — это не decay |
| 6 таймеров детекции → 3 | `Unit/Vision/DetectionProcessor.cs:126-150` | Оставить `Acquire/Loss + Memory 30с + RecentlyLost 5с`. `Sound 3с`/`Shared 8с` слить в Memory (пишут LastKnown+confidence, горизонт — параметром) |
| 4 anti-jitter → 1 | `Attention + Switch 0.45 + Throttle 0.1 + LoFHold/PingPong + Retain` | Оставить `Throttle 0.1 + Hysteresis + LoFHold`. `Switch 0.45` при `ObservedBonus 10` — мертвый порог (4.5% от бонуса) |
| Лестница LOS 4 луча → 2 | `Unit/Vision/VisibilityChecker.cs:101-207` | Оставить `chest→crown`. `Flank 0.3` ниже порога Acquire с запасом — дает только «ползучую» детекцию. −50% лучей по укрытиям. Убрать 2 копии лестницы (`DetectionCalibrationExposureStaging:293`, `TargetSelector:1344`) |
| Exposure 4 ступени × стойки 3 ступени | `Unit/Vision/VisionSteppedExposure.cs` | `1.0/0.5/0` × `1.0/0.6` (слить Crouch/Prone — 0.6 vs 0.35 игрок не считает). Стак `0.3×0.35=0.105` тонет в шуме Q |
| Планировщик `Tier×Band×Policy` → `Detail/Cheap` | `VisionScanScheduler.cs`, `VisionLodMath.cs`, `VisionFrequencyPolicy.cs` (~500 строк на «сканить сейчас или через 0.25с») | Один лимит `DetailSlotsPerFrame=8` + jitter. Убрать второй проход `TryComputeNearestOpponentDistanceSq` (Band решать по `HasSelectedTarget/RecentlyLost`), убрать `Sqrt`-статистику в Cheap-проходе, сортировку — по `distSq`, не по `Angle+Attention` |
| Проход кандидатов: `TryGetComponent` + `GetComponentInChildren<Collider>` на скан | `Unit/Vision/VisionCandidateProvider.cs:63-125` | Кешировать `DamageableTarget/IsAlive` в `VisionRegistry` по событиям, а не опросом. Это O(n²)-проход на каждый скан каждого наблюдателя |

### 1.3 KEEP
`RayBudget 160/кадр` (единственное, что держит N×M лучей), LOS-лестница `chest→crown`, `Eligibility/Engageability` (реальные гейты огня), `ScopeScan sweep` (если оптика в игре), кэш LOS (поднять TTL 0.3→0.6-0.8с — хитрейт ×2, «see-through-walls» не будет: за 0.8с боец проходит 2.4м > порога 0.5м).

---

## 2. СТРЕЛЬБА — цепочки множителей и дубли темпа

### 2.1 CUT
| Механика | Где | Почему |
|---|---|---|
| `UnitWeaponArmRecoil` целиком (752 строки, IK-солвер плечо/локоть каждый кадр) | `Shooting/UnitWeaponArmRecoil.cs` | Три интегратора одного кивка (climb/punch/arm). Доказано кодом: `recoilFactor = const 1` (`WeaponShotAccuracyEvaluator.cs:25`) — конус от отдачи НЕ зависит, геймплей не тронется. Видно только в near-zoom |
| `UnitWeaponAutoFireWhenAimed` (61 строка) | `Shooting/UnitWeaponAutoFireWhenAimed.cs:25-26` | Мертв: гасится при наличии дисциплины, т.е. всегда |
| `UpdateBurstFire` + discipline-override в FireController | `Shooting/UnitWeaponFireController.cs:1212-1281,394` | Двойной учет серий: планнер клампит, контроллер ждет aim еще раз. Burst = дисциплина с `SeriesShots=BurstRounds` |
| Клины за флаг Hardcore (или удалить, −400 строк) | `Shooting/UnitWeaponMalfunctionController.cs` (616 строк) | При бюджетах 2000/1500 клин в обычном бою математически ~0 — лотерея раз на кампанию с катсценой strip-reload. Оставить 1 канал/1 вид/100% снятие. Фазу B и терминальный unequip — удалить |
| `WeaponBalance/*` (30 файлов) + `RecoilPlay*` (~20 файлов) из билда | `Shooting/WeaponBalance/`, `Shooting/RecoilPlay*` | Рантайм-CPU 0 (никто не зовет), но 50 файлов прод-кода в плеере + дубли `Math/Simulator` vs `WeaponRecoilMath.Predict`. Обернуть `#if UNITY_EDITOR` / вынести в Editor-сборку |

### 2.2 SIMPLIFY
| Механика | Где | Что сделать |
|---|---|---|
| Разброс: ~12 множителей, из них 3 — мертвые константы `=1f` (`recoil/movement/autoBurst`) | `Shooting/WeaponShotAccuracyEvaluator.cs:25,27,35`, `UnitWeaponHitscanShooting.cs:1235` | Оставить 3: `Base × Distance × AimCompletion`. Скилл/трейты/состояние (±5-15%, тонут в clamp 0.04–12°) — в один `UnitSkillMult`, обновлять раз в 0.5с. Удалить 5 сериализованных `*SpreadMultiplier` |
| Дистанционные профили: бейкер + 3 библиотеки кривых + UI-график 128/384 семпла | `ShootingDataTypes.cs:607-707`, `*DistanceCurveLibrary.cs`, `Editor/OpticDistanceProfileBaker.cs`, `UI/WeaponDistanceAimProfileGraph.cs` | Дельты оптик 0.90–1.06 игрок не видит (их раздувает auto-fit графика). Формула `mult = 1 + k*(d-sweet)/300`, 2 float на оптику. График — статичные bounds + 32 семпла |
| Дробь: 9 лучей + сортировка вставками + `GetComponentInParent` на хит + словарь бюджетов + Publish×9 | `Shooting/UnitWeaponHitscanShooting.cs:976-1091,625-649`, `AmmoDefinition.cs:76-100` | 1 луч + N бросков `Random < hitP(dist)`, урон `pelletDmg × hits`, одна falloff-кривая вместо двух. Убить кольца/5 констант джиттера/`MaxPelletsWithHead`. Дальше 35м урон и так ~0 |
| Темп: 4 системы (AimProgress + Discipline FSM + Planner 8 профилей×5 бэндов + Burst) | `UnitWeaponAimProgressController.cs`, `UnitWeaponFireDisciplineController.cs:625`, `WeaponFireDisciplinePlanner.cs:534`, таблицы `:318-381` (снайперские — сплошные `1,1`) | Один `SeriesShots + Pause` из одной таблицы, бэнды 5→2. Характер Suppressive (8–20 у LMG) — свойство класса, не режима. Один aim-gate |
| Перезарядка: 4 автомата (bolt-hold-open / shell-by-shell / belt 6с / dual-slot M249), файл 2538 строк | `Shooting/UnitWeaponReloadController.cs` | Один конвейер `Eject 0.8 → Insert 1.2 → Chamber 0.4`, особенности — множители длительности (`belt ×2.5`, `shell ×0.35/патрон`). Dual-slot M249 → пенальти +0.5с. Нюанс «AK rack vs M4 bolt-catch» под огнем неразличим |
| LineOfFire на каждую попытку выстрела + `Suppress+Rescan` на каждый блок | `Shooting/UnitWeaponFireController.cs:986-1075,860-861` | Радиус 0.35→0.25, кэш 0.15→0.5с, проверка только перед 1-м выстрелом серии. `HashSet` убрать (16 хитов — линейный проход дешевле) |
| VFX-фан-аут: корутина полета на пулю, tail-звук рестартует корутину каждый выстрел, 2 автора гильзы, MK19 `Instantiate+Destroy` muzzle на выстрел | `UnitWeaponBulletFlightVfx.cs:147-175`, `UnitWeaponFireAudio.cs:88-100`, `UnitWeaponBoltCycleVisual.cs:72-92`, `VehicleTurretGrenadeFiring.cs:118-126` | Trail каждый N-й (`TracerEveryNShot=3-4`), полет — один менеджер в `Update` вместо корутин. Гильзы — один автор (`ShellEjection`). Tail — только если пауза >0.3с. MK19 muzzle — в пул |

### 2.3 KEEP
Архитектура турелей (мост ганнера + свои легковесные recoil/aim — правильно), пулы VFX пехоты (muzzle 6/24, impact 24/96, trail 16/64 — есть), упреждение (урезать `1.0→0.6`, кламп 1.5м), патронник+магазин как модель, добивка магазинов (вне боя, дешево).

---

## 3. ТАКТИЧЕСКИЙ AI — мертвые прослойки и дорогие скоринги

### 3.1 CUT (ничего не двигают по собственным шапкам)
| Механика | Где (строк) | Почему |
|---|---|---|
| Threat-наворот: FacingController + Reorientation(+Math+Log) + Reposition(+Math+Log) + CoverLog + PositionLog + ThreatDirectionLog (13 из 19 файлов, ~1300 строк) | `Unit/AI/Tactical/ThreatDirection/` | Авто-поворот уже вырезан, `DesiredFacing` никто не читает, `Reposition` жжет полный кавер-скоринг (16×EvaluateOne + LOS) ради 1 бита `AllowsCoverReevaluation`. Оставить 6 файлов-компас. Флаг заменить на `threatChanged && occupying.Fit==Bad` |
| `TacticalGroup*` целиком (8 файлов, **2421 строка** — самый большой мертвый кусок) | `Unit/AI/Tactical/Group/` | «Intent/geometry only», читателей `IntentFor/RelativeOffset` — 0 (проверено грепом). Если нужен строй — массив `Leader+offsets[4]` |
| `RankBehaviour*` целиком (5 файлов, 800 строк) | `Unit/AI/Tactical/RankBehaviour/` | Прослойка поверх `UnitAIController`, дублирует `WeaponScore` + hysteresis. `HoldBonus 0.12` — одной строкой в solver при желании |
| Peek целиком или до 2 файлов (~700 строк, 8 файлов) | `Unit/AI/Tactical/Cover/CoverPeek*` + `CoverPeekOverlay:319` | Эффект = наклон позвоночника, `Never Fire. Never Move` (шапка). Проверить на 1 модели: если незаметно — вырезать |
| Wound-контракты 5 файлов → 2 поля | `Unit/AI/Tactical/Wound/` (1430 строк) | Возят снимок/машину/тикер ради 1 бита `UnderFire` + флага супрессии, от которых НЕ зависит ни кавер, ни отступление, ни точность. `UnderFireUntil + suppression01`. Позже — либо реальный эффект (разброс при High), либо удалить и это |

### 3.2 SIMPLIFY
| Механика | Где | Что сделать |
|---|---|---|
| `CoverScoreMath` 9 факторов → 3 (**главный CPU-выигрыш в бою**) | `Unit/AI/Tactical/Cover/CoverScoreMath.cs:263` | Оставить `Protection + Visibility − TravelCost`. Выкинуть: `Escape` (=0 всегда), `Mission`, `Weapon` (±1.5 никого не двигают), `FireLane` (дубль Visibility), `Exposure` (=1−Protection, двойной учет). Один LOS на кандидата вместо трех (~48→16 LOS на решение). Поведение станет стабильнее (меньше дрожания) |
| Zone-кэш: `Dictionary<ZoneId,View>` + `Dictionary<SolveSignature,Result>` | `Unit/AI/Tactical/ZonePosition/` | Ключ результата уже написан (`SolveSignature` с Equals/GetHashCode) и лежит без дела («diagnostic only»). Сейчас кэш — 1 зона. 2–4 часа работы, снимет повторные solves у одной стены |
| Маршруты: 4 кандидата → 2 | `Unit/AI/Tactical/Movement/TacticalRouteGenerator.cs` | Direct + лучший офсет = 90% пользы за 50% цены. `CoverToCoverPlanner`/urban-коридоры — за флаг. Гейт replan (0.75с, пороги) и Scheduler 20/20/20 — НЕ трогать, они правильные |
| `ReadinessController` 6 состояний + ранги + ArmFatigue (16 файлов, 2021 строка) | `Unit/AI/Tactical/Readiness/` | 3 состояния (Calm/Ready/Aim) + ранги как одна кривая-множитель. Проверить множитель усталости: если 0 эффекта на огонь — резать |
| Baked-источники O(B)-скан → индекс | `Unit/AI/Tactical/World/BakedCoverCandidateSource.cs:29`, `BakedProtectionZoneSource.cs` | `Dictionary<(x,z), List>` при бинде (30 минут, убирает hitch первого касания) |
| Инвалидация кавера: глобальный `Clear()` → точечная | `Unit/AI/Tactical/Cover/SharedCoverSpatialCache.cs:93-97` | `BumpGeometryVersion` сносит ВСЕ регионы. `InvalidateRegion` уже есть — звать его. Глобальный Bump — только при смене уровня |
| Две доски резервации → одна | `CoverOccupancyBoard.cs:503` + `ZoneReservationBoard.cs:491` | Один `ReservationBoard(scopeId, slotId)`, один TTL. Cover-доску — фасадом на месяц |
| 22 `*Log.cs` → 4 + строки за гейт | `Unit/AI/Tactical/**/​*Log*.cs` | Прод и так не пишет (единый флаг), но payload собирается ДО проверки. `if (Enabled)` до конкатенаций (~50 коллсайтов, начать с `TacticalUnderFireContract:277-308`) |

### 3.3 KEEP
Replan-гейт + Scheduler-бюджеты, Search-планировщик (7 NavMesh-сэмплов раз за поиск — дешевле не бывает), ленивая генерация кавера + кэш попаданий.

---

## 4. ДВИЖЕНИЕ / ПОЗЫ / АНИМАЦИЯ — дубли писателей и мертвые слои

### 4.1 CUT
| Механика | Где | Почему |
|---|---|---|
| Мертвая `AimCorrection`: ~400 строк + ~15 полей лимитов + оружейные логи (`WeaponSpin`, `BodyAlign`, `LeanAim`, `DrawRay`) | `Inventory/UnitWeaponAiming.cs:90-137,524-535,807-1296`, гейты `UnitEquippedWeaponPose.cs:737-740` | Оба `return false` с двух сторон. Оставить `AimPitch + Aim layer + residual/AimQuality` |
| `ReadyFacingTransition` автомат (`Track/Handle/BeginRealign`, `ApplyLocomotionFacingOverride`) | `Unit/RtsUnitMember.cs:17` (`=false`), `:6006-6070,4204,5518` | Мертвый конечный автомат, только путает `OverrideFacingAngle` |
| `GearRattle` как отдельный компонент (313 строк, свой AudioSource+Update) | `Unit/UnitGearRattleAudio.cs` | One-shot раз в 0.2–0.9с только стоя. Слить пул клипов в `Footsteps`, удалить компонент и источник |
| `RuntimeTuner` из прод-префаба (3341 строка, `StringToHash×2 + Play + строковые Set` дважды в кадр, `CaptureLive` каждый кадр) | `Inventory/UnitEquippedWeaponPoseRuntimeTuner.cs:2064-2083,444` | Дебаг-стенд на боевом юните. На тюнинг-стенд / `#if UNITY_EDITOR`. Ноль риска для геймплея |

### 4.2 SIMPLIFY
| Механика | Где | Что сделать |
|---|---|---|
| Два писателя позвоночника (Aim yaw+pitch + Lean roll + аниматор поверх) + пластырь `CompensateSpineForRootYaw` | `Unit/UnitSpineHorizontalAim.cs:132-145,270-291`, `Unit/UnitSpineLean.cs:243-258` | Один `UnitTorsoWriter` (LateUpdate): вход yaw/pitch/roll, один smooth, один split, один блок-лист. Убрать вычитание rootDelta (считать внутри до записи). Мешают только разные `w1 0.35 vs 0.40` — унифицировать |
| 4 прибытия → 1 владелец (драйвер душит на 0.15м, мембер — на 0.2м + grace, оба пишут ResetPath) | `Unit/RtsUnitMember.cs:56-64,1036,1188-1190,4896-4970`, `UnitNavLocomotionDriver.cs:137,424-456` | Владелец — драйвер. В мембере только advance очереди по событию. Константы 0.6/0.2/0.15м — в один `ArrivalRadius` |
| Facing-стрелки 4 режима + 4 фазы + `YellowReturning/OldTargetAngle/scan-sector` | `Unit/RtsUnitMember.cs:144-160,5505-5758` | Два автомата → два состояния: `FaceAlongRoute + FaceOnArrival`. Секторный скан `5665-5702` уже делает Vision. Высокий UX-риск — только после тестов стрелок |
| Костыль `ready→prone` (форсит Ready, ждет 0.12с, блочит E/Z/C, таймаут 0.9с) | `Unit/UnitAnimatorStance.cs:58-70,382-459,600-604` | Причина: в графе нет перехода LowReady→Prone. Добавить прямые переходы `Any→Prone`, удалить регион хака. `ShouldBlockKeyboardStanceInput` (13 имен стейтов + `StringToHash` в цикле каждый кадр, `:517-536`) — на событие/bool |
| IK-пачка каждый кадр (Pose Update + GripResolver Update + HandIk TickPipeline + OnAnimatorIK + LateUpdate snap + Aiming Update+LateUpdate) | `Inventory/UnitEquippedWeaponPose.cs:203-221`, `WeaponGripResolver.cs:70-75,298-392`, `AnimatorHandIk.cs:138-450` | Таргеты — только по событиям (`EquipmentChanged/PoseChanged/StanceChanged` уже есть). `ValidateGrip` — только под лог-флаг. Выбрать `OnAnimatorIK` ИЛИ `LateUpdate`, не оба |
| Формации: венгерка O(n³) + аллокации + превью без троттла | `Unit/FormulationLayoutUtility.cs` (`FormationLayoutUtility.cs:595-617,720-753,796-1056`) | По умолчанию жадный `ordered O(n log n)` (его и так выбирают в половине случаев), Hungarian при n≤6. Кэш слотов по (formation,count,spacing). Превью — троттл 0.1–0.15с + порог 5°. Ранг — кэшировать в мембере, не `GetComponent` (`:1083`) |
| Stamina каждый кадр + `GetInteger("LocomotionTier")` строкой + `ReadyStamina` 30–50 минут (dead-число) | `Unit/UnitStamina.cs:95-238,272-302` | Тик 0.25с (drain линеен). Хэш вместо строки. Нагрузку — по событию `InventoryChanged`. `ReadyStamina` — в минуты или удалить |
| Drag+Carry 4 скрипта (дубли подхода/приседа/отпуска) | `Unit/UnitFallenDragController.cs:650`, `UnitFiremanCarryController.cs:1204` + Follower + DeferredRunner | Один `UnitCasualtyTransportController{Drag/Carry}` + один Follower. Разница — точка аттача и поза жертвы |
| Animator-сеты без гейта: Stance шлет 2 Set из 8 точек Update | `Unit/UnitAnimatorStance.cs:591-592` (Nav уже гейтован fingerprint — образец) | `PushStance` только при смене. AimPitch — квантовать. `LocomotionTier:169` строкой → хэш |
| Ragdoll-веер: 7 ручных `if (ragdoll) return` в 6 файлах | `Unit/UnitRagdollController.cs` + читатели | Всех — на существующий гейт `UnitPresentationHub.TryBeginAim/Ik`. `enabled=false` заменить гейтом (не ребилдить граф при массовом нокауте) |

### 4.3 KEEP (дешевые и честные)
`Stamina` как механика, `ProximityReady` (0.35с, NonAlloc, гистерезис — спасает от friendly-fire), `NavMeshStanceSync` (только по смене стойки), `BackWeaponHolsterVisuals` (по событиям + LOD 0.2с).

---

## 5. ИНФРАСТРУКТУРА — шины, циклы, LOD, диагностика

### 5.1 CUT
| Механика | Где | Почему |
|---|---|---|
| Мертвый цикл `s_Listeners` в шине (подписчиков — 0, проверено) | `CombatEvents/CombatEventHub.cs:53-64` | Удалить или оставить 1 явного подписчика |
| Безусловные `Debug.Log` техники + `DebugLog=true` по умолчанию в 7 планировщиках + `DrawLine(5s)` | `Vehicle/Navigation/Reverse/ReverseDriver.cs:49,57,67,92,121,191`, `ReversePursuit.cs:85`, `ReverseSteeringLimiter.cs:34`, `ReversePathBuilder.cs:94`, `ArrivalPlanner.cs:14`, `DrivingPlanner.cs:16`, `DriverFSM.cs:53` и др. | Единственные прод-аллокации строк в физике. Все дефолты → false, обернуть `#if UNITY_EDITOR`. Оставить счетчики `PerfDiagWork` |
| Лишние реестры: `RuntimeIndexedRegistry` (только AIScheduler), `RuntimeKeyedMerger` (только VisionScanScheduler) | `RuntimeScheduler/` | Оставить `Host` + один реестр (swap-remove везде). `KeyedMerger` (10 строк) — инлайн в VisionScanScheduler |

### 5.2 SIMPLIFY
| Механика | Где | Что сделать |
|---|---|---|
| Шина боя: пеллеты ×9 Publish + `GetComponentInChildren<EquippedWeapon>` на Gunshot + `Expire`-скан на Publish | `CombatEvents/CombatEventHub.cs:45-65`, `TacticalUnderFireContract.cs:117-147,233-275`, `UnitWeaponHitscanShooting.cs:315-336,693-697` | Hit/Impact — 1 агрегат на выстрел. Имя оружия — кэш на стрелке. `Expire` — по тику 5 Гц. Было ~200 тяжёлых Publish/с при 10 стволах → ~100 лёгких (−80–90% работы шины) |
| `WorldAllyReportHub`: 2 GetComponent + 2 подъёма по дереву × N слушателей | `Unit/Vision/WorldAllyReportHub.cs:104-138` | Кэш `(team,health,rootId)` при `Register`, `IsSelf` — сравнением EntityId. ~5–10× дешевле волны репортов |
| `WorldSoundHub`: футстепы/импакты гонят полный fan-out | `Unit/Vision/WorldSoundHub.cs:60-99` | Футстепам — pre-cull («слышит ли хоть кто-то в 25м»), фаллоф — квадратичный без `Sqrt`. Gunshot/Explosion не трогать |
| 4 LOD-замера → 1 (`PerfLOD + Hud + Presentation-fallback + VisualLod` меряют дистанцию каждый 0.2с) | `Unit/PerformanceLod/UnitPerformanceLOD.cs:184-190`, `UnitHudPresentationHub.cs:230-234`, `UnitPresentationHub.cs:270-277`, `VisualLod/UnitVisualLod.cs:89-130` | Один `LodFrame{distance,visible,camera}` из PerfLOD → всем. Починить инвертированный кэш (`Camera.main` раньше `s_CachedCamera`, `:212-222`). VisualLod — джиттер ±0.5 интервала (сейчас синхронный спайк у ровесников спавна) |
| `UnitWeaponCombatTickScheduler` без каденции (79 строк, голый LateUpdate) | `Shooting/UnitWeaponCombatTickScheduler.cs:57-62` | Каденция 0.05–0.1с + dirty-флаги (как у остальных) или слить с `DetectionMaintenanceScheduler`. Дальним — резать сильнее (hysteresis). −3–6× вызовов |
| `PerfDiagCpu` 20+ пар/юнит-кадр | `Unit/Debug/PerfDiagCpu.cs:39-61` + ~30 точек | 1 пара на тик, вложенные — под `#if PERF_DIAG_DEEP`. При включенном семпле: 100–200 мкс/кадр (100 юнитов) → ~10–20 |
| Строки логов до гейта (~50 коллсайтов) | `TacticalUnderFireContract.cs:277-308`, `DetectionProcessor.cs:1301-1359` и др. | `if (Enabled)` ДО сборки payload (или ленивый `Write(Func<string>)`). Флаг единый и в проде false — выигрыш бесплатный |
| `VehicleController` лукапы в FixedUpdate + иерархические подъёмы в хит-путях | `Vehicle/VehicleController.cs:551,554,595-605`, `VehicleUnitBlocker.cs:101,561,601,621` | Кэш `Rigidbody`/флагов в Awake. В хит-путях — проверка слоя до `GetComponentInParent`, кэш мембера на коллайдере |
| `GrenadeAimMarkerController` 3 аллокации/кадр прицеливания | `Unit/GrenadeAimMarkerController.cs:199,216,261,112,284` | Предвыделенные массивы, `SetPositions(List)`, кэшированный MPB. 15 минут |
| `FormationLayoutUtility` — см. 4.2 | | |

### 5.3 KEEP (реально экономят)
`AIScheduler` (тиры + stagger + LOD-defer + отсечение Idle), `TacticalUpdateScheduler` (бюджеты 20/20/20 — единственный настоящий бюджет), `VisionScanScheduler` (слоты + Far 0), свипы 4–5 Гц (`Detection/Threat/RtsRoute/Lifecycle`), `ZonePositionSolveScheduler` (коалесцинг, ноль работы без событий), `UnitFacingDebugLog` (тройной гейт, только selected), `VisionRayBudget`.

---

## 6. Сводка CUT: удалить без существенного эффекта (~6000 строк)

| # | Что | Строк | Файлы |
|---|---|---|---|
| 1 | `TacticalGroup*` (намертво, читателей 0) | 2421 | `Unit/AI/Tactical/Group/` (8) |
| 2 | Threat-наворот (Facing/Reorientation/Reposition + 6 логов) | ~1300 | `Unit/AI/Tactical/ThreatDirection/` (13 из 19) |
| 3 | `RankBehaviour*` (прослойка без читателей) | 800 | `Unit/AI/Tactical/RankBehaviour/` (5) |
| 4 | `UnitWeaponArmRecoil` + влить Applicator в `UnitWeaponRecoil` | ~750 | `Shooting/UnitWeaponArmRecoil.cs`, `WeaponVisualRecoilApplicator.cs` |
| 5 | Мертвая AimCorrection + оружейные логи (половина `UnitWeaponAiming`) | ~400 | `Inventory/UnitWeaponAiming.cs:524-535,807-1296` + поля 90-137 |
| 6 | Клины (или за флаг Hardcore) | ~400 | `Shooting/UnitWeaponMalfunctionController.cs` |
| 7 | `ReadyFacingTransition` автомат | ~70 | `Unit/RtsUnitMember.cs:6006-6070` + флаг `:17` |
| 8 | `GearRattle` компонент (слить в Footsteps) | 313 | `Unit/UnitGearRattleAudio.cs` |
| 9 | `RuntimeTuner` с прод-префаба | 3341* | *вынести в стенд, не удалять как инструмент |
| 10 | `WeaponBalance/*` + `RecoilPlay*` из билда | ~50 файлов | `#if UNITY_EDITOR` |
| 11 | Мертвый `s_Listeners` в шине, безусловные логи техники | ~100 | `CombatEventHub.cs:53-64`, `Vehicle/Navigation/Reverse/*`, 7 планировщиков |
| 12 | Peek (если незаметен на моделях) / контракты-обертки зрения (~170) / `PerceivedContactLifecycleSimulator` в Tests | ~700–1000 | `Cover/CoverPeek*`, `Vision/*Contract*.cs`, `TargetCombatMismatch.cs` |

## 7. Порядок работ (фазы, эффект, риск)

**Фаза 0 — один вечер, ноль риска, чистый выигрыш:**
1. Логи техники под флаг (Reverse* + 7 планировщиков) — исчезнут фризы реверса и мусор в player-логе.
2. `GetComponent` в тике зон → кэш; `Camera.main`-кэш починить (1 строка); `PushStance` по смене; `StringToHash` в цикле станса → статик.
3. Строки логов за гейт `if (Enabled)` (~50 коллсайтов) — прод перестанет аллоцировать строки в бою.
4. Baked-индекс (30 мин), `InvalidateRegion` вместо глобального `Clear`, `TracerEveryNShot=3-4`, MK19 muzzle в пул, маркер гранат без аллокаций.
5. Префаб: `m_LogFacingSystem=false` проверить; `RuntimeTuner` снять с префаба.

**Фаза 1 — архитектура кадра (неделя, средний риск, главный fps-выигрыш):**
6. Каденция `WeaponCombatTickScheduler` 0.05–0.1с + dirty; selected-presentation за гейт; HUD-резолв со стаггером.
7. Один `LodFrame` вместо 4 замеров дистанции.
8. Шина боя: агрегат пеллет + кэш имени оружия + `Expire` по тику; AllyReport-кэш при `Register`; футстепам pre-cull.
9. Проход кандидатов зрения: кэш `DamageableTarget`, без `Sqrt`/`Angle` в сортировке (по `distSq`), без второго прохода.
10. CoverScore 9→3 фактора (48→16 LOS на решение); Zone-кэши по готовому ключу; маршруты 4→2 кандидата.

**Фаза 2 — удаление мертвого (по одному, с прогоном тестов):**
11. `AutoFireWhenAimed`, `UpdateBurstFire`, `ReadyFacingTransition`, `EscapeScore`-поле, `s_Listeners`, контракты-обертки, симулятор в Tests, `WeaponBalance/RecoilPlay` за `#if UNITY_EDITOR`.
12. `ArmRecoil`, мертвая AimCorrection + логи, `GearRattle`→Footsteps, `RuntimeTuner`→стенд.
13. Threat-наворот (13 файлов), `RankBehaviour`, `TacticalGroup`, Peek (после проверки на модели), Wound→2 поля.
14. Разброс 12→3 множителя; профили дистанций → формула; дробь → броски; темп 4→1; перезарядка 4 автомата → конвейер; Dual-slot → пенальти.
15. Детекция → «вижу/не вижу»; 5 знаний → 1; Identity → `UnitTeamId`; 4 anti-jitter → 1; Tier×Band → Detail/Cheap.
16. TorsoWriter единый; прибытие — 1 владелец; стрелки 4+4 → 2 состояния (после тестов); станс-хак → переход в графе; Drag+Carry → 1 контроллер; формации — жадный по умолчанию.

**Не трогать:** `RayBudget`, LOS-лестницу `chest→crown`, гейты огня, replan-гейт и бюджеты 20/20/20, Search-планировщик, Stamina как механику, ProximityReady, пулы VFX, `FacingDebugLog` (гейты корректны).

## 8. Ответ на главный вопрос — что тут лишнее по существу

- **Вторая половина зрения — калибровка, а не механика.** Детекция 0.5с vs 0.8с, exposure 0.3 vs 0.5, стойка 0.6 vs 0.35 — игрок этого не видит, а платит сложностью настройки и 12 якорями тестов. Оставить «вижу/не вижу + память», остальное — вкусовщина, которую можно вернуть одним файлом.
- **Треть стрельбы — режимы ради режимов.** Suppressive как отдельный план, снайперские таблицы из `1,1`, 4 автомата перезарядки, клины-лотерея — контент, который не читается в бою. Один ряд чисел вместо четырех.
- **Четверть тактики — intent без исполнителя.** Группы, ранги, часть threat-системы, половина wound-контрактов ничего не двигают и никем не читаются. Это не системы, а заготовки — им место в ветке, не в проде.
- **Инфраструктура — 4 способа делать одно и то же.** 4 реестра, 4 LOD-замера, 4 свипа, 28 лог-файлов, 2 доски резервации, 2 автора гильзы, 3 интегратора отдачи, 2 писателя позвоночника. Каждый по отдельности разумен; вместе — налог, который и душит кадр.
