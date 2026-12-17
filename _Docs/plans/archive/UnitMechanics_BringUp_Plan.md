# Порядок отключения/включения механик юнита (bring-up план)

> Цель: от состояния «почти всё выключено» включать по одному куску и проверять. Минимум поломок.
> Золотое правило: **только `Enabled=false`, никогда `Remove Component`**. Код везде делает `GetComponent` и терпит `disabled`, но не терпит отсутствующий компонент (будет `null` → часть проверок упадет).

Источник: `Assets/Prefabs/Characters/Unit.prefab`, разбор в `UnitMechanics_Audit.md`.

---

## Как отключать технически (чтобы не сломать)

1. Сделай **Prefab Variant** `Unit_BringUp` от `Unit.prefab` — все опыты только на нем.
2. Отключай **галкой на компоненте** (Inspector → снять `Enabled`), не удалением.
3. Внешние менеджеры сцены (не на юните) отключать отдельно, они общие:
   - `RtsUnitSelectionManager` (выделение/приказы игрока)
   - `GameCommandService/GameCommandInput` (дебаг-приказы AI)
   - `WorldSoundHub/WorldAllyReportHub/CombatEventHub` — НЕ трогать, это шина.
4. Дата-компоненты **НЕ выключать никогда** (в них нет Update, они только данные):
   - `UnitTeam`, `UnitBodyHitZone`, `RtsRouteState`, `CharacterInventory` (как хранилище),
     `UnitWeaponRuntime` (как состояние оружия — выключаешь только если хочешь «без оружия»),
     `UnitHealth/UnitArmor` (как данные — `enabled=false` = бессмертие, это ок для ранних этапов),
     `UnitIndividualTraits/UnitCombatStats/RankDefinition` (пассивные данные).
5. После каждого этапа: `Console` чистый? `Play` 30 сек, 1 юнит на ровной сцене, без врагов → потом с 1 врагом-манекеном.

---

## ЭТАП 0. «Болванчик» — всё выключено (стартовая точка)

**Оставить ВКЛ (минимум):** `Transform/NavMeshAgent/Collider/Animator/Renderer`, `UnitTeam`, `UnitBodyHitZone`, `RtsRouteState`, внешность (`CharacterAppearance*`), `UnitVisualLod`.

**Выключить ВСЁ остальное (галкой):**
- Движение: `UnitNavLocomotionDriver`, `UnitClickToMove`, `RtsUnitMember`, `UnitNavMoveCommand`, `UnitAnimatorStance`, `UnitStamina`, `UnitNavMeshStanceSync`
- Мозг: `UnitAIController`, `ImmediateThreatSource`
- Зрение/бой: `UnitVision`, `DetectionProcessor`, `UnitPerception`, `TargetSelector`, `EngagementDecisionController`, `UnitWeaponRuntime`, `UnitWeaponFireController`, `UnitWeaponHitscanShooting`, `UnitWeaponAimProgressController`, `UnitWeaponAutoFireWhenAimed`, `UnitWeaponReloadController`, `UnitMagazineLoadingController`, `UnitWeaponMalfunctionController`, `UnitWeaponFireDisciplineController`, `*Recoil*`, `*MuzzleVfx/FireAudio/ShellEjection/ImpactVfx/BulletFlightVfx/BoltCycleVisual`
- Руки/позвонки: `UnitWeaponReadyHandsLayer`, `UnitEquippedWeaponPose(+Commit)`, `WeaponGripResolver`, `AnimatorHandIk`, `UnitSpineHorizontalAim`, `UnitSpineLean`, `UnitSpineLeanExecutor`, `UnitWeaponAiming`
- Здоровье/логика: `UnitConsciousness`, `ConsciousnessRules`, `UnitHealthDeteriorationController`, `UnitSelfStabilizationController`, `UnitStabilizeOtherController`, `UnitRagdollController`, `StabilizedUnconsciousPoseController`, `UnitFallenDragController(+VictimFollower)`, `UnitFiremanCarryController`, `InjuryResolver` (выкл = раны не падают), `UnitVehicleImpactReceiver`
- Гранаты/РПГ: `UnitGrenadeThrowController`, `UnitRocketLauncherOrderController`, `UnitRpg7LauncherHandler`, `UnitDisposableLauncherHandler`
- Инвентарь-актив: `UnitEquipment`, `UnitHeadEquipment`, `UnitBackEquipment`, `InventoryPickupZone`, `UnitBackWeaponHolsterVisuals`
- Презентация: `UnitAnimatorWeaponMode`, `UnitFootsteps`, `UnitGearRattleAudio`, `UnitWorldCombatHud`, `UnitWorldActionProgressBar`
- Тактика: `TacticalCoverSolver/EmergencyCoverSolver`, `ZoneTacticalIntegrationDriver`, `ThreatDirectionController`, `ReadinessController`, `CombatReadinessController`, `UnitTacticalGroupMember`, `TacticalUnderFireTicker`, `TacticalNavigationExecutor` (если есть на юните)
- Дебаг-рисование: `CoverCandidateDebugDraw`, `TacticalMovementDebugDraw`

