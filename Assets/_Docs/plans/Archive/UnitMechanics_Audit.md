# Юнит — полный аудит механик (что реально работает НА юните)

> Источник: `Assets/Prefabs/Characters/Unit.prefab` (97 MonoBehaviour, 82 скрипта опознано по GUID) + `Assets/_Scripts/Unit/**` (559 файлов) + связанные `Health / Shooting / Inventory`, которые выполняются на юните.
> Назначение файла: поштучно отключать/включать механики и проверять одну за другой. Формат — чеклист `[ ]`.
> Как отключать: у MonoBehaviour — снять галку `Enabled` на префабе/инстансе или `GetComponent<X>().enabled = false`. У `static/Math/*Types/*Contract` — отключить НЕЛЬЗЯ (чистая математика, вызывается другими), отключается вызывающий контроллер.

---

## БЛОК 1. Ходьба / движение / навигация (ядро, включать первым)

| # | Механика | Скрипт(ы) | Что делает (1 строка) | Как отключить | Что сломается |
|---|----------|-----------|----------------------|---------------|---------------|
| 1.1 | [ ] Nav-драйвер | `Unit/UnitNavLocomotionDriver.cs` — НА ПРЕФАБЕ | Исполнитель всех приказов идти: `NavMeshAgent`, скорости `Walk 1.19 / Run 4.43 / Sprint 4.8`, `stoppingDistance 0.05`, ручной разворот `RotateSpeed 6` | `enabled=false` | Юнит не ходит вообще, ни по приказам, ни по AI |
| 1.2 | [ ] Ввод кликом (ПКМ) | `Unit/UnitClickToMove.cs` — НА ПРЕФАБЕ | ПКМ=Walk (коммит 0.12с), дабл-ПКМ=Run, `F`=HardStop, сэмпл `NavMesh.SamplePosition r=2м` | `enabled=false` | Игрок не может водить мышью; AI/маршруты (`RtsUnitMember`) продолжают работать |
| 1.3 | [ ] Маршруты/очередь/вейпоинты | `Unit/RtsUnitMember.cs` — НА ПРЕФАБЕ | Очередь `QueuedCommand`, `IssueMoveOrder / EnqueueWaypoint / HardStop`, facing-стрелки, wait-группы, сглаживание углов `r=2.5м` | `enabled=false` | Нет маршрутов, формаций, якорных приказов (граната/РПГ на сегменте), facing-стрелок |
| 1.4 | [ ] AI-приказ Walk | `Unit/AI/Tactical/UnitNavMoveCommand.cs` — НА ПРЕФАБЕ | Тактический AI ходит ТОЛЬКО `Walk` через `IssueNavOrder` | `enabled=false` или не выдавать AI-команды | AI стоит на месте (игрок ходит) |
| 1.5 | [ ] AI-мозг состояний | `Unit/AI/Tactical/UnitAIController.cs` — НА ПРЕФАБЕ | Состояния `Idle/Defense/Attack/Search/Retreat/Flee` → `Hold/Engage`, таблица переходов | `enabled=false` | AI-юнит «овощ»: зрение/стрельба остаются, но решений нет |
| 1.6 | [ ] Стамина | `Unit/UnitStamina.cs` — НА ПРЕФАБЕ | Усталость → принудительный `Walk`, блок спринта | `enabled=false` | Бесконечный спринт |
| 1.7 | [ ] Синх стойки с NavMesh | `Unit/UnitNavMeshStanceSync.cs` — НЕ на базовом префабе, ищи на инстансах | Режет скорость в Crouch/Prone, форсит Walk при смене стойки | Убрать компонент | Crouch бегает как Standing |
| 1.8 | [ ] Менеджеры движения (вне юнита, не отключать на юните) | `Unit/Navigation/*`, `Unit/AI/Tactical/Movement/Tactical*`, `TacticalNavigationExecutor`, `UnitFormationLayoutUtility`, `RtsUnitSelectionManager` | Планировщики cover-to-cover, urban, exposure, формации | Отключаются глобально, не на юните | — |

