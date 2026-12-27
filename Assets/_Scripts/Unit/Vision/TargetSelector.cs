using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Chooses a combat target from observer-local <see cref="PerceivedContact"/> knowledge (G5).
/// Owns: eligibility/priority, hysteresis, ForcedPriority, LoF suppress, reload/malfunction retain, selected velocity.
/// Candidate list is <see cref="IPerceivedContactRegistry"/> — not <see cref="UnitPerception.Observations"/>.
/// LastKnown is never a fire aim point. Selected ≠ Engageable ≠ Fire. High Threat ≠ Fire.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20)]
[RequireComponent(typeof(UnitPerception))]
[RequireComponent(typeof(UnitObservationSource))]
[RequireComponent(typeof(DetectionProcessor))]
public sealed class TargetSelector : MonoBehaviour
{
	#region Constants
	private const int c_RaycastHitBuffer = 16;
	#endregion

	#region Private Fields
	[SerializeField] private UnitPerception m_Perception;
	[SerializeField] private UnitTeam m_Team;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField] private UnitObservationSource m_ObservationSource;
	[SerializeField] private DetectionProcessor m_ContactRegistry;
	[SerializeField] private UnitVision m_Vision;

	[Header("G5 selection policy")]
	[SerializeField] private bool m_ExcludeFriendly = true;
	[SerializeField] private bool m_ExcludeNeutralIdentity = true;
	[SerializeField] private bool m_AllowUnknownIdentity = true;
	[SerializeField] private bool m_StaleEligible = true;
	[SerializeField, Range(0.01f, 1f)] private float m_MemoryStaleThreshold = 0.25f;
	[SerializeField, Min(0f)] private float m_ObservedBonus = 10f;
	[SerializeField, Min(0f)] private float m_ConfidenceWeight = 2f;
	[SerializeField, Min(0f)] private float m_ThreatWeight = 1f;
	[SerializeField, Min(0f)] private float m_DistanceWeight = 1f;
	[SerializeField, Min(0f)] private float m_StalePenalty = 3f;
	[SerializeField, Min(0f)] private float m_HostileBonus = 0.5f;
	[SerializeField, Min(0f)] private float m_SwitchThreshold = TargetSwitchMath.DefaultSwitchThreshold;
	[SerializeField, Min(0f)] private float m_WeaponSuitabilityWeight = TargetSelectionMath.DefaultWeaponSuitabilityWeight;
	[SerializeField, Min(0f)] private float m_MissionBonus = TargetSelectionMath.DefaultMissionBonus;
	[Tooltip("PERF: at most one full selection pass per interval (force events bypass).")]
	[SerializeField, Min(0f)] private float m_MinSelectionIntervalSeconds = TargetSelectionThrottle.DefaultMinIntervalSeconds;
	private float m_LastSelectionTime = -999f;

	[Header("Physics / retain LOS")]
	[SerializeField] private LayerMask m_LayerMask = ~0;
	[SerializeField] private QueryTriggerInteraction m_QueryTriggerInteraction = QueryTriggerInteraction.Ignore;

	[Tooltip("While reload / bolt / malfunction — keep current engage target without FOV (ResolvedMaxRange + LOS still required).")]
	[SerializeField] private bool m_RetainTargetDuringReloadOrMalfunction = true;

	[SerializeField, Range(0.05f, 1f)] private float m_LineOfFireSafetyRadius = 0.35f;
	[SerializeField, Range(0.05f, 1f)] private float m_LineOfFireBlockedRetrySeconds = 0.15f;
	[SerializeField] private bool m_LogLineOfFireSuppression;

	[SerializeField, Min(0f)] private float m_AimPointVelocitySmoothTime = 0.15f;
	[SerializeField, Min(0.01f)] private float m_AimPointMaxProjectionSeconds = 0.5f;

	private readonly Dictionary<Transform, float> m_LineOfFireSuppressedTargets = new Dictionary<Transform, float>();
	// Perf: chest collider per target root (reference is stable, bounds are live).
	// Kills the GetComponentsInChildren walk + array alloc on every revalidate.
	private readonly Dictionary<Transform, Collider> m_RoughCenterColliders = new Dictionary<Transform, Collider>(16);
	// Perf: engageability verdict memoized per frame (death lands next frame;
	// damage path checks IsAlive live). Kills up to 2 GetComponent × contacts per pass.
	private readonly Dictionary<Transform, (bool Value, int Frame)> m_EngageableCache =
		new Dictionary<Transform, (bool Value, int Frame)>(64);
	private readonly CandidateTeamCache m_TeamCache = new CandidateTeamCache();
	private readonly List<(Vector3 from, Vector3 to, bool hitTarget)> m_DebugRays =
		new List<(Vector3, Vector3, bool)>(16);

	private readonly HashSet<Transform> m_LineOfFireSeenRoots = new HashSet<Transform>();
	private readonly List<Transform> m_ExpiredSuppressedKeys = new List<Transform>(8);
	private readonly LineOfFireStateTracker m_LofTracker = new LineOfFireStateTracker();
	private LineOfFireCheck m_LastLineOfFireCheck;
	private LineOfFireStateSnapshot m_LastLofState;

	private RaycastHit[] m_Hits;
	private VisibilityChecker m_VisibilityChecker;

	private Transform m_SelectedTarget;
	private bool m_HasSelectedAimPoint;
	private Vector3 m_SelectedAimPointWorld;
	private bool m_DiagnosticsTargetOverride;
	private bool m_DiagnosticsSelectionSuppressed;
	private Transform m_ForcedPriorityTarget;

	private Transform m_VelocityTrackedTarget;
	private Vector3 m_PreviousAimPointForVelocity;
	private Vector3 m_TargetVelocityEstimate;
	private Vector3 m_LastVelocityRaw;
	private float m_LastAimPointUpdateTime;
	private Transform m_LastLoggedSelected;
	private float m_LastLoggedScore = float.MinValue;
	private TargetSwitchReason m_LastLoggedSwitchReason;
	private Transform m_LastLoggedRunnerUp;
	private readonly System.Text.StringBuilder m_SelectLogScratch = new System.Text.StringBuilder(256);
	private readonly List<ScoredCandidate> m_ScoredScratch = new List<ScoredCandidate>(16);
	private TargetSelectionSnapshot m_LastSelection;
	private TargetSelectionResult m_LastSelectionResult;
	private CombatContactBinding m_LastContactBinding;
	private Transform m_MissionTarget;
	private Transform m_LofHoldTarget;
	private float m_LofHoldStartedAt = -1f;
	private string m_LastSwitchFrom;
	private string m_LastSwitchTo;
	private float m_LastSwitchAt = -1f;
	private bool m_LoggedLofHold;
	private WeaponClassType m_WeaponClassOverride = WeaponClassType.Unknown;
	private float m_EffectiveRangeOverride;
	private bool m_CriticalSelectionPending;
	private bool m_CurrentSelectionIsCritical;
	private SelectedTargetContextSnapshot m_LastSelectedContext;
	private bool m_HasLastSelectedContext;
	#endregion

	private struct SelectedTargetContextSnapshot
	{
		public Transform Target;
		public bool HasAimPoint;
		public Vector3 AimPoint;
		public ObservationState Observation;
		public DetectionState Detection;
		public PerceivedRelationship Relationship;
		public bool HasKnowledge;
		public bool WorldEngageable;
	}

	private struct ScoredCandidate
	{
		public Transform Target;
		public float Score;
		public bool HasAim;
		public Vector3 AimPoint;
	}

	#region Public Properties
	public Transform SelectedTarget => m_SelectedTarget;
	public bool HasSelectedAimPoint => m_HasSelectedAimPoint;
	public Vector3 SelectedAimPointWorld => m_SelectedAimPointWorld;

	public Transform ForcedPriorityTarget
	{
		get => m_ForcedPriorityTarget;
		set
		{
			if (m_ForcedPriorityTarget == value)
				return;
			m_ForcedPriorityTarget = value;
			if (isActiveAndEnabled)
				RequestSelection(true);
		}
	}

	public Vector3 SelectedTargetVelocity
	{
		get
		{
			if (m_VelocityTrackedTarget == m_SelectedTarget && m_SelectedTarget != null)
				return m_TargetVelocityEstimate;
			return Vector3.zero;
		}
	}

	public float LastAimPointUpdateTime => m_LastAimPointUpdateTime;
	public Transform VelocityTrackedTarget => m_VelocityTrackedTarget;
	public TargetSelectionSnapshot LastSelection => m_LastSelection;
	public TargetSelectionResult LastSelectionResult => m_LastSelectionResult;
	public CombatContactBinding LastContactBinding => m_LastContactBinding;

	/// <summary>Attack/Defense TargetEntity bonus. Not ForcedPriority. Not AI.EngageTarget.</summary>
	public Transform MissionTarget
	{
		get => m_MissionTarget;
		set
		{
			if (m_MissionTarget == value)
				return;
			m_MissionTarget = value;
			if (isActiveAndEnabled)
				RequestSelection(true);
		}
	}

	public float SwitchThreshold
	{
		get => m_SwitchThreshold;
		set => m_SwitchThreshold = Mathf.Max(0f, value);
	}

	public WeaponClassType WeaponClassOverride
	{
		get => m_WeaponClassOverride;
		set => m_WeaponClassOverride = value;
	}

	public float EffectiveRangeOverride
	{
		get => m_EffectiveRangeOverride;
		set => m_EffectiveRangeOverride = Mathf.Max(0f, value);
	}

	/// <summary>Reload/misfire retain envelope: current VisionSource ResolvedMaxRange. Not SELECT ranking.</summary>
	public float RetainRangeMeters => ResolveRetainRangeMeters();

	/// <summary>Selected target if it is currently engageable and has a LOS-confirmed aim point.</summary>
	public Transform GetEngageableSelectedTarget()
	{
		if (m_SelectedTarget == null || !m_HasSelectedAimPoint)
			return null;
		return TargetEngageability.IsEngageable(m_SelectedTarget) ? m_SelectedTarget : null;
	}

	/// <summary>World aim point for the engageable selected target. No LastKnown / collider fallback.</summary>
	public bool TryGetEngageableAimPointWorld(out Vector3 _aimPoint)
	{
		if (!m_HasSelectedAimPoint)
		{
			_aimPoint = Vector3.zero;
			return false;
		}

		Transform selected = GetEngageableSelectedTarget();
		if (selected == null)
		{
			_aimPoint = Vector3.zero;
			return false;
		}

		_aimPoint = GetEngageableAimPointWorld(selected);
		return true;
	}

	public Vector3 GetEngageableAimPointWorld()
	{
		Transform selected = GetEngageableSelectedTarget();
		if (selected == null || !m_HasSelectedAimPoint)
			return Vector3.zero;

		return GetEngageableAimPointWorld(selected);
	}

	private Vector3 GetEngageableAimPointWorld(Transform _selected)
	{
		Vector3 basePoint = m_SelectedAimPointWorld;
		if (m_VelocityTrackedTarget == _selected && m_TargetVelocityEstimate.sqrMagnitude > 0.0001f)
		{
			float dt = Mathf.Min(Time.time - m_LastAimPointUpdateTime, m_AimPointMaxProjectionSeconds);
			if (dt > 0.001f)
				basePoint += m_TargetVelocityEstimate * dt;
		}

		return basePoint;
	}

	public bool IsTrackingTarget(Transform _targetRoot)
	{
		if (_targetRoot == null || m_SelectedTarget == null)
			return false;

		return m_SelectedTarget == _targetRoot ||
		       m_SelectedTarget.IsChildOf(_targetRoot) ||
		       _targetRoot.IsChildOf(m_SelectedTarget);
	}

	public bool ShouldReacquireAimAfterSwitch(Transform _previousEngageable, Transform _nextEngageable)
	{
		if (_nextEngageable == null || _nextEngageable == _previousEngageable)
			return false;

		if (_previousEngageable == null)
			return true;

		return TargetEngageability.IsEngageable(_previousEngageable);
	}

	/// <summary>Clear selection without event if empty; invoke null event when had a target.</summary>
	public void ClearSelectionAndNotifyIfHadTarget()
	{
		bool had = m_SelectedTarget != null;
		m_DiagnosticsTargetOverride = false;
		ClearSelection(false);
		if (had)
			SelectedTargetChanged?.Invoke(null);
	}

	/// <summary>
	/// Закрепить цель для диагностики без кадра perception.
	/// </summary>
	public void SetSelectedTargetForDiagnostics(Transform _target, Vector3 _aimPointWorld)
	{
		bool changed = m_SelectedTarget != _target;
		m_DiagnosticsTargetOverride = _target != null;
		m_SelectedTarget = _target;
		m_HasSelectedAimPoint = _target != null;
		m_SelectedAimPointWorld = _aimPointWorld;
		if (changed)
			SelectedTargetChanged?.Invoke(m_SelectedTarget);
		PublishSelectedTargetContext(true);
	}

	/// <summary>
	/// Harness seam: while suppressed, perception/contact selection is ignored and the
	/// diagnostics target remains whatever SetSelectedTargetForDiagnostics set.
	/// </summary>
	public void SetSelectionSuppressedForDiagnostics(bool _suppressed)
	{
		m_DiagnosticsSelectionSuppressed = _suppressed;
	}

	/// <summary>
	/// EditMode / harness: LoF SphereCast must not depend on the currently open scene.
	/// Production combat keeps the serialized mask. 0 = no LoF hits.
	/// </summary>
	public void SetLineOfFireLayerMaskForDiagnostics(LayerMask _mask)
	{
		m_LayerMask = _mask;
	}
	#endregion

	#region Public Events
	public event Action<Transform> SelectedTargetChanged;

	/// <summary>
	/// Selected target combat context changed (aim point, observation/detection,
	/// relationship, knowledge, engagement eligibility, or the target itself).
	/// Bool = semantic/critical edge that must force one G6 refresh.
	/// </summary>
	public event Action<bool> SelectedTargetContextChanged;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_Hits = new RaycastHit[c_RaycastHitBuffer];
		if (m_Perception == null)
			m_Perception = GetComponent<UnitPerception>();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_ObservationSource == null)
			m_ObservationSource = GetComponent<UnitObservationSource>() ?? gameObject.AddComponent<UnitObservationSource>();
		if (m_ContactRegistry == null)
			m_ContactRegistry = GetComponent<DetectionProcessor>();
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();

		m_VisibilityChecker = new VisibilityChecker(transform, m_Hits, m_DebugRays);
		RefreshVisibilityCheckerConfig();
		BindContactRegistryEvents();
	}

	private void OnEnable()
	{
		BindContactRegistryEvents();
	}

	private void OnDisable()
	{
		UnbindContactRegistryEvents();
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Rate-gated selection request. Non-force requests run at most once per
	/// <see cref="m_MinSelectionIntervalSeconds"/>; force bypasses the gate
	/// (priority/mission change, target loss).
	/// </summary>
	public void RequestSelection(bool _force)
	{
		Vector3 origin = m_ObservationSource != null
			? m_ObservationSource.GetOriginWorld()
			: transform.position + Vector3.up * 1.6f;
		RequestSelectionAt(origin, _force);
	}

	public void RequestSelectionAt(Vector3 _visionOrigin, bool _force)
	{
		if (PerformanceIsolation.DisableTargetSelector)
			return;
		if (!TargetSelectionThrottle.ShouldRun(
			    Time.time, m_LastSelectionTime, m_MinSelectionIntervalSeconds, _force))
		{
			PerfDiagWork.TargetSelectSkipped++;
			return;
		}

		m_LastSelectionTime = Time.time;
		bool semantic = _force || m_CriticalSelectionPending;
		m_CriticalSelectionPending = false;
		m_CurrentSelectionIsCritical = semantic;
		try
		{
			SelectFromContactsUnguardedAt(_visionOrigin);
		}
		finally
		{
			m_CurrentSelectionIsCritical = false;
		}
	}

	/// <summary>Run selection from perceived contacts using ObservationSource origin.</summary>
	public void SelectFromPerception()
	{
		RequestSelection(false);
	}

	/// <summary>Run selection against observer-local perceived contacts.</summary>
	public void SelectFromPerception(Vector3 _visionOrigin)
	{
		RequestSelectionAt(_visionOrigin, false);
	}

	public void SelectFromContacts()
	{
		RequestSelection(false);
	}

	public void SelectFromContacts(Vector3 _visionOrigin)
	{
		RequestSelectionAt(_visionOrigin, false);
	}

	private void SelectFromContactsUnguardedAt(Vector3 _visionOrigin)
	{
		// Diagnostics seam owns the target until explicitly cleared.
		if (m_DiagnosticsSelectionSuppressed || m_DiagnosticsTargetOverride)
			return;

		// No contacts and nothing to clear: nothing can be selected.
		if (m_SelectedTarget == null &&
		    m_ContactRegistry != null &&
		    m_ContactRegistry.Contacts.Count == 0)
			return;

		using (InfantryProfilerMarkers.TargetSelect.Auto())
		{
			PerfDiagWork.TargetSelects++;
			PerfDiagCpu.Begin(PerfDiagBucket.TargetSelect);
			PerfDiagAlloc.Begin(PerfDiagAlloc.TargetSelect);
			try
			{
				SelectFromContactsUnguarded(_visionOrigin);
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	private void EnsureBindings()
	{
		DetectionProcessor processor = m_ContactRegistry;
		if (processor == null || processor.gameObject != gameObject)
			TryGetComponent(out processor);

		if (m_ContactRegistry != processor)
		{
			UnbindContactRegistryEvents();
			m_ContactRegistry = processor;
			BindContactRegistryEvents();
		}

		if (m_ObservationSource == null)
			m_ObservationSource = GetComponent<UnitObservationSource>() ??
			                      gameObject.AddComponent<UnitObservationSource>();
		if (m_Perception == null)
			TryGetComponent(out m_Perception);
		if (m_Hits == null)
			m_Hits = new RaycastHit[c_RaycastHitBuffer];
		if (m_VisibilityChecker == null)
			m_VisibilityChecker = new VisibilityChecker(transform, m_Hits, m_DebugRays);
	}

	private void SelectFromContactsUnguarded(Vector3 _visionOrigin)
	{
		EnsureBindings();
		CleanupExpiredSuppressedTargets();
		RefreshVisibilityCheckerConfig();
		ContactSelectionPolicy policy = BuildPolicy();
		ResolveWeaponSuitability(out WeaponClassType weaponClass, out float effectiveRange);
		Transform missionTarget = ResolveMissionTarget();

		Transform previousSelected = m_SelectedTarget;
		bool previousEngageable = previousSelected != null && IsEngageableCached(previousSelected);
		bool previousVisibleNow = false;
		if (previousSelected != null && m_ContactRegistry != null &&
		    m_ContactRegistry.TryGetContact(previousSelected, out PerceivedContact previousContact) &&
		    previousContact != null)
			previousVisibleNow = previousContact.ObservationState == ObservationState.Observed;

		m_SelectLogScratch.Length = 0;

		m_ScoredScratch.Clear();
		IPerceivedContactRegistry registry = m_ContactRegistry;
		if (registry != null)
		{
			foreach (KeyValuePair<Transform, PerceivedContact> pair in registry.Contacts)
			{
				PerceivedContact contact = pair.Value;
				if (contact == null || contact.Target == null)
					continue;
				bool isCurrent = previousSelected != null && contact.Target == previousSelected;
				if (!isCurrent && IsLineOfFireSuppressed(contact.Target))
				{
					AppendReject(contact.Target, "LoFSuppressed");
					continue;
				}
				if (!isCurrent && !TryRevalidateSuppressedTarget(contact.Target, _visionOrigin))
				{
					AppendReject(contact.Target, "LoFRevalidate");
					continue;
				}

				bool worldOk = IsEngageableCached(contact.Target);
				if (IsWorldNonHostile(contact.Target))
				{
					AppendReject(contact.Target, "WorldNonHostile");
					continue;
				}
				if (!ContactSelectionEligibility.Evaluate(
					    contact,
					    worldOk,
					    policy,
					    out ContactSelectionRejectReason reject,
					    contact.CanTarget))
				{
					AppendReject(contact.Target, reject.ToString());
					continue;
				}

				bool hasObservedAim = TargetSelectionMath.TryGetObservedAimPoint(contact, out Vector3 observedAim);
				m_ScoredScratch.Add(new ScoredCandidate
				{
					Target = contact.Target,
					Score = TargetSelectionMath.ScoreWithModifiers(
						contact,
						_visionOrigin,
						policy,
						weaponClass,
						effectiveRange,
						missionTarget),
					HasAim = hasObservedAim,
					AimPoint = observedAim
				});
			}
		}

		int bestIndex = -1;
		int currentIndex = -1;
		float bestScore = float.MinValue;
		float runnerUpScore = float.MinValue;
		Transform runnerUp = null;
		for (int i = 0; i < m_ScoredScratch.Count; i++)
		{
			ScoredCandidate scored = m_ScoredScratch[i];
			if (scored.Target == previousSelected)
				currentIndex = i;

			if (scored.Score > bestScore)
			{
				if (bestIndex >= 0)
				{
					runnerUp = m_ScoredScratch[bestIndex].Target;
					runnerUpScore = bestScore;
				}

				bestScore = scored.Score;
				bestIndex = i;
				continue;
			}

			if (scored.Score > runnerUpScore)
			{
				runnerUpScore = scored.Score;
				runnerUp = scored.Target;
			}
		}

		bool currentEligible = currentIndex >= 0 && previousEngageable;
		float currentScore = currentIndex >= 0 ? m_ScoredScratch[currentIndex].Score : float.MinValue;
		Transform best = bestIndex >= 0 ? m_ScoredScratch[bestIndex].Target : null;
		float candidateScore = bestIndex >= 0 ? bestScore : float.MinValue;

		if (previousSelected != null && m_HasSelectedAimPoint)
		{
			Transform probe = previousSelected;
			Vector3 probeAim = m_SelectedAimPointWorld;
			bool probeHas = true;
			if (CheckAndSuppressBlockedTarget(
				    ref probe,
				    ref probeAim,
				    ref probeHas,
				    GetFireOriginForLofCheck(_visionOrigin)))
			{
				BeginLofHold(previousSelected);
				m_HasSelectedAimPoint = false;
			}
			else if (m_LofHoldTarget == previousSelected)
				ClearLofHold();
		}

		TargetSelectionResult decided = TargetSelectionResultMath.Decide(
			TargetKey(previousSelected),
			currentEligible,
			currentEligible ? currentScore : TargetSelectionResultMath.Unscored,
			TargetKey(best),
			best != null ? candidateScore : float.MinValue,
			policy.SwitchThreshold,
			previousVisibleNow);

		bool currentKnown = previousSelected != null &&
		                    (currentIndex >= 0 || previousEngageable || previousVisibleNow);
		float lofElapsed = currentKnown ? CurrentLofHoldElapsed() : 0f;
		bool currentLof = previousSelected != null && IsLineOfFireSuppressed(previousSelected);
		float sinceSwitch = m_LastSwitchAt < 0f ? 99f : Time.time - m_LastSwitchAt;
		bool bestVisible = false;
		if (best != null && m_ContactRegistry != null &&
		    m_ContactRegistry.TryGetContact(best, out PerceivedContact bestContact) &&
		    bestContact != null)
			bestVisible = bestContact.ObservationState == ObservationState.Observed;

		decided = TargetPersistenceMath.Apply(
			in decided,
			currentKnown,
			currentLof,
			lofElapsed,
			bestVisible,
			m_LastSwitchFrom,
			m_LastSwitchTo,
			sinceSwitch);

		Transform newTarget;
		switch (decided.Decision)
		{
			case TargetSelectionDecision.Keep:
				newTarget = previousSelected;
				break;
			case TargetSelectionDecision.Switch:
				newTarget = best;
				break;
			default:
				newTarget = null;
				break;
		}

		int chosenIndex = IndexOfScored(newTarget);
		bool hasAim = chosenIndex >= 0 && m_ScoredScratch[chosenIndex].HasAim;
		Vector3 aimPoint = hasAim ? m_ScoredScratch[chosenIndex].AimPoint : Vector3.zero;
		float selectedScore = chosenIndex >= 0 ? m_ScoredScratch[chosenIndex].Score : float.MinValue;
		if (decided.Decision == TargetSelectionDecision.Keep && chosenIndex < 0)
		{
			hasAim = m_HasSelectedAimPoint;
			aimPoint = m_SelectedAimPointWorld;
			selectedScore = currentIndex >= 0 ? currentScore : selectedScore;
		}

		if (decided.Decision == TargetSelectionDecision.Switch && currentEligible && previousSelected != newTarget)
		{
			runnerUp = previousSelected;
			runnerUpScore = currentScore;
		}
		else if (decided.Decision == TargetSelectionDecision.Keep &&
		         decided.SwitchReason == TargetSwitchReason.Hysteresis &&
		         best != newTarget)
		{
			runnerUp = best;
			runnerUpScore = bestScore;
		}

		TargetClearReason postClear = TargetClearReason.None;
		TargetSwitchReason postSwitch = TargetSwitchReason.None;
		if (newTarget != null && hasAim)
		{
			Vector3 fireOrigin = GetFireOriginForLofCheck(_visionOrigin);
			if (CheckAndSuppressBlockedTarget(ref newTarget, ref aimPoint, ref hasAim, fireOrigin))
			{
				hasAim = false;
				aimPoint = Vector3.zero;
				bool hold = TargetPersistenceMath.IsHoldActive(
					previousSelected != null && newTarget == previousSelected,
					true,
					CurrentLofHoldElapsed());
				if (hold || (previousSelected != null && newTarget == previousSelected))
				{
					newTarget = previousSelected;
					postClear = TargetClearReason.None;
					if (hold)
						postSwitch = TargetSwitchReason.LoFHold;
					BeginLofHold(previousSelected);
				}
				else if (TargetPersistenceMath.ShouldClearSelectionForLof(currentKnown, hold))
				{
					newTarget = null;
					selectedScore = float.MinValue;
					postClear = TargetClearReason.LoFSuppressed;
					ClearLofHold();
				}
				else
				{
					hasAim = false;
					postClear = TargetClearReason.None;
				}
			}
			else
				ClearLofHold();
		}

		if (TryRetainEngageTargetDuringWeaponMaintenance(_visionOrigin, ref newTarget, ref aimPoint, ref hasAim))
		{
			postSwitch = TargetSwitchReason.WeaponMaintenanceRetain;
			postClear = TargetClearReason.None;
			int retainIndex = IndexOfScored(newTarget);
			if (retainIndex >= 0)
				selectedScore = m_ScoredScratch[retainIndex].Score;
		}

		if (TryApplyForcedPriority(_visionOrigin, ref newTarget, ref aimPoint, ref hasAim) &&
		    newTarget != previousSelected)
		{
			postSwitch = TargetSwitchReason.ForcedPriority;
			postClear = TargetClearReason.None;
			int forcedIndex = IndexOfScored(newTarget);
			selectedScore = forcedIndex >= 0
				? m_ScoredScratch[forcedIndex].Score
				: TargetSelectionResultMath.Unscored;
		}

		float previousScoreForResult = currentIndex >= 0
			? currentScore
			: TargetSelectionResultMath.Unscored;
		TargetSelectionResult result = TargetSelectionResultMath.FromFinalTargets(
			TargetKey(previousSelected),
			previousScoreForResult,
			TargetKey(newTarget),
			newTarget != null ? selectedScore : TargetSelectionResultMath.ClearedScore,
			in decided,
			postSwitch,
			postClear);
		result.PreviousTarget = previousSelected != null ? UnitActionLog.Slot(previousSelected) : null;
		result.SelectedTarget = newTarget != null ? UnitActionLog.Slot(newTarget) : null;

		bool changed = newTarget != previousSelected;
		if (changed)
		{
			m_LastSwitchFrom = TargetKey(previousSelected);
			m_LastSwitchTo = TargetKey(newTarget);
			m_LastSwitchAt = Time.time;
			PerfDiagWork.TargetSelectionSwitches++;
			ClearLofHold();
		}
		m_SelectedTarget = newTarget;
		m_HasSelectedAimPoint = newTarget != null && hasAim;
		m_SelectedAimPointWorld = m_HasSelectedAimPoint ? aimPoint : Vector3.zero;

		UnitDiagnosticTrace trace = null;
		if (UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing)
			trace = UnitDiagnosticTrace.Get(this);
		else
			TryGetComponent(out trace);
		if (trace != null)
		{
			trace.NoteSelectedTarget(newTarget, changed);
			result = TargetSelectionResultMath.WithDecisionId(in result, trace.CurrentOrBeginDecision());
		}

		m_LastSelectionResult = result;
		m_LastContactBinding = result.Decision == TargetSelectionDecision.Clear
			? FireContactConsistencyMath.Invalidate(
				FireContactConsistencyMath.Bind(result.DecisionId, TargetKey(previousSelected)))
			: FireContactConsistencyMath.Bind(result.DecisionId, TargetKey(newTarget));

		m_LastSelection = new TargetSelectionSnapshot
		{
			Selected = newTarget,
			RunnerUp = runnerUp,
			SelectedScore = newTarget != null ? selectedScore : 0f,
			RunnerUpScore = runnerUp != null ? runnerUpScore : 0f,
			CurrentScore = previousSelected != null && currentIndex >= 0 ? currentScore : 0f,
			CandidateScore = best != null ? candidateScore : 0f,
			SwitchThreshold = policy.SwitchThreshold,
			Switched = changed,
			SwitchReason = result.Decision == TargetSelectionDecision.Clear
				? TargetSwitchReason.None
				: result.SwitchReason,
			Engageable = newTarget != null && hasAim && TargetEngageability.IsEngageable(newTarget),
			HasAimPoint = hasAim,
			ScoredCount = m_ScoredScratch.Count,
			RegistryCount = registry != null ? registry.Contacts.Count : 0,
			RejectSummary = m_SelectLogScratch.ToString()
		};

		if (changed)
			SelectedTargetChanged?.Invoke(m_SelectedTarget);
		PublishSelectedTargetContext(m_CurrentSelectionIsCritical);

		LogSelectionIfNeeded(
			previousSelected,
			newTarget,
			selectedScore,
			hasAim,
			aimPoint,
			runnerUp,
			runnerUpScore,
			currentIndex >= 0 ? currentScore : 0f,
			best != null ? candidateScore : 0f,
			policy.SwitchThreshold,
			in result);

		UpdateTargetVelocityEstimate(newTarget, aimPoint, hasAim);
	}

	public void ClearSelection(bool _invokeEvent)
	{
		bool had = m_SelectedTarget != null;
		string previousKey = TargetKey(m_SelectedTarget);
		m_SelectedTarget = null;
		m_HasSelectedAimPoint = false;
		m_SelectedAimPointWorld = Vector3.zero;
		m_VelocityTrackedTarget = null;
		m_TargetVelocityEstimate = Vector3.zero;
		m_LastVelocityRaw = Vector3.zero;
		m_PreviousAimPointForVelocity = Vector3.zero;

		if (had)
		{
			PublishSelectedTargetContext(true);
			PerfDiagWork.TargetSelectionSwitches++;
			m_LastSelectionResult = TargetSelectionResultMath.Clear(
				previousKey,
				m_LastSelectionResult.SelectedScore,
				TargetClearReason.CurrentTargetInvalid);
			m_LastContactBinding = FireContactConsistencyMath.Invalidate(in m_LastContactBinding);
			if (_invokeEvent)
				SelectedTargetChanged?.Invoke(null);
		}
	}

	public void SuppressCurrentTargetForLineOfFire(float _seconds)
	{
		Transform currentTarget = m_SelectedTarget;
		if (currentTarget == null)
			return;

		float expireTime = Time.time + Mathf.Max(0f, _seconds);
		m_LineOfFireSuppressedTargets[currentTarget] = expireTime;
		m_HasSelectedAimPoint = false;
		BeginLofHold(currentTarget);

		if (m_LogLineOfFireSuppression)
			Debug.Log($"[LoFSup] {name}: HOLD '{currentTarget.name}' for {_seconds:F2}s (expire={expireTime:F2})", this);
		if (UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing)
		{
			UnitDiagnosticTrace.Get(this)?.NoteSelectedTarget(currentTarget, false);
			var lofContext = new DiagnosticTargetSelectContext
			{
				OldTarget = UnitActionLog.Slot(currentTarget),
				NewTarget = UnitActionLog.Slot(currentTarget),
				LofSuppressed = true,
				Switched = false,
				SwitchReason = TargetSwitchReason.LoFHold,
				CombatSelectedTarget = UnitActionLog.Slot(currentTarget),
				AimPointValid = false,
				Los = false
			};
			UnitDiagnosticTarget.EmitHold(this, in lofContext);
			UnitActionLog.Write(
				this,
				UnitActionLog.Select,
				"lofHold tgt=" + UnitActionLog.Slot(currentTarget) + " sec=" + UnitActionLog.F2(_seconds));
		}
	}

	public bool IsLineOfFireSuppressed(Transform _candidate)
	{
		if (_candidate == null)
			return false;

		if (m_LineOfFireSuppressedTargets.TryGetValue(_candidate, out float expireTime) && Time.time < expireTime)
			return true;

		return false;
	}

	private void BeginLofHold(Transform _target)
	{
		if (_target == null)
			return;
		if (m_LofHoldTarget != _target)
		{
			m_LofHoldTarget = _target;
			m_LofHoldStartedAt = Time.time;
			m_LoggedLofHold = false;
		}
	}

	private void ClearLofHold()
	{
		m_LofHoldTarget = null;
		m_LofHoldStartedAt = -1f;
		m_LoggedLofHold = false;
	}

	private float CurrentLofHoldElapsed()
	{
		if (m_LofHoldTarget == null || m_LofHoldStartedAt < 0f)
			return 0f;
		return Mathf.Max(0f, Time.time - m_LofHoldStartedAt);
	}

	/// <summary>Harness / interrupt reset. Production combat uses timed retry, not this.</summary>
	public void ClearLineOfFireSuppression()
	{
		m_LineOfFireSuppressedTargets.Clear();
	}
	#endregion

	#region Private Methods
	private void AppendReject(Transform _target, string _reason)
	{
		if (m_SelectLogScratch.Length > 180)
			return;
		if (m_SelectLogScratch.Length > 0)
			m_SelectLogScratch.Append(',');
		m_SelectLogScratch.Append(UnitActionLog.Slot(_target)).Append(':').Append(_reason);
	}

	private bool IsWorldNonHostile(Transform _target)
	{
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_Team == null)
			return false;
		if (!m_TeamCache.TryGetTeamId(_target, out UnitTeamId other))
			return false;
		return !UnitTeam.AreHostile(m_Team.Team, other);
	}

	private void LogSelectionIfNeeded(
		Transform _oldTarget,
		Transform _newTarget,
		float _selectedScore,
		bool _hasAim,
		Vector3 _aimPoint,
		Transform _runnerUp,
		float _runnerUpScore,
		float _currentScore,
		float _candidateScore,
		float _switchThreshold,
		in TargetSelectionResult _result)
	{
		bool changed = _newTarget != _oldTarget;
		bool hysteresisHold = _result.Decision == TargetSelectionDecision.Keep &&
		                      _result.SwitchReason == TargetSwitchReason.Hysteresis &&
		                      _runnerUp != null;
		bool hysteresisLog = hysteresisHold &&
		                     (_result.SwitchReason != m_LastLoggedSwitchReason || _runnerUp != m_LastLoggedRunnerUp);
		bool scoreShift = _newTarget != null &&
		                  _newTarget == m_LastLoggedSelected &&
		                  m_LastLoggedScore > float.MinValue / 4f &&
		                  Mathf.Abs(_selectedScore - m_LastLoggedScore) >= 1f;
		bool clearLog = _result.Decision == TargetSelectionDecision.Clear && _oldTarget != null;
		bool holdKeep = _result.Decision == TargetSelectionDecision.Keep &&
		                _result.SwitchReason == TargetSwitchReason.LoFHold;
		bool pingPongKeep = _result.Decision == TargetSelectionDecision.Keep &&
		                    _result.SwitchReason == TargetSwitchReason.PingPongHold;
		if (!changed && !scoreShift && !hysteresisLog && !clearLog && !holdKeep && !pingPongKeep)
			return;
		if (holdKeep && m_LoggedLofHold)
			return;
		if (holdKeep)
			m_LoggedLofHold = true;

		m_LastLoggedSelected = _newTarget;
		m_LastLoggedScore = _selectedScore;
		m_LastLoggedSwitchReason = _result.SwitchReason;
		m_LastLoggedRunnerUp = _runnerUp;
		bool engageable = _newTarget != null && _hasAim && TargetEngageability.IsEngageable(_newTarget);
		string payload = "selected=" + (_newTarget != null ? UnitActionLog.Slot(_newTarget) : "none") +
		                 " score=" + (_newTarget != null
			                 ? UnitActionLog.F2(_selectedScore)
			                 : TargetSelectionResultMath.FormatScore(_result.SelectedScore)) +
		                 " engageable=" + (engageable ? "1" : "0") +
		                 " aim=" + (_hasAim ? "1" : "0") +
		                 " switch=" + (changed ? "1" : "0") +
		                 " decision=" + _result.Decision +
		                 " switchReason=" + _result.SwitchReason +
		                 " reason=" + _result.Reason +
		                 " currentScore=" + UnitActionLog.F2(_currentScore) +
		                 " candidateScore=" + UnitActionLog.F2(_candidateScore) +
		                 " switchThreshold=" + UnitActionLog.F2(_switchThreshold) +
		                 " " + TargetSelectionResultMath.Format(in _result);
		if (changed)
			payload += " retainRange=" + UnitActionLog.F1(ResolveRetainRangeMeters());
		if (_hasAim)
			payload += " aimPt=" + UnitActionLog.Vec(_aimPoint);
		if (_runnerUp != null)
			payload += " runnerUp=" + UnitActionLog.Slot(_runnerUp) + ":" + UnitActionLog.F2(_runnerUpScore);
		if (m_SelectLogScratch.Length > 0)
			payload += " rejected=" + m_SelectLogScratch;
		UnitDiagnosticLog.Write(this, UnitActionLog.Select, payload);

		Transform aiTarget = null;
		if (TryGetComponent(out UnitAIController ai))
			aiTarget = ai.CurrentEngageTarget;
		PerceivedContact contact = null;
		Transform contactTarget = _newTarget != null ? _newTarget : _oldTarget;
		if (contactTarget != null && TryGetComponent(out DetectionProcessor registry))
			registry.TryGetContact(contactTarget, out contact);
		bool mismatch = TargetCombatMismatch.IsMismatch(aiTarget, _newTarget);
		bool lof = _newTarget != null && IsLineOfFireSuppressed(_newTarget);
		bool oldVisible = false;
		if (_oldTarget != null && TryGetComponent(out DetectionProcessor oldReg) &&
		    oldReg.TryGetContact(_oldTarget, out PerceivedContact oldContact) &&
		    oldContact != null)
			oldVisible = oldContact.ObservationState == ObservationState.Observed;
		var selectContext = new DiagnosticTargetSelectContext
		{
			OldTarget = _oldTarget != null ? UnitActionLog.Slot(_oldTarget) : "none",
			NewTarget = _newTarget != null ? UnitActionLog.Slot(_newTarget) : "none",
			OldScore = _currentScore,
			NewScore = _newTarget != null ? _selectedScore : _result.SelectedScore,
			SwitchThreshold = _switchThreshold,
			AiEngageTarget = aiTarget != null ? UnitActionLog.Slot(aiTarget) : "none",
			CombatSelectedTarget = _newTarget != null ? UnitActionLog.Slot(_newTarget) : "none",
			VisibleNow = contact != null && contact.ObservationState == ObservationState.Observed,
			OldVisible = oldVisible,
			OldLof = _oldTarget != null && IsLineOfFireSuppressed(_oldTarget),
			NewLof = lof,
			AimPointValid = _hasAim,
			Los = _hasAim,
			LofSuppressed = lof || holdKeep || _result.ClearReason == TargetClearReason.LoFSuppressed,
			Relationship = contact != null ? contact.Relationship : PerceivedRelationship.Unknown,
			Identity = contact != null ? contact.Identity : PerceivedIdentity.Unknown,
			CurrentValid = _oldTarget != null && _currentScore > float.MinValue / 4f,
			Switched = changed,
			SwitchReason = _result.SwitchReason,
			Mismatch = mismatch
		};

		if (_result.Decision == TargetSelectionDecision.Clear && _oldTarget != null)
		{
			UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(this);
			var clearContext = new DiagnosticTargetClearContext
			{
				Unit = UnitActionLog.Slot(this),
				DecisionId = _result.DecisionId,
				EngagementId = trace != null ? trace.EngagementId : UnitDiagnosticTrace.EmptyEngagement,
				OldTarget = UnitActionLog.Slot(_oldTarget),
				Reason = _result.Reason,
				OldScore = _result.PreviousScore,
				VisibleNow = contact != null && contact.ObservationState == ObservationState.Observed,
				AimPointValid = _hasAim,
				Los = _hasAim
			};
			if (_result.ClearReason == TargetClearReason.LoFSuppressed)
				UnitDiagnosticLineOfFire.CopyIntoClear(ref clearContext, in m_LastLineOfFireCheck, in m_LastLofState);
			UnitDiagnosticTarget.EmitClear(this, in clearContext);
			if (_result.ClearReason == TargetClearReason.LoFSuppressed)
				UnitDiagnosticCounters.AddTarget("LoFSuppressedClear");
			UnitDiagnosticLog.Write(this, UnitActionLog.TargetSelect, TargetSelectionResultMath.Format(in _result));
			if (mismatch)
				UnitDiagnosticCounters.AddTarget("AICombatMismatch");
		}
		else if (holdKeep || pingPongKeep)
			UnitDiagnosticTarget.EmitHold(this, in selectContext);
		else
			UnitDiagnosticTarget.Emit(this, in selectContext);

		if (_newTarget != null && selectContext.VisibleNow)
			UnitDiagnosticCombatRange.NoteFromActor(this, DiagnosticCombatRangeKind.FireCandidate, _newTarget);
		if (_newTarget != null && selectContext.Los)
			UnitDiagnosticCombatRange.NoteFromActor(this, DiagnosticCombatRangeKind.Los, _newTarget);

		DiagnosticTargetRelationContext relation = TargetCombatMismatch.Diagnose(
			aiTarget,
			_newTarget,
			_result.DecisionId);
		UnitDiagnosticTarget.EmitRelation(this, in relation);
	}

	private void PublishSelectedTargetContext(bool _semantic)
	{
		SelectedTargetContextSnapshot next = CaptureSelectedTargetContext();
		bool changed = !m_HasLastSelectedContext ||
		               !ContextEquals(m_LastSelectedContext, next);
		if (!changed && !_semantic)
			return;

		m_LastSelectedContext = next;
		m_HasLastSelectedContext = true;
		SelectedTargetContextChanged?.Invoke(_semantic);
	}

	private SelectedTargetContextSnapshot CaptureSelectedTargetContext()
	{
		PerceivedContact contact = null;
		bool hasContact = m_SelectedTarget != null &&
		                  m_ContactRegistry != null &&
		                  m_ContactRegistry.TryGetContact(m_SelectedTarget, out contact) &&
		                  contact != null;
		if (!hasContact)
		{
			return new SelectedTargetContextSnapshot
			{
				Target = m_SelectedTarget,
				HasAimPoint = m_HasSelectedAimPoint,
				AimPoint = m_SelectedAimPointWorld,
				Observation = ObservationState.Lost,
				Detection = DetectionState.Undetected,
				Relationship = PerceivedRelationship.Unknown,
				HasKnowledge = false,
				WorldEngageable = false
			};
		}

		return new SelectedTargetContextSnapshot
		{
			Target = m_SelectedTarget,
			HasAimPoint = m_HasSelectedAimPoint,
			AimPoint = m_SelectedAimPointWorld,
			Observation = contact.ObservationState,
			Detection = contact.State,
			Relationship = contact.Relationship,
			HasKnowledge = contact.HasKnowledge,
			WorldEngageable = IsEngageableCached(m_SelectedTarget)
		};
	}

	private static bool ContextEquals(
		in SelectedTargetContextSnapshot _a,
		in SelectedTargetContextSnapshot _b)
	{
		if (_a.Target != _b.Target ||
		    _a.HasAimPoint != _b.HasAimPoint ||
		    _a.Observation != _b.Observation ||
		    _a.Detection != _b.Detection ||
		    _a.Relationship != _b.Relationship ||
		    _a.HasKnowledge != _b.HasKnowledge ||
		    _a.WorldEngageable != _b.WorldEngageable)
			return false;

		const float aimEpsilon = 0.05f;
		return (_a.AimPoint - _b.AimPoint).sqrMagnitude <= aimEpsilon * aimEpsilon;
	}

	private int IndexOfScored(Transform _target)
	{
		if (_target == null)
			return -1;
		for (int i = 0; i < m_ScoredScratch.Count; i++)
		{
			if (m_ScoredScratch[i].Target == _target)
				return i;
		}

		return -1;
	}

	/// <summary>Stable id for Decide. Slot names can collide when EntityId is unset in EditMode.</summary>
	private static string TargetKey(Transform _target)
	{
		return _target != null ? _target.GetEntityId().ToString() : null;
	}

	private void BindContactRegistryEvents()
	{
		if (m_ContactRegistry == null)
			m_ContactRegistry = GetComponent<DetectionProcessor>();
		if (m_ContactRegistry == null)
			return;

		m_ContactRegistry.ContactsChanged -= HandleContactsChanged;
		m_ContactRegistry.ContactsChanged += HandleContactsChanged;
		m_ContactRegistry.CriticalContactsChanged -= HandleCriticalContactsChanged;
		m_ContactRegistry.CriticalContactsChanged += HandleCriticalContactsChanged;
	}

	private void UnbindContactRegistryEvents()
	{
		if (m_ContactRegistry == null)
			return;
		m_ContactRegistry.ContactsChanged -= HandleContactsChanged;
		m_ContactRegistry.CriticalContactsChanged -= HandleCriticalContactsChanged;
	}

	private void HandleContactsChanged()
	{
		// A critical raise is followed by CriticalContactsChanged in the same
		// event; let it own the single forced selection pass.
		if (m_ContactRegistry != null && m_ContactRegistry.LastContactsChangeWasCritical)
			return;
		RequestSelection(false);
	}

	private void HandleCriticalContactsChanged()
	{
		m_CriticalSelectionPending = true;
		RequestSelection(true);
	}

	private ContactSelectionPolicy BuildPolicy()
	{
		return new ContactSelectionPolicy
		{
			ExcludeFriendly = m_ExcludeFriendly,
			ExcludeNeutralIdentity = m_ExcludeNeutralIdentity,
			AllowUnknown = m_AllowUnknownIdentity,
			StaleEligible = m_StaleEligible,
			StaleThreshold = m_MemoryStaleThreshold,
			ObservedBonus = m_ObservedBonus,
			ConfidenceWeight = m_ConfidenceWeight,
			ThreatWeight = m_ThreatWeight,
			DistanceWeight = m_DistanceWeight,
			StalePenalty = m_StalePenalty,
			HostileBonus = m_HostileBonus,
			SwitchThreshold = m_SwitchThreshold,
			WeaponSuitabilityWeight = m_WeaponSuitabilityWeight,
			MissionBonus = m_MissionBonus
		};
	}

	private void RefreshVisibilityCheckerConfig()
	{
		if (m_VisibilityChecker == null)
			return;
		m_VisibilityChecker.Configure(m_LayerMask, m_QueryTriggerInteraction, ResolveRetainRangeMeters(), false);
	}

	private float ResolveRetainRangeMeters()
	{
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();
		float resolved = m_Vision != null ? m_Vision.ResolvedMaxRange : UnitVisionProfile.BaseRangeMeters;
		return CombatRetainMath.ResolveRetainRangeMeters(resolved);
	}

	private Vector3 GetFireOriginForLofCheck(Vector3 _fallbackOrigin)
	{
		if (m_Equipment != null)
		{
			EquippedWeapon weapon = m_Equipment.EquippedWeapon;
			if (weapon != null && weapon.FireOriginTransform != null)
				return weapon.FireOriginTransform.position;
		}

		return _fallbackOrigin;
	}

	private bool CheckAndSuppressBlockedTarget(
		ref Transform _target,
		ref Vector3 _aimPoint,
		ref bool _hasAimPoint,
		Vector3 _origin)
	{
#if UNITY_EDITOR
		if (!Application.isPlaying)
			return false;
#endif
		if (!_hasAimPoint)
			return false;
		if (m_Hits == null)
			return false;

		LineOfFireCheck check = LineOfFireQuery.Evaluate(
			transform,
			m_Team != null ? m_Team.Team : UnitTeamId.Player,
			_target,
			_origin,
			_aimPoint,
			m_LineOfFireSafetyRadius,
			m_LayerMask,
			m_QueryTriggerInteraction,
			m_Hits,
			m_LineOfFireSeenRoots,
			LineOfFirePolicy.TargetSelection);
		m_LastLineOfFireCheck = check;
		m_LastLofState = m_LofTracker.Note(check.Result, Time.time);
		check.ClearClass = LineOfFireQuery.ClassifyClear(in check, m_LastLofState.ConsecutiveSuppressedTicks);
		m_LastLineOfFireCheck = check;

		string targetSlot = _target != null ? UnitActionLog.Slot(_target) : "none";
		bool log = UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing;
		if (log && (check.Result == LineOfFireResult.Suppressed || m_LastLofState.Changed))
			UnitDiagnosticLineOfFire.EmitCheck(this, in check, in m_LastLofState, targetSlot);
		if (log && m_LastLofState.Changed)
			UnitDiagnosticLineOfFire.EmitState(this, in m_LastLofState, in check, targetSlot);

		if (check.Result != LineOfFireResult.Suppressed)
			return false;

		m_LineOfFireSuppressedTargets[_target] = Time.time + m_LineOfFireBlockedRetrySeconds;
		return true;
	}

	private void CleanupExpiredSuppressedTargets()
	{
		if (m_LineOfFireSuppressedTargets.Count == 0)
			return;

		float now = Time.time;
		m_ExpiredSuppressedKeys.Clear();
		foreach (var kvp in m_LineOfFireSuppressedTargets)
		{
			if (kvp.Key == null || kvp.Value <= now)
				m_ExpiredSuppressedKeys.Add(kvp.Key);
		}

		for (int i = 0; i < m_ExpiredSuppressedKeys.Count; i++)
			m_LineOfFireSuppressedTargets.Remove(m_ExpiredSuppressedKeys[i]);

		// Stale cache entries self-heal on access (destroyed == null
		// re-resolves); purge the unreachable rest so the dicts cannot grow
		// without bound across long battles.
		if (m_RoughCenterColliders.Count > 64 || m_EngageableCache.Count > 128)
		{
			m_ExpiredSuppressedKeys.Clear();
			foreach (var kvp in m_RoughCenterColliders)
			{
				if (kvp.Key == null || kvp.Value == null)
					m_ExpiredSuppressedKeys.Add(kvp.Key);
			}

			for (int i = 0; i < m_ExpiredSuppressedKeys.Count; i++)
				m_RoughCenterColliders.Remove(m_ExpiredSuppressedKeys[i]);

			m_ExpiredSuppressedKeys.Clear();
			foreach (var kvp in m_EngageableCache)
			{
				if (kvp.Key == null)
					m_ExpiredSuppressedKeys.Add(kvp.Key);
			}

			for (int i = 0; i < m_ExpiredSuppressedKeys.Count; i++)
				m_EngageableCache.Remove(m_ExpiredSuppressedKeys[i]);

			m_TeamCache.PurgeUnreachable();
		}
	}

	private bool TryRevalidateSuppressedTarget(Transform _candidate, Vector3 _origin)
	{
		if (_candidate == null || !m_LineOfFireSuppressedTargets.TryGetValue(_candidate, out float expireTime))
			return true;

		if (Time.time < expireTime)
			return true;

		m_LineOfFireSuppressedTargets.Remove(_candidate);

		Vector3 targetCenter = GetCandidateRoughCenter(_candidate);
		LineOfFireCheck check = LineOfFireQuery.Evaluate(
			transform,
			m_Team != null ? m_Team.Team : UnitTeamId.Player,
			_candidate,
			_origin,
			targetCenter,
			m_LineOfFireSafetyRadius,
			m_LayerMask,
			m_QueryTriggerInteraction,
			m_Hits,
			m_LineOfFireSeenRoots,
			LineOfFirePolicy.TargetSelection);
		if (check.Result != LineOfFireResult.Suppressed)
			return true;

		m_LineOfFireSuppressedTargets[_candidate] = Time.time + m_LineOfFireBlockedRetrySeconds;
		return false;
	}

	private bool IsEngageableCached(Transform _target)
	{
		if (_target == null)
			return false;
		int frame = Time.frameCount;
		if (m_EngageableCache.TryGetValue(_target, out (bool Value, int Frame) cached) && cached.Frame == frame)
			return cached.Value;
		bool value = TargetEngageability.IsEngageable(_target);
		m_EngageableCache[_target] = (value, frame);
		return value;
	}

	private Vector3 GetCandidateRoughCenter(Transform _candidate)
	{
		if (_candidate != null &&
		    m_RoughCenterColliders.TryGetValue(_candidate, out Collider cached) &&
		    cached != null)
			return cached.bounds.center;

		UnitBodyHitZone[] zones = _candidate.GetComponentsInChildren<UnitBodyHitZone>(true);
		if (zones != null && zones.Length > 0 &&
		    UnitBodyHitZoneVisionUtility.TryGetCombinedBounds(zones, out Bounds combined))
			return combined.center;

		Collider body = UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(zones, BodyPartType.Chest)
			?? UnitBodyHitZoneVisionUtility.TryGetFirstCollider(zones)
			?? _candidate.GetComponentInChildren<Collider>();
		if (body != null)
		{
			m_RoughCenterColliders[_candidate] = body;
			return body.bounds.center;
		}

		if (_candidate.TryGetComponent(out ShootingRangeTarget rangeTarget) && rangeTarget.TargetCollider != null)
			return rangeTarget.TargetCollider.bounds.center;

		return _candidate.position;
	}

	private bool IsWeaponMaintenanceActive()
	{
		if (m_ReloadController != null && m_ReloadController.IsReloadBusy)
			return true;
		return m_WeaponRuntime != null && m_WeaponRuntime.TransientState.HasActiveMalfunction;
	}

	private bool TryRetainEngageTargetDuringWeaponMaintenance(
		Vector3 _origin,
		ref Transform _newTarget,
		ref Vector3 _aimPoint,
		ref bool _hasAimPoint)
	{
		if (!m_RetainTargetDuringReloadOrMalfunction || !IsWeaponMaintenanceActive() || m_SelectedTarget == null)
			return false;

		if (!IsContactEligibleForSelection(m_SelectedTarget))
			return false;

		if (!TryRevalidateRetainedEngageTarget(m_SelectedTarget, _origin, out Vector3 retainedAim, out bool retainedHasAim))
			return false;

		_newTarget = m_SelectedTarget;
		_aimPoint = retainedAim;
		_hasAimPoint = retainedHasAim;
		return true;
	}

	private bool TryRevalidateRetainedEngageTarget(
		Transform _targetRoot,
		Vector3 _origin,
		out Vector3 _aimPoint,
		out bool _hasAimPoint)
	{
		_aimPoint = Vector3.zero;
		_hasAimPoint = false;

		if (!TargetEngageability.IsEngageable(_targetRoot))
			return false;
		if (IsLineOfFireSuppressed(_targetRoot))
			return false;
		if (!TryRevalidateSuppressedTarget(_targetRoot, _origin))
			return false;

		RefreshVisibilityCheckerConfig();
		float retainRange = ResolveRetainRangeMeters();

		if (m_Perception != null &&
		    m_Perception.TryGetObservation(_targetRoot, out VisionObservation observed) &&
		    observed.IsVisible)
		{
			float distance = Mathf.Sqrt(Mathf.Max(0f, observed.DistanceSq));
			if (!CombatRetainMath.CanRetainAtDistance(distance, retainRange))
				return false;
			if (!observed.HasAimPoint)
				return false;
			_aimPoint = observed.AimPoint;
			_hasAimPoint = true;
			return true;
		}

		if (m_VisibilityChecker == null)
			return false;

		// Stepped single-sensor ladder (chest → crown → flanks), same as the
		// scan path. Hit zones are damage-only; the sensor reads geometry.
		UnitBodyHitZone[] zones = _targetRoot.GetComponentsInChildren<UnitBodyHitZone>(true);
		Collider chest =
			UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(zones, BodyPartType.Chest)
			?? UnitBodyHitZoneVisionUtility.TryGetFirstCollider(zones)
			?? _targetRoot.GetComponentInChildren<Collider>();
		Collider head = UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(zones, BodyPartType.Head);
		if (chest == null && head == null)
			return false;

		if (!m_VisibilityChecker.TryResolveSteppedAimPoint(
			    _origin,
			    _targetRoot,
			    chest,
			    head,
			    out Vector3 aimPoint,
			    out _,
			    out _,
			    out bool steppedExhausted))
			return false;

		if (!CombatRetainMath.CanRetainAtDistance(Vector3.Distance(_origin, aimPoint), retainRange))
			return false;

		_aimPoint = aimPoint;
		_hasAimPoint = true;
		return true;
	}

	private bool TryApplyForcedPriority(
		Vector3 _origin,
		ref Transform _newTarget,
		ref Vector3 _aimPoint,
		ref bool _hasAimPoint)
	{
		if (m_ForcedPriorityTarget == null || m_ForcedPriorityTarget == _newTarget)
			return false;

		Transform forcedRoot = m_ForcedPriorityTarget;
		if (!IsContactEligibleForSelection(forcedRoot))
			return false;
		if (IsLineOfFireSuppressed(forcedRoot))
			return false;
		if (!TryRevalidateSuppressedTarget(forcedRoot, _origin))
			return false;

		_newTarget = forcedRoot;
		if (m_ContactRegistry != null &&
		    m_ContactRegistry.TryGetContact(forcedRoot, out PerceivedContact forcedContact) &&
		    TargetSelectionMath.TryGetObservedAimPoint(forcedContact, out Vector3 observedAim))
		{
			_aimPoint = observedAim;
			_hasAimPoint = true;
		}
		else
		{
			_hasAimPoint = false;
			_aimPoint = Vector3.zero;
		}

		return true;
	}

	private Transform ResolveMissionTarget()
	{
		if (m_MissionTarget != null)
			return m_MissionTarget;
		if (!TryGetComponent(out UnitAIController ai) || ai == null)
			return null;
		if (ai.CurrentState != UnitAIState.Attack && ai.CurrentState != UnitAIState.Defense)
			return null;
		return ai.CurrentContext.TargetEntity;
	}

	private void ResolveWeaponSuitability(out WeaponClassType _weaponClass, out float _effectiveRangeMeters)
	{
		if (m_WeaponClassOverride != WeaponClassType.Unknown)
		{
			_weaponClass = m_WeaponClassOverride;
			_effectiveRangeMeters = m_EffectiveRangeOverride > 0.01f ? m_EffectiveRangeOverride : 100f;
			return;
		}

		_weaponClass = WeaponClassType.Unknown;
		_effectiveRangeMeters = 100f;
		if (m_Equipment == null)
			TryGetComponent(out m_Equipment);
		ItemDefinition item = m_Equipment != null ? m_Equipment.EquippedDefinition : null;
		WeaponDefinition definition = item != null ? item.WeaponDefinition : null;
		if (definition == null)
			return;

		_weaponClass = definition.WeaponClass;
		_effectiveRangeMeters = definition.EffectiveRangeMeters;
	}

	private bool IsContactEligibleForSelection(Transform _target)
	{
		if (_target == null || m_ContactRegistry == null)
			return false;
		if (!m_ContactRegistry.TryGetContact(_target, out PerceivedContact contact) || contact == null)
			return false;
		return ContactSelectionEligibility.Evaluate(
			contact,
			TargetEngageability.IsEngageable(_target),
			BuildPolicy(),
			out _,
			contact.CanTarget);
	}

	private void UpdateTargetVelocityEstimate(Transform _newTarget, Vector3 _newAimPoint, bool _hasValidAimPoint)
	{
		float now = Time.time;

		if (_newTarget != m_VelocityTrackedTarget)
		{
			m_VelocityTrackedTarget = _newTarget;
			m_PreviousAimPointForVelocity = _hasValidAimPoint ? _newAimPoint : Vector3.zero;
			m_TargetVelocityEstimate = Vector3.zero;
			m_LastVelocityRaw = Vector3.zero;
			m_LastAimPointUpdateTime = now;
			return;
		}

		if (!_hasValidAimPoint || _newAimPoint == Vector3.zero)
			return;

		float dt = now - m_LastAimPointUpdateTime;
		m_LastAimPointUpdateTime = now;

		if (dt > 0.001f && m_PreviousAimPointForVelocity != Vector3.zero)
		{
			Vector3 rawVelocity = (_newAimPoint - m_PreviousAimPointForVelocity) / dt;
			if (m_AimPointVelocitySmoothTime <= 0.0001f)
				m_TargetVelocityEstimate = rawVelocity;
			else
			{
				float t = 1f - Mathf.Exp(-dt / m_AimPointVelocitySmoothTime);
				m_LastVelocityRaw = rawVelocity;
				m_TargetVelocityEstimate = Vector3.Lerp(m_TargetVelocityEstimate, rawVelocity, t);
			}
		}

		m_PreviousAimPointForVelocity = _newAimPoint;
	}
	#endregion
}
