# Run + Sprint: состояния, готовность, стрельба и план внедрения

> Дата: 2026-12-10
> Статус: **частично реализован 2026-12-11; см. §22 — что сделано, что осталось, статус тестов**
> Область: RTS-ввод, маршруты, движение, готовность оружия, ручной огонь, группа, тесты
> Главная цель: **логичное и предсказуемое поведение юнита без нового регулярного контроллера и без роста нагрузки на восприятие, физику и навигацию**.

## 0. Итоговое решение коротко

Run и Sprint — два быстрых режима одного семейства `fast-move`:

- одиночный ПКМ — Walk;
- двойной ПКМ по той же точке — Run;
- третий ПКМ в заданном окне по той же точке — Sprint;
- во время Run/Sprint обычное пехотное оружие находится в `NotReady`, стрельба запрещена;
- цель, звук, доклад, AI Readiness и автоматическая огневая дисциплина **не отменяют** приказ Run/Sprint;
- явная команда игрока «готовность» или «огонь» отменяет fast-move, переводит оставшийся маршрут в Walk и задаёт базовый `HipFire`;
- после ручного прерывания Aim Chain сама выбирает ближний `HipFire` или дальний `Aiming`; все обычные огневые проверки обязательны;
- при обычном завершении fast-move восстанавливается сохранённый **`WantedMode`**, а не старая эффективная поза; затем Aim Chain заново решает актуальную позу;
- Run синхронизирует скорость группы, Sprint не синхронизирует;
- после истощения, HardStop, намеренного ожидания или ручного прерывания Sprint сам не возобновляется;
- новых Physics/LOS/LOF-проверок, поисков цели, `Update`, root-motion и пересчётов пути для смены tier быть не должно.

Это обязательный контракт, а не набор независимых пожеланий.

## 1. Очередь внедрения и совместная работа с Aim Chain

**Порядок полной интеграции: 2 из 4.** План 1 уже выполняется, поэтому план 2 не должен создавать вторую модель поз или откатывать его решения.

Связанные документы:

- `1_Aim_Chain_Plan_2026-12-10.md` — единый владелец позы, HipFire/Aiming, Observe и дистанционный fire gate;
- `3_Combat_Chain_Rework_Plan_2026-12-10.md` — будущие тактические решения AI, RoE и under-fire;
- `4_AI_Unit_QA_Plan_2026-12-10.md` — общая автоматическая и ручная приёмка.

### 1.1. Что можно делать параллельно с планом 1

Безопасный подготовительный пакет, не меняющий модель HipFire/Aiming:

1. Чистая policy тройного клика и её EditMode-тесты.
2. Обобщённая смена tier существующего маршрута без дублирования waypoint и без пересчёта NavMesh-пути.
3. `GroupMoveSession.SetMoveTier(...)`, меню «Спринт» и стиль линии.
4. Калибровка скоростей Run/Sprint и проверка существующей подстройки Animator playback.
5. Чистая `FastMoveReadyPolicy` как value-type автомат suppression/restore без подключения к боевой цепочке.
6. Baseline производительности fast-move и список затрагиваемых тестов.

### 1.2. Что подключать только после стабилизации контракта плана 1

- fast-lock внутри `UnitWeaponReadyHandsLayer`;
- восстановление `WantedMode` с последующим пересчётом Aim Chain;
- отмену Observe без автоматического restore;
- интеграционные тесты fast-move → близкий HipFire / дальний Aiming;
- обновление общих тестов позы, звука и огня.

Не дублировать API Aim Chain. Если фактические имена его методов к моменту интеграции отличаются, адаптировать вызовы плана 2 к принятому API, а не добавлять параллельные `IsFastObservationActive`, собственный range resolver или второй acquire-таймер.

### 1.3. Владельцы пересекающихся файлов

| Файл/область | Владелец базового контракта | Что разрешено плану 2 |
|---|---|---|
| `UnitWeaponReadyHandsLayer` | План 1 | Добавить fast-lock поверх готовой policy, snapshot WantedMode и единый выход из fast-move; не менять distance/acquire/fire-range правила |
| `UnitWeaponFireController` | План 1 | Не добавлять второй дистанционный гейт; использовать существующий запрет `IsWeaponReadyToFire` во время fast-move |
| `RtsUnitMember` | План 2 | Tier маршрута, player-only ready/fire interrupt, propagation Walk |
| `UnitNavLocomotionDriver` | План 2 | Единый enter/exit fast-move, скорость, pending tier, отсутствие restore при Run↔Sprint |
| `RtsUnitSelectionManager` | План 2 | Triple-click и только явные RTS-точки игрока |
| `ActionPanelController` | План 1 для поз/Observe | Не менять боевые кнопки ради fast-move |
| Общие pose/fire/facing-тесты | Сначала план 1 | Дописать fast-case после объединения, не переписывать ожидания дважды |

### 1.4. Обязательные согласования, уже включённые в этот план

1. Fast-lock важнее автоматической Aim Chain, proximity и prone-исключения.
2. После fast-move восстанавливается `WantedMode`; старая `EffectivePoseState` не сохраняется.
3. Автоматические запросы не прерывают fast-move; player-команды приходят только через явно обозначенные RTS-входы.
4. HipFire может стрелять по ближней цели по правилам плана 1. Запрет относится к Run/Sprint и дальнему HipFire, а не к HipFire вообще.
5. Ручная команда огня — такой же player interrupt, как и команда готовности. Автоматический `UnitWeaponFireDisciplineController` таким interrupt не является.
6. Prone при fast-move встаёт; fast-lock важнее prone `Aiming`.
7. Observe при fast-move отменяется и не восстанавливается автоматически.
8. Пересекающиеся тесты обновляются один раз после объединения контрактов планов 1 и 2.

## 2. Проблема в текущем состоянии

1. Sprint уже существует в движении и Animator, но RTS-ввод выдаёт только Walk/Run.
2. Run и Sprint имеют раздельные restore-флаги и несколько точек восстановления, из-за чего Run↔Sprint и pending-приказы могут дать лишние переходы позы.
3. Текущий mapping Run/Sprint не соответствует целевому: LowReady может сохраняться, HighReady/Aiming обрабатываются отдельно, `IsWeaponReadyToFire` явно запрещает только Sprint.
4. Игровой и автоматический запросы готовности проходят через общие методы. Нельзя объявлять каждый `SetReadyWanted` прерыванием: его также используют formation facing и другие внутренние системы.
5. Ручной `RtsUnitMember.StartFiring()` и автоматическая fire discipline в итоге вызывают один `UnitWeaponFireController.StartFiring()`. Поэтому player interrupt нельзя вешать на общее `FiringCommandStarted` без различения источника.
6. `DowngradeActiveMovementTierForReady` сейчас меняет только активный tier драйвера, а не весь оставшийся маршрут и групповую сессию.
7. Текущие скорости не совпадают с авторским продвижением клипов, особенно Sprint.
8. В текущем плане ранее были оставлены открытыми ручной огонь, Observe, ожидание на маршруте и восстановление после изменившейся боевой обстановки. Ниже эти правила закрыты.

## 3. Термины и инварианты

### 3.1. Fast-move

`Fast-move` — активный или принятый к исполнению Run/Sprint, включая короткий nav-pending на смену стойки. Preview линии сам по себе fast-move не активирует.

Fast-move не определяется нулевой скоростью в отдельном кадре. Path pending, короткое замедление, smoothing arc и временная блокировка NavMesh не должны вызывать restore/suppress каждый кадр. Выход происходит по логическому событию: Walk, Stop, Wait, HardStop, Exhausted, BlockingAction и т.п.

### 3.2. Два разных намерения

- **System/automatic:** цель, звук, доклад, Readiness, AI pose request, fire discipline, formation/facing. Они могут обновлять существующие знания и боевое состояние, но не отменяют fast-move.
- **Player/explicit:** RTS-команда готовности, явный выбор позы, выход из peaceful NotReady, ручной огонь, Walk/Stop/новый приказ движения. Эти команды имеют понятный приоритет и результат.

### 3.3. WantedMode и EffectivePoseState

- `WantedMode` — базовое намерение: NotReady/LowReady/HighReady/HipFire/Aiming/Auto.
- `EffectivePoseState` — фактическая поза после fast-lock, proximity, special rules и Aim Chain.
- При fast-move сохраняется только `WantedMode`.
- Сохранять старую эффективную позу `Aiming` запрещено: за время бега цель могла исчезнуть, потерять LOS или оказаться близко.

