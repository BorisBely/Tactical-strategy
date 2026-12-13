# План: спокойная поза, автоматическое прицеливание и стрельба от бедра

> Дата: 2026-12-10  
> Статус: реализовано (policy + ready layer + fire gate + Observe + тесты)  
> Область: `Assets/_Scripts` (Inventory/WeaponPose, Unit, Shooting, AI Readiness, UI)  
> Главная цель: **логичное и предсказуемое поведение юнита без увеличения нагрузки на восприятие, физику и боевой контур**.

## 0. Что изменилось относительно прежней версии

Прежняя версия полностью запрещала стрельбу из `HipFire`. Это условие отменяется.

Новая модель:

- `HipFire` — базовое спокойное положение оружия у пехотного юнита, а не обязательное намерение стрелять;
- без цели юнит по умолчанию остаётся `HipFire`;
- при появлении цели юнит сначала поднимает оружие в `HipFire`;
- если противник близко, юнит остаётся `HipFire` и может автоматически стрелять от бедра;
- если противник далеко, юнит автоматически переходит `HipFire → Aiming`;
- `Aiming` — рабочее состояние для точной стрельбы по дальней цели, а не вручную выбранная боевая поза;
- после потери цели или LOS юнит возвращается в `HipFire` и не опускает оружие сам до следующей команды;
- расстояние выбирает позу и разрешает соответствующий способ огня, но **не отменяет** правила применения силы, G6, проверку союзников на линии огня, боеприпасы, перезарядку и другие существующие запреты;
- ручной `Observe` — отдельное намерение наблюдения через оружие/оптику без цели и без права огня; это не ручной боевой `Aiming`;
- появление engageable-цели завершает `Observe` и отдаёт управление боевой цепочке; после боя наблюдение само не возобновляется.

Внутренние имена `WeaponPoseState.HipFire` и `WeaponPoseMode.Aiming` не переименовываем: это дало бы большой объём правок без пользы. В пользовательских подписях при необходимости использовать «От бедра» и «Прицеливание».

## 1. Очередь внедрения и связанные планы

**Порядок внедрения: 1 из 4.** Этот план задаёт базовую модель поз и способа огня. Run/Sprint, переработка боевой цепочки и общая приёмка опираются на неё.

Связанные планы:

- `2_Run_Sprint_Ready_Plan_2026-12-10.md` — Run/Sprint fast-move;
- `3_Combat_Chain_Rework_Plan_2026-12-10.md` — переработка боевой цепочки;
- `4_AI_Unit_QA_Plan_2026-12-10.md` — автотесты и ручная приёмка.

Обязательные согласования:

1. Fast-move lock имеет приоритет над автоматической цепочкой и proximity-блоком. Появление близкой цели не должно само срывать Run/Sprint.
2. После fast-move восстанавливается сохранённый `WantedMode`, а фактическая поза заново вычисляется цепочкой. Нельзя слепо восстанавливать старый `Aiming`, если цель уже близкая или потеряна.
3. Игровой запрос готовности во время fast-move даёт Walk + `HipFire`; далее цепочка сама решает, нужен ли `Aiming` по дистанции.
4. Prone — исключение с `Aiming` только в обычном состоянии. При старте fast-move правила вставания и fast-lock важнее.
5. В планах 2–4 остались формулировки «HipFire не стреляет». Перед реализацией соответствующих разделов заменить их на правило: **HipFire стреляет только в разрешённом ближнем диапазоне, Aiming — по дальней цели**.
6. Старые тесты, принудительно назначающие `Aiming` без цели или `HipFire` по дальней цели, должны проверять новый публичный контракт, а не обходить его.

## 2. Цель и границы работ

### 2.1. Цель

Получить одну понятную цепочку:

```text
Спокойно / нет цели
    → HipFire

Появилась видимая близкая цель
    → HipFire
    → существующие проверки боя
    → автоматический огонь от бедра

Появилась видимая дальняя цель
    → HipFire на коротком этапе обнаружения
    → Aiming
    → существующие проверки боя
    → автоматический прицельный огонь

Цель скрылась или потеряна
    → HipFire
    → огонь прекращается существующими гейтами

Явная команда «Наблюдать» без engageable-цели
    → Observe (визуально Aiming, огонь запрещён)
    → engageable-цель найдена: Observe завершён
    → близкая: HipFire; дальняя: сразу боевой Aiming без опускания оружия
```

Поведение должно быть одинаковым для игрока и AI: AI не получает отдельную «читерную» стрельбу от бедра, а игрок не может вручную оставить юнита в неподходящей автоматической позе.

### 2.2. Не входит в объём

- Новые анимации, новый Animator Controller и новые состояния оружия.
- Изменение точности, урона, отдачи, скорости движения и баланса оружия.
- Переработка G6, RoE, выбора цели и огневой дисциплины.
- Новые LOS-/LOF-проверки для выбора позы.
- Автономный `Observe` для AI, автоматическое возобновление наблюдения после боя и отдельный тактический поиск через оптику. В текущем объёме `Observe` запускается и отменяется только явной командой игрока либо боевым событием.
- Изменение гранатомёта, турелей и техники, кроме регрессионных проверок.

## 3. Что уже есть в проекте и что следует переиспользовать

Проверка исходников показала, что новую тяжёлую подсистему создавать не нужно.

| Существующий элемент | Текущее назначение | Как использовать |
|---|---|---|
| `UnitWeaponReadyHandsLayer` | Единый владелец `WantedMode → EffectivePoseState` | В него встраивается автоматическая цепочка; второй владелец позы не создаётся |
| `TargetSelector.SelectedTarget` | Выбранная цель, возможна память/доклад без текущего LOS | Признак боевого контакта и слежения |
| `TargetSelector.GetEngageableSelectedTarget()` | Цель жива, доступна и имеет LOS-confirmed aim point | Обязательное условие автоматического `Aiming` и любого выстрела по цели |
| `TargetSelector.SelectedAimPointWorld` | Точка прицеливания выбранной цели | Источник дистанции без нового Raycast |
| `WeaponAutoPoseResolver` | Уже выбирает HipFire/Aiming по дистанции и содержит гистерезис 15% | Взять пороги и общий расчёт диапазона, не дублировать правила |
| `WeaponPoseAutoCapabilityCache` | Запечённые параметры оружия и юнита | `HipFirePreferredMeters`, `HipFireMaxMeters`, переходы, параметры точности |
| `WeaponPoseAutoCapabilityBaker` | Считает предпочтительную дистанцию HipFire примерно 3.5–7 м и допустимую по разбросу | Пересчёт только при смене оружия/модулей/характеристик, не каждый кадр |
| `WeaponPoseFireThresholds` | Порог HipFire 0.35, Aiming 1.0 | Быстрый ближний выстрел и полноценное дальнее прицеливание уже различаются |
| `UnitWeaponFireDisciplineController` | Автономно ведёт серии через виртуальный курок | Остаётся источником автоматического огня; отдельный «ближний автострелок» не нужен |
| `UnitWeaponFireController` | Проверяет позу, цель, AimProgress, ствол, LOF, боеприпасы и темп | Добавить дешёвые финальные проверки дистанционного права HipFire и запрета `Observe` |
| `UnitVision` / `UnitVisionProfile` | Активирует оптику при визуальной позе `Aiming`, профиль обновляется по смене позы | `Observe` использует этот готовый путь; новый источник восприятия и дополнительные сканы не создаются |
| `UnitWeaponAiming` | Наведение ствола и верхнего слоя в обеих позах | Не менять |
| `UnitEquippedWeaponPose` | Исполняет визуальную позу и blend | Не менять API и не дублировать анимационную логику |

Важный существующий недостаток для новой модели: сейчас `ApplyDefaultEquippedPose()` и выход из peaceful `NotReady` назначают `Aiming`, ручной E-цикл содержит `Aiming`, а Auto-резолвер самостоятельно выбирает HipFire/Aiming. Эти входы нужно свести к одному решению, иначе поза будет дёргаться от конфликтующих записей.

## 4. Термины и инварианты

### 4.1. Цель и возможность огня — разные состояния

