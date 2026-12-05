# План: непрерывный facing и арбитраж владельцев корня — 2026-12-04

> Статус: реализовано 2026-12-04. EditMode 130/130, PlayMode 31 сценарий (facing 11/11; SingleShot — известный флейк). Актуальные результаты после аудита 2026-12-05 — в разделе 10.
> Область: `UnitNavLocomotionDriver`, `RtsUnitMember`, `UnitStabilizeOtherController`, `UnitStabilizedUnconsciousPoseController`, взаимодействие со `UnitSpineHorizontalAim`.
> Правило: один этап = отдельный коммит; сначала воспроизводящие тесты; Unity закрыт на время batch-прогонов.

---

## 1. Исходный диагноз и что подтвердилось

Проверка текущего кода подтвердила P0–P2 исходного анализа:

- Facing запускается по `FacingDirty`/`ForceFacingApply`, активному route-facing или звуку. Обычное продолжение движения и движущаяся цель сами по себе проход не запускают (`Assets/_Scripts/Unit/UnitNavLocomotionDriver.cs:582-595`).
- `ApplyFacingDirection()` выполняет только часть поворота через `Quaternion.Slerp(..., 6 * deltaTime)`. После прекращения dirty-событий остаётся недоворот, а результат зависит от FPS (`:1198-1207`).
- Спина поглощает до ±35°, а `WantsRootRecenter` вычисляется заранее, до поворота корня (`UnitSpineHorizontalAim.cs:158-192`, `:495-509`). Значит, её можно использовать как дешёвый сигнал потребности в root-facing без отдельного солвера.
- RTS-команды обновляют желаемый угол примерно на 5 Гц (`RtsRouteMaintenanceScheduler.cs:11`, `:104-115`). Это не мешает плавности, если драйвер каждый кадр доворачивается к последнему заданному углу. Сейчас повторная запись того же угла не создаёт новое `FacingChanged` (`UnitNavState.cs:87-95`).
- Deferred route-facing способен заблокировать обычный поворот во время Run/Sprint: намерение остаётся активным, хотя сам override отложен (`RtsUnitMember.cs:5116-5124`, `UnitNavLocomotionDriver.cs:1235-1242`).
- После сна восстанавливается `NavMeshAgent.updateRotation = true`, что нарушает единоличное владение поворотом драйвером (`UnitStabilizedUnconsciousPoseController.cs:672-676`).
- Тестов именно на непрерывный facing при движении, движущуюся цель и повторный одинаковый override не найдено.

---

## 2. Важные поправки к исходному плану

### 2.1. Не подписывать facing на каждое движение цели

Не превращать систему обратно в поток dirty-событий. Разделить три вещи:

- **Dirty** — разовые изменения: приказ, стойка, прибытие, смена override.
- **Активная потребность** — движение, движущаяся цель, ручной доворот, звук, финишное выравнивание.
- **Фактический apply** — выполняется только пока ошибка угла больше допуска.

`SelectedTargetChanged` можно использовать лишь для немедленного пробуждения при смене цели, но для исправления ошибки это не обязательно: активная потребность и так проверяется в `Update()` драйвера.

### 2.2. Нельзя автоматически очищать любой `OverrideFacingAngle`

После достижения угла:

- одноразовый route/in-place поворот завершает владелец команды;
- `CoFaceVictim` завершается по своему допуску и затем очищается контроллером стабилизации;
- Blue/Green hold, LookAtPoint и другие удержания должны остаться активными;
- у persistent-override прекращается только вращение корня, а не само удержание.

Иначе стрелки потеряют своё назначение.

### 2.3. HighReady на ходу требует отдельного арбитража

Сейчас ветка engage находится раньше path-facing. Поэтому даже после исправления планировщика корень при активной спине может продолжать стоять под прежним углом, а не следовать направлению движения.

Кроме того, одновременно нельзя гарантировать:

- корень всегда направлен по движению;
- цель находится за пределами ±35°;
- корень доворачивается на цель.

Это взаимоисключающие требования. Нужен явный выбор режима.

---

## 3. Как система должна работать логически

### 3.1. Главный принцип

**Желаемый угол может обновляться редко, но доворот к нему продолжается до завершения.**

Корень должен иметь только одного владельца в каждый конкретный момент:

