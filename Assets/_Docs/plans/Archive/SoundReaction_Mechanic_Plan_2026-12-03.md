# План: реакция на звук и поза при стрельбе — 2026-12-03

Статус: реализовано 2026-12-04. Проверено: EditMode 119/119, PlayMode 20/20.

## 1. Цель

Разделить два независимых слоя:

- **слышимый звук для игрока** — остаётся обычным AudioSource;
- **звуковой контакт для AI** — отдельная дальность, отдельные правила, отдельная фильтрация.

Дополнительно:

- стрельба и услышанный бой являются сигналом тревоги, а не блокировкой поведения;
- юнит из `NotReady` переходит в боевой режим;
- юнит в боевом режиме уже насторожен и позу не меняет;
- поворот к звуку выполняется только если у юнита не задано направление взгляда (стрелка/ручной facing).

## 2. Итоговые правила

### Режимы

- **Не готов** — только `NotReady` (расслабленный idle с оружием).
- **Готов** — `LowReady`, `HighReady`, `Aiming`, `HipFire`.

### Своя стрельба

| Текущая поза | `StartFiring` | Во время огня | После огня |
|---|---|---|---|
| `NotReady` | сразу `HipFire`, если переход разрешён | поза живёт обычной логикой | поза не возвращается |
| `LowReady` | без изменений | без блокировок | без изменений |
| `HighReady` | без изменений | без блокировок | без изменений |
| `Aiming` | без изменений | без блокировок | без изменений |
| `HipFire` | без изменений | без блокировок | без изменений |

Важно:

- **никаких pose lock и отложенных запросов**;
- readiness и ручные команды могут менять позу в любой момент, в том числе во время огня;
- `ReadinessState` от выстрелов не меняется;
- поза до огня не восстанавливается;
- смерть/оглушение всегда сильнее любой позы.

Огонь из `LowReady`/`HighReady` в текущем fire gate невозможен (`CanShootFromPose` разрешает только `Aiming`/`HipFire`). Это поведение оставляем как есть.

### Услышанный выстрел/взрыв

- `NotReady` + переход разрешён → `HighReady` (юнит насторожился);
- если в этот момент нет явного направления взгляда → поворот корпуса в сторону `SoundPosition`;
- уже в `LowReady`/`HighReady`/`Aiming`/`HipFire` → ни поза, ни поворот не меняются;
- это только тревога: никакого полного пересчёта тактики, поиска укрытия или выбора цели от обычного выстрела.

## 3. Ограничения перехода из `NotReady`

Проверка выполняется один раз на событие, а не каждый кадр:

- оружие экипировано;
- юнит не в машине (`UnitVehicleMountState.IsMounted == false`);
- не оператор турели (`UnitEquipment.IsOperatingVehicleTurret == false`);
- не переносит и не тащит раненого:
  - `UnitBusyState` без `CarryingFallen` и `DraggingFallen`;
  - `UnitFallenDragController.IsDragging == false`;
  - `UnitFiremanCarryController.IsCarryingFallen == false`;
- не занят перезарядкой/снаряжением магазинов, броском, ракетницей, стабилизацией, сменой стойки, proximity-relax;
- не в спринте;
- эффективная поза действительно `NotReady` (не `HighReady` из-за proximity-блока, не `Aiming` из-за prone и т.п.).

Если условия не выполнены — остаётся `NotReady`, причина пишется в debug. Огонь из `NotReady` в этом случае не запускается.

## 4. Поворот на звук

Поворот выполняется только при переходе `NotReady → HighReady` из-за принятого звука и только если нет явного направления взгляда.

### Приоритет

```text
стрелка / ручное направление
> маршрутный facing
> бег/спринт
> визуальная цель
> поворот на звук
> обычное движение
```

Если стрелка появилась после звука — она сразу перебивает поворот на звук.

### Что считается явным направлением взгляда

Добавить в `RtsUnitMember` публичное свойство `HasExplicitLookDirection`, которое проверяет:

- `m_HasWantedFacing`;
- `m_IsInFacingTurn`;
- `m_ArrowPriorityPhase != None`;
- активные и очередь facing-стрелок;
- `m_PersistentFacingIndicator`;
- `IsRotatingToRouteFacing`;
- `OverrideFacingAngle` у locomotion/click-to-move.

Свойство должно возвращать `true` даже если боевая цель временно перебивает маршрутный facing: наличие стрелки важнее.

### Параметры поворота

