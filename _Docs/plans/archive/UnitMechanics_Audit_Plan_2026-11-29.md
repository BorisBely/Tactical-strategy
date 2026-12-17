# Аудит механик юнита — план выполнения

> Дата: 2026-11-29
> Область: `Assets/Prefabs/Characters/Unit.prefab` и всё, что исполняется на юните.
> Исключено: `Vehicle/*`, `VehiclePhysics/*`, посадка/высадка, турель, стрельба пассажира, vehicle camera, `UnitVehicleImpactReceiver`, HP/урон техники, `VehicleTestPlatform` и vehicle-часть Mission Prep.
> Правило: сначала фиксируем факт и доказательство, потом чиним, потом повторяем проверку. Один этап — одна группа фиксов, без смешивания.
> Связанные документы: `UnitMechanics_Audit.md` (старая инвентаризация), `UnitMechanics_BringUp_Plan.md`, `Mechanics_Optimization_Audit.md`, `UnitOptimization_Plan.md`.

---

## 0. Сверка плана с файлами (2026-11-29)

### 0.1 Префаб

| Факт | Значение | Источник |
|---|---|---|
| MonoBehaviour на префабе | **93** | `Assets/Prefabs/Characters/Unit.prefab` |
| Зоны попадания | **16** `UnitBodyHitZone`, 8 типов (`Head/Neck/Chest/Abdomen/LeftArm/RightArm/LeftLeg/RightLeg`) | `Unit.prefab`, `UnitBodyHitZone.cs` |
| SkinnedMeshRenderer | **33** | `Unit.prefab` |
| Выключено на префабе | только `UnitAIController` (92 из 93 включены) | YAML префаба |
| `UnitLifeGate` | **на префабе отсутствует** | YAML префаба |
| Runtime-добавление health-контроллеров | `UnitSelfStabilizationController`, `UnitStabilizeOtherController`, `UnitFiremanCarryController`, `UnitHealthDeteriorationController` | `UnitFactionConfigurator.cs:158-171` |
| `UnitProximityReadyController` | добавляется в рантайме из `UnitWeaponReadyHandsLayer` | `UnitWeaponReadyHandsLayer.cs:540-541` |
| `UnitEquippedWeaponPoseRuntimeTuner` | на префабе нет; только editor-инструмент | `UnitEquippedWeaponPoseRuntimeTunerSetup.cs` |
| `UnitNavMeshStanceSync` | на базовом префабе нет; опциональный компонент инстанса | код + YAML префаба |
| `UnitTacticalGroupMember` | на базовом префабе нет; добавляется arena-binder'ом | `TacticalGroupArenaBinder.cs:94` |

### 0.2 Сцены

| Сцена | Что есть | Для чего используем |
|---|---|---|
| `Assets/Scenes/SampleScene.unity` | 11 player-спавнов (5 игроков + 6 Tune-*), враги/гражданские выключены, сферы 50–500 м, UI/инвентарь/mission prep | дальности, UI, mission prep, инвентарь |
| `Assets/Scenes/CombatArena.unity` | **10 player / 10 enemy / 20 neutral** маркеров, `CombatTestArenaSpawner`, spawn on start, auto-spawn off, боевой AI сразу получает `MissionCombat` и атаку в центр | полевые 1v1/4v4/10v10, укрытия, death loop |
| `Assets/Scenes/Tests/TestArena.unity` | `UnitTemplate`, `ArmedUnitTemplate`, `RtsSelectionManager`, без UI | управляемые A/B, точные замеры, PlayMode-тесты |

### 0.3 Тесты

- Всего **96**: **87 EditMode + 9 PlayMode**.
- PlayMode: `SampleSceneSmokeTest`, `SquadMoveTests`, `SquadCombatTests`, `CoverTargetabilityTests`.
- EditMode: vision/detection, target selection, health/armor/deterioration, inventory, mission prep snapshot, pose blend, perf diag и др.

### 0.4 Ключевые числа (проверено по коду)