1. исключительное состояние — граната, транспорт, ragdoll и т. п.;
2. применимый ручной override;
3. реально применяемый route-facing;
4. Run/Sprint — направление движения;
5. боевой facing;
6. звук;
7. обычный Walk по пути;
8. короткий финишный доворот;
9. idle — ничего не делать.

Существующие особенности приоритетов сохраняем:

- жёлтая стрелка уступает видимой цели;
- Blue/Green hold важнее цели;
- Run/Sprint игнорирует цель, но не отменяет применимый Blue/Green/manual override;
- граната важнее всех обычных facing-режимов.

### 3.2. Матрица поведения

| Состояние | Правильное поведение |
|---|---|
| Idle без цели и команд | Полный сон facing, текущий угол не меняется |
| Walk без цели | Корень следует velocity/steering до допуска; постоянное направление не мешает продолжать доворот |
| Run/Sprint | Только направление движения; цель игнорируется |
| Idle + цель + поднятое оружие | Спина до ±35°; корень неподвижен внутри конуса и recentrится при выходе из него |
| Walk + HighReady + цель внутри конуса относительно движения | Корень по движению, спина на цель |
| Walk + HighReady + цель вне конуса | Корень временно переходит на цель, ноги страйфят; возврат к movement-facing при уменьшении угла примерно до 30° |
| HipFire/PointAim/Aiming + движение + цель | Barrel-centric корень на цель, страйф; spine yaw не дублирует поворот |
| Боевой шаг + перезарядка | Корень по движению, а не barrel-centric; после перезарядки вернуть боевой режим |
| Движущаяся цель | Спина работает внутри конуса; корень просыпается только для recenter либо при root/barrel-centric режиме |
| Звук | Поворот к источнику до допуска, ниже приоритета цели и ручных hold |
| Прибытие без TurnOnArrival | Короткий доворот к последнему достоверному направлению движения |
| Прибытие с TurnOnArrival/формацией | Только явно заданный угол; автоматический финишный доворот не создаётся |
| Q/жёлтая стрелка/стабилизация | Доворот продолжается даже при повторной записи неизменного угла |
| Blue/Green hold | Override сохраняется после выравнивания; вращение засыпает |

Для HighReady на ходу нужна небольшая гистерезисная зона: переход к цели за пределами 35°, возврат к движению примерно при 30°. Иначе корень будет постоянно переключаться между двумя направлениями.

---

## 4. Ограничения для особых состояний

- **Граната:** драйвер не пишет `transform.rotation`; контроллер гранаты остаётся владельцем корня.
- **Бессознательный, ragdoll, сон:** facing выключен; после восстановления `updateRotation = false`.
- **Транспорт:** корень принадлежит месту/транспорту, самостоятельного unit-facing нет.
- **Переносимый или волочимый юнит:** собственный facing выключен.
- **Носильщик/волочащий:** root-facing по движению разрешён, но боевой recenter спины и barrel-centric target-facing отключены.
- **Самолечение и процедура стабилизации:** удерживать текущий угол. Поворот к пациенту выполняется заранее через `CoFaceVictim`.
- **Смена стойки:** не начинать новый recenter во время блокирующего перехода; после завершения пометить facing dirty и продолжить актуальный режим.
- **Prone:** спина не используется; crawl поворачивается по пути. Отдельную боевую механику лёжа не следует переписывать в рамках этого исправления.
- **Потеря цели:** прекратить combat-facing; затем применить оставшийся override, звук, путь или idle — по обычным приоритетам.
- **Новый приказ движения:** отменить незавершённый финишный доворот предыдущего участка.

---

## 5. Оптимизированная реализация

Внешнее условие должно выглядеть концептуально так:

```csharp
bool hasFacingDemand =
    m_PresentationDirty.FacingDirty ||
    m_ForceFacingApply ||
    movementDemand ||
    combatRootDemand ||
    manualDemand ||
    activeRouteFacing ||
    HasActiveAlertFacing ||
    arrivalSettleDemand;
```

Важное условие: **активная потребность не должна выставлять `ForceFacingApply`.** Иначе полный facing снова будет выполняться каждый кадр даже после выравнивания.

Оптимальная последовательность:

1. Дешёво проверить наличие режима.
2. Получить текущую целевую ориентацию.
3. Если ошибка меньше порога — ничего не записывать.
4. Если ошибка есть — выполнить один шаг поворота.
5. После достижения допуска режим остаётся активным, но apply засыпает.

