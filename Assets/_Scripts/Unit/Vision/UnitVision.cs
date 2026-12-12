using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Periodic vision detection orchestrator: cheap range/FOV → optional LOS/hit-zones → <see cref="VisionObservation"/> frame → Perception.
/// One sensor, sources InfantryEye / Passenger / Turret: eye 150 m / 120° and optic 150–300 m / 8°. One knowledge frame.
/// G8 LOD only changes when expensive work runs. Does not choose combat targets.
/// TargetSelector reacts to Perception frames independently.
///
/// Responsibility map:
/// - Scan scheduling / immediate rescan → UnitVision
/// - Candidate collection → VisionCandidateProvider
/// - Distance / FOV → VisionGeometry
/// - LOS / aim samples → VisibilityChecker
/// - Observation origin → UnitObservationSource
/// - Build VisionObservation → UnitVision evaluator
/// - Perception update → UnitPerception.ApplyVisionFrame
/// - Target selection → TargetSelector (not called from here)
/// - Engageable checks → TargetEngageability
/// - Facing / bore / gizmos → temporary UnitVision (not Combat AI)
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UnitTeam))]
[RequireComponent(typeof(UnitObservationSource))]
[RequireComponent(typeof(UnitPerception))]
public sealed class UnitVision : MonoBehaviour
{
	#region Constants
	private const int c_RaycastHitBuffer = 16;
	private const int c_MaxScopeLosPerScan = 6;
	#endregion

	#region Private Fields
	[SerializeField] private UnitVisionRegistry m_Registry;
	[SerializeField] private ShootingRangeTargetRegistry m_RangeTargetRegistry;
	[SerializeField] private UnitTeam m_Team;
	[Tooltip("Legacy fallback. Зрение и прицел используют UnitBodyHitZone; если пусто — ищутся хитбоксы на дочерних объектах.")]
	[SerializeField] private Collider m_BodyCollider;
	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitCombatStats m_CombatStats;
	[SerializeField] private UnitObservationSource m_ObservationSource;
	[SerializeField] private UnitPerception m_Perception;
	[SerializeField] private TargetSelector m_TargetSelector;

	[Header("Зрение")]
	[SerializeField, Min(0.5f)] private float m_VisionRange = 150f;
	[SerializeField, Range(1f, 179f)] private float m_FieldOfViewDegrees = UnitVisionProfile.BaseFovDegrees;
	[Header("Peripheral vision")]
	[SerializeField, Range(0f, 60f)] private float m_PeripheralExtraHalfFovDegrees = 30f;
	[SerializeField, Min(0.5f)] private float m_PeripheralRangeMeters = 50f;
	[SerializeField, Min(0f)] private float m_EyeHeight = 1.6f;

	[Header("Опрос")]
	[SerializeField, Min(0.02f)] private float m_ScanIntervalMin = 0.25f;
	[SerializeField, Min(0.02f)] private float m_ScanIntervalMax = 0.45f;
	[Tooltip("При повороте прицела сильнее этого угла (град.) — внеочередной скан.")]
	[SerializeField, Range(0.5f, 15f)] private float m_ImmediateRescanAngleDegrees = 2.5f;

	[Header("G8 LOD / cheap-before-expensive")]
	[SerializeField, Range(0f, 20f)] private float m_CoarseFovPadDegrees = 8f;
	[SerializeField, Min(0f)] private float m_CoarseRangePadMeters = 4f;
	[Tooltip("Fixed coarse Watch cadence while an opponent is inside perception range. No random interval roll.")]
	[SerializeField, Range(0.15f, 0.30f)] private float m_AcquisitionWatchIntervalSeconds =
		VisionAcquisitionSchedulingPolicy.DefaultWatchIntervalSeconds;
	[SerializeField, Min(0.05f)] private float m_DiscoverIntervalSeconds = 0.5f;
	[SerializeField, Min(0.05f)] private float m_MembershipIntervalSeconds = 1.5f;
	[SerializeField, Min(0.02f)] private float m_LosCacheTtlSeconds = 0.3f;
	[SerializeField, Min(0.01f)] private float m_LosCacheMoveEpsilonMeters = 0.35f;

	[Header("Физика")]
	[SerializeField] private LayerMask m_LayerMask = ~0;
	[SerializeField] private QueryTriggerInteraction m_QueryTriggerInteraction = QueryTriggerInteraction.Ignore;

	[Header("Ось конуса (FOV)")]
	[Tooltip("Если задано — горизонтальная ось «куда смотрит» для проверки угла цели (иначе торс humanoid или корень).")]
	[SerializeField] private Transform m_ViewForwardOverride;
	[Tooltip("Брать горизонталь с UpperChest/Chest/Spine. У части ригов ось кости ≠ «вперёд» юнита — при странном секторе выключите или задайте View Forward Override.")]
	[SerializeField] private bool m_UseHumanoidTorsoForward = false;
	[Tooltip("Сглаживание направления конуса и проверки FOV (сек): торс дёргается от анимации каждый кадр без этого.")]
	[SerializeField, Min(0f)] private float m_VisionForwardSmoothTime = 0.07f;
	[Tooltip("PERF-FIX.0: минимальный поворот прицела/оси (град.) для пересчёта сглаженного forward.")]
	[SerializeField, Range(0.05f, 5f)] private float m_SmoothForwardMinAngleDegrees = 0.25f;
	[Tooltip("PERF-FIX.0: fallback — пересчитать forward, если с последнего обновления прошло столько секунд.")]
	[SerializeField, Range(0.05f, 2f)] private float m_SmoothForwardMaxStaleSeconds = 0.35f;
	[Tooltip("PERF-FIX.0: пересчитать при повороте корня юнита сильнее этого угла (град.).")]
	[SerializeField, Range(0.05f, 5f)] private float m_SmoothForwardRootYawThresholdDegrees = 0.25f;

	[Header("Sight (weapon in high ready)")]
	[Tooltip("Редкий оверрайд на юните. Обычно прицел задаётся на префабе в EquippedWeapon → Sight Pivot.")]
	[SerializeField] private Transform m_SightPivotOverride;
	[Tooltip("Если Override пуст и на EquippedWeapon нет Sight Pivot: искать под визуалом оружия дочерний Transform с этим именем.")]
	[SerializeField] private string m_SightPivotChildName = "";

	[Header("Transition to high ready")]
	[Tooltip("TEMP OFF: when entering high ready, smoothly rotate the root so the barrel points where the unit was looking before the transition.")]
	[SerializeField] private bool m_PreserveBoreForwardDuringReadyTransition = false;
	[SerializeField, Min(0.01f)] private float m_ReadyBoreRootTurnDuration = 0.22f;
	[SerializeField, Range(0f, 120f)] private float m_MaxReadyBoreRootTurnDegrees = 90f;
	[SerializeField, Range(0f, 10f)] private float m_MinReadyBoreRootTurnDegrees = 0.5f;

	[Header("Отладка")]
	[SerializeField] private bool m_DrawVisionGizmos;
	[SerializeField] private Color m_GizmoRayHitColor = new Color(1f, 0.3f, 0.1f, 0.9f);
	[SerializeField] private Color m_GizmoRayMissColor = new Color(0.4f, 0.4f, 0.9f, 0.6f);

	[Tooltip("Scene Gizmos + Game view: направление взгляда юнита (горизонталь оси зрения).")]
	[SerializeField] private bool m_DrawEyeLookDebugRay;
	[SerializeField, Min(0.1f)] private float m_EyeLookDebugRayLength = 5f;
	[SerializeField] private Color m_EyeLookDebugRayColor = new Color(1f, 0.35f, 0.9f, 1f);
	[Tooltip("Log to Console on high‑ready / low‑ready change: root angles, vision axis and sight — for debugging gaze shift.")]
	[SerializeField] private bool m_LogReadyForwardShift;

	private readonly List<UnitVision> m_OpponentBuffer = new List<UnitVision>(128);
	private readonly List<VisionCandidateProvider.Candidate> m_CandidateScratch =
		new List<VisionCandidateProvider.Candidate>(128);
	private readonly List<float> m_SortAngleScratch = new List<float>(128);
	private readonly List<bool> m_SortSelectedScratch = new List<bool>(128);
	private readonly List<bool> m_SortLostScratch = new List<bool>(128);
	private readonly List<VisionObservation> m_ObservationScratch = new List<VisionObservation>(32);
	private readonly List<VisionObservation> m_LastEyeObservations = new List<VisionObservation>(32);
	private readonly HashSet<Transform> m_EyeObservedScratch = new HashSet<Transform>();
	private readonly List<int> m_ScopeIndexScratch = new List<int>(32);
	private UnitBodyHitZone[] m_BodyHitZones = Array.Empty<UnitBodyHitZone>();
	private readonly List<(Vector3 from, Vector3 to, bool hitTarget)> m_DebugRays = new List<(Vector3, Vector3, bool)>(256);

	private RaycastHit[] m_Hits;
	private float m_NextScanTime;
	private float m_NextImmediateRescanAllowedTime;
	private Vector3 m_SmoothedVisionForwardXZ;
	private Vector3 m_LastScanForwardXZ;
	private Vector3 m_ReadyTransitionDesiredBoreForwardXZ;
	private bool m_HasReadyTransitionDesiredBoreForwardXZ;
	private RtsUnitMember m_CachedRtsMember;
	private UnitVehicleSeatPoseController m_CachedSeatPose;
	private VehiclePassengerState m_PassengerState;
	private VehiclePassengerAimController m_PassengerAim;
	private bool m_PassengerReadyHooked;
	private bool m_EquipmentVisionHooked;

	private VisionCandidateProvider m_CandidateProvider;
	private VisibilityChecker m_VisibilityChecker;
	private DetectionProcessor m_DetectionProcessor;
	private readonly VisionScanStats m_ScanStats = new VisionScanStats();
	private readonly VisionLosCache m_LosCache = new VisionLosCache();
	private readonly Dictionary<Transform, float> m_DetailDue = new Dictionary<Transform, float>(32);
	private bool m_HasWatchOpponentInCoarseFov;
	private VisionScanTier m_CurrentScanTier = VisionScanTier.RangeFov;
	private VisionScanTier m_LastLoggedScanTier = (VisionScanTier)(-1);
	private VisionFrequencyBand m_CurrentFrequencyBand = VisionFrequencyBand.Normal;
	private bool m_ForceDetailThisScan;
	private bool m_AwaitingDetailGrant;
	private int m_DetailStarveFrames;
	private float m_PendingDetailRequestTime = -1f;
	private VisionFrequencyBand m_PendingDetailBand = VisionFrequencyBand.Normal;
	private bool m_BypassLosCacheThisScan;
	private float m_LastDetailScanTime = -999f;
	private float m_LastMembershipScanTime = -999f;
	private float m_LastEyeScanTime = -999f;
	private ScopeScanController m_ScopeScan;
	private ResolvedVisionProfile m_CachedProfile;
	private int m_ProfileFingerprint = int.MinValue;
	private const float c_DiagSmoothForwardMinAngleDeg = 0.25f;
	private VisionSmoothForwardUpdatePolicy.State m_SmoothForwardState;
	private VisionProfileRefreshPolicy.State m_ProfileRefreshState;
	private bool m_ForceProfileRefresh;
	private int[] m_ProfileRefreshAttachmentScratch;
	private bool m_ForceSmoothForwardUpdate;
	private UnitNavLocomotionDriver m_CachedNavDriver;
	private NavMeshAgent m_CachedNavAgent;
	private VisionSourceKind m_CurrentVisionSource;
	private bool m_HasPoseOverride;
	private WeaponPoseState m_PoseOverride;
	private WeaponAttachmentDefinition m_OpticOverride;
	private WeaponAttachmentDefinition[] m_OpticOverrideBuffer;
	private ImmediateThreatSource m_ThreatSource;
	private Vector3 m_LastMovementWakePosition;
	private float m_LastMovementWakeTime = -999f;
	private float m_CombatWakeUntil;
	private int m_LastHostileContactCount;
	private bool m_HadImmediateThreatWindow;
	#endregion

	#region Body / Hit Zones
	public Collider BodyCollider => ResolveBodyCollider();

	public IReadOnlyList<UnitBodyHitZone> BodyHitZones => m_BodyHitZones;

	public UnitBodyHitZone[] GetBodyHitZonesArray() => m_BodyHitZones;

	private Transform SelectedCombatTarget =>
		m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;

	public VisionScanStats ScanStats => m_ScanStats;
	public string DebugLastLosBlocker => m_VisibilityChecker != null ? m_VisibilityChecker.LastLosBlocker : null;
	public VisibilityChecker.CheapExposureSample DebugLastCheapExposure =>
		m_VisibilityChecker != null ? m_VisibilityChecker.LastCheapExposure : default;
	public VisionScanTier CurrentScanTier => m_CurrentScanTier;
	public VisionFrequencyBand CurrentFrequencyBand => m_CurrentFrequencyBand;
	public float VisionRange => m_VisionRange;
	public float ResolvedMaxRange => m_CachedProfile.MaxRangeMeters > 0.5f
		? m_CachedProfile.MaxRangeMeters
		: m_VisionRange;
	public ResolvedVisionProfile CurrentVisionProfile => m_CachedProfile;
	public VisionSourceKind CurrentVisionSource => m_CurrentVisionSource;
	public ScopeScanController ScopeScan => m_ScopeScan;
	#endregion

