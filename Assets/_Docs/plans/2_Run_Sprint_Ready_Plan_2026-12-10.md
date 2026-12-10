# Run + Sprint: проблема, решение и план

Статус: **только план, реализация не начата**.  
Дата: 2026-12-10.

## 0. Очередь внедрения и конфликты

**Порядок внедрения: 2 из 4.** Выполняется после `1_Aim_Chain_Plan_2026-12-10.md`: цепочка прицеливания становится базовой моделью поз, fast-move встраивается поверх неё без повторной переделки restore-тестов.

Связанные планы:
- `1_Aim_Chain_Plan_2026-12-10.md` — модель HipFire/Aiming;
- `3_Combat_Chain_Rework_Plan_2026-12-10.md` — переработка боевой цепочки;
- `4_AI_Unit_QA_Plan_2026-12-10.md` — автотесты и ручная приёмка.

Связи:
- План меняет те же методы `UnitWeaponReadyHandsLayer`, что и Aim_Chain; перед стартом зафиксировать объединённый приоритет.
- `3_Combat_Chain_Rework_Plan_2026-12-10.md` использует итоговые tiers движения и позы fast-move: бой и ИИ не должны срывать Run/Sprint.
- Скорости и triple-click не конфликтуют с QA, но меняют тайминги приёмочных станций.

Конфликты с `1_Aim_Chain_Plan_2026-12-10.md` (в тексте плана не исправляются):
1. Приоритет: здесь fast-lock должен перебивать proximity-блок и авто-готовность; в Aim_Chain proximity стоит выше run/sprint suppression.
2. Restore: восстанавливать нужно `WantedMode`, а не эффективную позу Aiming; правило «после прибытия остаётся HipFire» переформулировать — позой управляет цепочка (с целью будет Aiming).
3. Автоматические запросы: здесь они не меняют позу в fast-move; в Aim_Chain появление цели автоматически поднимает из peaceful NotReady. Нужен признак «игрок/автоматика».
4. Игровой interrupt даёт Walk+HipFire, но в Aim_Chain огонь из HipFire запрещён — стрельба только после авто-Aiming.
5. Prone: здесь fast-move встаёт и уходит в NotReady; в Aim_Chain prone — исключение с Aiming; fast-lock должен победить.
6. Пересечение тестов с Aim_Chain (`FacingContinuityTests`, `SquadCombatTests`, `SoundReactionPoseTests`, `WeaponHoldStateMappingTests`): обновлять после цепочки, не дважды.

## 1. Проблема

1. В проекте уже есть аниматорный слой/состояние Sprint, но у спринта нет игрового ввода: двойной клик ПКМ выдаёт `MoveTier.Run`, Sprint доступен только программно.
2. Run и Sprint должны иметь одинаковые правила готовности оружия, огня, стойки, перезарядки и восстановления позы. Отличаться должна только синхронизация скорости отряда: Run синхронизируется, Sprint — нет.
3. Сейчас правила готовности для Run/Sprint разные и не соответствуют желаемому:
   - Run оставляет LowReady/HighReady, Aiming переводит в HighReady, HipFire в NotReady;
   - Sprint обрабатывается тем же кодом, но фактически блокируется только огонь;
   - при старте быстрого движения из боевой позы хотелось бы видеть NotReady и возврат исходной позы по прибытии.
4. Если игрок запрашивает готовность во время Run/Sprint, это не должно игнорироваться. Нужно перевести юнита в ходьбу, включить HipFire и отменить запланированный возврат позы по прибытии.
5. Автоматические запросы готовности (ИИ, звуковые тревоги, `TrySwitchNotReadyTo`) не должны срывать Run/Sprint.
6. Скорости движения Run и Sprint не соответствуют авторским скоростям клипов, из-за чего есть заметное скольжение стоп, особенно на спринте.

## 2. Принятые решения

- Двойной клик ПКМ остаётся **Run**.
- Тройной клик ПКМ по той же точке становится **Sprint**.
- Run и Sprint используют единые правила fast-move:
  - при старте из любой боевой позы оружие принудительно переходит в `NotReady`;
  - автоматическая готовность/ИИ/тревоги во время Run/Sprint не меняют позу и не срывают движение;
  - после остановки/прибытия без вмешательства игрока возвращается поза, которая была до старта Run/Sprint;
  - если до старта была NotReady — остаётся NotReady.
