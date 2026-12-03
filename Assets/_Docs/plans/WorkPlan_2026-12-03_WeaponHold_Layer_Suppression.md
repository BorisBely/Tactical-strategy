# WorkPlan 2026-12-03: WeaponHold — подавление слоя по состояниям

> Статус: реализовано 2026-12-03. Проверено: EditMode 102/102, PlayMode 14/14, компиляция без ошибок.
> Контекст: `WeaponHold` — последний слой Animator с маской на правую руку, из-за чего он перекрывает Driving, GrenadeThrowStart, Seat_relax, Medkit_Hands, reload-клипы и т.д.
> Цель: управлять владением правой рукой через явное подавление слоя, не меняя порядок слоёв.

## 1. Причина

`WeaponHold` — последний слой Animator (index 9) с маской на правую руку. Он перекрывает правую руку всех слоёв ниже, пока weight > 0. `UnitEquippedWeaponPose` выключает его только для `NotReady`, ракетницы и турели. Водитель, litter и граната оставляют `LowReady/Aiming`, поэтому WeaponHold остаётся weight 1. Правая рука IK для пехоты принудительно обнулена (`AnimatorHandIk.cs:931-940`), значит руку ведёт именно этот слой.

Порядок слоёв не меняем: `WeaponHold` должен оставаться последним, иначе сломается обычный hold. Управляем не порядком, а владением слоем через явное подавление.

## 2. Матрица владения правой рукой

| Состояние | Кто ведёт правую руку | WeaponHold weight | Причина подавления |
|---|---|---:|---|
| LowReady / HighReady / Aiming / HipFire | WeaponHold | 1 | нет |
| NotReady | base body | 0 | уже есть |
| Driver | `Carried_Pose` / `Driving` | 0 | `VehicleSeat` |
| Litter / лежачий | `Carried_Pose` / `Laying Sleeping` | 0 | `VehicleSeat` |
| Gunner | `Carried_Pose` / `Stand_Gunner` + turret IK | 0 | `VehicleSeat` |
| Пассажир не готов | `Vehicle_Passenger_Hands` / `Seat_relax` | 0 | `VehicleSeat` |
| Пассажир готов | `Seat_aim` + WeaponHold | 1 | нет |
| Бросок гранаты | `Aim_Point` / `GrenadeThrowStart` | 0 | `GrenadeThrow` |
| Перезарядка / затвор / магазин | `Aim_Point` reload / `Magazine_Loading_Hands` | 0 | `WeaponAction` |
| Самостабилизация / стабилизация другого | `Medkit_Hands` | 0 | `Medical` |
| Переноска раненого (носильщик) | `Medkit_Hands` / `Fireman'sCarry` | 0 | `CarryActor` |
| Переносимый раненый | `Carried_Pose` | 0 | `ExternalCarry` |
| Ракетница / турель | существующие правила | 0 | уже есть |
| Drag | `Drag_LeftHand` (левая), правая может держать оружие | без изменений | не трогаем без отдельного решения |

Проверено: `Driving`, `Laying Sleeping`, `Seat_relax`, `Seat_aim`, `Stand_Gunner*`, `heal*`, `Fireman'sCarry*`, `Stand_*Reload*`, `Stand_Reload_Mag` содержат кривые правой руки и пальцев. При выключении WeaponHold рука не останется без анимации — её поведёт клип действия.

## 3. Механизм подавления

### 3.1. API в `UnitEquippedWeaponPose`

Добавить:

```csharp
[System.Flags]
public enum WeaponHoldSuppressReason
{
    None = 0,
    VehicleSeat = 1 << 0,
    GrenadeThrow = 1 << 1,
    WeaponAction = 1 << 2,   // reload, bolt, magazine
    Medical = 1 << 3,
    CarryActor = 1 << 4,
    ExternalCarry = 1 << 5,
    ExternalMedical = 1 << 6
}

public bool IsWeaponHoldSuppressed { get; }
public void SetWeaponHoldSuppressed(WeaponHoldSuppressReason reason, bool suppressed);
```

Правила:

- `SetWeaponHoldSuppressed` меняет только свой бит, не сбрасывает чужие причины.
- При переходе из 0 в любое значение — сразу `SetLayerWeight(m_WeaponHoldLayerIndex, 0f)`, чтобы текущий кадр не показывал старую руку.
- При снятии последней причины — не ставить weight 1 вручную. Дать `UpdateWeaponHoldLayerWeight` плавно вернуть вес за обычный blend time. Это убирает рывок после броска/перезарядки.
- `ShouldShowWeaponHoldLayer` возвращает false, если:
  - `IsWeaponHoldSuppressed`;
  - pose == `NotReady`;
  - ракетница/турель;
  - `MainWeaponRoot == null`;
  - `MainWeaponRoot.gameObject.activeInHierarchy == false` — новое условие. Любая система, скрывшая оружие через `SetMainWeaponVisualActive(false)`, автоматически снимет WeaponHold.
- `ApplyWeaponHoldImmediate` и `UpdateWeaponHoldLayerWeight` обязаны проверять `ShouldShowWeaponHoldLayer`, а не только pose.
- В `OnDisable` слоя принудительно поставить weight 0, чтобы при выключении компонента слой не остался активным.

### 3.2. Автоматические причины

В `UnitEquippedWeaponPose.Update` (execution order 64, уже после большинства контроллеров) вызывать `RefreshActionSuppression()`:

```csharp
SetWeaponHoldSuppressed(WeaponAction,
    (m_WeaponReload != null && m_WeaponReload.IsReloadBusy) ||
    (m_MagazineLoading != null && (m_MagazineLoading.IsLoadingMagazine ||
                                   m_MagazineLoading.IsLoadingAllMagazines)));

SetWeaponHoldSuppressed(Medical,
    (m_SelfStabilization != null && m_SelfStabilization.IsHealPresentationActive) ||
    (m_StabilizeOther != null && m_StabilizeOther.IsHealPresentationActive));

SetWeaponHoldSuppressed(CarryActor,
    m_BusyState != null && m_BusyState.HasReason(UnitBusyState.BusyReason.CarryingFallen));

SetWeaponHoldSuppressed(GrenadeThrow,
    m_GrenadeThrow != null && m_GrenadeThrow.IsThrowAnimPlaying);
```

Ссылки получать через существующие поля + fallback `ComponentLookup.SelfOrParent`, чтобы не требовать ручной настройки prefab. `VehicleSeat` и внешние причины ставятся явно владельцами состояний.

### 3.3. Внешние причины для других юнитов

- `UnitFiremanCarryController` при `AttachVictim` находит `UnitEquippedWeaponPose` у жертвы, ставит `ExternalCarry = true`; при `DetachVictim`/отмене/`OnDisable` — снимает.
- `UnitStabilizeOtherController` при старте сессии ставит `ExternalMedical = true` цели лечения; при завершении/отмене/`OnDisable` — снимает. Хранить ссылку на целевой `UnitEquippedWeaponPose`, чтобы снять у старой цели при смене.

## 4. Изменения по файлам

### 4.1. `Assets/_Scripts/Inventory/UnitEquippedWeaponPose.cs`

- Добавить enum, маску причин, `SetWeaponHoldSuppressed`, `IsWeaponHoldSuppressed`.
- Добавить `RefreshActionSuppression()` и ссылки на reload/mag/self-stabilization/stabilize-other/busy/grenade.
- Обновить `ShouldShowWeaponHoldLayer`, `ApplyWeaponHoldImmediate`, `UpdateWeaponHoldLayerWeight`.
- В `OnDisable` обнулить weight слоя.

### 4.2. `Assets/_Scripts/Inventory/UnitEquipment.cs`

- Добавить `public bool IsMainWeaponVisualActive => m_MainWeaponInstance != null && m_MainWeaponInstance.activeInHierarchy;`.
- Использовать в `UnitEquippedWeaponPose.ShouldShowWeaponHoldLayer`.

### 4.3. `Assets/_Scripts/Vehicle/UnitVehicleSeatPoseController.cs`

- Использовать уже существующее поле `m_EquippedWeaponPose` (`:53`, `:760`), добавить fallback-резолв.
- `ApplyDriverPose`: сначала `SetWeaponHoldSuppressed(VehicleSeat, true)`, затем существующий `SetReadyWanted(false)`.
- `ApplyLitterPose`: `VehicleSeat = true`; скрыть основное оружие (`SetMainWeaponVisualActive(false)`), чтобы оружие не висело в руке лежачего.
- `ApplyGunnerPose`: `VehicleSeat = true`.
- `ApplyPassengerPose`: `VehicleSeat = true` (пассажир начинает не готов).
- `SyncPassengerReadyState`: при `wantsReady == true` снять `VehicleSeat`, при `false` — поставить.
- `ClearSeatPose`: снять `VehicleSeat` после восстановления состояния.
- Заменить `m_HadReadyWanted` на точное восстановление: сохранять `WantedMode` и `IsPeacefulNotReady`, после выхода вернуть ровно их. Это убирает превращение HighReady/HipFire/NotReady в Aiming/LowReady.
- Ввести `m_BaseLayerZeroed` и сохранять/восстанавливать base layer weight только если реально обнуляли. Это исправляет gunner и случай отсутствующего `Vehicle_Passenger_Hands`.
- Убрать безусловный `SetLayerWeight(m_AimLayerIndex, 1f)` в `ClearSeatPose`. Сохранять/восстанавливать точный вес Aim-слоя; не перетирать значение, выставленное `UnitWeaponAiming`.