Для движения достаточно векторных операций над velocity, steeringTarget и transform.forward. При идеально прямом движении после выравнивания останутся только эти дешёвые проверки, без полного `UpdateFacing()`.

Не рекомендую сразу ограничивать facing 20–30 Гц. Сначала нужен error-gate и замеры. RTS может оставаться на 5 Гц, а интегрирование поворота — покадровым. Частотное разделение уже заложено в проекте правильно.

---

## 6. План внедрения

### Этап 1. Воспроизводящие тесты

До правок добавить тесты на:

- прямолинейный Walk после поворота на 90°;
- повторную запись одинакового override;
- движущуюся цель и `WantsRootRecenter`;
- прибытие с остаточным углом;
- deferred route-facing в Run;
- восстановление после сна.

### Этап 2. Планировщик потребности

В `UnitNavLocomotionDriver` добавить отдельные проверки:

- `movementDemand`;
- `combatRootDemand`;
- `manualDemand`;
- `arrivalSettleDemand`.

В `combatRootDemand` обязательно учесть не только `WantsRootRecenter`, но и barrel-centric боевой шаг. Иначе часть боевых состояний не разбудится.

Заодно кэшировать ссылки вроде `UnitRocketLauncherOrderController`, чтобы более частые проверки не добавили `GetComponent()` в горячий путь.

### Этап 3. Арбитраж режимов

Не просто расширить условие запуска, а уточнить `UpdateFacing()`:

- HighReady на ходу — выбор между движением и целью по конусу;
- боевой шаг без перезарядки — цель;
- боевой шаг с перезарядкой — движение;
- deferred route-facing — не блокирует Run/Sprint;
- idle — отсутствие записи rotation.

Для RTS добавить свойство вроде `IsRouteFacingEffectivelyApplied`, отдельное от `IsRotatingToRouteFacing`. Первое управляет блокировкой драйвера, второе продолжает описывать намерение команды.

### Этап 4. FPS-независимый поворот

Сохранить текущее ощущение `m_RotateSpeed = 6`, но заменить линейный коэффициент:

```csharp
float t = 1f - Mathf.Exp(-m_RotateSpeed * deltaTime);
```

Для ограничения максимальной скорости лучше вычислять желаемый экспоненциальный шаг и ограничивать его через `Quaternion.RotateTowards`.

Стартовые значения:

- Walk: 360°/с;
- Run/Sprint: 540°/с;
- engage: оставить `SmoothDampAngle` с 0.18 с;
- минимальный apply-gate: существующие 0.35°;
- визуальный допуск завершения: 1–2° для движения, 0.5° для точного in-place facing.

### Этап 5. Финишный доворот

Перед `ResetPath()` сохранить последнее ненулевое направление движения.

После остановки:

- создавать короткий `arrivalSettle`, только если нет явного TurnOnArrival;
- довернуть до 2°;
- прекратить не позднее чем через 0.75 с;
- отменить при новом движении, ручном facing, бессознательном состоянии или внешнем владельце корня.

Это лучше, чем навсегда сохранять последнее направление и продолжать обработку после прибытия.

### Этап 6. Ручные повороты и владение корнем

Подключить `Turning`, `YellowReturning`, legacy facing-turn и `CoFaceVictim` к непрерывному apply через сохранённый override.

RTS оставить на 5 Гц.

Persistent hold не очищать.

В `RestoreNavigationAfterSleepPose()` вернуть `updateRotation = false`.

Проверить, что никакой другой контроллер одновременно не пишет корневой yaw.

### Этап 7. Профилирование и регрессии

Проверить:

- после выравнивания прекращается рост счётчика именно applied facing, а не только появляются early-skip;
- idle не пишет `Transform`;
- нет новых GC-allocations;
- прямая ходьба после доворота не выполняет полный боевой солвер;
- существующие EditMode/PlayMode тесты остаются зелёными.

---

## 7. Минимальный набор приёмочных тестов

1. Walk 90°: ошибка стабильно уменьшается, через 2 с — менее 2°.
2. Одинаковый результат при 30, 60 и 120 FPS.
3. Прибытие: менее 3°, затем facing засыпает.
4. Цель на 60°: root recenter и возврат спины в рабочий диапазон.
5. Движущаяся цель: нет постоянного root-facing внутри конуса и нет остаточной скрученности вне его.
6. HighReady: нет oscillation между целью и движением.
7. HipFire/Aiming: страйф сохраняется.
8. Перезарядка на ходу: корень следует движению.
9. Run/Sprint: цель игнорируется.
10. Q-turn: менее 1° за 1.5 с.
11. Blue/Green: override не исчезает после достижения угла.
12. Deferred route-facing не блокирует Run/Sprint.
13. После сна `updateRotation == false`.
14. Граната, транспорт, ragdoll и лечение не получают конкурирующие записи rotation.