**Порядок проверки:** 1.1 → 1.2 → 1.3 → 1.6 → 1.4/1.5.

---

## БЛОК 2. Стойки / позы тела / Busy (гейты для всего)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 2.1 | [ ] Стойки | `Unit/UnitAnimatorStance.cs` — НА ПРЕФАБЕ + `Unit/LocomotionStance.cs` (`Standing/Crouch/Prone`), `Unit/LocomotionProneFeature.cs` (флаг) | Смена роста/скорости/заметности; `Z`=лечь (только если флаг `Enabled`) | `UnitAnimatorStance.enabled=false` = freeze стойки |
| 2.2 | [ ] Busy-гейт | `Unit/UnitBusyState.cs` — НА ПРЕФАБЕ (`StanceTransition/Reload/Throw/RocketLauncher/SelfStabilization/StabilizeOther/Dragging/Carrying`) | Единый запрет стрельбы/ходьбы на время действий | Не отключать (сломает всё); для теста можно форсить `Clear` |
| 2.3 | [ ] Готовность рук | `Unit/UnitWeaponReadyHandsLayer.cs` — НА ПРЕФАБЕ | `PreAim` запрещает огонь; позы `LowReady/HighReady/Aim` | `enabled=false` = огонь из любой позы (читерный тест) |
| 2.4 | [ ] Ближний сброс готовности | `Unit/UnitProximityReadyController.cs` — вне префаба | Снимает ready в упор/свои рядом | Убрать компонент |
| 2.5 | [ ] Поза оружия/руки | `Inventory/UnitEquippedWeaponPose.cs`, `WeaponPoseCommit`, `WeaponGripResolver`, `AnimatorHandIk.cs` — НА ПРЕФАБЕ | Позиции `Hand_R`, IK левой руки на цевье, бленды `PoseBlend/ReadyBlend` | `UnitEquippedWeaponPose.enabled=false` = T-поза/руки мимо оружия (только визуал) |
| 2.6 | [ ] Позвоночник/наклоны | `Unit/UnitSpineHorizontalAim.cs`, `Unit/UnitSpineLean.cs`, `AI/Tactical/Cover/UnitSpineLeanExecutor.cs` — НА ПРЕФАБЕ | Доворот корпуса на цель, выглядывания из укрытий | По одному `enabled=false` |

---

## БЛОК 3. Зрение / слух / восприятие / выбор цели (включать вторым)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 3.1 | [ ] Глаз/сканер | `Unit/Vision/UnitVision.cs` + `UnitVisionProfile.cs` + `VisionScanScheduler/VisionRayBudget/VisionLosCache` — НА ПРЕФАБЕ | Скан 0.25–0.45с, глаз 150м/120°, оптика 150–300м/8° (только в `Aiming`), LOS-лестница 4 луча | `UnitVision.enabled=false` = слепой (не видит никого, не стреляет сам) |
| 3.2 | [ ] Накопление обнаружения | `Unit/Vision/DetectionProcessor.cs` — НА ПРЕФАБЕ | Пороги 0.25/0.20, потеря 2.5с, память 30с, звук 3с, шаринг 8с | `enabled=false` = мгновенная слепота после `UnitVision` |
| 3.3 | [ ] Память/звук/доклады | `Unit/Vision/UnitPerception.cs` (+ `WorldSoundHub`, `WorldAllyReportHub` — глобальные) — НА ПРЕФАБЕ | Три списка: вижу / слышу / доложили. Звук: выстрел 300м, взрыв 500м, шаги 25м | `UnitPerception.enabled=false` = только прямой визуал |
| 3.4 | [ ] Выбор цели | `Unit/Vision/TargetSelector.cs` — НА ПРЕФАБЕ | Скоринг `дистанция+угроза+подход оружия`, гистерезис, запрет стрельбы через своих (сфера 0.35м) | `enabled=false` = цель не выбирается (огонь невозможен) |
| 3.5 | [ ] Решение об огне | `Unit/Vision/EngagementDecisionController.cs` — НА ПРЕФАБЕ | `None/Ignore/Track/Aim/Fire`; огонь только `LOS+доводка+соосность` | `enabled=false` = никогда не решает `Fire` |
| 3.6 | [ ] ROE/право огня | `Unit/AI/Force/UseOfForceEvaluator.cs`, `ImmediateThreatSource.cs` — НА ПРЕФАБЕ (2-й) | `SelfDefense` требует угрозы, остальные — `HostileOnly`, `NoFriendlyFire` | `ImmediateThreatSource.enabled=false` = только базовый ROE |
| 3.7 | [ ] Математика (не отключается) | `DetectionQualityMath`, `VisionSteppedExposure` (`Crouch 0.6/Prone 0.35`), `TargetSelectionMath`, `EngagementDecisionMath`, `VisionGeometry` | Кривые дистанции/FOV, экспозиция стоек | Настраиваются полями, не галкой |
| 3.8 | [ ] НЕТУ (проверено) | дым НЕ блокирует LOS, ночи/погоды/маскировки нет, звук не дает стрелять, вспомненный враг ≠ цель | — | Добавлять с нуля |

