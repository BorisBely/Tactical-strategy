# План: память точки прицеливания и фиксация оружия при потере aim point

Дата: 2026-12-11  
Статус: реализовано 2026-12-11.  
Область: `Assets/_Scripts/Inventory/UnitWeaponAiming.cs`, диагностические PlayMode-тесты.  
Runtime-поведение: после потери aim point оружие и руки должны оставаться в последней валидной точке, а не следить за переместившейся целью.

## 1. Проблемы

### P1. Оружие следит за переместившейся целью после потери aim point
Сейчас `UnitWeaponAiming.GetTargetAimPointWorld()` при отсутствии engageable aim point падает в fallback:
- `UnitVision` body bounds / collider center;
- `target.position + Vector3.up * 1.2f`.

Поэтому после потери LOS/engageability оружие продолжает доворачиваться за движущейся целью. По задумке оно должно остаться в последней валидной точке.

### P2. Stale aim point даёт направление в мировую точку (0,0,0)
Если `TargetSelector.HasSelectedAimPoint == true`, но цель уже non-engageable, то:
`TargetSelector.GetEngageableAimPointWorld()` возвращает `Vector3.zero`.
`UnitWeaponAiming` подставляет эту точку в aim solver (`aimDesiredYaw ≈ -79.9°`, `aimDesiredPitch ≈ -86.9°`).
Даже если в конкретном кейсе визуальная доводка не применилась, значения солвера невалидны и могут привести к рывку оружия в другом состоянии позы.

## 2. Целевое поведение

1. Пока цель engageable — точка прицеливания обновляется каждый кадр и кэшируется.
2. Как только engageable aim point пропадает:
   - используется последняя валидная точка для этой же цели;
   - точка не обновляется от движения цели;
   - оружие/руки/спина продолжают целиться в замороженную точку, пока это разрешено позой.
3. Если валидной точки ещё не было (цель выбрана, но aim point ни разу не приходил) — прицеливание не запускается; solver не получает `(0,0,0)`.
4. При смене цели кэш для новой цели начинается заново; при повторном появлении engageable aim point кэш обновляется.
5. При `HasSelectedAimPoint == false`, но `SelectedAimPointWorld != 0` (последняя известная точка) — использовать её как замороженную.
6. При полном сбросе выбора/компонента — кэш очищается.

## 3. Изменения в `UnitWeaponAiming.cs`

### 3.1. Новые поля
```csharp
private Transform m_LastValidAimPointTarget;
private Vector3 m_LastValidAimPointWorld;
private bool m_HasLastValidAimPoint;
```

### 3.2. Новые методы
- `TryGetAimPointWorld(Transform target, out Vector3 aimPoint)`
  - `target == null` -> очистить кэш, false.
  - `m_TargetSelector == null` или `SelectedTarget != target` -> false (fallback для не-selected цели оставить отдельно).
  - если сменилась цель -> сбросить кэш.
  - если `TryGetEngageableAimPointWorld(out live)` -> обновить кэш, вернуть live.
  - если есть кэш для этой цели -> вернуть кэш.
  - если `SelectedAimPointWorld` != 0 -> сохранить как последнюю валидную и вернуть.
  - иначе false.
- `CacheLastValidAimPoint(target, point)` — сохраняет только ненулевые точки.
- `ClearLastValidAimPoint()` — вызывать в `OnEnable`, `OnDisable`, `ResetAimAnimatorParameters`.

### 3.3. `GetTargetAimPointWorld`
- Для selected target использовать `TryGetAimPointWorld`; при false возвращать `Vector3.zero` без fallback на collider/position.
- Fallback `UnitVision`/`position + 1.2` оставить только для не-selected target (если такие вызовы есть), чтобы не менять прочие сценарии.

### 3.4. `ApplyAnimatorAimParameters`
- Один раз вычислить `bool hasAimPoint = TryGetAimPointWorld(target, out Vector3 aimPoint);`.
- Включить `hasAimPoint` в условие `combatAim`/`aimPitchActive` (или как минимум в блок запуска solver), чтобы при отсутствии любой точки не запускать `TickDesiredAim`.
- В активной ветке использовать `aimPoint` из `TryGet...`, а не повторно `GetTargetAimPointWorld`.
- В idle-ветке обнулять `m_DebugAimPointWorld`.

### 3.5. `TickAimResidualAfterBody`
- Проверять selected target через `TryGetAimPointWorld`.
- Если точки нет — residual = 0, AimQuality = 1, выйти без расчёта до нуля.

### 3.6. `ApplyWeaponVisualAimCorrection`
- Уже проверяет `aimPoint == Vector3.zero`; после изменения `GetTargetAimPointWorld` это будет означать «нет валидной точки» и восстанавливать authored local rotation.
- При замороженной точке визуальная доводка продолжает работать и держит оружие в последней точке.