Рекомендация: реализовывать весь набор, но отдельными этапами. Только P0 устранит основной недоворот, однако оставит сломанными Q/стабилизацию, deferred route-facing и восстановление после сна.

---

## 8. Проверка готовности к реализации (2026-12-04)

### 8.1. Что подтверждено по коду

- Планировщик facing действительно запускается только по dirty/force/route/alert (`UnitNavLocomotionDriver.cs:582-595`), а `NavFacingApplyPolicy` проверяется уже позже (`:623-661`).
- `NavMovementDirectionDirtyPolicy` помечает facing только при изменении направления движения ≥ 2° (`NavMovementDirectionDirtyPolicy.cs:31-37`). Постоянное направление и движение цели dirty не создают.
- `OverrideFacingAngle` меняется через `UnitNavState.SetDesiredFacing`, событие возникает только при изменении ≥ 0.01° (`UnitNavState.cs:87-95`).
- RTS maintenance действительно работает на 5 Гц (`RtsRouteMaintenanceScheduler.cs:11`, `:104-115`).
- `WantsRootRecenter` обновляется в `UnitSpineHorizontalAim.Update()` с `DefaultExecutionOrder(-10)`, то есть до `UnitNavLocomotionDriver` (`UnitSpineHorizontalAim.cs:13`, `:158-171`). Использовать как дешёвый сигнал можно.
- `TryApplyCombatWalkBarrelFacing` уже возвращает `false` при `IsReloadBusy` (`UnitNavLocomotionDriver.cs:1490-1493`), но после этого engage-ветка со спиной может удержать корень под старым углом. Для требования «перезарядка на ходу → корень по движению» нужна отдельная ветка.
- `IsRouteFacingEffectivelyApplied` пока нет: свойство `IsRotatingToRouteFacing` возвращает только `m_IsRotatingToFacing` (`RtsUnitMember.cs:314`).
- `RestoreNavigationAfterSleepPose` действительно ставит `updateRotation = true` (`UnitStabilizedUnconsciousPoseController.cs:672-676`).
- В `UnitNavLocomotionDriver` нет полей/проверок для `UnitFallenDragController`, `UnitFiremanCarryController`, `VehiclePassengerState`, `UnitRagdollController`; `IsHealingBlocked()` используется только в nav-заказах (`:300`, `:770`, `:909`). Для новых ограничений потребуются отдельные state-gates.
- `UnitRocketLauncherOrderController` запрашивается через `GetComponent` при каждом вызове `ShouldRotateRootTowardVisionTarget` (`:1648`). При покадровом demand это нужно кэшировать.

### 8.2. Блокеры и уточнения, которые нужно закрыть до кодирования Этапов 2–3

1. **Оценка ошибки и fingerprint должны соответствовать новой арбитрации.**
   `EstimateFacingYawErrorDegrees()` при активной спине и `!WantsRootRecenter` возвращает `0` (`:2314-2326`). Для combat shoot walk это тоже верно, потому что `EvaluateRecenterFlag` принудительно ставит `m_IsRecentering = false` для `IsCombatShootWalkNow` (`UnitSpineHorizontalAim.cs:273-280`). Если просто разбудить `RunFacingSampled`, gate может пропустить barrel-centric доворот. Нужно вернуть реальную ошибку для barrel-centric, движения, HighReady-режима и route-facing.
   `ComputeFacingInputFingerprint()` (`:2225-2287`) не содержит режим арбитрации. При переключении movement↔target с тем же fingerprint возможен ложный skip. Нужен либо hash режима, либо принудительный apply на переходе режима.

2. **`manualRouteFacing` сейчас выставляет `m_ForceFacingApply = true` каждый кадр** (`:588-589`). Это противоречит пункту «активная потребность не должна ставить Force». При переходе на error-gate для route-facing его нужно убрать, а `EstimateFacingYawErrorDegrees()` для route-facing — вернуть реальную ошибку до override (сейчас там `return 0` на `:2302-2305`).