- `SelectedTarget != null` означает, что юнит удерживает выбранный контакт. Это может быть текущая видимая цель, память или другой допустимый источник выбора.
- `GetEngageableSelectedTarget() != null` означает, что выбранная цель сейчас доступна и имеет подтверждённую точку прицеливания.
- Боевой `Aiming` разрешён только во втором случае и только при дальнем диапазоне.
- `Observe` — отдельный ручной intent. Он может использовать визуальную позу `Aiming` без цели, но обязан иметь `IsObservationActive = true` и запрет огня. Для обычной пехоты это единственное разрешённое исключение из правила «нет цели — нет визуального Aiming»; prone/rocket/vehicle/turret остаются отдельными существующими исключениями.
- Наличие `SelectedTarget` само по себе не разрешает выстрел.
- Звук, доклад союзника и LastKnownPosition не создают права на боевой `Aiming` или выстрел и не завершают `Observe`.

### 4.2. Обязательные инварианты

1. Без `SelectedTarget` автоматический `Aiming` невозможен.
2. Без engageable-цели автоматический `Aiming` невозможен, включая заявки из UI, AI Readiness и тестовых харнессов.
3. `HipFire` допустим без цели сколько угодно долго.
4. Близкая engageable-цель не вызывает обязательный переход в `Aiming`.
5. Дальняя engageable-цель не оставляет юнита стрелять из `HipFire`.
6. Одна и та же пара «юнит + цель + дистанция + состояние» даёт одинаковый результат независимо от того, пришёл запрос от игрока или AI.
7. Потеря LOS немедленно отзывает право на выстрел через существующий target gate, а цепочка возвращает `HipFire`.
8. Смена позы не создаёт разрешения на огонь: все боевые и safety-гейты остаются обязательными.
9. Автоматика не отменяет fast-move, proximity, reload, медицинские действия, переноску и другие высокоприоритетные блокировки.
10. У обычной пехоты боевой `Aiming` без engageable-цели невозможен. Визуальный `Aiming` без цели допустим только при активном ручном `Observe`, и в этом состоянии выстрел запрещён независимо от остальных условий. Prone/rocket/vehicle/turret регулируются отдельными существующими правилами.
11. Engageable-цель всегда важнее `Observe`: наблюдение завершается, дистанционная история начинается заново, а после последующей потери цели юнит остаётся `HipFire`.
12. Точность, урон, отдача и существующие пороги AimProgress этой задачей не изменяются.

## 5. Дистанционное решение и защита от дёрганья

### 5.1. Источник дистанции

Для engageable-цели использовать уже существующую мировую точку прицеливания и позицию юнита:

```text
distanceSquared = (SelectedAimPointWorld - unit.transform.position).sqrMagnitude
```

Для чистой policy в тестах передаётся готовое `distanceSquared`. В runtime не вызывать `Vector3.Distance`, если достаточно квадрата расстояния.

Не выполнять для этого Raycast, SphereCast, поиск коллайдеров или повторный запрос видимости. LOS и aim point уже вычислены существующим `TargetSelector`.

### 5.2. Пороги

Использовать существующий кэш оружия:

```text
preferred = HipFirePreferredMeters > 0.1 ? HipFirePreferredMeters : 6 м
accuracyCap = HipFireMaxMeters > 0 ? HipFireMaxMeters : preferred
enterHip = max(3 м, min(preferred, accuracyCap))
exitHip  = enterHip × 1.15
```

Где:

- `enterHip` — дистанция, на которой дальний режим переключается в HipFire и на которую новая цель считается близкой;
- `exitHip` — дистанция, после которой уже установленный HipFire переключается в Aiming;
- 3 м — существующий аварийный ближний минимум `EmergencyHipFireMeters`;
- 15% — существующий `HysteresisBand`, новый случайный или индивидуальный гистерезис не добавлять.

Пример: если `enterHip = 6 м`, то `exitHip = 6.9 м`.

- Новая цель на 6 м или ближе → HipFire.
- Новая цель дальше 6 м → после короткого acquire-этапа Aiming.
- Юнит уже в HipFire сохраняет его до 6.9 м.
- Юнит уже в Aiming возвращается в HipFire только на 6 м или ближе.
- Между 6 и 6.9 м сохраняется текущий режим по той же цели.

Квадраты `enterHip²` и `exitHip²` вычислять при пересборке кэша, а не повторно в нескольких местах кадра.

### 5.3. История дистанции

Гистерезис действует только при непрерывном удержании той же цели. Сбрасывать историю диапазона при:

- смене `SelectedTarget`;
- потере и повторном появлении LOS/aim point;
- смене оружия или пересборке capability cache;
- ручном сбросе боевой цепочки.

Это исключает ситуацию, когда новая дальняя цель ошибочно наследует право на HipFire от предыдущей близкой цели.

### 5.4. Задержка перед Aiming

- Одна фиксированная настройка: **0.15 с**, допустимый рабочий диапазон 0.1–0.2 с.
- Без случайного разброса: одинаковая ситуация должна давать одинаковый результат.
- Задержка нужна только перед подъёмом из HipFire в Aiming по дальней цели.
- При переходе Observe → дальний боевой Aiming повторной задержки нет: оружие уже визуально поднято. Полный AimProgress 1.0 и остальные огневые гейты по-прежнему обязательны.
- Возврат Aiming → HipFire по близкой дистанции выполняется без этой дополнительной задержки.
- Для близкого HipFire дополнительная пауза перед выстрелом не вводится: уже есть визуальный переход, AimProgress 0.35, barrel gate и RPM.
- Потеря LOS, смена цели или возврат в ближний диапазон отменяют незавершённый таймер.
- Повторная идентичная запись позы от AI Readiness не должна перезапускать таймер.

## 6. Итоговая таблица поведения

| Текущее состояние | Условие | Новая поза | Огонь |
|---|---|---|---|
| Любая обычная пехотная поза | Нет цели | Ручные LowReady/HighReady сохраняются; автоматическая/бывшая боевая цепочка → HipFire | Нет цели — нет выстрела |
| Peaceful NotReady | Появилась engageable-цель | HipFire | После всех обычных гейтов |
| Peaceful NotReady | Только звук/доклад/память без aim point | Существующая реакция тревоги, не автоматический Aiming | Запрещён |
| Обычная пехотная поза без engageable-цели | Явная команда «Наблюдать» | Observe, визуально Aiming | Запрещён причиной `observationOnly` |
| Observe | Только SelectedTarget/звук/память без aim point | Остаться Observe | Запрещён |
| Observe | Появилась engageable-цель | Observe отменён; близкая → HipFire, дальняя → боевой Aiming без лишнего HipFireAcquire | Только по правилам боевой цепочки |
| Observe | Команда огня, другая поза, fast-move, proximity, busy, смена оружия | Observe отменён без автоматического восстановления | По правилам нового состояния |
| LowReady/HighReady | Появился SelectedTarget | HipFire как вход в боевую цепочку | Только по правилам выбранного диапазона |
| HipFire, новая цель | Engageable, дистанция ≤ `enterHip` | Остаться HipFire | Разрешён от бедра после остальных гейтов |
| HipFire, новая цель | Engageable, дистанция > `enterHip` | HipFireAcquire 0.15 с → Aiming | Дальний HipFire не разрешён |
| HipFire, та же цель | Дистанция ≤ `exitHip` | Остаться HipFire | Разрешён от бедра после остальных гейтов |
| HipFire, та же цель | Дистанция > `exitHip` | HipFireAcquire 0.15 с → Aiming | Право HipFire отзывается сразу, не после таймера |
| Aiming, та же цель | Engageable, дистанция > `enterHip` | Остаться Aiming | Прицельный огонь после остальных гейтов |
| Aiming, та же цель | Engageable, дистанция ≤ `enterHip` | HipFire | Далее возможен огонь от бедра |
| Aiming | Потерян LOS/aim point | HipFire | Немедленно запрещён target gate |
| Любая боевая поза | SelectedTarget потерян | HipFire и удержание | Нет выстрела |
| Aiming | Reload / bolt / зарядка магазина | HipFire на всё время действия; после — обычный пересчёт | Существующие запреты |
| HipFire / LowReady / HighReady | Reload / bolt / зарядка магазина | Текущая поза удерживается | Существующие запреты |
| HipFire/Aiming | Throw, медицинское busy | Текущая поза удерживается по существующим правилам | Существующие запреты |
| Любая поза | Fast-move lock | NotReady по плану 2 | Запрещён |
| Любая поза | Proximity-блок | HighReady | Запрещён существующими правилами |
| Prone / rocket / vehicle / turret | Их специальные правила | Сохранить существующие исключения | Их существующие правила |