| Механика | Значение | Источник |
|---|---|---|
| Walk / Run / Sprint | `1.19 / 4.43 / 4.80` м/с | `UnitNavLocomotionDriver.cs:75-87` |
| Ready / no-weapon варианты | ready run `3.06`, sprint no weapon `5.84` | `UnitNavLocomotionDriver.cs:83-89` |
| Crouch / Prone | `0.72 / 0.50` м/с | `UnitNavLocomotionDriver.cs:91-96` |
| Остановка / разворот | `stoppingDistance 0.05`, `RotateSpeed 6` | `UnitNavLocomotionDriver.cs:68,109` |
| Глаз | `150 м / 120°` | `UnitVision.cs:52-53`, `UnitVisionProfile.cs:59-60` |
| Оптика | `150–300 м / 8°`, только в `Aiming` | `UnitVisionProfile.cs:61-63,164-166` |
| Скан | `0.25–0.45 с` | `UnitVision.cs:59-60` |
| Acquire / Loss | `0.35 с / 2.5 с`; пороги `0.25 / 0.20` | `DetectionProcessor.cs:126-129` |
| Память / недавно потерян | `30 с / 5 с` | `DetectionProcessor.cs:134,142` |
| Звук | выстрел `300 м`, взрыв `500 м`, шаги `25 м`, импакт `40 м` | `SoundEvidenceMath.cs:9-12` |
| Hitscan | `500 м`, конус `0.04–12°` | `UnitWeaponHitscanShooting.cs:38,52,54` |
| Aim progress | Snap `0.35`, Quick `0.68`, Full `1.00`; базовая доводка `0.28 с` | `ShootingDataTypes.cs:279-285`, `UnitWeaponAimProgressController.cs:320` |
| Броня | прочность `36`; лёгкая грудь `55%`; тяжёлая грудь `70%`, живот `60%`; снайпер `x2.5` | `UnitArmorCombatDesign.cs:13-22` |
| Шлем | `18–55%`, снайпер `x0.30` | `HelmetCombatDesign.cs:12-23` |
| Смерть от кровотечения | порог `100`, без сознания `x1.35` | `InjuryDeteriorationTable.cs:21-22` |
| Граната | `5–35 м`, запал `3.5 с`, дым `32 + 10 с` | `GrenadeThrowData.cs:50-51,85,96-98` |
| РПГ | доводка `2.3 / 2.0 с`, скорость `115 / 130 м/с`, гравитация `9.81`, жизнь `12 с`, конус `0.95 / 1.2°` | `RocketLauncherData.cs:18,23,28,30,40,42,44,48` |
| Инвентарь | базовая сумка `12 кг`, рюкзаки `30/45 кг`, броня `8/15 кг` | `ItemWeightDefaults.cs:117-118,141-145`, `UnitArmorCombatDesign.cs:26-27` |
| AI-состояния | `Idle/Defense/Attack/Search/Retreat/Flee` | `UnitAIState.cs:7-12` |

### 0.5 Рабочее дерево

- На момент проверки: **235 изменённых файлов, +13 571 / −96 001**, удалено **71** скрипт/meta.
- Проверка висячих GUID по удалённым meta: **ссылок в prefab/scene/asset не найдено**.
- Это большой незакоммиченный WIP. Аудит и фиксы выполняем поверх него; без отдельного решения не коммитим.

---

## 1. Известные дефекты и риски, которые нужно подтвердить на этапах