3. **HighReady-гистерезис должен считаться по мировому углу «направление движения ↔ направление на цель», а не по body↔target.**
   Иначе корень и спина будут по очереди перетягивать друг друга. Предлагаемая логика: `> 35°` → режим Target, `≤ 30°` → режим Movement. `WantsRootRecenter` спины остаётся сигналом для idle/recenter и не должен единолично переключать режим на ходу. Нужно добавить поле состояния режима в драйвере, сброс при остановке, потере цели, Run/Sprint, ручном override и смене стойки.
   Также нужно решить, как `EstimateFacingYawErrorDegrees()` отражает выбранный режим, иначе gate снова заснёт не там.

4. **Перезарядка на ходу.** Нужна явная ветка: если `IsEngagingVisibleTarget()` и `IsCombatShootWalk` и `IsReloadBusy` → корень по движению, spine yaw не дублирует, после окончания перезарядки вернуть barrel-centric. Сейчас код просто выходит из barrel-ветки, а spine-ветка удерживает корень.

5. **Prone.** `ResolveEffectivePose()` возвращает `Aiming` для prone (`UnitWeaponReadyHandsLayer.cs:1069-1072`), поэтому `WantsCombatTargetFacing()` истинно, а спина в prone отключена (`UnitSpineHorizontalAim.cs:419-423`). Без отдельного prone-gate драйвер будет крутить корень на цель во время crawl. Нужно явно оставить в prone path-facing и отключить combat root-facing (и решить, разрешены ли ручные стрелки).

6. **Drag/carry/heal/stabilize-other.** `IsHealingBlocked()` не участвует в facing. У носильщика/волочащего и при лечении нужны отдельные гейты: root-facing по движению разрешён, combat recenter/barrel-centric отключён; при stabilize-other — удержание угла и приоритет `CoFaceVictim`, а не цели. Для carry/drag нужно добавить ссылки на контроллеры в драйвер (или общий state-провайдер), иначе правила из раздела 4 не выполняются.

7. **Финишный доворот требует API от RTS.**
   Нужно свойство вида `HasArrivalFacingIntent` (TurnOnArrival, formation slot, активные стрелки, `m_HasWantedFacing`), чтобы драйвер не создавал авто-доворот при явном угле. Также нужно захватывать последнее направление до `ResetPath()` (сейчас `m_LastLocomotionWorldDirection` обнуляется в `PushAnimator`, `:1927`), отменять settle при новом приказе/ручном facing/цели/бессознательном состоянии и учитывать 5 Гц задержку RTS-активации TurnOnArrival.

8. **Тестовый контур готов, но приёмочный пункт «30/60/120 FPS» лучше разделить.**
   Есть `Assets/_Tests/PlayMode` и `Assets/_Tests/EditMode`, `com.unity.test-framework 1.7.0`, `TestArena` с `UnitTemplate`/`ArmedUnitTemplate` и diagnostics seam `TargetSelector.SetSelectedTargetForDiagnostics`. PlayMode 30/60/120 FPS нестабилен; чистая математика шага и гистерезиса проверяется EditMode-тестами, а PlayMode — один sanity-прогон. Batch-прогоны требуют закрытого Unity.

9. **Горячий путь.** `ShouldRotateRootTowardVisionTarget()` вызывает `GetComponent<UnitRocketLauncherOrderController>()` каждый раз (`:1648`). При покадровом demand это нужно кэшировать. Также проверить, что новые проверки не добавляют `GetComponent`/allocations в `Update`.

10. **`NavFacingApplyPolicy` остаётся error-gate, но не должен быть единственным фильтром.**
    Минимальный порог 0.35° (`NavFacingApplyPolicy.cs:19-27`, `:50-51`) подходит для apply, но режимы должны давать ему корректную ошибку. Иначе после выравнивания возможен «спящий» режим с накопленной ошибкой.

### 8.3. Точки изменения (ожидаемые)

- `Assets/_Scripts/Unit/UnitNavLocomotionDriver.cs` — demand, арбитраж, оценка ошибки, fingerprint, settle, state-gates, кэш ракетного контроллера.
- `Assets/_Scripts/Unit/RtsUnitMember.cs` — `IsRouteFacingEffectivelyApplied`, `HasArrivalFacingIntent`, непрерывный manual apply для Turning/YellowReturning/legacy/CoFace.
- `Assets/_Scripts/Unit/UnitSpineHorizontalAim.cs` — при необходимости только контракт с режимом драйвера (сигнал recenter не должен перетягивать HighReady-режим на ходу); логику поглощения ±35° не ломать.
- `Assets/_Scripts/Health/UnitStabilizeOtherController.cs` — владение override и корректное завершение/очистка.
- `Assets/_Scripts/Unit/UnitStabilizedUnconsciousPoseController.cs` — `updateRotation = false` после восстановления.
- `Assets/_Tests/PlayMode/` и `Assets/_Tests/EditMode/` — новые тесты.

