# Боевая цепочка: от появления противника в зоне обзора до поражения стороны

> Дата: 2026-12-10
> Область анализа: `Assets/_Scripts` (Unit/Vision, Unit/AI, Shooting, Health, CombatEvents, Unit/Squads, Vehicle)
> Метод: чтение исходников, трассировка вызовов и констант. Код не изменялся.

## 0. Очередь внедрения и конфликты

**Порядок внедрения: 3 из 4.** Файл служит базой анализа и будущим планом переработки: доработать механизм из разделов 1–13 и закрыть (или явно вынести за скобки) разрывы из раздела 14. Конкретная программа оптимизации реакции, тесты и критерии приёмки находятся в разделах 15–27 и имеют приоритет над исходным анализом. Реализация начинается после `1_Aim_Chain_Plan_2026-12-10.md` и `2_Run_Sprint_Ready_Plan_2026-12-10.md`.

Связанные планы:
- `1_Aim_Chain_Plan_2026-12-10.md` — модель HipFire/Aiming;
- `2_Run_Sprint_Ready_Plan_2026-12-10.md` — Run/Sprint fast-move;
- `4_AI_Unit_QA_Plan_2026-12-10.md` — автотесты и ручная приёмка (пишутся после переработки).

Зависимости:
- Переработка опирается на финальные правила плана 1: Aiming автоматический, HipFire стреляет только по близкой engageable-цели, ручной боевой Aiming убран.
- Переработка опирается на fast-move и позы движения из плана 2: бой и ИИ не должны срывать Run/Sprint.
- После планов 1–2 разделы 6.7 и 8.5 этого анализа устаревают; план переработки писать от нового состояния.

Конфликты и решения, которые нужно зафиксировать при планировании (в анализе не исправляются):
1. Дефолтный RoE SelfDefense (разрыв 1): оставить «ответ только после обстрела» или менять; от этого зависят QA E7/E8.
2. Две независимые цели `EngageTarget`/`SelectedTarget` (разрыв 2): свести к одному источнику до переработки G6.
3. Смерть и `CombatEvent.Death` (разрывы 9–10): определить потребителей события и реакции AI/отрядов/UI; от этого зависят QA E22 и станции приёмки.
4. Маршруты, зоны, suppression (разрывы 5–7): подключать overlay/zone/suppression к фактическому поведению или оставить телеметрией.
5. Техника и мораль (разрывы 11–12): явно исключить или выделить в отдельные подпланы.
6. Огневые гейты и G6 (разрыв 13): согласовать с гейтом HipFire из плана 1 и fire discipline.

## 1. Резюме

В проекте нет единого боевого цикла. Работают три параллельных конвейера, синхронизированных через общий `PerceivedContact`:

```
ВОСПРИЯТИЕ (UnitVision)
  → UnitPerception.ApplyVisionFrame
  → КОНТАКТ (DetectionProcessor: Q, progress, identity, memory)
      ├──────────────────────────────┐
      ▼                              ▼
ВЫБОР ЦЕЛИ (TargetSelector)     AI (AIPerceptionSensor
      │                          → UnitAIController)
      │                              │ CombatIntent + Use of Force
      ▼                              ▼
РЕШЕНИЕ G6 (EngagementDecisionController)
      ▼
ОГОНЬ (FireDiscipline → FireController → Hitscan)
      ▼
УРОН/ТРАВМА (DamageableTarget → броня/шлем → UnitHealth)
      ▼
НОКАУТ/СМЕРТЬ (UnitConsciousness → UnitHealthDeteriorationController)
      ▼
РЕАКЦИИ (UnitLifeGate, SquadAvailabilityWatcher, UI, ragdoll)
```

Ключевой контракт зафиксирован в `Assets/_Scripts/Unit/Vision/VisionSystemContract.cs:25-38`:

- `Observed` (восприятие) ≠ `Selected` (выбор цели) ≠ `Engageable` (можно стрелять) ≠ `Fire`;
- звук и доклады союзников не создают `VisionObservation`, AimPoint, LOS и не дают огонь;
- `LastKnownPosition` не является точкой прицеливания.

Формальной системы победы/поражения, целей миссии и условия завершения боя в коде нет. Бой фактически прекращается, когда не остаётся целей, доступных для атаки (живых и в сознании).

---

## 2. Порядок исполнения в кадре

| Порядок | Компонент | Фаза | Что делает |
|---:|---|---|---|
| 0 | `UnitVision` | Update | тик `ScopeScanController`, wake-события, плановый скан |
| 0 | `UnitVision` | LateUpdate | выдача Detail-слотов, выполнение Detail-сканов |
| 10 | `DetectionProcessor` | LateUpdate | контакты, Q, память, звук, доклады |
| 15 | `AIPerceptionSensor` | LateUpdate | сборка `AIPerceptionFrame` каждый кадр |
| 20 | `TargetSelector` | LateUpdate | выбор цели |
| 25 | `AISchedulerRunner` / `UnitAIController` | Update | AI-тик |
| 27 | `CombatReadinessController` | Update | поза готовности |
| 30 | `EngagementDecisionController` | Update | решение G6 |
| 54 | `UnitWeaponFireDisciplineController` | Update | план серии |
| 56 | `UnitWeaponFireController` | Update | исполнение выстрелов |
| 95 | `UnitCombatLifecycleScheduler` | LateUpdate | 4 Гц refresh G6/readiness |
| 96 | `DetectionMaintenanceScheduler` | LateUpdate | 4 Гц обслуживание контактов |
| 97 | `TacticalUnderFireTicker` | LateUpdate | окна UnderFire/suppression |

Источники: `DetectionProcessor.cs:16`, `AIPerceptionSensor.cs:8`, `TargetSelector.cs:12`, `UnitAIController.cs:23`, `CombatReadinessController.cs:10`, `EngagementDecisionController.cs:11-13`, `UnitWeaponFireDisciplineController.cs:9`, `UnitWeaponFireController.cs:10`, `UnitCombatLifecycleScheduler.cs:8`, `DetectionMaintenanceScheduler.cs:9`, `TacticalUnderFireTicker.cs:8`.

`UnitVision` не имеет `DefaultExecutionOrder`, его `Update` идёт в стандартной очереди (`Assets/_Scripts/Unit/Vision/UnitVision.cs:558`). `DetectionProcessor` не имеет собственного `Update`: событийный путь вызывается из `UnitPerception.ApplyVisionFrame` во время скана, обслуживание — из `DetectionMaintenanceScheduler`.

---

## 3. Этап 1. Восприятие: появление противника в зоне обзора

### 3.1. Владелец сканирования

Сканы инициирует сам `UnitVision`:

- `Update` каждый кадр тикает `ScopeScanController` (`UnitVision.cs:614-630`);
- обрабатывает wake-события (`UnitVision.cs:635`, `1415`);
- проверяет `Time.time >= m_NextScanTime` и немедленный рескан при повороте прицела > 2.5° (`UnitVision.cs:643-659`, `2418-2435`);
- в `LateUpdate` выполняет двухфазный Detail-скан: `CompleteGrantedDetailIfNeeded` → `VisionScanScheduler.FlushPendingDetailIfNeeded` (`UnitVision.cs:689`, `1153-1163`).

Компоненты пайплайна добавляются автоматически: `DetectionProcessor`, `ScopeScanController`, `TargetSelector`, `EngagementDecisionController` (`UnitVision.cs:720-734`). Без `UnitVisionRegistry` и команды сканирование не идёт (`UnitVision.cs:565-566`).

### 3.2. Уровни детализации

`ResolveObserverTier` (`UnitVision.cs:1286-1323`) и `VisionLodMath.ResolveObserverTier` (`Assets/_Scripts/Unit/Vision/VisionLodMath.cs:32-47`):

| Tier | Условие | Множитель интервала |
|---|---|---:|
| `Detail` | immediate-скан, есть SelectedTarget, RecentlyLost или просрочен DetailDue | 0.75 |
| `RangeFov` | с последнего Detail прошло ≥ `DiscoverIntervalSeconds` (0.5 c) | 1.0 |
| `Cheap` | с последнего membership-прохода прошло ≥ `MembershipIntervalSeconds` (1.5 c) | 1.75 |
| `Idle` | иначе | 3.0 |

Множители: `VisionLodMath.cs:19-22`, `49-62`.

Frequency bands (`VisionFrequencyPolicy.cs:17-48`):

| Band | Условие |
|---|---|
| `Critical` | immediate scan или активное окно `ImmediateThreat` |
| `Combat` | selected target / RecentlyLost / queued DetailDue / наблюдаемый hostile / CombatWake |
| `Normal` | противник в пределах perception range или ближайший ≤80 м |
| `Far` | противник дальше 200 м либо данных нет |

Normal-band даёт дополнительный ×1.5 к интервалу (`VisionFrequencyPolicy.cs:15`, `UnitVision.cs:998-999`).

Итоговый интервал: базовый random 0.25–0.45 c × tier scale × band scale × `PerformanceIsolation.PerceptionThrottleMul` + jitter 0–50 мс (`UnitVision.cs:993-1004`, `PerceptionWorkStagger.cs:33-34`). Первый скан смещён стабильной фазой юнита (`UnitVision.cs:1011-1017`).

### 3.3. Глобальные бюджеты

- Detail-слотов на кадр: 8; Combat 6, Normal 2, Far 0 (`VisionScanScheduler.cs:22-33`, `VisionLodMath.cs:30`).
- Immediate/forced Detail обходит лимит (`VisionScanScheduler.cs:72-78`).
- Лучей на кадр: 160 (`VisionRayBudget.cs:16`).
- LOS-кэш: TTL 0.3 c, сдвиг >0.35 м или поворот >2.5° инвалидирует (`UnitVision.cs:71-72`, `VisionLodMath.cs:99-110`).

Не-immediate Detail двухфазный:

1. `RequestDetailSlot(id, score, band)` (`VisionScanScheduler.cs:89-113`);
2. `FlushPendingDetailIfNeeded` сортирует запросы по band, score и id (`VisionScanScheduler.cs:115-169`, `275-284`);
3. если слот не выдан, пустой кадр не применяется, скан переносится (`UnitVision.cs:1168-1177`).

Score запроса: attention ×1–2.5, +4 за selected, +3 за RecentlyLost, +1.5 за starve-frame, до +2 за близость противника (`UnitVision.cs:1213-1277`, `VisionDetailPriorityMath.cs:9-34`).

### 3.4. Кандидаты

`UnitVision.CollectCulledCandidates` → `VisionCandidateProvider.Collect` (`VisionCandidateProvider.cs:71-156`):

- источник — `UnitVisionRegistry.GetOpponents(viewerTeam)` (`UnitVisionRegistry.cs:87-95`), только `Player ↔ Enemy`;
- отбрасываются self, неактивные, `!IsTargetable`, мёртвые (`VisionCandidateProvider.cs:85-107`);
- грубый cull по дистанции `ResolvedMaxRange + 4 м` (`VisionCandidateProvider.cs:118-119`);
- для Player добавляются цели стрельбища (`VisionCandidateProvider.cs:135-155`).

### 3.5. Проверка Range/FOV

Профиль глаза (`Assets/_Scripts/Unit/Vision/UnitVisionProfile.cs:59-65`):

- обзор **120°** (half 60°), дальность **150 м**;
- периферия: 50 м, half 90°;
- оптика: **8°** (half 4°), 150–300 м, только в `Aiming` или always-aimed (passenger/turret).

`RunRangeFovPass` (`UnitVision.cs:1519-1614`) использует запас `CoarseFovPadDegrees = 8°` и `CoarseRangePadMeters = 4 м` (`UnitVision.cs:66-67`), проверяя root, bounds center и `ClosestPoint` (`VisionGeometry.cs:31-62`). Попадание в eye/scope ставит отложенный Detail на +0.35 c (`UnitVision.cs:1603-1604`). RangeFov-проход не применяет кадр и не тратит LOS.

### 3.6. LOS-«лестница»

`VisibilityChecker.TryResolveSteppedAimPointEx` (`Assets/_Scripts/Unit/Vision/VisibilityChecker.cs:146-264`):

| Шаг | Точка | Exposure | VisiblePart | CoverState |
|---|---|---:|---|---|
| 1 | центр груди | 1.0 | Chest | Open |
| 2 | макушка/голова | 0.5 | Head | Partial |
| 3 | ближний фланк | 0.3 | Left/RightFlank | Partial |
| 4 | дальний фланк (≤12 м) | 0.3 | противоположный фланк | Partial |

Максимум 4 луча на пару, early exit на первом видимом сэмпле (`VisibilityChecker.cs:162-264`). Константы exposure: `VisionSteppedExposure.cs:13-45`.

`HasLineOfSightToPointEx` (`VisibilityChecker.cs:357-459`):

- берёт ray budget (`:381`);
- `Physics.RaycastNonAlloc` с `QueryTriggerInteraction.Collide` (`:392-398`);
- пропускает свои коллайдеры, прозрачные стекла, нетаргетные triggers (`:419-425`);
- видимость — если ближайший target-hit ближе ближайшего blocker (`:427-449`);
- при исчерпании бюджета возвращается `BudgetExhausted`, отрицательный кэш не пишется (`:381-386`, `UnitVision.cs:2219-2225`).

### 3.7. Наблюдение

После успешного LOS:

- eye-точка классифицируется `VisionZoneMath.TryClassify` (`UnitVision.cs:1942-1961`, `VisionZoneMath.cs:8-36`);
- optic — `VisionGeometry.IsWithinRangeAndFov` (`UnitVision.cs:2236-2240`);
- `BuildVisibleObservation` заполняет `Target`, `Position`, `AimPoint`, `HasAimPoint`, `VisiblePart`, `CoverState`, `FovOffsetDegrees`, `Exposure01`, `Source`, `Zone` (`UnitVision.cs:2259-2286`, `VisionObservation.cs:7-36`).

Scope sweep (`UnitVision.cs:1683-1716`):

- работает только при активной оптике;
- дубликаты eye-прохода пропускаются (`:1761-1775`);
- не более 6 живых LOS-запросов за scope-скан (`UnitVision.cs:33`, `1778-1786`);
- `ScopeScanController` ведёт сектор ±60°, скорость 25°/с, шаг 2°, максимум 0.22 c между запросами (`ScopeScanController.cs:13-19`, `149-209`).

---

## 4. Этап 2. Контакт и обнаружение

### 4.1. Применение кадра

`UnitVision.RunVisionScan` вызывает `UnitPerception.ApplyVisionFrame` (`UnitVision.cs:1676-1677`). `UnitPerception` (`UnitPerception.cs:56-109`):

- считает semantic fingerprint кадра;
- пропускает идентичный кадр через `VisionFrameApplyPolicy.ShouldApply` (`VisionFrameApplyPolicy.cs:16-28`), если не было `ForceNextVisionFrameApply`;
- заменяет `m_Observations`, вызывает `PerceptionChanged`, затем всегда `PerceptionFrameApplied`.

`DetectionProcessor` подписан на `PerceptionFrameApplied` (`DetectionProcessor.cs:564-578`).

### 4.2. Событийная обработка кадра

`DetectionProcessor.OnPerceptionFrameApplied` (`DetectionProcessor.cs:858-967`):

- для видимой цели с существующим контактом: `CurrentEvaluation`, `LastObservation`, `Target`, `ObservationState = Observed`, `LastSeenTime/Position`, `LastSeenConfidence = 1`, сброс lost-таймера (`:885-904`);
- для новой цели: накопление evidence в `PendingTrack` (`:912-929`);
- для отсутствующих в кадре: `CurrentEvaluation = ClearedIdleMovement` (Q=0); `Observed → RecentlyLost` (если цель engageable) либо `Lost` (`:939-961`);
- в конце: `MarkContactsChanged`, `RefreshRecentlyLostCache`, `IntegrateProgressOnEvent` (`:963-966`).

`Observed` означает «виден сейчас» и ортогонален `Detected`. `PerceivedContact.CanTarget` требует `Detected` **или** историю обнаружения **или** невизуальное знание (`PerceivedContact.cs:86-87`).

### 4.3. Качество Q

`DetectionProcessor.BuildEvaluation` (`DetectionProcessor.cs:1475-1539`):

- `D` — дистанция (`DetectionQualityMath.cs:63-70`);
- `F` — угол/FOV: оптика `FovFactor(...)`, периферия квадратично от 0.3 к 0.2, focused квадратично от 1 к 0.3 (`DetectionProcessor.cs:1491-1511`, `DetectionQualityMath.cs:85-110`);
- `E` — только стойка: стоя 1.0, присед 0.6, лёжа 0.35 (`VisionSteppedExposure.cs:30-35`); exposure фланка в Q не входит (`DetectionProcessor.cs:1522-1527`);
- `M` — движение: idle 1.0, walk ≥0.6 м/с → 1.15, run ≥3.2 м/с → 1.35, cap 1.5 (`DetectionProcessor.cs:1585-1595`, `DetectionQualityMath.cs:113-132`).

`Q = clamp01(D × F × E × M)` (`DetectionQualityMath.cs:135-143`).