**Порядок проверки:** 3.1 (видит?) → 3.2 (держит контакт?) → 3.3 (реагирует на звук?) → 3.4 (выбирает ближайшего?) → 3.5 (решает Fire?) → 3.6.

---

## БЛОК 4. Стрельба / оружие (26 скриптов, включать третьим)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 4.1 | [ ] Состояние оружия | `Shooting/UnitWeaponRuntime.cs` — НА ПРЕФАБЕ | Патронник+магазин, режимы `Semi/Burst3/FullAuto`, каденс RPM, `NextAllowedShotTime` | `enabled=false` = нет выстрелов вообще |
| 4.2 | [ ] Гейты выстрела | `Shooting/UnitWeaponFireController.cs` — НА ПРЕФАБЕ | Цепочка: сознание→поза→Busy→перезарядка→цель→доводка→соосность 3–18°→линия огня | `enabled=false` = тишина |
| 4.3 | [ ] Попадания | `Shooting/UnitWeaponHitscanShooting.cs` + `Shooting/DamageableTarget.cs` — ОБА НА ПРЕФАБЕ | Луч до 500м, упреждение `LeadFactor=1`, конус 0.04–12°, `falloff` (0 на x2 дистанции), множители зон тела, конечности сквозные | `Hitscan.enabled=false` = холостые (VFX/звук без луча) |
| 4.4 | [ ] Доводка прицела | `Shooting/UnitWeaponAimProgressController.cs` + `UnitWeaponAutoFireWhenAimed` — НА ПРЕФАБЕ | `AimTime ~0.28с × профиль дистанции`, `FullAim 1.0 / Quick 0.68 / Snap 0.35` | `AutoFireWhenAimed.enabled=false` = целится, но не стреляет сам |
| 4.5 | [ ] Перезарядка | `Shooting/UnitWeaponReloadController.cs` + `UnitMagazineLoadingController` — НА ПРЕФАБЕ | АК-перезарядка с затвором vs М4 с задержкой, болтовки вручную, дробь по 1, лента ~6с, авторелоад каждые 0.35с | `ReloadController.enabled=false` = один магазин на жизнь |
| 4.6 | [ ] Клины/износ | `Shooting/UnitWeaponMalfunctionController.cs` — НА ПРЕФАБЕ | `Wear/Fouling/JamRisk`, `IsTerminallyBroken` блочит экипировку | `enabled=false` = оружие вечное |
| 4.7 | [ ] Дисциплина огня | `Shooting/UnitWeaponFireDisciplineController.cs` — НА ПРЕФАБЕ | `Эконом/Точный/Подавляющий`: длина очередей 3–8, паузы 0.12–0.45с | `enabled=false` = всегда базовый режим оружия |
| 4.8 | [ ] Отдача | `Shooting/UnitWeaponRecoil/RecoilController/ArmRecoil` + `WeaponVisualRecoilApplicator` — НА ПРЕФАБЕ | Смещение конуса + визуальный откат + руки | `RecoilController.enabled=false` = лазерная точность (тест) |
| 4.9 | [ ] Вспышка/звук/гильзы/попадания-VFX | `UnitWeaponMuzzleVfx / FireAudio / ShellEjection / ParticleShellEjection / BoltCycleVisual / BulletFlightVfx / ImpactVfx` — НА ПРЕФАБЕ | Только презентация + `SuppressedFireVolume x0.35` у глушителя | Отключать по одному для перфа-теста |
| 4.10 | [ ] Прицеливание-вал | `Inventory/UnitWeaponAiming.cs`, `WeaponAimVisualBarrelSpinFlush` — НА ПРЕФАБЕ | Поворот ствола/тушки на точку прицела | `enabled=false` = ствол не следит (луч всё равно летит в цель) |
| 4.11 | [ ] НЕТУ (проверено) | Подавляющего дебаффа нет, слепой огонь невозможен (кроме Snap 0.35), смены патронов АП/трассер нет, ближнего боя нет | — | Добавлять |