### 8.4. Решения, нужные до Этапа 2–3

1. HighReady: пороги `35/30` фиксированные или serialized-поля?
2. Prone: разрешать ли ручные стрелки и Q-повороты, или только path-facing?
3. Drag/carry: разрешать ли Blue/Green hold и ручной facing, или только движение?
4. Финишный доворот: 0.75 с и 2° — финальные значения? Отменять ли его при появлении цели?
5. Перезарядка на ходу: считать ли `Aiming`/`HipFire` с `IsReloadBusy` всегда movement-режимом, или только пока идёт reload-анимация?
6. При потере цели: если остался старый `OverrideFacingAngle`, возвращаться к нему сразу или только после idle-паузы?

### 8.5. Вердикт

- **Тестовый контур готов** к Этапу 1: есть PlayMode/EditMode asmdef, TestArena, шаблоны юнитов и diagnostics seam для цели.
- **Логика плана в целом готова**, но для Этапов 2–3 нужно закрыть пункты 8.2.1–8.2.7: без них расширение demand не даст корректного поведения в combat shoot walk, HighReady, reload, prone, drag/carry/heal и на прибытии.
- **К реализации можно приступать с Этапа 1** (тесты) без дополнительных решений. Для Этапа 2 нужны решения 8.4.1–8.4.3, для Этапа 3 — 8.4.4–8.4.6.
- Код в рамках этой проверки не изменялся.

---

## 9. Реализация 2026-12-04

- В драйвере добавлены единый `FacingMode` / `ResolveFacingMode()`, error-gate по фактической ошибке и fingerprint с режимом. Активная потребность больше не выставляет `ForceFacingApply`.
- Добавлены demand-проверки движения, боевого root-facing, ручного override, route-facing, звука и финишного доворота. `UnitRocketLauncherOrderController` и state-контроллеры закэшированы в `Awake`.
- HighReady на ходу: serialized-гистерезис 35°/30° по мировому углу «движение ↔ цель», сброс при остановке, потере цели, Run/Sprint, ручном override и смене позы.
- Перезарядка на ходу: весь `IsReloadBusy` — режим движения. Prone и drag/carry — только path-facing, ручные удержания приостановлены.
- Поворот корня FPS-независимый: `NavFacingRotationMath` (экспоненциальное сглаживание + `RotateTowards`), Walk 360°/с, Run/Sprint 540°/с.
- Прибытие: короткий settle 0.75 с / 2° к последнему направлению движения; отменяется целью, новым приказом, ручным/route facing, звуком и внешним владельцем корня. API: `RtsUnitMember.HasArrivalFacingIntent`.
- RTS: `IsRouteFacingEffectivelyApplied` отделяет намерение от фактического владения; deferred route-facing больше не блокирует Run/Sprint. Persistent hold не очищается.
- После сна `NavMeshAgent.updateRotation = false`; драйвер остаётся единственным владельцем корня.
- Потеря цели: пауза 0.35 с, затем обычные приоритеты (override → звук → путь → idle).
- Тесты: `NavFacingApplyPolicyTests`, `NavFacingRotationMathTests`, `FacingArbitrationMathTests` (EditMode); `FacingContinuityTests` — 11 PlayMode-сценариев (90° walk, повторный override, движущаяся цель, прибытие, deferred route-facing, Q-turn, reload на ходу, сон, засыпание apply после выравнивания, waypoint facing, Run TurnOnArrival).
- Вертикальное прицеливание не входило в область: root-facing работает только по XZ, pitch остаётся в `UnitWeaponAiming` / spine pitch.
- После проверки просадок добавлены дешёвый early-out для юнитов без facing-кандидатов, кэш направления движения/позы/`IsEngagingVisibleTarget` на кадр и возврат ошибки `0` внутри engage-deadzone (иначе `CombatBarrel`/`CombatTarget` заново применялись каждый кадр после выравнивания).
- Клик с facing: deferred Run/Sprint больше не блокирует доворот после остановки (`ShouldDeferRouteFacingOverride` учитывает `IsPhysicallyMoving()`); при прибытии выполняется fallback-активация waypoint-стрелки, чтобы 5 Гц tick не пропустил окно; очистка маршрута больше не отменяет уже начавшийся `Turning`.