## 7. Конечный автомат

```text
IdleHip / ручная спокойная поза
  │
  ├─ нет цели
  │    └─ HipFire либо сохранённый ручной LowReady/HighReady
  │
  └─ появился SelectedTarget
       └─ HipFireAcquire
            ├─ нет engageable aim point
            │    └─ HipFire, таймер Aiming сброшен
            │
            ├─ engageable + близко
            │    └─ HipFireCombat
            │         ├─ цель дальше exitHip → HipFireAcquire → Aiming
            │         ├─ LOS потерян → HipFire
            │         └─ цель потеряна → IdleHip
            │
            └─ engageable + далеко, непрерывно 0.15 с
                 └─ Aiming
                      ├─ цель ближе enterHip → HipFireCombat
                      ├─ LOS потерян → HipFire
                      └─ цель потеряна → IdleHip
```

Отдельная ручная ветвь:

```text
Команда «Наблюдать» + нет engageable-цели + нет блокировок
  → Observe (визуально Aiming, fire denied)
       ├─ звук/память/SelectedTarget без aim point → остаться Observe
       ├─ близкая engageable-цель → отменить Observe → HipFire
       ├─ дальняя engageable-цель → отменить Observe → сразу боевой Aiming
       ├─ повторная команда → сохранённый WantedMode (по умолчанию HipFire)
       ├─ другая поза → выбранная поза; команда огня → HipFire и обычная policy
       └─ fast-move/proximity/busy/equip/life → отменить Observe без restore
```

`HipFireAcquire` — логическая фаза policy, а не новый элемент `WeaponPoseState` и не новая анимация. Визуально это обычный `HipFire`. `Observe` — отдельный intent внутри готовой policy/ready-слоя, тоже без нового элемента `WeaponPoseState`: визуально используется существующий `Aiming`.

Диагностическая причина решения должна быть перечислением, например:

- `NoTarget`;
- `WaitingForAimPoint`;
- `CloseHipFire`;
- `FarAcquire`;
- `FarAiming`;
- `LostLos`;
- `ManualHold`;
- `ManualObservation`;
- `Suppressed`;
- `SpecialPose`.

Строки для логов формировать только при включённой диагностике и только при смене решения.

## 8. Стрельба от бедра и прицельная стрельба

### 8.1. Что не менять

Не менять `WeaponPoseState.CanShootFromPose()`: от него зависят готовность, facing, walk-клипы, AimProgress и существующие огневые проверки. `HipFire` остаётся позой, из которой технически возможен выстрел.

Не менять:

- HipFire AimProgress threshold 0.35;
- Aiming AimProgress threshold 1.0;
- допуски ствола HipFire/Aiming;
- множители разброса;
- RPM, burst и fire discipline;
- LOF SphereCast и его кэш;
- визуальное наведение в HipFire.

### 8.2. Дополнительный дистанционный гейт

Одной автоматической смены позы недостаточно: во время blend оба конца HipFire/Aiming технически разрешают огонь, а внешний вызов выстрела может прийти до следующего обновления позы. Поэтому нужен один финальный O(1)-гейт.

`UnitWeaponReadyHandsLayer` публикует вычисленное цепочкой состояние, например:

```text
IsObservationActive
IsCurrentFirePoseRangeValid
CurrentPoseDecisionReason
CurrentTargetDistanceSquared (только диагностика)
```

Правило:

- активный `Observe` — огонь всегда запрещён, даже если визуальная поза `Aiming` и тестовый вызов передал все остальные условия;
- боевой `Aiming` — дистанционный гейт пройден, далее действуют обычные проверки;
- `HipFire` — гейт пройден только для близкой engageable-цели в пределах актуального гистерезиса;
- отсутствие engageable-цели — гейт не пройден;
- специальные позы обрабатываются их существующими правилами и не наследуют пехотный `Observe`.

`UnitWeaponFireController` использует этот результат:

1. В `EvaluateWeaponCanFireEventually()`, чтобы G6 и fire discipline не считали дальний HipFire или `Observe` боеготовым способом огня.
2. В `TryFireSingleShotInternal()` непосредственно перед расходом патрона, чтобы никакой внешний вызов не обошёл запрет.
3. В `DescribeWeaponCannotFireReason()` и диагностике выводить `hipFireRange` либо `observationOnly`.
4. Порядок проверки: `observationOnly` имеет приоритет над дистанционным результатом визуального `Aiming`; иначе `Observe` ошибочно получит право выстрела как боевой `Aiming`.

Новый `WeaponShotAttemptResult` не добавлять: для выстрела это `NotReady`, а точную причину даёт существующая диагностика. Это уменьшает количество правок в switch-потребителях.

Право на дальний HipFire отзывается **сразу при выходе за `exitHip`**, а не после задержки 0.15 с. Задержка сглаживает только подъём оружия и не продлевает неправильный способ стрельбы.

### 8.3. Кто принимает решение стрелять

Не добавлять в цепочку вызов `StartFiring()` по дистанции.

Автоматический огонь остаётся в существующем пути:

```text
TargetSelector
  → EngagementDecisionController / RoE / CombatIntent
  → UnitWeaponFireDisciplineController
  → UnitWeaponFireController
  → выстрел
```

Таким образом:

- близкий противник не обязательно будет расстрелян, если приказ Hold или RoE запрещает огонь;
- неизвестный контакт не становится разрешённой целью только потому, что он близко;
- союзник или нейтрал на линии огня по-прежнему блокирует выстрел;
- пустой магазин, reload, bolt cycle, потеря сознания и fast-move продолжают работать;
- одиночный/очередевой режим и длина серии остаются у fire discipline.

## 9. Архитектура и приоритеты

### 9.1. Одна policy, один владелец

Добавить чистый policy-тип по образцу `WeaponAutoPoseResolver`, условно `WeaponEngagementPosePolicy`:

- вход — простые struct-данные: наличие selected/engageable-цели, идентификатор цели, `distanceSquared`, текущая фаза, время, флаги peaceful/suppression и разрешённый ручной `observationRequested`;
- выход — поза, признак активного наблюдения, право дистанционного огня, фаза и причина;
- время передаётся параметром, а не читается из `Time.time` внутри чистой математики;
- идентичность цели в policy передаётся стабильным `int`/ID, а не строкой;
- состояние хранится в небольшом struct внутри `UnitWeaponReadyHandsLayer`;
- нет собственного `Update`, `MonoBehaviour`, коллекций, LINQ, делегатов и выделений памяти;
- EditMode-тесты вызывают policy напрямую с детерминированным временем.

`UnitWeaponReadyHandsLayer` остаётся единственным владельцем эффективной позы. Он:

1. Один раз за свой существующий `Update` собирает входные данные.
2. Вызывает policy.
3. Применяет результат только при изменении.
4. Уведомляет `UnitEquippedWeaponPose`, IK, vision и presentation только при реальном переходе.
5. Отдаёт FireController уже вычисленное дистанционное право.

Свойство `EffectivePoseState` не должно запускать таймеры или менять состояние при каждом чтении: его могут вызывать несколько потребителей за кадр. Продвижение policy выполняется только в одном месте.

### 9.2. Приоритет разрешения позы

Сверху вниз:

1. Life/ragdoll/incapacitated/carry/drag/medical busy.
2. Vehicle/turret — их собственный контроллер.
3. Run/Sprint fast-move lock.
4. Rocket launcher override и prone-исключение.
5. Proximity-блок → HighReady.
6. Turn/reload/другие busy-suppression правила.
7. Engageable-цель — завершает `Observe`, далее автоматическая цепочка HipFire/Aiming.
8. Разрешённый ручной `Observe`, если engageable-цели нет → визуальный Aiming с запретом огня.
9. Автоматическая цепочка HipFire/Aiming.
10. Ручной `WantedMode`: NotReady/LowReady/HighReady/HipFire.

Во время reload/busy цепочка не накапливает скрытый таймер и не инициирует переход. После снятия блокировки решение вычисляется заново по актуальной цели и дистанции.

Отдельное правило reload: если unit был в боевом `Aiming`, на всё время reload/bolt/mag loading он переводится в `HipFire` (перезарядка визуально идёт «от бедра», `AimPitch`/спина не ведут цель). После снятия блокировки цепочка заново решает по цели и дистанции. `LowReady`/`HighReady` при reload не опускаются и не поднимаются.

### 9.3. WantedMode и удержание HipFire после боя

Когда автоматическая цепочка перехватывает боевую позу, базовый `WantedMode` переводится в `HipFire`, чтобы после потери цели юнит остался от бедра.

При этом:

- ручные LowReady/HighReady без цели не перезаписываются;
- явный ручной NotReady остаётся peaceful до разрешённого боевого события;
- заявка `SetPoseModeWanted(Aiming)` без engageable-дальней цели превращается в HipFire;
- одинаковые повторные заявки от AI не считаются новой командой и не сбрасывают состояние;
- после fast-move восстанавливается WantedMode, затем цепочка пересчитывает EffectivePoseState по текущей обстановке.

### 9.4. Ручной Observe: точный контракт

Назначение — позволить игроку намеренно наблюдать через оптику без выдуманной цели и без превращения наблюдения в боевой `Aiming`.

**Вход.** Публичная команда `SetObservationWanted(true)` / `ToggleObservation()` в `UnitWeaponReadyHandsLayer`, вызываемая из RTS/UI. Команда разрешена только если:

- юнит жив и в сознании;
- экипировано обычное пехотное оружие;
- нет engageable-цели: если она уже есть, боевой автомат важнее и отдельный `Observe` не нужен;
- нет vehicle/turret/rocket override/prone-исключения;
- нет fast-move, proximity, reload, throw, медицинского busy, carry/drag и stance transition.

Standing/crouch и Walk допускаются. Run/Sprint отменяют наблюдение. Наличие установленной оптики не обязательно: без неё это визуальное наблюдение через оружие с обычным зрением, но запрет огня тот же.

**Состояние.** Хранить только `m_ObservationRequested` и производный `IsObservationActive`. Не добавлять `WeaponPoseMode.Observe`, чтобы не менять существующие enum-таблицы. При активном наблюдении:

- `EffectivePoseState = Aiming` для готовой визуальной позы и существующего включения оптики;
- `IsObservationActive = true`;
- `CurrentPoseDecisionReason = ManualObservation`;
- `IsCurrentFirePoseRangeValid = false`;
- боевой acquire-таймер не идёт и дистанционная история не создаётся;
- `WantedMode` не становится ручным `Aiming` и остаётся прежним базовым режимом.

**Выход и отмена.** Очистить request и пересчитать позу при:

- появлении engageable-цели — обязательный выход в боевой автомат;
- повторной команде «Наблюдать», выборе другой позы или peaceful NotReady;
- команде огня — выход в HipFire, затем обычная цепочка; без цели выстрела всё равно нет;
- fast-move, proximity, reload/busy, смене оружия/модулей, потере сознания, смерти, посадке в технику и отключении компонента.

После отмены блокировкой наблюдение **не восстанавливается автоматически**. После потери цели, найденной во время `Observe`, юнит остаётся HipFire. AI Readiness, Auto и звуковые тревоги не включают `Observe` сами и не перезапускают его.

**Непрерывность визуальной позы при находке.** Из Observe близкая цель переводит юнита в HipFire без acquire-задержки. Дальняя цель переводит сразу в боевой Aiming: запрещён промежуточный HipFire, который дал бы бессмысленное опускание и повторное поднятие оружия. Дистанционная история создаётся заново, `IsObservationActive` снимается, а полный боевой AimProgress и остальные гейты начинают работать по обычным правилам.

**Оптика.** `UnitVisionProfile` уже включает scope при `Aiming`; изменение позы HipFire → Aiming при входе в `Observe` обновляет существующий vision profile. Дополнительный override в `UnitVision` не нужен. При выходе в HipFire профиль возвращается к eye существующим путём. При переходе Observe → дальний боевой Aiming визуальная поза и optic profile не меняются: обновляются только `IsObservationActive`, боевое состояние и fire gates, повторная смена профиля не запускается. Новых запросов немедленного сканирования сверх уже существующей реакции на смену профиля не добавлять.

## 10. Изменения по файлам и точкам входа

### 10.1. Новый файл policy

Предлагаемый путь:

`Assets/_Scripts/Inventory/WeaponPose/WeaponEngagementPosePolicy.cs`

Содержит:

- фазу цепочки;
- struct входа/выхода;
- расчёт enter/exit или потребление уже рассчитанных порогов;
- фиксированную acquire-задержку;
- гистерезис;
- сброс истории при смене цели/LOS;
- разрешённый `observationRequested`, его завершение при engageable-цели и запрет огня;
- причину решения.

Не помещать сюда Unity-объекты, физику, animator, стрельбу и обращения к компонентам. В частности, policy не ссылается на `UnitWeaponFireController` и не вызывает `StartFiring()`: это структурно запрещает выстрел по одной дистанции.

### 10.2. `WeaponAutoPoseResolver` и capability cache

- Вынести расчёт ближнего диапазона в общий маленький helper, чтобы Auto и policy не имели разных границ.
- `WeaponAutoPoseResolver` без цели больше не выбирает LowReady/HighReady как автоматический дефолт: Auto использует спокойный HipFire. Ручные LowReady/HighReady и отдельная звуковая реакция HighReady из peaceful сохраняются.
- С целью Auto не принимает независимое окончательное решение HipFire/Aiming: он передаёт управление общей цепочке.
- `AimingPreferredMeters` и остальные поля не удалять в этой задаче, даже если часть станет ненужной для выбора позы: они могут использоваться другими системами.
- Кэш по-прежнему перестраивается на equip/attachments/stats/condition change, не в `Update`.

### 10.3. `UnitWeaponReadyHandsLayer`

| Метод/место | Сейчас | Должно стать |
|---|---|---|
| `ApplyDefaultEquippedPose()` | Назначает Aiming при экипировке | Назначает HipFire |
| `ExitPeacefulNotReady()` | Назначает Aiming | Назначает HipFire, далее policy |
| `GetNextCombatCycleMode()` | Low → High → Aiming → Hip → Low | Low → High → Hip → Low |
| `ResolveEffectivePose()` | Prone/peaceful/proximity/wanted | Сохраняет приоритеты, автоматическая часть использует уже вычисленное решение policy |
| `ComputePoseFromWantedMode(Aiming)` | Всегда Aiming | Только допустимый policy Aiming, иначе HipFire |
| `ResolveAutoPose()` | Сам считает дистанцию и выбирает позу | Без цели спокойный HipFire; с целью общая цепочка; отдельная звуковая реакция не отменяется |
| `SetPoseModeWanted()` / `ApplyPoseModeWanted()` | Может принять ручной Aiming | Заявка сохраняется как ручной ввод, но не обходит policy |
| `Update()` | RefreshEffectivePose каждый кадр | Один дешёвый policy tick до публикации эффективной позы |
| `SetObservationWanted()` / `ToggleObservation()` | Нет | Валидирует ручной вход, выставляет/снимает только observation request, не назначает ручной боевой Aiming |
| `IsObservationActive` | Нет | Единый признак наблюдения для fire gate, UI и диагностики |
| `RebuildPoseCapabilityCache()` | Пересобирает параметры | Дополнительно пересчитывает квадраты порогов и сбрасывает дистанционную историю; смена оружия отменяет Observe |
| `HandleFiringCommandStarted()` | Поднимает NotReady в HipFire | Сначала отменяет Observe, затем HipFire; policy выбирает диапазон |
| `BeginRocketLauncherFireReadyOverride()` | Aiming | Не менять |