- Любой **игровой** запрос готовности во время Run/Sprint:
  - отменяет fast-move suppression и отложенный restore;
  - переводит движение в Walk;
  - включает **HipFire**, а не Aiming;
  - после прибытия поза не восстанавливается, остаётся HipFire.
- Явный выбор LowReady/HighReady/Aiming/Auto игроком во время быстрого движения по принятому правилу тоже приводит к HipFire.
- «Не готов» / peaceful NotReady не считается запросом готовности и не отменяет бег.
- Если оружия нет, запрос готовности не прерывает fast-move.
- Огонь во время Run/Sprint остаётся заблокированным автоматической логикой; если понадобится, чтобы огонь тоже прерывал бег в Walk+HipFire, это отдельное изменение.
- Скорости Run/Sprint выравниваются по авторским скоростям клипов.

## 3. Замеры клипов и скольжения

Методика: в `.anim` найдена кривая `RootT.z`, которая задаёт авторское продвижение корня за цикл. В рантайме `Animator.applyRootMotion = false` (`Assets\Scripts\Unit\UnitNavLocomotionDriver.cs:569`), поэтому кривая не двигает юнита, но точно показывает длину шага.

| Клип | Длительность | RootT.z за цикл | Авторская скорость | Текущая скорость | Расхождение |
|---|---:|---:|---:|---:|---:|
| `SprintFwdLoop` (Rifle/Stand) | 0.6333 с | 3.725 м | **5.88 м/с** | 4.80 | **22.5%** |
| `Run_F` (Rifle/Stand) | 0.6000 с | 2.811 м | **4.69 м/с** | 4.43 | **5.9%** |
| `Jog_Aim_F_Loop` | 0.7000 с | 2.145 м | 3.06 м/с | 3.06 | 0% |
| `Walk_F_Loop` | 1.2000 с | 1.435 м | 1.20 м/с | 1.19 | ~1% |
| `Walk_Aim_F_Loop` | 1.1667 с | 1.323 м | 1.13 м/с | 1.15 | ~2% |
| `CrouchWalk` | 1.2000 с | 1.058 м | 0.88 м/с | 0.72 | **22%** |
| `CrouchWalk_Aim_F_Loop` | 1.2000 с | 1.014 м | 0.85 м/с | 0.77 | **10%** |

Скольжение по шагам:
- Run: шаг 0.3 с; стопа проходит 1.405 м, юнит при 4.43 м/с — 1.329 м. Скольжение ≈ 0.076 м/шаг.
- Sprint: шаг 0.3167 с; стопа проходит 1.862 м, юнит при 4.80 м/с — 1.520 м. Скольжение ≈ 0.343 м/шаг.

Почему текущий код не компенсирует это автоматически:
- `RtsUnitMember.ApplyAnimatorSpeedVariation` ставит `Animator.speed = m_RuntimeMoveAnimatorSpeed × playbackSync`;
- `m_RuntimeMoveAnimatorSpeed` — случайный 0.97–1.03;
- на крейсерской скорости `playbackSync` ≈ 1, поэтому клип играет в 1x, а несоответствие номинальной скорости движению не исправляется.

## 4. Коррекция скоростей

Обязательно:
- `m_RunSpeed`: **4.43 → 4.69**;
- `m_SprintSpeed`: **4.80 → 5.88**.

Где менять:
- дефолты полей: `Assets\Scripts\Unit\UnitNavLocomotionDriver.cs:84–107`;
- `Assets\Prefabs\Characters\Unit.prefab:8189–8199`;
- `Assets\Scenes\SampleScene.unity:17620–17630`;
- `Assets\Scenes\Tests\FormationTestArena.unity:12003–12013`;
- `Assets\Scenes\Tests\TestArena.unity:11395–11405`.