---

## 10. Аудит 2026-12-05: телеметрия, контекст и арбитраж

Реализовано по итогам статического аудита (P0+P1+P2), код проверен batchmode-прогонами.

### 10.1. Телеметрия и владение rotation

- `PerfDiagBucket`/`InfantryProfilerMarkers`: добавлены `navFacingTotal`, `candidate`, `arbitrate`, `error`, `fingerprint`, `apply`, `rotationWrite`, `targetAim`.
- `PerfDiagWork`: счётчики `facingCandidateChecks`, `facingArbitrations`, `facingErrorEstimates`, `facingGatePassed`, `facingApplyCalls`, `facingRotationWrites`, `facingWriteSkips`, `facingSkippedNoDirection`, `facingSkippedDeadzone`.
- Все три прежние записи root сведены в `WriteRootRotation`/`WriteRootYaw`. Write-epsilon 0.01° применяется только к финальному snap; промежуточные шаги пишутся всегда. Причина: `Quaternion.Angle` имеет порог равенства ~0.16°, из-за которого на высоком FPS (batchmode ~3000 fps) шаги 0.1° считались «нет изменения» и поворот застревал.
- `UnitVision` получил `IsReadyBoreRootCorrectionActive`; драйвер считает этот режим внешним владельцем и не пишет root, пока идёт коррекция. Флаг сбрасывается в `finally`, `OnEnable` и `OnDisable`.

### 10.2. FacingFrameContext и чистый FacingArbiter

- Новые файлы: `Navigation/FacingArbiter.cs` (enum `NavFacingMode`, вход/результат, чистая арбитрация без Unity API) и `Navigation/FacingFrameContext.cs` (покадровый снимок).
- `UnitNavLocomotionDriver` один раз за кадр собирает движение/NavMesh, позу, reload, engaging, target aim point/direction, spine, manual/route/alert/settle и внешние состояния. `EstimateFacingYawErrorDegrees` и `UpdateFacing` работают только по снимку; aim point и engageability больше не запрашиваются повторно.
- `TargetSelector.TryGetEngageableAimPointWorld` исправлен: не возвращает `true` с нулевой точкой, если цель перестала быть engageable.
- Тяжёлый `ComputeFacingInputFingerprint` удалён из покадрового пути; gate использует режим + фактическую угловую ошибку, пробуждение — force/dirty/mode change/смену цели.

### 10.3. Приоритеты и переходы состояний

- Арбитраж: external blocked / victim dragged-carried → self-heal hold → stabilize-other (только CoFace override) → drag/carry/prone path-only → combat grace → manual → run/sprint → combat → alert → settle → path → idle.
- `UnitFallenDragVictimFollower` закэширован; `IsBeingDragged || IsBeingCarried` — жёсткий blocked. Носильщик учитывает `IsCarryingFallen || IsCarryPresentationActive`.
- `UnitStabilizeOtherController.HasVictimFacingOverride` отличает CoFace от постороннего override.
- `m_HighReadyTargetMode` сбрасывается при blocked/manual/run/sprint/потере цели/смене стойки; `m_EngageYawVelocity` сбрасывается на смене цели и при выходе из combat независимо от error-gate.
- Drag/carry отменяет незавершённый arrival settle.
- Для `CombatBarrel` при активной спине root идёт прямо на цель без компенсации живого body↔barrel offset: иначе спина и корень дублировали друг друга (feedback loop).

### 10.4. Тесты и результаты