### 3.4. Обязательные инварианты

1. Во время fast-lock обычная пехота имеет эффективный `NotReady` независимо от цели и автоматических заявок.
2. Ни автоматический, ни прямой внешний выстрел не расходует патрон во время Run/Sprint.
3. Ни одна автоматическая система не меняет tier Run/Sprint ради позы или выстрела.
4. Только явно обозначенный player-вход вызывает ready/fire interrupt.
5. Player interrupt даёт Walk + базовый HipFire и отменяет старый snapshot restore.
6. Run↔Sprint не создаёт выход из fast-move, не перезаписывает snapshot и не вызывает restore.
7. Повторный enter/exit идемпотентен: нет повторных уведомлений, звуков и restore.
8. При обычном выходе Aim Chain получает актуальные target/LOS/distance; fast-move не переносит старый acquire-таймер и дистанционную историю.
9. Ближняя цель после fast-move → HipFire; дальняя → обычный acquire → Aiming; без цели ручной Aiming не восстанавливается как боевой.
10. Proximity, reload, RoE, G6, LOF, AimProgress, barrel gate, ammo и life gates не ослабляются.
11. Один и тот же вход даёт одинаковый результат у игрока и AI; отличается только источник явной команды.
12. Смена tier без смены назначения не пересчитывает путь и не создаёт новый waypoint.

## 4. Итоговый приоритет состояний

Сверху вниз:

1. Death/ragdoll/incapacitated/carry/drag/medical hard gate и vehicle/turret — их существующие правила.
2. **Run/Sprint fast-lock → NotReady, огонь запрещён.**
3. Rocket override и prone-исключение вне fast-move.
4. Proximity → HighReady вне fast-move.
5. Turn/reload/другие существующие busy-правила.
6. Engageable-цель → Aim Chain HipFire/Aiming; активный Observe завершается.
7. Ручной Observe, если нет engageable-цели и блокировок.
8. Автоматическая спокойная цепочка и ручной `WantedMode`.

Player-команда не является «ещё одной позой» в этом списке. Она меняет намерение и/или tier:

- новая команда движения заменяет прежнюю по существующим правилам;
- ready/fire снимает fast-lock и задаёт HipFire;
- peaceful NotReady не повышает готовность и не используется как fire interrupt;
- blocking route order завершает fast-move через существующий `EndRouteRunForBlockingOrder`.

## 5. Полная таблица поведения

| Исходное состояние/событие | Tier | Эффективная поза | Огонь | После события |
|---|---|---|---|---|
| Принят Run/Sprint из NotReady/Low/High/HipFire/Aiming/Auto | Run/Sprint | NotReady | Запрещён | Сохранён WantedMode один раз |
| Повторный Run/Sprint или Run↔Sprint | Быстрый | NotReady | Запрещён | Snapshot и acquire не перезапускаются |
| Preview третьего клика до commit | Прежний | Прежняя | Прежние правила | Меняются только preview tier и линия |
| Видимая близкая/дальняя цель во время fast-move | Без изменений | NotReady | Запрещён | Цель обрабатывается существующим perception, движение не срывается |
| Звук/доклад/LastKnownPosition во время fast-move | Без изменений | NotReady | Запрещён | Нет боевого Aiming и автоматического разворота маршрута к звуку |
| Попадание/ImmediateThreat без потери сознания | Без изменений | NotReady | Запрещён | Маршрут продолжается; план 3 позже может выдать новый тактический приказ |
| AI Readiness/fire discipline хочет Aim/Fire | Без изменений | NotReady | Запрещён | Нет скрытого StartFiring и нет player interrupt |
| Игрок запросил готовность/боевую позу | Walk | Базовый HipFire, далее Aim Chain | После обычных гейтов | Snapshot restore отменён, весь оставшийся маршрут Walk |
| Игрок дал ручной огонь | Walk | Базовый HipFire, далее Aim Chain | Не раньше pose/Aim/barrel/LOF/G6/ammo gates | Старое восстановление отменено |
| Близкая engageable-цель после fast-move | Walk/Stop | HipFire | Разрешён по правилам плана 1 | Дополнительной паузы 0.15 с нет |
| Дальняя engageable-цель после fast-move | Walk/Stop | HipFire → acquire 0.15 с → Aiming | Дальний HipFire запрещён; далее прицельный огонь | Acquire начинается заново |
| Цель потеряна во время fast-move | Walk/Stop после завершения | По восстановленному WantedMode и Aim Chain | Нет цели — нет выстрела | Старый Aiming не воскрешается |
| Observe до старта fast-move | Run/Sprint | NotReady | Запрещён | Observation request очищен, после остановки не возвращается |
| Proximity возник/остался во время fast-move | Run/Sprint | NotReady | Запрещён | После выхода, если proximity активен, HighReady |
| Prone/crouch до fast-move | Run/Sprint, Standing | NotReady | Запрещён | После прибытия юнит остаётся стоя |
| Истощение | Walk | Restore WantedMode → актуальная Aim Chain | По обычным правилам | Автоматического возврата в Sprint после recovery нет |
| Намеренный route wait/hold | Ожидание, не fast | Обычная актуальная поза | По обычным правилам | При следующем fast-сегменте новый snapshot |
| Reload/grenade/rocket/medical/другой blocking order | Walk по существующим правилам | Владеет соответствующее действие | Его существующие запреты | Нет автоматического возврата в Run/Sprint |
| HardStop/отмена маршрута | Stop/Walk | Restore один раз, затем Aim Chain | По обычным правилам | Pending fast tier очищен |
| Смена/потеря оружия | По ситуации | Правила нового equip | По правилам нового оружия | Старый snapshot и Observe очищены |
| Нет оружия, запрос ready/fire | Tier не меняется | Unarmed rules | Невозможен | Fast-move продолжается |
| Death/unconscious/mount | Управление жизнью/техникой | Их правила | Запрещён/их правила | Fast state очищен без restore старой позы |

## 6. Ввод и маршрут

### 6.1. Triple-click

- Сохранить текущий `m_DoubleRightClickSeconds` для второго клика.
- Добавить `m_TripleRightClickSeconds = 0.35f`: время между вторым и третьим принятым кликом.
- «Та же точка» — существующий destination epsilon **0.75 м**, сравнение через плоский `sqrMagnitude`.
- Для группы сравнивать как общий центр команды, так и индивидуально resolved destination каждого юнита; не сравнивать разные formation slots между собой.
- Второй клик сразу запускает Run, ожидание возможного третьего не добавляется.
- Третий клик повышает Run → Sprint по той же точке.
- Если второй Run ещё preview и не прошёл RMB up, третий меняет preview на Sprint; commit выполняется один раз уже как Sprint.
- Четвёртый и последующие клики в том же окне оставляют Sprint и не добавляют дубликаты.
- Клик по другой точке начинает новую последовательность с Walk.
- После истечения окна следующая последовательность начинается заново.
- Shift+triple-click повышает совпавший queued segment; новый дубликат не создаётся.
- Preview не меняет оружие, стамину, GroupMoveSession и NavMeshAgent.

Дополнительно обязателен пункт меню «Спринт» рядом с «Бег»: тройной клик недостаточно discoverable и не должен быть единственным способом отдать команду.

### 6.2. Смена tier без лишней навигации

Обобщить `TryUpgradeMoveTargetToRun` до tier-версии, условно `TryUpgradeMoveTargetToTier`:

- найти активный/queued waypoint по назначению;
- обновить `m_ActiveMoveTier`, `m_SmoothingMoveTier`, `QueuedCommand.MoveTier`, `GroupMoveQueuedContext.Order` и preview по фактическому владельцу;
- выставить Standing для fast-сегмента;
- при tier-only изменении того же назначения вызвать существующий `SetMoveTier`/ApplyTierSpeed;
- **не вызывать** `ResetPath`, `SetDestination`, `NavMesh.CalculatePath` и повторное formation layout;
- обновить существующую линию маршрута и debug reason;
- если совпадения нет, выполнить обычный новый приказ.

Run → Sprint на активном сегменте не меняет остальные waypoints с другими назначениями. Ready/fire interrupt, напротив, переводит **все оставшиеся** сегменты в Walk.

### 6.3. Линия маршрута

- Walk/Run сохраняют существующие стили.
- Sprint получает отдельный цвет/стиль через текущий `ResolveRouteStyle`/LineRenderer.
- Новых LineRenderer, материалов на каждый клик и выделений в `Update` не создавать.
- При Run↔Sprint обновляются только существующие цвета/геометрия по уже имеющемуся dirty-пути.

