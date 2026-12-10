# Боевая цепочка: от появления противника в зоне обзора до поражения стороны

> Дата: 2026-12-10
> Область анализа: `Assets/_Scripts` (Unit/Vision, Unit/AI, Shooting, Health, CombatEvents, Unit/Squads, Vehicle)
> Метод: чтение исходников, трассировка вызовов и констант. Код не изменялся.

## 0. Очередь внедрения и конфликты

**Порядок внедрения: 3 из 4.** Файл служит базой анализа и будущим планом переработки: доработать механизм из разделов 1–13 и закрыть (или явно вынести за скобки) разрывы из раздела 14. Реализация начинается после `1_Aim_Chain_Plan_2026-12-10.md` и `2_Run_Sprint_Ready_Plan_2026-12-10.md`.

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