Attention не входит в Q, а умножает скорость роста progress (`DetectionProcessor.cs:1551-1583`, `AttentionMath.cs:10-48`).

### 4.4. Накопление progress

`DetectionQualityMath.IntegrateProgress` (`DetectionQualityMath.cs:189-220`), константы `DetectionProcessor.cs:124-129`:

- `AcquireTime = 0.35 c`, `LossTime = 2.5 c`;
- `AcquireThreshold = 0.25`, `LoseThreshold = 0.20`;
- `AcquisitionExponent = 3.8`;
- при `Q > 0.25`: progress += `AcquisitionFactor(Q, 3.8) × attention × (1/0.35) × dt`;
- при `0.20 < Q ≤ 0.25`: удержание;
- при `Q ≤ 0.20`: progress -= `(1-Q) × (1/2.5) × dt`.

`AcquisitionFactor = Q / (1 + 2.8 × (1-Q))` (`DetectionQualityMath.cs:151-161`).

Состояния (`DetectionQualityMath.cs:222-229`):

- `Undetected` — progress ≤ 0;
- `Detecting` — 0 < progress < 1;
- `Detected` — progress ≥ 1.

Порог `Detected` = **1.0**. Порог 0.25 — минимальный Q, при котором progress растёт. При Q=1 рост занимает ~0.35 c; на краю — секунды.

Интегрирование для существующего контакта идёт в `TickContacts` на 4 Гц (`DetectionProcessor.cs:799-809`), поэтому смена `DetectionState` у созданного контакта квантуется 4 Гц; `Observed` и `LastSeen` обновляются событийно сразу.

### 4.5. Создание контакта

- из vision: `PromotePending` при progress > 0 (`DetectionProcessor.cs:702-762`);
- из звука/доклада: `EnsureContact` с `DetectionProgress = 0`, `State = Undetected`, `ObservationState = NotObserved` (`DetectionProcessor.cs:1059-1077`).

### 4.6. Потеря и перезахват

`TickContacts` (`DetectionProcessor.cs:764-856`):

- `RecentlyLost → Lost` через 5 c (`:813-824`, `DetectionProcessor.cs:134`);
- если RecentlyLost и цель больше не engageable — `Lost` сразу (`:826-828`);
- удаление контакта при `Undetected + Lost` по умолчанию выключено (`:830-836`, `:136`).

Новое наблюдение снова ставит `Observed` и сбрасывает lost-таймер (`:894-902`). DetectionProgress при этом не сбрасывается. `HasDetectionHistory` сохраняет возможность выбора цели после остывания progress.

### 4.7. Память

`TickMemory` (`DetectionProcessor.cs:1127-1150`):

- `Observed` → `LastSeenConfidence = 1`, `LastKnownPosition = LastSeenPosition`;
- `NotObserved` → 0;
- `RecentlyLost/Lost` → `MemoryDecayMath.Evaluate(elapsed, 1, 30 c, 1.5)`;
- `remaining = (1 - elapsed/horizon)^shape` (`MemoryDecayMath.cs:12-40`);
- stale при `0 < confidence ≤ 0.25` (`MemoryDecayMath.cs:52-56`).

`Lost` не означает «забыт»: контакт может быть Lost, но иметь память до 30 c.

### 4.8. Identity и Threat

`TickIdentity` → `IdentityKnowledgeMath.ApplyToContact` (`DetectionProcessor.cs:1116-1125`, `IdentityKnowledgeMath.cs:146-176`):

- identity растёт со скоростью `Q / 4 c` при Observed и известном cue;
- commit при `IdentityConfidence ≥ 0.5` (`IdentityKnowledgeMath.cs:12-26`, `88-105`);
- cue — `VisualIdentityEvidence`, маппится по стороне наблюдателя (`DetectionProcessor.cs:1199-1215`);
- конфликтующий cue сбрасывает identity (`IdentityKnowledgeMath.cs:156-161`);
- Threat: Hostile ≤25 м — High, ≤80 м — Medium, иначе Low; не-hostile — None (`IdentityKnowledgeMath.cs:122-144`).

До identity-коммита контакт для AI остаётся Unknown, а не Hostile.

### 4.9. Звук и доклады союзников

Звук:

- `WorldSoundHub.PublishGunshot/PublishExplosion`; вызовы из `UnitWeaponFireAudio.cs:67` и взрывов;
- дальность: gunshot 300 м, explosion 500 м, по классам оружия 140–500 м, suppressor уменьшает (`SoundEvidenceMath.cs:9-74`);
- `confidence = strength × (1 - distance/range)` (`SoundEvidenceMath.cs:30-35`);
- repeat gate: первый звук сразу, повтор 0.5 c в покое / 1 c в бою (`SoundReceptionGate.cs:12-17`, `46-83`);
- контакт получает `SoundConfidence`, `SoundTime`, `SoundPosition`, `SoundType`; `ObservationState` остаётся `NotObserved`, AimPoint не создаётся (`DetectionProcessor.cs:969-1012`);
- затухание 3 c (`SoundKnowledgeMath.cs:7-8`, `DetectionProcessor.cs:1152-1173`).

Доклады:

- `TryPublishAllyReports` на 4 Гц: только Observed, не Friendly, не self; первый сразу, далее не чаще 1 c и при смене identity или сдвиге ≥8 м (`DetectionProcessor.cs:1306-1356`, `AllyReportEvidenceMath.cs:9-39`);
- `WorldAllyReportHub`: своя не-Neutral команда, радиус 80 м, throttle 0.5 c на пару, бюджет 64 доставки/кадр (`WorldAllyReportHub.cs:27-28`, `81-177`);
- получатель заполняет `SharedConfidence`, `SharedTime`, `SharedPosition`, `SharedIdentity`, `SharedReporter`; затухание 8 c (`DetectionProcessor.cs:1014-1057`, `SharedKnowledgeMath.cs:6-7`, `DetectionProcessor.cs:1175-1197`);
- доклад/звук дают `CanTarget`, но не `Observed`, не AimPoint, не LOS.

---

## 5. Этап 3. Выбор цели (G5)

### 5.1. Запуск

- `DetectionProcessor.RaiseContactsChanged` → `SyncTargetSelectorSelection` → `TargetSelector.RequestSelection(false)` (`DetectionProcessor.cs:1660-1693`);
- `TargetSelector` также подписан на `ContactsChanged` (`TargetSelector.cs:1068-1089`);
- `RequestSelection` не чаще 0.1 c, `force` обходит throttle (`TargetSelector.cs:346-367`, `TargetSelectionThrottle.cs:7-20`).

### 5.2. Кандидаты и eligibility

`SelectFromContactsUnguarded` (`TargetSelector.cs:444-779`):

- кандидаты — `DetectionProcessor.Contacts`, а не `UnitPerception.Observations`;
- отбрасываются LoF-suppressed, не прошедшие revalidation, world non-hostile (`TargetSelector.cs:895-904`);
- `ContactSelectionEligibility.Evaluate` (`ContactSelectionEligibility.cs:68-134`) требует:
  - `HasKnowledge`,
  - `CanTarget`,
  - `IsWorldEngageable`,
  - не Friendly identity/relationship,
  - не Neutral identity;
  - Unknown разрешён, stale разрешён по умолчанию.

`TargetEngageability.IsEngageable` (`TargetEngageability.cs:9-24`):

- `UnitConsciousness.IsTargetableTarget` — жив и в сознании;
- `ShootingRangeTarget` или `DamageableTarget.IsAlive`;
- иначе true.

### 5.3. Скоринг

`TargetSelectionMath.Score` (`TargetSelectionMath.cs:17-48`):

- `Observed` — +10;
- confidence = `max(LastSeenConfidence, SoundConfidence, SharedConfidence) × 2`;
- Threat 0–1;
- hostile identity/relationship — +0.5;
- `1 / (1 + horizontal distance)`;
- stale-штраф −3 при `LastSeenConfidence ∈ (0, 0.25]`;
- believed position: visual memory → sound → shared (`TargetSelectionMath.cs:110-130`).

`ScoreWithModifiers` (`TargetSelectionMath.cs:54-77`):

- оружие/дистанция — до +0.35 (`TargetSelectionMath.cs:83-108`);
- mission target — +0.6 (`TargetSelector.cs:1427-1436`).

### 5.4. Гистерезис и удержание

`TargetSelectionResultMath.Decide` (`TargetSelectionResult.cs:80-123`):

- нет кандидата и current не eligible → Clear;
- current отсутствует → InitialSelect;
- current не eligible → LostCurrent;
- `bestScore > currentScore + 0.45` → switch;
- иначе Keep/Hysteresis.

`DefaultSwitchThreshold = 0.45` (`TargetSwitchMath.cs:48`).

`TargetPersistenceMath.Apply` (`TargetPersistenceMath.cs:110-154`):

- LoF hold 1.5 c;
- блокировка initial select и higher-score switch во время hold;
- блокировка Clear при LoF-suppressed, пока current known;
- ping-pong window 3 c (`TargetPersistenceMath.cs:15-16`, `60-98`).

### 5.5. Линия огня и retain

- `CheckAndSuppressBlockedTarget` вызывает `LineOfFireQuery.Evaluate`; при блокировке пишет suppression на `m_LineOfFireBlockedRetrySeconds` и снимает AimPoint (`TargetSelector.cs:58-59`, `1139-1183`; prefab — 0.5 c, `Unit.prefab:10602`);
- повторная проверка LoF после истечения suppression (`TargetSelector.cs:1230-1258`);
- retain при reload/malfunction — до `UnitVision.ResolvedMaxRange` (`TargetSelector.cs:1306-1325`, `CombatRetainMath.cs:10-22`);
- `ForcedPriority` — eligibility + LoF без score (`TargetSelector.cs:1393-1425`);
- AimPoint берётся только из Observed `LastObservation.AimPoint` (`TargetSelectionMath.cs:132-141`).

### 5.6. Результат

`m_SelectedTarget`, `m_HasSelectedAimPoint`, `m_SelectedAimPointWorld` (`TargetSelector.cs:721-723`). `SelectedTargetChanged` вызывается только при смене цели (`:762-763`). Snapshot: `:742-760`.

AI `EngageTarget` (max Threat visible) и `TargetSelector.SelectedTarget` могут не совпадать; это фиксируется как `EngageTargetMismatch` (`EngagementDecisionController.cs:304-315`).

---

## 6. Этап 4. AI: контакт → намерение

### 6.1. Кадр восприятия

`AIPerceptionSensor.LateUpdate` (`AIPerceptionSensor.cs:31-45`) каждый кадр вызывает `AIPerceptionFrameBuilder.Build` (`AIPerceptionFrameBuilder.cs:25-123`):

- visual-контакты: `All/Visible/Remembered/Stale/Hostile/Unknown` (`:132-139`);
- звук — `SoundContacts` (`:74-84`);
- доклады — `ReportContacts` (`:86-96`);
- `VisibleNow = Detected + Observed` (`AIPerceptionSemantics.cs:9-14`);
- `Remembered = LastSeenConfidence > 0.25` (`AIPerceptionSemantics.cs:26-29`);
- `Hostile` — по `PerceivedRelationship` (`AIPerceptionSemantics.cs:56-59`).

`AISituationReader.Read` читает готовый кадр; fallback — сборка из registry (`AISituationReader.cs:20-30`). `UnitAIController.RefreshPerception` перечитывает кадр только при dirty-флаге; `ContactsChanged` выставляет `AIDirtyFlag.Perception` (`UnitAIController.cs:1452-1456`, `1620-1646`).

### 6.2. Состояния

Реальные `UnitAIState` (`Assets/_Scripts/Unit/AI/Tactical/UnitAIState.cs:5-13`):

`Idle`, `Defense`, `Attack`, `Search`, `Retreat`, `Flee`.

`Engage` — не состояние, а действие (`UnitAIAction.cs:5-10`). Укрытие — overlay/zone-слой, не состояние. `Suppressed` — диагностический уровень, не состояние.

Обработчики (`UnitAIStateHandlers.cs`):

- `Idle` — пустой;
- `Defense` — пустой, юнит не ходит (`:25-40`);
- `Attack` — идёт к `Destination`, по достижении останавливается (`:42-45`, `113-135`);
- `Search` — идёт к `SearchPosition` (`:47-95`);
- `Retreat` — идёт к точке, по достижении остаётся `Retreat` (`:97-100`);
- `Flee` — идёт к точке, по достижении → `Idle` (`:102-107`).

### 6.3. Действие и CombatIntent

`UnitAIController.ResolveAction` (`UnitAIController.cs:1732-1754`):

- `HasHostileVisible` = есть Hostile + VisibleNow;
- `m_Action = UnitAIActionResolver.Resolve(state, frame)`;
- `Defense`/`Attack` + hostile visible → `Engage`, иначе `Hold`;
- `Idle`/`Search`/`Retreat`/`Flee` → `None` (`UnitAIActionResolver.cs:11-22`);
- `m_EngageTarget` — visible hostile с максимальным Threat (`UnitAIActionResolver.cs:29-52`);
- `CurrentCombatIntent = Engage` только при `m_Action == Engage`, иначе `Hold` (`UnitAIController.cs:149-150`).

`CombatIntent.Hold` — вето: `Fire`/`Aim` G6 превращаются в `Ignore`, `Track` остаётся (`CombatIntentMath.cs:13-21`).

### 6.4. Переходы состояний

Официальная таблица: `UnitAITransitionTable.cs:7-45`. Переход в то же состояние разрешён всегда.

| Из | В | Условие |
|---|---|---|
| `Idle` | `Defense`/`Attack`/`Search`/`Flee` | внешняя команда |
| `Idle` | `Retreat` | только через промежуточный `Defense` (`UnitAIController.cs:2369-2388`) |
| `Defense` | `Attack`/`Retreat`/`Flee`/`Idle` | внешняя команда |
| `Defense` | `Search` | автономно: потеряна видимая цель и есть memory/sound/report, либо команда (`UnitAISearchDecision.cs:33-48`, `UnitAIController.cs:1837-1849`) |
| `Attack` | `Defense`/`Retreat`/`Flee`/`Idle` | внешняя команда |
| `Attack` | `Search` | цель потеряна; visual memory — через 1.5 c, sound/report — сразу (`UnitAISearchDecision.cs:37-44`) |
| `Search` | `Attack`/`Defense`/`Idle` | `Found`/`Expired` либо команда (`UnitAIController.cs:1851-1869`, `2256-2361`) |
| `Search` | `Retreat` | разрешено |
| `Retreat` | `Defense`/`Idle`/`Flee` | только команда; `Attack`/`Search` запрещены |
| `Flee` | `Idle` | только `Idle`, в т.ч. по достижении точки |

Приоритеты команд: `Flee` Emergency, `Retreat` High, `Attack`/`Defense` Mission, `Search` Tactical, `Idle` Routine (`UnitAICommandPriority.cs:92-108`).

Стимулы, которые **не** меняют состояние: `ThreatLevel`, `UseOfForceLevel`, `ImmediateThreat`, ранение, suppression, отсутствие патронов, смерть союзника. `Retreat`/`Flee` не включаются автоматически.

### 6.5. Поиск

`UnitAISearchDecision` (`UnitAISearchDecision.cs`):

- запуск только из `Defense`/`Attack` при отсутствии видимого hostile (`:33-48`);
- `Attack`: visual memory через `AttackLostVisibleDwellSeconds = 1.5 c`, sound/report сразу;
- `Defense`: memory/sound/report сразу;
- источники: visual memory `LastSeenConfidence > 0.25`, combat sound `Gunshot`/`Explosion`, hostile report;
- радиус зоны 15 м, до 6 кандидатов, duplicate radius 1.5 м, horizon 30 c (`UnitAISearchDecision.cs:15-18`, `UnitAISearchPlanner.cs:10-16`, `83-100`);
- завершение: `Found` — снова виден hostile; `Expired` — нет memory/sound/report и нет `ImmediateThreat` (`UnitAISearchDecision.cs:51-65`, `UnitAIController.cs:1864-1869`).

В текущем runtime контроллер не вызывает `TryAdvanceSearchCandidate`; обработчик Search идёт к текущему `SearchPosition` (`UnitAIController.cs:748-768`, `UnitAIStateHandlers.cs:80-93`).

### 6.6. Use of Force

По умолчанию `UseOfForceLevel = SelfDefense` (`UnitAIController.cs:61`).

`UseOfForceEvaluator.Evaluate` (`UseOfForceEvaluator.cs:20-44`):

- `SelfDefense`: Hostile разрешён **только при ImmediateThreat**; Unknown/Neutral запрещены;
- `RestrictedDefense`/`MissionCombat`/`FullEngagement`: только Hostile;
- `NoFriendlyFire`: любой non-Friendly;
- Friendly защищён всегда.