---

## БЛОК 5. Гранаты (ручные)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 5.1 | [ ] Бросок | `Unit/UnitGrenadeThrowController.cs` — НА ПРЕФАБЕ + `GrenadeProjectile.cs` + `GrenadeThrowData.cs` + `GrenadeRouteOrder.cs` | `Frag/Smoke/Flash` из сумки, фазы `Aiming→Animating (Busy=Throw)`, дуга 5–35м, запал 3.5с, дым 32+10с, маркер `GrenadeAimMarkerController` | `ThrowController.enabled=false` = нет бросков (ни вручную `G`, ни с маршрута) |
| 5.2 | [ ] ВНИМАНИЕ — урона нет | `Detonate()` = только VFX+звук+`WorldSoundHub`. `OverlapSphere/ApplyDamage` в файле отсутствуют (проверено) | — | Чинить первым в P0 |

---

## БЛОК 6. РПГ / одноразки

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 6.1 | [ ] Приказ H | `Unit/RocketLaunchers/UnitRocketLauncherOrderController.cs` — НА ПРЕФАБЕ (`Busy=RocketLauncher`) | Доводка 2.3с (РПГ) / 2.0с (одноразка), конус 0.95°/1.2° | `enabled=false` = клавиша H мертва |
| 6.2 | [ ] РПГ-7 / одноразка | `UnitRpg7LauncherHandler.cs` / `UnitDisposableLauncherHandler.cs` + `RocketProjectile.cs` + `RocketBallistics.cs` — НА ПРЕФАБЕ | 115/130 м/с, гравитация 9.81, жизнь 12с, VFX x2.15, выброс трубы импульсом | По одному `enabled=false` |
| 6.3 | [ ] ВНИМАНИЕ — урона нет | `Detonate()` = VFX+звук, полей `damage/radius` в `RocketLauncherData` нет (проверено) | — | Чинить в P0 вместе с 5.2 |

---