## 7. Единый fast-move автомат

### 7.1. Минимальное состояние

В `UnitWeaponReadyHandsLayer` вместо раздельных Run/Sprint restore-флагов использовать небольшой value-type state, условно `FastMoveReadyPolicy`:

```text
IsActive
HasRestoreSnapshot
WantedModeBeforeFastMove
```

Дополнительные tier/reason нужны только движению и диагностике, не для выбора дистанционной позы.

Policy:

- не `MonoBehaviour`;
- не имеет `Update`, коллекций, LINQ, событий и Unity physics;
- не знает о TargetSelector, FireController и WeaponEngagementPosePolicy;
- не выбирает HipFire/Aiming по дистанции;
- возвращает простые решения `Begin`, `Keep`, `ExitAndRestore`, `PlayerInterrupt`, `ClearWithoutRestore`;
- вызывается только при командных/навигационных событиях, а не опрашивает всю сцену.

Это не второй владелец позы: владельцем остаётся `UnitWeaponReadyHandsLayer`, а дистанционным решением — Aim Chain.

### 7.2. Enter

При принятии Run/Sprint:

1. Отменить Observe без restore.
2. Сбросить/заморозить боевой acquire и дистанционную историю через API плана 1; скрытый таймер во время fast-lock не идёт.
3. Если lock ещё не активен и оружие есть, один раз сохранить текущий `WantedMode`.
4. Если lock уже активен, сохранённое значение не перезаписывать.
5. Установить fast-lock независимо от NotReady/боевой позы.
6. Остановить автоматический виртуальный курок существующим гейтом; не вызывать новый боевой цикл.
7. Опубликовать эффективный NotReady только при фактическом изменении.

Для unarmed не создавать weapon snapshot и не выполнять pose-уведомления.

### 7.3. Автоматические запросы во время lock

- `TrySwitchNotReadyTo`, CombatReadiness, EnemyPatrolAI и звуковая реакция не получают права снять fast-lock.
- Автоматические заявки не должны перезапускать acquire, проигрывать звук позы или отправлять presentation/vision notifications.
- Контакты, SelectedTarget, RoE и память продолжают обновляться существующими системами; новых сканов ради fast-move нет.
- Автоматическая звуковая/целевая реакция не разворачивает корень с маршрута. Существующий `FacingArbiter` уже имеет приоритет Run/Sprint над target — сохранить его.
- Автоматическая fire discipline видит `WeaponCanFireEventually = false` и не вызывает StartFiring.

Если автоматическая система записала базовый request до центрального отсечения, это не должно нарушить snapshot: при обычном выходе восстанавливается сохранённый WantedMode, при player interrupt явно задаётся HipFire. Но основной вариант — дешёвый ранний no-op без повторных уведомлений.

### 7.4. Обычный Exit и restore

Единый идемпотентный `EndFastMoveReadySuppression(reason)`:

1. Если lock не активен — ничего не делать.
2. Снять lock.
3. Если есть snapshot и причина допускает restore — вернуть `WantedModeBeforeFastMove` как **WantedMode**.
4. Очистить snapshot до публикации, чтобы повторный вызов не восстановил позу второй раз.
5. Сбросить fast-specific историю; затем один раз вызвать актуальный расчёт Aim Chain.
6. Оповестить pose/IK/vision/presentation только при реальном изменении.
7. Записать reason только при включённой диагностике.

Причины обычного restore: Arrived, WalkOrder, contiguous route → Walk, Exhausted, HardStop, route wait, отмена pending fast-приказа.

Clear без restore: PlayerReady, PlayerFire, WeaponChanged, Life, Mount и действия, которые сами владеют позой. Для blocking action не разрешать старому snapshot перезаписать позу reload/rocket/medical.

### 7.5. Промежуточные точки и ожидание

- Fast → fast следующий сегмент: lock сохраняется.
- Run → Sprint: lock сохраняется.
- Fast → Walk: один Exit.
- Fast → намеренный wait/hold: один Exit; во время ожидания юнит может поднять оружие и реагировать по обычным правилам.
- Wait → fast: новый Enter и новый snapshot.
- Короткий stance/nav pending: lock сохраняется, restore по нулевой скорости не запускается.
- Final arrival: один Exit, независимо от количества ранее вызванных `ForceWalkMoveMode`, `HardStop` и остановки драйвера.

## 8. Player ready/fire interrupt

### 8.1. Общая операция

В `RtsUnitMember` сделать одну внутреннюю операцию, условно `RequestPlayerCombatInterrupt(reason)`:

1. Проверить weapon/life/vehicle/hard-busy eligibility. Нет оружия — fast-move не прерывается.
2. Снять fast-lock **без restore** и очистить сохранённый WantedMode.
3. Перевести активный, smoothing и pending tier в Walk.
4. Перевести все оставшиеся `QueuedCommand` в Walk.
5. Перевести связанную `GroupMoveSession` в Walk и вернуть синхронизацию.
6. Задать базовый `WeaponPoseMode.HipFire` без повторного ForceWalk.
7. Передать управление Aim Chain.
8. Для fire — только затем вызвать существующий FireController.

Повторный ForceWalk не должен запускать restore: snapshot уже очищен, а player-флаг не теряется между вложенными вызовами.

### 8.2. Источники ready interrupt

- `CommandSelectedReady` / `SetSelectedReady(true)`;
- E / `ToggleSelectedReady` / `CycleCombatPose`, если это повышение боевой готовности;
- явный `SetSelectedWeaponPoseMode`;
- выход из peaceful NotReady через Ctrl+E.

По принятому упрощению явные LowReady/HighReady/Aiming/Auto во время fast-move также начинают interrupt с базового HipFire. После этого Aim Chain применяет обычные правила. Это единое место изменения, если позже потребуется уважать каждый выбранный режим отдельно.

Не являются ready interrupt:

- вход в peaceful NotReady;
- `SetPeacefulCarryPose(NotReady)`;
- `ForceReadyForGroupManualFormationFacing`;
- arrow/group facing и прочие внутренние `SetReadyWanted`;
- AI Readiness, звук, доклад, Auto, fire discipline.

### 8.3. Ручной огонь

Player interrupt выполняется в RTS-входах `RtsUnitMember.StartFiring()` и, если этот публичный путь используется игроком, `RtsUnitMember.TryFireSingleShot()` **до** обращения к FireController.

Не выполнять interrupt в общем `UnitWeaponFireController.StartFiring()` или `FiringCommandStarted`: туда приходит и автоматическая fire discipline.

Результат ручной команды:

- Run/Sprint прекращается сразу как логический tier, маршрут продолжается шагом;
- выстрел не происходит «на бегу»;
- NotReady → HipFire blend, AimProgress, barrel, G6/RoE/LOF и ammo остаются обязательными;
- близкая цель может быть поражена из HipFire после готовности;
- дальняя цель требует acquire/Aiming; дальний HipFire-выстрел запрещён;
- отсутствие цели, запрет RoE или союзник на линии огня не отменяют сам переход в Walk+HipFire, но выстрела не дают;
- hard-busy/life/vehicle запреты обрабатываются до команды и не должны порождать ложный interrupt.

Дополнительный отдельный таймер «после спринта» не нужен: уже есть pose blend и AimProgress.

### 8.4. Прямой вызов мимо RTS

Даже если внешний/debug код обратится прямо к `UnitWeaponFireController.TryFireSingleShot()` во время fast-move:

- `UnitWeaponReadyHandsLayer.IsWeaponReadyToFire()` возвращает false при fast-lock **или** фактическом Run/Sprint tier;
- результат — существующий NotReady-отказ;
- патрон, ShotFired, recoil и серия не изменяются;
- такой вызов не считается player interrupt и не меняет tier.

## 9. Группа

### 9.1. Run и Sprint

- Run — существующая синхронизация `GroupMoveSession`.
- Sprint — синхронизация выключена, юниты могут растянуться.
- Правила оружия, огня, restore и player interrupt у Run/Sprint одинаковые.
- Скорость и Animator tier различаются.

### 9.2. SetMoveTier

`GroupMoveSession.Order` сделать изменяемым только через `SetMoveTier(...)`:

- обновить struct Order;
- при Sprint отключить cohesion slowdown и один раз вернуть member multipliers к 1;
- при Walk/Run включить штатную синхронизацию и сбросить служебные multipliers к нейтральному старту;
- не перестраивать ReferencePath и formation destinations;
- не создавать новую сессию и новые списки;
- выполнять O(число членов группы) только по событию смены tier.