`ImmediateThreat` длится 4 c, ставится на `Gunshot`/`Hit` через `CombatEventHub` (`ImmediateThreatSource.cs:15`, `ImmediateThreatCombatEventBridge.cs:16-25`, `CombatEventHub.cs:20-26`). Он также ставит `EmergencyQueued`, включает emergency cover/under-fire overlay, readiness activity и `UnitPerformanceLOD` Critical (`UnitPerformanceLOD.cs:90-99`).

При отказе RoE `Fire`/`Aim` G6 превращаются в `Ignore` (`EngagementDecisionController.cs:231-257`).

### 6.7. Readiness и усталость

`ReadinessController` ведёт `NotReady → Patrol → LowReady → HighReady → PreAim → Aim`:

- Hostile visible → `Aim`;
- Gunshot → `HeardThreatState`;
- Combat activity удерживает decay (`ReadinessController.cs:160-214`, `261-348`, `391-416`).

Readiness не стреляет (`RequestsFire => false`, `ReadinessController.cs:52`) и не пишет G6. Она управляет позой (`ReadinessPoseMath.cs:8-27`, `CombatReadinessController.cs:112-142`), а FireController требует допустимую позу и AimProgress (`UnitWeaponFireController.cs:366-401`, `1159-1170`).

Arm fatigue не меняет ReadinessState, но меняет физику: на 100% AimTime ×1.55, RecoilControl ×0.55, TurnTime ×1.5 (`ArmFatigueProfile.cs:29-48`, `ArmFatigueMath.cs:28-58`, `86-104`).

### 6.8. Укрытия, позиции, маршруты

Приоритет цели движения в `ResolveCoverAwareGoal` (`UnitAIController.cs:1002-1035`):

1. ready zone destination;
2. emergency cover — только при ImmediateThreat;
3. reserved cover candidate;
4. current tactical position;
5. tactical reposition request;
6. mission `Destination`.

`CoverSituation` (`UnitAIController.cs:2124-2171`): цель — `ImmediateThreatSource.LastAttacker` либо `EngageTarget`; mission = Attack/Defense/Hold; threat direction привязывается, если известен.

Legacy cover (`TacticalCoverSolver.cs:107-114`, `171-282`, `388-430`):

- запрещён при ImmediateThreat/Search/Retreat/Flee;
- скоринг: Protection (head 0.25, torso 0.4, pelvis 0.2, legs 0.15, ×3, stance fit +0.2, cap 3.2) + Visibility (база 2, +0.4 за facing; 0.4 без цели; 0.2 при закрытом LOS) − Travel `min(3, m/5)` − Danger;
- switching cost 0.45 (`CoverSwitchMath.cs:10-31`);
- threat-direction overlay: «щитящие» слоты `ShieldAlignment ≥ 0.5`, бонус +0.85 / штраф −0.75, масштабируется confidence; reposition gate 80° и confidence 0.75 (`ThreatDirectionCoverMath.cs:14-20`, `70-109`, `ThreatDirectionRepositionMath.cs:20-50`).

Emergency cover (`EmergencyCoverSolver.cs:91-263`, `CoverEmergencyScoreMath.cs:10-16`):

- только при ImmediateThreat, кроме Retreat/Flee;
- acceptable: Protection ≥1.45 и score ≥2;
- score = `1.0×Protection − 0.45×Travel − 1.15×Danger + 0.15×Visibility`.

Peek (`CoverPeekSolver.cs:46-205`, `CoverPeekSettings.cs:9-18`):

- только при поддержке cover type, наличии цели и боковой возможности;
- если цель видна без наклона — не выглядывать;
- small → medium → deep, минимальная глубина с LOS;
- exposure 0.20/0.35/0.50, commit 0.4 c;
- управляет spine lean, не движением и не стрельбой.

Occupancy (`CoverOccupancyBoard.cs:51-130`, `229-315`, `442-457`):

- один occupant на `(region, CandidateId)`;
- reservation TTL 8 c;
- geometry change освобождает слоты;
- release при command change/death/unconscious.

Zone position (опционально):

- только Attack/Defense (`ZoneTacticalIntegration.cs:17-25`);
- ближайшая wall-зона в радиусе 48 м, до 8 кандидатов;
- до 4 валидных вариантов передаются в weapon preference ranking;
- веса: distance 0.30, sector 0.15, LOS 0.20, CQB 0.20, stability 0.15; neutral 0.5 (`WeaponPositionPreference.cs:103-137`);
- профили: GenericRifle Mid 0.35, LmgSupport Far 0.7, SniperDmr Far 0.9, ShotgunCqb Near 0.75 (`WeaponTacticalProfile.cs:129-239`);
- по умолчанию интеграция выключена (`TacticalWorld.cs:28`).

Маршрутный overlay (`TacticalMovementOverlay.cs`, `TacticalRouteGenerator.cs`, `TacticalCoverToCoverPlanner.cs`, `TacticalUnderFireMath.cs`, `TacticalReplanMath.cs`) генерирует маршруты, cover-to-cover, under-fire `Hold/Continue/Replan/EmergencyCover` и replan. В текущем runtime единственный вход — `UnitAIController.ResolvePointMovementHop` (`UnitAIController.cs:623-642`), вызовов которого нет. Обработчики состояний ходят напрямую в `UnitAIStateContext.Destination` через `TacticalNavigationExecutor` (`UnitAIStateHandlers.cs:143-160`, `TacticalNavigationExecutor.cs:59-108`).

### 6.9. Тик AI

`AISchedulerRunner.Update` вызывает `AIScheduler.TickSliced(dt, 16)` (`AISchedulerRunner.cs:21-36`):

- не более 16 AI за кадр, round-robin;
- перед бюджетным проходом тикаются `EmergencyQueued`/ImmediateThreat-dirty;
- High 0.1 c для Attack/Defense/Search/Retreat/Flee; Low 0.5 c для Idle (`AISchedulerPolicy.cs:9-12`);
- handler work: Search 0.25 c, остальные боевые 0.20 c (`AISchedulerHandlerPolicy.cs:13-14`);
- stagger 5 слотов (`AISchedulerPolicy.cs:12`, `48-54`).

Фазы тика (`UnitAIController.cs:1664-1694`):

1. `RunScheduledDecisionEvaluation`: ImmediateThreat priority, `RefreshPerception`, `ResolveAction`, `TryAutonomousTransitions`;
2. `RunScheduledHandlerWork`: навигационные обработчики.

AI LOD: откладывание только для `Importance <= Low` без dirty и emergency; множители Low ×1.75, Far ×2.5; ImmediateThreat всегда Critical (`PerformanceLodAiAdapter.cs:4-14`, `PerformanceLodDomainMapping.cs:39-52`).

---

## 7. Этап 5. Решение G6: Track / Aim / Fire

`EngagementDecisionController`:

- событийный refresh: `SelectedTargetChanged`, `ContactsChanged`, `ShotFired` (`:147-163`);
- rate gate 0.1 c (`:46-48`, `:116-126`);
- safety refresh 4 Гц через `UnitCombatLifecycleScheduler` (`UnitCombatLifecycleScheduler.cs:12`, `64-99`);
- грязный флаг `UnitRuntimeDirtyFlags.CombatDecision` (`:128-131`).

`RefreshDecisionUnguarded` (`:222-265`):

1. life gate `UnitLifeStateMath.AllowsCombatDecision`;
2. `DefaultCombatEngagementPolicy.Evaluate(BuildContext())`;
3. `EngagementDecisionMath.Evaluate`;
4. AI force gate `EvaluateForce`;
5. `ApplyCombatIntentGate`;
6. публикация `m_CurrentDecision`, `DecisionChanged` только при изменении.

Порядок `EngagementDecisionMath.Evaluate` (`EngagementDecisionMath.cs:8-37`):

1. нет selected target → `None`;
2. нет contact → `Ignore`;
3. нет knowledge → `Ignore`;
4. Friendly identity/relationship → `Ignore`;
5. Neutral identity → `Ignore`;
6. цель не world-engageable → `Ignore`;
7. нет LOS-confirmed aim → `Track`;
8. прицел/оружие не готовы → `Aim`;
9. иначе → `Fire`.

`BuildContext` (`EngagementDecisionController.cs:317-346`) берёт selected target, contact, identity/relationship/threat/observation state/last seen, `HasKnowledge`, `IsWorldEngageable`, `HasLosConfirmedAim`, `WeaponCanFireEventually`, `AimReadyToFire`.

Публикуется `EngagementDecision` (G6), а не CombatIntent. CombatIntent — вход от AI (`ICombatIntentSource.CurrentCombatIntent`, реализация в `UnitAIController.cs:149-150`). Потребители G6: `UnitWeaponFireController`, `UnitWeaponAimProgressController`, `UnitWeaponFireDisciplineController`, `UnitLifeGate`.

---

## 8. Этап 6. Огонь

### 8.1. Тик боевых процессоров

`UnitWeaponCombatTickScheduler` (`UnitWeaponCombatTickScheduler.cs`):

- LateUpdate, `RunTieredSweepNow` (`:84-89`);
- максимум 32 клиента за проход (`:18`, `:107-143`), round-robin;
- интервал по `UnitPerformanceLOD.Importance`: Critical/High 0.05 c, Normal 0.083 c, остальные 0.125 c (`PerformanceLodCombatAdapter.cs:8-19`);
- dt клиента не больше 0.25 c (`UnitWeaponCombatTickScheduler.cs:17`).

`IUnitWeaponCombatTick` реализуют: `UnitWeaponAimProgressController`, `UnitWeaponRecoilController`, `UnitWeaponFireDisciplineController`, `UnitWeaponReloadController`. `UnitWeaponFireController` работает в `Update` (`UnitWeaponFireController.cs:256-301`); `UnitWeaponHitscanShooting` вызывается из `TryFireSingleShot` после успешного расхода патрона (`:494-500`).

### 8.2. Огневая дисциплина

`UnitWeaponFireDisciplineController` — автоматический драйвер серий (`:3-10`):

- `CanEngage = FireController.ShouldHoldVirtualTriggerIgnoringAim()` (`:228-231`);
- фазы `Idle → Aiming → Firing → Pause → Idle` (`:172-186`);
- в `Idle` создаётся план `WeaponFireDisciplinePlanner.CreatePlan` (`:233-291`): класс оружия, дисциплина, режим огня, дистанция, `UnitCombatStats`, `UnitIndividualTraits`, distance band, модули;
- длина серии ограничена патронами (`:253-269`);
- в `Aiming` ждёт `AimProgress >= RequiredAimProgress01`, затем `StartFiring` (`:293-319`);
- semi — выстрел и повтор после нового набора прицела; automatic — удержание команды (`:321-350`);
- после серии — `StopFiring`, пауза 0.85–1.2 (`:367-384`);
- серия прерывается при смене оружия/позы/band/цели (`:450-504`).

Планировщик (`WeaponFireDisciplinePlanner.cs`):

- классы `Cqb/Shotgun/Assault/Lmg/Marksman/Sniper/Heavy/Grenade` (`:43-44`, `WeaponFireDisciplineProfile.cs:53-85`);
- рабочие диапазоны 50–300 м (`WeaponFireDisciplineProfile.cs:36-43`);
- band `Close/Near/Mid/Far/VeryFar` с порогами 0.20/0.45/0.70/0.90 и гистерезисом 0.08 (`:45-49`, `113-162`);
- band-таблицы задают min/max выстрелов, паузы, требуемый прицел, режим огня (`:250-381`);
- вариация от агрессии, темпа, меткости, контроля отдачи (`:383-430`);
- ограничение длины серии по смещению отдачи: не больше `0.85 × 0.60 м` (ширина человеческой цели) (`:127-173`, `WeaponAutoModeSelectionUtility.cs:9`).

### 8.3. AimProgress

`UnitWeaponAimProgressController`:

- накопление разрешено при готовой позе (`Aiming/HipFire`) или `IsWeaponEquippedAndReady`, наличии engageable-цели, отсутствии stance transition/reload/bolt/loading (`:218-255`);
- `next = MoveTowards(current, 1, dt / aimTimeSeconds)`; потеря в 1.65× быстрее (`:194-201`, `:44`);
- `aimTimeSeconds` = база оружия × дистанционные кривые оружия/модулей × поза × стойка × навык × черты × состояние × усталость (`:257-346`, `WeaponDistanceAimEvaluator.cs:39-50`);
- после semi-выстрела — сброс в 0; после burst — FireController ставит 0 (`:395-412`, `UnitWeaponFireController.cs:1249-1252`);
- при смене цели: full auto — сброс, остальные — перенос до 0.8 при 0° и до 0 при 25° (`:50-54`, `444-514`).

Пороги: HipFire **0.35**, Aiming **1.0** (`Assets/_Scripts/Inventory/WeaponPose/WeaponPoseFireThresholds.cs:4-17`). Aim-mode: SnapShot 0.35, QuickAim 0.68, FullAim 1.0 (`ShootingDataTypes.cs:279-309`). Дисциплина может повысить порог через `TryGetAimGateOverride` (`UnitWeaponFireController.cs:1159-1170`).

### 8.4. Режим и темп

- `ResolveEffectiveFireMode`: override дисциплины → auto-выбор → `WeaponRuntimeState.SelectedFireMode` (`UnitWeaponFireController.cs:417-444`);
- Semi: `StartFiring` делает один выстрел, повтор — только после нового набора (`:305-333`, `466-481`);
- FullAuto: `Update` каждый кадр, темп ограничен `NextAllowedShotTime` (`:292-296`, `UnitWeaponRuntime.cs:315-316`);
- Burst: волны по `WeaponDefinition.BurstRounds/BurstPauseSeconds` или override (`UnitWeaponFireController.cs:1217-1286`, `WeaponDefinition.cs:92-95`);
- `secondsPerShot = 60 / RPM`; для semi может использоваться `SemiAutoFireRateRpm` (`UnitWeaponRuntime.cs:345-362`).

### 8.5. Гейты одного выстрела

`TryFireSingleShotInternal` (`UnitWeaponFireController.cs:826-877`):

1. есть runtime оружия;
2. юнит в сознании;
3. поза разрешает огонь: только `Aiming`, `HipFire`, `PointAim`/турель (`:919-925`, `UnitWeaponReadyHandsLayer.cs:177-204`, `WeaponPoseState.cs:50-58`);
4. `RequireReady` и `IsWeaponReadyToFire`;
5. нет `UnitBusyState`: stance transition, reload, throw, rocket launcher, self-stabilization, stabilize other, proximity relax (`:931-943`);
6. нет reload/bolt/ленты (`:1312-1318`, `UnitWeaponReloadController.cs:138-142`);
7. есть видимая engageable-цель: `BuildFireDecisionContext` + `FireContactConsistencyMath.ClassifyPresence` (`:1360-1422`, `FireContext.cs:95-104`);
8. `AimProgress` не ниже порога;
9. ствол выровнен по цели с учётом отдачи (`:963-996`);
10. линия огня не заблокирована союзником/нейтралом (`:998-1087`);
11. `UnitWeaponRuntime.TryConsumeShot` (`:876`).

Выравнивание ствола: Aiming стоя 3°, присед/лёжа 9°, crouch moving 9°, walking 8°; HipFire стоя 12°, moving 16°, crouch 14°, crouch moving 18° (`UnitWeaponFireController.cs:73-86`, `1089-1107`).

Линия огня: SphereCast 0.35 м из `FireOriginTransform`, только коллайдеры с `UnitBodyHitZone` и `UnitVision`, кеш 0.15 c (`UnitWeaponFireController.cs:61-66`, `1038-1086`). При блокировке цель временно подавляется и запрашивается внеочередной скан (`:865-873`).

`TryConsumeShot` (`UnitWeaponRuntime.cs:308-343`):

- проверка `NextAllowedShotTime`;
- нет патронника → досыл при shell-by-shell, иначе `NeedsBoltCycle`;
- нет магазина → `NoMagazine`; пустой → `EmptyMagazine`;
- списание патрона, износ/загрязнение (`WeaponRuntimeState.cs:254-270`);
- `NextAllowedShotTime = now + 60/RPM`.

Автоперезарядка при пустом магазине/патроннике — не чаще 0.35 c (`UnitWeaponFireController.cs:58`, `501-513`, `1291-1329`).

`ProjectileLaunchPermit` для ракет/гранат (`ProjectileLaunchPermit.cs:19-69`): нужен engageable aim point, G6 = `Fire`, дистанция ≤ `ResolvedMaxRange`, свободная линия огня. Причины отказа: `NoAimPoint`, `NotG6Fire`, `OutsideVision`, `NoLOS`.

### 8.6. Точность

`WeaponShotAccuracyEvaluator.Evaluate` (`WeaponShotAccuracyEvaluator.cs:9-80`):

```
разброс = BaseShotDispersion
        × Ammo.SpreadModifier
        × WeaponDistanceDispersion(distance)
        × AttachmentDistanceDispersion(distance)
        × stanceFactor
        × movementFactor
        × skillFactor
        × individualFactor
        × conditionFactor
        × aimCompletionFactor
        × poseFactor
        × BaseSpreadToDegrees
```

Half-angle клампится в `[MinHalfAngleDegrees, MaxHalfAngleDegrees]`; радиус = `distance × tan(halfAngle)` (`:53-55`, `84-89`).