| # | Что | Статус по коду | Куда отнести |
|---|---|---|---|
| 1 | `UnitLifeGate` отсутствует на префабе | В Editor добавляется побочным эффектом `UnitActionLogBinder` (`UnitActionLogBinder.cs:132`), который создаётся только при включённом action log (`UnitActionLogSession.cs:58-66`). В release-билде биндера нет → LifeGate нет. | Э1, P0 |
| 2 | Взрывы гранат не наносят урон | `GrenadeProjectile.Detonate()` — только VFX/звук/`WorldSoundHub` (`GrenadeProjectile.cs:251`). | Э8, P0 |
| 3 | Взрывы РПГ не наносят урон | `RocketProjectile.Detonate()` — только VFX/звук (`RocketProjectile.cs:139`). | Э8, P0 |
| 4 | Броня от фрагментов/взрыва не подключена | `UnitArmor.TryMitigateFragmentExplosive()` есть (`UnitArmor.cs:163`), но вызовов нет. | Э8, P0 |
| 5 | Тип урона фактически всегда Bullet | `InjuryResolver.ResolveDamageSource()` игнорирует ammo и возвращает `m_DefaultDamageSource` (`InjuryResolver.cs:151`); `InjuryRollTable.Roll()` разветвляет только Bullet/Blunt. | Э6/Э8, P1 |
| 6 | Пробуждение после нокаута отсутствует | `UnitConsciousness.WakeUp()` есть (`UnitConsciousness.cs:47`), вызовов нет. | Э6/Э7, P1 |
| 7 | Клины/износ оружия отсутствуют | `UnitWeaponMalfunctionController` удалён; `JamRisk` поля остались в данных. | Э5, решение |
| 8 | `AutoFireWhenAimed` и `ArmRecoil` удалены | Компонентов нет; `FireDisciplineController` заменяет автоогонь, визуальная отдача осталась в `UnitWeaponRecoilController`/`WeaponVisualRecoilApplicator`. | Э5, решение |
| 9 | `HealthCombatLogger` и `WeaponShotCombatLogger` — пустые заглушки | Методы логирования пустые. Не использовать как источник доказательств. | все этапы |
| 10 | `CombatArena` сразу заставляет AI атаковать центр | `CombatTestArenaSpawner` включает AI и `SetAttack(...)` (`CombatTestArenaSpawner.cs:461-478`). Для управляемых тестов AI/ROE нужно изолировать. | Э4–Э10 |
| 11 | Старые docs частично устарели | `UnitMechanics_Audit.md` описывает удалённые `AutoFireWhenAimed`, `MalfunctionController`, `ArmRecoil`; `Unit_Runtime_Mechanics.md` удалён. | Э0 |

---

## 2. Границы и правила

**Входит:**
- Спавн, роли, фракции, лоадаут.
- Движение, NavMesh, маршруты, формации, стойки, стамина.
- Позы, IK, ready-состояния, оружие в руках, кобура.
- Зрение, обнаружение, память, звук, доклады, выбор цели, решение об огне, ROE.
- Стрельба, патроны, перезарядка, доводка, дисциплина, отдача, VFX/звук.
- Здоровье, травмы, броня, шлем, сознание, смерть, рэгдолл.
- Кровотечение, самопомощь, помощь другому, drag/carry.
- Гранаты и РПГ.
- Инвентарь, снаряжение, моды, лут, mission prep (только юниты).
- Тактический AI, укрытия, зоны, готовность, поиск, группы.
- Управление игроком, UI/HUD, пауза, инвентарь, mission prep.
- Аудио, презентация, LOD, debug draw — только в части, влияющей на корректность.

**Не входит:**
- Всё, что перечислено в шапке как vehicle.
- Добавление новых фич без отдельного решения: ближний бой, подавление как дебафф, типы патронов, HP/броня техники, мультимашинность.
- Балансные правки «на глаз» без замера.

**Правила проверки:**
- Изоляция — только `enabled=false`, не удаление компонентов.
- Не сохранять сцены/префабы во время runtime-тестов.
- Для вероятностных механик (броня/шлем/клины) — seed + серия из N событий, а не один ролл.
- Для AI-сцен сначала отключать/ограничивать AI, иначе сценарий недетерминирован.
- Каждый фикс — минимальный diff, затем повторная проверка этапа и затронутых тестов.

---

## 3. Стенды и инструменты

- **TestArena** — основной стенд для точных проверок: спавн `UnitTemplate`/`ArmedUnitTemplate`, 1v1, движение, оружие, урон.
- **CombatArena** — полевые сценарии: 10v10 + 20 гражданских, укрытия, CQB, death loop.
- **SampleScene** — дальности 50–500 м, UI, инвентарь, mission prep, HUD.
- **Unity MCP**: Play/Pause/Stop, загрузка сцен, `execute_code` для спавна/настройки/приказов/чтения состояния, консоль, скриншоты.
- **Логи**: `Logs/Runtime/Infantry_*` (`UnitActionLogSession`), `Logs/Baseline`; включать в Editor/Development Build.
- **Артефакты**: скриншоты `Assets/Screenshots/Audit/`, логи `Logs/Runtime/`, таблица результатов.
- **Формат результата**: `ID | этап | механика | сценарий | ожидание | факт | PASS/FAIL/PARTIAL/FIXED | доказательство`.

---

## 4. Реестр механик

