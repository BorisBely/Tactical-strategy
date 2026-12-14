using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// PERF-ARCH.2.6: player input adapter — ПКМ, deferred click, hard stop.
/// Locomotion execution lives in <see cref="UnitNavLocomotionDriver"/>.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(UnitNavLocomotionDriver))]
[DisallowMultipleComponent]
public sealed class UnitClickToMove : MonoBehaviour
{
	#region Constants
	/// <summary>0..1 — интенсивность локомоции (скорость относительно спринта).</summary>
	public const string ParamNavSpeed = "NavSpeed";

	/// <summary>Локальная ось X направления движения (−1..1), для стрейфа в blend tree.</summary>
	public const string ParamNavStrafe = "NavStrafe";

	/// <summary>Локальная ось Z направления движения (−1..1), вперёд/назад.</summary>
	public const string ParamNavForward = "NavForward";

	/// <summary>Ярус скорости заказа: 0 walk, 1 run, 2 sprint.</summary>
	public const string ParamLocomotionTier = "LocomotionTier";
	public const string ParamLocomotionTierBlend = "LocomotionTierBlend";
	#endregion

	#region Serialized Fields
	[SerializeField] private Camera m_RayCamera;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitWeaponFireController m_FireController;
	[SerializeField] private UnitTeam m_Team;
	[SerializeField] private UnitConsciousness m_Consciousness;
	[SerializeField] private LayerMask m_GroundMask = ~0;
	[SerializeField, Min(0.01f)] private float m_NavMeshSampleRadius = 2f;

	[Header("Input")]
	[SerializeField] private bool m_EnableDirectInput = true;
	[SerializeField, Min(0.05f)] private float m_DoubleClickSeconds = 0.15f;
	[SerializeField, Min(0.01f)] private float m_SingleClickCommitDelaySeconds = 0.12f;
	[SerializeField] private bool m_BlockClicksOverUi = true;
	[SerializeField] private bool m_HardStopEnabled = true;
	[SerializeField] private Key m_HardStopKey = Key.F;
	#endregion

	#region Private Fields
	private NavMeshAgent m_Agent;
	private UnitNavLocomotionDriver m_LocomotionDriver;
	private RtsUnitMember m_CachedRtsMember;
	private float m_LastRightClickTime = -1f;
	private bool m_HasPendingRightClick;
	private float m_PendingRightClickTime = -1f;
	private Vector3 m_PendingRightClickDestination;
	private float m_FormationSpeedMultiplier = 1f;
	private float m_StaminaSpeedMultiplier = 1f;
	private bool m_SuppressEarlyArrivalStopLocal;
	private float? m_OverrideFacingAngleLocal;
	#endregion

	#region Public Properties
	public float RotateSpeed
	{
		get => m_LocomotionDriver != null ? m_LocomotionDriver.RotateSpeed : 6f;
		set
		{
			if (m_LocomotionDriver != null)
				m_LocomotionDriver.RotateSpeed = value;
		}
	}

	public float FormationSpeedMultiplier
	{
		get => m_LocomotionDriver.FormationSpeedMultiplier;
		set
		{
			m_FormationSpeedMultiplier = value;
			m_LocomotionDriver.FormationSpeedMultiplier = value;
		}
	}

	public float StaminaSpeedMultiplier
	{
		get => m_LocomotionDriver.StaminaSpeedMultiplier;
		set
		{
			m_StaminaSpeedMultiplier = value;
			m_LocomotionDriver.StaminaSpeedMultiplier = value;
		}
	}

	public bool SuppressEarlyArrivalStop
	{
		get => m_LocomotionDriver.SuppressEarlyArrivalStop;
		set
		{
			m_SuppressEarlyArrivalStopLocal = value;
			m_LocomotionDriver.SuppressEarlyArrivalStop = value;
		}
	}

	public float? OverrideFacingAngle
	{
		get => m_LocomotionDriver.OverrideFacingAngle;
		set
		{
			m_OverrideFacingAngleLocal = value;
			m_LocomotionDriver.OverrideFacingAngle = value;
		}
	}