- используется `SoundPosition`, а не реальный трансформ источника;
- поворот — только yaw корпуса, без прицеливания и стрельбы;
- длительность — 2 секунды (как у facing indicator), затем обычный facing;
- повторный звук не должен спамить поворотами: после первого перехода юнит уже не `NotReady`, поэтому новые тревоги не меняют позу и не запускают новый поворот.

## 5. Реализация

### 5.1. События огня

`UnitWeaponFireController`:

```csharp
public event Action FiringCommandStarted;
public event Action FiringCommandStopped;
```

События вызываются только на реальный переход `false → true` / `true → false`. На каждый патрон ничего не происходит.

### 5.2. Поза

`UnitWeaponReadyHandsLayer`:

- подписка на `FiringCommandStarted/Stopped`;
- подписка на звуковую тревогу от `DetectionProcessor`;
- метод `TrySwitchNotReadyTo(WeaponPoseState target)`;
- для огня: `TrySwitchNotReadyTo(HipFire)`;
- для звука: `TrySwitchNotReadyTo(HighReady)`;
- проверка `NotReady` + ограничения из раздела 3;
- без lock, без deferred-очереди, без восстановления позы.

`CombatReadinessController`, `ReadinessController`, `ReadinessPoseMath` не трогаем.

### 5.3. Событие звуковой тревоги

В `DetectionProcessor` добавить после `SoundReceptionGate`:

```csharp
public event Action<SoundEventType, Vector3> CombatAlertHeard;
```

Вызывается только для принятых `Gunshot`/`Explosion`, после фильтров видимости, команды и повторов. Позиция — `SoundPosition`.

### 5.4. Поворот

`UnitNavLocomotionDriver`:

- добавить `AlertFacingAngle` и `AlertFacingUntilTime`;
- метод `SetAlertFacing(float yaw, float duration)`;
- применять alert-facing в существующем `RunFacingSampled` после ручного/маршрутного facing, бега/спринта и визуальной цели, но перед обычным движением;
- по истечении 2 секунд очищать угол и один раз обновить facing;
- не добавлять новый `Update`;
- учесть alert-facing в fingerprint и оценке ошибки yaw, чтобы аниматор не дёргался.

`RtsUnitMember`:

- добавить `HasExplicitLookDirection` (см. раздел 4);
- не использовать `SelectedTarget.position` для звуковых контактов без aim point.

`UnitSpineHorizontalAim`:

- заменить `GetEngageableAimPointWorld()` на `TryGetEngageableAimPointWorld(out aimPoint)`;
- если точки нет — не поворачивать спину. Это защищает от ложного поворота к мировому началу координат при выбранном звуковом контакте без aim point.

## 6. Звук: дальности и фильтрация

### 6.1. Данные

`WeaponDefinition`:

- `m_AiGunshotAudibleRangeMeters`;
- `0` — использовать значение класса оружия;
- больше нуля — индивидуальное переопределение.

`WeaponAttachmentDefinition`:

- `m_AiGunshotRangeReduction = 0.65f`;
- применяется только для `AttachmentType == Suppressor`;
- компенсатор и другие дульные модули не влияют.

`SuppressedFireVolumeMultiplier`, `FireSoundVolume`, `WeaponFireSoundProfile.MaxAudibleDistance` и `EffectiveRangeMeters` не используются для AI-слуха.

### 6.2. Дальности

| Класс | Без глушителя | С глушителем |
|---|---:|---:|
| Pistol | 140 | 49 |
| SubmachineGun | 180 | 63 |
| Shotgun | 260 | 91 |
| Rifle | 300 | 105 |
| LightMachineGun | 340 | 119 |
| SniperRifle | 420 | 147 |
| HeavyMachineGun | 500 | 175 |
| AutomaticGrenadeLauncher | 450 | 158 |
| Unknown | 300 | 105 |

Формула:

```text
base = override > 0 ? override : classRange
final = hasSuppressor ? base * (1 - reduction) : base
```

Взрыв остаётся 500 м и от глушителя не зависит. Дозвуковой патрон дополнительно дальность не уменьшает.

### 6.3. Публикация и приём

`UnitWeaponFireAudio`:

- сохранить ограничитель публикации 0.25 с;
- один раз вычислить итоговую дальность по текущему оружию и первому глушителю;
- вызвать `WorldSoundHub.PublishGunshot(transform, barrelPos, range)`;
- обычный аудио-путь не меняется.

`WorldSoundHub`:

- публиковать только `Gunshot` и `Explosion`;
- шаги и попадания убрать из AI-слуха;
- сохранить фильтр своей команды;
- добавить пространственный индекс при количестве слушателей ≥ 32, иначе линейный проход.