| Блок | Что проверяем | Ключевые компоненты |
|---|---|---|
| 1. Спавн/роль/фракция | команда, лоадаут, оружие/шлем/броня/рюкзак/гранаты/IFAK, тело/внешность, RTS/AI, life gate | `UnitSceneSpawner`, `CombatTestArenaSpawner`, `UnitFactionConfigurator`, `UnitTeam`, `UnitSpawnConfig`, `UnitBodyMeshSelector`, `UnitLifeGate` |
| 2. Движение | клик, Walk/Run/Sprint, очередь, wait-группы, facing, HardStop, формации, стойки, стамина | `UnitNavLocomotionDriver`, `UnitClickToMove`, `RtsUnitMember`, `UnitNavMoveCommand`, `UnitStamina`, `FormationLayoutUtility` |
| 3. Позы/IK | Standing/Crouch/Prone, Low/High/Aim, хваты, IK левой руки, наклоны корпуса, кобура | `UnitAnimatorStance`, `UnitWeaponReadyHandsLayer`, `UnitEquippedWeaponPose(+Commit)`, `AnimatorHandIk`, `WeaponGripResolver`, `UnitWeaponAiming`, `UnitSpine*` |
| 4. Восприятие | зрение, LOS, обнаружение, память, звук, доклады, выбор цели, решение об огне, ROE | `UnitVision`, `DetectionProcessor`, `UnitPerception`, `TargetSelector`, `EngagementDecisionController`, `UseOfForceEvaluator`, `WorldSoundHub`, `WorldAllyReportHub` |
| 5. Стрельба | режимы, RPM, патронник/магазин, перезарядка, доводка, разброс, дисциплина, отдача, VFX/звук | `UnitWeaponRuntime`, `UnitWeaponFireController`, `UnitWeaponHitscanShooting`, `UnitWeaponAimProgressController`, `UnitWeaponReloadController`, `UnitWeaponFireDisciplineController`, `UnitWeaponRecoil*` |
| 6. Здоровье | зоны, травмы, броня, шлем, сознание, смерть, рэгдолл | `UnitHealth`, `InjuryResolver`, `InjuryRollTable`, `UnitArmor`, `UnitHeadEquipment`, `UnitConsciousness(+Rules)`, `UnitRagdollController` |
| 7. Медицина | кровотечение, смерть по времени, самопомощь, помощь другому, drag/carry | `UnitHealthDeteriorationController`, `UnitSelfStabilizationController`, `UnitStabilizeOtherController`, `UnitFallenDragController`, `UnitFiremanCarryController` |
| 8. Гранаты/РПГ | бросок, запал, дым/флэш, приказ H, доводка, полёт, взрыв, урон | `UnitGrenadeThrowController`, `GrenadeProjectile`, `GrenadeRouteOrder`, `UnitRocketLauncherOrderController`, `UnitRpg7LauncherHandler`, `RocketProjectile`, `UnitArmor.TryMitigateFragmentExplosive` |
| 9. Инвентарь | сумка/вес, подбор, смена оружия, шлем/рюкзак, моды, оптика, глушитель, лут, обмен, mission prep | `CharacterInventory`, `UnitEquipment`, `UnitHeadEquipment`, `UnitBackEquipment`, `ItemModificationUtility`, `WorldPickupItem`, `InventoryPickupZone`, `MissionPrep*` |
| 10. Тактический AI | 6 состояний, команды, укрытия, зоны, threat, readiness, поиск, группы, under fire | `UnitAIController`, `TacticalCoverSolver`, `ZonePositionSolver`, `ThreatDirectionController`, `ReadinessController`, `UnitAISearchPlanner`, `TacticalUnderFire*` |
| 11. Игрок/UI | выделение, приказы, action panel, пауза, route menu, HUD, инвентарь, mission prep, локализация, UI-звуки | `RtsUnitSelectionManager`, `ActionPanelController`, `RouteInteractionMenuController`, `TacticalPauseController`, `InventoryScreenBindings`, `MissionPrepScreenController` |
| 12. Презентация/аудио/LOD | аниматор оружия, шаги, бряцание, кобура, внешность/камуфляж, HUD, VisualLOD/PerformanceLOD, debug draw | `UnitAnimatorWeaponMode`, `UnitFootsteps`, `UnitGearRattleAudio`, `UnitBackWeaponHolsterVisuals`, `UnitWorldCombatHud`, `UnitVisualLod` |

---

## 5. Этапы

### Э0. Preflight и baseline