Детали:

- дистанция входит через кривую оружия и произведение множителей модулей (`:18-23`, `WeaponDistanceAimEvaluator.cs:10-21`); берётся дистанция до aim point, не до фактического попадания;
- стойка/движение: при `PostureSpreadMultiplier > 0` — он, иначе standing 1.0, crouch 0.9, prone 0.75, moving 1.35, sprint 2.0 (`WeaponShotAccuracyEvaluator.cs:100-126`, `UnitWeaponHitscanShooting.cs:54-62`, `907-915`);
- поза: `PoseSpreadMultiplier`; для HipFire дополнительно лазерные модули; оптика исключается из дистанционного разброса (`UnitWeaponHitscanShooting.cs:471-490`);
- навык/черты/состояние: `UnitCombatStats`, `UnitIndividualTraits`, `UnitCombatCondition` (`WeaponShotAccuracyEvaluator.cs:28-30`);
- неполный прицел: штраф до 3.0 при 0 прогрессе (`ShootingDataTypes.cs:381-394`); для burst/auto после первого выстрела прицел считается полным (`WeaponShotAccuracyEvaluator.cs:91-98`);
- отдача не входит в конус, а сдвигает `RecoilOffset` до конуса (`UnitWeaponHitscanShooting.cs:300-303`, `WeaponRecoilMath.cs:203-214`);
- auto-burst curve объявлена, но в конус не входит (`WeaponDefinition.cs:72-73`); штраф автоогня идёт через накопление отдачи;
- дробовик: паттерн центр + кольца, лимит дробин в одну цель 6 (7 с головой) (`UnitWeaponHitscanShooting.cs:966-1081`, `AmmoDefinition.cs:78-102`).

### 8.7. Hitscan

`UnitWeaponHitscanShooting.HandleShotFired` (`UnitWeaponHitscanShooting.cs:283-347`):

- старт луча: `FireOriginTransform.position + forward × 0.08` (`:296-298`);
- max distance = `min(500, UnitVision.ResolvedMaxRange)` (`:152-160`);
- projectileCount из патрона; дробовик — паттерн, иначе случайный конус (`:309-337`);
- `CombatEvent.Gunshot` — один раз за выстрел (`:185-201`, `340-346`).

`TryHitUnguarded` (`:548-619`):

- `Physics.RaycastNonAlloc`, сортировка по дистанции;
- свои коллайдеры пропускаются; если кроме своих ничего нет — `BlockedBySelf`;
- дубликаты одной зоны тела пропускаются (`:796-833`);
- попадание в конечность не останавливает снаряд: обрабатывается, цикл продолжается, возврат на первом не-limb попадании (`:592-599`).

`ProcessRaycastHit` (`:640-758`):

- базовый урон = `Ammo.BaseDamage`;
- falloff: pellet-кривая для дробинки, общая для остальных (`:648-652`);
- `target.ApplyDamage(...)` → `InjuryUiEntry`, `armorFullyBlocked`;
- один `CombatEvent.Hit` на выстрел (не на дробину) (`:689-695`);
- один `CombatEvent.Impact` на выстрел по миру (`:699-705`);
- VFX: `ArmorDeflect`, `Flesh`, `Environment` (`:760-771`);
- результат `WeaponShotOutcome` (`:743-757`).

Falloff (`:835-853`, `WeaponDamageRangeMath.cs:17-45`):

- effective range = `Weapon.EffectiveRangeMeters × attachment product`, но не больше `Ammo.EffectiveRangeMeters` (если >0.1);
- до effective range — 1.0;
- дальше линейно до 0 на `effective × m_FalloffZeroRangeMultiplier` (по умолчанию 2.0);
- за нулём урон 0.

---

## 9. Этап 7. Урон, броня, травмы

### 9.1. Шлем

`DamageableTarget.ApplyDamage` (`DamageableTarget.cs:93-120`):

- при `BodyPartType.Head` вызывается `UnitHeadEquipment.TryMitigateHeadBullet(ammo)`;
- один случайный бросок, без прочности/HP;
- `FullyBlocked` отменяет урон и травму;
- шансы: crew 18%, kevlar_1 50%, kevlar_2 55%, tactical 45%, default 25% (`HelmetCombatDesign.cs:9-34`);
- при `Ammo.Penetration >= 24` шанс ×0.30.

### 9.2. Броня тела

`UnitArmor.TryMitigateBullet` (`UnitArmor.cs:97-151`):

- нет брони/разрушена/нет патрона → `NotProtected`;
- Light: только грудь 55%; Heavy: грудь 70%, живот 60%; конечности и голова телом не защищаются (`UnitArmor.cs:190-213`);
- один бросок `Random.value < blockChance`;
- урон плите: `max(1, Ammo.ArmorDamage)`, при `Penetration >= 24` ×2.5 (`:215-222`, `UnitArmorCombatDesign.cs:13-24`);
- при блоке урон плите полный, при пробитии ×0.5;
- блок полностью отменяет урон телу; пробитие пропускает полный урон;
- прочность: максимум 36, `Damaged` при ≤50%, `Destroyed` при 0 (`UnitArmorCombatDesign.cs:13-17`, `UnitArmor.cs:177-188`).

`Ammo.Penetration` не вычитается из брони и не даёт детерминированного пробития; используется как порог «снайперского» тира для урона броне и снижения шанса шлема.

### 9.3. Множитель зоны и injury-only здоровье

- `finalDamage = damage × hitZone.DamageMultiplier` (`DamageableTarget.cs:122-123`, `UnitBodyHitZone.cs:103-123`);
- при наличии `UnitHealth` включается injury-only режим: `applied = finalDamage`, legacy HP не уменьшается (`DamageableTarget.cs:127-138`);
- без `UnitHealth` — legacy HP: при ≤0 публикуется `CombatEvent.Death`, вызывается `Died`, опционально уничтожается root (`:127-138`, `161-169`);
- `UnitBodyHitZone.ApplyConditionEffects` выставляет `ArmsWounded`, `LegsWounded`, `HeavyPain` (`UnitBodyHitZone.cs:141-152`, `UnitCombatCondition.cs:53-71`), что влияет на разброс, время прицеливания и отдачу (`UnitCombatCondition.cs:73-121`).

### 9.4. Травмы

`InjuryResolver.TryApplyInjury` (`InjuryResolver.cs:29-66`):

- находит hit zone по коллайдеру;
- источник — `Ammo.DamageSource`, по умолчанию `Bullet` (`:151-154`, `DamageSourceType.cs:4-10`);
- `InjuryRollTable.ResolveFromHitZone` — взвешенный выбор (`InjuryRollTable.cs:21-65`);
- `TacticalWoundContract.NoteIncomingHit`;
- `UnitHealth.AddInjury`;
- `UnitConsciousnessRules.EvaluateAfterInjury`.

Таблица пулевых травм (`InjuryRollTable.cs:149-220`):

| Зона | Травма | Priority | Вес |
|---|---|---:|---:|
| Head | head wound / concussion | 15 / 20 | 55 / 45 |
| Neck | neck bleeding | 10 | 100 |
| Chest | lung damage / chest bleeding | 20 / 30 | 60 / 40 |
| Abdomen | internal bleeding | 15 | 100 |
| Arm | arm bleeding | 40 | 100 |
| Leg | fracture / leg bleeding | 30 / 35 | 55 / 45 |
| Unknown | generic wound | 50 | fallback |

`UnitHealth`:

- `AddInjury` добавляет запись, пересчитывает статус, вызывает `Changed` (`UnitHealth.cs:255-260`, `376-418`);
- статус: `critical` при min priority ≤10, `seriously_wounded` при ≤25, иначе `wounded`; без травм — `ok` (`:392-411`);
- `IsCriticallyWounded` — min priority ≤10 (`:120`);
- `IsDead` — отдельный флаг; `EnterDead` ставит флаг, пишет лог, публикует `CombatEvent.Death` (`:211-228`);
- `Changed` и `VitalsChanged` — разные события (`:79-83`).

---

## 10. Этап 8. Нокаут и смерть

### 10.1. Сознание

`UnitConsciousnessRules.EvaluateAfterInjury` (`UnitConsciousnessRules.cs:65-135`):

- мгновенный нокаут при травмах `neck_bleeding`, `lung_damage`, `internal_bleeding`, `head_wound`, `concussion`, vehicle impact/crush/polytrauma, либо `MinInjurySortPriority <= 15` (`:13-31`, `120-126`);
- отложенный нокаут при 3+ травмах или 2+ серьёзных (priority ≤25), через 8–20 c (`:33-38`, `102-107`, `128-135`);
- профиль падения: ноги — `LegBuckle`; голова/шея — `BackwardKnockback`/`ForwardCollapse`/`SideSpin`; торс — `SideSpin`/`BackwardKnockback`/`ForwardCollapse` (`:198-234`).

`UnitConsciousness`:

- `IsConscious`, `IsTargetable` (`UnitConsciousness.cs:19-27`);
- `EnterUnconscious` включает ragdoll, вызывает `ConsciousnessChanged` (`:40-53`, `76-102`);
- `WakeUp` не работает при `IsDead` (`:55-61`).

`UnitLifeStateMath` сводит здоровье/сознание в `Alive/Unconscious/Dead` (`UnitLifeStateMath.cs:19-51`).

### 10.2. Ragdoll и оружие

`UnitRagdollController.SetRagdollActive` (`UnitRagdollController.cs:255-390`):

- отключает Animator и NavMeshAgent;
- делает rigidbody динамическими, применяет импульс;
- вызывает `FreezeWeaponControl`;
- `FreezeWeaponControl` отключает `UnitWeaponAiming`, `UnitWeaponRecoil`, hand IK и бросает оружие (`:1175-1197`);
- `DropWeaponOnKnockout` отцепляет main weapon в мир (`:1199-1227`);
- `RestoreWeaponToHand` уничтожает брошенный визуал и создаёт новый из prefab (`:1229-1237`).

`UnitEquipment.TryDetachMainWeaponToWorld` не меняет слот инвентаря и `EquippedDefinition` (`UnitEquipment.cs:439-462`, `557-585`).

### 10.3. Смерть от ухудшения

`UnitHealthDeteriorationController` (`UnitHealthDeteriorationController.cs`):

- тик 1 c (`:17`, `33-51`);
- каждая травма добавляет `PressurePerSecond × tick`; в бессознании ×1.35 (`:69-89`);
- порог смерти **100** (`InjuryDeteriorationTable.cs:21`; `UnitHealthDeteriorationController.cs:18`, `92-99`);
- при достижении: stop self-stabilization, `HardStop` движения, `UnitHealth.EnterDead`, затем `EnterUnconscious` (`:101-109`).

Базовые скорости (`InjuryDeteriorationTable.cs:32-47`):

| Травма | Давление/с | Стабилизированная |
|---|---:|---:|
| neck bleeding | 0.75 | 0.145 |
| lung damage | 0.55 | 0.073 |
| internal bleeding | 0.40 | 0.054 |
| chest bleeding | 0.30 | 0.047 |
| head wound | 0.22 | 0.042 |
| leg bleeding | 0.14 | 0.038 |
| arm bleeding | 0.12 | 0.037 |
| generic wound | 0.10 | 0.037 |
| fracture / concussion | 0 | 0 |

Пулевое попадание само по себе не убивает (кроме legacy-цели без `UnitHealth`). Смерть наступает позже от летального давления: тяжёлое ранение — примерно 2–3 минуты, лёгкое — дольше.

### 10.4. Реакции на смерть

`UnitHealth.EnterDead` вызывает `Changed` и публикует `CombatEvent.Death` с инстигатором `null` (`UnitHealth.cs:211-228`).

`CombatEventHub.Publish` жёстко передаёт событие двум обработчикам (`CombatEventHub.cs:20-26`):

- `ImmediateThreatCombatEventBridge` обрабатывает только `Gunshot`/`Hit`; `Death` игнорируется (`ImmediateThreatCombatEventBridge.cs:16-25`);
- `TacticalUnderFireContract` принимает только `Gunshot` (`TacticalUnderFireContract.cs:117-120`).

Реакции идут через `Changed`:

| Система | Что делает |
|---|---|
| `UnitLifeGate` | `NotifyLifeState`, снятие укрытия/зоны, отключение AI, Detection, TargetSelector, Engagement, FireDiscipline, Fire, Readiness, остановка навигации; объект не уничтожается (`UnitLifeGate.cs:5-7`, `100-200`) |
| `UnitAIController` | освобождает cover/zone/movement (`:571-594`, `2097-2104`) |
| `RtsUnitMember` | очищает waypoints, снимает выделение (`RtsUnitMember.cs:830-868`) |
| `SquadAvailabilityWatcher` | ставит в очередь потерь, `available = false` (`SquadAvailabilityWatcher.cs:196-213`) |
| `UnitStabilizedUnconsciousPoseController` | переводит позу в мёртвую (`:167-194`, `292-309`) |
| `UnitSelfStabilizationController` | прекращает самостабилизацию (`:397-409`) |
| `UnitStabilizeOtherController` | прекращает лечение (`:1620-1660`) |
| `UnitFiremanCarryController` | бросает переносимого (`:974-986`) |
| `UnitFallenDragController` | прекращает тащить тело (`:241-245`) |
| `InventoryScreenBindings` | обновляет UI здоровья (`:542-575`) |

Труп — тот же GameObject в ragdoll; отдельного спавна трупа нет. `UnitPerformanceLOD` считает мёртвого дальним/невидимым (`UnitPerformanceLOD.cs:179-186`). При открытии/закрытии Mission Prep мёртвые юниты деактивируются (`SquadSystem.cs:101-105`).

---

## 11. Этап 9. Завершение боя и «поражение стороны»

### 11.1. Формальной системы нет

В `Assets/_Scripts` отсутствуют `Victory`, `Defeat`, `GameOver`, `BattleEnd`, `EndBattle`, `MissionComplete`, `MissionFailed`, `WinCondition`, `LoseCondition`. Нет mission state machine и экрана результата.

Есть только:

- `SquadEditingContext { Editor, Battle }` — контекст редактирования (`SquadOperationTypes.cs:4-8`);
- `MissionRosterState` — состав на задание (`MissionRosterState.cs:3-23`);
- `TacticalGroupObjective { None, Hold, Advance }` — микро-цель группы (`TacticalGroupContract.cs:36-42`);
- `SquadLifecycleState { Draft, Active, Wiped, Disbanded }` — жизненный цикл отряда (`SquadDefinition.cs:12-18`).

### 11.2. Фактическое прекращение огня

Целью считается только живой и в сознании юнит (`UnitConsciousness.IsTargetable`, `TargetEngageability.cs:9-24`). `UnitVision` отбрасывает мёртвых и без сознания (`UnitVision.cs:376-381`). `TargetSelector` и `UnitWeaponFireController` используют `TargetEngageability` (`TargetSelector.cs:199`, `262`, `UnitWeaponFireController.cs:1417`).

Когда все противники мертвы или без сознания, TargetSelector не находит целей, G6 уходит в `None/Track`, огонь прекращается. Проверки «все враги мертвы» и объявления результата нет.

### 11.3. Отряды

`SquadAvailabilityWatcher`:

- подписан на `UnitHealth.Changed`, `ConsciousnessChanged`, `MountStateChanged` (`SquadAvailabilityWatcher.cs:116-145`);
- casualty — только при `IsDead` (`:196-213`); бессознательный юнит становится `available = false`, но остаётся в отряде.

`SquadCommandService.ApplyCasualties` (`SquadCommandService.cs:230-293`):

1. удаляет юнита из `SquadRepository`;
2. удаляет из `MissionRosterState`;
3. пишет в `SquadRuntimeState.Casualties`;
4. удаляет пустые подгруппы;
5. при нуле юнитов ставит `Wiped` отряду и runtime-состоянию;
6. очищает undo/redo;
7. публикует `SquadChangeKind.Casualties`.

`SquadRuntimeStateRepository` — in-memory, без сохранения на диск (`SquadRuntimeStateRepository.cs:3-56`). `SquadPersistenceService` сохраняет отряды, состав и `lifecycle`, но не `Casualties` и не здоровье `UnitHealth` (`SquadPersistenceService.cs:150-203`, `431-438`). `LoadMission` очищает runtime-состояния (`SquadSystem.cs:292-314`).

UI: `SquadCombatOverlayController` обновляет карточки по событиям, скрывает `Wiped` при фильтре «Живые»; отдельного списка погибших нет (`SquadCombatOverlayController.cs:1742-1795`, `665-680`, `1431-1435`). В Mission Prep мёртвые скрываются из резерва (`MissionPrepSquadBoardController.cs:3051-3144`).

### 11.4. Тактическая группа и смерть союзника