Опционально, для полной согласованности (обсудить отдельно):
- `m_CrouchWalkSpeed`: 0.72 → 0.88;
- `m_CrouchWalkSpeedReady`: 0.77 → 0.85;
- `m_WalkSpeed`: 1.19 → 1.20;
- `m_WalkSpeedReady`: 1.15 → 1.13;
- `m_SprintSpeedNoWeapon`: 5.84 → 5.88–5.96.

Остаточные источники скольжения:
- старт/стоп используют loop-клипы, отдельных SprintStart/SprintStop в проекте нет;
- `GroupMoveSession` замедляет лидеров отряда, но анимация остаётся ~1x;
- случайный разброс скорости аниматора 0.97–1.03 даёт ±3%.

Возможное последующее улучшение: масштабировать playback от фактической скорости и natural speed клипа. В текущий объём не включено, так как принят вариант «выровнять скорости по клипам».

Балансовое следствие: спринт станет быстрее на 22.5%, а выносливость тратится за секунды, не за метры. На полной стамине юнит будет пробегать заметно больше.

## 5. Механика

### 5.1 Sprint на тройной ПКМ

- 1 клик ПКМ — Walk.
- 2 клика — Run, как сейчас.
- 3 клика — Sprint.
- Третий клик учитывается только в течение `m_TripleRightClickSeconds` (предлагается 0.35 с) и только по той же точке, чтобы не превращать случайный быстрый ре-таргет в спринт.
- Двойной клик не получает дополнительной задержки: второй клик сразу даёт Run; третий клик повышает заказ до Sprint.
- Если идёт активный Run по той же точке, третий клик апгрейдит его до Sprint через обобщённый `TryUpgradeMoveTargetToTier`.
- Если третий клик пришёл до RMB up второго клика, текущее Run-превью повышается до Sprint.
- Добавить в меню маршрута пункт «Спринт» рядом с «Бег».
- Добавить отдельный цвет/стиль линии пути для Sprint для видимости режима.
- Синхронизация отряда: Run — с синхронизацией, Sprint — без. Это единственное отличие правил.

Мировая практика: тройной клик в RTS почти не используется как командный ввод (обычно тройной клик — выбор всех юнитов типа/на экране). Дополнительно к тройному клику стоит дать пункт меню «Спринт»; при необходимости позже можно добавить хоткей/тумблер.

### 5.2 Единое fast-move состояние готовности

В `UnitWeaponReadyHandsLayer` заменить раздельные флаги Run/Sprint на единое состояние:
- `m_FastMoveReadyLocked` — быстрый приказ активен или ожидает;
- `m_RestoreReadyAfterFastMove` — нужно вернуть позу после остановки;
- `m_ModeBeforeFastMoveSuppression` — поза до старта Run/Sprint.

Правила:
- `SuppressReadyForFastMoveIfNeeded` вызывается и для Run, и для Sprint;
- любая боевая поза (LowReady/HighReady/Aiming/HipFire/Auto/rocket override) при старте fast-move переводится в NotReady;
- если поза уже NotReady, просто ставится lock без restore-флага;
- повторный вызов при активном lock не перезаписывает сохранённую позу;
- `TryGetLocomotionSuppressPose` получает общий fast-move mapping: любая боевая поза → NotReady;
- `ResolveWeaponReadyParameter` принудительно `false` при fast-lock, чтобы не включилась aim-ветка анимации;
- `IsWeaponReadyToFire` запрещает огонь при любом fast-move (Run и Sprint), а не только Sprint;
- `SuppressReadyForTurnIfNeeded` не должен поднимать HighReady во время fast-move;
- `SetProximityReadyBlock` может выставлять флаг, но эффективная поза остаётся NotReady из-за peaceful-приоритета; HighReady применится после остановки.

### 5.3 Автоматическая готовность во время Run/Sprint

- `CombatReadinessController`, ИИ, звуковые тревоги, `TrySwitchNotReadyTo`, `EnemyPatrolAI` не должны менять позу и срывать движение.
- Lock в `UnitWeaponReadyHandsLayer` блокирует публичные запросы боевых поз от автоматических систем.
- `CanReactFromNotReady` проверяет общий fast-lock, а не только Sprint.
- После остановки `TryRestoreReadyAfterFastMove` возвращает сохранённую позу; затем очередной тик ИИ сможет применить актуальное состояние готовности.

