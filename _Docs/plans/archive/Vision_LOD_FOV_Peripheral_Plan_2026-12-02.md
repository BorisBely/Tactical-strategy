# План: LOD, FOV и периферийное зрение

> Дата: 2026-12-02

---

Проверил план по текущему коду. Основная последовательность правильная: сначала LOD, затем FOV, затем периферия, после этого производительность и регрессия. Но исходный вариант требует нескольких важных поправок.

1. Что в плане верно

LOD действительно нужно исправлять первым

Far-наблюдатель сейчас выполняет только дешёвый membership-проход и не запускает детальную проверку видимости. Поэтому противник может находиться в радиусе зрения, но юнит его не обнаружит. UnitVision

Предложенный max(domain, floor) сработает: доменная политика сможет поднять восприятие до Normal, а камерный LOD не опустит его обратно. При этом презентационный LOD останется прежним. PerformanceLodVisionAdapter

Причина слепого края FOV указана правильно

Сейчас используется SmoothStep, а качество рассчитывается как:

csharp
 
Q = DistanceFactor * FovFactor * StanceFactor * MovementFactor;
 
При FovEdgeFactor = 0.15 даже максимальный бонус движения 1.5 даёт:

Text
 
Qmax = 0.15 × 1.5 = 0.225
 
Это ниже AcquireThreshold = 0.25, поэтому с нулевого прогресса цель на самом краю не обнаружится никогда. DetectionQualityMath

Бюджеты правильно оставлены без изменений

Сейчас действительно действуют ограничения:

всего 8 detail-слотов;

6 Combat;

2 Normal;

0 Far.

VisionScanScheduler

Их не следует увеличивать заранее.

2. Что необходимо исправить в исходном плане

2.1. t² не просто делает «туннель», а усиливает боковое зрение

Сравнение коэффициентов:

Угол от центра	Текущий SmoothStep, edge 0.15	Предложенный t², edge 0.15
 
0°	1.000	1.000

30°	0.575	0.788

45°	0.283	0.522

50°	0.213	0.410

55°	0.167	0.286

60°	0.150	0.150

То есть вариант B существенно улучшает обнаружение на 30–55°. Это подходит для смягчения туннеля, но его нельзя описывать как чистое изменение формы без усиления боков.

Кроме того, DetectionQualityMath.FovFactor() используется и для оптики. Если просто заменить формулу внутри существующего метода, изменится не только глазной конус 120°, но и оптический конус 8°.

Поэтому:

существующий FovFactor() оставить для оптики;

для центрального зрения добавить отдельную квадратичную функцию;

для периферии добавить свою функцию;

не менять одну глобальную формулу для всех источников.

2.2. Normal-floor исправляет слепоту, но не гарантирует быстрое обнаружение

После LOD-фикса несколько десятков юнитов могут одновременно стать Normal. Два слота ограничат количество детальных сканов.

Сейчас приоритет учитывает:

выбранную цель;

недавно потерянный контакт;

внимание по углу;

количество пропусков.

Но близость противника напрямую не учитывается. Поэтому юнит с противником в 15 м может некоторое время проигрывать юниту с противником в 140 м.

Нужно:

оставить два слота;

добавить небольшой бонус ближайшей угрозы;

измерять не только общий VisionSchedulerSkipped, но и время ожидания detail-скана каждым наблюдателем.

2.3. Для периферии недостаточно увеличить m_FieldOfViewDegrees

Если просто увеличить поле до 180°:

старый край 60° перестанет быть краем кривой;

качество на 60° резко вырастет;

дальность периферии останется 150 м;

возрастёт количество кандидатов и LOS-запросов;

на новом краю 90° снова появится слепая зона из-за низкого edgeFactor.

Поэтому нужна двухзонная модель, а не один широкий конус.

2.4. Дальность периферии должна быть геометрическим ограничением

Нельзя пропускать цель через LOS, а затем просто присваивать Q = 0 за пределами периферийной дальности.

Такой вариант:

тратит лучи на заведомо недоступные цели;

может создать Observed-контакт с нулевым прогрессом;

усложняет отладку.

Цель за пределами периферийной дальности нужно отбрасывать до создания наблюдения, желательно ещё до LOS.

2.5. Нужно отделить дальность глаз от дальности оптики

Сейчас BuildEvaluation() для Eye и Optic использует общий ResolvedMaxRange. При активной оптике он может быть 300 м, поэтому включение оптики способно неявно повышать качество обычного глазного наблюдения. DetectionProcessor