`CombatEvent.Death` не доходит до AI. Союзный AI не получает сигнала о смерти соседа. `WorldAllyReportHub` лишь не доставляет доклады мёртвым слушателям (`WorldAllyReportHub.cs:145-146`). `TacticalGroupCohesion` считает участника доступным по наличию `Transform`, а не по здоровью (`TacticalGroupCohesion.cs:261-287`); снятие — только в `OnDestroy` (`UnitTacticalGroupMember.cs:58-61`), а юнит при смерти не уничтожается. Мёртвый боец может продолжать числиться в группе.

### 11.5. Техника и экипаж

У техники нет здоровья и уничтожения:

- `VehicleController` не содержит `UnitHealth`, `DamageableTarget`, HP, брони или флага уничтожения (`VehicleController.cs:25-69`);
- в `Vehicle/` нет `VehicleHealth`, `VehicleDamage`, `VehicleArmor`, `VehicleDestroyed`;
- `VehicleBrain`, `WeaponMount`, `ShellProjectile` отвечают за управление, боеприпасы и снаряды, не за живучесть (`VehicleBrain.cs:9-55`, `WeaponMount.cs:113-140`, `ShellProjectile.cs:17-29`);
- префаб `Light_Armored_Car.prefab` не содержит `UnitHealth`/`DamageableTarget`.

Техника может калечить пехоту: `VehicleUnitBlocker` создаёт `VehicleUnitHitEvent` при контакте/на скорости (`VehicleUnitBlocker.cs:556-615`), `UnitVehicleImpactReceiver` наносит blunt-травмы, при ≥3.3 м/с — нокдаун/ragdoll (`UnitVehicleImpactReceiver.cs:12-20`, `71-119`, `201-250`).

Экипаж:

- при посадке отключаются `RtsUnitMember`, `UnitClickToMove`, `NavMeshAgent`, selection- и solid-коллайдеры (`UnitVehicleMountState.cs:38-86`, `180-202`);
- внутри машины экипаж не является нормальной целью;
- смерть экипажа не обрабатывается: нет подписки на `UnitHealth`/`IsDead` в `VehicleBoardController`, `VehicleSeatLayout`, `UnitVehicleMountState`;
- место умершего не освобождается и не высаживается автоматически;
- `VehicleSeatLayout` проверяет только сознание (`VehicleSeatLayout.cs:563-569`);
- `HasDriver` — занятость сиденья без проверки здоровья (`VehicleSeatLayout.cs:87`, `VehicleController.cs:1873-1896`), мёртвый водитель может числиться за рулём.

### 11.6. Мораль, бегство, сдача

Морали, паники, шока от потерь, бегства по морали и сдачи в плен нет. `Retreat`/`Flee` выставляются только командами:

- `TacticalSideCommands.Retreat/Flee` (`TacticalSideCommands.cs:73-81`);
- `TacticalCommand.Retreat/Flee` (`TacticalCommand.cs:49-54`);
- ручные кнопки в `GameCommandInput` (`GameCommandInput.cs:146-160`, `390-397`).

Ранение, suppression, потеря союзников не переводят в `Retreat`/`Flee`.

---

## 12. Сквозной таймлайн

| Время | Событие |
|---|---|
| 0.00 c | противник вошёл в зону обзора |
| 0.25–0.45 c | очередной плановый скан, грубая FOV/range |
| +0.35 c | Detail поставлен в очередь |
| 0–0.5 c | LOS-лестница, observation |
| ~0.35 c при Q=1 | progress = 1.0, Detected |
| ~2 c при Q=1 | identity commit 0.5 → Relationship Hostile |
| ≤0.1 c | AI видит VisibleNow + Hostile → Engage |
| ≤0.1 c | TargetSelector выбирает цель |
| ≤0.1 c | G6: Track/Aim/Fire после гейтов RoE/CombatIntent |
| 0.1–1.0 c | набор AimProgress до порога |
| далее | серия, попадания, травмы |
| 0–20 c | возможен нокаут |
| 2–3 мин | смерть от кровопотери (тяжёлая травма) |

---

## 13. Сводка ключевых констант

### 13.1. Восприятие

| Параметр | Значение | Источник |
|---|---:|---|
| Базовый интервал скана | 0.25–0.45 c | `UnitVision.cs:60-61` |
| Множители tier | Idle 3 / Cheap 1.75 / RangeFov 1 / Detail 0.75 | `VisionLodMath.cs:19-22` |
| Discover / membership | 0.5 c / 1.5 c | `VisionLodMath.cs:24-25` |
| Задержка Detail-очереди | 0.35 c | `VisionLodMath.cs:25` |
| Detail-слотов на кадр | 8 (Combat 6 / Normal 2 / Far 0) | `VisionScanScheduler.cs:22-33` |
| Лучей на кадр | 160 | `VisionRayBudget.cs:16` |
| LOS-кэш | 0.3 c / 0.35 м / 2.5° | `VisionLodMath.cs:26-30` |
| Eye FOV / range | 120° / 150 м | `UnitVisionProfile.cs:60-63` |
| Периферия | half 90° / 50 м | `UnitVision.cs:66-67` |
| Оптика | 8° / 150–300 м | `UnitVisionProfile.cs:61-64` |
| Грубый запас FOV/range | 8° / 4 м | `UnitVision.cs:66-67` |

### 13.2. Обнаружение

| Параметр | Значение | Источник |
|---|---:|---|
| Acquire / Loss time | 0.35 c / 2.5 c | `DetectionProcessor.cs:124-125` |
| Acquire / Lose threshold Q | 0.25 / 0.20 | `DetectionProcessor.cs:127-128` |
| Acquisition exponent | 3.8 | `DetectionProcessor.cs:129` |
| Detected threshold | 1.0 | `DetectionQualityMath.cs:222-229` |
| RecentlyLost | 5 c | `DetectionProcessor.cs:134` |
| Identity time | 4 c (commit 0.5) | `DetectionProcessor.cs:138`, `IdentityKnowledgeMath.cs:12-26` |
| Memory horizon / stale | 30 c / 0.25 | `DetectionProcessor.cs:141-143` |
| Sound horizon | 3 c | `DetectionProcessor.cs:146` |
| Shared horizon | 8 c | `DetectionProcessor.cs:148` |
| Стопы: stand/crouch/prone | 1.0 / 0.6 / 0.35 | `VisionSteppedExposure.cs:30-35` |

### 13.3. Выбор цели

| Параметр | Значение | Источник |
|---|---:|---|
| Observed bonus | +10 | `TargetSelectionMath.cs` |
| Confidence weight | ×2 | `TargetSelectionMath.cs` |
| Hostile bonus | +0.5 | `TargetSelectionMath.cs` |
| Stale penalty | −3 | `TargetSelectionMath.cs` |
| Weapon suitability | до +0.35 | `TargetSelectionMath.cs:12` |
| Mission bonus | +0.6 | `TargetSelectionMath.cs:13` |
| Switch threshold | 0.45 | `TargetSwitchMath.cs:48` |
| Selection throttle | 0.1 c | `TargetSelectionThrottle.cs:10` |
| LoF hold | 1.5 c | `TargetPersistenceMath.cs:15-16` |
| LoF retry | 0.15 c / prefab 0.5 c | `TargetSelector.cs:58-59`, `Unit.prefab:10602` |

### 13.4. AI

| Параметр | Значение | Источник |
|---|---:|---|
| Default RoE | SelfDefense | `UnitAIController.cs:61` |
| ImmediateThreat | 4 c | `ImmediateThreatSource.cs:15` |
| AI High / Low tick | 0.1 c / 0.5 c | `AISchedulerPolicy.cs:9-12` |
| Max AI per frame | 16 | `AISchedulerRunner.cs:21-36` |
| Attack lost-visible dwell | 1.5 c | `UnitAISearchDecision.cs:18` |
| Search radius | 15 м | `UnitAISearchDecision.cs:17` |
| Search candidates | 6 | `UnitAISearchPlanner.cs:11` |
| Useful memory | 0.25 | `AIPerceptionSemantics.cs:7` |
| UnderFire window | 1.5 c | `TacticalUnderFireContract.cs:84` |
| Suppression per shot / decay | 0.15 / 0.08 в с | `TacticalSuppressionContract.cs:94-95` |
| Suppression thresholds | 0.01 / 0.34 / 0.67 | `TacticalSuppressionContract.cs:96-99` |

### 13.5. Огонь

| Параметр | Значение | Источник |
|---|---:|---|
| Combat tick Critical/High | 0.05 c | `PerformanceLodCombatAdapter.cs:12-14` |
| Combat tick Normal | 0.083 c | `PerformanceLodCombatAdapter.cs:15-16` |
| Combat tick Low | 0.125 c | `PerformanceLodCombatAdapter.cs:17-18` |
| Max clients per sweep | 32 | `UnitWeaponCombatTickScheduler.cs:18` |
| HipFire threshold | 0.35 | `WeaponPoseFireThresholds.cs:4` |
| Aiming threshold | 1.0 | `WeaponPoseFireThresholds.cs:5` |
| Aim loss multiplier | 1.65× | `UnitWeaponAimProgressController.cs:44` |
| Aim carryover | 0.8 / 25° | `UnitWeaponAimProgressController.cs:52-54` |
| Barrel tolerance Aiming стоя | 3° | `UnitWeaponFireController.cs:73-86` |
| LoF safety radius | 0.35 м | `UnitWeaponFireController.cs:61-66` |
| LoF cache | 0.15 c | `UnitWeaponFireController.cs:63-64` |
| Hitscan max | 500 м, не больше vision range | `UnitWeaponHitscanShooting.cs:152-160` |
| Falloff zero | effective × 2.0 | `UnitWeaponHitscanShooting.cs:835-853` |

### 13.6. Урон и смерть

| Параметр | Значение | Источник |
|---|---:|---|
| Шлем crew/kevlar1/kevlar2/tactical/default | 18/50/55/45/25% | `HelmetCombatDesign.cs:9-34` |
| Снайперский порог penetration | 24 | `HelmetCombatDesign.cs:10`, `UnitArmorCombatDesign.cs` |
| Light chest block | 55% | `UnitArmorCombatDesign.cs` |
| Heavy chest/abdomen block | 70% / 60% | `UnitArmorCombatDesign.cs` |
| Броня: макс. прочность | 36 | `UnitArmorCombatDesign.cs:13-17` |
| Lethal pressure threshold | 100 | `InjuryDeteriorationTable.cs:21` |
| Unconscious pressure multiplier | 1.35 | `InjuryDeteriorationTable.cs:22` |
| Скорости давления | 0.10–0.75/с | `InjuryDeteriorationTable.cs:34-47` |
| Отложенный нокаут | 8–20 c | `UnitConsciousnessRules.cs:102-107` |

---

## 14. Фактические разрывы проводки

1. **Дефолтный RoE SelfDefense.** Увиденный, но не атаковавший противник не обстреливается: G6 режется в `Ignore` (`UnitAIController.cs:61`, `UseOfForceEvaluator.cs:34-44`, `EngagementDecisionController.cs:231-257`).

2. **Две независимые «цели».** AI `EngageTarget` (max Threat visible) и `TargetSelector.SelectedTarget` (score + hysteresis) могут не совпадать; фиксируется как `EngageTargetMismatch` (`EngagementDecisionController.cs:304-315`).

3. **Identity-коммит обязателен для AI.** До `Relationship = Hostile` контакт для AI — Unknown; при Q=1 commit занимает ~2 c (`IdentityKnowledgeMath.cs:33-46`, `88-105`).

4. **Idle AI не воюет, Defense не двигается, Attack идёт к устаревшей точке.** `Idle`-обработчик пуст, `Defense` пуст, `Attack.Destination` — позиция цели на момент команды (`UnitAIStateHandlers.cs:25-45`, `UnitAIController.cs:907-913`).

5. **Маршрутный overlay не подключён к фактическому Walk.** `TacticalMovementOverlay` вызывается только из `ResolvePointMovementHop`, у которого нет вызовов (`UnitAIController.cs:623-642`); состояния ходят напрямую через `TacticalNavigationExecutor`.

6. **Zone-интеграция по умолчанию выключена** (`TacticalWorld.cs:28`); driver коммитит зону с `_tickExecutor = false` (`ZoneTacticalIntegrationDriver.cs:168-197`).

7. **Suppression/UnderFire — преимущественно телеметрия.** Уровни suppression не читаются AI, G6, стрельбой или точностью; UnderFire используется в wound snapshot и диагностике (`TacticalSuppressionContract.cs:86-90`, `TacticalWoundContract.cs:151-158`).

8. **Смерть отложенная, hit не убивает.** Нокаут — от травмы/сознания, смерть — от lethal pressure ≥100 (`UnitConsciousnessRules.cs`, `UnitHealthDeteriorationController.cs`).

9. **`CombatEvent.Death` не потребляется.** Инстигатор `null`; AI, отряды, UI и mission-системы не слушают событие (`CombatEventHub.cs:20-26`, `UnitHealth.cs:227`).

10. **Нет victory/defeat и mission state machine.** Бой затухает по отсутствию целей; `Wiped` — максимум на уровне отряда (`SquadCommandService.cs:268-273`).

11. **Техника неуязвима.** Нет здоровья/уничтожения; смерть экипажа не высаживает и не освобождает место; мёртвый водитель может числиться за рулём (`VehicleController.cs:25-69`, `VehicleSeatLayout.cs:87`, `563-569`).

12. **Морали/паники/сдачи нет.** `Retreat`/`Flee` — только внешние команды (`TacticalSideCommands.cs:73-81`).

13. **Финальные гейты выстрела не читают G6 напрямую.** G6 — upstream-намерение; `TryFireSingleShotInternal` проверяет цель/видимость/LOS/прицел/ствол/линию огня/патрон (`UnitWeaponFireController.cs:826-877`). Ручной `StartFiring` минует fire discipline (`RtsUnitMember.cs:4762-4789`).

14. **`HealthCombatLogger` и `WeaponShotCombatLogger` — no-op.** Реальная диагностика идёт через `UnitActionLog`/`UnitDiagnosticLog` (`HealthCombatLogger.cs:8-20`, `WeaponShotCombatLogger.cs:10-27`).


---

## 15. Дополнение от 2026-12-11: цель переработки и принятые решения

> Статус: детальный план реализации. Код этим дополнением не изменён. Разделы 1–14 остаются описанием исходного состояния; при расхождении с ними решения разделов 15–27 имеют приоритет.

### 15.1. Главная цель

Сократить время от появления противника в зоне обзора до осмысленной реакции юнита, не увеличивая постоянную нагрузку на восприятие, физику и боевой контур.

Целевое поведение:

- явный противник в хорошей видимости обнаруживается без искусственных 0,35 с на обнаружение и примерно 2 с на identity;
- выбор уже видимой цели, боевое намерение и G6 происходят событийно, без дополнительных ожиданий по 0,1 с на каждом уровне;
- при повторном появлении уже известной цели не повторяются первичное обнаружение и распознавание;
- во время перестрелки юнит не засыпает между сериями, не переключает цель без причины и не ждёт плановый AI-тик для реакции на новую видимую угрозу;
- звук, доклад и LastKnownPosition по-прежнему не дают права стрелять;
- прицеливание, поворот ствола, RPM и все safety-гейты остаются реальными: «мгновенное решение» не означает «мгновенный выстрел в любых условиях»;
- одинаковая ситуация даёт одинаковое решение независимо от фазы планировщика и от того, управляет юнитом игрок или AI.

### 15.2. Что считается реакцией

Нельзя измерять только время до выстрела: в него входят физическое наведение и состояние оружия. Для диагностики и приёмки фиксировать отдельные метки:

| Метка | Значение |
|---|---|
| `T0_EnteredFov` | Противник впервые прошёл грубую проверку Range/FOV |
| `T1_Observed` | Получен первый настоящий LOS-confirmed `VisionObservation` |
| `T2_Detected` | Контакт стал `Detected` либо мгновенно восстановлен по истории |
| `T3_Selected` | `TargetSelector` выбрал эту цель |
| `T4_Intent` | AI разрешил `Engage`, RoE и CombatIntent не запрещают огонь |
| `T5_G6` | G6 перешёл в `Aim` или `Fire` |
| `T6_FireCommand` | Fire discipline выдал команду огня |
| `T7_FirstShot` | FireController фактически расходовал патрон и выполнил выстрел |

Обязательные измеряемые интервалы:

- `ScanDelay = T1 - T0`;
- `RecognitionDelay = T2 - T1`;
- `DecisionDelay = T5 - T2`;
- `FireCommandDelay = T6 - T5`;
- `WeaponDelay = T7 - T6`;
- `TotalReaction = T7 - T0`.

`WeaponDelay` анализируется отдельно. Его нельзя скрытно сокращать отключением barrel/LOF/ammo-проверок.

### 15.3. Принятые решения по конфликтам из раздела 0