## БЛОК 7. Здоровье / ранения / броня / лечение (включать четвертым)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 7.1 | [ ] Список травм (HP нет) | `Health/UnitHealth.cs` — НА ПРЕФАБЕ | `List<InjuryUiEntry>`, статусы `wounded/seriously/critical/dead`, прогноз секунд до смерти | `enabled=false` = бессмертный (урон не копится) |
| 7.2 | [ ] Таблица ран | `Health/InjuryRollTable.cs` + `InjuryResolver.cs` — НА ПРЕФАБЕ (2-й) | Ролл по зоне: голова `head_wound/concussion`, шея `neck_bleeding`…, тупой урон от тарана | `InjuryResolver.enabled=false` = попадания без травм |
| 7.3 | [ ] Кровотечение/смерть | `Health/UnitHealthDeteriorationController.cs` + `InjuryDeteriorationTable.cs` — НЕТ на базовом префабе, ищи на инстансах/сцене | Тик 1с, сумма ≥100 = смерть, в бессознании x1.35 | Убрать компонент = раны не прогрессируют |
| 7.4 | [ ] Самопомощь | `Health/UnitSelfStabilizationController.cs` — НЕТ на базовом префабе | Автостарт если сознательный + IFAK оплачивает худшую рану; сессии `0.92с + N×2.79с`, поза Crouch, `Busy` | Убрать компонент = нет самолечения |
| 7.5 | [ ] Помощь другому | `Health/UnitStabilizeOtherController.cs` — НЕТ на базовом префабе | Подход 45с + те же циклы, аптечка жертвы → своя; класс медика не нужен | Убрать компонент = нет помощи |
| 7.6 | [ ] Бронежилет | `Health/UnitArmor.cs` — НА ПРЕФАБЕ (`Light/Chest55% / Heavy/Chest70%+Abdomen60%`, прочность 36) | `Blocked`=0 урона, в обоих исходах −прочность (`x2.5` vs снайпер) | `enabled=false` = голая пехота |
| 7.7 | [ ] Шлем | `Inventory/UnitHeadEquipment.cs` — НА ПРЕФАБЕ + `Health/HelmetCombatDesign.cs` (шанс 18–55%, vs снайпер x0.3, без прочности) | Один ролл на голову | Снять шлем в инвентаре = 0% |
| 7.8 | [ ] Бессознание | `Unit/UnitConsciousness.cs` + `UnitConsciousnessRules.cs` — НА ПРЕФАБЕ | Мгновенный нокаут по списку ключей или `priority≤15`, отложенный 8–20с при ≥3 ранах; `IsTargetable=IsConscious` | `Consciousness.enabled=false` = всегда в сознании до смерти |
| 7.9 | [ ] Рэгдолл/поза лежачего | `Unit/UnitRagdollController.cs`, `UnitStabilizedUnconsciousPoseController` — НА ПРЕФАБЕ | Падение/лежание, `IsTargetable=false` для AI | `Ragdoll.enabled=false` = тест без физики падения |
| 7.10 | [ ] Переноска/оттаскивание | `Unit/UnitFiremanCarryController.cs` (ищи: может быть на инстансах), `UnitFallenDragController` + `VictimFollower` + `DeferredRunner` — НА ПРЕФАБЕ (drag) | `Busy=Carrying/Dragging`, посадка в технику проверяет `IsCarryingFallen` | `DragController.enabled=false` = нет эвакуации с поля |
| 7.11 | [ ] Зоны попаданий | `Unit/UnitBodyHitZone.cs` + `Shooting/DamageableTarget.cs` — НА ПРЕФАБЕ | 9 зон + множители, игнор себя, дедуп частей | Не отключать |
| 7.12 | [ ] ВНИМАНИЕ — дыры | Пробуждения нет (`WakeUp` никто не зовет), тип урона всегда Bullet, перелом = тот же флаг стабилизации, перевязок/морфина/шин нет | — | Чинить в P0/P2 |

---

## БЛОК 8. Инвентарь / снаряжение / моды / лут

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 8.1 | [ ] Сумка+слоты | `Inventory/CharacterInventory.cs` — НА ПРЕФАБЕ | 3 слота (`MainHand-оружие / Head-шлем / Back-рюкзак`) + `BagItems`, вес 12→30/45кг, `DropExcess` при снятии рюкзака | `enabled=false` = нет подбора/смены вообще |
| 8.2 | [ ] Оружие в руках | `Inventory/UnitEquipment.cs` (+ `WeaponEquipUtility`) — НА ПРЕФАБЕ | Префаб в `m_RightHand`, блок если `IsTerminallyBroken` | `enabled=false` = без визуала оружия |
| 8.3 | [ ] Шлем/рюкзак визуал | `UnitHeadEquipment / UnitBackEquipment` — НА ПРЕФАБЕ | Якоря `Head` / `Spine_02`, скрытие в машине | По одному |
| 8.4 | [ ] Моды оружия | `Inventory/ItemModificationUtility` + `Modification/WeaponAttachmentSlotPolicy` + `WeaponOpticSlotUtility` + `WeaponLaserSlotUtility` | Слоты `Muzzle/UnderBarrel/Rail×3/Optic/Stock/SideRail`, глушитель x0.35 громкости, оптика 150–300м | Тест: снять все аттачи в `WeaponRuntimeState.EquippedAttachments` |
| 8.5 | [ ] Подбор с земли | `Inventory/WorldPickupItem.cs` + `InventoryPickupZone.cs` — 2-й НА ПРЕФАБЕ | Триггер на юните, `Destroy` при взятии, правки модов на земле пишутся назад | `PickupZone.enabled=false` = нет лута |
| 8.6 | [ ] Обмен/багажник/труп | `Inventory/InventoryExchangeController.cs` (менеджер) | Подмена панели «земля» инвентарем партнера/машины; труп = тот же обмен | Отключить в UI |
| 8.7 | [ ] НЕТУ | Второго ствола, разгрузки, слотов гранат/аптечек нет; броня не лутается; `BackpackCapacity` — заглушка | — | Добавлять |