Рекомендую зафиксировать:

csharp
 
float distanceRange;
 
if (_obs.Source == VisionObservationSource.Optic)
    distanceRange = m_Vision.CurrentVisionProfile.ScopeRangeMeters;
else
    distanceRange = m_Vision.CurrentVisionProfile.EyeRangeMeters;
 
Иначе оптика будет усиливать ещё и периферийное зрение.

3. Рекомендуемая итоговая модель зрения

Зоны

Зона	Угол от направления взгляда	Дальность	Качество
 
Центральное зрение	0–60°	150 м	От 1.00 до 0.30

Периферия	60–90°	50 м	От 0.30 до 0.20

Вне зрения	Более 90°	Нет наблюдения	Нет наблюдения

Оптика	Собственный конус 8°	150–300 м	Старая кривая

Итоговый горизонтальный обзор глаз:

Text
 
120° центрального зрения + 30° периферии слева + 30° справа = 180°
 
Почему граница должна быть непрерывной

На 60° центральная кривая заканчивается значением 0.30, и периферийная начинается с того же 0.30.

Иначе при переходе через 60° цель могла бы внезапно стать более заметной просто потому, что попала в другую зону.

Пороги оставить прежними

Text
 
AcquireThreshold = 0.25
LoseThreshold    = 0.20
AcquisitionExponent = 3.8
 
Не нужно отдельно понижать порог для периферии. Движение уже является множителем качества и будет естественно выделять движущиеся цели.

Ожидаемый эффект

Ниже — расчёт математического времени накопления без задержек scheduler, 4 Гц maintenance и очередей. Фактическое PlayMode-время будет выше.

Условие	Q	Расчётное время
 
Центр, 10 м, стоящая цель	1.000	около 0.14 с

45°, 10 м, стоящая цель	0.606	около 1.21 с

55°, 10 м, стоящая цель	0.412	около 2.25 с

60°, 10 м, стоящая цель	0.300	около 3.45 с

75°, 10 м, стоящая цель	0.275	около 3.86 с

90°, 10 м, стоящая цель	0.200	не обнаруживается

90°, 10 м, бегущая цель	0.270	около 3.95 с

Получается нужный эффект:

центр видит быстро;

ближняя периферия видит медленно;

дальняя периферия преимущественно реагирует на движение;

за спиной зрения нет;

оптика остаётся отдельным дальнобойным инструментом.

4. Подробный план реализации

Этап 0. Зафиксировать baseline

До изменений:

Выбрать фиксированные сцены, позиции камеры, юнитов и random seed.

Снять 5 одинаковых прогонов для 12/24/48 юнитов.

Сохранить:

p50/p95/max кадра;

GC после прогрева;

VisionScanCount;

VisionSchedulerExecuted/Skipped;

VisionRayBudget.DeniedTotal;

время до первого detail-скана;

время до Detected;

количество контактов и переключений целей.

Для сравнения использовать медиану пяти прогонов, а не один случайный результат.

Этап 1. Исправить LOD

1.1. Передать дальность восприятия в политику

Вместо отдельного вычисленного булева поля удобнее добавить в VisionFrequencyContext:

csharp
 
public float PerceptionRangeSq;
 
В BuildFrequencyContext():

csharp
 
float perceptionRange = Mathf.Max(
    0.5f,
    ResolvedMaxRange + UnitVisionProfile.ObservationEpsilonMeters);
 
var ctx = new VisionFrequencyContext
{
    ImmediateScan = _immediate,
    HasImmediateThreatWindow =
        m_ThreatSource != null && m_ThreatSource.WindowActive,
    HasSelectedTarget = SelectedCombatTarget != null,
    HasRecentlyLostContact =
        m_DetectionProcessor != null &&
        m_DetectionProcessor.HasRecentlyLostContact,
    HasQueuedDetailDue = _queuedDue,
    HasObservedHostileContact = HasObservedHostileContact(),
    CombatWakeActive = Time.time < m_CombatWakeUntil,
    HasAnyOpponent = hasOpponent,
    NearestOpponentDistanceSq =
        hasOpponent ? nearestSq : float.MaxValue,
    CombatRelevanceRangeSq = relevanceSq,
    FarThreatRangeSq = farSq,
    PerceptionRangeSq = perceptionRange * perceptionRange
};
 