	public bool IsSprintMoveMode => m_LocomotionDriver != null && m_LocomotionDriver.IsSprintMoveMode;
	public bool IsRunMoveMode => m_LocomotionDriver != null && m_LocomotionDriver.IsRunMoveMode;
	public float AnimatorPlaybackSpeedMultiplier =>
		m_LocomotionDriver != null ? m_LocomotionDriver.AnimatorPlaybackSpeedMultiplier : 1f;
	public bool IsWalkOrRunMoveMode => m_LocomotionDriver != null && m_LocomotionDriver.IsWalkOrRunMoveMode;
	public bool DirectInputEnabled => m_EnableDirectInput;
	public bool HasMoveIntent => m_LocomotionDriver != null && m_LocomotionDriver.HasMoveIntent;
	#endregion

	#region Public Methods
	public void ForceWalkMoveMode() => ForceWalkMoveMode(FastMoveExitReason.WalkOrder);

	public void ForceWalkMoveMode(FastMoveExitReason _reason) =>
		m_LocomotionDriver.ForceWalkMoveMode(_reason);

	public void SetInjuryMovement(bool _blocksFastMove)
	{
		if (m_LocomotionDriver != null && m_LocomotionDriver.InjuryBlocksFastMove != _blocksFastMove)
			m_LocomotionDriver.SetInjuryMovement(_blocksFastMove, m_LocomotionDriver.InjurySpeedMultiplier);
	}

	public bool TrySetDestination(Vector3 _worldPosition) =>
		m_LocomotionDriver.TrySetDestination(_worldPosition);