	#region Engage Facing / Scan API
	/// <summary>
	/// Горизонтальный вектор «на цель» при engage: при оружии в ready только позиция прицела,
	/// иначе корень юнита. Если для ready-оружия прицел не найден, возвращает <c>false</c>.
	/// </summary>
	public bool TryGetEngageFacingOriginWorld(out Vector3 _origin)
	{
		if (IsWeaponReadyForSightCone())
		{
			if (m_ObservationSource == null || !m_ObservationSource.TryGetSightTransform(out Transform sight))
			{
				_origin = default;
				return false;
			}

			_origin = sight.position;
			return true;
		}

		_origin = transform.position;
		return true;
	}

	public void SetVisionRange(float _range)
	{
		m_VisionRange = Mathf.Max(0.5f, _range);
		RefreshResolvedProfile();
		ConfigureHelpers();
	}

	/// <summary>Tests only: bind registry when <see cref="FindAnyObjectByType"/> is unavailable in Edit Mode.</summary>
	public void BindRegistryForTests(UnitVisionRegistry _registry)
	{
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		m_Registry = _registry;
		if (m_Registry != null)
			m_Registry.Register(this);
		ResolveRegistryIfNeeded();
		ConfigureHelpers();
	}

	public Vector3 GetGameplayVisionOriginWorld() => GetVisionConeOriginWorld();

	public Vector3 GetGameplayVisionForwardXZ() => GetVisionForwardXZForGameplay();

	public void NotifyVisionProfileDirty()
	{
		m_ProfileFingerprint = int.MinValue;
		m_ForceProfileRefresh = true;
		m_ForceSmoothForwardUpdate = true;
		if (m_Perception != null)
			m_Perception.ForceNextVisionFrameApply();
		if (!isActiveAndEnabled)
			return;
		RefreshResolvedProfile();
		RequestImmediateScan();
	}

	public void DebugSetVisionPoseOverride(WeaponPoseState _pose, bool _enabled)
	{
		m_HasPoseOverride = _enabled;
		m_PoseOverride = _pose;
		NotifyVisionProfileDirty();
	}

	public void DebugSetVisionOpticOverride(WeaponAttachmentDefinition _optic)
	{
		m_OpticOverride = _optic;
		NotifyVisionProfileDirty();
	}

	public void DebugClearVisionOverrides()
	{
		m_HasPoseOverride = false;
		m_OpticOverride = null;
		NotifyVisionProfileDirty();
	}

	/// <summary>Harness / infantry log: which range the sensor is actually using.</summary>
	public string FormatVisionProfileLog()
	{
		ResolvedVisionProfile profile = m_CachedProfile;
		return
			"[VISION PROFILE] BaseRange=" + UnitVisionProfile.BaseRangeMeters.ToString("0") +
			" OpticInstalled=" + (profile.RawScopeRangeMeters > 0.01f ? "true" : "false") +
			" OpticActive=" + (profile.IsScopeActive ? "true" : "false") +
			" OpticScopeVisionRange=" + profile.RawScopeRangeMeters.ToString("0") +
			" ResolvedMaxRange=" + profile.MaxRangeMeters.ToString("0") +
			" VisionSource=" + m_CurrentVisionSource +
			" Source=" + (profile.IsScopeActive ? "Optic" : "Eye") +
			" Pose=" + profile.Pose;
	}

	public void DebugClearLosCache()
	{
		m_LosCache.Clear();
	}

	/// <summary>
	/// Defer the next detection scan to the normal interval (after selection clear). Not a combat-target API.
	/// </summary>
	public void DeferNextScan()
	{
		if (!isActiveAndEnabled)
			return;
		ScheduleNextScan(0f);
	}

	/// <summary>
	/// Promote this observer to Detail (T3) and run the same cheap→expensive pipeline.
	/// Does not scan every observer in the world.
	/// </summary>
	public void RequestImmediateScan()
	{
		if (!isActiveAndEnabled)
			return;

		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_Team == null)
			return;

		ResolveRegistryIfNeeded();
		if (m_Registry == null)
			return;

		EnsureScanHelpers();
		if (m_Hits == null)
			m_Hits = new RaycastHit[c_RaycastHitBuffer];
		m_ForceSmoothForwardUpdate = true;
		m_ForceDetailThisScan = true;
		m_BypassLosCacheThisScan = true;
		if (m_Perception != null)
			m_Perception.ForceNextVisionFrameApply();
		RunScheduledScan(true);
	}

	/// <summary>
	/// Returns the nearest target that the latest vision frame actually observed
	/// (LOS + cover already resolved) inside the requested world-space sector.
	/// Raw opponent enumeration is intentionally not used: a target behind a wall
	/// must not count as visible.
	/// </summary>
	public bool TryFindTargetInDirection(float _worldAngle, float _halfAngleDegrees, out Transform _bestTarget)
	{
		_bestTarget = null;
		if (!isActiveAndEnabled || m_Perception == null || m_Registry == null || m_Team == null)
			return false;

		Vector3 dirXZ = new Vector3(
			Mathf.Sin(_worldAngle * Mathf.Deg2Rad),
			0f,
			Mathf.Cos(_worldAngle * Mathf.Deg2Rad));

		Vector3 origin = GetVisionConeOriginWorld();
		float rangeSq = ResolvedMaxRange * ResolvedMaxRange;
		float bestDistSq = float.MaxValue;

		IReadOnlyList<VisionObservation> observations = m_Perception.Observations;

		for (int i = 0; i < observations.Count; i++)
		{
			VisionObservation observation = observations[i];
			Transform target = observation.Target;
			if (target == null || !observation.IsVisible)
				continue;
			if (!UnitConsciousness.IsTargetableTarget(target))
				continue;
			if (target.TryGetComponent(out DamageableTarget damageable) && !damageable.IsAlive)
				continue;
			if (m_TargetSelector != null && m_TargetSelector.IsLineOfFireSuppressed(target))
				continue;

			Vector3 targetPoint = observation.HasAimPoint ? observation.AimPoint : observation.Position;
			Vector3 toTarget = targetPoint - origin;
			toTarget.y = 0f;
			float distSq = toTarget.sqrMagnitude;
			if (distSq > rangeSq || distSq < 0.0001f)
				continue;

			float angleToTarget = Vector3.Angle(dirXZ, toTarget.normalized);
			if (angleToTarget > _halfAngleDegrees)
				continue;

			if (distSq < bestDistSq)
			{
				bestDistSq = distSq;
				_bestTarget = target;
			}
		}

		return _bestTarget != null;
	}

	/// <summary>While true, the vision ready-transition owns root yaw; navigation facing must not compete.</summary>
	public bool IsReadyBoreRootCorrectionActive => m_HasReadyTransitionDesiredBoreForwardXZ;

	/// <summary>Called from <see cref="UnitWeaponReadyHandsLayer"/> on pose / ready change.</summary>
	public void NotifyWeaponReadyChanged(bool _ready)
	{
		if (!isActiveAndEnabled)
			return;

		m_HasReadyTransitionDesiredBoreForwardXZ = false;
		if (m_ObservationSource != null)
			m_ObservationSource.InvalidateSightCache();
		NotifyVisionProfileDirty();
		if (m_LogReadyForwardShift)
			LogReadyForwardShift(_ready);
	}

	public void RefreshBodyHitZones()
	{
		UnitBodyHitZone[] all = GetComponentsInChildren<UnitBodyHitZone>(true);
		int count = 0;
		for (int i = 0; i < all.Length; i++)
		{
			if (all[i] != null && all[i].gameObject.activeInHierarchy)
				count++;
		}

		m_BodyHitZones = count == all.Length ? all : new UnitBodyHitZone[count];
		if (count != all.Length)
		{
			int w = 0;
			for (int i = 0; i < all.Length; i++)
			{
				if (all[i] != null && all[i].gameObject.activeInHierarchy)
					m_BodyHitZones[w++] = all[i];
			}
		}
	}

	/// <summary>
	/// Горизонтальный forward для разворота на цель: корень/торс без цели; при ready и выбранной цели — ось ствола.
	/// </summary>
	public bool TryGetEngageFacingForwardXZ(out Vector3 _forwardXZ)
	{
		if (IsWeaponReadyForSightCone())
		{
			if (m_ObservationSource == null || !m_ObservationSource.TryGetSightTransform(out _))
			{
				_forwardXZ = default;
				return false;
			}

			if (SelectedCombatTarget != null && TryGetWeaponBoreForwardXZ(out Vector3 boreFwd))
			{
				_forwardXZ = boreFwd;
				return true;
			}
		}

		_forwardXZ = GetVisionForwardXZForGameplay();
		return _forwardXZ.sqrMagnitude > 1e-6f;
	}

	/// <summary>
	/// Старый совместимый API: если источник не найден, возвращает корень юнита.
	/// </summary>
	public Vector3 GetEngageFacingOriginWorld()
	{
		if (TryGetEngageFacingOriginWorld(out Vector3 origin))
			return origin;

		if (m_ObservationSource != null && m_ObservationSource.TryGetSightTransform(out Transform sight))
			return sight.position;
		return transform.position;
	}

	public float FocusedHalfFovDegrees =>
		Mathf.Clamp(m_FieldOfViewDegrees, 1f, 179f) * 0.5f;

	public float PeripheralHalfFovDegrees =>
		Mathf.Min(90f, FocusedHalfFovDegrees + m_PeripheralExtraHalfFovDegrees);

	public float PeripheralRangeMeters =>
		Mathf.Clamp(m_PeripheralRangeMeters, 0.5f, m_VisionRange);

	public float ResolveHalfFovDegreesForScan()
	{
		return FocusedHalfFovDegrees;
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_Hits = new RaycastHit[c_RaycastHitBuffer];
		EnsurePipelineComponents();
		ResolveRegistryIfNeeded();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		RefreshBodyHitZones();
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();
		if (m_CachedRtsMember == null)
			m_CachedRtsMember = GetComponent<RtsUnitMember>();

		m_CandidateProvider = new VisionCandidateProvider(this);
		m_VisibilityChecker = new VisibilityChecker(transform, m_Hits, m_DebugRays);
		m_DetectionProcessor = GetComponent<DetectionProcessor>();
		m_ScopeScan = GetComponent<ScopeScanController>() ?? gameObject.AddComponent<ScopeScanController>();
		SyncObservationSourceConfig();
		RefreshResolvedProfile();
		ConfigureHelpers();
	}

	private void OnEnable()
	{
		EnsurePipelineComponents();
		ResolveRegistryIfNeeded();
		HookVisionSourceEvents();
		ConfigureHelpers();
		m_SmoothForwardState = default;
		m_ProfileRefreshState = default;
		m_SmoothedVisionForwardXZ = Vector3.zero;
		m_ForceSmoothForwardUpdate = true;
		m_ForceProfileRefresh = true;
		m_PendingDetailRequestTime = -1f;
		m_PendingDetailBand = VisionFrequencyBand.Normal;
		m_HasReadyTransitionDesiredBoreForwardXZ = false;
		if (m_ObservationSource != null)
			m_ObservationSource.InvalidateSightCache();
		ScheduleInitialScan();
		if (m_Registry != null)
			m_Registry.Register(this);
		m_LastMovementWakePosition = transform.position;
	}

	private void OnDisable()
	{
		m_HasReadyTransitionDesiredBoreForwardXZ = false;
		UnhookVisionSourceEvents();
		if (m_Registry != null)
			m_Registry.Unregister(this);
	}

	private void Update()
	{
		if (PerformanceIsolation.DisablePerception || PerformanceIsolation.DisableVision)
			return;
		if (!UnitLifeStateMath.AllowsPerception(UnitLifeStateMath.Resolve(this)))
			return;

		if (m_Registry == null || m_Team == null)
			return;

		PerfDiagCpu.Begin(PerfDiagBucket.VisionUpdate);
		PerfDiagAlloc.Begin(PerfDiagBucket.VisionUpdate);
		try
		{
			if (Application.isPlaying)
			{
				Vector3 rawForward = GetVisionForwardXZRawForUpdate();
				if (ShouldUpdateSmoothedVisionForward(rawForward))
				{
					PerfDiagWork.VisionSmoothForwardCalls++;
					using (InfantryProfilerMarkers.VisionSmoothForward.Auto())
					{
						PerfDiagCpu.Begin(PerfDiagBucket.VisionSmoothForward);
						PerfDiagAlloc.Begin(PerfDiagBucket.VisionSmoothForward);
						try
						{
							UpdateSmoothedVisionForward(rawForward);
						}
						finally
						{
							PerfDiagAlloc.End();
							PerfDiagCpu.End();
						}
					}
				}
			}

			if (ShouldRefreshResolvedProfileForUpdate())
			{
				PerfDiagWork.VisionRefreshProfileCalls++;
				using (InfantryProfilerMarkers.VisionRefreshProfile.Auto())
				{
					PerfDiagCpu.Begin(PerfDiagBucket.VisionRefreshProfile);
					PerfDiagAlloc.Begin(PerfDiagBucket.VisionRefreshProfile);
					try
					{
						RefreshResolvedProfile();
					}
					finally
					{
						PerfDiagAlloc.End();
						PerfDiagCpu.End();
					}
				}
			}

			bool sweepDue;
			using (InfantryProfilerMarkers.VisionScopeScanTick.Auto())
			{
				PerfDiagCpu.Begin(PerfDiagBucket.VisionScopeScanTick);
				PerfDiagAlloc.Begin(PerfDiagBucket.VisionScopeScanTick);
				try
				{
					sweepDue = m_ScopeScan != null &&
						m_ScopeScan.Tick(Time.deltaTime, m_CachedProfile.IsScopeActive, false);
					UpdateScopeTrackGeometry();
				}
				finally
				{
					PerfDiagAlloc.End();
					PerfDiagCpu.End();
				}
			}

			if (PerformanceIsolation.SkipVisionScans)
				return;

			TickVisionWakeEvents();

			using (InfantryProfilerMarkers.VisionScheduleDecision.Auto())
			{
				PerfDiagCpu.Begin(PerfDiagBucket.VisionScheduleDecision);
				PerfDiagAlloc.Begin(PerfDiagBucket.VisionScheduleDecision);
				try
				{
					bool due = Time.time >= m_NextScanTime;
					bool aimMotion = false;
					if (!due)
						aimMotion = ShouldImmediateRescanForAimMotion();
					bool fullScan = due || aimMotion || m_ForceDetailThisScan;
					if (fullScan)
					{
						bool immediate = m_ForceDetailThisScan || aimMotion;
						if (immediate)
							m_BypassLosCacheThisScan = true;
						RunScheduledScan(immediate);
						return;
					}

					if (sweepDue && m_CachedProfile.IsScopeActive)
						RunScopeSweepScan();
				}
				finally
				{
					PerfDiagAlloc.End();
					PerfDiagCpu.End();
				}
			}
		}
		finally
		{
			PerfDiagAlloc.End();
			PerfDiagCpu.End();
		}
	}

	private void LateUpdate()
	{
		if (PerformanceIsolation.DisablePerception || PerformanceIsolation.DisableVision)
			return;
		if (!UnitLifeStateMath.AllowsPerception(UnitLifeStateMath.Resolve(this)))
			return;

		if (Application.isPlaying && !PerformanceIsolation.SkipVisionScans)
		{
			using (InfantryProfilerMarkers.VisionLateDetail.Auto())
			{
				PerfDiagCpu.Begin(PerfDiagBucket.VisionLateDetail);
				PerfDiagAlloc.Begin(PerfDiagBucket.VisionLateDetail);
				try
				{
					CompleteGrantedDetailIfNeeded();
				}
				finally
				{
					PerfDiagAlloc.End();
					PerfDiagCpu.End();
				}
			}
		}

		if (!Application.isPlaying || !m_DrawEyeLookDebugRay)
			return;

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 fwdXz = GetVisionForwardXZForGameplay();
		Vector3 dir = new Vector3(fwdXz.x, 0f, fwdXz.z);
		if (dir.sqrMagnitude < 1e-6f)
			return;
		dir.Normalize();
		Debug.DrawRay(origin, dir * m_EyeLookDebugRayLength, m_EyeLookDebugRayColor);
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		SyncObservationSourceConfig();
	}