---

## БЛОК 9. Тактический AI (тонкая настройка, включать последним)

| # | Механика | Скрипт(ы) | Что делает | Как отключить |
|---|----------|-----------|------------|---------------|
| 9.1 | [ ] Укрытия | `AI/Tactical/Cover/TacticalCoverSolver.cs` + `EmergencyCoverSolver` + `CoverScoreMath/PeekSolver/OccupancyBoard` | `Stay/Reposition`, скоринг `Защита+Обзор−Дорога`, резервация, выглядывания | `InfantryTacticalProfile.UseCover=false` или `TacticalCoverSolver.enabled=false` |
| 9.2 | [ ] Зоны/позиции | `AI/Tactical/ZonePosition/ZonePositionSolver.cs` + `ZoneReservationBoard` + `World/Baked*Source` | `Wall/Edge/Opening/Window/Corner`, read-only геометрия | `ZoneTacticalIntegrationDriver.enabled=false` |
| 9.3 | [ ] Направления угроз | `AI/Tactical/ThreatDirection/ThreatDirectionController.cs` + `Estimator/Facing/Reorientation/Reposition` | Компас 8 октантов, `Visual>Sound>Report`, разворот по сектору (не двигает, не целится) | `ThreatDirectionController.enabled=false` |
| 9.4 | [ ] Готовность | `AI/Tactical/Readiness/ReadinessController.cs` + `Vision/CombatReadinessController` | `Patrol→Low→High→PreAim→Aim`, распад по времени, ранги меняют длительности, усталость рук → `AimTime/Recoil` | `ReadinessController.enabled=false` = всегда `HighReady` (тест) |
| 9.5 | [ ] Группы | `AI/Tactical/Group/*` (`Contract/Board/Cohesion/Bias/Distribution`, `UnitTacticalGroupMember`) | Лидер/ведомые, `Column/Line/Wedge`, дистанции 2.5м×0.7/1/1.5 — только интент, не движение | Убрать `UnitTacticalGroupMember` |
| 9.6 | [ ] Поиск | `AI/Tactical/UnitAISearchPlanner/Area/Session/Candidate` | 2.0: от `LastKnown/звук/доклад` + `NavMeshReachability`, память не пишет | Не выдавать `Search` |
| 9.7 | [ ] Под огнем/ранение | `AI/Tactical/Wound/*`, `Movement/TacticalUnderFire*` | `Replan/EmergencyCover`, read-only давление (не точность!) | `TacticalUnderFireTicker.enabled=false` |
| 9.8 | [ ] НЕТУ | Фланги, авто-отступление, паника/мораль, подавление как дебафф, роли штурм/поддержка | `EscapeScore` всегда 0, `Suppress` never returned | Добавлять |

---

## БЛОК 10. Управление игроком (не на юните, а вокруг него)