	public bool IssueNavOrder(Vector3 _worldPosition, MoveTier _mode, bool _cancelStabilizeOther = true)
	{
		if (_mode != MoveTier.Walk && m_LocomotionDriver != null && m_LocomotionDriver.InjuryBlocksFastMove)
			_mode = MoveTier.Walk;

		if (_cancelStabilizeOther)
			TryCancelStabilizeOtherForNewMove();

		if (!NavMesh.SamplePosition(_worldPosition, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogNavDebug("navmesh_sample_failed", _worldPosition);
#endif
			LogActionMove("fail", _worldPosition, _worldPosition, _mode, false, "SamplePosition");
			return false;
		}

		if (_mode != MoveTier.Walk)
		{
			m_HasPendingRightClick = false;
			m_PendingRightClickTime = -1f;
			return DriverIssueNavOrder(hit.position, _mode, _continuous: false, _worldPosition);
		}

		if (m_LocomotionDriver.CurrentMoveTier != UnitNavLocomotionDriver.MoveTier.Walk)
		{
			m_HasPendingRightClick = true;
			m_PendingRightClickTime = Time.time;
			m_PendingRightClickDestination = hit.position;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogNavDebug($"deferred_walk currentMode={m_LocomotionDriver.CurrentMoveTier}", hit.position);
#endif
			LogActionMove("defer", _worldPosition, hit.position, _mode, true, "waitDoubleClick");
			return true;
		}

		return DriverIssueNavOrder(hit.position, _mode, _continuous: false, _worldPosition);
	}

	public bool IssueNavOrderContinuous(Vector3 _worldPosition, MoveTier _mode, bool _cancelStabilizeOther = true)
	{
		if (_mode != MoveTier.Walk && m_LocomotionDriver != null && m_LocomotionDriver.InjuryBlocksFastMove)
			_mode = MoveTier.Walk;

		if (_cancelStabilizeOther)
			TryCancelStabilizeOtherForNewMove();

		if (!NavMesh.SamplePosition(_worldPosition, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
		{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
			LogNavDebug("navmesh_sample_failed_continuous", _worldPosition);
#endif
			LogActionMove("fail", _worldPosition, _worldPosition, _mode, false, "SamplePosition");
			return false;
		}

		return DriverIssueNavOrder(hit.position, _mode, _continuous: true, _worldPosition);
	}

	public void SetDirectInputEnabled(bool _enabled)
	{
		m_EnableDirectInput = _enabled;
		if (_enabled)
			return;

		m_HasPendingRightClick = false;
		m_PendingRightClickTime = -1f;
	}

	public bool IsActiveNavigationDriverMode() => false;

	public void HardStop()
	{
		m_HasPendingRightClick = false;
		m_PendingRightClickTime = -1f;
		m_LocomotionDriver.HardStop();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_Agent = GetComponent<NavMeshAgent>();
		m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_RayCamera == null)
			m_RayCamera = Camera.main;
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		m_CachedRtsMember = GetComponent<RtsUnitMember>();

		m_LocomotionDriver.FormationSpeedMultiplier = m_FormationSpeedMultiplier;
		m_LocomotionDriver.StaminaSpeedMultiplier = m_StaminaSpeedMultiplier;
		m_LocomotionDriver.SuppressEarlyArrivalStop = m_SuppressEarlyArrivalStopLocal;
		if (m_OverrideFacingAngleLocal.HasValue)
			m_LocomotionDriver.OverrideFacingAngle = m_OverrideFacingAngleLocal;
	}

	private void Start()
	{
		if (m_RayCamera == null)
		{
#if UNITY_2023_1_OR_NEWER
			m_RayCamera = Object.FindAnyObjectByType<Camera>(FindObjectsInactive.Exclude);
#else
			m_RayCamera = Object.FindObjectOfType<Camera>();
#endif
			if (m_RayCamera == null)
				Debug.LogError("UnitClickToMove: нет камеры для луча ПКМ.", this);
		}
	}

	private void Update()
	{
		if (PerformanceIsolation.DisableNavigation)
		{
			m_LocomotionDriver.HardStop();
			return;
		}
		if (m_Agent == null || !m_Agent.isOnNavMesh)
			return;
		if (!IsConscious())
		{
			HardStop();
			return;
		}

		if (!ShouldTickClickToMoveUpdate())
		{
			PerfDiagWork.NavClickToMoveEarlyReturns++;
			return;
		}

		PerfDiagWork.NavClickToMoveUpdates++;

		if (CanUseDirectInput() &&
		    m_HardStopEnabled && Keyboard.current != null &&
		    Keyboard.current[m_HardStopKey].wasPressedThisFrame)
		{
			if (TryGetComponent(out UnitSelfStabilizationController selfStabilization))
				selfStabilization.StopSelfStabilization();
			if (TryGetComponent(out UnitStabilizeOtherController stabilizeOther))
				stabilizeOther.StopStabilizeOther();
			if (TryGetComponent(out UnitFiremanCarryController firemanCarry))
				firemanCarry.RequestRelease();
			if (TryGetComponent(out UnitMagazineLoadingController magazineLoading))
				magazineLoading.StopAllLoading();
			m_ReloadController?.StopReload();
			m_FireController?.StopFiring();
			m_ReadyHands?.SetReadyWanted(false, false);
			HardStop();
		}

		TickPendingSingleRightClick();

		if (CanUseDirectInput() && m_RayCamera != null)
			TryRightClick();
	}
	#endregion

	#region Private Methods
	private bool ShouldTickClickToMoveUpdate()
	{
		return NavigationTickPolicy.ShouldTickClickToMove(
			CanUseDirectInput(),
			m_HasPendingRightClick,
			PerformanceIsolation.BypassNavigationDualTick);
	}

	private bool CanUseDirectInput()
	{
		if (!m_EnableDirectInput)
			return false;
		if (!IsConscious())
			return false;
		if (m_Team == null)
			return true;
		return m_Team.Team == UnitTeamId.Player;
	}

	private bool IsConscious()
	{
		return m_Consciousness == null || m_Consciousness.CanAct;
	}

	private void TryCancelStabilizeOtherForNewMove()
	{
		if (!TryGetComponent(out UnitStabilizeOtherController stabilizeOther))
			return;
		if (stabilizeOther.HasActiveSession)
			stabilizeOther.StopStabilizeOther();
	}

	private bool DriverIssueNavOrder(Vector3 _snapped, MoveTier _mode, bool _continuous, Vector3 _requestWorld)
	{
		if (!IsConscious())
		{
			LogActionMove("fail", _requestWorld, _snapped, _mode, false, "unconscious");
			return false;
		}

		UnitNavLocomotionDriver.MoveTier tier = NavMoveTierBridge.ToDriver(_mode);
		bool ok = _continuous
			? m_LocomotionDriver.IssueNavOrderContinuous(_snapped, tier)
			: m_LocomotionDriver.IssueNavOrder(_snapped, tier);
		if (ok)
		{
			string verb = _continuous ? "continuous" : "issue";
			if (UnitActionLogSession.ShouldLogMove(this, _snapped, _continuous))
				LogActionMove(verb, _requestWorld, _snapped, _mode, true, null);
		}
		else
			LogActionMove("fail", _requestWorld, _snapped, _mode, false, "driver_issue");
		return ok;
	}

	private void TickPendingSingleRightClick()
	{
		if (!m_HasPendingRightClick)
			return;
		if (m_PendingRightClickTime < 0f)
		{
			m_HasPendingRightClick = false;
			return;
		}

		float dt = Time.time - m_PendingRightClickTime;
		float commitDelay = m_LocomotionDriver.CurrentMoveTier != UnitNavLocomotionDriver.MoveTier.Walk
			? m_DoubleClickSeconds
			: Mathf.Min(m_SingleClickCommitDelaySeconds, m_DoubleClickSeconds);
		commitDelay = Mathf.Max(0.01f, commitDelay);
		if (dt < commitDelay)
			return;

		m_HasPendingRightClick = false;
		m_PendingRightClickTime = -1f;
		TryCancelStabilizeOtherForNewMove();
		DriverIssueNavOrder(m_PendingRightClickDestination, MoveTier.Walk, _continuous: false, m_PendingRightClickDestination);
	}

	private void TryRightClick()
	{
		if (Mouse.current == null || !Mouse.current.rightButton.wasPressedThisFrame)
			return;
		if (TacticalDebugOrderSession.IsPicking ||
		    TacticalDebugOrderSession.IsCommandPointPending ||
		    TacticalDebugOrderSession.DidConsumeRightClickThisFrame)
			return;
		if (m_BlockClicksOverUi && UiPointerUtility.IsPointerOverUi())
			return;

		Ray ray = m_RayCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
		if (!Physics.Raycast(ray, out RaycastHit hit, 500f, m_GroundMask, QueryTriggerInteraction.Ignore))
			return;
		if (!NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, m_NavMeshSampleRadius, NavMesh.AllAreas))
			return;

		bool doubleClick = m_LastRightClickTime >= 0f &&
		                   Time.time - m_LastRightClickTime <= m_DoubleClickSeconds;
		m_LastRightClickTime = Time.time;

		if (doubleClick)
		{
			m_HasPendingRightClick = false;
			m_PendingRightClickTime = -1f;
			DriverIssueNavOrder(navHit.position, MoveTier.Run, _continuous: false, navHit.position);
			return;
		}

		m_HasPendingRightClick = true;
		m_PendingRightClickTime = Time.time;
		m_PendingRightClickDestination = navHit.position;
	}

	private void LogActionMove(string _verb, Vector3 _dest, Vector3 _snapped, MoveTier _tier, bool _ok, string _fail)
	{
		if (!UnitActionLog.Enabled)
			return;
		string rem = UnitActionLog.AgentRemaining(m_Agent);
		string payload =
			_verb +
			" dest=" + UnitActionLog.Vec(_dest) +
			" snapped=" + UnitActionLog.Vec(_snapped) +
			" tier=" + _tier +
			" reason=Input" +
			" ok=" + (_ok ? "1" : "0") +
			" remaining=" + rem +
			" path=" + UnitActionLog.AgentPath(m_Agent) +
			" source=ClickToMove";
		if (!string.IsNullOrEmpty(_fail))
			payload += " fail=" + _fail;
		UnitActionLog.Write(this, UnitActionLog.Move, payload);
		if (_verb == "issue" || _verb == "stop" || _verb == "reached" || !_ok)
			UnitActionLog.Timeline(UnitActionLog.Move, "actor=" + UnitActionLog.Slot(this) + " " + payload);
	}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private void LogNavDebug(string _reason, Vector3 _destination)
	{
		if (m_CachedRtsMember == null)
			m_CachedRtsMember = GetComponent<RtsUnitMember>();
		RouteMovementDebug.Log(
			m_CachedRtsMember,
			$"NAV_CLICK {_reason} dest=({_destination.x:F1},{_destination.z:F1})");
	}
#endif
	#endregion

	#region Types
	public enum MoveTier
	{
		Walk,
		Run,
		Sprint
	}
	#endregion
}