**Решения по выполнению (2026-11-30):**
- Тесты — только **batchmode** (`-runTests`), Editor перед прогоном закрыт.
- Коммиты и ветки **не создаём**; работаем поверх текущего WIP.
- Порядок работ — строго по этому аудит-плану; `UnitMechanics_BringUp_Plan.md` не является планом выполнения.

**Порядок batchmode-прогона:**
1. Создать `Logs/Audit/`.
2. EditMode: `Unity.exe -batchmode -projectPath "<проект>" -runTests -testPlatform EditMode -testResults "Logs/Audit/editmode.xml" -logFile "Logs/Audit/editmode.log" -quit`.
3. PlayMode: то же с `-testPlatform PlayMode`.
4. Проверить exit code и `result="Passed"` в XML; XML и логи — артефакты Э0.

**Проверить:**
- Все 96 тестов: pass/fail, список красных.
- Компиляцию, консоль, missing scripts, висячие GUID.
- Фактический состав `Unit.prefab`, наличие/отсутствие `UnitLifeGate`, `UnitAIController`.
- Спавн baseline в TestArena, CombatArena, SampleScene; 30 секунд без ошибок.
- Снять baseline-числа: скорости, зрение, детекцию, aim time, броню, урон, перезарядку, гранаты/РПГ, вес.

**PASS:** тесты прогнаны в batchmode, baseline записан, спавн стабилен, консоль чистая.  
**Выход:** `Logs/Audit/*` + таблица baseline + список исходных красных тестов.

### Э1. Спавн/роль/фракция/life gates

**Проверить:**
- 1 player + 1 enemy + 1 neutral на TestArena; 10v10+20 в CombatArena; 11 игроков в SampleScene.
- `UnitTeam`, лоадаут, оружие/магазины/патроны/шлем/броня/рюкзак/гранаты/IFAK.
- Роли: `RtsUnitMember`/`ClickToMove`/`Pickup` только у Player, AI у Enemy.
- `UnitLifeGate`: есть ли на заспавненном юните в Editor; что будет при отключённом action log / в release-сборке.
- Runtime health-контроллеры: добавлены, не дублируются.
- Нет NRE/missing components.

**PASS:** роли и лоадаут соответствуют конфигу; life gates работают; в release-пути нет юнита без гейтов.  
**Фикс:** при отсутствии `UnitLifeGate` — добавить на префаб (предпочтительно) и/или гарантировать в спавнере, не полагаться на action log.

### Э2. Движение/навигация/маршруты/стойки/стамина/формации

**Проверить:**
- ПКМ Walk, дабл-ПКМ Run, F HardStop, Shift-очередь 3 точки, F1–F3 wait.
- Facing-стрелки, прибытие, разворот, обход препятствий, склоны, углы.
- Групповой приказ, Line/Column/Wedge, дистанции, отсутствие стека.
- Crouch/Prone, смена стойки на ходу, спринт/стамина, ready/no-weapon скорости.
- `UnitNavMeshStanceSync`, если есть на инстансе.

**PASS:** прибытие ≤1.5 м; нет застреваний >2 с; скорость в пределах ±10%; очередь сохраняет порядок; HardStop останавливает; стойка меняет скорость; стамина форсит Walk; формация не коллапсирует.

### Э3. Стойки/позы/IK/оружие в руках

**Проверить:**
- Экипировка/снятие, кобура, Low/High/Aim, Standing/Crouch/Prone, aim вверх/вниз.
- Перезарядка/затвор, бег, граната, смена оружия.
- Правая рука, левая на цевье, IK, наклоны корпуса, отсутствие T-позы/клиппинга.
- Ready-гейт: `PreAim` не стреляет.

**PASS:** оружие в `Hand_R`, левая рука на хвате, позы не срываются, ready-гейт блокирует огонь, нет NRE.

### Э4. Восприятие/цель/решение об огне/ROE

**Проверить:**
- Манекены на 50/100/150/300/500 м; FOV, LOS через стену, Crouch/Prone-экспозиция.
- Acquire/loss/memory/recently lost; звук 300/500/25/40; доклад союзника.
- Выбор ближайшего/угрожающего, гистерезис, запрет огня через своих.
- `EngagementDecisionController`: Track/Aim/Fire/Ignore.
- ROE: SelfDefense/HostileOnly/MissionCombat; `ImmediateThreatSource`.