Дополнительно:

- `CombatReadinessController`/`ReadinessPoseMath`: PreAim/Aim маппятся в HipFire, а окончательный Aiming выдаёт policy. Readiness не должен каждый тик сбрасывать уже вычисленный Aiming.
- `EnemyPatrolAI` и `RequestCombatReadiness(Auto)`: используют общий путь, не назначают собственный Aiming.
- `ActionPanelController`: убрать ручной боевой «Прицел». Отдельная кнопка «Наблюдать» вызывает `ToggleObservation()` и показывает активное состояние по `IsObservationActive`; она не назначает `WeaponPoseMode.Aiming` и не разрешает огонь.
- `UnitVision` / `UnitVisionProfile`: отдельный Observe API не добавлять. Существующий профиль должен включать оптику из-за визуального Aiming и обновляться только при реальной смене позы/профиля.
- `PerfBenchRunner` и тестовые харнессы: не форсировать `Aiming`/`HipFire` в обход policy; подавать цель и дистанцию. Для проверки оптики без цели использовать только публичную команду Observe.

### 10.4. `UnitWeaponFireController`

- Использовать дистанционное право ready-слоя в «может стрелять когда-либо» и в фактическом выстреле.
- Не выполнять второй расчёт LOS и не запрашивать повторный scan.
- Не добавлять новый Update или событие на каждый кадр.
- При отказе записывать причину `hipFireRange` или `observationOnly` без ежекадрового спама: существующий `LogGate` уже отсекает повтор одинакового результата.
- `IsObservationActive` проверять до ветки визуального Aiming и в `EvaluateWeaponCanFireEventually`, и в фактическом выстреле.
- В shot diagnostics сохранять pose, observation, distance, aim progress и gate reason; при включённом debug добавить enter/exit.

### 10.5. Что не трогать

- `TargetSelector`: API достаточно, новый perception-проход не нужен.
- `UnitWeaponAiming`, `UnitEquippedWeaponPose`, hand IK: существующая визуальная работа сохраняется.
- `WeaponPoseFireThresholds`: значения подходят новой модели.
- `UnitWeaponFireDisciplineController`: только регрессионные проверки, отдельной ближней ветки стрельбы не добавлять.
- Аниматор и аудио: HipFire ↔ Aiming остаётся тихим существующим blend.

### 10.6. Неизменность боевых характеристик

В этой задаче запрещено подстраивать поведение изменением:

- `WeaponPoseFireThresholds`;
- `WeaponPoseCombatModifiers`;
- `WeaponShotAccuracyEvaluator`;
- таблиц отдачи, урона, RPM и fire discipline.

Нужны только регрессионные тесты, доказывающие, что при одинаковых входных данных результат расчёта разброса/времени прицеливания не изменился. Различие ближнего и дальнего боя возникает из уже существующих значений HipFire/Aiming, а не из скрытой новой помощи.

### 10.7. Диагностический snapshot

Добавить небольшой read-only struct `WeaponPoseDecisionDebug` или эквивалентный набор свойств:

- `Reason`;
- `Phase`;
- `IsObservationActive`;
- `DistanceSquared`;
- `EnterHipSquared` / `ExitHipSquared`;
- `AcquireRemainingSeconds`;
- `IsCurrentFirePoseRangeValid`.

Значения обновляются вместе с решением policy. Форматированная строка создаётся только по запросу включённого debug. Отдельное событие `PoseDecisionChanged` допустимо только для диагностики/UI и вызывается при фактической смене snapshot, не каждый кадр.

## 11. Производительность: как не увеличить нагрузку

### 11.1. Обязательные проектные ограничения

1. **Ноль новых physics-запросов.** Ни выбор позы, ни дистанционный гейт не делают Raycast/SphereCast.
2. **Ноль новых поисков цели.** Используются уже выбранные `SelectedTarget` и aim point.
3. **Один существующий Update.** Нового компонента с собственным тиком нет.
4. **O(1) на юнита.** Несколько bool/int/float-проверок и вычитание `Vector3` только при engageable-цели.
5. **`sqrMagnitude` вместо `Distance`.** Сравнение с заранее вычисленными квадратами порогов.
6. **Без GC в steady state.** Struct policy, никаких LINQ, списков, замыканий, строк и `Debug.Log` на каждом кадре.
7. **Без `GetComponent` в горячем пути.** Ссылки кэшируются в Awake/EnsureCombatRefs.
8. **Публикация только по изменению.** Не дёргать animator, IK, vision, presentation и аудио, если решение не изменилось.
9. **Без повторного вычисления дистанции в Auto.** Сейчас `ResolveAutoPose()` вычисляет `Vector3.Distance` до проверки throttle; общая цепочка должна убрать это дублирование.
10. **Без постоянного profiler/debug overhead.** Подробные строки и замеры включаются только диагностикой.

Это не просто «не хуже текущего»: за счёт удаления дублирующего Auto-расчёта и замены `Distance` на `sqrMagnitude` выбор позы может стать дешевле. Общий кадр при этом зависит от анимации и боя, поэтому фактический выигрыш проверяется замером, а не обещается заранее.

`Observe` не добавляет собственный Update, событие восприятия или второй скан. Но при активной оптике он намеренно использует тот же более дорогой scope sweep, что и существующий Aiming. Поэтому сравнивать нужно `Observe` с прежним ручным Aiming при том же оружии, а не с HipFire: новых запросов сверх существующего Aiming быть не должно. Вход/выход вызывает только штатную смену vision profile; удержание Observe не должно каждый кадр инвалидировать профиль или запускать immediate scan.

### 11.2. Как измерить

До реализации записать baseline и после реализации повторить тот же прогон:

- одна и та же сцена и состав юнитов;
- одинаковое оружие и расстояния;
- 60 секунд после прогрева;
- минимум 3 прогона, сравнивать медиану;
- отдельно спокойствие, ближний бой, массовое переключение целей и Observe с оптикой.

Смотреть:

- общий frame time mean/p95;
- CPU `UnitWeaponReadyHandsLayer` через Unity Profiler;
- GC Alloc в steady state;
- число vision LOS и LOF-проверок по существующим счётчикам;
- количество переходов позы в секунду;
- отсутствие повторных animator/presentation уведомлений при неизменной позе.

Критерии:

- 0 B managed allocation на юниту/кадр в steady-state policy;
- 0 дополнительных Physics-вызовов;
- нет роста числа LOS/LOF-запросов;
- p95 frame time не хуже baseline более чем на 3% при сопоставимом прогоне; разницу меньше шума не считать регрессией без повторного подтверждения;
- в статичной сцене внутри гистерезиса — 0 переходов позы за 10 секунд;
- при удержании Observe — 0 повторных смен vision profile и 0 дополнительных immediate scans сверх существующего Aiming baseline.

Нестабильные wall-clock assertions в автотесты не добавлять. Производительность принимается Profiler-замером, а детерминированное поведение — EditMode/PlayMode-тестами.

## 12. Автотесты

### 12.1. Новый EditMode-файл

`Assets/_Tests/EditMode/WeaponEngagementPosePolicyTests.cs`

Минимальный набор:

1. `NoTarget_AutoAimRequest_ReturnsHipFire`.
2. `NoTarget_ManualLowOrHighReady_IsPreserved`.
3. `Peaceful_VisibleTarget_EntersHipFire`.
4. `SoundOrMemoryWithoutAimPoint_DoesNotEnterAimingOrAuthorizeFire`.
5. `NewCloseTarget_StaysHipFire_AndAllowsHipRange`.
6. `NewFarTarget_WaitsAcquireDelay_ThenAims`.
7. `FarTarget_BeforeDelay_DoesNotAuthorizeHipFireShot`.
8. `AcquireDelay_LosLost_ResetsTimer`.
9. `AcquireDelay_TargetChanged_ResetsTimerAndDistanceHistory`.
10. `Aiming_TargetEntersCloseRange_ReturnsHipFireWithoutAcquireDelay`.
11. `HipFire_TargetBeyondExitRange_StartsAimingAndRevokesHipShotImmediately`.
12. `InsideHysteresisBand_HipFireIsStable`.
13. `InsideHysteresisBand_AimingIsStable`.
14. `NewTargetInsideBand_UsesEnterThresholdNotPreviousTargetHistory`.
15. `LostLos_ReturnsHipFireAndDeniesFire`.
16. `LostTarget_ReturnsHipFireAndStaysThere`.
17. `ReacquiredFarTarget_RunsAcquireDelayAgain`.
18. `RepeatedIdenticalInput_DoesNotRestartTimerOrEmitTransition`.
19. `BusyOrSuppressed_DoesNotAdvanceAcquireTimer`.
20. `EquipOrCacheReset_DoesNotReuseOldDistanceHistory`.
21. Границы `enterHip - ε`, `enterHip`, `enterHip + ε`, `exitHip - ε`, `exitHip`, `exitHip + ε`.
22. Некорректные значения cache/дистанции дают безопасный HipFire без Aiming и без права выстрела.
23. `Observation_NoTarget_UsesVisualAiming_ButDeniesFire`.
24. `Observation_WithoutOptic_IsAllowed_ButStillDeniesFire`.
25. `Observation_SelectedTargetWithoutAimPoint_DoesNotExitOrAuthorizeFire`.
26. `Observation_CloseEngageableTarget_ExitsToHipFire`.
27. `Observation_FarEngageableTarget_ExitsDirectlyToCombatAiming`: policy сразу возвращает боевой `Aiming`, очищает observation request и создаёт новую дистанционную историю; нет промежуточного `HipFire`, нового `HipFireAcquire` или повторной задержки 0.15 с. Проверка AimProgress и фактического выстрела относится к PlayMode №23, а не к чистой policy.
28. `Observation_LostNewlyFoundTarget_ReturnsHipFire_DoesNotResumeObservation`.
29. `Observation_SuppressedOrBusy_ClearsRequest_AndDoesNotAdvanceCombatTimer`.
30. `Observation_RepeatedSameInput_DoesNotEmitDecisionChange`.
31. `ManualCombatAimRequest_IsNotObservation_AndWithoutTargetReturnsHipFire`.
32. `CloseTarget_PolicyOnlySelectsHipFire_DoesNotReturnFireCommand`.
33. `ProximityBlock_WinsOverCloseHipFireAndObservation`.

Для каждого перехода дополнительно проверять `CurrentPoseDecisionReason`: `ManualObservation`, `CloseHipFire`, `FarAcquire`, `LostLos`, `Suppressed` и другие значения должны соответствовать причине, а не только итоговой позе.

Отдельный небольшой тест общего range helper:

- preferred fallback 6 м;
- минимум 3 м;
- учёт `HipFireMaxMeters`;
- `exitHip = enterHip × 1.15`;
- одинаковые пороги используются Auto и policy.

### 12.2. EditMode: огонь и контракты

Обновить `WeaponHoldStateMappingTests`:

- `HipFire.CanShootFromPose()` остаётся true;
- `Aiming.CanShootFromPose()` остаётся true;
- Low/High/NotReady остаются false;
- тест поясняет, что фактический HipFire-выстрел дополнительно ограничен дистанцией и общими гейтами.

Добавить/обновить чистые тесты огневого решения, если проверка выносится в отдельную math-функцию:

- близкий HipFire + валидная цель → дистанционный гейт true;
- дальний HipFire → false;
- дальний Aiming → сам дистанционный HipFire-гейт не блокирует;
- отсутствие engageable-цели → false;
- `Observe` + визуальный Aiming → false с приоритетной причиной `observationOnly`;
- специальные позы не проходят через пехотный HipFire-гейт.

Добавить регрессионные EditMode-тесты неизменности характеристик:

- одинаковые weapon/ammo/attachments/stance/pose/distance/состояние дают тот же рассчитанный разброс, что и зафиксированный baseline;
- HipFire threshold остаётся 0.35, Aiming — 1.0;
- время прицеливания и множители отдачи для одинакового входа не изменились;
- Observe не изменяет accuracy cache и не создаёт отдельного боевого модификатора.

### 12.3. PlayMode: интеграция

Добавить `WeaponEngagementPosePlayModeTests.cs` или расширить существующий боевой harness.

Обязательные сценарии:

1. Экипировка без цели → HipFire, Aiming не появляется.
2. Ручной запрос Aiming без цели → HipFire.
3. Близкая цель из NotReady → HipFire, после AimProgress 0.35 и остальных условий возможен успешный выстрел.
4. Дальняя цель → видимый HipFireAcquire, затем Aiming; выстрел только после соответствующего порога прицела.
5. Дальняя цель при принудительной тестовой попытке выстрела из HipFire → `NotReady` с причиной `hipFireRange`, патрон не расходуется.
6. Близкий HipFire-выстрел → `Success`, патрон расходуется один раз.
7. Aiming по дальней цели → `Success` после готовности.
8. Переход дальняя → близкая → Aiming сменяется HipFire.
9. Переход близкая → за `exitHip` → HipFire-огонь запрещается сразу, затем включается Aiming.
10. Потеря LOS → HipFire и 0 новых выстрелов.
11. Потеря SelectedTarget → HipFire удерживается не менее нескольких секунд.
12. Смена близкой цели на дальнюю не сохраняет старое разрешение HipFire.
13. Hold/RoE запрет при близкой цели → автоматическая fire discipline не производит выстрел.
14. Союзник на линии огня при близкой цели → `LineOfFireBlocked`, дистанция не обходит safety.
15. Reload/пустой магазин/fast-move/proximity → соответствующие существующие запреты сохраняются.
16. Prone/rocket/vehicle/turret — регрессия исключений.
17. Ручной Observe без цели → `IsObservationActive = true`, визуальный Aiming, при установленной оптике `CurrentVisionProfile.IsScopeActive = true`.
18. Observe без оптики → scope не активен, обычное зрение не увеличено, огонь всё равно запрещён.
19. Прямой `TryFireSingleShot()` во время Observe → `NotReady`, причина `observationOnly`, боеприпасы и `ShotFired` не изменяются.
20. Fire discipline во время Observe без цели → не удерживает виртуальный курок и не вызывает StartFiring.
21. Observe + звук/память/SelectedTarget без aim point → наблюдение сохраняется, боевой Aiming и выстрел не возникают.
22. Observe + близкая engageable-цель → наблюдение снято, HipFire, далее разрешённый огонь по обычным правилам.
23. Observe + дальняя engageable-цель → наблюдение снято, сразу боевой Aiming без промежуточного HipFire, HipFireAcquire и повторной задержки 0.15 с; дистанционная история создаётся заново, выстрел возможен только после `AimProgress >= 1.0` и прохождения остальных гейтов. Покадрово записать EffectivePoseState и число смен vision profile: не должно быть HipFire down/up и повторной инвалидации неизменного optic profile.
24. После потери найденной в Observe цели → HipFire, `IsObservationActive = false`, наблюдение не восстанавливается.
25. Повторная команда Observe, выбор другой позы и команда огня → корректный выход; команда огня без цели не создаёт выстрел.
26. Fast-move/proximity/reload/busy/equip/vehicle/incapacitated во время Observe → отмена без автоматического restore; после снятия блокировки вычисляется обычная текущая поза.
27. Удержание Observe 10 секунд → одна смена vision profile на входе, ни повторной инвалидации, ни дополнительных immediate scans; при выходе в HipFire одно обратное обновление, при выходе в дальний боевой Aiming повторной смены optic profile нет.
28. При близкой цели нет обязательной паузы 0.15 с, но первый выстрел не происходит раньше AimProgress 0.35, визуальной готовности и barrel/LOF gates.
29. При active proximity и близкой цели поза HighReady, HipFire-выстрел и Observe невозможны; после снятия proximity решение пересчитывается с новым acquire state.

