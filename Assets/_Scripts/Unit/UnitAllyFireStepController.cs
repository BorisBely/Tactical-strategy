using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Small lazy lateral step when a close ally blocks this unit's firing line.
/// No Update/LateUpdate: triggered only by proximity entry and LineOfFireBlocked gates.
/// Does not return to the anchor; an external movement order clears the step budget.
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitAllyFireStepController : MonoBehaviour
{
	#region Constants
	private const float c_StationarySpeedSqr = 0.04f;
	private const float c_BodyQueryHeight = 1.82f;
	private const float c_MinPlanarStep = 0.05f;
	private const int c_OverlapBufferSize = 16;
	#endregion

	#region Private Fields
	private bool m_ReferencesReady;
	private UnitNavLocomotionDriver m_Driver;
	private UnitWeaponFireController m_FireController;
	private TargetSelector m_TargetSelector;
	private UnitVision m_Vision;
	private EngagementDecisionController m_EngagementDecision;
	private UnitProximityReadyController m_ProximityReady;
	private UnitEquipment m_Equipment;
	private UnitWeaponRuntime m_WeaponRuntime;
	private UnitBusyState m_BusyState;
	private UnitTeam m_Team;
	private UnitHealth m_Health;
	private UnitConsciousness m_Consciousness;
	private RtsUnitMember m_RtsMember;
	private UnitAnimatorStance m_Stance;
	private UnitFallenDragController m_DragController;
	private UnitFiremanCarryController m_CarryController;
	private NavMeshAgent m_Agent;
	private Collider[] m_OverlapHits;
	private NavMeshPath m_NavPath;
	private bool m_HasAnchor;
	private Vector3 m_Anchor;
	private bool m_StepConsumed;
	private Transform m_StepConsumedTarget;
	private bool m_NeedsSelectionRevalidation;
	private bool m_RevalidationRegistered;
	private Vector3 m_StepDestination;
	private float m_RevalidateDeadline;
	private float m_NextAttemptTime;
	#endregion

	#region Diagnostics
	public int DebugAttemptCount { get; private set; }
	public int DebugCandidateCount { get; private set; }
	public int DebugStepIssuedCount { get; private set; }
	public int DebugRevalidationCount { get; private set; }
	public bool DebugHasAnchor => m_HasAnchor;
	public bool DebugStepConsumed => m_StepConsumed;
	#endregion

	#region Public Methods
	internal void NotifyExternalOrder()
	{
		m_HasAnchor = false;
		m_StepConsumed = false;
		m_StepConsumedTarget = null;
		m_NeedsSelectionRevalidation = false;
		UnregisterRevalidation();
		m_NextAttemptTime = 0f;
	}

	internal void NotifyStepArrived()
	{
		CompleteStepRevalidation();
	}

	/// <summary>Lazy 4 Hz follow-up: re-request target selection once the short step has settled.</summary>
	public void RunStepRevalidation(float _now)
	{
		if (!m_NeedsSelectionRevalidation)
		{
			UnregisterRevalidation();
			return;
		}

		bool arrived = false;
		if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh)
		{
			Vector3 velocity = m_Agent.velocity;
			velocity.y = 0f;
			arrived = UnitAllyFireStepPolicy.PlanarDistance(transform.position, m_StepDestination) <= 0.15f &&
			          velocity.sqrMagnitude <= 0.01f;
		}

		if (!arrived && _now < m_RevalidateDeadline)
			return;

		CompleteStepRevalidation();
	}

	private void RegisterRevalidation()
	{
		if (m_RevalidationRegistered)
			return;
		m_RevalidationRegistered = true;
		UnitCombatLifecycleScheduler.RegisterStepRevalidation(this);
	}

	private void UnregisterRevalidation()
	{
		if (!m_RevalidationRegistered)
			return;
		m_RevalidationRegistered = false;
		UnitCombatLifecycleScheduler.UnregisterStepRevalidation(this);
	}

	private void CompleteStepRevalidation()
	{
		if (!m_NeedsSelectionRevalidation)
		{
			UnregisterRevalidation();
			return;
		}

		m_NeedsSelectionRevalidation = false;
		UnregisterRevalidation();
		DebugRevalidationCount++;
		m_Vision?.RequestImmediateScan();
		if (m_TargetSelector != null)
			m_TargetSelector.RequestSelection(true);
	}

	public void TryRequestFromProximity(Transform _blockerRoot)
	{
		TryRequest(_blockerRoot, 0f, true);
	}

	public void TryRequestFromLineOfFire(Transform _blockerRoot, float _blockerDistance)
	{
		TryRequest(_blockerRoot, _blockerDistance, false);
	}
	#endregion

	#region Unity Lifecycle
	private void OnDisable()
	{
		if (m_Driver != null)
			m_Driver.ClearAllyFireStepController(this);
		NotifyExternalOrder();
	}
	#endregion

	#region Private Methods
	private void TryRequest(Transform _blockerRoot, float _blockerDistance, bool _fromProximity)
	{
		if (_blockerRoot == null)
			return;

		float now = Time.time;
		if (now < m_NextAttemptTime)
			return;

		if (!_fromProximity && !UnitAllyFireStepPolicy.IsBlockerClose(_blockerDistance))
			return;

		if (!EnsureReferences())
			return;

		if (!IsAllyBlocker(_blockerRoot) || !CanAttempt())
			return;

		if (!TryGetFireTarget(out Transform selectedTarget, out Vector3 aimPoint))
			return;

		if (m_StepConsumed)
		{
			if (m_StepConsumedTarget == selectedTarget)
				return;

			m_StepConsumed = false;
		}

		if (!m_HasAnchor)
		{
			m_Anchor = transform.position;
			m_HasAnchor = true;
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		DebugAttemptCount++;
#endif

		if (TryResolveCandidate(aimPoint, _blockerRoot.position, out Vector3 candidate) &&
		    m_Driver.IssueAllyFireStep(candidate))
		{
			m_StepConsumed = true;
			m_StepConsumedTarget = selectedTarget;
			m_StepDestination = candidate;
			if (!_fromProximity)
			{
				m_NeedsSelectionRevalidation = true;
				m_RevalidateDeadline = now + 2.5f;
				RegisterRevalidation();
			}
			m_NextAttemptTime = now + UnitAllyFireStepPolicy.RetryCooldownSeconds;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			DebugStepIssuedCount++;
#endif
			return;
		}

		m_NextAttemptTime = now + UnitAllyFireStepPolicy.FailureCooldownSeconds;
	}

	private bool EnsureReferences()
	{
		if (m_ReferencesReady)
			return true;

		m_Driver = GetComponent<UnitNavLocomotionDriver>();
		m_FireController = GetComponent<UnitWeaponFireController>();
		m_TargetSelector = GetComponent<TargetSelector>();
		m_Vision = GetComponent<UnitVision>();
		m_EngagementDecision = GetComponent<EngagementDecisionController>();
		m_ProximityReady = GetComponent<UnitProximityReadyController>();
		m_Equipment = GetComponent<UnitEquipment>();
		m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		m_BusyState = GetComponent<UnitBusyState>();
		m_Team = GetComponent<UnitTeam>();
		m_Health = GetComponent<UnitHealth>();
		m_Consciousness = GetComponent<UnitConsciousness>();
		m_RtsMember = GetComponent<RtsUnitMember>();
		m_Stance = GetComponent<UnitAnimatorStance>();
		m_DragController = GetComponent<UnitFallenDragController>();
		m_CarryController = GetComponent<UnitFiremanCarryController>();
		m_Agent = GetComponent<NavMeshAgent>();

		if (m_Driver == null || m_FireController == null || m_TargetSelector == null ||
		    m_Equipment == null || m_Team == null || m_Agent == null)
			return false;

		if (m_OverlapHits == null)
			m_OverlapHits = new Collider[c_OverlapBufferSize];
		if (m_NavPath == null)
			m_NavPath = new NavMeshPath();

		m_Driver.RegisterAllyFireStepController(this);
		m_ReferencesReady = true;
		return true;
	}

	private bool IsAllyBlocker(Transform _blockerRoot)
	{
		UnitTeam blockerTeam = UnitTeam.Resolve(_blockerRoot);
		return blockerTeam != null &&
		       blockerTeam.Team == m_Team.Team &&
		       blockerTeam.Team != UnitTeamId.Neutral;
	}

	private bool CanAttempt()
	{
		if (!UnitLifeStateMath.AllowsMovement(UnitLifeStateMath.Resolve(m_Health, m_Consciousness)))
		{
			NotifyExternalOrder();
			return false;
		}

		if (m_RtsMember != null)
		{
			if (UnitVehicleMountState.IsUnitMounted(m_RtsMember))
				return false;
			if (m_RtsMember.HasActiveDestination ||
			    m_RtsMember.HasQueuedCommands ||
			    m_RtsMember.HasPendingRtsCommand ||
			    m_RtsMember.IsWaitingAtRouteGate ||
			    m_RtsMember.HasActiveMovementIntent)
				return false;

			GroupMoveSession session = m_RtsMember.ActiveGroupMoveSession;
			if (session != null && !session.IsComplete)
				return false;
		}

		if (m_DragController != null && m_DragController.IsDragging)
			return false;
		if (m_CarryController != null && m_CarryController.IsCarryingFallen)
			return false;
		if (m_Stance != null && m_Stance.CurrentStance == LocomotionStance.Prone)
			return false;

		if (m_BusyState != null)
		{
			UnitBusyState.BusyReason blocked =
				UnitBusyState.BusyReason.StanceTransition |
				UnitBusyState.BusyReason.Reload |
				UnitBusyState.BusyReason.Throw |
				UnitBusyState.BusyReason.RocketLauncher |
				UnitBusyState.BusyReason.SelfStabilization |
				UnitBusyState.BusyReason.StabilizeOther |
				UnitBusyState.BusyReason.CarryingFallen |
				UnitBusyState.BusyReason.DraggingFallen;
			if ((m_BusyState.Reasons & blocked) != 0)
				return false;
		}

		if (!m_Agent.enabled || !m_Agent.isOnNavMesh || m_Agent.pathPending)
			return false;
		if (m_Driver.HasMoveIntent)
			return false;

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		return velocity.sqrMagnitude <= c_StationarySpeedSqr;
	}

	private bool TryGetFireTarget(out Transform _selectedTarget, out Vector3 _aimPoint)
	{
		_selectedTarget = m_TargetSelector.GetEngageableSelectedTarget();
		_aimPoint = Vector3.zero;
		if (_selectedTarget == null)
			return false;

		bool hasIntent = m_FireController.IsFiringCommandActive ||
		                 (m_EngagementDecision != null && m_EngagementDecision.IsFireContact);
		if (!hasIntent)
			return false;

		EquippedWeapon weapon = m_Equipment.EquippedWeapon;
		if (weapon == null)
			return false;

		WeaponRuntimeState runtimeState = m_WeaponRuntime != null ? m_WeaponRuntime.RuntimeState : null;
		if (runtimeState == null ||
		    !(runtimeState.HasRoundInChamber || (runtimeState.HasMagazine && runtimeState.HasAmmoInMagazine)))
			return false;

		_aimPoint = m_TargetSelector.GetEngageableAimPointWorld();
		return _aimPoint != Vector3.zero;
	}

	private bool TryResolveCandidate(
		Vector3 _aimPoint,
		Vector3 _blockerPosition,
		out Vector3 _candidate)
	{
		_candidate = default;
		Vector3 current = transform.position;
		Vector3 fireOrigin = ResolveFireOrigin(current);
		if (!UnitAllyFireStepPolicy.TryResolveFireDirection(
			    fireOrigin, _aimPoint, transform.forward, out Vector3 fireDirection))
			return false;

		Vector3 lateral = UnitAllyFireStepPolicy.ResolveLateral(fireDirection);
		int preferredSide = UnitAllyFireStepPolicy.ResolvePreferredSideSign(current, lateral, _blockerPosition);

		float[] distances = UnitAllyFireStepPolicy.StepDistances;
		for (int d = 0; d < distances.Length; d++)
		{
			float distance = distances[d];
			for (int s = 0; s < 2; s++)
			{
				int side = s == 0 ? preferredSide : -preferredSide;
				Vector3 raw = UnitAllyFireStepPolicy.BuildCandidate(current, lateral, side * distance);
				if (ValidateCandidate(
					    raw, current, fireOrigin, _aimPoint, fireDirection, out Vector3 snapped))
				{
					_candidate = snapped;
					return true;
				}
			}
		}

		return false;
	}

	private bool ValidateCandidate(
		Vector3 _raw,
		Vector3 _current,
		Vector3 _fireOrigin,
		Vector3 _aimPoint,
		Vector3 _fireDirection,
		out Vector3 _snapped)
	{
		_snapped = default;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		DebugCandidateCount++;
#endif
		if (!NavMesh.SamplePosition(_raw, out NavMeshHit hit, UnitAllyFireStepPolicy.NavSampleRadiusMeters, NavMesh.AllAreas))
			return false;

		Vector3 snapped = hit.position;
		if (!UnitAllyFireStepPolicy.IsWithinAnchorBudget(m_Anchor, snapped))
			return false;

		float planarFromCurrent = UnitAllyFireStepPolicy.PlanarDistance(_current, snapped);
		if (planarFromCurrent < c_MinPlanarStep)
			return false;

		int areaMask = m_Agent.areaMask != 0 ? m_Agent.areaMask : NavMesh.AllAreas;
		if (!NavMesh.CalculatePath(_current, snapped, areaMask, m_NavPath))
			return false;
		if (m_NavPath.status != NavMeshPathStatus.PathComplete)
			return false;

		float pathLength = CalculatePlanarPathLength(m_NavPath);
		if (!UnitAllyFireStepPolicy.IsShortPath(pathLength, planarFromCurrent))
			return false;

		if (HasOtherUnitAt(snapped))
			return false;

		Vector3 shiftedOrigin = _fireOrigin + (snapped - _current);
		if (!m_FireController.IsLineOfFireClearAt(
			    shiftedOrigin, _aimPoint, UnitAllyFireStepPolicy.LoFClearanceMarginMeters))
			return false;

		Vector3 toAim = _aimPoint - snapped;
		toAim.y = 0f;
		Vector3 facing = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : _fireDirection;
		if (m_ProximityReady != null && m_ProximityReady.WouldBlockFrom(snapped, facing))
			return false;

		_snapped = snapped;
		return true;
	}

	private Vector3 ResolveFireOrigin(Vector3 _current)
	{
		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		Transform origin = weapon != null ? weapon.FireOriginTransform : null;
		return origin != null ? origin.position : _current + Vector3.up * 1.2f;
	}

	private bool HasOtherUnitAt(Vector3 _position)
	{
		if (m_OverlapHits == null)
			return true;

		int hitCount = Physics.OverlapCapsuleNonAlloc(
			_position,
			_position + Vector3.up * c_BodyQueryHeight,
			UnitAllyFireStepPolicy.UnitClearanceRadiusMeters,
			m_OverlapHits,
			~0,
			QueryTriggerInteraction.Ignore);
		if (hitCount >= m_OverlapHits.Length)
			return true;

		for (int i = 0; i < hitCount; i++)
		{
			Collider collider = m_OverlapHits[i];
			if (collider == null)
				continue;
			Transform colliderTransform = collider.transform;
			if (colliderTransform == transform || colliderTransform.IsChildOf(transform))
				continue;
			if (collider.GetComponentInParent<UnitBodyHitZone>() != null)
				return true;
		}

		return false;
	}

	private static float CalculatePlanarPathLength(NavMeshPath _path)
	{
		Vector3[] corners = _path != null ? _path.corners : null;
		if (corners == null || corners.Length < 2)
			return -1f;

		float length = 0f;
		for (int i = 1; i < corners.Length; i++)
		{
			length += UnitAllyFireStepPolicy.PlanarDistance(corners[i - 1], corners[i]);
			if (length > 4f)
				break;
		}

		return length;
	}
	#endregion
}