1. **RoE.** Для автономного боевого AI значение по умолчанию меняется с `SelfDefense` на `MissionCombat`. Видимый подтверждённый Hostile можно атаковать без обязательного первого выстрела со стороны противника. `SelfDefense` остаётся доступным как явно назначаемый режим.
2. **Единая цель.** `TargetSelector.SelectedTarget` — единственный владелец выбора цели. AI не выбирает вторую цель по максимальному Threat. `CurrentEngageTarget` становится read-only проекцией выбранной цели для существующих потребителей.
3. **Identity.** Отдельный двухсекундный identity-коммит больше не является боевым барьером после завершённого обнаружения. Пригодность к бою определяется текущим обнаружением и наблюдаемым affiliation cue; детальная identity может доуточняться независимо.
4. **Быстрые события.** Критические переходы видимости/обнаружения/потери цели обходят только программные rate gate. Физические и боевые запреты не обходятся.
5. **Производительность.** Новый постоянный компонент-тик, всемирный поиск целей и дополнительные LOS/LOF-запросы не добавляются. Ускорение достигается удалением очередей, дублирующих вызовов и лишних пересборок AI perception.
6. **Объём.** Техника, мораль, victory/defeat и переработка урона в эту реакцию не входят. Они не должны блокировать ускорение пехотного боя.

---

## 16. Причины текущей медленной реакции и лишние действия

| № | Текущее действие | Почему это проблема | Решение |
|---:|---|---|---|
| 1 | RangeFov ставит Detail на `+0,35 с` | Фиксированная пауза даже для явного противника | Новый coarse-кандидат вызывает Detail со сроком «сейчас», через существующий бюджет слотов |
| 2 | Между Cheap/Idle/RangeFov проходят интервалы с множителями | Первый контакт может ждать секунды до первого LOS | При наличии противника в perception range использовать короткий дешёвый Watch-проход вместо цепочки почти пустых состояний |
| 3 | Первый `PendingTrack` получает `dt = 0` | Первая видимая цель может не создать контакт до следующего события/обслуживания | Контакт создаётся на первом валидном observation сразу, даже если ещё не `Detected` |
| 4 | Acquire существующего контакта квантуется обслуживанием 4 Гц | Добавляется до 0,25 с и зависимость от фазы | Накопление acquire выполняется на vision-событии; 4 Гц остаются для памяти и обслуживания |
| 5 | До `Detected` действует медленная кривая `AcquireTime = 0,35` и exponent 3,8 | Даже идеально видимый противник сначала ждёт 0,35 с, слабый — секунды | Для высокого Q обнаружение мгновенное; для остальных Q — короткая явная таблица времени |
| 6 | Hostile появляется только после identity confidence 0,5 | При Q=1 это ещё около 2 с; фактически главный блокер боя | При завершённом Detected и однозначном visual cue сразу устанавливать Relationship; IdentityConfidence не блокирует G6 |
| 7 | Дефолтный `SelfDefense` | Противник может стоять перед юнитом, но огонь запрещён до обстрела | Автономному боевому AI назначать `MissionCombat`; SelfDefense оставить явной настройкой |
| 8 | AI выбирает `EngageTarget`, TargetSelector — другую цель | Два решения могут конфликтовать и требуют mismatch-диагностики | Только TargetSelector выбирает; AI даёт разрешение и тактический контекст |
| 9 | `RaiseContactsChanged` вызывает selection и прямо, и через подписку | Второй вызов обычно отсекается throttle, но сам вызов и dirty-работа лишние | Оставить один вход selection на изменение контактов |
| 10 | Selection и G6 имеют независимые gate по 0,1 с | На новом контакте задержки складываются | Критические semantic-переходы выполняются force-refresh; throttle нужен только для некритических повторов |
| 11 | G6 слушает общие контакты, даже когда изменилась невыбранная цель | Лишние пересчёвы решения | G6 слушает изменение контекста именно выбранной цели, смену RoE/Intent и safety refresh |
| 12 | `AIPerceptionSensor` каждый кадр пересобирает списки | Постоянная работа даже при неизменных контактах | Кэшировать кадр и пересобирать только по revision контактов/явной инвалидации |
| 13 | Fire discipline после смены G6 ждёт следующий tiered tick | Добавляются 0,05–0,125 с | На переход G6 в `Aim/Fire` выполнить одну защищённую от дублей немедленную оценку дисциплины |
| 14 | Повторная видимость старой цели снова проходит цепочку как неизвестная | В перестрелке возникает ощущение «засыпания» | `HasDetectionHistory` даёт мгновенный reacquire без нового acquire/identity |
| 15 | Изменение LastSeenPosition/AimPoint само по себе не входит в текущий `HasObservableContactChange` | При dirty-driven кэше выбранная цель может оставить устаревшую точку | Публиковать revision при значимом изменении позиции/AimPoint с квантованием, но не от float-джиттера |

Не упрощать и не удалять:

- финальную проверку видимой engageable-цели;
- barrel alignment;
- LoF и защиту союзников/нейтралов;
- reload/bolt/busy/life/fast-move;
- проверку боеприпасов и RPM;
- бюджетные LOS-слоты и ray budget;
- гистерезис выбора цели.

Дублирующая LoF-проверка в TargetSelector и финальная проверка в FireController не считаются одинаковыми по назначению: первая управляет выбором/удержанием, вторая защищает конкретный выстрел. Удалять вторую запрещено.

---

## 17. Целевая модель обнаружения и распознавания

### 17.1. Разделить четыре понятия

1. **Observed:** сейчас есть реальный LOS и AimPoint.
2. **Detected:** наблюдатель заметил цель и может выбрать её.
3. **Relationship:** текущее отношение по визуальному признаку — Friendly/Neutral/Hostile/Unknown.
4. **IdentityConfidence:** дальнейшее накопление уверенности для памяти, UI и диагностики.

Новый принцип:

```text
VisionObservation + affiliation cue
    → контакт создан сразу
    → Detected по Q/реакционной модели
    → Relationship применён без отдельной двухсекундной паузы
    → TargetSelector
    → AI / RoE / CombatIntent
    → G6
```

При этом:

- Unknown cue не становится Hostile из-за дистанции, движения или самого факта обнаружения;
- Friendly и Neutral должны получить защитное Relationship как можно раньше, не дожидаясь Detected;
- Hostile для разрешения боя требует одновременно `Observed + Detected + Hostile` либо уже сохранённую историю с новым наблюдением;
- звук/доклад могут создать контакт и выбрать направление поиска, но не создают `Observed`, AimPoint или право выстрела;
- при конфликте нового визуального cue прежняя уверенность сбрасывается по существующим правилам.

### 17.2. Использовать существующий Q, не добавлять вторую систему заметности

Уже вычисляются:

- дистанция `D`;
- FOV/периферия `F`;
- стойка/видимость `E`;
- движение `M`;
- Attention как множитель скорости.

Этого достаточно. Новые ежекадровые запросы освещённости, погоды, второго Raycast «насколько хорошо видно» и дополнительные списки признаков не нужны.

Стартовая настраиваемая модель `DetectionReactionMath`:

| Q | Время до Detected при непрерывном наблюдении |
|---:|---:|
| `Q ≥ 0,70` | `0 с`: Detected на первом валидном observation |
| `0,55 ≤ Q < 0,70` | до `0,12 с` |
| `0,40 ≤ Q < 0,55` | до `0,30 с` |
| `0,30 ≤ Q < 0,40` | до `0,60 с` |
| `0,25 < Q < 0,30` | до `0,90 с` |
| `Q ≤ 0,25` | рост запрещён, как сейчас |

Между опорными точками применять линейную интерполяцию. Attention делит время приобретения, но не позволяет расти при `Q ≤ 0,25`. Пороги вынести в небольшой набор serialized-полей или константы чистой policy; не создавать ScriptableObject и новый глобальный конфиг ради первой итерации.

Для сохранения совместимости:

- `DetectionProgress` остаётся нормированным 0–1 для существующих потребителей;
- при положительном времени приобретения `progress += dt / effectiveAcquireSeconds`;
- при мгновенном приобретении `progress = 1`;
- lose threshold, hysteresis и LossTime не меняются;
- прежний `AcquisitionExponent` после перехода не используется в боевом acquire и удаляется только после обновления тестов/префабов, а не одновременно с первой правкой.

### 17.3. Первый контакт

На первом observation:

1. Создать `PerceivedContact`, заполнить `Target`, `LastObservation`, `Observed`, `LastSeen*`, `CurrentEvaluation`.
2. Применить защитный Friendly/Neutral cue сразу.
3. Если `Q ≥ 0,70`, сразу установить `Detected`, `HasDetectionHistory = true`.
4. Иначе оставить контакт в накоплении; он уже доступен диагностике и readiness, но ещё не даёт огонь.
5. На каждом следующем vision event использовать реальный `dt` этого наблюдателя, а не ждать 4 Гц.
6. После перехода в Detected применить Hostile cue и вызвать один semantic `ContactsChanged`.

Нельзя вычислять реакцию по времени, проведённому целью вне кадра: учитывается только непрерывная доказательная история, начиная с первого реального observation.

### 17.4. Повторный контакт и перестрелка

Если `HasDetectionHistory = true`:

- новый LOS сразу восстанавливает `Detected`, `Observed`, LastSeen и актуальный AimPoint;
- DetectionProgress восстанавливается в 1, чтобы `AIPerceptionSemantics.VisibleNow` не зависел от остывшего progress;
- сохранённая Relationship используется, если новый cue её подтверждает или не противоречит;
- повторный acquire и ожидание identity не запускаются;
- selection/G6 обновляются событием;
- AimProgress обрабатывается существующим carryover, без дополнительного полного сброса для той же цели.

Если цель потеряна:

- первая полная отрицательная vision-рамка переводит её в RecentlyLost и отзывает текущий AimPoint;
- огонь по LastKnownPosition запрещён;
- история сохраняется для последующего быстрого reacquire;
- смена на другую реально видимую цель разрешена по обычному score/hysteresis, без искусственного LoF-hold для нормальной потери LOS.

---

## 18. Целевое поведение AI и правил огня

### 18.1. Единственный выбор цели

`TargetSelector` отвечает за:

- eligibility;
- score;
- дистанционную пригодность оружия;
- hysteresis;
- ForcedPriority;
- retain при обслуживании оружия;
- выбранный LOS-confirmed AimPoint.

AI отвечает только за:

- режим/приказ;
- CombatIntent;
- RoE;
- тактическое движение и поиск.

`UnitAIActionResolver.TryGetEngageContact` больше не выбирает независимую боевую цель по Threat. Он может остаться чистым помощником для анализа кадра, но `m_EngageTarget` обязан совпадать с `SelectedTarget`. `EngageTargetMismatch` после миграции либо удаляется, либо остаётся временным assertion-тестом на равенство.

### 18.2. Разрешение намерения по состояниям

| Состояние | Видимый Detected Hostile + RoE разрешает | Действие |
|---|---|---|
| `Idle` | Да | `Engage` без обязательной смены mission state; юнит защищается/вступает в бой на месте |
| `Defense` | Да | `Engage`, позиция удерживается существующими правилами |
| `Attack` | Да | `Engage`, маршрут не пересоздаётся только из-за смены цели |
| `Search` | Да | Немедленный `Engage`; далее существующий переход Found, без ожидания следующих 0,1 с |
| `Retreat` | По текущему приказу | Автономный Engage не включается; SelfDefense можно рассмотреть отдельно, не в этой задаче |
| `Flee` | Нет | Огонь не включается автоматически |
| Любое | Unknown/Neutral/Friendly | Автономный огонь запрещён |
| Любое | Явный CombatIntent Hold / запрет RoE | Track допустим, Aim/Fire понижаются до Ignore |

Если для Idle требуется режим «не реагировать вообще», он должен задаваться явным запретом огня/RoE, а не случайным побочным эффектом пустого Idle-обработчика.

### 18.3. Что не ускорять за счёт реализма

- Не стрелять по Unknown только потому, что объект входит в opponent registry.
- Не стрелять через стену по памяти.
- Не сокращать перезарядку и bolt cycle.
- Не телепортировать поворот ствола к цели.
- Не отменять существующий разброс неполного прицеливания.
- Не менять паузу серии и RPM ради уменьшения метрики первого выстрела.
- Не добавлять случайную индивидуальную задержку реакции: различия юнитов задаются существующими stats/attention/weapon aim, а не скрытым random roll.

---

## 19. План реализации по этапам

### Этап 0. Baseline и телеметрия до изменения логики

1. Добавить development-only trace боевой реакции на юнита с метками `T0…T7`, target ID, Q, cue, RoE и причиной последнего gate.
2. Использовать фиксированный небольшой ring buffer на юнита либо централизованный ограниченный буфер событий. Никаких строк, `Debug.Log` и выделений на каждое событие при выключенной диагностике.
3. Добавить счётчики:
   - ожидание Detail и отказ в слоте;
   - selection requests / фактические selection passes;
   - G6 requests / фактические refresh;
   - AI perception rebuilds;
   - discipline wakeups;
   - LOS/LOF calls;
   - managed allocations в steady state.
4. Записать baseline сценариев из раздела 24 до смены констант.
5. Прогнать существующие EditMode/PlayMode и сохранить список уже падающих тестов отдельно, чтобы не принять старую ошибку за регрессию.

**Результат этапа:** есть численное доказательство текущих задержек и базовая точка сравнения производительности.

### Этап 1. Быстрый переход RangeFov → Detail без роста physics-бюджета

Изменить `UnitVision`, `VisionLodMath`/небольшую чистую scheduling policy:

1. Для observer без противников в perception range сохранить медленные Idle/Cheap/Far интервалы.
2. Для observer с потенциальным противником ввести логический `Watch` на основе существующего RangeFov:
   - только candidate cull и Range/FOV;
   - без LOS и без ApplyVisionFrame;
   - стартовый интервал `0,15–0,25 с`, верхняя граница настраивается;
   - стабильная фаза юнита сохраняется для рассредоточения нагрузки;
   - random разброс каждого нового интервала убрать из критического acquire-пути.
3. `RunRangeFovPass` возвращает признак «добавлен новый coarse-кандидат».
4. Для нового кандидата `m_DetailDue[candidate] = Time.time`, а не `Time.time + 0,35 с`.
5. После такого прохода назначить `m_NextScanTime = Time.time`: следующий Detail запрашивается уже на следующем Update/LateUpdate-цикле.
6. Не вызывать `RequestImmediateScan()` из RangeFov и не обходить глобальные Detail/ray budgets. Выполняется тот же Detail, который раньше произошёл бы позже.
7. Отказ в Detail-слоте не считается потерей видимости и не создаёт пустую рамку; сохранить текущий retry и starve-priority.
8. RecentlyLost остаётся в Detail/Combat-band и не проходит снова через медленный Watch.

Ожидаемый эффект: исчезает фиксированные 0,35 с и длинный случайный перерыв перед первым LOS. Частота дешёвых проходов растёт, но число лучей ограничено прежними бюджетами; часть роста компенсируется удалением лишних пустых tier-переходов и dirty-driven AI perception.

### Этап 2. Обнаружение и affiliation без лишних очередей

Изменить `DetectionProcessor`, добавить чистую `DetectionReactionMath`, при необходимости уточнить `IdentityKnowledgeMath` и комментарии `PerceivedContact`:

1. Создавать контакт на первом observation.
2. Перенести acquire существующего видимого контакта в событийный путь.
3. Внедрить Q-таблицу из раздела 17.2.
4. Для `Q ≥ 0,70` завершать Detected на первом observation.
5. Для истории выполнять мгновенный reacquire.
6. На Detected применять наблюдаемый cue к Relationship, не ожидая `IdentityConfidence ≥ 0,5`.
7. IdentityConfidence продолжает работать на существующем maintenance, но не блокирует AI и G6.
8. Событие публиковать только при semantic-изменении: создание, Detected, Relationship, Observed/RecentlyLost/Lost, knowledge, death, а также при значимом сдвиге LastSeenPosition/AimPoint. Для позиции использовать существующий observation fingerprint или небольшое квантование/порог смещения: float-джиттер не должен создавать событие каждый кадр. Изменение только дробного progress само по себе не должно запускать полный выбор цели.
9. Сохранить quiet-contact skip, memory decay и maintenance 4 Гц. Revision движения выбранной цели обязан обновлять кэш AimPoint и AI perception, поэтому dirty-driven оптимизация не должна возвращать устаревшие координаты.

### Этап 3. Одна событийная цепочка Target → AI/G6

1. Убрать один из двух selection-входов: либо `DetectionProcessor.SyncTargetSelectorSelection`, либо собственную подписку TargetSelector. Предпочтительно оставить подписку TargetSelector и удалить прямой второй вызов из DetectionProcessor.
2. `TargetSelector` на критическое visual-событие вызывает `RequestSelection(true)`:
   - новый Detected;
   - reacquire;
   - потеря Observed;
   - смерть/не targetable;
   - ForcedPriority.
3. Некритические sound/shared/confidence обновления остаются coalesced/throttled.
4. Добавить небольшое событие `SelectedTargetContextChanged` или эквивалентный snapshot revision. Оно публикуется, если у выбранной цели изменились:
   - сам target;
   - наличие/значение AimPoint;
   - Observed/Detected/Relationship/HasKnowledge;
   - world engageability.