#endif
	#endregion

	#region Private Methods
	private void EnsurePipelineComponents()
	{
		if (m_ObservationSource == null)
			m_ObservationSource = GetComponent<UnitObservationSource>() ?? gameObject.AddComponent<UnitObservationSource>();
		if (m_Perception == null)
			m_Perception = GetComponent<UnitPerception>() ?? gameObject.AddComponent<UnitPerception>();
		if (GetComponent<DetectionProcessor>() == null)
			gameObject.AddComponent<DetectionProcessor>();
		if (m_ScopeScan == null)
			m_ScopeScan = GetComponent<ScopeScanController>() ?? gameObject.AddComponent<ScopeScanController>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>() ?? gameObject.AddComponent<TargetSelector>();
		if (GetComponent<EngagementDecisionController>() == null)
			gameObject.AddComponent<EngagementDecisionController>();
	}

	private void SyncObservationSourceConfig()
	{
		if (m_ObservationSource == null)
			m_ObservationSource = GetComponent<UnitObservationSource>();
		if (m_ObservationSource == null)
			return;

		m_ObservationSource.ApplyConfig(m_EyeHeight, m_SightPivotOverride, m_SightPivotChildName, m_Equipment, m_ReadyHands);
	}

	private void ConfigureHelpers()
	{
		if (m_CandidateProvider != null)
			m_CandidateProvider.Bind(m_Team, m_Registry, m_RangeTargetRegistry);

		if (m_VisibilityChecker != null)
		{
			m_VisibilityChecker.Configure(
				m_LayerMask,
				m_QueryTriggerInteraction,
				ResolvedMaxRange,
				m_DrawVisionGizmos);
			m_VisibilityChecker.BindStats(m_ScanStats);
		}
	}

	private void RefreshResolvedProfile()
	{
		if (m_ScopeScan == null)
			m_ScopeScan = GetComponent<ScopeScanController>() ?? gameObject.AddComponent<ScopeScanController>();

		HookVisionSourceEvents();
		VisionSourceKind source = ResolveVisionSource();
		m_CurrentVisionSource = source;
		WeaponPoseState pose = ResolveVisionPose();
		WeaponAttachmentDefinition[] attachments = ResolveVisionAttachments();
		bool passengerReady = m_PassengerState != null &&
			m_PassengerState.IsFireCapable &&
			m_PassengerState.IsVehicleReady;
		float turretOptic = ResolveTurretOpticMeters(source);
		m_CachedProfile = UnitVisionProfile.ResolveForSource(
			source,
			m_VisionRange,
			m_FieldOfViewDegrees,
			pose,
			attachments,
			passengerReady,
			turretOptic);
		ApplyMountOriginOverride(source);

		int fingerprint = ComputeProfileFingerprint(source, pose, attachments, passengerReady, turretOptic);
		if (fingerprint == m_ProfileFingerprint)
		{
			RecordProfileRefreshStateFromRuntime();
			return;
		}

		m_ProfileFingerprint = fingerprint;
		m_ForceDetailThisScan = true;
		if (m_ScopeScan != null && !m_CachedProfile.IsScopeActive && !m_ScopeScan.IsFrozenForTest)
			m_ScopeScan.ResetSweep();
		if (m_VisibilityChecker != null)
		{
			m_VisibilityChecker.Configure(
				m_LayerMask,
				m_QueryTriggerInteraction,
				m_CachedProfile.MaxRangeMeters,
				m_DrawVisionGizmos);
		}

		if (UnitActionLog.Enabled)
		{
			UnitActionLog.Write(
				this,
				UnitActionLog.Vision,
				"source=" + source +
				" resolvedRange=" + m_CachedProfile.MaxRangeMeters.ToString("0") +
				" profileChanged=1");
		}

		RecordProfileRefreshStateFromRuntime();
	}

	private VisionSourceKind ResolveVisionSource()
	{
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return VisionSourceKind.Turret;
		if (m_PassengerState != null && m_PassengerState.IsFireCapable)
			return VisionSourceKind.Passenger;
		return VisionSourceKind.InfantryEye;
	}

	private float ResolveTurretOpticMeters(VisionSourceKind _source)
	{
		if (_source != VisionSourceKind.Turret)
			return 0f;
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		WeaponDefinition definition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;
		return definition != null ? definition.OpticVisionRangeMeters : 0f;
	}

	private void ApplyMountOriginOverride(VisionSourceKind _source)
	{
		if (m_ObservationSource == null)
			return;

		Transform mount = null;
		if (_source == VisionSourceKind.Passenger)
			mount = TryGetHeadTransform();
		else if (_source == VisionSourceKind.Turret && m_Equipment != null && m_Equipment.EquippedWeapon != null)
			mount = m_Equipment.EquippedWeapon.transform;

		m_ObservationSource.SetMountOriginOverride(mount);
	}

	private Transform TryGetHeadTransform()
	{
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_Animator == null || !m_Animator.isHuman)
			return null;
		return m_Animator.GetBoneTransform(HumanBodyBones.Head);
	}

	private void HookVisionSourceEvents()
	{
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_Equipment != null && !m_EquipmentVisionHooked)
		{
			m_Equipment.EquipmentChanged += HandleEquipmentChangedForVision;
			m_EquipmentVisionHooked = true;
		}

		if (m_PassengerState == null)
			TryGetComponent(out m_PassengerState);
		if (m_PassengerState != null && !m_PassengerReadyHooked)
		{
			m_PassengerState.ReadyIntentChanged += HandlePassengerReadyIntentChanged;
			m_PassengerReadyHooked = true;
		}

		if (m_PassengerAim == null)
			TryGetComponent(out m_PassengerAim);
	}

	private void UnhookVisionSourceEvents()
	{
		if (m_EquipmentVisionHooked && m_Equipment != null)
			m_Equipment.EquipmentChanged -= HandleEquipmentChangedForVision;
		m_EquipmentVisionHooked = false;

		if (m_PassengerReadyHooked && m_PassengerState != null)
			m_PassengerState.ReadyIntentChanged -= HandlePassengerReadyIntentChanged;
		m_PassengerReadyHooked = false;
	}

	private void HandleEquipmentChangedForVision()
	{
		NotifyVisionProfileDirty();
	}

	private void HandlePassengerReadyIntentChanged()
	{
		NotifyVisionProfileDirty();
	}

	private bool TryGetPassengerLookForwardXZ(out Vector3 _forwardXZ)
	{
		_forwardXZ = default;
		if (m_PassengerAim == null)
			TryGetComponent(out m_PassengerAim);
		return m_PassengerAim != null && m_PassengerAim.TryGetLookForwardXZ(out _forwardXZ);
	}

	private WeaponPoseState ResolveVisionPose()
	{
		if (m_HasPoseOverride)
			return m_PoseOverride;
		if (m_ReadyHands != null)
			return m_ReadyHands.EffectivePoseState;
		return WeaponPoseState.NotReady;
	}

	private WeaponAttachmentDefinition[] ResolveVisionAttachments()
	{
		if (m_OpticOverride != null)
		{
			if (m_OpticOverrideBuffer == null || m_OpticOverrideBuffer.Length != 1)
				m_OpticOverrideBuffer = new WeaponAttachmentDefinition[1];
			m_OpticOverrideBuffer[0] = m_OpticOverride;
			return m_OpticOverrideBuffer;
		}

		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null)
			return m_WeaponRuntime.RuntimeState.EquippedAttachments;
		return null;
	}

	private int ComputeProfileFingerprint(
		VisionSourceKind _source,
		WeaponPoseState _pose,
		WeaponAttachmentDefinition[] _attachments,
		bool _passengerReady,
		float _turretOpticMeters)
	{
		int optic = 0;
		if (_attachments != null)
		{
			for (int i = 0; i < _attachments.Length; i++)
			{
				if (_attachments[i] != null)
					optic ^= _attachments[i].GetEntityId().GetHashCode();
			}
		}

		return ((int)_source * 997)
			^ ((int)_pose * 397)
			^ optic
			^ (m_CachedProfile.IsScopeActive ? 17 : 0)
			^ (_passengerReady ? 31 : 0)
			^ Mathf.RoundToInt(_turretOpticMeters * 10f)
			^ Mathf.RoundToInt(m_VisionRange * 10f);
	}

	private void ResolveRegistryIfNeeded()
	{
		if (m_Registry == null)
		{
#if UNITY_2023_1_OR_NEWER
			m_Registry = FindAnyObjectByType<UnitVisionRegistry>(FindObjectsInactive.Exclude);
#else
			m_Registry = FindObjectOfType<UnitVisionRegistry>();
#endif
		}

		if (m_RangeTargetRegistry == null)
		{
#if UNITY_2023_1_OR_NEWER
			m_RangeTargetRegistry = FindAnyObjectByType<ShootingRangeTargetRegistry>(FindObjectsInactive.Exclude);
#else
			m_RangeTargetRegistry = FindObjectOfType<ShootingRangeTargetRegistry>();
#endif
		}

		if (m_CandidateProvider != null)
			m_CandidateProvider.Bind(m_Team, m_Registry, m_RangeTargetRegistry);
	}

	private void ScheduleNextScan(float _delayOffset)
	{
		ScheduleNextScan(_delayOffset, m_CurrentScanTier);
	}

	private void ScheduleNextScan(float _delayOffset, VisionScanTier _tier)
	{
		float min = ResolveScanIntervalMinSeconds();
		float max = ResolveScanIntervalMaxSeconds();
		float scale = VisionLodMath.IntervalScale(_tier);
		if (m_CurrentFrequencyBand == VisionFrequencyBand.Normal)
			scale *= VisionFrequencyPolicy.DefaultNormalDetailIntervalScale;
		int idHash = GetEntityId().GetHashCode();
		m_NextScanTime = Time.time + _delayOffset
			+ UnityEngine.Random.Range(min, max) * scale * PerformanceIsolation.PerceptionThrottleMul
			+ PerceptionWorkStagger.FrameJitterSeconds(idHash);
	}

	/// <summary>
	/// П1: desync the spawn / domain-reload herd — the first scan is spread
	/// over a full interval by stable per-unit phase instead of firing at
	/// once for all 40 observers.
	/// </summary>
	private void ScheduleInitialScan()
	{
		float max = ResolveScanIntervalMaxSeconds();
		m_NextScanTime = Time.time
			+ PerceptionWorkStagger.Phase01(GetEntityId().GetHashCode()) * Mathf.Max(0.05f, max);
		m_ForceDetailThisScan = false;
	}

	private void ScheduleDeniedDetailRetry()
	{
		m_NextScanTime = Time.time + PerceptionWorkStagger.NextIntervalSeconds(GetEntityId().GetHashCode());
		m_ForceDetailThisScan = false;
	}

	private float ResolveScanIntervalMinSeconds()
	{
		if (m_CombatStats != null)
			return m_CombatStats.GetVisionScanIntervalMinSeconds();

		return Mathf.Min(m_ScanIntervalMin, m_ScanIntervalMax);
	}

	private float ResolveScanIntervalMaxSeconds()
	{
		if (m_CombatStats != null)
			return m_CombatStats.GetVisionScanIntervalMaxSeconds();

		return Mathf.Max(m_ScanIntervalMin, m_ScanIntervalMax);
	}

	#region Detection Pipeline (candidates → geometry → LOS → observation → perception)
	private void RunScheduledScan(bool _immediate)
	{
		using (InfantryProfilerMarkers.VisionScan.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.ScheduledScan);
			PerfDiagAlloc.Begin(PerfDiagBucket.ScheduledScan);
			try
			{
				RunScheduledScanUnguarded(_immediate);
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	private void RunScheduledScanUnguarded(bool _immediate)
	{
		m_ScanStats.BeginFrame(Time.frameCount);
		float started = Time.realtimeSinceStartup;
		m_CurrentScanTier = ResolveObserverTier(_immediate);

		if (UnitActionLog.Enabled && m_CurrentScanTier != m_LastLoggedScanTier)
		{
			m_LastLoggedScanTier = m_CurrentScanTier;
			UnitActionLog.Write(this, UnitActionLog.Scan, "tier=" + m_CurrentScanTier + " immediate=" + (_immediate ? "1" : "0"));
		}

		if (m_CurrentScanTier == VisionScanTier.Idle && !_immediate)
		{
			ScheduleNextScan(0f, VisionScanTier.Idle);
			m_ForceDetailThisScan = false;
			return;
		}

		if (m_CurrentScanTier == VisionScanTier.Cheap && !_immediate)
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		// П1: Far band never earns detail slots (cap 0) — coarse passes and
		// slot requests are pure overhead. Membership only: identical
		// observations (denied detail applies no frame), far less work.
		// Queued m_DetailDue entries are kept for catch-up on re-relevance.
		if (m_CurrentFrequencyBand == VisionFrequencyBand.Far && !_immediate)
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_AwaitingDetailGrant = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		if (m_CurrentScanTier == VisionScanTier.RangeFov && !_immediate)
		{
			bool addedNewCoarseCandidate = RunRangeFovPass();
			ScheduleRangeFovFollowUp(addedNewCoarseCandidate);
			m_ForceDetailThisScan = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		// Perf §9.2/№1: neutrals run Cheap even when an immediate scan is
		// requested (turn/aim kick) — no detail slot, no emergency bypass.
		if (IsNeutralObserver())
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_AwaitingDetailGrant = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		if (_immediate)
		{
			m_AwaitingDetailGrant = false;
			if (!VisionScanScheduler.TryAcquireDetailSlot(true))
			{
				ScheduleDeniedDetailRetry();
				RecordScanTelemetry(true, true);
				if (UnitActionLog.Enabled)
					UnitActionLog.Write(this, UnitActionLog.Scan, "skip=DetailSlot notALoss=1");
				return;
			}

			ExecuteDetailScan(started, true);
			return;
		}

		if (m_PendingDetailRequestTime < 0f)
		{
			m_PendingDetailRequestTime = Time.time;
			m_PendingDetailBand = m_CurrentFrequencyBand;
		}
		else if (m_CurrentFrequencyBand > m_PendingDetailBand)
		{
			m_PendingDetailBand = m_CurrentFrequencyBand;
		}

		VisionScanScheduler.RequestDetailSlot(
			GetEntityId().GetHashCode(),
			ComputeDetailPriorityScore(),
			m_CurrentFrequencyBand);
		m_AwaitingDetailGrant = true;
		m_ForceDetailThisScan = false;
	}

	private void CompleteGrantedDetailIfNeeded()
	{
		VisionScanScheduler.FlushPendingDetailIfNeeded();
		if (!m_AwaitingDetailGrant)
			return;

		m_AwaitingDetailGrant = false;
		if (!VisionScanScheduler.WasGranted(GetEntityId().GetHashCode()))
		{
			m_DetailStarveFrames++;
			NoteDetailWait(false);
			ScheduleDeniedDetailRetry();
			RecordScanTelemetry(false, true);
			if (UnitActionLog.Enabled)
				UnitActionLog.Write(this, UnitActionLog.Scan, "skip=DetailSlot notALoss=1");
			return;
		}

		NoteDetailWait(true);
		m_DetailStarveFrames = 0;
		m_ScanStats.BeginFrame(Time.frameCount);
		ExecuteDetailScan(Time.realtimeSinceStartup, false);
	}

	private void NoteDetailWait(bool _granted)
	{
		if (m_PendingDetailRequestTime < 0f)
			return;

		float wait = Mathf.Max(0f, Time.time - m_PendingDetailRequestTime);
		if (m_PendingDetailBand == VisionFrequencyBand.Normal)
		{
			m_ScanStats.NormalDetailWaitSeconds = wait;
			if (wait > m_ScanStats.NormalDetailMaxWaitSeconds)
				m_ScanStats.NormalDetailMaxWaitSeconds = wait;
		}

		if (_granted)
			m_PendingDetailRequestTime = -1f;
	}

	private void ExecuteDetailScan(float _started, bool _immediate)
	{
		m_ForceDetailThisScan = false;
		RunVisionScan();
		m_LastDetailScanTime = Time.time;
		m_BypassLosCacheThisScan = false;
		ScheduleNextScan(0f, VisionScanTier.Detail);
		m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - _started) * 1000f);
		RecordScanTelemetry(_immediate, false);
	}

	private float ComputeDetailPriorityScore()
	{
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 forward = GetVisionForwardXZForGameplay();
		Transform selected = SelectedCombatTarget;
		float bestMul = AttentionMath.MultiplierMin;

		if (selected != null)
		{
			bestMul = AttentionMath.EvaluateMultiplier(
				Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, selected.position - origin)));
		}

		foreach (KeyValuePair<Transform, float> pair in m_DetailDue)
		{
			if (pair.Key == null)
				continue;
			float mul = AttentionMath.EvaluateMultiplier(
				Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, pair.Key.position - origin)));
			if (mul > bestMul)
				bestMul = mul;
		}

		bool recentlyLostForward = false;
		if (m_DetectionProcessor != null)
		{
			foreach (KeyValuePair<Transform, PerceivedContact> pair in m_DetectionProcessor.Contacts)
			{
				PerceivedContact contact = pair.Value;
				if (contact == null || contact.ObservationState != ObservationState.RecentlyLost)
					continue;
				Vector3 point = contact.LastObservation.HasAimPoint
					? contact.LastObservation.AimPoint
					: contact.LastObservation.Position;
				float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, point - origin));
				if (ang > 20f)
					continue;
				recentlyLostForward = true;
				float mul = AttentionMath.EvaluateMultiplier(ang);
				if (mul > bestMul)
					bestMul = mul;
			}
		}

		float score = VisionDetailPriorityMath.Score(
			bestMul,
			selected != null,
			recentlyLostForward,
			false,
			m_DetailStarveFrames);

		if (m_CandidateProvider != null && m_CandidateProvider.LastHasOpponent)
		{
			float range = Mathf.Max(1f, ResolvedMaxRange);
			float rangeSq = range * range;
			float closeness01 = 1f - Mathf.Clamp01(
				m_CandidateProvider.LastNearestOpponentSq / rangeSq);
			score += 2f * closeness01;
		}

		return score;
	}

	private bool IsNeutralObserver()
	{
		if (m_Team == null)
			TryGetComponent(out m_Team);
		return m_Team != null && m_Team.Team == UnitTeamId.Neutral;
	}

	private VisionScanTier ResolveObserverTier(bool _immediate)
	{
		// Perf §9.2/№1: neutrals never fight and their AI is off — no combat
		// consumers of their perception. Membership only, never detail LOS.
		// Live team read: a unit switching away from Neutral restores full scans.
		if (IsNeutralObserver())
			return VisionScanTier.Cheap;

		float now = Time.time;
		bool queuedDue = false;
		foreach (KeyValuePair<Transform, float> pair in m_DetailDue)
		{
			if (pair.Key != null && pair.Value <= now)
			{
				queuedDue = true;
				break;
			}
		}

		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		bool acquiring = m_DetectionProcessor != null && m_DetectionProcessor.HasAcquiringObservedContact;
		bool detailRequired = queuedDue || acquiring;

		m_CurrentFrequencyBand = ResolveFrequencyBand(_immediate, detailRequired);

		VisionLodObserverContext ctx = new VisionLodObserverContext
		{
			ImmediateScan = _immediate,
			HasSelectedTarget = SelectedCombatTarget != null,
			HasRecentlyLostContact = m_DetectionProcessor != null && m_DetectionProcessor.HasRecentlyLostContact,
			HasQueuedDetailDue = detailRequired,
			HasOpponentInPerceptionRange = ShouldUseWatchSchedule(),
			SecondsSinceLastDetailScan = now - m_LastDetailScanTime,
			SecondsSinceLastMembershipScan = now - m_LastMembershipScanTime,
			DiscoverIntervalSeconds = m_DiscoverIntervalSeconds,
			MembershipIntervalSeconds = m_MembershipIntervalSeconds
		};
		VisionFrequencyPolicy.ApplyBandToLodContext(m_CurrentFrequencyBand, ref ctx);
		return VisionLodMath.ResolveObserverTier(ctx);
	}

	private VisionFrequencyBand ResolveFrequencyBand(bool _immediate, bool _queuedDue)
	{
		VisionFrequencyBand domain = VisionFrequencyPolicy.ResolveBand(BuildFrequencyContext(_immediate, _queuedDue));
		UnitPerformanceLOD perfLod = UnitPerformanceLOD.Ensure(gameObject);
		if (perfLod == null)
			return domain;
		bool immediate = _immediate ||
		                 (m_ThreatSource != null && m_ThreatSource.WindowActive);
		return PerformanceLodVisionAdapter.MergeBandFloor(domain, perfLod.EffectiveImportance, immediate);
	}

	private VisionFrequencyContext BuildFrequencyContext(bool _immediate, bool _queuedDue)
	{
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		if (m_ThreatSource == null)
			TryGetComponent(out m_ThreatSource);

		// Phase 3: nearest opponent comes from the last candidate pass
		// (stale by at most one scan — harmless for band decisions).
		bool hasOpponent = m_CandidateProvider != null && m_CandidateProvider.LastHasOpponent;
		float nearestSq = m_CandidateProvider != null
			? m_CandidateProvider.LastNearestOpponentSq
			: float.MaxValue;
		float relevanceSq = VisionFrequencyPolicy.CombatRelevanceRangeSq(
			Mathf.Min(ResolvedMaxRange, VisionFrequencyPolicy.DefaultCombatRelevanceMeters));
		float farSq = VisionFrequencyPolicy.FarThreatRangeSq(
			Mathf.Max(VisionFrequencyPolicy.DefaultFarThreatMeters, ResolvedMaxRange * 0.5f));
		float perceptionRange = Mathf.Max(
			0.5f,
			ResolvedMaxRange + UnitVisionProfile.ObservationEpsilonMeters);
		float perceptionRangeSq = perceptionRange * perceptionRange;

		var ctx = new VisionFrequencyContext
		{
			ImmediateScan = _immediate,
			HasImmediateThreatWindow = m_ThreatSource != null && m_ThreatSource.WindowActive,
			HasSelectedTarget = SelectedCombatTarget != null,
			HasRecentlyLostContact = m_DetectionProcessor != null && m_DetectionProcessor.HasRecentlyLostContact,
			HasQueuedDetailDue = _queuedDue,
			HasObservedHostileContact = HasObservedHostileContact(),
			CombatWakeActive = Time.time < m_CombatWakeUntil,
			HasAnyOpponent = hasOpponent,
			NearestOpponentDistanceSq = hasOpponent ? nearestSq : float.MaxValue,
			CombatRelevanceRangeSq = relevanceSq,
			FarThreatRangeSq = farSq,
			PerceptionRangeSq = perceptionRangeSq
		};
		return ctx;
	}

	private bool HasObservedHostileContact()
	{
		if (m_DetectionProcessor == null)
			return false;

		foreach (KeyValuePair<Transform, PerceivedContact> pair in m_DetectionProcessor.Contacts)
		{
			PerceivedContact contact = pair.Value;
			if (contact == null)
				continue;
			if (contact.Relationship != PerceivedRelationship.Hostile)
				continue;
			if (contact.ObservationState == ObservationState.Observed ||
			    contact.ObservationState == ObservationState.RecentlyLost)
				return true;
		}

		return false;
	}

	private int CountHostileContacts()
	{
		if (m_DetectionProcessor == null)
			return 0;

		int count = 0;
		foreach (KeyValuePair<Transform, PerceivedContact> pair in m_DetectionProcessor.Contacts)
		{
			PerceivedContact contact = pair.Value;
			if (contact == null || contact.Relationship != PerceivedRelationship.Hostile)
				continue;
			if (contact.ObservationState == ObservationState.Observed ||
			    contact.ObservationState == ObservationState.RecentlyLost)
				count++;
		}

		return count;
	}

	private void TickVisionWakeEvents()
	{
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		if (m_ThreatSource == null)
			TryGetComponent(out m_ThreatSource);

		float now = Time.time;

		if (m_ThreatSource != null &&
		    VisionWakeFilter.ShouldWakeForImmediateThreat(
			    m_ThreatSource.WindowActive,
			    ref m_HadImmediateThreatWindow))
		{
			VisionPerfRollup.RecordWake(true);
			RequestImmediateScan();
			return;
		}

		int hostileCount = CountHostileContacts();
		if (VisionWakeFilter.ShouldWakeForCombatStarted(hostileCount, ref m_LastHostileContactCount))
		{
			VisionPerfRollup.RecordWake(true);
			m_CombatWakeUntil = now + VisionWakeFilter.DefaultCombatWakeSeconds;
			m_NextScanTime = Mathf.Min(m_NextScanTime, now);
			return;
		}

		if (VisionWakeFilter.ShouldWakeForMovement(
			    transform.position,
			    ref m_LastMovementWakePosition,
			    VisionWakeFilter.DefaultMovementThresholdMeters,
			    VisionWakeFilter.DefaultMovementMinIntervalSeconds,
			    ref m_LastMovementWakeTime,
			    now))
		{
			VisionPerfRollup.RecordWake(true);
			if (m_CurrentFrequencyBand == VisionFrequencyBand.Far)
				m_NextScanTime = Mathf.Min(m_NextScanTime, now);
			return;
		}

	}

	private void RecordScanTelemetry(bool _immediate, bool _deferredByBudget)
	{
		VisionPerfRollup.RecordScanComplete(
			m_CurrentScanTier,
			m_CurrentFrequencyBand,
			_immediate,
			_deferredByBudget,
			m_ScanStats);
	}

	private float CoarseCullDistanceSq()
	{
		float range = ResolvedMaxRange + m_CoarseRangePadMeters;
		return range * range;
	}

	private void EnsureScanHelpers()
	{
		if (m_CandidateProvider == null)
			m_CandidateProvider = new VisionCandidateProvider(this);
		if (m_VisibilityChecker == null)
			m_VisibilityChecker = new VisibilityChecker(
				transform,
				m_Hits ?? (m_Hits = new RaycastHit[c_RaycastHitBuffer]),
				m_DebugRays);
		ConfigureHelpers();
	}

	private void CollectCulledCandidates(Vector3 _origin)
	{
		EnsureScanHelpers();
		m_CandidateProvider.Collect(m_CandidateScratch, null, _origin, CoarseCullDistanceSq());
	}

	private void RunCheapMembershipPass()
	{
		PerfDiagAlloc.Begin(PerfDiagAlloc.CheapPass);
		try
		{
			m_ScanStats.BeginScan();
		Vector3 origin = GetVisionConeOriginWorld();
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			Transform root = m_CandidateScratch[i].Root;
			if (root == null)
				continue;
			m_ScanStats.AddCandidateDistanceSq(VisionGeometry.HorizontalDistanceSq(origin, root.position));
		}

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
		}
		finally
		{
			PerfDiagAlloc.End();
		}
	}

	private bool ShouldUseWatchSchedule()
	{
		if (m_CandidateProvider == null || !m_CandidateProvider.LastHasOpponent)
			return false;

		float range = Mathf.Max(0.5f, ResolvedMaxRange + UnitVisionProfile.ObservationEpsilonMeters);
		float rangeSq = range * range;
		return VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true,
			m_CandidateProvider.LastNearestOpponentSq,
			rangeSq,
			m_CurrentFrequencyBand);
	}

	private bool ShouldUseFastWatchSchedule()
	{
		return m_HasWatchOpponentInCoarseFov && ShouldUseWatchSchedule();
	}

	private void ScheduleRangeFovFollowUp(bool _addedNewCoarseCandidate)
	{
		if (VisionAcquisitionSchedulingPolicy.ShouldScheduleImmediateFollowUp(_addedNewCoarseCandidate))
		{
			m_NextScanTime = Time.time;
			return;
		}

		if (ShouldUseFastWatchSchedule())
		{
			m_NextScanTime = Time.time +
				VisionAcquisitionSchedulingPolicy.ResolveWatchDelaySeconds(
					m_AcquisitionWatchIntervalSeconds);
			return;
		}

		ScheduleNextScan(0f, VisionScanTier.RangeFov);
	}

	private bool RunRangeFovPass()
	{
		PerfDiagAlloc.Begin(PerfDiagAlloc.RangeFovPass);
		try
		{
			RefreshResolvedProfile();
			m_ScanStats.BeginScan();
		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 eyeForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(eyeForward, origin)
			: eyeForward;
		float focusedRange = m_CachedProfile.EyeRangeMeters + m_CoarseRangePadMeters;
		float focusedRangeSq = focusedRange * focusedRange;
		float focusedHalf = FocusedHalfFovDegrees + m_CoarseFovPadDegrees;
		float peripheralRange = PeripheralRangeMeters + m_CoarseRangePadMeters;
		float peripheralRangeSq = peripheralRange * peripheralRange;
		float peripheralHalf = PeripheralHalfFovDegrees + m_CoarseFovPadDegrees;
		float scopeRangeSq = (m_CachedProfile.MaxRangeMeters + m_CoarseRangePadMeters) *
			(m_CachedProfile.MaxRangeMeters + m_CoarseRangePadMeters);
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees + 1f;
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);

		float due = Time.time + VisionAcquisitionSchedulingPolicy.NewCandidateDetailDelaySeconds;
		bool addedNewCoarseCandidate = false;
		m_HasWatchOpponentInCoarseFov = false;
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidateProvider.Candidate candidate = m_CandidateScratch[i];
			if (candidate.Root == null)
				continue;

			m_ScanStats.AddCandidateDistanceSq(
				VisionGeometry.HorizontalDistanceSq(origin, candidate.Root.position));
			TryGetCandidateBounds(candidate, out bool hasBounds, out Bounds bounds);
			bool insideFocused = VisionGeometry.IsWithinCoarseRangeAndFov(
				origin,
				eyeForward,
				candidate.Root.position,
				hasBounds,
				bounds,
				focusedRangeSq,
				focusedHalf,
				out _,
				out bool focusedRangePass,
				out bool focusedFovPass);
			bool insidePeripheral = VisionGeometry.IsWithinCoarseRangeAndFov(
				origin,
				eyeForward,
				candidate.Root.position,
				hasBounds,
				bounds,
				peripheralRangeSq,
				peripheralHalf,
				out _,
				out bool peripheralRangePass,
				out bool peripheralFovPass);
			bool insideEye = insideFocused || insidePeripheral;
			bool rangePass = focusedRangePass || peripheralRangePass;
			bool fovPass = focusedFovPass || peripheralFovPass;
			bool insideScope = false;
			if (m_CachedProfile.IsScopeActive)
			{
				insideScope = VisionGeometry.IsWithinCoarseRangeAndFov(
					origin,
					scopeForward,
					candidate.Root.position,
					hasBounds,
					bounds,
					scopeRangeSq,
					scopeHalf,
					out _,
					out bool scopeRangePass,
					out bool scopeFovPass);
				rangePass = rangePass || scopeRangePass;
				fovPass = fovPass || scopeFovPass;
			}

			if (rangePass)
				m_ScanStats.AddRangePass();
			if (fovPass)
				m_ScanStats.AddFovPass();
			if (!insideEye && !insideScope)
				continue;

			m_HasWatchOpponentInCoarseFov = true;

			if (!m_DetailDue.ContainsKey(candidate.Root))
			{
				m_DetailDue[candidate.Root] = due;
				addedNewCoarseCandidate = true;
			}
		}

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
		return addedNewCoarseCandidate;
		}
		finally
		{
			PerfDiagAlloc.End();
		}
	}

	private void RunVisionScan()
	{
		EnsureScanHelpers();
		RefreshResolvedProfile();

		m_LastScanForwardXZ = GetVisionForwardXZForGameplay();
		if (m_VisibilityChecker != null)
			m_VisibilityChecker.ClearDebugRays();
		else
			m_DebugRays.Clear();

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 eyeForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(eyeForward, origin)
			: eyeForward;
		float eyeRange = m_CachedProfile.EyeRangeMeters;
		float eyeHalf = ResolveHalfFovDegreesForScan();
		float eyeRangeSq = eyeRange * eyeRange;
		float scopeRange = m_CachedProfile.ScopeRangeMeters;
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees;
		float scopeRangeSq = scopeRange * scopeRange;

		m_ScanStats.BeginScan();
		m_ObservationScratch.Clear();
		m_EyeObservedScratch.Clear();
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);
		SortEyeCandidates(origin, eyeForward);

		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidateProvider.Candidate candidate = m_CandidateScratch[i];
			if (candidate.Root != null)
			{
				m_ScanStats.AddCandidateDistanceSq(
					VisionGeometry.HorizontalDistanceSq(origin, candidate.Root.position));
				m_DetailDue.Remove(candidate.Root);
			}

			if (!TryBuildObservation(
				    origin,
				    eyeForward,
				    eyeRangeSq,
				    eyeHalf,
				    candidate,
				    VisionObservationSource.Eye,
				    false,
				    out VisionObservation observation))
				continue;

			observation.Source = VisionObservationSource.Eye;
			m_ObservationScratch.Add(observation);
			if (candidate.Root != null)
				m_EyeObservedScratch.Add(candidate.Root);
		}

		StoreLastEyeObservations();
		AppendScopeObservations(origin, eyeForward, scopeForward, eyeRange, scopeRangeSq, scopeHalf);

		if (m_Perception != null)
			m_Perception.ApplyVisionFrame(m_ObservationScratch);

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
	}

	private void RunScopeSweepScan()
	{
		if (!m_CachedProfile.IsScopeActive)
			return;

		EnsureScanHelpers();
		RefreshResolvedProfile();
		m_ScanStats.BeginFrame(Time.frameCount);
		m_ScanStats.BeginScan();
		m_ScanStats.AddScopeSweepScan();

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 bodyForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(bodyForward, origin)
			: bodyForward;
		float eyeRange = m_CachedProfile.EyeRangeMeters;
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees;
		float scopeRangeSq = m_CachedProfile.ScopeRangeMeters * m_CachedProfile.ScopeRangeMeters;

		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);

		m_ObservationScratch.Clear();
		m_EyeObservedScratch.Clear();
		CopyFreshEyeObservations();
		AppendScopeObservations(origin, bodyForward, scopeForward, eyeRange, scopeRangeSq, scopeHalf);

		if (m_Perception != null)
			m_Perception.ApplyVisionFrame(m_ObservationScratch);

		m_ScanStats.EndScan();
		RecordScanTelemetry(false, false);
	}

	private void StoreLastEyeObservations()
	{
		m_LastEyeObservations.Clear();
		m_LastEyeScanTime = Time.time;
		for (int i = 0; i < m_ObservationScratch.Count; i++)
		{
			VisionObservation obs = m_ObservationScratch[i];
			if (obs.Source == VisionObservationSource.Eye && obs.IsVisible && obs.Target != null)
				m_LastEyeObservations.Add(obs);
		}
	}

	private void CopyFreshEyeObservations()
	{
		float now = Time.time;
		bool fresh = now - m_LastEyeScanTime < ScopeScanController.DefaultCoverageFreshSeconds;
		if (!fresh)
			return;

		for (int i = 0; i < m_LastEyeObservations.Count; i++)
		{
			VisionObservation obs = m_LastEyeObservations[i];
			if (obs.Target == null || !obs.IsVisible)
				continue;
			m_ObservationScratch.Add(obs);
			m_EyeObservedScratch.Add(obs.Target);
		}
	}

	private void AppendScopeObservations(
		Vector3 _origin,
		Vector3 _eyeForward,
		Vector3 _scopeForward,
		float _eyeRange,
		float _scopeRangeSq,
		float _scopeHalf)
	{
		bool scopeContact = false;
		Transform contactTarget = null;
		Vector3 contactWorld = Vector3.zero;
		if (!m_CachedProfile.IsScopeActive)
			return;

		m_ScopeIndexScratch.Clear();
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidateProvider.Candidate candidate = m_CandidateScratch[i];
			if (candidate.Root == null)
				continue;
			if (m_EyeObservedScratch.Contains(candidate.Root) ||
			    IsInsideEyeEnvelope(_origin, _eyeForward, _eyeRange, candidate.Root))
			{
				m_ScanStats.AddSkippedDuplicate();
				continue;
			}

			m_ScopeIndexScratch.Add(i);
		}

		SortScopeIndices(_origin, _scopeForward);
		int losLeft = c_MaxScopeLosPerScan;
		for (int s = 0; s < m_ScopeIndexScratch.Count; s++)
		{
			VisionCandidateProvider.Candidate candidate = m_CandidateScratch[m_ScopeIndexScratch[s]];
			float dist = Mathf.Sqrt(VisionGeometry.HorizontalDistanceSq(_origin, candidate.Root.position));
			bool far = dist > _eyeRange + 0.01f;
			if (losLeft <= 0)
				continue;

			m_ScanStats.AddScopeDetailedQuery();
			int losBefore = m_ScanStats.LastScanLosCheckCount;
			if (!TryBuildObservation(
				    _origin,
				    _scopeForward,
				    _scopeRangeSq,
				    _scopeHalf,
				    candidate,
				    VisionObservationSource.Optic,
				    far,
				    out VisionObservation observation))
			{
				if (m_ScanStats.LastScanLosCheckCount > losBefore)
				{
					m_ScanStats.AddScopeLiveLos();
					losLeft--;
				}

				continue;
			}

			if (m_ScanStats.LastScanLosCheckCount > losBefore)
			{
				m_ScanStats.AddScopeLiveLos();
				losLeft--;
			}
			observation.Source = VisionObservationSource.Optic;
			m_ObservationScratch.Add(observation);
			scopeContact = true;
			contactTarget = candidate.Root;
			contactWorld = observation.HasAimPoint ? observation.AimPoint : candidate.Root.position;
		}

		NotifyScopeScanResult(scopeContact, contactTarget, contactWorld);
	}

	private void NotifyScopeScanResult(bool _hasContact, Transform _target, Vector3 _world)
	{
		if (m_ScopeScan == null)
			return;
		m_ScopeScan.NotifyScopeContact(_hasContact, _target, _world, Time.time);
		m_ScopeScan.MarkScanEmitted();
	}

	private void UpdateScopeTrackGeometry()
	{
		if (m_ScopeScan == null || !m_CachedProfile.IsScopeActive)
			return;
		if (m_ScopeScan.Mode != ScopeScanMode.TrackTarget)
			return;

		Transform locked = m_ScopeScan.LastContactTarget;
		if (locked == null)
		{
			m_ScopeScan.NotifyScopeContact(false, null, Vector3.zero, Time.time);
			return;
		}

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 query = m_ScopeScan.GetQueryForwardXZ(GetVisionForwardXZForGameplay(), origin);
		Vector3 to = locked.position - origin;
		to.y = 0f;
		float dist = to.magnitude;
		float ang = dist > 0.05f ? Vector3.Angle(query, to) : 999f;
		if (dist > m_CachedProfile.ScopeRangeMeters + 2f ||
		    ang > m_CachedProfile.ScopeHalfFovDegrees + 1f)
		{
			m_ScopeScan.NotifyScopeContact(false, null, Vector3.zero, Time.time);
		}
	}

	/// <summary>
	/// Phase 3: sort keys (angle/selected/lost) are computed once per candidate,
	/// then insertion-sorted with the same comparator — identical order, no delegate
	/// allocation, no repeated Angle/dictionary lookups per comparison.
	/// </summary>
	private void SortEyeCandidates(Vector3 _origin, Vector3 _eyeForward)
	{
		int count = m_CandidateScratch.Count;
		m_SortAngleScratch.Clear();
		m_SortSelectedScratch.Clear();
		m_SortLostScratch.Clear();
		Transform selected = SelectedCombatTarget;
		for (int i = 0; i < count; i++)
		{
			VisionCandidateProvider.Candidate candidate = m_CandidateScratch[i];
			m_SortAngleScratch.Add(CandidateAngleDegrees(candidate, _origin, _eyeForward));
			m_SortSelectedScratch.Add(selected != null && candidate.Root == selected);
			m_SortLostScratch.Add(IsRecentlyLost(candidate.Root));
		}

		for (int i = 1; i < count; i++)
		{
			VisionCandidateProvider.Candidate item = m_CandidateScratch[i];
			float itemAngle = m_SortAngleScratch[i];
			bool itemSelected = m_SortSelectedScratch[i];
			bool itemLost = m_SortLostScratch[i];
			int j = i - 1;
			while (j >= 0 && VisionDetailPriorityMath.CompareIntraObserver(
				       m_SortAngleScratch[j],
				       m_SortSelectedScratch[j],
				       m_SortLostScratch[j],
				       itemAngle,
				       itemSelected,
				       itemLost) > 0)
			{
				m_CandidateScratch[j + 1] = m_CandidateScratch[j];
				m_SortAngleScratch[j + 1] = m_SortAngleScratch[j];
				m_SortSelectedScratch[j + 1] = m_SortSelectedScratch[j];
				m_SortLostScratch[j + 1] = m_SortLostScratch[j];
				j--;
			}

			m_CandidateScratch[j + 1] = item;
			m_SortAngleScratch[j + 1] = itemAngle;
			m_SortSelectedScratch[j + 1] = itemSelected;
			m_SortLostScratch[j + 1] = itemLost;
		}
	}

	private static float CandidateAngleDegrees(
		VisionCandidateProvider.Candidate _candidate,
		Vector3 _origin,
		Vector3 _forward)
	{
		if (_candidate.Root == null)
			return AttentionMath.NeutralDegrees;
		return Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_forward, _candidate.Root.position - _origin));
	}

	private bool IsRecentlyLost(Transform _root)
	{
		if (_root == null)
			return false;
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		return m_DetectionProcessor != null &&
		       m_DetectionProcessor.TryGetContact(_root, out PerceivedContact contact) &&
		       contact != null &&
		       contact.ObservationState == ObservationState.RecentlyLost;
	}

	private bool IsInsideEyeEnvelope(Vector3 _origin, Vector3 _eyeForward, float _eyeRange, Transform _root)
	{
		if (_root == null)
			return false;
		float dist = Mathf.Sqrt(VisionGeometry.HorizontalDistanceSq(_origin, _root.position));
		if (dist > PeripheralRangeMeters + 0.01f)
			return false;
		float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_eyeForward, _root.position - _origin));
		return ang <= PeripheralHalfFovDegrees + 0.05f;
	}

	private bool TryClassifyEyeAimPoint(
		Vector3 _origin,
		Vector3 _forwardXZ,
		Vector3 _aimPoint,
		out VisionObservationZone _zone,
		out float _distanceSq)
	{
		_distanceSq = VisionGeometry.HorizontalDistanceSq(_origin, _aimPoint);
		float angle = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_forwardXZ, _aimPoint - _origin));

		return VisionZoneMath.TryClassify(
			Mathf.Sqrt(_distanceSq),
			angle,
			m_CachedProfile.EyeRangeMeters,
			FocusedHalfFovDegrees,
			PeripheralRangeMeters,
			PeripheralHalfFovDegrees,
			out _zone);
	}

	private void SortScopeIndices(Vector3 _origin, Vector3 _scopeForward)
	{
		Transform selected = SelectedCombatTarget;
		m_ScopeIndexScratch.Sort((a, b) =>
			CompareScopeCandidates(
				m_CandidateScratch[a],
				m_CandidateScratch[b],
				_origin,
				_scopeForward,
				selected));
	}

	private int CompareScopeCandidates(
		VisionCandidateProvider.Candidate _a,
		VisionCandidateProvider.Candidate _b,
		Vector3 _origin,
		Vector3 _scopeForward,
		Transform _selected)
	{
		int pa = ScopeCenterPriority(_a, _origin, _scopeForward, _selected);
		int pb = ScopeCenterPriority(_b, _origin, _scopeForward, _selected);
		if (pa != pb)
			return pa.CompareTo(pb);

		float da = _a.Root != null
			? VisionGeometry.HorizontalDistanceSq(_origin, _a.Root.position)
			: float.MaxValue;
		float db = _b.Root != null
			? VisionGeometry.HorizontalDistanceSq(_origin, _b.Root.position)
			: float.MaxValue;
		int distCmp = da.CompareTo(db);
		if (distCmp != 0)
			return distCmp;

		float ea = CachedOrDefaultExposure(_a.Root);
		float eb = CachedOrDefaultExposure(_b.Root);
		int expCmp = eb.CompareTo(ea);
		if (expCmp != 0)
			return expCmp;

		return AffiliationRank(_a.Root).CompareTo(AffiliationRank(_b.Root));
	}

	private int ScopeCenterPriority(
		VisionCandidateProvider.Candidate _candidate,
		Vector3 _origin,
		Vector3 _scopeForward,
		Transform _selected)
	{
		if (_candidate.Root == null)
			return 1000;

		float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_scopeForward, _candidate.Root.position - _origin));
		float score = VisionDetailPriorityMath.Score(
			AttentionMath.EvaluateMultiplier(ang),
			_selected != null && _candidate.Root == _selected,
			IsRecentlyLost(_candidate.Root),
			false,
			0);
		return -Mathf.RoundToInt(score * 100f);
	}

	private float CachedOrDefaultExposure(Transform _root)
	{
		if (_root == null)
			return 0.5f;
		if (m_LosCache.TryGetValid(
			    _root,
			    Time.time,
			    GetVisionConeOriginWorld(),
			    GetVisionForwardXZForGameplay(),
			    _root.position,
			    m_LosCacheTtlSeconds,
			    m_LosCacheMoveEpsilonMeters,
			    8f,
			    out VisionLosCache.Entry cached))
			return cached.Exposure01;
		return 0.5f;
	}

	private int AffiliationRank(Transform _root)
	{
		if (_root == null || m_Team == null)
			return 1;
		if (!_root.TryGetComponent(out VisualIdentityEvidence evidence) || evidence == null)
			return 1;

		ObservableAffiliation cue = VisualAffiliationMapping.ToCue(evidence.PrimaryAffiliation, m_Team.Team);
		switch (cue)
		{
			case ObservableAffiliation.Hostile:
				return 0;
			case ObservableAffiliation.Unknown:
				return 1;
			case ObservableAffiliation.Neutral:
				return 2;
			default:
				return 3;
		}
	}

	private bool TryBuildObservation(
		Vector3 _origin,
		Vector3 _forwardXZ,
		float _rangeSq,
		float _halfFov,
		VisionCandidateProvider.Candidate _candidate,
		VisionObservationSource _source,
		bool _cheapLos,
		out VisionObservation _observation)
	{
		_observation = default;
		if (m_VisibilityChecker == null || _candidate.Root == null)
			return false;

		if (_source == VisionObservationSource.Optic)
		{
			float rootAng = VisionGeometry.HorizontalAngleDegrees(
				_forwardXZ, _candidate.Root.position - _origin);
			if (rootAng > _halfFov + 0.05f)
				return false;
		}

		TryGetCandidateBounds(_candidate, out bool hasBounds, out Bounds bounds);
		bool coarseInside;
		bool rangePass;
		bool fovPass;

		if (_source == VisionObservationSource.Eye)
		{
			float focusedRange = m_CachedProfile.EyeRangeMeters + m_CoarseRangePadMeters;
			float focusedHalf = FocusedHalfFovDegrees + m_CoarseFovPadDegrees;
			bool focusedInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				focusedRange * focusedRange,
				focusedHalf,
				out _,
				out bool focusedRangePass,
				out bool focusedFovPass);

			float peripheralRange = PeripheralRangeMeters + m_CoarseRangePadMeters;
			float peripheralHalf = PeripheralHalfFovDegrees + m_CoarseFovPadDegrees;
			bool peripheralInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				peripheralRange * peripheralRange,
				peripheralHalf,
				out _,
				out bool peripheralRangePass,
				out bool peripheralFovPass);

			coarseInside = focusedInside || peripheralInside;
			rangePass = focusedRangePass || peripheralRangePass;
			fovPass = focusedFovPass || peripheralFovPass;
		}
		else
		{
			float coarseRange = Mathf.Sqrt(Mathf.Max(0.01f, _rangeSq)) + m_CoarseRangePadMeters;
			float coarseHalfFov = _halfFov + 0.05f;
			coarseInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				coarseRange * coarseRange,
				coarseHalfFov,
				out _,
				out rangePass,
				out fovPass);
		}

		if (rangePass)
			m_ScanStats.AddRangePass();
		if (fovPass)
			m_ScanStats.AddFovPass();
		if (!coarseInside)
			return false;

		float now = Time.time;
		Vector3 targetPos = _candidate.Root.position;
		float cacheForwardEps = _source == VisionObservationSource.Optic
			? Mathf.Max(2.5f, _halfFov)
			: 2.5f;
		if (!m_BypassLosCacheThisScan &&
		    m_LosCache.TryGetValid(
			    _candidate.Root,
			    now,
			    _origin,
			    _forwardXZ,
			    targetPos,
			    m_LosCacheTtlSeconds,
			    m_LosCacheMoveEpsilonMeters,
			    cacheForwardEps,
			    out VisionLosCache.Entry cached))
		{
			if (!cached.HasLos)
				return false;

			VisionObservationZone cachedZone = VisionObservationZone.Focused;
			float cachedDistSq;
			if (_source == VisionObservationSource.Eye)
			{
				if (!TryClassifyEyeAimPoint(
					    _origin, _forwardXZ, cached.AimPoint, out cachedZone, out cachedDistSq))
					return false;
			}
			else if (!VisionGeometry.IsWithinRangeAndFov(
				         _origin, _forwardXZ, cached.AimPoint, _rangeSq, _halfFov, out cachedDistSq))
			{
				return false;
			}

			_observation = BuildVisibleObservation(
				_candidate.Root, cached.AimPoint, cachedDistSq, _forwardXZ, _origin,
				cached.Exposure01, _source, cached.VisiblePart, cached.CoverState, cachedZone);
			m_LosCache.Store(
				_candidate.Root,
				true,
				cached.AimPoint,
				cached.Exposure01,
				now,
				_origin,
				_forwardXZ,
				targetPos,
				cached.VisiblePart,
				cached.CoverState);
			m_ScanStats.AddCachedLos();
			return true;
		}

		// Stepped single-sensor ladder: chest → crown → flanks (max 4 rays,
		// early exit). Hit zones are damage-only; the sensor reads only the
		// chest/head colliders resolved below. The eye/optic (_cheapLos) paths
		// share this ladder — optic differs by range/FOV only, not by rays.
		Collider chest = ResolveVisionCollider(_candidate, BodyPartType.Chest);
		Collider head = ResolveVisionCollider(_candidate, BodyPartType.Head);
		if (chest == null)
			chest = ResolvePrimaryCollider(_candidate);
		if (chest == null && head == null)
			return false;

		if (!m_VisibilityChecker.TryResolveSteppedAimPointEx(
			    _origin,
			    _candidate.Root,
			    chest,
			    head,
			    out VisibilityChecker.VisionProbeResult probe))
		{
			// Budget exhaustion is NOT a visibility verdict: leave the cache
			// alone so the next scan retries the pair instead of reading a
			// false 0.3s negative.
			if (!probe.BudgetExhausted)
				m_LosCache.Store(_candidate.Root, false, Vector3.zero, 0f, now, _origin, _forwardXZ, targetPos);
			return false;
		}

		float distSq;
		VisionObservationZone zone = VisionObservationZone.Focused;
		if (_source == VisionObservationSource.Eye)
		{
			if (!TryClassifyEyeAimPoint(
				    _origin, _forwardXZ, probe.AimPoint, out zone, out distSq))
				return false;
		}
		else if (!VisionGeometry.IsWithinRangeAndFov(
			         _origin, _forwardXZ, probe.AimPoint, _rangeSq, _halfFov, out distSq))
		{
			return false;
		}

		m_LosCache.Store(
			_candidate.Root,
			true,
			probe.AimPoint,
			probe.Exposure01,
			now,
			_origin,
			_forwardXZ,
			targetPos,
			probe.VisiblePart,
			probe.CoverState);
		_observation = BuildVisibleObservation(
			_candidate.Root, probe.AimPoint, distSq, _forwardXZ, _origin,
			probe.Exposure01, _source, probe.VisiblePart, probe.CoverState, zone);
		return true;
	}

	private static VisionObservation BuildVisibleObservation(
		Transform _root,
		Vector3 _aimPoint,
		float _distanceSq,
		Vector3 _forwardXZ,
		Vector3 _origin,
		float _exposure01,
		VisionObservationSource _source,
		VisionVisiblePart _visiblePart,
		VisionCoverState _coverState,
		VisionObservationZone _zone)
	{
		return new VisionObservation
		{
			Target = _root,
			Position = _root.position,
			AimPoint = _aimPoint,
			HasAimPoint = true,
			DistanceSq = _distanceSq,
			IsVisible = true,
			VisiblePart = _visiblePart,
			CoverState = _coverState,
			FovOffsetDegrees = VisionGeometry.HorizontalAngleDegrees(_forwardXZ, _aimPoint - _origin),
			Exposure01 = _exposure01,
			Source = _source,
			Zone = _zone
		};
	}

	/// <summary>
	/// Sensor collider for one ladder rung: the preferred hit-zone collider
	/// of the given body part (vision reads geometry only; damage owns zones).
	/// </summary>
	private static Collider ResolveVisionCollider(
		VisionCandidateProvider.Candidate _candidate,
		BodyPartType _part)
	{
		if (!_candidate.HasHitZones)
			return null;
		return UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(_candidate.HitZones, _part);
	}

	private static void TryGetCandidateBounds(
		VisionCandidateProvider.Candidate _candidate,
		out bool _hasBounds,
		out Bounds _bounds)
	{
		_bounds = default;
		_hasBounds = false;
		if (_candidate.HasHitZones &&
		    UnitBodyHitZoneVisionUtility.TryGetCombinedBounds(_candidate.HitZones, out _bounds))
		{
			_hasBounds = true;
			return;
		}

		if (_candidate.LegacyCollider != null)
		{
			_bounds = _candidate.LegacyCollider.bounds;
			_hasBounds = true;
		}
	}

	private static Collider ResolvePrimaryCollider(VisionCandidateProvider.Candidate _candidate)
	{
		if (_candidate.LegacyCollider != null)
			return _candidate.LegacyCollider;
		if (!_candidate.HasHitZones)
			return null;
		for (int i = 0; i < _candidate.HitZones.Length; i++)
		{
			if (!UnitBodyHitZoneVisionUtility.IsUsableVisionZone(_candidate.HitZones[i], out Collider col))
				continue;
			return col;
		}

		return null;
	}
	#endregion

	private static Vector3 GetCandidateRoughCenter(Transform _candidate)
	{
		if (_candidate.TryGetComponent(out UnitVision uv))
		{
			if (UnitBodyHitZoneVisionUtility.TryGetCombinedBounds(uv.BodyHitZones, out Bounds combined))
				return combined.center;
			if (uv.BodyCollider != null)
				return uv.BodyCollider.bounds.center;
		}

		if (_candidate.TryGetComponent(out ShootingRangeTarget rangeTarget) && rangeTarget.TargetCollider != null)
			return rangeTarget.TargetCollider.bounds.center;

		return _candidate.position;
	}

	private Collider ResolveBodyCollider()
	{
		if (m_BodyCollider != null)
			return m_BodyCollider;

		return UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(m_BodyHitZones, BodyPartType.Chest)
			?? UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(m_BodyHitZones, BodyPartType.Abdomen)
			?? UnitBodyHitZoneVisionUtility.TryGetFirstCollider(m_BodyHitZones);
	}

	private Vector3 GetEyeWorldPosition()
	{
		return m_ObservationSource != null
			? m_ObservationSource.GetEyeWorldPosition()
			: transform.position + Vector3.up * m_EyeHeight;
	}

	private Vector3 GetVisionConeOriginWorld()
	{
		return m_ObservationSource != null
			? m_ObservationSource.GetOriginWorld()
			: GetEyeWorldPosition();
	}

	private bool IsWeaponReadyForSightCone()
	{
		return m_ObservationSource != null && m_ObservationSource.IsWeaponReadyForSightCone();
	}

	private Vector3 GetRootForwardXZ()
	{
		return VisionGeometry.FlattenNormalized(transform.forward, Vector3.forward);
	}

	private Vector3 GetVisionForwardXZRaw()
	{
		if (TryGetPassengerLookForwardXZ(out Vector3 passengerLook))
			return passengerLook;

		if (TryGetTunerVehicleLookForwardXZ(out Vector3 tunerLook))
			return tunerLook;

		Transform basis = transform;
		if (m_ViewForwardOverride != null)
			basis = m_ViewForwardOverride;
		else if (m_UseHumanoidTorsoForward && m_Animator != null && m_Animator.isHuman)
		{
			Transform bone = m_Animator.GetBoneTransform(HumanBodyBones.UpperChest);
			if (bone == null)
				bone = m_Animator.GetBoneTransform(HumanBodyBones.Chest);
			if (bone == null)
				bone = m_Animator.GetBoneTransform(HumanBodyBones.Spine);
			if (bone != null)
				basis = bone;
		}

		Vector3 f = VisionGeometry.FlattenNormalized(basis.forward, GetRootForwardXZ());
		Vector3 rootF = GetRootForwardXZ();
		if (Vector3.Dot(f, rootF) < 0f)
			f = -f;
		return f;
	}

	private bool ShouldImmediateRescanForAimMotion()
	{
		if (m_ImmediateRescanAngleDegrees <= 0f)
			return false;

		if (Time.time < m_NextImmediateRescanAllowedTime)
			return false;

		Vector3 forward = GetVisionForwardXZForGameplay();
		if (forward.sqrMagnitude < 1e-6f || m_LastScanForwardXZ.sqrMagnitude < 1e-6f)
			return false;

		if (Vector3.Angle(m_LastScanForwardXZ, forward) < m_ImmediateRescanAngleDegrees)
			return false;

		m_NextImmediateRescanAllowedTime = Time.time + ResolveScanIntervalMinSeconds();
		return true;
	}

	private void UpdateSmoothedVisionForward(Vector3 _raw)
	{
		if (m_VisionForwardSmoothTime <= 0.0001f)
			m_SmoothedVisionForwardXZ = _raw;
		else
		{
			float t = 1f - Mathf.Exp(-Time.deltaTime / m_VisionForwardSmoothTime);
			if (m_SmoothedVisionForwardXZ.sqrMagnitude < 1e-6f)
				m_SmoothedVisionForwardXZ = _raw;
			else
				m_SmoothedVisionForwardXZ = Vector3.Slerp(m_SmoothedVisionForwardXZ, _raw, t).normalized;
		}

		bool locomoting = IsLocomotingForSmoothForward();
		float rootYaw = transform.eulerAngles.y;
		m_SmoothForwardState = VisionSmoothForwardUpdatePolicy.RecordUpdate(
			m_SmoothForwardState,
			Time.time,
			_raw,
			m_SmoothedVisionForwardXZ,
			locomoting,
			rootYaw);
	}

	private bool ShouldUpdateSmoothedVisionForward(Vector3 _rawForward)
	{
		if (!Application.isPlaying)
			return true;

		if (PerformanceIsolation.BypassSmoothForwardThrottle)
			return true;

		if (PerformanceIsolation.DiagGateSmoothForward)
			return DiagShouldUpdateSmoothForwardAngleOnly(_rawForward);

		bool force = m_ForceSmoothForwardUpdate;
		m_ForceSmoothForwardUpdate = false;
		var config = new VisionSmoothForwardUpdatePolicy.Config
		{
			MinAngleDegrees = m_SmoothForwardMinAngleDegrees,
			MaxStaleSeconds = m_SmoothForwardMaxStaleSeconds,
			RootYawThresholdDegrees = m_SmoothForwardRootYawThresholdDegrees
		};
		return VisionSmoothForwardUpdatePolicy.ShouldUpdate(
			m_SmoothForwardState,
			config,
			Time.time,
			_rawForward,
			IsLocomotingForSmoothForward(),
			transform.eulerAngles.y,
			force);
	}

	private bool DiagShouldUpdateSmoothForwardAngleOnly(Vector3 _rawForward)
	{
		if (m_SmoothedVisionForwardXZ.sqrMagnitude < 1e-6f)
			return true;

		return Vector3.Angle(m_SmoothedVisionForwardXZ, _rawForward) >= c_DiagSmoothForwardMinAngleDeg;
	}

	private bool IsLocomotingForSmoothForward()
	{
		if (m_CachedNavDriver == null)
			m_CachedNavDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_CachedNavDriver != null && m_CachedNavDriver.HasMoveIntent)
			return true;

		if (m_CachedNavAgent == null)
			m_CachedNavAgent = GetComponent<NavMeshAgent>();
		if (m_CachedNavAgent != null && m_CachedNavAgent.enabled)
		{
			Vector3 velocity = m_CachedNavAgent.velocity;
			velocity.y = 0f;
			if (velocity.sqrMagnitude > 0.0064f)
				return true;
		}

		return false;
	}

	private bool ShouldRefreshResolvedProfileForUpdate()
	{
		if (PerformanceIsolation.BypassProfileRefreshCache)
			return true;

		return VisionProfileRefreshPolicy.ShouldRefresh(
			m_ProfileRefreshState,
			CollectProfileRefreshInputs(),
			m_ForceProfileRefresh);
	}

	private VisionProfileRefreshPolicy.Inputs CollectProfileRefreshInputs()
	{
		WeaponAttachmentDefinition[] attachments = ResolveVisionAttachments();
		int attachmentCount = attachments != null ? attachments.Length : 0;
		EnsureProfileRefreshAttachmentScratch(attachmentCount);
		for (int i = 0; i < attachmentCount; i++)
		{
			m_ProfileRefreshAttachmentScratch[i] = attachments[i] != null
				? attachments[i].GetEntityId().GetHashCode()
				: 0;
		}

		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		WeaponDefinition definition = m_WeaponRuntime != null ? m_WeaponRuntime.CurrentWeaponDefinition : null;

		return new VisionProfileRefreshPolicy.Inputs
		{
			Source = ResolveVisionSource(),
			VisionRange = m_VisionRange,
			FieldOfViewDegrees = m_FieldOfViewDegrees,
			Pose = ResolveVisionPose(),
			HasPoseOverride = m_HasPoseOverride,
			PoseOverride = m_PoseOverride,
			OpticOverrideEntityId = m_OpticOverride != null ? m_OpticOverride.GetEntityId().GetHashCode() : 0,
			WeaponDefinitionEntityId = definition != null ? definition.GetEntityId().GetHashCode() : 0,
			PassengerFireCapable = m_PassengerState != null && m_PassengerState.IsFireCapable,
			PassengerVehicleReady = m_PassengerState != null && m_PassengerState.IsVehicleReady,
			IsOperatingVehicleTurret = m_Equipment != null && m_Equipment.IsOperatingVehicleTurret,
			AttachmentEntityIds = m_ProfileRefreshAttachmentScratch,
			AttachmentCount = attachmentCount
		};
	}

	private void EnsureProfileRefreshAttachmentScratch(int _count)
	{
		if (_count < 1)
			return;
		if (m_ProfileRefreshAttachmentScratch == null || m_ProfileRefreshAttachmentScratch.Length < _count)
			m_ProfileRefreshAttachmentScratch = new int[_count];
	}

	private void RecordProfileRefreshStateFromRuntime()
	{
		m_ProfileRefreshState = VisionProfileRefreshPolicy.RecordRefresh(CollectProfileRefreshInputs());
		m_ForceProfileRefresh = false;
	}

	private Vector3 GetVisionForwardXZRawForUpdate()
	{
		if (TryGetPassengerLookForwardXZ(out Vector3 passengerLook))
			return passengerLook;

		if (TryGetTunerVehicleLookForwardXZ(out Vector3 tunerLook))
			return tunerLook;

		if (ShouldUseBarrelForwardForManualFacingVision() &&
		    TryGetWeaponBoreForwardXZ(out Vector3 boreFwd))
			return boreFwd;

		return GetVisionForwardXZRaw();
	}

	private bool ShouldUseBarrelForwardForManualFacingVision()
	{
		if (!IsWeaponReadyForSightCone())
			return false;

		if (m_CachedRtsMember == null)
			m_CachedRtsMember = GetComponent<RtsUnitMember>();
		return m_CachedRtsMember != null && m_CachedRtsMember.IsManualBarrelFacingActive;
	}

	private bool TryGetWeaponBoreForwardXZ(out Vector3 _forwardXZ)
	{
		_forwardXZ = default;
		if (!IsWeaponReadyForSightCone() || m_Equipment == null)
			return false;

		EquippedWeapon weapon = m_Equipment.EquippedWeapon;
		if (weapon == null || weapon.BarrelTransform == null)
			return false;

		Vector3 boreFwd = weapon.BarrelTransform.forward;
		boreFwd.y = 0f;
		if (boreFwd.sqrMagnitude < 1e-6f)
			return false;

		boreFwd.Normalize();
		Vector3 referenceFwd = TryGetPassengerLookForwardXZ(out Vector3 passengerLook)
			? passengerLook
			: (TryGetTunerVehicleLookForwardXZ(out Vector3 tunerLook)
				? tunerLook
				: GetRootForwardXZ());
		if (Vector3.Dot(boreFwd, referenceFwd) < 0f)
			boreFwd = -boreFwd;

		_forwardXZ = boreFwd;
		return true;
	}

	private static bool TryGetSightForwardXZ(Transform _sight, out Vector3 _forwardXZ)
	{
		_forwardXZ = default;
		if (_sight == null)
			return false;

		Vector3 sightFwd = _sight.forward;
		sightFwd.y = 0f;
		if (sightFwd.sqrMagnitude < 1e-6f)
			return false;

		sightFwd.Normalize();
		_forwardXZ = sightFwd;
		return true;
	}

	private bool TryGetTunerVehicleLookForwardXZ(out Vector3 _forwardXZ)
	{
		_forwardXZ = default;
		if (!Application.isPlaying)
			return false;

		if (m_CachedSeatPose == null)
			m_CachedSeatPose = GetComponent<UnitVehicleSeatPoseController>();
		return m_CachedSeatPose != null && m_CachedSeatPose.TryGetTunerLookForwardXZ(out _forwardXZ);
	}

	private Vector3 GetVisionForwardXZForGameplay()
	{
		if (TryGetPassengerLookForwardXZ(out Vector3 passengerLook))
			return passengerLook;

		if (TryGetTunerVehicleLookForwardXZ(out Vector3 tunerLook))
			return tunerLook;

		if (!Application.isPlaying)
			return GetVisionForwardXZRaw();

		if (ShouldUseBarrelForwardForManualFacingVision() &&
		    TryGetWeaponBoreForwardXZ(out Vector3 boreFwd))
			return boreFwd;

		if (m_SmoothedVisionForwardXZ.sqrMagnitude < 1e-6f)
			return GetVisionForwardXZRaw();
		return m_SmoothedVisionForwardXZ;
	}

	private IEnumerator DeferredReadyTransitionRoutine(Vector3 _preReadyForwardXZ)
	{
		yield return null;

		if (m_PreserveBoreForwardDuringReadyTransition)
			yield return SmoothRootToPreserveBoreForwardRoutine(_preReadyForwardXZ);

		RequestImmediateScan();
		if (!m_LogReadyForwardShift)
			yield break;

		LogReadyForwardShift(true);
	}

	private IEnumerator SmoothRootToPreserveBoreForwardRoutine(Vector3 _desiredBoreForwardXZ)
	{
		_desiredBoreForwardXZ.y = 0f;
		if (_desiredBoreForwardXZ.sqrMagnitude < 1e-6f)
			yield break;

		_desiredBoreForwardXZ.Normalize();
		m_ReadyTransitionDesiredBoreForwardXZ = _desiredBoreForwardXZ;
		m_HasReadyTransitionDesiredBoreForwardXZ = true;

		float duration = Mathf.Max(0.01f, m_ReadyBoreRootTurnDuration);
		float elapsed = 0f;
		try
		{
			while (elapsed < duration)
			{
				if (SelectedCombatTarget != null || !TryGetWeaponBoreForwardXZ(out Vector3 boreForwardXZ))
					yield break;

				ApplyReadyRootBoreCorrectionStep(boreForwardXZ, _desiredBoreForwardXZ, Time.deltaTime, duration);
				elapsed += Time.deltaTime;
				yield return null;
			}
		}
		finally
		{
			m_HasReadyTransitionDesiredBoreForwardXZ = false;
		}
	}

	private void ApplyReadyRootBoreCorrectionStep(
		Vector3 _boreForwardXZ,
		Vector3 _desiredBoreForwardXZ,
		float _deltaTime,
		float _duration)
	{
		float yawError = Vector3.SignedAngle(_boreForwardXZ, _desiredBoreForwardXZ, Vector3.up);
		yawError = Mathf.Clamp(yawError, -m_MaxReadyBoreRootTurnDegrees, m_MaxReadyBoreRootTurnDegrees);
		if (Mathf.Abs(yawError) < m_MinReadyBoreRootTurnDegrees)
			return;

		float maxStep = (m_MaxReadyBoreRootTurnDegrees / Mathf.Max(0.01f, _duration)) * _deltaTime;
		float step = Mathf.Clamp(yawError, -maxStep, maxStep);

		transform.rotation = Quaternion.AngleAxis(step, Vector3.up) * transform.rotation;
		m_SmoothedVisionForwardXZ = GetVisionForwardXZRaw();
	}

	private void LogReadyForwardShift(bool _ready)
	{
		Vector3 rootFwd = GetRootForwardXZ();
		Vector3 visionFwd = GetVisionForwardXZForGameplay();
		float bodyYaw = transform.eulerAngles.y;
		float visionYaw = Mathf.Atan2(visionFwd.x, visionFwd.z) * Mathf.Rad2Deg;
		float visionBodyDelta = Mathf.Abs(Mathf.DeltaAngle(bodyYaw, visionYaw));
		string targetName = SelectedCombatTarget != null ? SelectedCombatTarget.name : "none";
		string borePart = TryGetWeaponBoreForwardXZ(out Vector3 boreFwd)
			? $" barrelYaw={Mathf.Atan2(boreFwd.x, boreFwd.z) * Mathf.Rad2Deg:F1}° root↔barrel={Vector3.Angle(rootFwd, boreFwd):F1}°{FormatReadyTargetBoreDelta(boreFwd)}"
			: " barrel=missing";

		if (m_ObservationSource != null &&
		    m_ObservationSource.TryGetSightTransform(out Transform sight) &&
		    TryGetSightForwardXZ(sight, out Vector3 sightFwd))
		{
			float sightYaw = Mathf.Atan2(sightFwd.x, sightFwd.z) * Mathf.Rad2Deg;
			float rootSightDelta = Vector3.Angle(rootFwd, sightFwd);
			Debug.Log(
				$"[UnitVision] Ready={_ready} unit={name} bodyYaw={bodyYaw:F1}° visionYaw={visionYaw:F1}° (Δbody={visionBodyDelta:F1}°) sightYaw={sightYaw:F1}° root↔sight={rootSightDelta:F1}°{borePart} target={targetName}",
				this);
			return;
		}

		Debug.Log(
			$"[UnitVision] Ready={_ready} unit={name} bodyYaw={bodyYaw:F1}° visionYaw={visionYaw:F1}° (Δbody={visionBodyDelta:F1}°) sight=missing{borePart} target={targetName}",
			this);
	}

	private string FormatReadyTargetBoreDelta(Vector3 _boreForwardXZ)
	{
		if (!m_HasReadyTransitionDesiredBoreForwardXZ)
			return "";

		return $" readyTarget↔barrel={Vector3.Angle(m_ReadyTransitionDesiredBoreForwardXZ, _boreForwardXZ):F1}°";
	}
	#endregion

	#region Gizmos
	private void OnDrawGizmos()
	{
		DrawLookDirectionGizmo();

		if (!m_DrawVisionGizmos)
			return;

		DrawVisionDebugGizmos();
	}

	private void DrawLookDirectionGizmo()
	{
		if (!m_DrawEyeLookDebugRay)
			return;

		Vector3 origin = Application.isPlaying ? GetVisionConeOriginWorld() : GetEyeWorldPosition();
		Vector3 direction = ResolveLookDirectionForGizmo();
		if (direction.sqrMagnitude < 1e-8f)
			return;

		GizmoDirectionDrawUtility.DrawArrow(origin, direction, m_EyeLookDebugRayLength, m_EyeLookDebugRayColor);
	}

	private Vector3 ResolveLookDirectionForGizmo()
	{
		if (Application.isPlaying)
		{
			Vector3 fwdXz = GetVisionForwardXZForGameplay();
			return new Vector3(fwdXz.x, 0f, fwdXz.z);
		}

		Vector3 rootForward = transform.forward;
		rootForward.y = 0f;
		return rootForward.sqrMagnitude > 1e-8f ? rootForward.normalized : Vector3.forward;
	}

	private static void DrawVisionArc(
		Vector3 _origin,
		Vector3 _forwardFlat,
		float _fromHalfDegrees,
		float _toHalfDegrees,
		float _range,
		int _segments)
	{
		int segments = Mathf.Max(1, _segments);
		Vector3 prev = _origin + Quaternion.Euler(0f, _fromHalfDegrees, 0f) * _forwardFlat * _range;
		for (int i = 1; i <= segments; i++)
		{
			float t = (float)i / segments;
			float angle = Mathf.Lerp(_fromHalfDegrees, _toHalfDegrees, t);
			Vector3 point = _origin + Quaternion.Euler(0f, angle, 0f) * _forwardFlat * _range;
			Gizmos.DrawLine(prev, point);
			prev = point;
		}
	}

	private void DrawVisionDebugGizmos()
	{
		Vector3 origin = Application.isPlaying
			? GetVisionConeOriginWorld()
			: transform.position + Vector3.up * m_EyeHeight;

		Vector3 forward = GetVisionForwardXZForGameplay();
		if (forward.sqrMagnitude < 1e-8f)
			return;

		float focusedHalf = FocusedHalfFovDegrees;
		float focusedRange = m_CachedProfile.EyeRangeMeters > 0.5f
			? m_CachedProfile.EyeRangeMeters
			: m_VisionRange;
		float peripheralHalf = PeripheralHalfFovDegrees;
		float peripheralRange = PeripheralRangeMeters;
		Vector3 forwardFlat = forward.normalized;

		Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.5f);
		Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, -focusedHalf, 0f) * forwardFlat * focusedRange);
		Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, focusedHalf, 0f) * forwardFlat * focusedRange);

		Gizmos.color = new Color(1f, 0.5f, 0f, 0.65f);
		Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, -peripheralHalf, 0f) * forwardFlat * peripheralRange);
		Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, peripheralHalf, 0f) * forwardFlat * peripheralRange);

		DrawVisionArc(origin, forwardFlat, -focusedHalf, focusedHalf, focusedRange, 32);
		DrawVisionArc(origin, forwardFlat, -peripheralHalf, -focusedHalf, peripheralRange, 12);
		DrawVisionArc(origin, forwardFlat, focusedHalf, peripheralHalf, peripheralRange, 12);

		if (m_CachedProfile.IsScopeActive)
		{
			float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees;
			float scopeRange = m_CachedProfile.ScopeRangeMeters;
			Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.5f);
			Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, -scopeHalf, 0f) * forwardFlat * scopeRange);
			Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, scopeHalf, 0f) * forwardFlat * scopeRange);
			DrawVisionArc(origin, forwardFlat, -scopeHalf, scopeHalf, 20f, 8);
		}

		if (!Application.isPlaying)
			return;

		if (m_DebugRays.Count > 0)
		{
			for (int i = 0; i < m_DebugRays.Count; i++)
			{
				(Vector3 from, Vector3 to, bool hitOk) = m_DebugRays[i];
				Gizmos.color = hitOk ? m_GizmoRayHitColor : m_GizmoRayMissColor;
				Gizmos.DrawLine(from, to);
			}
		}

		if (SelectedCombatTarget != null && m_TargetSelector != null)
		{
			Gizmos.color = Color.yellow;
			Vector3 aimPoint = m_TargetSelector.GetEngageableAimPointWorld();
			Gizmos.DrawLine(origin, aimPoint);
			Gizmos.DrawWireSphere(aimPoint, 0.08f);
		}
	}
	#endregion
}