### 9.3. Прерывание одной команды игрока

Если получивший ready/fire юнит участвует в общей GroupMoveSession, вся сессия переводится в Walk, а не только запись одного юнита. Это дешёвое и предсказуемое правило: не возникает состояние, когда сессия считает себя Sprint, а её члены уже Walk.

Не создавать в этой задаче detach/merge групп ради частичного interrupt. Если позже потребуется «один остановился стрелять, остальные продолжили Sprint», это отдельная механика разделения приказа.

## 10. Стойка, стамина, ожидание и реакции

### 10.1. Prone/crouch

- Run/Sprint использует существующий `EnsureStandingForFastMoveIfNeeded`.
- Fast-lock важнее prone `Aiming`.
- После прибытия stance остаётся Standing; прежняя стойка не восстанавливается.
- Смена stance как отдельный приказ завершает fast-move по существующему пути и не должна вызывать двойной restore.

### 10.2. Стамина

- Текущая time-based стамина не перерабатывается.
- Истощение использует ForceWalk → единый Exit → restore WantedMode → актуальная Aim Chain.
- Recovery выше существующего порога снимает только exhaustion flag, но не повышает tier обратно.
- Для нового Sprint нужна новая явная команда.
- При попытке отдать Run/Sprint уже истощённому юниту tier нормализуется в Walk до активации fast-lock, чтобы не было мгновенного suppress/restore.

### 10.3. Обстрел и автономный AI

В рамках этой задачи приказ движения важнее автоматической реакции готовности:

- под обстрелом юнит не начинает стрелять на бегу и не останавливается сам только из-за ImmediateThreat;
- ранение, потеря сознания, hard medical/life gate прерывают движение своими существующими правилами;
- AI может выдать **новый тактический приказ движения** через существующий command arbitration; это не pose interrupt;
- автономный выбор emergency cover, replan и under-fire поведение относится к плану 3 и здесь не переписывается.

Это осознанная модель «приказ выполняется, пока его не отменили или жизненное состояние не помешало», а не попытка добавить новую мораль.

## 11. Скорости и анимация

### 11.1. Замеры клипов

Методика: в `.anim` использована кривая `RootT.z` авторского продвижения корня. В runtime `Animator.applyRootMotion = false`, поэтому кривая не двигает юнита, но показывает естественную скорость клипа.

| Клип | Длительность | RootT.z за цикл | Авторская скорость | Текущая скорость | Расхождение |
|---|---:|---:|---:|---:|---:|
| `SprintFwdLoop` (Rifle/Stand) | 0.6333 с | 3.725 м | **5.88 м/с** | 4.80 | **22.5%** |
| `Run_F` (Rifle/Stand) | 0.6000 с | 2.811 м | **4.69 м/с** | 4.43 | **5.9%** |
| `Jog_Aim_F_Loop` | 0.7000 с | 2.145 м | 3.06 м/с | 3.06 | 0% |
| `Walk_F_Loop` | 1.2000 с | 1.435 м | 1.20 м/с | 1.19 | ~1% |
| `Walk_Aim_F_Loop` | 1.1667 с | 1.323 м | 1.13 м/с | 1.15 | ~2% |

Скольжение до исправления:

- Run: примерно 0.076 м/шаг;
- Sprint: примерно 0.343 м/шаг.

### 11.2. Обязательные изменения

- `m_RunSpeed`: **4.43 → 4.69**;
- `m_SprintSpeed`: **4.80 → 5.88**.

Где синхронизировать сериализованные значения:

- `Assets/_Scripts/Unit/UnitNavLocomotionDriver.cs` — дефолты;
- `Assets/Prefabs/Characters/Unit.prefab`;
- `Assets/Scenes/SampleScene.unity`;
- `Assets/Scenes/Tests/FormationTestArena.unity`;
- `Assets/Scenes/Tests/TestArena.unity`.

Crouch/Walk/no-weapon значения в эту задачу не включать без отдельного замера соответствующих клипов.

### 11.3. Использовать существующую подстройку, не создавать новую

В проекте уже включены:

- `m_SyncAnimatorPlaybackToGroundSpeed = true`;
- `AnimatorPlaybackSpeedMultiplier`;
- передача множителя в `RtsUnitMember.ApplyAnimatorSpeedVariation`;
- диапазон playback 0.55–1.45.

Поэтому:

- не включать root motion;
- не добавлять второй расчёт playback;
- на крейсерской скорости ожидать множитель около 1;
- при formation slowdown/stamina использовать существующий ограниченный multiplier;
- случайный индивидуальный разброс 0.97–1.03 сохранить;
- не требовать математически нулевого скольжения на старте/остановке, поскольку отдельных SprintStart/SprintStop клипов нет.

### 11.4. Баланс

Sprint станет на 22.5% быстрее, а стамина расходуется за секунды, не за метры. Следовательно, дистанция на полной стамине увеличится. Это принятое следствие калибровки; скрыто менять drain или добавлять расход за метр в этой задаче нельзя. Проверить вручную и зафиксировать в приёмке.

## 12. Animator и визуальная непрерывность

- Новые состояния Animator не нужны: существуют Run/Sprint loop и переходы.
- `UnitAnimatorWeaponMode`: Run всегда использует Run-ветку, Sprint — Sprint-ветку независимо от случайного WeaponReady запроса.
- Fast-lock принудительно даёт `WeaponReady = false`.
- Во время fast-lock не запускать turn HighReady, proximity HighReady, Aim Chain presentation и повторные idle crossfade.
- При Run↔Sprint меняются tier/speed/clip, но оружие остаётся NotReady.
- При player interrupt разрешён один переход NotReady → HipFire; далее Aim Chain может выполнить HipFire → Aiming.
- При restore не должно быть цепочки «старая эффективная Aiming → HipFire → Aiming» в одном кадре: публикуется итог актуального решения, а не история промежуточных записей.
- Левая рука, IK и vision получают одно уведомление на фактический переход.

## 13. Изменения по файлам

### 13.1. Новые небольшие policy-файлы

Предлагаемые пути:

- `Assets/_Scripts/Unit/FastMoveReadyPolicy.cs` — только suppression/snapshot/exit решения;
- `Assets/_Scripts/Unit/MoveClickTierPolicy.cs` — только детерминированная классификация Walk/Run/Sprint, если текущий input handler нельзя тестировать без InputSystem.

Если существующий input handler уже изолирован, второй файл не создавать. Не делать общий «комбайн» для движения, оружия и стрельбы.

### 13.2. `UnitWeaponReadyHandsLayer.cs`

- Заменить Run/Sprint restore-флаги единым fast state.
- Добавить enter/exit/player interrupt с идемпотентностью.
- Эффективный NotReady при fast-lock выше Aim Chain, proximity и prone.
- `IsWeaponReadyToFire` запрещает Run и Sprint, включая pending/lock.
- `ResolveWeaponReadyParameter` принудительно false при fast-lock.
- `CanReactFromNotReady` и автоматические pose входы учитывают fast-lock без спама.
- При Enter отменять Observe и сбрасывать acquire/history через API плана 1.
- При Exit восстанавливать только WantedMode и пересчитывать актуальную позу.
- Не менять `WeaponPoseState.CanShootFromPose()`, HipFire range, AimProgress и accuracy.
- Обновить summary и debug snapshot.

### 13.3. `UnitNavLocomotionDriver.cs`

- Заменить раздельные Suppress/Restore Run/Sprint единым enter/exit.
- Все пути — SetMoveTier, IssueNavOrder, Continuous, ConsumePending, ForceWalk, HardStop, stance, arrival — используют один контракт.
- Run↔Sprint не вызывает Exit.
- Логический wait и blocking action завершают fast state; короткий nav-pending — нет.
- Обновить скорости.
- Не добавлять новый Update или регулярный опрос маршрута.

### 13.4. `RtsUnitMember.cs`

- Обобщённый `TryUpgradeMoveTargetToTier` без пересчёта пути.
- Единый player ready/fire interrupt и propagation Walk на весь оставшийся маршрут.
- Pending, active, smoothing, queued group context и path line остаются согласованными.
- Ручные StartFiring/TryFireSingleShot вызывают interrupt до FireController.
- Внутренние facing/formation вызовы не вызывают interrupt.
- Blocking orders продолжают использовать `EndRouteRunForBlockingOrder`.

### 13.5. `RtsUnitSelectionManager.cs`

