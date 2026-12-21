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
/// - Candidate collection → VisionSpatialGrid (VisionService)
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

	private UnitBodyHitZone[] m_BodyHitZones = Array.Empty<UnitBodyHitZone>();
	private UnitAnimatorStance m_StanceSource;
	private VisionDynamicOccluder m_DynamicOccluder;
	private int m_BodyVersion = 1;
	private int m_ObserverVersion = 1;

	private Vector3 m_SmoothedVisionForwardXZ;
	private Vector3 m_ReadyTransitionDesiredBoreForwardXZ;
	private bool m_HasReadyTransitionDesiredBoreForwardXZ;
	private RtsUnitMember m_CachedRtsMember;
	private UnitVehicleSeatPoseController m_CachedSeatPose;
	private VehiclePassengerState m_PassengerState;
	private VehiclePassengerAimController m_PassengerAim;
	private bool m_PassengerReadyHooked;
	private bool m_EquipmentVisionHooked;

	private DetectionProcessor m_DetectionProcessor;
	private readonly VisionScanStats m_ScanStats = new VisionScanStats();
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
	#endregion

	#region Body / Hit Zones
	public Collider BodyCollider => ResolveBodyCollider();

	public IReadOnlyList<UnitBodyHitZone> BodyHitZones => m_BodyHitZones;

	public UnitBodyHitZone[] GetBodyHitZonesArray() => m_BodyHitZones;

	private Transform SelectedCombatTarget =>
		m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;

	public VisionScanStats ScanStats => m_ScanStats;
	public string DebugLastLosBlocker => VisionService.GetLastLosBlocker(this);
	public VisibilityChecker.CheapExposureSample DebugLastCheapExposure =>
		VisionService.GetLastCheapExposure(this);
	public VisionScanTier CurrentScanTier => VisionService.GetCurrentScanTier(this);
	public VisionFrequencyBand CurrentFrequencyBand => VisionService.GetCurrentFrequencyBand(this);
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
		VisionService.ClearLinks(this);
	}

	/// <summary>
	/// Defer the next detection scan to the normal interval (after selection clear). Not a combat-target API.
	/// </summary>
	public void DeferNextScan()
	{
		VisionService.DeferNextScan(this);
	}

	/// <summary>
	/// Promote this observer to Detail (T3) and run the same cheap→expensive pipeline.
	/// Does not scan every observer in the world.
	/// </summary>
	public void RequestImmediateScan()
	{
		VisionService.RequestImmediateScan(this);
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

		NotifyBodyVersionChanged();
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

		m_DetectionProcessor = GetComponent<DetectionProcessor>();
		m_ScopeScan = GetComponent<ScopeScanController>() ?? gameObject.AddComponent<ScopeScanController>();
		m_StanceSource = GetComponent<UnitAnimatorStance>();
		if (m_StanceSource != null)
			m_StanceSource.StanceChanged += HandleStanceChangedForVision;
		m_DynamicOccluder = VisionDynamicOccluder.Ensure(gameObject);
		SyncObservationSourceConfig();
		RefreshResolvedProfile();
		ConfigureHelpers();
	}

	private void OnDestroy()
	{
		if (m_StanceSource != null)
			m_StanceSource.StanceChanged -= HandleStanceChangedForVision;
	}

	private void HandleStanceChangedForVision(LocomotionStance _stance)
	{
		NotifyBodyVersionChanged();
		NotifyObserverVersionChanged();
	}

	internal int BodyVersionInternal => m_BodyVersion;
	internal int ObserverVersionInternal => m_ObserverVersion;
	internal int OccluderIdInternal => m_DynamicOccluder != null ? m_DynamicOccluder.OccluderId : 0;

	internal void NotifyBodyVersionChanged()
	{
		m_BodyVersion++;
		VisionService.NotifyBodyVersionChanged(this);
	}

	internal void NotifyObserverVersionChanged()
	{
		m_ObserverVersion++;
		VisionService.NotifyObserverVersionChanged(this);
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
		m_HasReadyTransitionDesiredBoreForwardXZ = false;
		if (m_ObservationSource != null)
			m_ObservationSource.InvalidateSightCache();
		VisionService.Register(this);
		if (m_Registry != null)
			m_Registry.Register(this);
	}

	private void OnDisable()
	{
		m_HasReadyTransitionDesiredBoreForwardXZ = false;
		UnhookVisionSourceEvents();
		if (m_Registry != null)
			m_Registry.Unregister(this);
		VisionService.Unregister(this);
	}

	#region VisionService Integration
	internal UnitTeam TeamComponent
	{
		get
		{
			if (m_Team == null)
				TryGetComponent(out m_Team);
			return m_Team;
		}
	}

	internal UnitVisionRegistry RegistryInternal => m_Registry;
	internal ShootingRangeTargetRegistry RangeTargetRegistryInternal => m_RangeTargetRegistry;
	internal UnitPerception PerceptionInternal => m_Perception;
	internal TargetSelector TargetSelectorInternal => m_TargetSelector;
	internal ScopeScanController ScopeScanInternal => m_ScopeScan;
	internal ResolvedVisionProfile CachedProfileInternal => m_CachedProfile;
	internal Transform SelectedCombatTargetInternal => SelectedCombatTarget;

	internal DetectionProcessor DetectionProcessorInternal
	{
		get
		{
			if (m_DetectionProcessor == null)
				m_DetectionProcessor = GetComponent<DetectionProcessor>();
			return m_DetectionProcessor;
		}
	}

	internal ImmediateThreatSource ThreatSourceInternal
	{
		get
		{
			if (m_ThreatSource == null)
				TryGetComponent(out m_ThreatSource);
			return m_ThreatSource;
		}
	}

	internal float CoarseFovPadDegreesInternal => m_CoarseFovPadDegrees;
	internal float CoarseRangePadMetersInternal => m_CoarseRangePadMeters;
	internal float AcquisitionWatchIntervalSecondsInternal => m_AcquisitionWatchIntervalSeconds;
	internal float DiscoverIntervalSecondsInternal => m_DiscoverIntervalSeconds;
	internal float MembershipIntervalSecondsInternal => m_MembershipIntervalSeconds;
	internal float LosCacheTtlSecondsInternal => m_LosCacheTtlSeconds;
	internal float LosCacheMoveEpsilonMetersInternal => m_LosCacheMoveEpsilonMeters;
	internal float ImmediateRescanAngleDegreesInternal => m_ImmediateRescanAngleDegrees;

	internal float ResolveScanIntervalMinSecondsInternal() => ResolveScanIntervalMinSeconds();
	internal float ResolveScanIntervalMaxSecondsInternal() => ResolveScanIntervalMaxSeconds();

	internal Vector3 GetVisionForwardXZRawForUpdateInternal() => GetVisionForwardXZRawForUpdate();
	internal bool ShouldUpdateSmoothedVisionForwardInternal(Vector3 _raw) => ShouldUpdateSmoothedVisionForward(_raw);
	internal void UpdateSmoothedVisionForwardInternal(Vector3 _raw) => UpdateSmoothedVisionForward(_raw);
	internal void RefreshResolvedProfileInternal() => RefreshResolvedProfile();
	internal void ForceSmoothForwardUpdateForService() { m_ForceSmoothForwardUpdate = true; }
	internal void ResolveRegistryIfNeededInternal() => ResolveRegistryIfNeeded();
	internal Vector3 GetVisionForwardXZForGameplayInternal() => GetVisionForwardXZForGameplay();
	internal Vector3 GetVisionConeOriginWorldInternal() => GetVisionConeOriginWorld();

	internal void ConfigureCheckerForService(VisibilityChecker _checker)
	{
		if (_checker == null)
			return;
		_checker.Configure(
			m_LayerMask,
			m_QueryTriggerInteraction,
			m_CachedProfile.MaxRangeMeters > 0.5f ? m_CachedProfile.MaxRangeMeters : ResolvedMaxRange,
			m_DrawVisionGizmos);
		_checker.BindStats(m_ScanStats);
	}

	internal void DrawEyeLookDebugRayForServiceInternal()
	{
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
	#endregion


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
		VisionService.SyncChecker(this);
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
		if (m_ScopeScan != null && !m_CachedProfile.IsScopeActive && !m_ScopeScan.IsFrozenForTest)
			m_ScopeScan.ResetSweep();
		NotifyObserverVersionChanged();
		VisionService.NotifyProfileChanged(this);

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

		List<(Vector3 from, Vector3 to, bool hitTarget)> debugRays = VisionService.GetDebugRays(this);
		if (debugRays != null && debugRays.Count > 0)
		{
			for (int i = 0; i < debugRays.Count; i++)
			{
				(Vector3 from, Vector3 to, bool hitOk) = debugRays[i];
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