**Проверка Этапа 0:** юнит стоит, не ходит, не смотрит, не стреляет, консоль чистая. Если падает ошибка — смотри какой `Update` остался включенным.

- [ ] Стоит, не двигается
- [ ] Консоль без ошибок 30 сек

---

## ЭТАП 1. Ходьба (ядро)

Включать строго по порядку, проверять после каждого:
1. [ ] `UnitNavLocomotionDriver` — должен стоять, но принимать заказы (пока некому давать → стоит). Ошибок нет?
2. [ ] `UnitAnimatorStance` — стойка переключается? (`Standing` по дефолту)
3. [ ] `UnitClickToMove` — ПКМ по земле → идет Walk? Дабл-ПКМ → бежит?
4. [ ] `UnitStamina` — долгий спринт → переходит в Walk? (если нет — ок, идем дальше)

Не включать: `RtsUnitMember` (маршруты), `UnitAIController`.

**Тест:** 3 точки ПКМ, стоп `F`. Скорости ок? Разворот 6 рад/с не дергается?

## ЭТАП 2. Маршруты игрока (RTS)

1. [ ] `RtsUnitMember` ВКЛ → `RtsUnitSelectionManager` ВКЛ в сцене
2. [ ] Очередь: `Shift+ПКМ` 3 точки → проходит все?
3. [ ] Wait-группы: `F1/F2/F3` — ждет/продолжает?
4. [ ] Facing-стрелки: держит взгляд по синей/зеленой?

Если маршрут дергается — смотри `corner smoothing r=2.5 / early-advance 0.2м` в `RtsUnitMember`, не трогай драйвер.

## ЭТАП 3. Сознание + получение урона (без смерти от кровотечения)

1. [ ] `UnitConsciousness + ConsciousnessRules` ВКЛ
2. [ ] `UnitHealth + InjuryResolver` ВКЛ (таблица ран работает?)
3. [ ] `UnitArmor` ВКЛ → проверь `% блока грудь 55/70%`, прочность 36
4. [ ] `UnitHeadEquipment` ВКЛ (шанс шлема)
5. [ ] `DamageableTarget` всегда был ВКЛ — постреляй по нему из дебага: раны падают по зонам?

`Deterioration/SelfStab/StabilizeOther/Ragdoll` — пока ВЫКЛ. Юнит должен получать раны, но не умирать от тика и не падать.

## ЭТАП 4. Зрение пассивное (видит, но не стреляет)

1. [ ] `UnitVision` ВКЛ — видит манекен на 50/100/150м? (оптика только в `Aiming`)
2. [ ] `DetectionProcessor` ВКЛ — держит контакт 2.5с после потери? память 30с?
3. [ ] `UnitPerception` ВКЛ — реагирует на выстрел 300м / шаги 25м? (только хинт, огня нет)
4. [ ] `UnitWeaponReadyHandsLayer + CombatReadinessController` ВКЛ — позы `Low/High/Aim` меняются?

Огонь запрещен: `FireController/AutoFire/Hitscan` — ВЫКЛ. Юнит смотрит/поворачивается, но молчит.

## ЭТАП 5. Огонь (минимальная цепочка)

Включать только вместе, по одному:
1. [ ] `UnitWeaponRuntime` ВКЛ (патронник+магазин есть?)
2. [ ] `TargetSelector` ВКЛ — выбирает ближайшего?
3. [ ] `EngagementDecisionController` ВКЛ — решает `Fire`?
4. [ ] `UnitWeaponAimProgressController` ВКЛ (доводка ~0.28с)
5. [ ] `UnitWeaponFireController + UnitWeaponHitscanShooting` ВКЛ — первые выстрелы
6. [ ] `UnitWeaponAutoFireWhenAimed` ВКЛ — сам открывает огонь?

VFX/звук (`Muzzle/FireAudio/Impact`) — пока ВЫКЛ, смотри только попадания в лог. Если мажет — смотри конус 0.04–12° и соосность 3–18°, не трогай остальное.

## ЭТАП 6. Перезарядка / клины / дисциплина / отдача

1. [ ] `UnitWeaponReloadController + MagazineLoadingController` — один магазин → перезаряжается? АК vs М4 поведение разное — так и должно быть
2. [ ] `FireDisciplineController` — очереди 3–8, паузы ок?
3. [ ] `MalfunctionController` — клины появляются? (для теста можно форсить `JamRisk=1`)
4. [ ] `*Recoil*` — кучность падает очередями? (выкл = лазер, это тестовый режим)
5. [ ] VFX/звук обратно ВКЛ по одному: `Muzzle → FireAudio → Impact → ShellEjection`