- Triple-click, same-point/time policy и ранний Sprint preview/commit.
- Обобщённый upgrade в ExecuteWalkOrder и ShiftEnqueueMoveOrders.
- Только явные player-entry-points вызывают interrupt.
- Пункт меню «Спринт».
- Без coroutine/таймера на каждый юнит: использовать существующий менеджер и несколько полей времени/точки/tier.

### 13.6. `GroupMoveSession.cs`

- `SetMoveTier(...)`.
- Нейтрализация multiplier при смене режима.
- Без перестроения пути и новых коллекций.

### 13.7. `UnitAnimatorWeaponMode.cs`

- Жёсткое соответствие Run/Sprint locomotion clip.
- Никаких новых состояний и дополнительных Animator Controller.

### 13.8. Что не трогать

- `TargetSelector`, `UnitVision`, VisibilityChecker — новых запросов не требуется.
- `UnitWeaponAiming`, `UnitEquippedWeaponPose`, hand IK — только существующие уведомления по изменению.
- `WeaponEngagementPosePolicy`, range helper, accuracy, recoil, damage, RPM, RoE/G6 — принадлежат плану 1/существующему бою.
- `UnitWeaponFireDisciplineController` — не должен знать о player interrupt.
- Техника и турели — только регрессия.

## 14. Диагностика

В существующий debug выбранного юнита добавить компактный snapshot:

```text
tier=<Walk/Run/Sprint>
fastLock=<true/false>
savedWanted=<mode/none>
wanted=<mode>
effective=<pose>
observe=<true/false>
target=<id/none>
poseReason=<Aim Chain reason>
lastFastExit=<reason>
fireGate=<ok/reason>
groupTier=<tier/none>
formationSync=<on/off>
agentSpeed=<м/с>
animPlayback=<x>
```

Требования:

- enum reason, а не новые строки каждый кадр;
- запись только при смене состояния;
- счётчики Enter/Exit/Restore/PlayerInterrupt для тестов только в Editor/Development;
- один Exit на один жизненный цикл fast-move;
- отсутствие CONFLICT-спама при вложенном ForceWalk;
- в обычной игре Console не используется.

## 15. Производительность

### 15.1. Жёсткие ограничения реализации

1. **0 новых Physics/Raycast/SphereCast/LOS/LOF-запросов.**
2. **0 новых поисков цели и vision scans.**
3. **0 новых Update/LateUpdate/Coroutine на юнита.**
4. **0 NavMesh path recalculation** при tier-only Run↔Sprint по тому же назначению.
5. Fast policy — O(1) на командное событие; group tier — O(N) только на команду.
6. Нет `GetComponent` в горячем пути; существующие ссылки кэшируются.
7. Нет LINQ, новых списков, замыканий, строк и `Debug.Log` в steady state.
8. Публикация Animator/IK/vision/presentation только по фактическому изменению.
9. Нет проверки «скорость равна нулю» как постоянного триггера restore.
10. Нет нового Animator, root motion или второй системы playback sync.
11. Preview и изменение цвета используют существующую линию и dirty-путь.
12. Автоматические повторные заявки во время lock завершаются ранним no-op.

За счёт объединения двух restore-веток, отказа от повторного SetDestination и раннего подавления автоматических заявок отдельные операции должны стать дешевле текущих. Общий frame time не обещаем без замера.

### 15.2. Как измерить

Использовать общий baseline плана 1 и добавить один fast-move прогон:

- та же сцена, юниты, оружие, маршрут и камера;
- 60 секунд после прогрева;
- минимум 3 повтора, сравнивать медиану;
- сценарии: одиночный Run/Sprint, группа Run, группа Sprint, массовые цели/звук во время Sprint, серия Run↔Sprint по той же точке, ready/fire interrupt.

Смотреть:

- frame time mean/p95;
- CPU ready layer и locomotion;
- GC Alloc steady state;
- количество LOS/LOF/vision scans;
- число SetDestination/ResetPath/CalculatePath на tier-only клик;
- pose/vision/presentation notifications;
- Animator crossfade count и restore count;
- стоимость GroupMoveSession.Tick без роста частоты.

Критерии:

- 0 B managed allocation в новом steady-state fast policy;
- 0 новых Physics/LOS/LOF;
- 0 path recalculation на tier-only upgrade;
- 0 повторных restore и vision profile changes при неизменном fast-lock;
- p95 frame time не хуже сопоставимого baseline более чем на 3%; меньшие отличия проверять повтором, а не считать автоматически регрессией;
- групповая смена tier не увеличивает частоту GroupMoveSession.Tick.

Wall-clock assertions в обычные автотесты не добавлять. Производительность принимается Profiler/counters, поведение — детерминированными тестами.

## 16. Автотесты

### 16.1. Принципы

- Максимум логики проверять в EditMode через чистые policy.
- PlayMode — реальные движение, Animator, route, fire gates и Aim Chain.
- Новых сцен не создавать: использовать TestArena/FormationTestArena и боевой harness плана 1.
- Для близкой/дальней цели использовать фактические enter/exit пороги оружия, а не хрупкие одинаковые метры.
- Не форсировать боевой Aiming без engageable-цели.
- Автоматические и ручные вызовы различать по публичному входу, как в runtime.
- Время в policy передавать параметром; случайность в тестах состояний не использовать.

### 16.2. EditMode: `FastMoveReadyPolicyTests.cs`

Минимум:

1. `Begin_FromEachWantedMode_SavesSnapshotOnce`.
2. `Begin_FromNotReady_LocksWithoutUselessPoseRestore`.
3. `Begin_Repeated_DoesNotOverwriteSnapshotOrEmitTransition`.
4. `RunToSprint_KeepsLockAndSnapshot`.
5. `SprintToRun_KeepsLockAndSnapshot`.
6. `ContiguousFastSegments_DoNotExit`.
7. `FastToWalk_ExitsOnceAndRestoresWantedMode`.
8. `FinalArrival_ExitsOnce`.
9. `RepeatedExit_IsNoOp`.
10. `ShortNavPending_DoesNotRestore`.
11. `IntentionalWait_ExitsAndNextFastTakesNewSnapshot`.
12. `PlayerReady_ClearsSnapshotAndRequestsHipFire`.
13. `PlayerFire_ClearsSnapshotAndRequestsHipFire`.
14. `AutomaticReadyOrFire_DoesNotCreatePlayerInterrupt`.
15. `PeacefulNotReadyEntry_DoesNotCreateReadyInterrupt`.
16. `FormationFacingReady_DoesNotCreatePlayerInterrupt`.
17. `UnarmedReadyOrFire_DoesNotInterruptMovement`.
18. `Exhaustion_ExitsToWalkAndDoesNotAutoResume`.
19. `AlreadyExhaustedFastRequest_NormalizesToWalkBeforeLock`.
20. `WeaponChangedOrLifeOrMount_ClearsWithoutOldPoseRestore`.
21. `BlockingAction_DoesNotLetSnapshotOverrideActionPose`.
22. `ObserveOnEnter_IsCancelledAndNotRestored`.
23. `ProximityDuringLock_DoesNotOverrideNotReady`.
24. `ExitWithActiveProximity_LetsNormalPriorityProduceHighReady`.
25. `RestoreRequestsWantedMode_NotOldEffectiveAiming`.
26. `InterruptThenNewFastMove_TakesFreshHipFireSnapshot`.
27. `RepeatedIdenticalAutomaticRequest_HasNoNotificationsOrAllocations`.

### 16.3. EditMode: triple-click и tier

`MoveClickTierPolicyTests` или существующий input suite:

1. Один клик → Walk.
2. Два клика в double window → Run без дополнительной задержки.
3. Третий до/на границе 0.35 с по той же точке → Sprint.
4. Третий после окна → новая последовательность.
5. Третий за пределами 0.75 м → новая последовательность Walk.
6. Четвёртый клик → остаётся Sprint, нет нового waypoint.
7. Run preview → Sprint preview, один commit.
8. Shift+triple-click меняет совпавший queued segment без дубликата.
9. Другой waypoint сохраняет прежний tier.
10. Tier-only upgrade не требует path rebuild.
11. Групповые resolved destinations проверяются по своим slots.
12. Границы времени/расстояния детерминированы, NaN/неvalid ввод дают безопасный новый Walk order.

Отдельные GroupMoveSession EditMode:

- Run включает sync, Sprint отключает;
- Run → Sprint не перестраивает ReferencePath;
- Sprint → Walk возвращает sync и нейтральные multipliers;
- повторный SetMoveTier тем же значением — no-op;
- player interrupt не оставляет GroupMoveQueuedContext с прежним Sprint.