5. `EngagementDecisionController` подписывается на изменение контекста выбранной цели, а не на любые изменения всех контактов. На событие выполняется один force refresh.
6. Существующий `SelectedTargetChanged` сохранить для остальных потребителей; не использовать два события для двух последовательных G6 refresh в одном переходе.
7. AI на критическое событие использует уже существующий immediate resolution и подавление повторной scheduled-оценки в том же кадре.
8. `CurrentEngageTarget` синхронизируется с SelectedTarget; отдельный выбор max Threat удаляется.
9. Дефолтный RoE меняется на MissionCombat; состояния применяются по таблице 18.2.
10. В `EngagementDecisionMath`/default combat policy явно запретить автономные Aim/Fire по Unknown, оставив Track. Иначе юнит без `UnitAIController` обойдёт Unknown-защиту, хотя AI с RoE её соблюдает. Friendly/Neutral запреты сохраняются.
11. Плановый G6 safety refresh 4 Гц остаётся, но становится резервом, а не основным источником реакции.

**Инвариант этапа:** одно критическое изменение выбранной цели даёт один полный selection pass и один G6 refresh. Это проверяется счётчиками, а не только визуально.

### Этап 4. Пробуждение огневой дисциплины

1. При G6 `Aim/Fire` вызвать одну немедленную оценку существующей fire discipline с `dt = 0` либо эквивалентный одноразовый urgent request на ближайший боевой проход.
2. Не вызывать выстрел из DetectionProcessor, TargetSelector, AI или G6 напрямую.
3. Если AimProgress уже достаточен, `StartFiring()` вызывается без ожидания следующих 0,05–0,125 с.
4. Если прицел не готов, создаётся/сохраняется план, далее работает обычный scheduler.
5. Повторное событие с тем же decision в том же кадре не должно пересоздавать план или дважды дёргать виртуальный курок.
6. При G6 None/Ignore/Track немедленно выполнить существующие StopFiring/AbortSeries-правила.

### Этап 5. Компенсация нагрузки и удаление лишней работы

1. `AIPerceptionSensor` пересобирает `AIPerceptionFrame` только при изменении revision контактов или явном dirty, не каждый кадр.
2. Не выделять новые списки на каждый semantic event: переиспользовать существующие scratch-структуры.
3. Не вводить новый MonoBehaviour/Update для reaction policy; это чистые struct/static helpers и существующие владельцы.
4. Для новых сравнений дистанции использовать `sqrMagnitude`.
5. Не добавлять `GetComponent`, LINQ, closures, string formatting в горячий путь.
6. Не создавать частичные vision-рамки для одной цели: существующий DetectionProcessor рассматривает рамку как полный снимок, и частичная рамка ошибочно объявит остальные цели потерянными.
7. Не увеличивать Detail slots и ray budget. Новый путь не вызывает immediate bypass.
8. Подробные логи формировать только при включённой диагностике и только по смене состояния.

### Этап 6. Синхронизация соседних планов и очистка

1. Обновить ожидания плана 4: SelfDefense больше не дефолт; Idle/Search получают быстрый Engage; identity не является отдельной паузой; reacquire мгновенный.
2. Обновить старые тесты, которые ожидают первую видимую цель всегда не targetable: теперь результат зависит от Q и истории.
3. Не менять контракт HipFire/Aiming из плана 1 и fast-move lock из плана 2.
4. Удалить временные экспериментальные ветки и старую acquire-константу только после зелёного прогона. Постоянно поддерживать две параллельные боевые цепочки не требуется.

---

## 20. Изменения по файлам

| Файл | Основное изменение |
|---|---|
| `Assets/_Scripts/Unit/Vision/UnitVision.cs` | Watch-интервал, немедленный due для нового coarse-кандидата, без нового immediate bypass |
| `Assets/_Scripts/Unit/Vision/VisionLodMath.cs` | Чистые правила Watch/acquire scheduling; сохранение LOD для Far/no-opponent |
| `Assets/_Scripts/Unit/Vision/VisionFrequencyPolicy.cs` | Не применять старый Normal-множитель к новому критическому Watch-пути |
| `Assets/_Scripts/Unit/Vision/DetectionProcessor.cs` | Контакт на первом observation, event acquire, instant reacquire, Relationship по cue, semantic revision |
| `Assets/_Scripts/Unit/Vision/DetectionReactionMath.cs` | Новый чистый расчёт acquire по Q, Attention и истории |
| `Assets/_Scripts/Unit/Vision/IdentityKnowledgeMath.cs` | Разделить боевой Relationship и продолжающийся identity confidence |
| `Assets/_Scripts/Unit/Vision/PerceivedContact.cs` | Обновить контракт CanTarget/Relationship/History; не добавлять тактические поля |
| `Assets/_Scripts/Unit/Vision/TargetSelector.cs` | Один вход selection, force на критических переходах, snapshot/revision выбранной цели |
| `Assets/_Scripts/Unit/Vision/TargetSelectionThrottle.cs` | Сохранить для некритических повторов; не применять к force-событиям |
| `Assets/_Scripts/Unit/Vision/EngagementDecisionController.cs` | Refresh по контексту selected target, force на semantic event, без лишних ContactsChanged |
| `Assets/_Scripts/Unit/Vision/EngagementDecisionMath.cs` / default policy | Unknown получает Track/Ignore вместо автономного Aim/Fire даже без AI-компонента |
| `Assets/_Scripts/Unit/AI/Tactical/UnitAIController.cs` | MissionCombat по умолчанию, Engage в Idle/Search, единая SelectedTarget |
| `Assets/_Scripts/Unit/AI/Tactical/UnitAIActionResolver.cs` | Убрать независимый выбор боевой цели |
| `Assets/_Scripts/Unit/AI/Perception/AIPerceptionSensor.cs` | Dirty/revision-driven rebuild вместо ежекадрового |
| `Assets/_Scripts/Shooting/UnitWeaponFireDisciplineController.cs` | Одноразовый wake по G6, без изменения серий/RPM/точности |
| `Assets/_Scripts/Shooting/UnitWeaponFireController.cs` | Только регрессия: все финальные гейты остаются |

---

## 21. Требования к производительности

### 21.1. Жёсткие проектные ограничения

- Новых physics call sites в быстром пути: **0**.
- Новых глобальных проходов по всем юнитам: **0**.
- Новых ежекадровых reaction-компонентов: **0**.
- Рост лимитов `Detail = 8` и `Rays = 160`: **запрещён** для этой задачи.
- Managed allocation новой policy в steady state: **0 B**.
- Стрельба по событию не вызывает повторный vision scan.
- AI perception при неизменном revision не пересобирается.
- Критические force-refresh выполняются только по semantic edge, а не каждый кадр удержания цели.

### 21.2. Почему решение может быть дешевле текущего

- Удаляется повторный selection request на каждое событие.
- G6 не пересчитывается для изменений невыбранных контактов.
- AI перестаёт строить одинаковые коллекции каждый кадр.
- Дешёвый Watch заменяет часть холостых Idle/Cheap/RangeFov переходов.
- Первый нужный Detail происходит раньше, но это не дополнительный второй Detail сверх уже запланированного.
- Событийный acquire не добавляет ещё один Update: используется уже вызванный vision event.

Это гипотеза до Profiler-замера, а не заранее гарантированный результат. Если Watch окажется дороже экономии, сначала настраиваются его интервал и стабильная фаза в пределах 0,15–0,30 с, а не отключаются бюджеты и не добавляются всемирные immediate scans.

### 21.3. Как измерять

Сцены и нагрузка:

1. `1v1`, ближний явный контакт.
2. `1v1`, периферия и частичное укрытие.
3. `10v10`, одновременное появление целей.
4. `20v20`, массовая перестрелка и переключение целей.
5. Максимальный штатный сценарий проекта с дальними/неактивными юнитами.

Метод:

- одинаковая сцена, seed, оружие, позиции и камера до/после;
- прогрев 10 с, замер 60 с, минимум 3 прогона;
- сравнивать медиану прогонов;
- основной замер делать в Development Build без Deep Profile; Editor использовать для функциональной диагностики;
- отдельно фиксировать CPU восприятия, AI, selection, G6 и fire discipline;
- сравнивать общий frame time mean/p95, GC Alloc, число LOS/LOF и длину очереди Detail;
- wall-clock assertions в обычные EditMode-тесты не добавлять.

Приёмочные допуски производительности:

- p95 frame time не хуже baseline более чем на 3% при подтверждённом повторном замере;
- нет нового постоянного GC Alloc;
- новый путь не превышает существующие per-frame Detail/ray caps;
- число physics-запросов на один завершённый контакт/выстрел не растёт более чем на 3% без объяснимой смены сценария;
- отсутствует постоянный рост Detail starvation и очереди;
- в статичном бою нет повторных selection/G6/discipline вызовов без semantic-изменения.

---

## 22. Автотесты

### 22.1. Новый `DetectionReactionMathTests.cs` (EditMode)

Минимум:

1. `HighQuality_FirstObservation_DetectsImmediately`.
2. `QualityBelowInstantThreshold_UsesConfiguredAcquireTime`.
3. `Acquire_CompletesOnlyAfterAccumulatedEvidenceTime`.
4. `LostObservation_DoesNotAccumulateInvisibleTime`.
5. `QualityAtOrBelowAcquireThreshold_DoesNotGrow`.
6. `Attention_SpeedsAcquireButCannotBypassQualityGate`.
7. `KnownTarget_ReacquiresImmediately`.
8. `KnownTarget_ReacquireRestoresDetectedForVisibleNow`.
9. `FriendlyCue_IsProtectiveBeforeDetection`.
10. `UnknownCue_DoesNotBecomeHostile`.
11. `DetectedHostileCue_SetsRelationshipWithoutIdentityWait`.
12. `ConflictingCue_ResetsProvisionalKnowledge`.
13. `LossThresholdAndHysteresis_ArePreserved`.
14. `SameInputs_ProduceSameResultWithoutRandom`.
15. `ZeroOrNegativeDt_DoesNotChangeProgress`.
16. `LargeFrameDt_IsClampedAndDoesNotCorruptState`.

### 22.2. Новый `VisionAcquisitionSchedulingPolicyTests.cs` (EditMode)

1. Нет противников — медленный LOD сохранён.
2. Противник в perception range — Watch ограничен заданным интервалом.
3. Новый coarse-кандидат — Detail due сейчас, без +0,35 с.
4. Новый кандидат не вызывает immediate slot/ray bypass.
5. Отказ в слоте сохраняет due и не создаёт отрицательную рамку.
6. Повторный coarse-проход не перезапускает уже назначенный due.
7. RecentlyLost не уходит в медленный Watch.
8. Far/no-opponent не получает лишних Detail.
9. Стабильная фаза распределяет юнитов, но не меняет результат обнаружения.
10. Одинаковый вход не планирует дополнительный скан каждый кадр.

### 22.3. Новый `CombatReactionEventChainTests.cs` (EditMode)

1. New Detected вызывает один selection и один G6 refresh.
2. Reacquire вызывает один selection и один G6 refresh.
3. Изменение невыбранного контакта не вызывает G6 refresh.
4. Изменение AimPoint той же цели обновляет G6 и AI snapshot без смены target ID; незначимый float-джиттер событие не создаёт.
5. Повторная идентичная рамка не создаёт semantic event.
6. Sound/shared не вызывают внеочередной полный visual selection.
7. SelectedTarget и AI CurrentEngageTarget совпадают.
8. Hysteresis сохраняется при двух видимых целях.
9. Потеря LOS немедленно отзывает Fire, но сохраняет память.
10. MissionCombat разрешает Hostile без ImmediateThreat.
11. SelfDefense по-прежнему требует ImmediateThreat.
12. Unknown/Neutral/Friendly не получают Fire.
13. Idle/Search могут Engage; Retreat/Flee не включают автономный Engage.
14. G6 wake создаёт не более одной оценки fire discipline на semantic edge.
15. Повторный Aim/Fire в том же кадре не пересоздаёт план серии.

### 22.4. Обновить существующие тесты

- `TargetDetectionGateTests`: высокая Q допускает первый Detected; низкая Q — нет; звук сам по себе не создаёт Fire.
- `PerceivedContactLifecycleTests`: новый контакт создаётся на первом observation; history восстанавливает Detected.
- `VisionZoneAndLodPolicyTests`: старые ожидания +0,35 с заменяются Watch/acquire-контрактом.
- `TargetSelectionThrottleTests`: force работает на критических edge, обычный throttle сохраняется.
- `AIUnitForcePolicyTests`: MissionCombat по умолчанию и отдельный явный SelfDefense.
- `AIUnitPerceptionDecisionTests`: Relationship не ждёт identity commit после Detected; reacquire сразу VisibleNow.
- Тесты плана 1: позы, AimProgress и дистанционные права HipFire не меняются.

### 22.5. Новый `CombatReactionTimingPlayModeTests.cs`

Использовать реальный `Unit.prefab`, TestArena/AIUnitAutotestArena, фиксированный timestep и gameplay timestamps. Не использовать Stopwatch как доказательство логики.

1. Явный ближний Hostile: первый observation → Detected в том же событии при высокой Q.
2. Observation → Selected/Engage/G6 не позже следующего обработанного кадра.
3. При заранее готовом HipFire и наведённом стволе первый выстрел происходит без старых 0,35 + 2,0 + 0,1 + 0,1 с.
4. Дальняя цель: выстрел не происходит до существующего pose/AimProgress/barrel gate.
5. Повторное появление той же цели: нет нового acquire/identity; решение немедленное.
6. Смена видимой цели: нет дополнительного ожидания selection/G6 throttle.
7. Потеря LOS: виртуальный курок отпускается, выстрелов по LastKnownPosition нет.
8. Только звук/доклад: readiness/search возможны, AimPoint и выстрел отсутствуют.
9. Friendly/Neutral/Unknown: выстрела нет, в том числе у юнита без `UnitAIController`.
10. SelfDefense: до обстрела Fire запрещён, после — разрешён.
11. Движение выбранной цели: AimPoint обновляется без повторного acquire и без возврата устаревшего AI snapshot.
12. Reload/bolt/busy/fast-move: быстрые события не обходят запрет.
13. Союзник на линии огня: выстрел блокируется даже после мгновенного G6.
14. Десять одновременных наблюдателей: все события доставлены, бюджеты не превышены, нет потерянных dirty-переходов.
15. Длительная перестрелка: нет периодических пауз реакции по 2 с и повторных identity-коммитов.

### 22.6. Тесты производительности без нестабильных timing assertions

Отдельный PlayMode/Profiler harness проверяет:

- 0 B новых steady-state allocations по `PerfDiagAlloc`;
- 0 rebuild AI perception при неизменном revision;
- не более одного selection/G6 на semantic edge;
- отсутствие новых вызовов `Physics.*` в изменённых методах;
- соблюдение глобальных budgets;
- counters до/после на идентичном сценарии.

Сравнение миллисекунд и p95 выносится в воспроизводимый benchmark, а не в случайно падающий Unit Test.

---

## 23. Ручная приёмка и визуальный результат

Добавить в сцену `AIUnitAcceptance` отдельный блок «Реакция на контакт»:

| Станция | Сценарий | Что должно быть видно |
|---|---|---|
| R1 | Явный враг появляется на 5–10 м в центре обзора | Юнит почти сразу выбирает цель и начинает HipFire; нет двухсекундного «столбняка» |
| R2 | Враг на 40–80 м | Юнит сразу начинает боевое прицеливание; выстрел происходит после физической готовности |
| R3 | Враг на краю периферии/частично скрыт | Реакция медленнее и соответствует Q; нет мгновенного всеведения |
| R4 | Тот же враг скрылся и снова показался | Нет повторного распознавания; огонь возобновляется только после LOS и готовности |
| R5 | Две видимые цели | Нет дёрганья; смена только по score/ForcedPriority, выбранная AI и G6 цель одна |
| R6 | Unknown, затем Friendly/Neutral | Юнит может следить, но не стреляет |
| R7 | Только выстрел за стеной | Юнит реагирует на угрозу/ищет, но не стреляет по невидимой цели |
| R8 | Союзник пересекает линию огня | Выстрел безопасно блокируется, решение о цели не ломается |
| R9 | Reload и fast-move во время контакта | Быстрый AI не отменяет обязательные блокировки |

HUD/trace показывает T0–T7, Q, cue, SelectedTarget, CombatIntent, RoE, G6, AimProgress и причину задержки. По каждой станции PASS ставится по численным условиям, а не только по впечатлению «стало быстрее».

---

## 24. Количественные критерии приёмки

### 24.1. Первый явный контакт

Для `Q ≥ 0,70`, исправного оружия, отсутствия busy/fast-move и свободной линии огня:

- `RecognitionDelay = 0` по gameplay-времени: Detected на первом observation;
- `T3/T4/T5` происходят в том же событии либо не позже следующего обработанного кадра;
- старые паузы `+0,35 с acquire`, `~2 с identity`, `+0,1 с selection`, `+0,1 с G6` отсутствуют;
- от входа в coarse FOV до G6 в обычной сцене: **p95 ≤ 0,45 с**;
- от первого observation до G6: **p95 ≤ 0,05 с**, без учёта ожидания физической готовности;
- ближний HipFire при уже достаточном AimProgress и выровненном стволе: fire command без дополнительного scheduler-ожидания, фактический выстрел — ближайшим штатным FireController-проходом.