### 5.4 Игровой запрос готовности во время Run/Sprint

Любой игровой запрос готовности:
1. `BeginFastMovePlayerReadyInterrupt()` снимает lock, restore-флаг и сохранённую позу;
2. движение переводится в Walk;
3. Walk распространяется на оставшиеся команды маршрута;
4. если быстрый приказ висит как pending, pending-тиер тоже переводится в Walk;
5. активная `GroupMoveSession` переводится в тиер Walk, чтобы снова включилась синхронизация отряда;
6. применяется `WeaponPoseMode.HipFire` без повторного force-walk;
7. отложенное восстановление по прибытии не выполняется — остаётся HipFire.

Источники игрового запроса:
- E / кнопка «Готов» (`ToggleSelectedReady`, `CycleCombatPose`);
- `CommandSelectedReady` / `SetSelectedReady(true)`;
- явный выбор позы в панели/дебаге (`SetSelectedWeaponPoseMode`);
- выход из peaceful NotReady через Ctrl+E (`ToggleSelectedPeacefulNotReady`), если это повышение готовности.

Не считаются запросом готовности:
- `SetPeacefulCarryPose(NotReady)`;
- вход в peaceful NotReady;
- внутренние вызовы `SetReadyWanted` из arrow facing / group formation facing / других систем.

Важно: `RtsUnitMember.SetReadyWanted` также используется `ForceReadyForGroupManualFormationFacing`, поэтому player-флаг нужно прокидывать только из `RtsUnitSelectionManager` (или через параметр `_playerCommand`), а не делать interrupt глобальным.

### 5.5 Восстановление позы

- Без игрового вмешательства: Run/Sprint стартует из позы X → NotReady → прибытие/остановка → восстановление X.
- Если X была NotReady — остаётся NotReady.
- Если был игровой запрос готовности: Run/Sprint → Walk + HipFire; restore отменён; после прибытия HipFire сохраняется.
- Если после interrupt игрок снова закажет Run/Sprint, fast suppression сохранит HipFire и восстановит его после прибытия.
- При Run↔Sprint поза не восстанавливается; восстановление только при переходе в Walk/остановке/HardStop.

## 6. Изменения по файлам

### `Assets\Scripts\Unit\UnitWeaponReadyHandsLayer.cs`

- Единое fast-move состояние и mapping (раздел 5.2).
- `BeginFastMovePlayerReadyInterrupt()`.
- Lock для автоматических запросов.
- `IsWeaponReadyToFire`, `ResolveWeaponReadyParameter`, `CanReactFromNotReady` используют общий fast-lock.
- Обновить summary/комментарии и debug-логи.

### `Assets\Scripts\Unit\UnitNavLocomotionDriver.cs`

- Заменить раздельные вызовы suppression/restore Run/Sprint на единые.
- Не восстанавливать позу при переключении Run↔Sprint.
- Восстанавливать при переходе в Walk, остановке, HardStop, ForceWalk, смене стойки.
- Добавить перевод pending fast-приказа в Walk для готовности.
- Скорости: обновить дефолты `m_RunSpeed` и `m_SprintSpeed`.

### `Assets\Scripts\Unit\RtsUnitMember.cs`

- Обобщить `TryUpgradeMoveTargetToRun` в `TryUpgradeMoveTargetToTier`.
- Обновлять `m_ActiveMoveTier`, `QueuedCommand.MoveTier`, `GroupMoveQueuedContext.Order`.
- Player-методы готовности при fast-move вызывают interrupt и HipFire.
- `DowngradeActiveMovementTierForReady`:
  - активный и оставшийся маршрут → Walk;
  - pending-приказ → Walk;
  - групповая сессия → Walk;
  - юнит продолжает идти к той же точке.
- Внутренние вызовы готовности не прерывают fast-move.

### `Assets\Scripts\Unit\RtsUnitSelectionManager.cs`