### 16.4. PlayMode: `FastMoveReadyPlayModeTests.cs`

Обязательные сценарии:

1. Run/Sprint из LowReady/HighReady/HipFire/Aiming/Auto → NotReady.
2. Прибытие без цели → восстановлен WantedMode и корректная спокойная поза.
3. Run↔Sprint на длинном маршруте → ни одного промежуточного restore.
4. Близкая цель во время Sprint → tier/NotReady/0 выстрелов; после остановки HipFire и огонь только после обычных гейтов.
5. Дальняя цель во время Sprint → 0 выстрелов; после остановки HipFireAcquire → Aiming, дальнего HipFire-выстрела нет.
6. Потеря цели/LOS за время бега → старый Aiming не восстанавливается.
7. Звук/доклад во время Run/Sprint → нет смены tier, Aiming, выстрела и target-facing поверх маршрута.
8. ImmediateThreat без hard life event → fast-move продолжается.
9. Player ready во время Run и Sprint → Walk + HipFire, весь оставшийся маршрут Walk, restore отменён.
10. Player fire во время Run и Sprint → Walk + HipFire; первый выстрел не раньше pose/Aim/barrel/LOF/G6/ammo gates.
11. Player fire по близкой цели → разрешённый HipFire после Walk; по дальней → Aiming, нет дальнего HipFire.
12. Прямой FireController.TryFireSingleShot во время fast-move → NotReady, ammo/ShotFired/recoil не изменились, tier не изменился.
13. Fire discipline во время fast-move → нет StartFiring и нет player interrupt.
14. Observe → fast-move → Stop: Observe не восстановлен, поза определяется Aim Chain.
15. Proximity во время fast-move → NotReady; после Stop при активном proximity HighReady.
16. Prone/crouch → fast-move → Standing + NotReady; после прибытия Standing.
17. Reload/другой blocking order → Walk, нет двойного restore и автоматического Sprint.
18. Route wait → обычная поза/реакция; продолжение fast → новый snapshot.
19. Exhaustion → Walk + один restore; после recovery tier остаётся Walk.
20. Уже истощённый юнит не получает transient fast-lock.
21. HardStop и отмена pending fast-приказа → один Exit.
22. Player interrupt → новый Run/Sprint → сохраняется свежий HipFire snapshot.
23. Unarmed ready/fire не прерывает fast-move.
24. Death/unconscious/mount очищают fast state без старого restore.
25. Группа: Run сохраняет cohesion, Sprint растягивается; tier-only upgrade не меняет destination/path.
26. Player interrupt в GroupMoveSession → вся сессия Walk, sync включён, queued tiers согласованы.
27. Triple-click реальным RTS-вводом → один активный приказ Sprint, линия имеет Sprint style.
28. Run/Sprint cruise speed соответствует 4.69/5.88 с допуском на существующий NavMesh/formation контур.
29. При 10 секундах неизменного fast-lock — 0 pose restore, 0 повторных vision profile смен и 0 CONFLICT-спама.

### 16.5. Обновление существующих тестов без дублирования

- `FacingContinuityTests`: сохранить именно Run/Sprint сценарии blue mid-segment. Не переводить их в Walk только ради старой боевой позы. Во время fast-move ожидать NotReady и проверять маршрутный body/barrel facing по назначению теста.
- `FacingArbiterTests`: сохранить `RunSprint_IgnoresTarget`; добавить отсутствие автоматического sound/target override, если это не покрыто PlayMode.
- `SquadCombatTests`: базовые HipFire/Aiming ожидания обновляет план 1. План 2 добавляет только fast-move вход/выход и использует общий `SpawnFaceoff(distance)`.
- `SoundReactionPoseTests`: базовый новый контракт звука обновляет план 1; здесь добавить, что fast-lock не срывается звуком.
- `WeaponHoldStateMappingTests`: `HipFire.CanShootFromPose()` не менять. Fast-move запрет проверять отдельно через `IsWeaponReadyToFire`, не переписывая смысл enum.
- `RoutePlanHoldTests`, `SquadMoveTests`, `GroupFormationPlayModeTests`: добавить/обновить tier, wait, queue и group sync без новой дублирующей сцены.
- Пересекающиеся тесты Aim Chain прогонять после интеграции обоих планов один раз; не поддерживать две версии ожиданий.

### 16.6. Как запускать

Сначала точечно:

1. EditMode: FastMoveReadyPolicy + MoveClickTierPolicy + GroupMoveSession.
2. PlayMode: FastMoveReadyPlayModeTests.
3. Затем пересекающиеся Aim/pose/fire/facing suites.
4. Затем весь EditMode и весь PlayMode.

Через Unity Test Runner: выбрать EditMode или PlayMode → Run All, при отладке использовать фильтр по имени fixture.

Пример batch-команд для установленного редактора проекта:

```bat
Unity.exe -batchmode -projectPath "D:\UnityProjects\My project 001" -runTests -testPlatform EditMode -testResults "TestResults-fastmove-editmode.xml" -quit
Unity.exe -batchmode -projectPath "D:\UnityProjects\My project 001" -runTests -testPlatform PlayMode -testResults "TestResults-fastmove-playmode.xml" -quit
```

`Unity.exe` заменить на полный путь редактора версии проекта. Результаты смотреть в XML и Console; красные тесты нельзя чинить ослаблением fire/safety gates или возвратом ручного боевого Aiming без цели.

## 17. Ручная проверка результата

Новую сцену не строить. Использовать TestArena для одиночного юнита и FormationTestArena для группы. Включить debug только на выбранном юните.

| № | Действие | Что должно получиться |
|---:|---|---|
| 1 | Одинарный, двойной, тройной ПКМ по одной точке | Walk → Run → Sprint без задержки второго клика и без лишних waypoints; линия Sprint отличается |
| 2 | Третий клик по другой точке и после окна | Новая предсказуемая последовательность, случайного Sprint нет |
| 3 | Начать Run/Sprint из каждой позы | Юнит встаёт при необходимости, оружие NotReady, Animator использует правильный clip |
| 4 | Переключать Run↔Sprint на активном маршруте | Нет опускания/подъёма restore, маршрут и цель не пересчитываются заново |
| 5 | Показать близкого и дальнего противника во время Sprint | Юнит продолжает Sprint, NotReady, выстрелов нет; после остановки близкий HipFire, дальний acquire/Aiming |
| 6 | Дать звук/доклад и обстрелять без тяжёлого ранения | Нет автоматической остановки, стрельбы на бегу или разворота с маршрута |
| 7 | Нажать готовность во время Run/Sprint | Walk + HipFire; оставшиеся сегменты Walk; после прибытия старый режим не восстанавливается |
| 8 | Дать ручной огонь по близкой цели во время Sprint | Сначала Walk и визуальная готовность, затем разрешённый HipFire; выстрела на бегу нет |
| 9 | Повторить по дальней цели | Нет дальнего HipFire; юнит идёт Walk, переходит в Aiming и стреляет только после всех гейтов |
| 10 | Повторить с Hold/RoE, союзником на линии огня и пустым магазином | Движение меняется по явной команде, но выстрел корректно запрещён существующей причиной |
| 11 | Спринтовать из Observe, затем остановиться | Observe отменён и сам не возвращается; нет down/up лишних переходов |
| 12 | Проверить proximity, prone/crouch, reload и HardStop | Приоритеты соответствуют таблице; нет двойного restore и спама |
| 13 | Остановиться на route wait, затем продолжить fast-сегмент | Во время ожидания обычная поза и реакции; при продолжении новый fast snapshot |
| 14 | Истощить и восстановить стамину | Истощение → Walk + актуальная поза; recovery само не включает Sprint |
| 15 | Группа: Run, затем Sprint | Run держит синхронизацию, Sprint растягивается; путь/слоты не перестраиваются при tier-only смене |
| 16 | Ready/fire в групповой сессии | Вся связанная сессия Walk, синхронизация возвращается, queued tiers не противоречат активному |
| 17 | Сравнить Run 4.69 и Sprint 5.88 | На крейсере скольжение заметно меньше; замедления группы/стамины используют существующий playback sync |
| 18 | Проверить debug и Console | Видны tier, savedWanted, wanted/effective, exit reason и fireGate; повторного спама нет |

Для каждого боевого сценария фиксировать не только видео/визуальный результат, но и число выстрелов, ammo, tier, EffectivePoseState, WantedMode и exit/fire reason.