**PASS:** видит только при LOS и в FOV; контакт живёт/теряется по таймерам; звук слышит; цель выбирается ожидаемо; Fire только при LOS+доводке; по своим не стреляет.

### Э5. Стрельба

**Проверить:**
- Semi/Burst/FullAuto, RPM, патронник/магазин, тактическая/пустая перезарядка, болтовка/дробовик/лента.
- Доводка, выстрел на 25/100/300/500 м, зоны тела, falloff, дисциплина, отдача, VFX/звук.
- Отсутствие `AutoFireWhenAimed` — автоогонь идёт через `UnitWeaponFireDisciplineController`.
- Отсутствие `MalfunctionController` — клины не ожидаются; `JamRisk` в данных не работает.
- Нет огня при Busy/PreAim/перезарядке.

**PASS:** патроны тратятся, попадания и урон регистрируются, перезарядка пополняет, серии/паузы соответствуют профилю, нет NRE.  
**Решение:** если удаление AutoFire/ArmRecoil/Malfunction не намеренно — вернуть в этом этапе.

### Э6. Здоровье/броня/шлем/сознание/рэгдолл

**Проверить:**
- Попадания по 16 зонам, таблицы травм, броня 55/70/60, прочность 36, шлем 18–55%, снайперские множители.
- Сознание, смерть, рэгдолл, targetability, `UnitLifeGate`.
- `WakeUp`: кто и когда должен поднимать юнита.
- Тип урона: Bullet/Blunt/Fragment/Explosive; сейчас `InjuryResolver` всегда Bullet.

**PASS:** травмы соответствуют зоне; броня/шлем блокируют по вероятностям; бессознательный не цель; рэгдолл отключает навигацию/AI; смерть наступает корректно.  
**Фикс:** подключить `WakeUp` к стабилизации/лечению или зафиксировать как gap; исправить damage source.

### Э7. Медицина/кровотечение/помощь/переноска

**Проверить:**
- Тик кровотечения `1 с`, порог `100`, без сознания `x1.35`; время до смерти.
- Самопомощь IFAK: старт, сессии, расход, Busy, поза.
- Помощь другому: подход до 45 с, аптечка жертвы/своя, сессии.
- Drag/carry: подхват, движение, отпускание, `Busy`, follower.
- Пробуждение после стабилизации.

**PASS:** время смерти сходится с таблицей; IFAK тратится; стабилизация останавливает кровотечение; переноска работает; пробуждение есть или зафиксировано как gap и исправлено.

### Э8. Гранаты/РПГ

**Проверить:**
- G: бросок 5–35 м, запал 3.5 с, Frag/Smoke/Flash, дым 32+10 с, маркер.
- H: доводка 2.3/2.0 с, пуск 115/130 м/с, гравитация, жизнь 12 с, взрыв.
- Урон по юнитам в радиусе, falloff, зоны, броня от фрагментов/взрыва.
- `UnitArmor.TryMitigateFragmentExplosive` (сейчас не вызывается).
- Тип урона Fragment/Explosive в `InjuryRollTable` (сейчас только Bullet/Blunt).

**PASS:** траектория/таймеры верные; взрыв наносит урон с falloff; броня/шлем учитываются; нет самоурона при нормальном броске.  
**Фикс P0:** добавить данные урона/радиуса и применить `OverlapSphereNonAlloc` + `DamageableTarget`/`InjuryResolver`; подключить fragment/explosive ветку.

### Э9. Инвентарь/снаряжение/моды/лут/mission prep

**Проверить:**
- Вес: базовая сумка 12, рюкзаки 30/45, броня 8/15; overweight/drop excess.
- Подбор с земли, шлем/рюкзак, смена оружия, магазины/патроны.
- Моды: глушитель, оптика, лазер, цевьё, приклад; влияние на звук/зрение/aim.
- Обмен с союзником/трупом; mission prep snapshot; 24 юнита (машины не трогаем).

**PASS:** предметы не теряются/не дублируются; вес корректен; моды влияют на статы; UI отражает состояние; mission prep сохраняет лоадаут.

### Э10. Тактический AI

**Проверить:**
- 1v1 и 4v4: Idle/Defense/Attack/Search/Retreat/Flee, команды `GameCommandService`.
- Укрытия, зоны, threat direction, readiness, группы, поиск, under fire.
- `UnitAIController` включается только боевым сторонам; нейтралы без AI.
- Один target authority; нет стрельбы без LOS; нет дружественного огня.