## ЭТАП 7. Кровотечение / лечение / перенос

1. [ ] `UnitHealthDeteriorationController` ВКЛ — тик 1с, смерть на 100? Время сходится (≈133с шея)?
2. [ ] `UnitRagdoll + StabilizedPose` ВКЛ — падает при нокауте?
3. [ ] `UnitSelfStabilizationController` ВКЛ — сам лечится если IFAK хватает? (сессии 0.92с + N×2.79с)
4. [ ] `UnitStabilizeOtherController` ВКЛ — лечит лежачего товарища?
5. [ ] `UnitFallenDragController + FiremanCarry` ВКЛ — тащит/несет? `Busy` ставится?

Помни дыру: **пробуждения нет** — стабилизированный останется лежать. Это не твоя ошибка настройки, это код. Фиксим отдельно.

## ЭТАП 8. Гранаты

- [ ] `UnitGrenadeThrowController` ВКЛ (`G`) — дуга 5–35м, запал 3.5с, дым 32с?
- Урона нет (проверено) — тестируй только механику броска/полета, не убойность.

## ЭТАП 9. РПГ

- [ ] `UnitRocketLauncherOrderController` ВКЛ (`H`) → `Rpg7/DisposableHandler` ВКЛ по одному
- Доводка 2–2.3с, скорость 115/130 м/с? Урона нет — только полет/VFX.

## ЭТАП 10. Инвентарь / моды / лут

1. [ ] `UnitEquipment` ВКЛ — оружие в `RightHand`?
2. [ ] `UnitEquippedWeaponPose + GripResolver + HandIk + UnitWeaponAiming` ВКЛ — руки на оружии? ствол следит?
3. [ ] `InventoryPickupZone` ВКЛ — подбирает с земли?
4. [ ] Моды (`AttachmentSlots`) — глушитель режет звук x0.35? оптика дает 150–300м в `Vision`?
5. [ ] `BackWeaponHolsterVisuals` — визуал за спиной ок?

## ЭТАП 11. Тактический AI (включать последним, самый шумный)

1. [ ] `UnitAIController` ВКЛ + дебаг-команды `GameCommandService` — `Defense/Attack/Search` выполняются?
2. [ ] `UnitNavMoveCommand` ВКЛ — AI ходит Walk?
3. [ ] Укрытия: `TacticalCoverSolver` ВКЛ (`UseCover=true`) → занимает? `EmergencyCover` → под огнем падает?
4. [ ] `ZoneTacticalIntegrationDriver` ВКЛ — позиции у стен/окон?
5. [ ] `ThreatDirectionController` ВКЛ — разворачивается на звук/контакт?
6. [ ] `ReadinessController` ВКЛ — `Patrol→Aim` по стимулам?
7. [ ] `UnitTacticalGroupMember` ВКЛ — держит строй?
8. [ ] `TacticalUnderFireTicker` ВКЛ

Если AI дергается — выключай 11.8→11.3 в обратном порядке, найдешь виновника.

## ЭТАП 12. Презентация (возвращаем красоту)

- [ ] `UnitAnimatorWeaponMode`, `UnitSpine*`, `UnitFootsteps` (ОСТОРОЖНО: шаги слышно на 25м — влияет на AI!), `GearRattle`, `WorldCombatHud`, `VisualLod/PerformanceLod`, дебаг-рисование ВЫКЛ в билде.

---

## Карта «если сломалось»

- Включил движение, а юнит не идет → `NavMeshAgent enabled?` + `NavMesh baked?` + `Busy=StanceTransition/Throw/Rocket/Stabilize?` (смотри `UnitBusyState`) + сознание?
- Включил зрение, а слепой → `UnitVision.enabled?` + `противник на том же `UnitTeam`?* + `IsConscious?` + LOS закрыт коллайдером?
- Включил огонь, а молчит → цепочка: `Runtime→TargetSelector→Engagement→AimProgress→FireController→Hitscan→AutoFire`. Первое выключенное в цепочке = тишина. Плюс `Busy` и `PreAim`-поза.
- Включил лечение, а не лечит → IFAK в сумке? `CurrentResourcePoints ≥ цены раны?` (шея 120, грудь 65) + `Busy свободен?` + помощник сознательный?
- Консольные NRE после `enabled=false` → ты удалил компонент вместо галки. Верни компонент, только выключи.

\* частая ошибка: манекен-мишень без `UnitTeam` или с тем же `Player` — `TargetSelector` его игнорит как своего.