- EditMode: **150/150 passed** (`Logs/FacingEditModeBatchFinal3.xml`, batchmode `-nographics`).
- PlayMode: **49/49 passed** (`Logs/FacingPlayModeBatchFinal3.xml`, batchmode `-nographics`), включая:
  - `HighReadyWalk_OutsideCone_TurnsToTarget_ThenReturnsToMovement`;
  - `HipFireWalk_KeepsBarrelOnTargetWithoutSpineDuplication`;
  - `IdleWithoutTarget_WritesNothing`;
  - `ThirtyVsOneTwentyFps_FinalYawMatches` (`Time.captureFramerate` 30/120);
  - `FacingCost_CurrentVsDisabled` (раздельные CPU-only и Alloc-only прогоны, fixed frame count);
  - `FacingScaling_CpuPerUnit` (6/12/32 юнита);
  - `BypassGateNegativeControl_ForcesThenStopsApplies`;
  - `RealSleepCycle_DisablesFacingAndRestoresRotationOwnership`;
  - `BlueHold_PersistsAfterAlignment`, `GreenHold_PersistsAfterAlignment` (0 apply + 0 writes после HardStop);
  - `HighReady_BlockingStanceChange_ClearsStaleTargetMode` (0 CombatTarget frames);
  - `Unconscious_NoFacingWrites`, `Ragdoll_NoFacingWrites`, `SelfHealing_HoldsRootAgainstOverride`;
  - `DraggedVictim_NoFacingWrites` (per-driver write counter), `DraggedCarrier_OnlyPathFacing`;
  - `VisionBoreCorrection_BlocksFacingWritesUntilCleared`;
  - `SixStrafingShooters_FacingBudget` (Category=Perf).
- Ужесточены пороги: Walk 90° < 2°, Arrival < 3°, Q-turn < 1° за 1.5 с, StraightWalk — 0 apply и 0 rotation writes за 5 с; persistent override не очищается и перестаёт писать.
- CPU-only A/B (6 стрелков, 180 кадров, budget 0.5 мс/кадр): A `facingMsPerFrame≈0.035`, `arbitrations=contexts=aimReads=snapshots=6/frame` (точное равенство `frames×units`), `componentSearches=0`; B (`DisableNavFacing`) `0 ms`, `0 arbitrations`, `0 writes`.
- Alloc-only A/B: реальный `ProfilerRecorder` (`GC.Alloc`, `SumAllSamplesInFrame`, `CollectOnlyOnCurrentThread`), `allocStatus=Measured`; `allocEnabledBytes=allocDisabledBytes=342000`, `allocFacingDelta=0` за 180 кадров. `PerfDiagAlloc` оставлен как heap-net-growth диагностика (`GC.GetTotalMemory(false)`); `GC.GetAllocatedBytesForCurrentThread` в этом runtime возвращает 0 и больше не используется как доказательство.
- Масштабирование: 6/12/32 юнита — `msPerUnitPerFrame≈0.0054/0.0049/0.0056`; contexts/snapshots ровно `frames×units`; component-search 0; порог линейности — не хуже 2× на юнита.
- Найден и исправлен реальный источник аллокаций: `UnitConsciousness.IsTargetableTarget` вызывал `GetComponent<UnitConsciousness>()` (аллокация в этом runtime); заменён на `TryGetComponent`.
- Role-компоненты, добавляемые `UnitFactionConfigurator` после `Awake`, резолвятся один раз через `RefreshUnitCompositionReferences(explicit root)`; `UnitFactionConfigurator` передаёт свой unit root, `VehiclePassengerState.GetOrAdd` вызывает refresh после добавления. В Update больше нет `GetComponentInChildren` для отсутствующих optional-компонентов.
- NavMeshAgent читается один раз за кадр через `NavAgentFrameSnapshot`; facing, presentation, animator push, run/sprint, arrival и nav-state используют один снимок.
- `SquadCombatTests.SingleShot_WoundsEnemy_ConsumesAmmo` — известный флейк: в одном полном прогоне упал, в изоляции и последующих прогонах прошёл.

### 10.5. Остаточные ограничения

- Development Build A/B/C (median/p95 frame time, Render Thread/GPU) не выполнялся: финальные прогоны — batchmode `-nographics` после падений Editor на D3D12. CPU/GC-измерения достоверны, но standalone FPS/GPU-замер остаётся открытым.
- Исторический baseline «80→50 FPS» не воспроизводим: состояние до аудита было в незакоммиченном рабочем дереве, снапшота нет. Есть только A/B текущей реализации (facing on/off).
- Grenade/vehicle интеграционные тесты не добавлялись (по выбору: ragdoll + self-heal + drag); их внешнее владение покрыто чистой арбитрацией и code-контрактом.
- `LocomotionProneFeature.Enabled` по умолчанию false; HighReady-stance тест включает фичу только на время теста и восстанавливает значение.
- Интерактивный Editor с D3D12 падал при тяжёлых PlayMode-прогонах; для финальной проверки Editor закрыт и использован batchmode `-nographics`.