**PASS:** AI выполняет команды; занимает укрытие; ищет last known; не застревает/не крутится; нет NRE и дружественного огня.

### Э11. Управление игроком/UI/HUD/аудио

**Проверить:**
- ЛКМ/Ctrl/рамка, ПКМ, Shift, F, G, H, Q/E/Z/C/T/R/B/V/X, F1–F3, цифры.
- Action panel (без vehicle-кнопок), route menu, пауза Space, HUD, инвентарь, mission prep.
- Локализация, UI-звуки, hover/click.
- Vehicle-кнопки не тестируем; vehicle-инвентарь не трогаем.

**PASS:** каждая кнопка/клавиша делает своё действие; UI совпадает с состоянием; нет исключений.

### Э12. Презентация/аудио/LOD/perf-корректность

**Проверить:**
- `UnitAnimatorWeaponMode`, шаги/поверхности, бряцание, кобура, внешность/камуфляж.
- HUD/action progress, VisualLOD/PerformanceLOD, debug draw.
- Шаги слышны AI на 25 м; LOD не отключает логику; debug draw не в билде.

**PASS:** визуал/звук соответствует состоянию; шаги влияют на AI; LOD не ломает логику; debug-рисование отключено в билде.

### Э13. Интеграция и регрессия

**Проверить:**
- 1v1, 4v4, 10v10, player squad vs AI, гражданские, death loop, перезарядка под огнём, гранаты/РПГ, wipe squad.
- Повторно: 96 тестов + smoke + baseline Э0.
- Обновить `UnitMechanics_Audit.md` и таблицу результатов.

**PASS:** новых ошибок нет; P0/P1 закрыты; оставшиеся gap'ы задокументированы.

---

## 6. Приоритеты фиксов

- **P0:** краш/NRE, не спавнится, нет движения/огня/урона, life gates в release, взрывы без урона — чинить сразу в этапе.
- **P1:** сломана ключевая механика (зрение, цель, перезарядка, здоровье, AI, пробуждение) — чинить в этапе.
- **P2:** частично/нестабильно/edge case — чинить, если правка локальная.
- **P3:** визуал/звук/полировка — в бэклог.
- **Отсутствующая фича** (ближний бой, подавление, типы патронов, HP техники) — отдельное решение, не добавлять автоматически.

---

## 7. Артефакты

- `Assets/_Docs/UnitMechanics_Audit.md` — обновить фактический статус механик.
- `Assets/_Docs/UnitMechanics_Audit_Results_2026-11-29.md` — таблица сценариев, фактов, дефектов и фиксов.
- `Assets/Screenshots/Audit/` — скриншоты доказательств.
- `Logs/Runtime/Infantry_*`, `Logs/Baseline` — логи.
- Итоговая таблица: `PASS / FAIL / FIXED / KNOWN GAP` по каждому блоку.

---

## 8. Открытые решения

1. **Удалённые механики:** `AutoFireWhenAimed`, `ArmRecoil`, `MalfunctionController`, `WeaponBalance`, `RecoilPlay` — считать намеренным сокращением и не восстанавливать? Если нет — вернуть в Э5.
2. **Точка возврата:** решено (2026-11-30) — коммиты и ветки не создаём, работаем поверх текущего WIP.
3. **Объём «чинить всё»:** только сломанное в существующих механиках; новые фичи — отдельно.
4. **Life gate:** добавлять `UnitLifeGate` на префаб (рекомендуется) или гарантировать в спавнере?
5. **Пробуждение:** автоматически поднимать после стабилизации или оставить «стабилизированный спит» до переноски?
6. **Взрывы:** делать полноценные Fragment/Explosive-ветки травм или временно использовать Blunt-прокси?

---

## 9. Порядок старта

1. Э0 — batchmode-прогон тестов, снять baseline, подтвердить дефекты из раздела 1.
2. Э1–Э2 — спавн/роли/life gates и движение.
3. Э3–Э5 — позы, восприятие, стрельба.
4. Э6–Э8 — здоровье, медицина, взрывы.
5. Э9–Э11 — инвентарь, AI, UI.
6. Э12–Э13 — презентация, интеграция, регрессия.

После каждого этапа: краткий отчёт `PASS/FAIL`, список фиксов, повторный прогон затронутых тестов.