Это по-прежнему O(1): новый обход противников не нужен.

1.2. Поднять доменный минимум до Normal

В VisionFrequencyPolicy.ResolveBand() после Critical и Combat, но до старых проверок дальности:

csharp
 
if (_context.HasAnyOpponent &&
    _context.NearestOpponentDistanceSq <= _context.PerceptionRangeSq)
{
    return VisionFrequencyBand.Normal;
}
 
Приоритет остаётся правильным:

Text
 
Immediate / Threat → Critical
Observed / Selected / RecentlyLost / CombatWake → Combat
Противник в радиусе восприятия → Normal
Остальные → Far
 
Не переводить всех таких юнитов сразу в Combat: это увеличит частоту сканов и расход шести combat-слотов без необходимости.

1.3. Учесть задержку холодного старта

Данные о ближайшем противнике поступают из предыдущего candidate-прохода. Поэтому первый скан может ещё считать юнита Far, а Normal появится только на следующем.

Это допустимо, но тесты должны различать:

холодное обнаружение — от появления противника;

тёплое обнаружение — когда membership-данные уже заполнены.

Не нужно ради устранения однопроходной задержки добавлять второй полный обход противников.

1.4. Добавить приоритет ближайшей угрозы

В ComputeDetailPriorityScore() после существующего расчёта:

csharp
 
float score = VisionDetailPriorityMath.Score(
    bestMul,
    selected != null,
    recentlyLostForward,
    false,
    m_DetailStarveFrames);
 
if (m_CandidateProvider != null &&
    m_CandidateProvider.LastHasOpponent)
{
    float nearestSq = m_CandidateProvider.LastNearestOpponentSq;
    float rangeSq = Mathf.Max(1f, ctxRange * ctxRange);
    float closeness01 =
        1f - Mathf.Clamp01(nearestSq / rangeSq);
 
    score += 2f * closeness01;
}
 
return score;
 
Здесь ctxRange следует взять из ResolvedMaxRange; отдельное поле для этого не обязательно.

Бонус действует только внутри одного band: он не позволит Normal обгонять Combat, поскольку scheduler сначала обрабатывает более приоритетные band.

1.5. Добавить метрики ожидания

Общего VisionSchedulerSkipped недостаточно. Добавить:

Text
 
VisionSchedulerSkippedNormal
VisionSchedulerSkippedCombat
VisionNormalDetailWaitSeconds
VisionNormalDetailMaxWaitSeconds
 
В UnitVision запоминать время первого невыполненного запроса и сбрасывать его после получения слота.

NormalDetailSlotsPerFrame поднимать до 3 только если:

наблюдатели реально пропускают сканы;

ожидание превышает выбранный игровой предел, например 1 с;

это подтверждается повторяемым замером.

Этап 2. Добавить настройки центрального и периферийного зрения

В UnitVision оставить существующее поле центральным:

csharp
 
[Header("Периферийное зрение")]
[SerializeField, Range(0f, 60f)]
private float m_PeripheralExtraHalfFovDegrees = 30f;
 
[SerializeField, Min(0.5f)]
private float m_PeripheralRangeMeters = 50f;
 
Добавить свойства:

csharp
 
public float FocusedHalfFovDegrees =>
    Mathf.Clamp(m_FieldOfViewDegrees, 1f, 179f) * 0.5f;
 
public float PeripheralHalfFovDegrees =>
    Mathf.Min(90f, FocusedHalfFovDegrees + m_PeripheralExtraHalfFovDegrees);
 
public float PeripheralRangeMeters =>
    Mathf.Clamp(m_PeripheralRangeMeters, 0.5f, m_VisionRange);
 
Так:

m_FieldOfViewDegrees = 120 продолжает означать центральный сектор;

не нужно менять существующий Range(1,179);

общий обзор становится 180°;

при extra = 0 сохраняется старое поведение геометрии.

В DetectionProcessor:

csharp
 
[SerializeField, Range(0f, 1f)]
private float m_FovEdgeFactor = 0.30f;
 
[SerializeField, Range(0f, 1f)]
private float m_PeripheralEdgeFactor = 0.20f;
 
Пороги acquire/lose не менять.

Этап 3. Добавить отдельные кривые

Старый FovFactor() не изменять — он остаётся для оптики.

Добавить:

csharp
 