- Тройной клик ПКМ.
- Хранение последнего закоммиченного тиера/времени/центра.
- Ранний коммит Sprint в `HandleRightMouseUp`.
- Обобщённый апгрейд Run→Sprint в `ExecuteWalkOrder` и `ShiftEnqueueMoveOrders`.
- Player-entry-points готовности используют interrupt-версии команд.
- Пункт меню «Спринт».

### `Assets\Scripts\Unit\GroupMoveSession.cs`

- Сделать `Order` изменяемым через `SetMoveTier(...)`, чтобы:
  - triple-click Run→Sprint отключал синхронизацию;
  - player ready interrupt переводил сессию в Walk и возвращал синхронизацию.

### `Assets\Scripts\Unit\UnitAnimatorWeaponMode.cs`

- Для tier Run всегда `Run_F_Loop`, для tier Sprint всегда `Sprint_F_Loop`, независимо от `WeaponReady` — защита от случайного кроссфейда в `Walk_Aim_F_Loop`.

### Аниматор

- Новые состояния не нужны: `Sprint_F_Loop` и переходы в/из Run/Walk/Idle уже есть.
- Проверить, что при `LocomotionTier = 2` и `WeaponReady = false` стабильно играет `Sprint_F_Loop`.

### Скорости

- `UnitNavLocomotionDriver.cs` дефолты.
- `Unit.prefab`.
- `SampleScene.unity`.
- `FormationTestArena.unity`.
- `TestArena.unity`.

### Тесты

- Обновить `BlueMidSegment_CrossingActivatesWhileRunning` и `...WhileSprinting` — они ожидают боевую позу во время fast-move, теперь там NotReady; перевести на Walk или проверять тело/корень.
- Добавить тесты на:
  - Run/Sprint из Aiming/LowReady/HighReady/HipFire → NotReady;
  - восстановление исходной позы после прибытия;
  - player ready во время Run/Sprint → Walk + HipFire и отсутствие restore;
  - AI/тревога во время Run/Sprint не меняет позу и тиер;
  - Run↔Sprint без восстановления позы;
  - triple-click апгрейд Run→Sprint и групповую сессию без sync;
  - player interrupt переводит групповую сессию в Walk;
  - опционально: тест-калибровка скоростей по `RootT.z`.

## 7. Ручной чек-лист

1. Run: скорость 4.69, скольжение заметно меньше.
2. Sprint: скорость 5.88, клип играет 1x, скольжение на крейсере практически ушло.
3. Двойной клик → Run, тройной по той же точке → Sprint.
4. Группа: Run синхронизирован, Sprint растягивается.
5. Старт из каждой готовой позы → NotReady; прибытие → возврат позы.
6. Игрок жмёт готовность во время Run/Sprint → ходьба + HipFire; после прибытия HipFire.
7. ИИ/тревога во время Run/Sprint → ничего не меняется; после остановки поза восстанавливается.
8. Маршрут после interrupt: все оставшиеся сегменты идут шагом.
9. Crouch/prone: встаёт, быстрое движение, после прибытия остаётся стоять.
10. Стамина: истощение → Walk + восстановление позы.
11. Меню маршрута: «Бег» использует Run, «Спринт» — Sprint.
12. Отдельный цвет линии Sprint.

## 8. Риски и открытые вопросы

- Во время быстрого движения любой явный игровой запрос позы (включая LowReady/HighReady/Aiming) даёт HipFire — это принятое правило. Если позже захочется уважать явный выбор, это меняется в одном месте.
- Огонь во время Run/Sprint сейчас остаётся заблокированным; если нужно, чтобы огонь тоже прерывал бег в Walk+HipFire, это отдельное решение.
- Синхронизация формации и усталость всё ещё могут давать скольжение, так как playback не привязан к фактической скорости; это следующий кандидат на улучшение.
- Скорость 5.88 м/с делает спринт заметно быстрее и меняет баланс дистанции на полной стамине.
- Прямой клавиатурный ввод на `Unit.prefab` отключён, поэтому triple-click и ready-interrupt делаются в RTS-путях; для не-RTS юнитов при необходимости добавим отдельно.
- Значения Crouch/Walk тоже имеют расхождения, но в текущий объём не входят; менять их стоит отдельным решением.