### 4.4. `Assets/_Scripts/Unit/UnitGrenadeThrowController.cs`

- Добавить `[SerializeField] UnitEquippedWeaponPose m_EquippedWeaponPose` и fallback-резолв.
- В `WaitTurnThenThrow` перед `SetTrigger`: сохранить текущий вес Aim-слоя, поставить 1, включить `GrenadeThrow`.
- В `FinishThrow` и `CancelThrow`: снять `GrenadeThrow`, восстановить сохранённый вес Aim-слоя вместо `0`.
- В `AnimationEvent_GrenadeShowWeapon` добавить проверку `m_CurrentPhase == GrenadeThrowPhase.Animating`, иначе не показывать оружие и не возобновлять NavMesh.
- В `CanStartThrow` добавить запрет:
  - `UnitVehicleMountState.IsMounted`;
  - `UnitEquipment.IsOperatingVehicleTurret`.
- Бросок из машины запрещён полностью; отдельный верхний слой для него не делаем.

### 4.5. `Assets/_Scripts/Unit/UnitWeaponReadyHandsLayer.cs`

- В `Update` перед обработкой E/Ctrl+E блокировать смену позы, если `UnitBusyState` содержит `Throw`, `Reload`, `SelfStabilization`, `StabilizeOther`, `CarryingFallen`.
- Это не даёт сменить WeaponHold/готовность в середине броска, перезарядки, лечения или переноски. Позу после действия не теряем — она менялась бы только по завершении.

### 4.6. `Assets/_Scripts/Unit/UnitFiremanCarryController.cs`

- При `AttachVictim` поставить `ExternalCarry` жертве.
- При `DetachVictim`, отмене и `OnDisable` снять.
- Носильщик уже покрывается `CarryActor` через `BusyState.CarryingFallen`; отдельный вызов ему не нужен.

### 4.7. `Assets/_Scripts/Health/UnitStabilizeOtherController.cs`

- При старте лечения цели поставить `ExternalMedical` её `UnitEquippedWeaponPose`.
- При завершении, отмене, смене цели и `OnDisable` снять.

### 4.8. Прочие контроллеры

`UnitWeaponReloadController`, `UnitMagazineLoadingController`, `UnitSelfStabilizationController` менять не нужно: `UnitEquippedWeaponPose` читает их публичные `IsReloadBusy` / `IsLoadingMagazine` / `IsHealPresentationActive`.

## 5. Маска WeaponHold

Проверено после реализации: `WeaponHold_HandsMask.mask` уже содержит `RightArm` (6) + `RightFingers` (8), без `LeftFootIK`. Регенерация не требуется.

Для защиты от регрессии:

1. В `UnitAnimControllerWeaponHoldSetup.Validate` добавлены проверки:
   - `RightArm == true`;
   - `RightFingers == true`;
   - `LeftArm == false`;
   - `LeftFootIK == false`;
   - `WeaponHold` — последний слой;
   - `defaultWeight == 0`.
2. Это же закреплено в EditMode-тесте `WeaponHoldLayer_HasPoseStatesAndRightArmMask`.

## 6. Тесты

### EditMode

- `WeaponHoldLayer_HasPoseStatesAndRightArmMask`:
  - слой последний;
  - weight 0;
  - маска ровно `RightArm + RightFingers`;
  - нет `LeftArm` и `LeftFootIK`;
  - все четыре состояния на месте.
- Тест на композицию причин подавления, если вынести маску в отдельный plain struct. Иначе покрыть PlayMode-тестом.

### PlayMode