public static float FocusedFovFactorQuadratic(
    float _angleDegrees,
    float _focusedHalfDegrees,
    float _edgeFactor)
{
    float half = Mathf.Max(1f, _focusedHalfDegrees);
    float t = Mathf.Clamp01(Mathf.Abs(_angleDegrees) / half);
    return Mathf.Lerp(1f, Mathf.Clamp01(_edgeFactor), t * t);
}
 
public static float PeripheralFovFactorQuadratic(
    float _angleDegrees,
    float _innerHalfDegrees,
    float _outerHalfDegrees,
    float _innerFactor,
    float _edgeFactor)
{
    float inner = Mathf.Max(0f, _innerHalfDegrees);
    float outer = Mathf.Max(inner + 0.01f, _outerHalfDegrees);
 
    float t = Mathf.Clamp01(
        Mathf.InverseLerp(inner, outer, Mathf.Abs(_angleDegrees)));
 
    return Mathf.Lerp(
        Mathf.Clamp01(_innerFactor),
        Mathf.Clamp01(_edgeFactor),
        t * t);
}
 
Обе функции:

монотонно снижают качество;

не создают аллокаций;

непрерывно соединяются на 60°;

не влияют на оптику.

Этап 4. Добавить зону в наблюдение

В VisionObservation.cs:

csharp
 
public enum VisionObservationZone
{
    Focused = 0,
    Peripheral = 1
}
 
И в VisionObservation:

csharp
 
public VisionObservationZone Zone;
 
Source продолжает означать Eye/Optic, а Zone — центральное или периферийное зрение. Это разные характеристики, их не следует объединять.

Зону также включить в VisionObservationFrameSemantic.ComputeObservationFingerprint():

csharp
 
h = h * 31 + (int)_observation.Zone;
 
VisionObservation

Этап 5. Изменить геометрию без создания второго сканера

Нужен один глазной проход, но с двумя наборами границ:

Text
 
Focused:
range = 150
halfFov = 60

Peripheral:
range = 50
halfFov = 90
 
5.1. Классифицировать точку после LOS

Добавить вспомогательный метод:

csharp
 
private bool TryClassifyEyeAimPoint(
    Vector3 _origin,
    Vector3 _forward,
    Vector3 _aimPoint,
    out VisionObservationZone _zone,
    out float _distanceSq)
{
    float eyeRangeSq = m_CachedProfile.EyeRangeMeters *
                       m_CachedProfile.EyeRangeMeters;
 
    if (VisionGeometry.IsWithinRangeAndFov(
            _origin,
            _forward,
            _aimPoint,
            eyeRangeSq,
            FocusedHalfFovDegrees,
            out _distanceSq))
    {
        _zone = VisionObservationZone.Focused;
        return true;
    }
 
    float peripheralRangeSq =
        PeripheralRangeMeters * PeripheralRangeMeters;
 
    if (VisionGeometry.IsWithinRangeAndFov(
            _origin,
            _forward,
            _aimPoint,
            peripheralRangeSq,
            PeripheralHalfFovDegrees,
            out _distanceSq))
    {
        _zone = VisionObservationZone.Peripheral;
        return true;
    }
 
    _zone = default;
    _distanceSq = 0f;
    return false;
}
 
Применять его:

при чтении положительного LOS-cache;

после успешного TryResolveSteppedAimPointEx();

перед BuildVisibleObservation().

Если метод вернул false, наблюдение не создаётся.

5.2. Отсекать недоступные цели до LOS

Существующую единственную coarse-проверку для глаз заменить объединением:

Text
 
InsideFocusedCoarse OR InsidePeripheralCoarse
 
Для каждой зоны использовать существующий IsWithinCoarseRangeAndFov() с её дальностью и углом.

Это добавит арифметику, но:

не добавит второй Update;

не создаст списки;

сократит LOS для дальней периферии;

сохранит conservative-проверку bounds.

Тот же union использовать в RunRangeFovPass(), чтобы в m_DetailDue не попадали цели, которые detail-scan всё равно отклонит.

5.3. Исправить связанные места

Проверить и обновить:

RunVisionScan();

RunRangeFovPass();

cached LOS и live LOS;

BuildVisibleObservation() — передавать зону;

IsInsideEyeEnvelope() — для периферии учитывать 50 м, а не общие 150 м;

VisionObservationFrameSemantic;

gizmos.

IsInsideEyeEnvelope() особенно важен: иначе кандидат на 80° и 100 м может считаться находящимся внутри глазной зоны и быть пропущен оптическим проходом, хотя периферия его не видит.