## 18. Критерии готовности и приёмки

### 18.1. Поведение

- [ ] Walk/Run/Sprint доступны через предсказуемый ввод и меню.
- [ ] Run/Sprint имеют единые правила готовности и огня; отличаются скорость, клип и групповая синхронизация.
- [ ] Во время fast-lock обычная пехота NotReady, любой выстрел запрещён.
- [ ] Автоматические цель/звук/AI/fire discipline не срывают fast-move.
- [ ] Ручные ready/fire дают Walk + HipFire и отменяют старый restore.
- [ ] После fast-move восстанавливается WantedMode, а фактическая поза вычисляется по актуальной обстановке.
- [ ] Близкий HipFire и дальний Aiming работают по плану 1; дальний HipFire не появляется.
- [ ] Run↔Sprint и повторные события не вызывают restore/осцилляцию.
- [ ] Observe, proximity, prone, reload, wait, exhaustion, life и mount обрабатываются по таблице.
- [ ] После recovery Sprint сам не возобновляется.
- [ ] Групповой tier, queued route и активный драйвер не противоречат друг другу.

### 18.2. Тесты

- [ ] Все новые EditMode/PlayMode-тесты зелёные.
- [ ] Все затронутые существующие тесты зелёные после согласованных обновлений.
- [ ] Полный регресс не имеет новых падений относительно baseline.
- [ ] Нет красных ошибок, NaN и повторяющегося gate/CONFLICT-спама.
- [ ] Прямой вызов выстрела не обходит fast-move запрет и не расходует ammo.

### 18.3. Производительность

- [ ] Выполнены ограничения раздела 15 по Physics, vision, Update, allocations и навигации.
- [ ] Tier-only смена подтверждённо не вызывает path recalculation.
- [ ] Profiler fast-move прогон соответствует бюджету p95 ≤ baseline +3%.
- [ ] Нет повторных pose/vision/presentation уведомлений при неизменном состоянии.

### 18.4. Визуальный результат

- [ ] Скорости Run/Sprint синхронизированы в коде, prefab и трёх сценах.
- [ ] Нет постоянного скольжения крейсерского Sprint, сравнимого с прежними 0.343 м/шаг.
- [ ] Нет мгновенных лишних NotReady → старая Aiming → HipFire → Aiming цепочек.
- [ ] Руки/IK не дёргаются, Sprint line читается, группа ведёт себя согласно tier.

Работу можно принять только при выполнении всех четырёх блоков. «Анимация выглядит нормально» без боевых и навигационных проверок приёмкой не является.

## 19. Порядок реализации

1. **Зафиксировать контракт плана 1:** актуальные API, владельца EffectivePose, Observe и reset acquire/history. Не менять его решения из плана 2.
2. **Baseline:** текущие тесты, fast-move Profiler, число NavMesh/path и pose notifications.
3. **Подготовительный пакет:** input policy, tier-only route change, GroupMoveSession, меню/линия, скорости; EditMode.
4. **Чистая FastMoveReadyPolicy:** snapshot, enter/exit/interrupt, причины, идемпотентность; все EditMode.
5. **Интеграция ready layer после Aim Chain:** fast-lock приоритет, запрет Run+Sprint fire, Observe cancel, WantedMode restore.
6. **Единый выход движения:** arrival, ForceWalk, HardStop, pending, stance, wait, exhaustion, blocking orders.
7. **Player ready/fire:** RTS-only источники, propagation Walk, GroupMoveSession; автоматический огонь не затрагивать.
8. **Aim Chain integration:** близкая/дальняя/потерянная цель после fast-move, актуальный acquire, отсутствие старого EffectivePose restore.
9. **Animator/скорости:** Run/Sprint ветки, существующий playback sync, prefab/scenes, визуальная проверка.
10. **PlayMode и общие тесты:** сначала fast suite, затем пересекающиеся suites одним согласованным обновлением.
11. **Ручная приёмка:** таблица раздела 17 с логами состояний и боеприпасов.
12. **Производительность и полный регресс:** повторный замер, удаление временных дублирующих веток, синхронизация планов 3–4.

На каждом этапе сначала тест чистого правила, затем интеграция. Не начинать с правок всех вызовов restore по отдельности: это сохранит старую проблему гонок.

## 20. Оценка, риски и принятые рекомендации

### 20.1. Оценка объёма

После стабилизации плана 1 объём умеренный, но затрагивает несколько контуров:

- подготовительный пакет ввода/маршрута/группы — примерно 1–1.5 рабочих дня;
- fast state и интеграция с движением/Aim Chain — примерно 1.5–2 дня;
- автотесты и обновление регрессии — примерно 1.5–2 дня;
- ручная приёмка и Profiler — примерно 0.5–1 день.

**Ориентир: 4.5–6.5 рабочих дня** при готовом контракте плана 1. Это оценка планирования, не обещание срока. Основная неопределённость — фактические изменения `UnitWeaponReadyHandsLayer` в текущей работе над Aim Chain.

### 20.2. Главные риски

| Риск | Оценка | Как план снижает риск |
|---|---|---|
| Конфликт с Aim Chain в ready layer | Высокий | План 1 задаёт владельца; план 2 добавляет только fast-lock и WantedMode snapshot |
| Гонки restore из разных точек движения | Высокий | Один идемпотентный Exit, события вместо проверки нулевой скорости |
| Автоматика принята за player fire | Высокий | Interrupt только в RTS-входах RtsUnitMember, не в общем FireController event |
| Случайный Sprint от быстрого re-target | Средний | Окно 0.35 с + same destination 0.75 м + меню «Спринт» |
| Рассинхрон группы и route queue | Средний | Единый SetMoveTier и propagation Walk, без detach в текущем объёме |
| Увеличение дистанции Sprint на стамине | Средний | Явно принять и проверить баланс; не менять скрыто drain |
| Остаточное скольжение старт/стоп | Низкий/средний | Не обещать ноль; использовать существующие loop и playback sync, новые клипы не требовать |
| Рост нагрузки | Низкий при соблюдении плана | Нет новых тиков, физики, сканов и path recalculation; counters + Profiler |

### 20.3. Рекомендации, которые сразу включены в объём

- **Ручной огонь срывает Sprint, автоматический — нет.** Это убирает неоднозначность и не позволяет AI самому отменять приказ игрока.
- **Восстанавливать намерение, не старую позу.** Это главное условие совместимости с Aim Chain.
- **Намеренное ожидание не считать бегом.** Юнит на длительном wait должен нормально держать оружие и реагировать.
- **Не возобновлять Sprint после восстановления стамины.** Поведение остаётся управляемым и предсказуемым.
- **Не пересчитывать путь при смене Run/Sprint.** Это одновременно дешевле и устраняет визуальные рывки маршрута.
- **Групповую сессию переводить в Walk целиком при player interrupt.** Это дешевле и понятнее, чем скрытое разделение группы.
- **Использовать существующий Animator playback sync.** Никакой новой кадровой подсистемы не требуется.
- **Диагностировать причину выхода и запрета выстрела.** Приёмка должна опираться на состояние и события, а не только на внешний вид.

### 20.4. Осознанно не включать

- Новую мораль, автоматический Retreat/Flee и under-fire decision making — план 3.
- Разделение GroupMoveSession при частичном interrupt.
- Расход стамины за метр и новую балансировку усталости.
- Новые SprintStart/SprintStop анимации и root motion.
- Изменение точности, урона, отдачи, AimProgress и правил HipFire range.
- Отдельную новую сцену приёмки fast-move.

## 21. Итоговый результат

После реализации юнит должен вести себя как один последовательный боец:

- быстро выполняет явный Run/Sprint и не пытается стрелять с опущенным оружием;
- не срывает приказ из-за автоматической цели, звука или fire discipline;
- по явной команде игрока переходит к Walk + HipFire и затем действует по общей боевой цепочке;
- не стреляет от бедра по дальней цели и не обходит safety-гейты;
- после остановки не воскрешает устаревший Aiming, а реагирует на текущую цель и дистанцию;
- не дёргает позу при Run↔Sprint, pending и повторных событиях;
- предсказуемо взаимодействует с группой, ожиданием, стаминой, proximity, Observe и stance;
- использует существующие движение, восприятие, стрельбу и Animator без дополнительной регулярной нагрузки.

## 22. Статус реализации на 2026-12-11

### 22.1. Сделано