- `Unit/RtsUnitSelectionManager.cs` — выделение (ЛКМ/Ctrl/рамка 12px), приказы (ПКМ deferred Walk, дабл Run, Shift очередь, F стоп, G/H/Q/E/Ctrl+E/Z/C/T/R/B/V/X/цифры, F1–F3 wait-группы, U высадка), `IsPlayerSelectable=только Player`.
- `UI/ActionPanelController.cs:415` — кнопки панели (`Граната/РПГ/Небоевой/Боевой/Присед/Зарядка/Перезарядка/Прицел/Реж.огня/Наведение/Построение/Инвентарь/Турель/Высадка/Погрузка/Скорость`).
- `UI/RouteInteractionMenuAction + Controller` — меню сегмента маршрута.
- `UI/TacticalPauseController + GamePauseState` — `Space`, `timeScale=0`.
- `AI/Tactical/Command/GameCommandService + GameCommandInput` — дебаг-приказы `Defense/Attack/Search/Retreat/Flee/Cancel` (таргет всегда null).
- Отключение для изоляции: `RtsUnitSelectionManager.enabled=false` = юнит только под AI.

---

## БЛОК 11. Анимация / звук / HUD / LOD / perf (отключать для чистого теста логики)

| # | Механика | Скрипт(ы) | Отключение |
|---|----------|-----------|------------|
| 11.1 | [ ] Режимы аниматора | `UnitAnimatorWeaponMode` — НА ПРЕФАБЕ | `enabled=false` |
| 11.2 | [ ] Шаги/поверхности | `UnitFootsteps + FootstepSurfaceRule` — НА ПРЕФАБЕ (шаги слышно на 25м!) | `enabled=false` = бесшумный (влияет на AI!) |
| 11.3 | [ ] Бряцание | `UnitGearRattleAudio` — НА ПРЕФАБЕ | `enabled=false` |
| 11.4 | [ ] Кобура на спине | `UnitBackWeaponHolsterVisuals` — НА ПРЕФАБЕ | `enabled=false` (визуал) |
| 11.5 | [ ] Внешность/камуфляж | `UnitCharacterAppearance/HeadAppearance/BodyDecorations/InventoryBodyDecorations/CharacterMaterialAppearance`, `UnitCamouflagePattern` (на детекцию НЕ влияет!) | По одному |
| 11.6 | [ ] HUD мира | `UnitWorldCombatHud`, `UnitWorldActionProgressBar` — НА ПРЕФАБЕ | `enabled=false` |
| 11.7 | [ ] LOD/Perf | `VisualLod/UnitVisualLod`, `Unit/PerformanceLod/*`, `Unit/Presentation/*`, `Unit/Hud/*`, `Unit/Navigation/*Policy`, `AIScheduler` | Для изоляции логики: `PerformanceLOD.enabled=false`, `AIScheduler` в `Immediate` |
| 11.8 | [ ] Дебаг-рисование | `CoverCandidateDebugDraw`, `TacticalMovementDebugDraw`, `FacingArrowDebug`, `DestinationMarker`, `RouteMovementDebug` | Выключить в билде |

---

## БЛОК 12. Техника (с точки зрения юнита)

- Посадка/высадка: `RtsUnitSelectionManager.Vehicle.cs` (`Board/BoardGunner/LoadWounded/DisembarkAll/ToggleTurret/Engine/SpeedCeiling`), `Unit/UnitVehicleBlockResolver.cs`.
- Стрельба из десанта/наводчик: `Vehicle/Turret/VehicleTurretGunnerBridge` (+ `Aim/Reload/BeltFeed/GrenadeFiring`) — биндит `UnitWeaponRuntime` юнита.
- Таран: `Unit/UnitVehicleImpactReceiver.cs` → `InjuryResolver.TryApplyBluntInjury` + отброс по NavMesh.
- Пассажирское зрение: `VisionSourceKind.Passenger/Turret`.
- НЕТУ: HP/брони/уничтожения техники, урона взрывов по технике.

---

## Рекомендуемый порядок изоляции (включай по одному)