- Driver: посадить, проверить `WeaponHold weight == 0`, `Carried_Pose == 1`; высадить — base weight восстановлен, WeaponHold вернулся.
- Litter: `WeaponHold == 0`, оружие скрыто, поза лежания играет.
- Gunner: `WeaponHold == 0`; после высадки base layer не остался 0.
- Passenger не готов: `WeaponHold == 0`, `Seat_relax`; готов: WeaponHold снова активен, `Seat_aim`.
- Grenade: во время `IsThrowAnimPlaying` `WeaponHold == 0`; после завершения/отмены вес восстановлен, Aim-слой не остался 0.
- Grenade from vehicle: `CanStartThrow() == false`.
- Reload / mag / bolt: во время действия `WeaponHold == 0`, правая рука из reload-клипа; после — вернулась.
- Self-stabilization / stabilize other: `WeaponHold == 0` у актора и цели; после — вернулась.
- Carry: у носильщика и жертвы `WeaponHold == 0`; после — вернулась.
- Обычные LowReady/HighReady/Aiming/HipFire: без изменений.

### Вручную

- SampleScene: водитель, пассажир, gunner, litter, бросок, перезарядка, магазин, лечение, переноска.
- Проверить, что после каждого действия нет рывка руки и оружие возвращается в правильную позу.

## 7. Критерии приёмки

- Ни в одном из перечисленных состояний `WeaponHold weight > 0`.
- В нормальных боевых позах WeaponHold работает как раньше.
- После завершения действия вес плавно возвращается, а не прыгает.
- После выхода из gunner/base layer восстанавливается, T-позы нет.
- Маска WeaponHold содержит правую руку и правые пальцы, без LeftFootIK.
- Бросок гранаты из машины невозможен.
- Порядок слоёв Animator не изменён.

## 8. Что не трогаем

- Drag: слой `Drag_LeftHand` управляет только левой рукой; правая может держать оружие. Если нужно освобождать и её — добавим `CarryActor`/`DraggingFallen`, но это отдельное решение.
- Ракетница и турель: существующие правила suppression уже работают.
- Ragdoll/unconscious: существующее отключение слоёв не меняем.

## 9. Порядок реализации

1. Добавить API подавления и проверку активного оружия в `UnitEquippedWeaponPose` / `UnitEquipment`.
2. Подключить водителя, litter, gunner, пассажира; исправить base/aim restore.
3. Подключить гранату и запрет броска в машине.
4. Включить автоматические причины для reload/mag/medical/carry; добавить внешние причины жертве и цели лечения.
5. Исправить маску и усилить валидацию/тесты.
6. Добавить блокировку E во время busy-действий.
7. Прогнать EditMode/PlayMode и ручные проверки.

## 10. Результат реализации

Изменены:

- `UnitEquippedWeaponPose` — маска причин подавления, `SetWeaponHoldSuppressed`, `IsWeaponHoldSuppressed`, автоматические причины reload/mag/medical/carry/grenade, проверка активного визуала оружия, мгновенный weight 0 при подавлении и плавный возврат при снятии.
- `UnitEquipment` — `IsMainWeaponVisualActive`.
- `UnitVehicleSeatPoseController` — подавление для driver/litter/gunner/passenger-not-ready, точное восстановление base layer и Aim-слоя, восстановление ready mode/peaceful, скрытие оружия у litter.
- `UnitGrenadeThrowController` — подавление на время броска, сохранение/восстановление веса Aim-слоя, запрет броска из машины/турели, guard для `AnimationEvent_GrenadeShowWeapon`.
- `UnitWeaponReadyHandsLayer` — блокировка E/Ctrl+E во время Throw/Reload/SelfStabilization/StabilizeOther/CarryingFallen.
- `UnitFiremanCarryController` — подавление WeaponHold у переносимого.
- `UnitStabilizeOtherController` — подавление WeaponHold у цели лечения.
- `UnitAnimControllerWeaponHoldSetup` — усиленная валидация маски.
- `WeaponHoldStateMappingTests` — проверка последнего слоя и точных частей маски.
- `WeaponHoldSuppressionTests` — PlayMode-проверка driver seat: suppression + weight 0 + release после `ClearSeatPose`.

Результаты:

- Компиляция Unity: без ошибок.
- EditMode: 102/102 passed.
- PlayMode: 14/14 passed.

## 11. Попутно найдено

- В `UnitGrenadeThrowController` методы `PlayThrowSound`, `GetProjectileSpawnPosition`, `TurnTowardTarget` нигде не вызываются — можно удалить или подключить отдельно. На конфликт слоёв не влияет.