Для повторного использования `SquadCombatTests.SpawnFaceoff()` добавить параметр дистанции вместо копирования всего harness. Близкие тесты ставить цель внутрь рассчитанного `enterHip`, дальние — за `exitHip` с запасом, чтобы результат не зависел от конкретного ствола и навыков юнита.

### 12.4. Обновление существующих тестов

- `FacingContinuityTests`: сценарии `ArmedAimingNoTarget...` перевести на новый инвариант «запрос Aiming без цели даёт HipFire». Сам facing проверять в допустимой боевой позе, а не требовать запрещённый Aiming.
- `SquadCombatTests`: текущий `SpawnFaceoff()` ставит противника на 25 м и затем вручную назначает HipFire. Для HipFire visual/fire тестов использовать близкую дистанцию; для 25 м ожидать автоматический Aiming. Не отключать цепочку молча ради сохранения старого ожидания.
- `SoundReactionPoseTests`: команда огня из NotReady по-прежнему поднимает HipFire; добавить, что звук без aim point не даёт Aiming/выстрела.
- `WeaponHoldStateMappingTests`: не записывать ошибочное ожидание «HipFire никогда не стреляет».
- AI Readiness/E18: «враг → Aim» заменить на «engageable + дистанция → HipFire/Aiming по правилам»; AI без команды игрока не должен включать Observe.
- Тесты `UnitVisionProfile` и scope sweep: отделить боевой Aiming от Observe; оба включают существующую оптику, но только Observe дополнительно проверяется на запрет огня и отсутствие повторной инвалидации профиля.
- Тесты `ActionPanelController`: кнопка ручного боевого Aiming удалена; «Наблюдать» вызывает только observation API и корректно отображает активное/недоступное состояние.
- Все тесты, использующие `ApplyDefaultEquippedPose()` как способ получить Aiming, перевести на явную постановку engageable-цели и ожидание цепочки; для наблюдения без цели использовать `SetObservationWanted(true)`, а не подмену SelectedTarget.

### 12.5. Прогон

1. Сначала новый EditMode policy suite.
2. Затем весь EditMode.
3. Затем точечные PlayMode позы и огня.
4. Затем весь PlayMode.
5. После внедрения плана 2 повторить fast-move/restore пересекающиеся тесты один раз, а не поддерживать два разных набора ожиданий.

Красные тесты нельзя «чинить» ослаблением safety-гейтов или возвратом ручного Aiming без цели.

## 13. Ручная проверка результата

### 13.1. Диагностика выбранного юнита

В существующий pose/fire debug вывести по событию изменения:

```text
target=<id>
pose=<HipFire/Aiming>
phase=<Idle/Acquire/Aiming/Observe>
reason=<enum>
observation=<true/false>
distance=<м>
enterHip=<м>
exitHip=<м>
acquireRemaining=<с>
hipRangeValid=<true/false>
aimProgress=<0..1>
fireGate=<ok/причина>
```

В обычной игре спама в Console быть не должно.

### 13.2. Сценарии приёмки

Перед каждым сценарием фиксировать фактические `enterHip/exitHip` выбранного оружия. Не принимать результат только «на глаз»: сверять позу, дистанцию, число выстрелов и лог переходов.

| № | Действие | Ожидаемый наблюдаемый результат |
|---:|---|---|
| 1 | Экипировать оружие без противника | Юнит стоит от бедра, не поднимает прицел, не стреляет |
| 2 | Несколько раз запросить Aiming без цели | Поза остаётся HipFire, нет цикла переходов |
| 3 | Показать близкого противника из peaceful NotReady | Юнит поднимает оружие от бедра; после готовности начинает разрешённый огонь без перехода в Aiming |
| 4 | Показать дальнего противника | Видна короткая ступень HipFire, затем устойчивый Aiming; дальнего HipFire-выстрела нет |
| 5 | Приблизить дальнюю цель до `enterHip` | Юнит опускает оружие в HipFire и продолжает бой от бедра |
| 6 | Удалить её за `exitHip` | HipFire-огонь прекращается сразу; после 0.15 с устойчивый Aiming |
| 7 | Держать цель внутри гистерезиса 10 секунд | Поза не меняется ни разу, нет звука/анимационных дёрганий |
| 8 | Скрыть цель за стеной | Aiming прекращается, юнит остаётся HipFire, выстрелов по LastKnownPosition нет |
| 9 | Снова показать дальнюю цель | Acquire-задержка выполняется заново, затем Aiming |
| 10 | Убрать цель совсем | Юнит остаётся HipFire сколько угодно, сам не входит в Aiming |
| 11 | Дать только звук/доклад без видимой цели | Нет Aiming и выстрелов; реакция тревоги соответствует существующим правилам |
| 12 | Поставить союзника между близким противником и стволом | Автоогонь не начинается/останавливается по LOF |
| 13 | Переключиться с близкой цели на дальнюю | Старое HipFire-разрешение не переносится, таймер начинается заново |
| 14 | Повторить близкий контакт при reload и пустом магазине | Нет выстрела; работает обычная перезарядка |
| 15 | Повторить контакт во время Run/Sprint и proximity | Высокоприоритетные правила не срываются автоматикой |
| 16 | Проверить prone, гранатомёт и турель | Их прежнее поведение не изменилось |
| 17 | Включить «Наблюдать» без цели с оптикой | Юнит визуально прицеливается, scope активен, UI показывает Observe; выстрел и виртуальный курок не работают |
| 18 | Повторить наблюдение без оптики | Визуальный Observe есть, дальность обычного зрения не изменилась, огонь запрещён |
| 19 | Во время Observe дать звук/память, затем показать близкую цель | По звуку ничего не меняется; по engageable-цели Observe завершается и начинается обычный HipFire-контакт |
| 20 | Во время Observe показать дальнюю цель, затем убрать её | Observe завершён → сразу боевой Aiming без опускания оружия и повторной задержки; выстрел только при полной готовности; после потери цели HipFire, Observe сам не возвращается |
| 21 | Отменить Observe повторной командой, затем через Run/Sprint и proximity | Наблюдение отменяется, после остановки/снятия блокировки не восстанавливается само |
| 22 | Проверить лог при повторном обнаружении цели и отказах огня | Причина однозначна: `CloseHipFire`, `FarAcquire`, `hipFireRange`, `observationOnly` и т.д.; повторного спама нет |

Дополнительно посмотреть визуальную часть:

- оружие не проскакивает мгновенно через промежуточные позы;
- левая рука не отрывается от хвата;
- ствол не стреляет явно мимо из-за смены дистанционного режима;
- HipFire и Aiming используют свои существующие допуски и пороги;
- после остановки переключений нет повторного idle crossfade каждый кадр.

## 14. Критерии готовности и приёмки

Работу можно принять только когда выполнено всё:

### Поведение

- [ ] Вооружённый пехотный юнит без цели по умолчанию находится HipFire.
- [ ] Автоматический боевой Aiming без engageable-цели невозможен ни из одного входа.
- [ ] У обычной пехоты вне special-поз визуальный Aiming без цели существует только в явном Observe; `IsObservationActive = true`, а выстрел запрещён даже при прямом вызове.
- [ ] Observe использует существующую оптику без нового perception-контура; звук/память его не завершают, engageable-цель завершает всегда.
- [ ] Из Observe близкая цель переводит в HipFire, а дальняя — сразу в боевой Aiming без HipFire down/up и повторной acquire-задержки; полный AimProgress и остальные огневые гейты обязательны.
- [ ] После боя, fast-move, proximity, busy или смены оружия Observe автоматически не восстанавливается.
- [ ] Близкая цель удерживается в HipFire и автоматический огонь возможен через существующую боевую цепочку.
- [ ] Дальняя цель переводит юнита HipFire → Aiming за настроенную фиксированную задержку.
- [ ] Дальний HipFire-выстрел невозможен даже при прямом вызове `TryFireSingleShot()`.
- [ ] Потеря LOS/aim point возвращает HipFire и прекращает огонь.
- [ ] Потеря цели оставляет HipFire без автоматического спада в другую позу.
- [ ] LowReady/HighReady остаются ручными спокойными позами без цели.
- [ ] Гистерезис и сброс истории работают; нет осцилляции и переноса дистанции между целями.
- [ ] RoE, CombatIntent, G6, LOF, боеприпасы, reload и fast-move не ослаблены.
- [ ] Policy не вызывает StartFiring и не содержит самостоятельного решения об огне по дистанции.
- [ ] Точность, урон, отдача и пороги AimProgress не изменились относительно baseline.
- [ ] Prone/rocket/vehicle/turret сохранены как исключения.