1. `1.1 NavDriver` + `2.1 стойки` — ходит? меняет стойку?
2. `1.3 маршруты` — очередь/стрелки/wait работают?
3. `11.1–11.4` ВЫКЛ (чистый лог без анима/звука) → `3.1 глаз` — видит манекен на 50/100/150м?
4. `3.4 выбор` + `3.5 решение` — выбирает ближайшего? решает Fire?
5. `4.1 runtime` + `4.3 hitscan` (остальные VFX ВЫКЛ) — попадает? урон есть?
6. `4.4 доводка` ВКЛ — время доводки ок?
7. `4.5 перезарядка` ВКЛ → `4.6 клины` ВКЛ → `4.8 отдача` ВКЛ.
8. `7.1 травмы` + `7.2 таблица` — какие раны выпадают по зонам?
9. `7.3 кровотечение` ВКЛ — время до смерти сходится с таблицей?
10. `7.4 самопомощь` → `7.5 помощь` → `7.8 бессознание` → `7.10 перенос`.
11. `7.6 броня` → `7.7 шлем` — % блока сходится?
12. `5.1 гранаты` → `6.1 РПГ` (помня что урона нет — только механика броска/полета).
13. `9.1 укрытия` → `9.4 готовность` → `9.3 угрозы` → `9.5 группы` → `9.6 поиск`.
14. `8.1 инвентарь` → `8.4 моды` → `8.5 подбор`.

## Быстрые пресеты для теста

- «Болванчик»: всё ВЫКЛ кроме 1.1 + 7.1 + 7.2 — ходит и получает раны, ничего сам не делает.
- «Тир»: 3.1–3.5 ВКЛ + 4.1–4.4 ВКЛ, остальное ВЫКЛ — проверка видят/стреляют/попадают без лишнего.
- «Медицина»: 7.1–7.10 ВКЛ, стрельба ВЫКЛ — проверка ран/лечения/переноски.
- «Тактика»: 1.4+1.5+9.1–9.6 ВКЛ, игрок ВЫКЛ (`SelectionManager.enabled=false`) — чистый AI.

---

## Итог аудита Unit (2026-12-01)

| Этап | Статус | Итог |
|---|---|---|
| Э0 preflight/baseline | PASS | batchmode, baseline |
| Э1 роли/scene/life gates | PASS | player/AI/neutral, life gates |
| Э2 движение | PASS | move/formation/wait/facing/HardStop |
| Э3 стойки/анимации/IK | PASS | stances, aim split, grip IK |
| Э4 обнаружение/цели/ROE | PASS | LOS/FOV, acquire/loss, own-side |
| Э5 стрельба | PASS | 15/15 probe, body zones |
| Э6 урон/броня/раны/сознание | PASS | damage source, delayed KO 8–20 s, 93 EditMode |
| Э7 медицина/стабилизация/перевязка | PASS | IFAK, unconscious after stabilize |
| Э8 гранаты/РПГ | KNOWN GAP P0 | нет урона взрыва/радиуса/falloff |
| Э9 инвентарь/снаряжение | AUDIT ONLY | UI/exchange/24-unit prep не проверены |
| Э10 тактический AI | AUDIT ONLY | без команды AI остаётся Idle; команды Attack/Defense/Search/Flee работают |
| Э11 управление/UI/HUD/аудио | PASS | selection/action panel/mission prep/pause/HUD/audio; hover fallback исправлен |
| Э12 анимации/звук/LOD/perf | PASS | 25 AI units, LOD registered; visual/audio transitions не снимались |
| Э13 итоговая регрессия | PASS | 11/11 PlayMode, 93/93 EditMode; 1v1/4v4/10v10/20 neutral |

### Оставшиеся P0/P1
- P0: explosion damage для гранат/РПГ (Э8).
- P1: E9 UI/exchange/24-unit mission prep; E10 автономный AI без команды; 3 отсутствующих body-zone collider из Э6.
- P2: визуальные smoke-проверки, LOD jumps, фактический attach/detach модов.

### Артефакты
- `Assets/_Docs/UnitMechanics_Audit_Results_2026-11-29.md` - детальные результаты и логи.
- `Logs/Audit/*` - probe и финальные regression-логи.