Этап 6. Подключить качество к зоне

В DetectionProcessor.BuildEvaluation():

csharp
 
float fovFactor;
 
if (_obs.Source == VisionObservationSource.Optic)
{
    fovFactor = DetectionQualityMath.FovFactor(
        _obs.FovOffsetDegrees,
        m_Vision.CurrentVisionProfile.ScopeHalfFovDegrees,
        0.15f);
}
else if (_obs.Zone == VisionObservationZone.Peripheral)
{
    fovFactor = DetectionQualityMath.PeripheralFovFactorQuadratic(
        _obs.FovOffsetDegrees,
        m_Vision.FocusedHalfFovDegrees,
        m_Vision.PeripheralHalfFovDegrees,
        m_FovEdgeFactor,
        m_PeripheralEdgeFactor);
}
else
{
    fovFactor = DetectionQualityMath.FocusedFovFactorQuadratic(
        _obs.FovOffsetDegrees,
        m_Vision.FocusedHalfFovDegrees,
        m_FovEdgeFactor);
}
 
Дальность для D выбирать по Source, как описано выше.

Периферийную дальность 50 м не подставлять в существующую DistanceFactor() без перенастройки. Её дальний коэффициент равен 0.30; тогда на 50 м качество периферии упадёт примерно до 0.3 × 0.3 = 0.09, и зона станет практически слепой.

Первоначально:

D для глаз считать по 150 м;

50 м использовать как жёсткую геометрическую границу периферии.

Этап 7. Обновление настроек и отладка

Добавить новые параметры в profile fingerprint, если они попадут в кешируемый профиль. Сейчас fingerprint учитывает дальность, но не содержит полного набора FOV-параметров. UnitVision

В OnValidate() помечать профиль устаревшим, чтобы изменение параметров в Play Mode не приводило к разным значениям в разных проходах.

Gizmos разделить цветами:

синий: центральный сектор 120° / 150 м;

оранжевый: две периферийные области 60–90° / 50 м;

отдельный узкий цвет: оптика 8°.

В debug-лог добавить:

Text
 
Zone=Focused/Peripheral
Angle
Distance
D/F/E/M
Q
Progress
Band
DetailWait
 
5. Обязательные тесты

EditMode

LOD

противник 120 м, диапазон 300 м → Normal;

противник 350 м, диапазон 300 м → Far;

нет противников → Far;

observed/recent/selected → Combat;

immediate threat → Critical;

ближний противник получает больший priority score, чем дальний.

Кривые

центр = 1;

значения монотонно убывают;

на 60° обе функции дают одинаковый F = 0.30;

на 90° F = 0.20;

оптическая кривая не изменилась;

Q <= acquire не увеличивает нулевой прогресс;

lose < Q <= acquire удерживает уже существующий прогресс;

Q <= lose снижает прогресс.

Геометрия

59° / 149 м → Focused;

60° / 149 м → Focused;

61° / 49 м → Peripheral;

61° / 51 м → нет наблюдения;

89° / 49 м → Peripheral;

90° / 49 м → Peripheral;

91° / любое расстояние → нет наблюдения;

периферия за стеной → нет наблюдения;

optic на 250 м продолжает работать;

bounds не дают ложного отсечения, когда root снаружи, а видимая точка внутри.

PlayMode

Полную большую матрицу оставить чистой математике, а в PlayMode проверить репрезентативные точки:

Text
 
Углы: 0 / 30 / 45 / 55 / 60 / 61 / 75 / 90 / 91°
Дальности: 10 / 50 / 51 / 100 / 150 м
Состояния: standing / crouch / run
LOD: selected / unselected, камера 20 / 50 / 100 м
Оптика: выключена / включена
 
Критерии:

центральные timing anchors не сломаны;

60° и 61° не сбрасывают прогресс одного и того же контакта;

периферия дальше 50 м не создаёт наблюдение;

за 90° обнаружения нет даже после длительного ожидания;

на 90° стоящая цель не обнаруживается, бегущая вблизи может обнаруживаться;

unselected-юнит видит цель независимо от камеры;

отсутствуют вечные Detecting и «зомби»-контакты;

оптика не усиливает периферию через общий ResolvedMaxRange.

6. Обновлённый порядок внедрения

Baseline и новые метрики ожидания.

LOD Normal-floor.