**Чистые policy и EditMode**
- `Assets/_Scripts/Unit/FastMoveReadyPolicy.cs`: snapshot WantedMode + peaceful NotReady, Begin/Keep/End, restore/clear reasons, player interrupt counters, `FastMovePoseOverlay` (fast-lock выше prone/peaceful/proximity).
- `Assets/_Scripts/Unit/MoveClickTierPolicy.cs`: Walk/Run/Sprint-классификация, окна двойного/тройного клика, same-point 0.75 м, проверка per-slot destinations, X-модификатор.
- `FastMoveReadyPolicyTests` (27 кейсов), `MoveClickTierPolicyTests` (12), `GroupMoveSessionTierTests` (5).

**Маршрут, tier, группа**
- `GroupMoveOrder.WithMoveTier`, `GroupMoveQueuedContext.WithOrder`.
- `GroupMoveSession`: изменяемый `Order`, `SetMoveTier`, `IsCohesionSyncEnabled`, сброс multipliers; ReferencePath/слоты не перестраиваются.
- `QueuedGroupMoveCoordinator.SetOrderTier`.
- `RtsUnitMember.TryUpgradeMoveTargetToTier` + совместимый `TryUpgradeMoveTargetToRun`: active/smoothing/queued/group context, без ResetPath/SetDestination/CalculatePath.
- `ResolveScheduledNavTier`: pending Run-приказ исполняется как Sprint после тройного клика.
- `ApplyLocomotionRouteOrder`: tier-only путь для активного сегмента.
- `PropagateLocomotionToRemainingRoute`: обновляет и групповые контексты.
- Sprint-линия отдельного цвета/ширины.
- Скорости: Run 4.69, Sprint 5.88 в коде, `Unit.prefab`, `SampleScene`, `FormationTestArena`, `TestArena`.

**Ввод**
- Тройной ПКМ: 0.35 с, второй и третий клик только по той же точке 0.75 м; четвёртый+ не создаёт дубликат.
- X + ПКМ (configurable `m_SprintModifierKey = Key.X`): Sprint с одиночным/двойным/тройным кликом.
- Пункт меню «Спринт».
- Пункт паузы: Shift = очередь waypoint, Sprint = тройной ПКМ или X+ПКМ (EN/RU).

**Готовность, движение, игрок**
- `UnitWeaponReadyHandsLayer`: единый fast-lock, snapshot один раз, эффективный NotReady, запрет огня для Run и Sprint, очистка Observe/acquire, ClearWithoutRestore для weapon/life/mount/blocking action, counters и debug-поля.
- `UnitNavLocomotionDriver`: единый Begin/End, path-preserving `SetMoveTier`, pending tier > Walk, Exhausted reason, один Exit на прибытие/HardStop.
- `RtsUnitMember.RequestPlayerCombatInterrupt`: Walk + HipFire, весь queued-маршрут Walk, групповая сессия Walk, hard-busy gates; возвращает true только если fast-lock реально был.
- `StartFiring`/`TryFireSingleShot` вызывают interrupt до FireController.
- Смена стойки завершает fast-move; уже истощённый юнит не получает transient fast-lock.
- `UnitClickToMove`/`UnitStamina` передают причины выхода.

**Тесты (итог 2026-12-11)**
- EditMode: **429/429 passed** (полный набор). `PerfDiagAllocTests` получил `[OneTimeSetUp]`-прогрев первого `GC.GetTotalMemory(false)`, чтобы 8 КБ инициализации Mono не считались утечкой.
- PlayMode: **201/201 passed** в batchmode с фильтром `!FacingBoneMatrixDiagnosticsTests`. Сам `FacingBoneMatrixDiagnosticsTests` в batch зависает — запускать отдельно в Editor/Test Runner.
- Затронутые наборы зелёные: `FastMoveReadyPlayModeTests` 30/30, `WeaponEngagementPosePlayModeTests` 14/14, `FacingContinuityTests` 61/61, `SquadCombatTests` 8/8, `GroupFormationPlayModeTests` 9/9, `SquadMoveTests` 6/6, `RoutePlanHoldTests` 6/6, `SoundReactionPoseTests` 6/6, `WeaponHoldSuppressionTests` 2/2, `SquadSelectionPlayModeTests` 5/5.
- Прежние harness-падения plan 1 (FacingContinuity/SquadCombat) в текущем HEAD больше не воспроизводятся.

**Закрытые сценарии §16.4/16.5 (новые PlayMode-кейсы)**
- `FastMoveReadyPlayModeTests`:
  - death/unconscious/weapon changed → ClearWithoutRestore без старого restore;
  - Observe → fast → stop: observation не возвращается;
  - ImmediateThreat без hard life event: tier/lock/pose/ammo не меняются;
  - реальный `UnitWeaponFireDisciplineController` во время fast: план сбрасывается, нет `StartFiring`, расхода патронов и player interrupt;
  - ручной fire по близкой цели из Run → Walk + HipFire, выстрел только после pose/aim gates;
  - interrupt → новый fast берёт свежий HipFire snapshot;
  - калибровка Run 4.69 / Sprint 5.88;
  - far-target кейс проверяет, что snapshot хранит WantedMode, а не effective Aiming;
  - переход на промежуточной точке с TurnOnArrival-разворотом не снимает fast-lock и не публикует HipFire;
  - серия Run→Sprint→Run держит один lock/snapshot и NotReady на всех кадрах.
- `SoundReactionPoseTests`: fast-lock переживает звук, поза остаётся NotReady.
- `RoutePlanHoldTests`: fast-маршрут с намеренным wait даёт один Exit с `RouteWait` и restore, следующий fast берёт новый snapshot.
- `SquadMoveTests`: Run→Sprint→Walk меняет только tier/sync; ReferencePath, слоты и resolved destinations не перестраиваются.
- `GroupFormationPlayModeTests`: mount во время fast → ClearWithoutRestore (`Mount`).

**Code-review §22.2.8**
- `IsWeaponReadyToFire` запрещает и Run, и Sprint, включая pending fast-lock; не-fast Run-кейсы покрыты существующими fire-тестами.
- Групповая семантика подтверждена: вся `GroupMoveSession` уходит в Walk, HipFire получает только явно commanded юнит.
- При fast-lock Aim Chain переводится в Suppressed, `ResetCombatHistory` очищает acquire/target history; fast-lock в overlay важнее prone/peaceful/proximity.
- Повторный Begin/Keep не публикует pose/vision/presentation уведомления и не перезаписывает snapshot.
- Исправлено: player interrupt задаёт HipFire до единственного refresh, поэтому нет цепочки NotReady → старый WantedMode → HipFire в одном кадре.
- Исправлено: смерть/knockout не могут восстановить старую позу через `HardStop` — `EndFastMoveReadySuppression` конвертирует restore-reason в `Life`/`Mount` по фактическому life/mount state.
- Исправлено: mount очищает fast явно из `UnitVehicleMountState.Mount`, потому что компонент добавляется в рантайме и событие `MountStateChanged` могло быть пропущено подпиской ready layer.
- Исправлено: промежуточный facing-turn больше не вызывает `driver.HardStop()`; добавлен `PauseNavForRouteTransition`, а `TryEndFastMoveWhenStopped` не завершает fast, пока впереди есть fast-сегмент, идёт разворот/smoothing arc или активная точка ещё не достигнута. Это убирает кадр HipFire при переходах Run↔Sprint и на стыках сегментов.

### 22.2. Осталось

1. **Ручная приёмка §17** (18 сценариев) в Editor/игре: фиксировать tier, ammo, EffectivePose, WantedMode, exit reason и fireGate; проверить Sprint-линию, скорости, группу и Console на отсутствие CONFLICT/gate-спама.
2. **Производительность §15**: baseline + fast-move Profiler/counters, минимум 3 повтора, p95, GC Alloc, `navSetDestination`/`navResetPath`/`navPathQueries`, число Physics/LOS/LOF, 0 path recalculation на tier-only. `PerfBenchRunner` уже даёт Idle/Move/Combat/AiCombat и JSON с p50/p95/GC/PerfDiag; для полного §15 нужен отдельный fast-сценарий (Run↔Sprint, ready/fire interrupt, группа) либо ручной Profiler-прогон. Wall-clock assertions в автотесты не добавлять.
3. **Проверка в Editor, не только batchmode**: presentation/aim/IK, `FacingBoneMatrixDiagnosticsTests`, визуальный fast-lock и таблица §17.
4. **Финальная ручная визуальная проверка**: отсутствие лишних NotReady→HipFire→Aiming цепочек, корректный Sprint-clip/линия, поведение группы после tier-only смены.