`DetectionProcessor`:

- `SoundReceptionGate` на каждого слушателя;
- первый выстрел нового источника — сразу;
- повтор в спокойном состоянии — не чаще 0.5 с;
- в бою — не чаще 1.0 с;
- видимый источник — выстрел в слух не передаём;
- сдвиг > 20 м или рост уверенности ≥ 0.2 — внеочередное обновление, но не чаще 0.1 с;
- взрыв — всегда сразу;
- союзник — отбрасывается до всех проверок;
- записи старше N секунд и уничтоженные источники чистить в maintenance.

## 7. Оптимизация

- Всё по событиям: `StartFiring`, `StopFiring`, принятый звук. Нового `Update` нет.
- На патрон — ноль работы по позе и повороту.
- Проверка `NotReady` и ограничений — один раз на событие.
- Все ссылки кэшируются в `Awake/Bind`, без `GetComponent` в момент огня.
- Поворот на звук — один угол и один дедлайн, без списков и аллокаций.
- `Mathf.Sqrt` в звуке — только для реально услышавших.
- Никаких `Physics.OverlapSphere`, рейкастов и LINQ на выстрел.
- Обычный выстрел не вызывает `AIScheduler.MarkEmergency`, не перезапускает поиск и не переключает цель повторно.

## 8. Проверка

### EditMode

- `NotReady + fire → HipFire`.
- `LowReady/HighReady/Aiming/HipFire + fire → без изменений`.
- `NotReady + sound → HighReady`.
- `LowReady/HighReady + sound → без изменений`.
- Запреты: машина, турель, переноска, перезарядка, бросок, ракетница, стабилизация, спринт.
- Нет возврата позы после `StopFiring`.
- Смерть/оглушение всегда применяются.
- Повторные выстрелы не вызывают повторных смен позы.
- Readiness не меняется от выстрела.
- Звук: дальности, глушитель, gate, видимый источник, взрыв, шаги/попадания.
- `UnitSpineHorizontalAim` не поворачивается к цели без aim point.

### PlayMode

- Все переходы из таблицы на реальном `UnitTemplate`/`ArmedUnitTemplate`.
- Отсутствие блокировки: во время огня вызвать `SetPoseModeWanted(Aiming/LowReady)` → поза меняется сразу.
- AI и юнит без AI ведут себя одинаково.
- Машина/турель/переноска/перезарядка не переключаются.
- `NotReady + sound + нет стрелки` → `HighReady` и поворот к `SoundPosition`.
- `NotReady + sound + есть стрелка` → `HighReady`, yaw не меняется.
- Стрелка выдана после звука → сразу перебивает alert-facing.
- Через 2 секунды alert-facing снимается.
- `LowReady/HighReady/Aiming/HipFire + sound` → ни поза, ни yaw не меняются.
- Визуальная цель приоритетнее звука.
- Поворот использует `SoundPosition`, а не реальный трансформ источника (проверить на взрыве, где метатель и точка взрыва разнесены).
- Звуковые тесты: 300/301, 420/421, 105/106, 147/148 м; повторные выстрелы не обновляют контакт; видимый источник не обновляет слух; взрыв проходит всегда.
- Индекс совпадает с полным перебором; после прогрева нет GC-аллокаций.

## 9. Затрагиваемые файлы

- `Assets/_Scripts/Shooting/UnitWeaponFireController.cs`
- `Assets/_Scripts/Shooting/UnitWeaponFireAudio.cs`
- `Assets/_Scripts/Shooting/WeaponDefinition.cs`
- `Assets/_Scripts/Shooting/WeaponAttachmentDefinition.cs`
- `Assets/_Scripts/Shooting/UnitWeaponImpactVfx.cs`
- `Assets/_Scripts/Unit/UnitFootsteps.cs`
- `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`
- `Assets/_Scripts/Unit/UnitNavLocomotionDriver.cs`
- `Assets/_Scripts/Unit/UnitSpineHorizontalAim.cs`
- `Assets/_Scripts/Unit/RtsUnitMember.cs`
- `Assets/_Scripts/Unit/Vision/DetectionProcessor.cs`
- `Assets/_Scripts/Unit/Vision/WorldSoundHub.cs`
- `Assets/_Scripts/Unit/Vision/SoundEvidenceMath.cs`
- новый `SoundReceptionGate.cs`
- новый `SoundListenerSpatialIndex.cs`
- тесты в `Assets/_Tests/EditMode` и `Assets/_Tests/PlayMode`