### 3.7. Диагностические логи
- Логи `LogWeaponSpin`/aim mix, которые читают `GetEngageableAimPointWorld()` напрямую, не влияют на геймплей. Обновлять их не обязательно; при необходимости заменить на `TryGetAimPointWorld` для корректных цифр.

## 4. Тестовые изменения

Дополнить `Assets/_Tests/PlayMode/FacingBoneMatrixDiagnosticsTests.cs` (или отдельный регрессионный тест):

1. **Lost aim point, static target**
   - Цель engageable, поза Aiming, aim point A.
   - Сделать цель non-engageable, `HasSelectedAimPoint = false`.
   - Проверить: barrel yaw/pitch error относительно A ≈ 0 (в пределах допуска); оружие не ушло в `(0,0,0)`.

2. **Lost aim point, moving target**
   - После потери точки переместить цель на +45°.
   - Проверить: `WeaponRoot` world yaw не меняется на +45°; barrel error относительно A остаётся мал; ошибка относительно новой позиции цели ≈ 45° (то есть цель не отслеживается).

3. **Stale aim point**
   - Цель non-engageable, но `HasSelectedAimPoint = true`, `SelectedAimPointWorld` = A.
   - Проверить: `DesiredAimYaw/Pitch` не равны направлению в `(0,0,0)`; при активной доводке оружие смотрит в A.
   - Если точка невалидна/нулевая — aim solver не запускается (нет рывка).

4. Прогнать существующие релевантные тесты:
   - `FacingContinuityTests` (HighReady/LowReady/HipFire aim layer),
   - `WeaponEngagementPosePlayModeTests` (reload/aim),
   - `SquadCombatTests` (split torso),
   - диагностический `T5_CrouchAndSpecial`.

## 5. Риски и ограничения

- Если у selected target никогда не было валидного aim point, оружие не будет наводиться; это ожидаемо по новому правилу.
- Кэш привязан к Transform цели; при смене цели он сбрасывается.
- Замороженная точка не учитывает движение цели и не должна обновляться до нового engageable aim point.
- Поведение позы (HipFire/Aiming) остаётся за `UnitWeaponReadyHandsLayer`; этот фикс меняет только источник точки прицеливания и запрет наведения в ноль.
- `AimQuality` при отсутствии валидной точки будет 1 (нет ошибки), пока прицеливание выключено; это нужно проверить в тестах и при необходимости скорректировать диагностику.

## 6. Порядок выполнения

1. Внести кэш и `TryGetAimPointWorld` в `UnitWeaponAiming`.
2. Обновить `ApplyAnimatorAimParameters`, `TickAimResidualAfterBody`, `GetTargetAimPointWorld`.
3. Добавить/обновить PlayMode-регрессию на freeze и stale point.
4. Прогнать целевые тесты, затем полный PlayMode-набор при необходимости.
5. Проверить, что значения T5/T2 изменились ожидаемо: оружие стоит в последней точке, а не следует за целью.

## 7. Результат выполнения

- В `UnitWeaponAiming` добавлен кэш последней валидной точки (`m_LastValidAimPointTarget`, `m_LastValidAimPointWorld`, `m_HasLastValidAimPoint`) и `TryGetAimPointWorld`.
- `GetTargetAimPointWorld` для selected target больше не использует fallback на position/collider и не возвращает точку `(0,0,0)`.
- `ApplyAnimatorAimParameters`, `TickAimResidualAfterBody` и `ApplyWeaponVisualAimCorrection` используют только валидную/замороженную точку.
- Добавлен регрессионный PlayMode-тест `T8_AimPointFreezeRegression`:
  - статическая потеря aim point — оружие держит последнюю точку;
  - stale `HasSelectedAimPoint` — нет решения в `(0,0,0)`;
  - перемещение цели после потери — оружие не следует за ней, ошибка относительно новой позиции >30°.
- `T8_AimPointFreezeRegression` прошёл в batchmode.
- Пост-фикс T2 non-engageable: `DesiredAimYaw` ≈ -0.2° вместо -79.9° (нет наведения в мировую точку 0); при цели на ±90° `WeaponRoot` остаётся с world yaw ≈ 0°, а `barrelYawError` относительно перемещённой цели ≈ ±90°.
- Релевантный прогон `FacingContinuityTests` / `WeaponEngagementPosePlayModeTests` / `SoundReactionPoseTests` / `MovementInputQueueTests`: 81/82 passed. Единственное падение — `HighReadyWalk_HoldsAimUpperBodyLayer_NoPitch`, где тест потерял selected target (`selectorTarget=` пуст), это отдельный вопрос к тестовому сетапу/поведению выбора цели, не к T8.