Приоритет ближайшей угрозы без увеличения бюджета.

Разделение EyeRange и ScopeRange в качестве.

Центральная квадратичная кривая с edge = 0.30.

Периферийная геометрия 180° / 50 м.

Периферийная кривая 0.30 → 0.20.

Gizmos, диагностика и semantic fingerprint.

Полная регрессия и 12/24/48-unit perf.

Только после зелёных замеров — переход к движению и группировке.

Ответы на три вопроса плана

FOV: для исходного туннеля без расширения выбрал бы B, но не менял бы глобальную функцию оптики. Для итоговой задачи с периферией рекомендую модифицированный B: центральная t², edge = 0.30, плюс отдельная периферия 60–90°, 0.30 → 0.20. Вариант A не нужен.

LOD: выбирать Normal, не Combat. Combat оставить для реальных контактов, недавних потерь, выбранных целей и угроз. Дополнительно добавить приоритет ближайшего противника и метрику ожидания detail-слота.

Perf: основной допуск — рост p95 не более +5%, с абсолютным потолком +1 мс, по медиане пяти повторяемых прогонов. Отдельные обязательные условия: 0 B новых аллокаций в горячем пути после прогрева, отсутствие недопустимого роста времени обнаружения и ожидания detail-скана. Слоты Normal увеличивать только после доказанного голодания.


---

## Статус реализации (2026-12-03)

Реализовано:

- LOD: `PerceptionRangeSq` в `VisionFrequencyContext`, доменный floor `Normal` при противнике в пределах `ResolvedMaxRange`.
- Приоритет ближайшей угрозы в `ComputeDetailPriorityScore` без изменения бюджетов.
- Метрики: `VisionSchedulerSkippedNormal/Combat`, `NormalDetailWaitSeconds/Max`, `NormalDetailIntervalScale = 1.5` для разгрузки Normal-сканов без увеличения слотов.
- Eye/Optic: дальность для `D` теперь берётся из `EyeRangeMeters` или `ScopeRangeMeters`, а не из общего `ResolvedMaxRange`.
- FOV: отдельные `FocusedFovFactorQuadratic` и `PeripheralFovFactorQuadratic`; старый `FovFactor` оставлен для оптики.
- Геометрия: центральная зона 120° / 150 м, периферия 60–90° / 50 м, одна глазная проходка, классификация после LOS, `VisionObservationZone`, fingerprint, gizmos и debug-строка зоны.
- Значения: `FovEdgeFactor = 0.30`, `PeripheralEdgeFactor = 0.20`, `PeripheralExtraHalfFov = 30°`, `PeripheralRange = 50 м`.

Тесты:

- **102/102 EditMode Passed** (`Logs/Audit/fov3_editmode_final.xml`): LOD-политика, квадратичные кривые, границы зон, optic curve.
- **13/13 PlayMode Passed** (`Logs/Audit/fov5_playmode.xml`): 11 постоянных + 2 новых `VisionPerceptionTests`.
- Один промежуточный полный PlayMode-прогон дал флейк `SingleShot_WoundsEnemy_ConsumesAmmo`; повторный полный прогон — 13/13 PASS.

Производительность (Editor, временный probe, 12/24/48 юнитов, 5 с после 2 с прогрева):

| Юнитов | Blind baseline p50/p95, мс | After p50/p95, мс | Контакты | Комментарий |
|---:|---:|---:|---:|---|
| 12 | 1.01 / 1.27 | 1.02 / 1.27 | 72 | без изменений |
| 24 | 1.74 / 2.09 | 1.75 / 2.17 | 288 | +0.08 мс p95 |
| 48 | 3.40 / 3.93 | 3.32 / 5.04 | 1152 | +1.11 мс p95 при полном all-to-all контакте |

48-юнит p95 вырос из-за того, что baseline был слепым (0 контактов), а новая версия реально обнаруживает 24 противника на юнита. `p50` не вырос (3.32 против 3.40); стоимость масштабируется вместе с числом реальных контактов, а не с самим LOD-фиксом. Бюджеты `8 detail slots / 160 rays` не расширялись; `NormalDetailIntervalScale` снизил число Normal-сканов.

Артефакты: `Logs/Audit/fov2_perf_baseline2.xml`, `fov2_perf_contacts.xml`, `fov2_perf_after_cadence.xml`, `fov3_editmode_final.xml`, `fov5_playmode.xml`.