### Тесты

- [ ] Все новые EditMode policy/range тесты зелёные.
- [ ] Все новые PlayMode интеграционные тесты зелёные.
- [ ] Обновлённые существующие EditMode и PlayMode тесты зелёные.
- [ ] В Console нет красных ошибок и повторяющегося спама гейтов.

### Производительность

- [ ] Нет новых LOS/LOF/Physics-запросов.
- [ ] Нет managed allocations в steady-state policy.
- [ ] Нет дополнительного Update/владельца позы.
- [ ] Повторный Profiler-замер соответствует бюджету из раздела 11.
- [ ] Нет повторных переходов позы при неизменном входе.

### Документация

- [ ] Связанные планы 2–4 больше не утверждают, что HipFire полностью не стреляет.
- [ ] Комментарии в коде и тестовые имена описывают новую модель.
- [ ] Зафиксированы фактические пороги хотя бы для базового M4 и результаты ручной приёмки.

## 15. Порядок реализации

1. **Baseline:** прогнать текущие тесты и записать производительность.
2. **Range helper:** общие enter/exit и EditMode граничные тесты.
3. **Чистая policy:** автомат, гистерезис, таймер, причина, дистанционное право; сначала все EditMode-тесты.
4. **Интеграция в ready-слой:** один tick, один владелец, уведомления только по изменению; флаг включения цепочки для быстрого отката.
5. **Все входы Aiming:** default equip, peaceful exit, E-cycle, Auto, AI Readiness, debug UI и тестовые harness.
6. **Дистанционный fire gate:** `EvaluateWeaponCanFireEventually`, фактический выстрел, диагностика `hipFireRange`.
7. **Observe:** ручной вход/выход, запрет `observationOnly`, завершение по engageable-цели, отмена без restore, UI и существующая активация оптики; сначала EditMode, затем PlayMode vision/fire.
8. **Диагностика и регрессия характеристик:** reason/snapshot, отсутствие повторных событий, неизменность accuracy/recoil/AimProgress.
9. **PlayMode:** близкий/дальний огонь, потеря LOS, смена цели, safety, Observe и исключения.
10. **Обновление старых тестов:** особенно 25-метровый HipFire harness и Aiming без цели.
11. **Ручная приёмка:** таблица раздела 13, запись фактических логов.
12. **Производительность:** повторный замер, включая Observe против старого Aiming baseline, затем полный регрессионный прогон.
13. **Синхронизация планов 2–4:** только после утверждения итогового контракта этой цепочки.

Флаг отката должен возвращать прежнюю модель поз без изменения общих safety-гейтов. После стабилизации временные ветки и старый дублирующий Auto-расчёт удалить, чтобы не осталось двух разных правил.

## 16. Обязательные решения для логичности и предсказуемости

Все прежние замечания включены в основной объём. Это не опции и не работа «на потом».

| Решение | Как реализовано в плане | Как проверяется |
|---|---|---|
| Дистанция не нажимает курок | Policy не ссылается на FireController и не вызывает StartFiring; огонь остаётся за G6/fire discipline (разделы 8–10) | EditMode 12.1 №32; PlayMode Hold/RoE/LOF/боеприпасы |
| Peaceful не реагирует боевым Aiming на любой SelectedTarget | Автоматический выход из peaceful только по engageable-цели; звук/память не дают боевого Aiming и огня | EditMode 12.1 №3–4; PlayMode звук/память и NotReady |
| Гистерезис и задержка работают вместе | Общие enter/exit, 15% полоса и фиксированные 0.15 с только перед дальним Aiming | Граничные EditMode, устойчивость 10 с в PlayMode и ручной приёмке |
| Ближний огонь быстрый, но не мгновенный | Нет отдельной acquire-задержки; сохранены визуальный переход, AimProgress 0.35, barrel и LOF | PlayMode 12.3 №28; замер первого выстрела относительно готовности |
| Proximity важнее HipFire и Observe | Proximity стоит выше обоих intent и отменяет Observe без restore | EditMode 12.1 №33; PlayMode 12.3 №29; ручная станция у стены |
| Наблюдение через оптику отделено от боя | Ручной Observe использует визуальный Aiming и существующий vision profile, но имеет отдельный intent и `observationOnly` | EditMode 12.1 №23–31; PlayMode 12.3 №17–27 |
| Найденная цель важнее наблюдения | Engageable-цель очищает observation request: близкая → HipFire, дальняя → прямой боевой Aiming без HipFireAcquire; после боя HipFire без auto-restore | EditMode 12.1 №26–28; PlayMode 12.3 №22–24 |
| Характеристики оружия не подгоняются | Accuracy, recoil, damage, RPM и пороги AimProgress не редактируются | Регрессионные EditMode из 12.2 против baseline |
| Каждое решение имеет понятную причину | Read-only debug snapshot, enum reason и диагностика только по изменению | Проверка reason в policy tests, повторные события и ручной лог без спама |

### 16.1. Почему Observe не нарушает модель «Aiming — для стрельбы»

`Aiming` как **боевой автоматический режим** по-прежнему существует только для дальней engageable-цели. Ручной `SetPoseModeWanted(Aiming)` его не включает.

`Observe` — другой intent: игрок явно просит смотреть через оружие/оптику. Общим является только визуальное положение `Aiming`, необходимое существующей анимации и `UnitVisionProfile`. Огонь запрещён отдельным обязательным гейтом. Поэтому одно и то же положение рук не смешивает два решения:

```text
EffectivePoseState.Aiming + IsObservationActive = false
  → боевой Aiming, возможен огонь после общих гейтов

EffectivePoseState.Aiming + IsObservationActive = true
  → Observe, огонь всегда запрещён
```

У обычной пехоты вне prone/rocket/vehicle/turret любое состояние `EffectivePoseState.Aiming` без цели и без `IsObservationActive` считается ошибкой и должно падать в PlayMode-тесте.

### 16.2. Что считается ошибочным поведением

- Близкий контакт сам вызывает StartFiring в обход G6.
- Peaceful юнит прицеливается по звуку или LastKnownPosition.
- Юнит внутри гистерезиса меняет позу без смены цели/LOS/блокировок.
- Ближний HipFire ждёт специальные 0.15 с, предназначенные только для дальнего Aiming.
- Proximity уступает близкой цели или наблюдению.
- Observe разрешает выстрел, сам включается у AI или сам возвращается после боя/блокировки.
- При обнаружении дальней цели из Observe юнит опускает оружие в HipFire, повторно ждёт acquire или заново инвалидирует неизменный optic profile.
- Во время удержания Observe каждый кадр пересоздаётся vision profile или запускается immediate scan.
- Ради новой механики изменяются разброс, урон, отдача или пороги прицеливания.
- Диагностика показывает только итоговую позу без причины и дистанционных порогов.

## 17. Итоговый результат

После реализации юнит должен вести себя как один последовательный боец:

- спокойно держит оружие от бедра;
- не ходит постоянно с поднятым прицелом без причины;
- при внезапном близком контакте быстро стреляет от бедра, если бой разрешён и безопасен;
- для дальней цели заметно и предсказуемо переходит к прицеливанию;
- не стреляет от бедра по дальней цели;
- не входит в боевое прицеливание по звуку, памяти или пустому месту;
- по явной команде может наблюдать через оружие/оптику без цели, но не стреляет в этом режиме;
- прекращает наблюдение при реальной цели и не возобновляет его сам после боя или блокировки;
- не дёргает оружие на границе дистанции;
- после боя остаётся от бедра;
- использует уже существующие восприятие, анимации и огневые проверки без дополнительной регулярной физической нагрузки.