### 24.2. Средняя и плохая видимость

- Время растёт монотонно при снижении Q.
- Нет мгновенного Detected при `Q < 0,70`.
- При `Q ≤ 0,25` нет накопления только из-за большого числа кадров.
- Частичное укрытие, периферия и prone не обходятся специальной «быстрой» веткой.

### 24.3. Повторный контакт и перестрелка

- Для известной цели `RecognitionDelay = 0` при новом валидном observation.
- Нет повторного ожидания identity.
- От нового observation до G6: **p95 ≤ 0,05 с**.
- После потери LOS ни одного нового выстрела по LastKnownPosition.
- Нет ping-pong целей в статичной сцене.
- RPM, пауза серий, отдача и разброс не изменились без отдельно принятого решения.

### 24.4. Безопасность и логика

- Friendly/Neutral/Unknown не обстреливаются автономно.
- MissionCombat не требует ImmediateThreat; SelfDefense требует.
- Звук/доклад не создают LOS/AimPoint/Fire.
- Союзник на LoF, reload, bolt, busy, смерть, нокаут и fast-move блокируют выстрел всегда.
- AI и TargetSelector никогда не публикуют разные боевые цели.
- Одинаковые входы дают одинаковое решение; реакция не зависит от случайной фазы планировщика сверх явно ограниченного scan delay.

### 24.5. Производительность

- Все ограничения раздела 21 выполнены.
- Все новые и обновлённые EditMode/PlayMode-тесты зелёные.
- Ручной прогон R1–R9 завершается PASS.
- В консоли нет новых ошибок и ежекадрового спама.
- Profiler подтверждает отсутствие регрессии сверх допусков.

---

## 25. Что должно получиться в итоге

Принимаемый результат — не просто уменьшенные константы, а новая короткая и объяснимая цепочка:

```text
Дешёвый Watch
  → новый кандидат без искусственной очереди 0,35 с
  → обычный бюджетный Detail / LOS
  → контакт сразу
  → Detected по Q; явный контакт сразу
  → Relationship без отдельных 2 с
  → один TargetSelector
  → один AI/RoE/CombatIntent
  → один G6
  → одна оценка fire discipline
  → существующие физические и safety-гейты
  → выстрел
```

Для игрока это выглядит так:

- внезапный близкий бой начинается почти сразу;
- дальний бой начинается с немедленного прицеливания, без предварительного «раздумья»;
- повторно выглянувший знакомый противник распознаётся сразу;
- юнит не стреляет по шуму и не обладает всеведением;
- плохая видимость заметно и объяснимо увеличивает реакцию;
- цель не меняется беспричинно, а задержка всегда имеет диагностируемую причину.

---

## 26. Оценка, риски и дополнительные предложения

### 26.1. Общая оценка текущей механики

Архитектура разделения Observed/Selected/Engageable/Fire хорошая и должна быть сохранена. Глобальные бюджеты, stepped LOS, semantic frame gate, quiet-contact skip и fire safety — полезные элементы, а не источник проблемы.

Основная ошибка текущего поведения — **последовательное сложение независимых задержек**, каждая из которых локально выглядит небольшой, а также использование медленной identity как обязательного боевого барьера. Ускорять всё увеличением частоты сканирования было бы неправильно: сначала нужно удалить очереди и второй выбор цели.

### 26.2. Главные риски

| Риск | Митигация |
|---|---|
| Более частый Watch повысит CPU | Dirty-driven AI perception, удаление дублей, стабильная фаза, Profiler до/после; настройка 0,15–0,30 с |
| Ранний Relationship выглядит как знание команды через код | Использовать только существующий VisualIdentityEvidence/cue; Unknown не разрешать; не копировать UnitTeam напрямую в боевой контакт |
| Мгновенный Detected при высоком Q станет слишком сильным | Порог 0,70 — стартовая настройка; проверить центр/периферию/стойки/дистанции и при необходимости повысить порог, не возвращая общую паузу всем |
| События вызовут повторный selection/G6 | Snapshot revision и счётчики «один semantic edge = один проход» |
| Быстрый G6 даст нежелательный выстрел | Все финальные гейты и отдельные PlayMode safety-тесты обязательны |
| Изменение Idle/Search нарушит приказы | Явная таблица состояний и тесты; Retreat/Flee не получают автономный Engage |
| Частичные рамки ускорят одну цель, но сотрут остальные | Запрет частичных ApplyVisionFrame в этой задаче |
| Меньшее время реакции изменит баланс | Не менять урон/RPM/отдачу; баланс оценивать отдельно по времени до первого выстрела и исходу боя |

### 26.3. Предложения, которые встроены в план

1. **Не делать случайную реакцию.** Случайность сканирования нужна только для распределения нагрузки; она не должна решать, отреагирует ли боец быстро или будет стоять две секунды.
2. **Разделять обнаружение и идентификацию, но не ставить две длинные очереди подряд.** Для боя достаточно Detected + однозначного cue; IdentityConfidence остаётся уточнением знания.
3. **Повторный контакт быстрее первого.** Это главный элемент реалистичной перестрелки и одновременно самая дешёвая оптимизация: используется уже существующая история.
4. **Suppression не должен стирать знание цели.** Он может влиять на точность/движение отдельной механикой, но не должен заново запускать acquire/identity.
5. **Единая цель важнее дополнительного AI-скоринга.** Два умных выбора цели хуже одного предсказуемого выбора с hysteresis.
6. **Быстрый Track без права Fire.** Unknown/звук/доклад могут вызывать наблюдение и готовность, но не AimPoint и не огонь.
7. **Диагностическая причина задержки.** Всегда должно быть видно, чего ждёт юнит: Detail slot, Q, cue, RoE, поза, AimProgress, barrel, LoF, ammo, reload или busy.
8. **Не настраивать реакцию через снижение точности.** Если после основной приёмки дальний первый выстрел всё ещё кажется слишком медленным, отдельно рассмотреть уже существующие SnapShot/QuickAim для подходящих классов оружия. Это отдельное балансное решение, не способ скрыть задержки сетевой цепочки и не обязательное условие данного плана.

### 26.4. Ориентировочный объём работ

При уже существующей тестовой базе:

- телеметрия и baseline: 0,5–1 день;
- vision scheduling: 1–1,5 дня;
- detection/relationship/reacquire: 1–1,5 дня;
- единая цель, AI и G6: 1,5–2 дня;
- fire discipline wake: 0,5 дня;
- автотесты и сцены приёмки: 2–3 дня;
- профилирование и настройка: 1–2 дня.

**Итого: ориентировочно 8–11 рабочих дней разработки.** Оценка не включает переработку морали, техники, victory/defeat, баллистики и общий баланс боя. Самые рискованные части — событийная дедупликация и сохранение защиты Friendly/Unknown при ускоренном Relationship.

---

## 27. Порядок сдачи

1. Этап 0 принят: сохранены baseline и исходные тайминги.
2. Этапы 1–2 приняты вместе: первый контакт быстрый, но ещё с временным логированием downstream-задержек.
3. Этап 3 принят: нет двух целей и лишних 0,1-с ожиданий; события не дублируются.
4. Этап 4 принят: готовое оружие не ждёт лишний боевой tick.
5. Этап 5 принят: счётчики и Profiler подтверждают отсутствие регрессии.
6. Полный набор EditMode → PlayMode → benchmark → R1–R9 зелёный.
7. План 4 обновлён под новые правила.
8. Только после этого старые acquire/identity-комментарии и тестовые ожидания считаются окончательно заменёнными.

Откат выполняется поэтапно через отдельные изменения, без постоянного второго runtime-пайплайна. Нельзя принимать часть результата, где стало быстрее только потому, что отключены LoF, identity safety, RoE или другие обязательные запреты.

## 28. Статус реализации 2026-12-11

Реализованы этапы 1–5:

- Watch-планирование RangeFov при противнике в perception range и немедленный Detail для нового coarse-кандидата без immediate bypass;
- `DetectionReactionMath`: Detected на первом observation при Q ≥ 0,70, короткая таблица времени для среднего Q, событийный acquire по реальному dt, мгновенный reacquire по истории;
- контакт создаётся на первом observation; Relationship по видимому cue применяется сразу после Detected (Friendly/Neutral — защитно до Detected), IdentityConfidence больше не блокирует бой;
- semantic revision и critical-события; один selection-pass и один G6 refresh на критический переход; G6 слушает контекст выбранной цели, а не все контакты;
- `TargetSelector.SelectedTarget` — единственная цель, `CurrentEngageTarget` — её проекция; MissionCombat по умолчанию; Engage в Idle/Search; Unknown получает Track, не Aim/Fire;
- fire discipline получает одну немедленную оценку на semantic edge G6; AIPerceptionSensor пересобирается по revision;
- одинаковые vision-рамки принудительно применяются, пока контакт накапливает evidence (иначе событийный acquire не получает dt).

Очистка выполнена:

- удалены legacy `AcquireTime`/`AcquisitionExponent` из боевого acquire (`DetectionProcessor`, `DetectionQualityMath`), удалён legacy `DetailQueueDelay`;
- удалён `AgentDebugNdjson` и все временные agent-log ветки в `UnitAIController`, `TacticalWorld`, `CombatTestArenaSpawner`; удалён накопленный debug-лог;
- удалён неиспользуемый `VisionDetectionTimingContract`;
- второго runtime-пайплайна и старых acquire-веток в коде не осталось.

Проверено:

- EditMode: 634/634 зелёные, включая 170 тестов плана 4 (`AIUnit*` EditMode) и новые `DetectionReactionMathTests`, `VisionAcquisitionSchedulingPolicyTests`, `CombatReactionPolicyTests`;
- PlayMode: `AIUnit*` 26/26, `CombatReactionTimingPlayModeTests` 3/3; ранее проверенные `VisionPerceptionTests`, `SoundReactionPoseTests`, `CoverTargetabilityTests`, `GroupFormationPlayModeTests`, `SquadMoveTests`, `RoutePlanHoldTests` зелёные;
- существующие PlayMode-наборы `SquadCombatTests`, `WeaponEngagementPosePlayModeTests`, `FastMoveReadyPlayModeTests` дают те же падения, что и baseline до изменений (не регрессии).

Осталось до полной приёмки плана:

- [ ] development-only trace `T0…T7`, счётчики Detail-ожидания/selection/G6/discipline wake и записанный baseline по сценариям 1v1 / 10v10 / 20v20;
- [ ] ручные станции R1–R9 в `AIUnitAcceptance` + HUD с Q, cue, SelectedTarget, CombatIntent, RoE, G6, AimProgress и причиной задержки; ручная приёмка в игре выполнена 2026-12-11 без отдельной сцены (см. §28.1);
- [ ] Profiler/benchmark до/после: p95 frame time, GC Alloc, отсутствие Detail starvation и роста physics-запросов;
- [ ] полный прогон всех PlayMode-классов, включая длительный `FacingBoneMatrixDiagnosticsTests`;
- [ ] разобрать известные baseline-падения `SquadCombatTests` (3), `WeaponEngagementPosePlayModeTests` (4), `FastMoveReadyPlayModeTests` (2–3) либо зафиксировать их как принятый долг;
- [ ] опционально: отдельная сцена `AIUnitAutotestArena` и PlayMode-тесты cover/zone (сейчас EditMode + существующая `TestArena` + `AIUnitPlayModeTestKit`);
- [ ] финальная очистка комментариев/ожиданий после приёмки и подтверждение, что второго боевого пайплайна нет.

### 28.1. Ручная приёмка и фикс фризов 2026-12-11

Пользователь провёл ручную приёмку в SampleScene в Editor. Функционально приёмка пройдена; единственное замечание — частые фризы на несколько секунд.

Найдено и исправлено:

- `MCPForUnity.AutoStartOnLoad=1`, при этом локальный HTTP-сервер не запускался: старт Editor/domain reload проходил через таймаут и писал ошибки со `StackTrace`. Auto-start выключен в EditorPrefs; сам пакет MCP не удалён;
- в PlayerPrefs был включён консольный `MovementTrace.Enabled=1`: маршрутные события писали `Debug.Log` в Console на каждое событие. Это старая диагностика, не игровая логика; консольный вывод ограничен бюджетом (файловый лог не затронут);
- `AICommandOwnershipGuard` в Editor/Development Build строил `StackTrace` на каждый выстрел, nav-приказ и rebuild восприятия. Диагностика переведена в opt-in (`CallStackDiagnosticsEnabled`, по умолчанию выключена);
- Watch-планирование больше не сканирует 360° на 5 Гц при любом противнике в радиусе: короткий Watch 0.2 с остаётся для противника в coarse-FOV, вне конуса используется обычный Discovery-интервал.

Статус проверки: полная сборка `_Scripts` через Roslyn (1093 файла) — 0 ошибок; точечные Unity-тесты (`VisionAcquisitionSchedulingPolicyTests`, `DetectionReactionMathTests`, `CombatReactionPolicyTests`, `CombatReactionTimingPlayModeTests`) зелёные; замеры 1v1/10v10 — §28.3. Полный PlayMode и `FacingBoneMatrixDiagnosticsTests` по решению пользователя не запускаются; тяжёлые наборы остаются принятым долгом.

### 28.2. Уточнение реакции, прицеливания и серий 2026-12-11

Мгновенное первичное распознавание при Q ≥ 0,70 заменено коротким человеческим интервалом. При Attention = 1 время непрерывного наблюдения нового контакта: Q ≥ 0,70 — 0,18 с; Q = 0,55 — 0,32 с; Q = 0,40 — 0,60 с; Q = 0,30 — 1,00 с; чуть выше порога Q = 0,25 — до 1,40 с. Attention сокращает интервал, но не ниже 0,12 с. Повторное появление цели с `HasDetectionHistory` остаётся мгновенным.

Пока новый наблюдаемый контакт находится в `Detecting`, `UnitVision` удерживает Detail/Combat-планирование: незавершённое распознавание не должно попадать в медленный LOD и зависеть от случайной паузы сканирования.

Паузы между сериями LMG/Heavy увеличены: Close 0,25–0,55 с; Near 0,30–0,65 с; Mid 0,40–0,80 с; Far 0,55–1,00 с; VeryFar 0,75–1,25 с. Явный Full Auto удлиняет серию до применения лимита прогнозируемого смещения отдачи, поэтому больше не обходит этот лимит.

В горячих путях убраны лишние операции: baked-прицеливание не фильтрует модули и не рассчитывает fallback-кривые; проверка ствола повторно не строит контекст видимой цели; `UnitWeaponFireController` кэширует `DetectionProcessor` и `UnitAIController` вместо `TryGetComponent` при построении контекста выстрела.

Обновлены соответствующие EditMode/PlayMode-ожидания. `git diff --check` прошёл; отдельная сборка недоступна без `dotnet`/`csc`/`msbuild`, а повторный запуск Unity-тестов и Profiler/benchmark после этой настройки ещё не выполнялись.

### 28.3. Замер реакции 1v1 / 10v10 2026-12-12

Сцена: `TestArena`, PlayMode, batchmode. Дистанция 20 м, M4, оружие в HipFire, юниты обездвижены, LOD принудительно боевой, у каждого стрелка назначен свой приоритетный противник. T0 — первый кадр после спавна. Три прогона на сценарий. Результаты: `WorkingFiles/ReactionMeasurement/reaction_measurement_*_run*.json`.

| Метрика от T0 | 1v1 (3 прогона) | 10v10 (30 строк, 3 прогона) |
|---|---|---|
| Detected | 0.396–0.438, медиана 0.438 | 0.473–0.747, медиана 0.633 |
| G6 Aim/Fire | 0.501 | 0.473–0.850, медиана 0.654 |
| Поза Aiming | 0.547–0.589, медиана 0.589 | 0.484–0.873, медиана 0.633 |
| Первый выстрел | 0.641–0.647, медиана 0.641 | 0.484–1.269, медиана 0.841 |
| Detected → выстрел | 0.203–0.250, медиана 0.203 | 0–0.788, медиана 0.101 |

В 10v10 первый выстрел в бою: 0.484 / 0.488 / 0.488 с по прогонам; выстрелили 10/10 юнитов в каждом прогоне. Выбор цели в группе перекрёстный (15/30 строк стреляли не по «своему» противнику) — это реальное поведение фокусировки/гистерезиса, а не ошибка замера.

Проверки после изменения: EditMode `VisionAcquisitionSchedulingPolicyTests|DetectionReactionMathTests|CombatReactionPolicyTests` — 38/38; PlayMode `CombatReactionTimingPlayModeTests` — 3/3; `CombatReactionMeasurementPlayModeTests` — 2/2 в каждом из трёх прогонов. Полный PlayMode и `FacingBoneMatrixDiagnosticsTests` не запускались по решению пользователя.
