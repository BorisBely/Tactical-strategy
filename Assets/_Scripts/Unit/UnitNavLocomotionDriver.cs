using UnityEngine;
#pragma warning disable CS0414
using UnityEngine.AI;
#pragma warning disable CS0414

/// <summary>
/// Общий NavMesh/animator/facing-драйвер без пользовательского ввода.
/// Подходит для ИИ и для будущего переиспользования логики игрока.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[DisallowMultipleComponent]
public sealed class UnitNavLocomotionDriver : MonoBehaviour
{
	#region Types
	public enum MoveTier
	{
		Walk,
		Run,
		Sprint
	}
	#endregion

	#region Constants
	private static readonly int s_NavSpeed = Animator.StringToHash(UnitClickToMove.ParamNavSpeed);
	private static readonly int s_NavStrafe = Animator.StringToHash(UnitClickToMove.ParamNavStrafe);
	private static readonly int s_NavForward = Animator.StringToHash(UnitClickToMove.ParamNavForward);
	private static readonly int s_LocomotionTier = Animator.StringToHash(UnitClickToMove.ParamLocomotionTier);
	private static readonly int s_LocomotionTierBlend = Animator.StringToHash(UnitClickToMove.ParamLocomotionTierBlend);
	private static readonly int s_WeaponMode = Animator.StringToHash(UnitAnimatorWeaponMode.ParamWeaponMode);
	private static readonly int s_WeaponReady = Animator.StringToHash(UnitAnimatorWeaponMode.ParamWeaponReady);

	private static readonly string[] s_UnarmedStanceBlockingStateNames =
	{
		"Unarmed_Prone2Idle",
		"Unarmed_Prone2Crouch",
		"Unarmed_Idle2Prone",
		"Unarmed_Crouch2Prone",
	};

	private static readonly string[] s_RifleStanceBlockingStateNames =
	{
		"Rifle_Prone2Idle",
		"Rifle_Prone2Crouch",
		"Rifle_Idle2Prone",
		"Rifle_Crouch2Prone",
	};

	#endregion

	#region Serialized Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitAnimatorStance m_StanceSource;
	[SerializeField] private TargetSelector m_TargetSelector;
	[SerializeField] private UnitVision m_Vision;
	[SerializeField] private UnitWeaponReadyHandsLayer m_ReadyHands;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitWeaponFireController m_FireController;
	[SerializeField] private UnitGrenadeThrowController m_GrenadeThrowController;
	[SerializeField] private UnitWeaponAiming m_WeaponAiming;
	[SerializeField] private UnitSpineHorizontalAim m_SpineHorizontalAim;
	[SerializeField] private UnitWeaponReloadController m_ReloadController;
	[SerializeField] private UnitConsciousness m_Consciousness;
	[SerializeField] private UnitSelfStabilizationController m_SelfStabilization;
	[SerializeField] private UnitStabilizeOtherController m_StabilizeOther;
	[SerializeField, Min(0.01f)] private float m_NavMeshSampleRadius = 2f;

	[Header("NavMeshAgent")]
	[SerializeField, Min(0f)] private float m_StoppingDistance = 0.05f;
	[SerializeField, Min(1f)] private float m_AgentAcceleration = 40f;
	[SerializeField] private bool m_WarpToNavMeshOnStart = true;
	[SerializeField, Min(0.5f)] private float m_WarpSearchRadius = 12f;

	[Header("Speeds")]
	[Tooltip("Стоя шаг с оружием, не ready. Walk_F_Loop.")]
	[SerializeField, Min(0.1f)] private float m_WalkSpeed = 1.19f;
	[Tooltip("Стоя шаг с оружием, ready/aim. Walk_Aim_F_Loop.")]
	[SerializeField, Min(0.1f)] private float m_WalkSpeedReady = 1.15f;
	[Tooltip("Стоя шаг без оружия. WalkFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_WalkSpeedNoWeapon = 1.57f;
	[Tooltip("Бег с оружием, не ready. Run_F.")]
	[SerializeField, Min(0.1f)] private float m_RunSpeed = 4.43f;
	[Tooltip("Бег с оружием, ready/aim. Jog_Aim_F_Loop.")]
	[SerializeField, Min(0.1f)] private float m_RunSpeedReady = 3.06f;
	[Tooltip("Бег без оружия. RunFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_RunSpeedNoWeapon = 3.41f;
	[Tooltip("Спринт с оружием. Rifle SprintFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_SprintSpeed = 4.80f;
	[Tooltip("Спринт без оружия. SprintFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_SprintSpeedNoWeapon = 5.84f;
	[Tooltip("Присед шаг с оружием, не ready. CrouchWalk.")]
	[SerializeField, Min(0.1f)] private float m_CrouchWalkSpeed = 0.72f;
	[Tooltip("Присед шаг с оружием, ready/aim. CrouchWalk_Aim_F_Loop.")]
	[SerializeField, Min(0.1f)] private float m_CrouchWalkSpeedReady = 0.77f;
	[Tooltip("Присед шаг без оружия. Crouch_WalkFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_CrouchWalkSpeedNoWeapon = 1.57f;
	[SerializeField, Min(0.05f)] private float m_ProneCrawlSpeed = 0.5f;

	[Header("Speed smoothing (NavMeshAgent)")]
	[Tooltip("Плавность смены реальной скорости NavMeshAgent при переключении Walk/Run/Sprint. 0 = мгновенно.")]
	[SerializeField, Min(0f)] private float m_AgentSpeedSmoothSeconds = 0.15f;
	[Tooltip("Отдельная плавность при снижении скорости (обычно чуть больше). 0 = мгновенно.")]
	[SerializeField, Min(0f)] private float m_AgentSpeedSmoothSecondsDecel = 0.2f;

	[Header("Stand Up")]
	[SerializeField, Min(0f)] private float m_AfterStandUpWalkAnimHoldSeconds = 0.32f;
	[SerializeField, Range(0.01f, 0.054f)] private float m_StandUpNavSpeedAnimatorCeiling = 0.042f;

	[Header("Rotation")]
	[SerializeField, Min(0.1f)] private float m_RotateSpeed = 6f;
	public float RotateSpeed { get => m_RotateSpeed; set => m_RotateSpeed = value; }
	[SerializeField, Min(0.02f)] private float m_FacingTargetYawSmoothTime = 0.18f;
	[SerializeField, Range(0f, 15f)] private float m_EngageFacingDeadZoneDegrees = 2.5f;
	[Tooltip("Legacy: раньше ограничивал engage внутри конуса стрелки. Сейчас цель всегда приоритетнее стрелки; поле не используется.")]
	[SerializeField, Range(5f, 90f)] private float m_ManualFacingTargetConeHalfAngle = 30f;
	[Tooltip("Legacy: раньше handoff стрелка→engage. Сейчас цель всегда приоритетнее стрелки; поле не используется.")]
	[SerializeField, Range(0.5f, 15f)] private float m_ManualFacingEngageHandoffDegrees = 3f;

	[Header("Combat: steady stance while firing")]
	[Tooltip("При engage и активной команде огня, пока агент почти стоит — NavSpeed=0, NavForward=1, NavStrafe=0, чтобы не мешались клипы шага с прицелом.")]
	[SerializeField] private bool m_SteadyAnimatorLocomotionWhileEngagingAndFiring = true;
	[SerializeField] private bool m_SteadyLocomotionRequiresFireCommand = true;
	[SerializeField] private bool m_SteadyLocomotionOnlyWhenNearlyStationary = true;

	[Header("Animator smoothing")]
	[SerializeField, Min(0.01f)] private float m_SpeedSmoothTime = 0.12f;
	[SerializeField, Min(0.005f)] private float m_SpeedSmoothTimeAccelerate = 0.035f;
	[SerializeField, Min(0.01f)] private float m_DirectionSmoothTime = 0.14f;
	[SerializeField, Min(0.005f)] private float m_DirectionSmoothTimeMoveStart = 0.055f;
	[SerializeField, Min(0f)] private float m_EngageDirectionSmoothTime = 0.055f;
	[SerializeField, Min(0.01f)] private float m_StopVelocityEpsilon = 0.08f;
	[SerializeField, Range(0.35f, 1f)] private float m_StartNavSpeedFloor = 0.88f;
	[Tooltip("StartNavSpeedFloor не выше фактической скорости + этот запас (0–1 по шкале Sprint). Убирает скольжение, когда параметр «убегает» вперёд тела.")]
	[SerializeField, Range(0f, 0.25f)] private float m_StartNavSpeedFloorMaxLeadOverVelocity = 0.1f;
	[SerializeField, Min(0f)] private float m_BrakeAnimLeadDistance = 0.9f;

	[Header("Stopping")]
	[Tooltip("Если от точки назначения осталось меньше этого расстояния и скорость почти ноль — принудительный стоп.")]
	[SerializeField, Min(0.05f)] private float m_EarlyArrivalDistance = 0.15f;

	[Header("Animator playback sync")]
	[Tooltip("Множитель Animator.speed ≈ (скорость тела / NavSpeed в blend tree). Компонент RtsUnitMember умножает свой вариационный speed на это значение.")]
	[SerializeField] private bool m_SyncAnimatorPlaybackToGroundSpeed = true;
	[SerializeField, Range(0.4f, 1.5f)] private float m_PlaybackSyncMin = 0.55f;
	[SerializeField, Range(0.5f, 2f)] private float m_PlaybackSyncMax = 1.45f;

	[Header("Debug: facing")]
	[Tooltip("Консоль [Facing]: корень, спина, barrel-centric, коррекция оружия. Только выбранный юнит.")]
	[SerializeField] private bool m_LogFacingSystem;
	[SerializeField, Min(0.05f)] private float m_LogFacingIntervalSeconds = 0.2f;

	[Header("Engage pose settle")]
	[Tooltip("If |body↔barrel| exceeds this, engage turns the root toward the target (not the bore) until the ready pose settles.")]
	[SerializeField, Range(10f, 90f)] private float m_EngageRootFacingWhenBarrelOffsetExceeds = 25f;

	#endregion

	#region Private Fields
	private NavMeshAgent m_Agent;
	private MoveTier m_Mode = MoveTier.Walk;
	private LocomotionStance m_LastStance = LocomotionStance.Standing;
	private float m_SmoothSpeed01;
	private float m_SmoothSpeedVel;
	private Vector2 m_SmoothDir;
	private Vector2 m_SmoothDirVel;
	private float m_EngageYawVelocity;
	private bool m_TurnSuppressedReady;
	private Vector3 m_LastLocomotionWorldDirection;
	private float m_PostStandLowNavSpeedUntil = -1f;
	private bool m_HasPendingNavOrder;
	private Vector3 m_PendingNavDestination;
	private bool m_PendingNavOverridesMode;
	private MoveTier m_PendingNavMode;
	private Vector3 m_LastIssuedDestination;
	private bool m_HasLastIssuedDestination;
	private MoveTier m_LastIssuedTier;
	private UnitNavigationReason m_LastIssuedReason;
	private int m_LastIssueFrame = -1;
	private int m_IntentCacheFrame = -1;
	private bool m_IntentCacheValue;
	private float m_TargetAgentSpeed;
	public float FormationSpeedMultiplier = 1f;
	public float StaminaSpeedMultiplier = 1f;
	[System.NonSerialized] public float? OverrideFacingAngle;
	private float m_AlertFacingAngle;
	private float m_AlertFacingUntilTime;
	private const float c_AlertFacingMinDurationSeconds = 0.05f;
	/// <summary>В high ready — world yaw линии огня (ствол); иначе yaw корня.</summary>
	public bool SuppressEarlyArrivalStop { get; set; }
	private bool m_StanceMovementWasBlocked;
	private RtsUnitMember m_CachedRtsMember;
	private UnitNavState m_NavState;
	private float m_NextFacingLogTime;
	private string m_FacingLogMode = "none";
	private string m_FacingLogDetail = "";
	private float m_FacingLogRootDelta;
	private string m_LastEmittedFacingMode;
	private NavFacingApplyPolicy.State m_FacingApplyState;
	private NavAnimatorPushPolicy.State m_AnimatorPushState;
	private readonly NavFacingApplyPolicy.Config m_FacingApplyConfig = NavFacingApplyPolicy.Config.Default;
	private readonly NavAnimatorPushPolicy.Config m_AnimatorPushConfig = NavAnimatorPushPolicy.Config.Default;
	private bool m_ForceFacingApply;
	private bool m_ForceAnimatorPush;
	private readonly NavDriverPresentationDirty m_PresentationDirty = new NavDriverPresentationDirty();
	private Vector3 m_LastObservedMoveDirection;
	private bool m_HasLastObservedMoveDirection;
	private float m_LastObservedSpeed01;
	private bool m_HasLastObservedSpeed01;
	[SerializeField, Range(0.5f, 15f)] private float m_MovementFacingDirectionThresholdDegrees = 2f;
	private bool m_NavStateEventsBound;
	#endregion

	#region Public Properties
	public bool IsSprintMoveMode => IsSprintActive();
	public bool IsRunMoveMode => IsRunActive();
	public bool IsWalkOrRunMoveMode => m_Mode == MoveTier.Walk || m_Mode == MoveTier.Run;
	public MoveTier CurrentMoveTier => m_Mode;
	public bool HasMoveIntent => IsConscious() && IsNavAgentOperational() && HasActiveMoveIntent();
	public bool IsMovingForPresentation => IsPlanarMoving() || HasActiveMoveIntent();
	/// <summary>Множитель скорости проигрывания клипов (1 = без подстройки). См. <see cref="RtsUnitMember"/>.</summary>
	public float AnimatorPlaybackSpeedMultiplier { get; private set; } = 1f;
	#endregion

	private bool IsSprintActive()
	{
		if (m_Mode != MoveTier.Sprint)
			return false;
		if (HasActiveMoveIntent() || NavAgentHasIncompletePath())
			return true;
		if (!IsNavAgentOperational())
			return false;

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		return velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon;
	}

	private bool IsRunActive()
	{
		if (m_Mode != MoveTier.Run)
			return false;
		if (HasActiveMoveIntent() || NavAgentHasIncompletePath())
			return true;
		if (!IsNavAgentOperational())
			return false;

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		return velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon;
	}

	#region Public Methods
	public bool HasActiveAlertFacing => m_AlertFacingUntilTime > 0f && Time.time < m_AlertFacingUntilTime;

	public void SetAlertFacing(float _yawDegrees, float _durationSeconds)
	{
		m_AlertFacingAngle = Mathf.Repeat(_yawDegrees, 360f);
		m_AlertFacingUntilTime = Time.time + Mathf.Max(c_AlertFacingMinDurationSeconds, _durationSeconds);
		m_ForceFacingApply = true;
		m_PresentationDirty.MarkFacing();
	}

	public void ForceWalkMoveMode()
	{
		if (m_Mode == MoveTier.Walk)
			return;

		m_Mode = MoveTier.Walk;
		SnapAnimatorNavSpeedToCurrentVelocity();
		if (m_Agent != null)
			ApplyTierSpeed();
		m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		m_ReadyHands?.TryRestoreReadyAfterRun(false);
	}

	public void SetMoveTier(MoveTier _moveTier)
	{
		if (_moveTier == MoveTier.Sprint)
			m_ReadyHands?.SuppressReadyForSprintIfNeeded();
		if (_moveTier == MoveTier.Run)
			m_ReadyHands?.SuppressReadyForRunIfNeeded();

		if (m_Mode == _moveTier)
			return;

		m_Mode = _moveTier;
		if (m_Agent != null)
			ApplyTierSpeed();
		if (_moveTier != MoveTier.Sprint)
			m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		if (_moveTier != MoveTier.Run)
			m_ReadyHands?.TryRestoreReadyAfterRun(false);
	}

	public bool TrySetDestination(Vector3 _worldPosition)
	{
		if (m_Agent == null)
			return false;
		if (!IsConscious())
			return false;
		if (IsHealingBlocked())
			return false;

		if (!NavMesh.SamplePosition(_worldPosition, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
			return false;

		if (IsStanceTransitionMovementBlocked())
		{
			m_PendingNavDestination = hit.position;
			m_PendingNavOverridesMode = false;
			m_HasPendingNavOrder = true;
			ForceNavHotPathRefresh();
			return true;
		}

		m_Agent.isStopped = false;
		ApplyTierSpeed();
		m_Agent.ResetPath();
		m_Agent.SetDestination(hit.position);
		PrimeAnimatorForMoveStart();
		ForceNavHotPathRefresh();
		return true;
	}

	public bool IssueNavOrder(Vector3 _worldPosition, MoveTier _moveTier)
	{
		return IssueNavOrder(_worldPosition, _moveTier, UnitNavigationReason.None) != NavIssueResult.Failed;
	}

	public NavIssueResult IssueNavOrder(Vector3 _worldPosition, MoveTier _moveTier, UnitNavigationReason _reason)
	{
		AICommandOwnershipGuard.NoteNavIssueFromCallStack();
		if (m_Agent == null)
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "no_agent");
			return NavIssueResult.Failed;
		}
		if (!IsConscious())
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "unconscious");
			return NavIssueResult.Failed;
		}

		if (!NavMesh.SamplePosition(_worldPosition, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "SamplePosition");
			return NavIssueResult.Failed;
		}

		NavIssueResult result = IssueNavOrderInternal(hit.position, _moveTier, _reason);
		if (result == NavIssueResult.Issued && UnitActionLogSession.ShouldLogMove(this, hit.position, false))
			LogNavMove("issue", _worldPosition, hit.position, _moveTier, true, null);
		else if (result == NavIssueResult.Coalesced && UnitActionLog.Enabled)
			LogNavMove("coalesce", _worldPosition, hit.position, _moveTier, true, "pathPending");
		return result;
	}

	public bool IssueNavOrderContinuous(Vector3 _worldPosition, MoveTier _moveTier)
	{
		if (m_Agent == null)
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "no_agent");
			return false;
		}
		if (!IsConscious())
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "unconscious");
			return false;
		}

		if (!NavMesh.SamplePosition(_worldPosition, out NavMeshHit hit, m_NavMeshSampleRadius, NavMesh.AllAreas))
		{
			LogNavMove("fail", _worldPosition, _worldPosition, _moveTier, false, "SamplePosition");
			return false;
		}

		IssueNavOrderContinuousInternal(hit.position, _moveTier);
		if (UnitActionLogSession.ShouldLogMove(this, hit.position, true))
			LogNavMove("continuous", _worldPosition, hit.position, _moveTier, true, null);
		return true;
	}

	public void HardStop()
	{
		bool hadMove = m_HasPendingNavOrder ||
		               (IsNavAgentOperational() && m_Agent.hasPath && !m_Agent.isStopped);
		m_HasPendingNavOrder = false;
		m_HasLastIssuedDestination = false;
		m_LastIssuedReason = UnitNavigationReason.None;
		m_LastIssueFrame = -1;
		if (!IsNavAgentOperational())
		{
			m_ReadyHands?.TryRestoreReadyAfterSprint(false);
			m_ReadyHands?.TryRestoreReadyAfterRun(false);
			if (hadMove)
				LogNavMove("stop", transform.position, transform.position, m_Mode, true, "no_agent");
			return;
		}

		m_Agent.isStopped = true;
		m_Agent.ResetPath();
		m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		m_ReadyHands?.TryRestoreReadyAfterRun(false);
		if (hadMove)
			LogNavMove("stop", transform.position, transform.position, m_Mode, true, null);
		ForceNavHotPathRefresh();
	}

	/// <summary>Resume agent without clearing path (route wait gates).</summary>
	public void ResumeLocomotion()
	{
		if (!IsNavAgentOperational())
			return;

		m_Agent.isStopped = false;
		ForceNavHotPathRefresh();
	}

	private void TryEarlyArrivalStop()
	{
		if (SuppressEarlyArrivalStop)
			return;
		if (!IsNavAgentOperational() || m_Agent.isStopped)
			return;
		if (m_Agent.pathPending)
			return;
		if (!m_Agent.hasPath)
			return;
		if (float.IsPositiveInfinity(m_Agent.remainingDistance))
			return;

		if (m_Agent.remainingDistance > m_EarlyArrivalDistance + m_Agent.stoppingDistance)
			return;

		Vector3 planarVel = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		if (planarVel.magnitude > m_StopVelocityEpsilon)
			return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		m_CachedRtsMember?.NotifyRouteDebugEarlyStop(m_Agent.remainingDistance);
#endif

		Vector3 reachedDest = m_Agent.destination;
		float reachedRem = m_Agent.remainingDistance;
		PerfDiagWork.NoteNavEarlyArrival();
		m_Agent.isStopped = true;
		m_Agent.ResetPath();
		if (UnitActionLog.Enabled)
			LogNavMove("reached", reachedDest, reachedDest, m_Mode, true, "earlyArrival rem=" + UnitActionLog.F2(reachedRem));
		ForceNavHotPathRefresh();
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		m_Agent = GetComponent<NavMeshAgent>();
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_GrenadeThrowController == null)
			m_GrenadeThrowController = GetComponent<UnitGrenadeThrowController>();
		if (m_SpineHorizontalAim == null)
			m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();
		if (m_WeaponAiming == null)
			m_WeaponAiming = GetComponent<UnitWeaponAiming>();
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		if (m_SelfStabilization == null)
			m_SelfStabilization = GetComponent<UnitSelfStabilizationController>();
		if (m_StabilizeOther == null)
			m_StabilizeOther = GetComponent<UnitStabilizeOtherController>();
		m_CachedRtsMember = GetComponent<RtsUnitMember>();
		EnsureNavState();

		m_Agent.updatePosition = true;
		m_Agent.updateRotation = false;
		m_Agent.stoppingDistance = m_StoppingDistance;

		if (m_Animator != null)
			m_Animator.applyRootMotion = false;

		m_TargetAgentSpeed = m_Agent != null ? m_Agent.speed : 0f;
		ApplyTierSpeed();
		if (m_StanceSource != null)
			m_LastStance = m_StanceSource.CurrentStance;
		ForceNavHotPathRefresh();
	}

	private void OnEnable()
	{
		ForceNavHotPathRefresh();
		BindNavStateEvents();
	}

	private void OnDisable()
	{
		UnbindNavStateEvents();
	}

	private void ResolveTargetSelector()
	{
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
	}

	private void Start()
	{
		if (m_Agent != null && m_WarpToNavMeshOnStart && !m_Agent.isOnNavMesh)
		{
			if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, m_WarpSearchRadius, NavMesh.AllAreas))
			{
				m_Agent.Warp(hit.position);
				Debug.LogWarning("UnitNavLocomotionDriver: юнит не на NavMesh — перенос к ближайшей точке.", this);
			}
			else
				Debug.LogError("UnitNavLocomotionDriver: нет точки на NavMesh в радиусе Warp Search Radius.", this);
		}
	}

	private void Update()
	{
		if (PerformanceIsolation.DisableNavigation)
		{
			if (m_Agent != null && m_Agent.isOnNavMesh)
				m_Agent.isStopped = true;
			return;
		}
		if (PerformanceIsolation.DisableNavDriver)
		{
			if (m_Agent != null && m_Agent.isOnNavMesh)
				m_Agent.isStopped = true;
			return;
		}
		if (m_Agent == null)
			return;
		if (!IsConscious())
		{
			m_HasPendingNavOrder = false;
			HardStop();
			if (!PerformanceIsolation.DisableNavAnimatorPush && ShouldRunAnimatorPush())
				RunPushAnimatorSampled();
			return;
		}

		if (!IsNavAgentOperational())
			return;

		using (InfantryProfilerMarkers.NavDriver.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavDriver);
			try
			{
				PerfDiagWork.NavDriverUpdates++;

				if (m_HasPendingNavOrder && !IsStanceTransitionMovementBlocked())
					ConsumePendingNavOrder();

				bool stanceMovementBlocked = IsStanceTransitionMovementBlocked();
				if (stanceMovementBlocked)
					m_Agent.isStopped = true;
				else if (m_StanceMovementWasBlocked && m_Agent.isStopped && NavAgentHasIncompletePath())
					m_Agent.isStopped = false;

				m_StanceMovementWasBlocked = stanceMovementBlocked;

				if (!stanceMovementBlocked)
					TryEarlyArrivalStop();

				UpdateMoveTierForStanceChanges();
				UpdateAgentSpeedToTarget();
				UpdateAlertFacingLifetime();
				ObserveContinuousPresentationDirty();
				if (!PerformanceIsolation.DisableNavFacing)
				{
					bool manualRouteFacing =
						OverrideFacingAngle.HasValue &&
						m_CachedRtsMember != null &&
						m_CachedRtsMember.IsRotatingToRouteFacing;
					if (manualRouteFacing)
						m_ForceFacingApply = true;
					if (m_PresentationDirty.FacingDirty || m_ForceFacingApply || manualRouteFacing ||
					    HasActiveAlertFacing)
						RunFacingSampled();
					else
						PerfDiagWork.NoteNavFacingEarlySkip();
				}
				if (!PerformanceIsolation.DisableNavAnimatorPush)
				{
					if (ShouldRunAnimatorPush())
						RunPushAnimatorSampled();
					else
						PerfDiagWork.NoteNavAnimatorEarlySkip();
				}
				TryRestoreReadyAfterSprintWhenStopped();
				TryRestoreReadyAfterRunWhenStopped();
				SyncNavStateFromRuntime();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private void UpdateAlertFacingLifetime()
	{
		if (m_AlertFacingUntilTime <= 0f || Time.time < m_AlertFacingUntilTime)
			return;
		m_AlertFacingUntilTime = 0f;
		m_ForceFacingApply = true;
		m_PresentationDirty.MarkFacing();
	}

	private void RunFacingSampled()
	{
		using (InfantryProfilerMarkers.NavFacing.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavFacing);
			try
			{
				var input = new NavFacingApplyPolicy.Input
				{
					Fingerprint = ComputeFacingInputFingerprint(),
					YawErrorDegrees = EstimateFacingYawErrorDegrees()
				};
				bool force = m_ForceFacingApply;
				bool bypass = PerformanceIsolation.BypassNavFacingGate;
				if (!NavFacingApplyPolicy.ShouldApply(
					    m_FacingApplyState,
					    input,
					    m_FacingApplyConfig,
					    force,
					    bypass))
				{
					PerfDiagWork.NoteNavFacingGateResult(false, force && !bypass);
					m_ForceFacingApply = false;
					m_PresentationDirty.ClearFacing();
					return;
				}

				UpdateFacing();
				m_FacingApplyState = NavFacingApplyPolicy.RecordApply(input.Fingerprint);
				PerfDiagWork.NoteNavFacingGateResult(true, force && !bypass);
				m_ForceFacingApply = false;
				m_PresentationDirty.ClearFacing();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private bool ShouldRunAnimatorPush()
	{
		if (m_ForceAnimatorPush)
			return true;
		if (m_PresentationDirty.AnimatorDirty)
			return true;
		return IsPlanarMoving() || HasActiveMoveIntentCached();
	}

	private void ObserveContinuousPresentationDirty()
	{
		bool moving = IsPlanarMoving() || HasActiveMoveIntentCached();
		if (!moving)
		{
			m_HasLastObservedMoveDirection = false;
			m_HasLastObservedSpeed01 = false;
			return;
		}

		if (TryGetMovementFacingDirection(out Vector3 facingDir) &&
		    NavMovementDirectionDirtyPolicy.ShouldMarkFacingDirty(
			    moving,
			    facingDir,
			    ref m_LastObservedMoveDirection,
			    ref m_HasLastObservedMoveDirection,
			    m_MovementFacingDirectionThresholdDegrees))
		{
			m_PresentationDirty.MarkFacing();
			m_PresentationDirty.MarkAnimator();
		}

		if (!IsNavAgentOperational())
			return;

		Vector3 vel = m_Agent.velocity;
		vel.y = 0f;
		float speedScale = GetNavSpeedScale();
		float speed01 = speedScale > 0.0001f ? Mathf.Clamp01(vel.magnitude / speedScale) : 0f;
		if (NavAnimatorSpeedDirtyPolicy.ShouldMarkAnimatorDirty(
			    speed01,
			    ref m_LastObservedSpeed01,
			    m_AnimatorPushConfig.QuantizeStep,
			    m_HasLastObservedSpeed01))
		{
			m_HasLastObservedSpeed01 = true;
			m_PresentationDirty.MarkAnimator();
		}
	}

	private void RunPushAnimatorSampled()
	{
		using (InfantryProfilerMarkers.NavAnimatorPush.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavAnimatorPush);
			try
			{
				PushAnimator();
				m_PresentationDirty.ClearAnimator();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private void LateUpdate()
	{
		if (PerformanceIsolation.DisableNavigation)
			return;
		LogFacingSystemIfNeeded();
	}
	#endregion

	#region Private Methods
	private void LogNavMove(string _verb, Vector3 _dest, Vector3 _snapped, MoveTier _tier, bool _ok, string _fail)
	{
		if (!UnitActionLog.Enabled)
			return;
		string reason = "None";
		if (TryGetComponent(out IUnitMoveCommand move) && move != null && move.Reason != UnitNavigationReason.None)
			reason = move.Reason.ToString();
		string rem = UnitActionLog.AgentRemaining(m_Agent);
		string payload =
			_verb +
			" dest=" + UnitActionLog.Vec(_dest) +
			" snapped=" + UnitActionLog.Vec(_snapped) +
			" tier=" + _tier +
			" reason=" + reason +
			" ok=" + (_ok ? "1" : "0") +
			" remaining=" + rem +
			" path=" + UnitActionLog.AgentPath(m_Agent) +
			" source=NavDriver";
		if (!string.IsNullOrEmpty(_fail))
			payload += " fail=" + _fail;
		UnitActionLog.Write(this, UnitActionLog.Move, payload);
		if (_verb == "issue" || _verb == "stop" || _verb == "reached" || !_ok)
			UnitActionLog.Timeline(UnitActionLog.Move, "actor=" + UnitActionLog.Slot(this) + " " + payload);
	}

	private NavIssueResult IssueNavOrderInternal(
		Vector3 _destination,
		MoveTier _moveTier,
		UnitNavigationReason _reason)
	{
		if (!IsConscious())
			return NavIssueResult.Failed;
		if (IsHealingBlocked())
			return NavIssueResult.Failed;

		TacticalNavIssue.ReadAgentBefore(
			m_Agent,
			out bool pathPendingBefore,
			out string pathStatusBefore,
			out string remainingBefore,
			out Vector3 oldDest,
			out bool hasOld);
		bool destChanged = !hasOld ||
		                   !TacticalNavIssueMath.AreDestinationsEquivalent(oldDest, _destination) ||
		                   _moveTier != m_LastIssuedTier ||
		                   _reason != m_LastIssuedReason;
		if (!m_HasLastIssuedDestination)
			destChanged = true;

		bool coalesce = TacticalNavIssueMath.ShouldCoalesce(
			pathPendingBefore,
			m_HasLastIssuedDestination && Time.frameCount == m_LastIssueFrame,
			m_HasLastIssuedDestination,
			m_LastIssuedDestination,
			m_LastIssuedTier,
			m_LastIssuedReason,
			_destination,
			_moveTier,
			_reason);

		string requestId = UnitDiagnosticIdFactory.NextNavIssue();
		if (pathPendingBefore)
			TacticalNavIssue.NotePending();

		if (coalesce)
		{
			string payload = TacticalNavIssue.Format(
				requestId,
				_reason,
				oldDest,
				hasOld,
				_destination,
				false,
				pathPendingBefore,
				pathStatusBefore,
				remainingBefore,
				false,
				NavIssueResult.Coalesced);
			TacticalNavIssue.Emit(
				this,
				payload,
				NavIssueResult.Coalesced,
				false);
			return NavIssueResult.Coalesced;
		}

		if (_moveTier == MoveTier.Sprint)
			m_ReadyHands?.SuppressReadyForSprintIfNeeded();
		if (_moveTier == MoveTier.Run)
			m_ReadyHands?.SuppressReadyForRunIfNeeded();

		if (IsStanceTransitionMovementBlocked())
		{
			m_PendingNavDestination = _destination;
			m_PendingNavOverridesMode = true;
			m_PendingNavMode = _moveTier;
			m_HasPendingNavOrder = true;
			m_LastIssuedDestination = _destination;
			m_HasLastIssuedDestination = true;
			m_LastIssuedTier = _moveTier;
			m_LastIssuedReason = _reason;
			if (_moveTier != MoveTier.Sprint)
				m_ReadyHands?.TryRestoreReadyAfterSprint(false);
			if (_moveTier != MoveTier.Run)
				m_ReadyHands?.TryRestoreReadyAfterRun(false);
			string deferred = TacticalNavIssue.Format(
				requestId,
				_reason,
				oldDest,
				hasOld,
				_destination,
				destChanged,
				pathPendingBefore,
				pathStatusBefore,
				remainingBefore,
				false,
				NavIssueResult.Issued);
			TacticalNavIssue.Emit(this, deferred, NavIssueResult.Issued, false);
			ForceNavHotPathRefresh();
			return NavIssueResult.Issued;
		}

		bool destEquivalent = m_HasLastIssuedDestination &&
		                      TacticalNavIssueMath.AreDestinationsEquivalent(m_LastIssuedDestination, _destination) &&
		                      m_LastIssuedTier == _moveTier &&
		                      m_LastIssuedReason == _reason;
		bool pendingReissue = TacticalNavIssueMath.WouldBePendingReissue(
			pathPendingBefore,
			true,
			destEquivalent);

		m_Agent.isStopped = false;
		m_Mode = _moveTier;
		EnsureStandingForFastMoveIfNeeded();
		m_Agent.ResetPath();
		TacticalNavIssue.NoteReset();
		m_Agent.SetDestination(_destination);
		TacticalNavIssue.NoteSetDestination();
		ApplyTierSpeed();
		m_LastIssuedDestination = _destination;
		m_HasLastIssuedDestination = true;
		m_LastIssuedTier = _moveTier;
		m_LastIssuedReason = _reason;
		m_LastIssueFrame = Time.frameCount;
		PrimeAnimatorForMoveStart();
		if (_moveTier != MoveTier.Sprint)
			m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		if (_moveTier != MoveTier.Run)
			m_ReadyHands?.TryRestoreReadyAfterRun(false);

		string issued = TacticalNavIssue.Format(
			requestId,
			_reason,
			oldDest,
			hasOld,
			_destination,
			destChanged,
			pathPendingBefore,
			pathStatusBefore,
			remainingBefore,
			true,
			NavIssueResult.Issued);
		TacticalNavIssue.Emit(this, issued, NavIssueResult.Issued, pendingReissue);
		ForceNavHotPathRefresh();
		return NavIssueResult.Issued;
	}

	private void IssueNavOrderContinuousInternal(Vector3 _destination, MoveTier _moveTier)
	{
		if (!IsConscious())
			return;
		if (IsHealingBlocked())
			return;

		if (_moveTier == MoveTier.Sprint)
			m_ReadyHands?.SuppressReadyForSprintIfNeeded();
		if (_moveTier == MoveTier.Run)
			m_ReadyHands?.SuppressReadyForRunIfNeeded();

		if (IsStanceTransitionMovementBlocked())
		{
			m_PendingNavDestination = _destination;
			m_PendingNavOverridesMode = true;
			m_PendingNavMode = _moveTier;
			m_HasPendingNavOrder = true;
			if (_moveTier != MoveTier.Sprint)
				m_ReadyHands?.TryRestoreReadyAfterSprint(false);
			if (_moveTier != MoveTier.Run)
				m_ReadyHands?.TryRestoreReadyAfterRun(false);
			return;
		}

		m_Agent.isStopped = false;
		if (_moveTier != m_Mode)
		{
			m_Mode = _moveTier;
			EnsureStandingForFastMoveIfNeeded();
			ApplyTierSpeed();
		}

		m_Agent.SetDestination(_destination);
		if (_moveTier != MoveTier.Sprint)
			m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		if (_moveTier != MoveTier.Run)
			m_ReadyHands?.TryRestoreReadyAfterRun(false);
	}

	private void UpdateMoveTierForStanceChanges()
	{
		if (m_StanceSource == null)
			return;

		LocomotionStance stance = m_StanceSource.CurrentStance;
		if (stance == m_LastStance)
			return;

		if (m_AfterStandUpWalkAnimHoldSeconds > 0.001f &&
		    HasActiveMoveIntent() &&
		    stance == LocomotionStance.Standing &&
		    m_LastStance == LocomotionStance.Prone)
			m_PostStandLowNavSpeedUntil = Time.time + m_AfterStandUpWalkAnimHoldSeconds;

		if ((stance == LocomotionStance.Crouch && m_LastStance == LocomotionStance.Standing) ||
		    (stance == LocomotionStance.Standing && m_LastStance == LocomotionStance.Crouch) ||
		    (stance == LocomotionStance.Prone && m_LastStance == LocomotionStance.Standing) ||
		    (stance == LocomotionStance.Standing && m_LastStance == LocomotionStance.Prone) ||
		    (stance == LocomotionStance.Prone && m_LastStance == LocomotionStance.Crouch) ||
		    (stance == LocomotionStance.Crouch && m_LastStance == LocomotionStance.Prone))
		{
			m_Mode = MoveTier.Walk;
			if (!HasPendingSprintOrder())
				m_ReadyHands?.TryRestoreReadyAfterSprint(false);
			if (!HasPendingRunOrder())
				m_ReadyHands?.TryRestoreReadyAfterRun(false);
		}

		m_LastStance = stance;
		ApplyTierSpeed();
		ForceNavHotPathRefresh();
	}

	private void ApplyTierSpeed()
	{
		m_TargetAgentSpeed = ResolveCurrentCruiseSpeed();
		UpdateAgentSpeedToTarget();
	}

	private float ResolveCurrentCruiseSpeed()
	{
		if (m_StanceSource != null)
		{
			switch (m_StanceSource.CurrentStance)
			{
				case LocomotionStance.Crouch:
					return GetCrouchAgentSpeed();
				case LocomotionStance.Prone:
					return m_ProneCrawlSpeed;
			}
		}

		return GetStandingTierSpeed();
	}

	private bool HasEquippedWeapon()
	{
		return m_ReadyHands != null && m_ReadyHands.IsWeaponEquipped();
	}

	private bool IsArmedReadyLocomotion()
	{
		if (!HasEquippedWeapon())
			return false;
		if (m_Animator != null && m_Animator.isInitialized)
			return m_Animator.GetBool(s_WeaponReady);
		return m_ReadyHands.IsWeaponEquippedAndReady();
	}

	private float GetNavSpeedScale()
	{
		float scale = HasEquippedWeapon() ? m_SprintSpeed : m_SprintSpeedNoWeapon;
		return Mathf.Max(0.01f, scale);
	}

	private float GetCrouchAgentSpeed()
	{
		if (!HasEquippedWeapon())
			return m_CrouchWalkSpeedNoWeapon;
		return IsArmedReadyLocomotion() ? m_CrouchWalkSpeedReady : m_CrouchWalkSpeed;
	}

	private void UpdateAgentSpeedToTarget()
	{
		if (m_Agent == null)
			return;

		// Idle (same semantics as PushAnimator:moving): clear NavMeshAgent.speed smoothing leftovers.
		// Cruise resolve (Animator.GetBool + equipment reads) runs only when moving —
		// the idle branch below uses the stale m_TargetAgentSpeed exactly as before.
		Vector3 planarVelocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		bool moving = planarVelocity.magnitude > m_StopVelocityEpsilon || HasActiveMoveIntentCached();
		if (!moving)
		{
			m_Agent.speed = 0f;
			float targetWhileStopped = Mathf.Max(0.01f, m_TargetAgentSpeed);
			float accelBasisWhileStopped = Mathf.Max(m_Agent.speed, targetWhileStopped);
			m_Agent.acceleration = Mathf.Max(m_AgentAcceleration, accelBasisWhileStopped * 4.5f);
			return;
		}

		m_TargetAgentSpeed = ResolveCurrentCruiseSpeed();

		float target = Mathf.Max(0.01f, m_TargetAgentSpeed * FormationSpeedMultiplier * StaminaSpeedMultiplier);

		if (m_AgentSpeedSmoothSeconds <= 0.0001f)
		{
			m_Agent.speed = target;
		}
		else
		{
			float current = m_Agent.speed;
			float smoothSeconds = target >= current ? m_AgentSpeedSmoothSeconds : m_AgentSpeedSmoothSecondsDecel;
			if (smoothSeconds <= 0.0001f)
				m_Agent.speed = target;
			else
			{
				float maxDelta = Time.deltaTime * (target / smoothSeconds);
				m_Agent.speed = Mathf.MoveTowards(current, target, maxDelta);
			}
		}

		float accelBasis = Mathf.Max(m_Agent.speed, target);
		m_Agent.acceleration = Mathf.Max(m_AgentAcceleration, accelBasis * 4.5f);
	}

	private float GetStandingTierSpeed()
	{
		if (!HasEquippedWeapon())
		{
			switch (m_Mode)
			{
				case MoveTier.Run:
					return m_RunSpeedNoWeapon;
				case MoveTier.Sprint:
					return m_SprintSpeedNoWeapon;
				default:
					return m_WalkSpeedNoWeapon;
			}
		}

		bool ready = IsArmedReadyLocomotion();
		switch (m_Mode)
		{
			case MoveTier.Run:
				return ready ? m_RunSpeedReady : m_RunSpeed;
			case MoveTier.Sprint:
				return m_SprintSpeed;
			default:
				return ready ? m_WalkSpeedReady : m_WalkSpeed;
		}
	}

	/// <summary>
	/// Per-frame memoized intent for the driver's own polling (Update calls it
	/// up to 3× per unit per frame, each read is ~6 native NavMeshAgent calls).
	/// External readers keep the direct <see cref="HasMoveIntent"/> property:
	/// orders issued mid-frame by other scripts must be visible immediately.
	/// </summary>
	private bool HasActiveMoveIntentCached()
	{
		int frame = Time.frameCount;
		if (m_IntentCacheFrame == frame)
			return m_IntentCacheValue;
		m_IntentCacheFrame = frame;
		m_IntentCacheValue = HasActiveMoveIntent();
		return m_IntentCacheValue;
	}

	private bool HasActiveMoveIntent()
	{
		if (!IsNavAgentOperational())
			return false;

		if (m_Agent.isStopped)
			return false;
		if (m_Agent.pathPending)
			return true;
		if (m_Agent.pathStatus == NavMeshPathStatus.PathPartial)
			return true;
		if (!m_Agent.hasPath)
			return false;
		if (float.IsPositiveInfinity(m_Agent.remainingDistance))
			return true;
		return m_Agent.remainingDistance > m_Agent.stoppingDistance + 0.02f;
	}

	private bool NavAgentHasIncompletePath()
	{
		if (!IsNavAgentOperational())
			return false;

		if (m_Agent.pathPending)
			return true;
		if (m_Agent.pathStatus == NavMeshPathStatus.PathPartial)
			return true;
		if (!m_Agent.hasPath)
			return false;
		if (float.IsPositiveInfinity(m_Agent.remainingDistance))
			return true;
		return m_Agent.remainingDistance > m_Agent.stoppingDistance + 0.02f;
	}

	private Vector3 PlanarLocomotionDirection(out float _planarSpeed, out bool _hasGoalAhead)
	{
		if (!IsNavAgentOperational())
		{
			_planarSpeed = 0f;
			_hasGoalAhead = false;
			return transform.forward;
		}

		Vector3 velocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		_planarSpeed = velocity.magnitude;
		_hasGoalAhead = HasActiveMoveIntentCached();

		if (_planarSpeed > m_StopVelocityEpsilon)
			return velocity.normalized;

		if (_hasGoalAhead)
		{
			Vector3 toGoal = m_Agent.steeringTarget - transform.position;
			toGoal.y = 0f;
			return toGoal.sqrMagnitude > 1e-4f ? toGoal.normalized : transform.forward;
		}

		return transform.forward;
	}

	private bool TryGetMovementFacingDirection(out Vector3 _direction)
	{
		_direction = Vector3.zero;

		Vector3 velocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		if (velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon)
		{
			_direction = velocity.normalized;
			return true;
		}

		if (!NavAgentHasIncompletePath())
			return false;

		Vector3 toSteer = m_Agent.steeringTarget - transform.position;
		toSteer.y = 0f;
		if (toSteer.sqrMagnitude < 1e-6f)
			return false;

		_direction = toSteer.normalized;
		return true;
	}

	private void ApplyFacingDirection(Vector3 _direction)
	{
		if (_direction.sqrMagnitude < 1e-6f)
			return;

		Quaternion targetRotation = Quaternion.LookRotation(_direction, Vector3.up);
		float angleDiff = Quaternion.Angle(transform.rotation, targetRotation);
		HandleTurnReady(angleDiff);
		transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, m_RotateSpeed * Time.deltaTime);
	}

	private void UpdateFacing()
	{
		ResolveTargetSelector();
		float yawBefore = transform.eulerAngles.y;
		string mode = "none";
		string detail = "";
		try
		{
			if (m_GrenadeThrowController != null && (m_GrenadeThrowController.IsAiming || m_GrenadeThrowController.IsThrowAnimPlaying))
			{
				mode = "blocked";
				detail = "grenade";
				return;
			}

			if (ShouldApplyManualFacingOverride())
			{
				m_EngageYawVelocity = 0f;
				mode = "manual";
				detail = $"arrowYaw={OverrideFacingAngle.Value:F1}";
				float bodyYaw = ResolveHorizontalFacingBodyYaw(OverrideFacingAngle.Value);
				Vector3 overrideDir = UnitHorizontalFacingUtility.YawDegreesToForwardXZ(bodyYaw);
				ApplyFacingDirection(overrideDir);
				return;
			}

			if (m_CachedRtsMember != null &&
			    m_CachedRtsMember.IsRotatingToRouteFacing &&
			    !m_CachedRtsMember.ShouldYieldRouteFacingToCombatTarget)
			{
				mode = "blocked";
				detail = "routeFacing";
				return;
			}

			if (IsRunActive() || IsSprintActive())
			{
				m_EngageYawVelocity = 0f;
				mode = "move";
				detail = IsSprintActive() ? "sprint" : "run";
				if (TryGetMovementFacingDirection(out Vector3 moveDirection))
					ApplyFacingDirection(moveDirection);
				return;
			}

			if (IsEngagingVisibleTarget())
			{
				if (TryApplyCombatWalkBarrelFacing(ref mode, ref detail))
					return;

				if (m_SpineHorizontalAim == null)
					m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();

				if (m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsActive)
				{
					if (!TryGetRootBodyToTargetYaw(out float bodyToTargetYaw))
					{
						mode = "engageSpine";
						detail = "noBodyYaw";
						return;
					}

					HandleTurnReady(Mathf.Abs(bodyToTargetYaw));

					if (!m_SpineHorizontalAim.WantsRootRecenter)
					{
						m_EngageYawVelocity = 0f;
						mode = "engageSpine";
						detail = $"hold body↔target={bodyToTargetYaw:F1}° absorb={m_SpineHorizontalAim.CurrentAbsorbedYawDegrees:F1}°";
						return;
					}

					mode = "engageSpine";
					detail = $"recenter body↔target={bodyToTargetYaw:F1}°";
					float currentYaw = transform.eulerAngles.y;
					float targetYaw = currentYaw + bodyToTargetYaw;
					float newYaw = Mathf.SmoothDampAngle(
						currentYaw,
						targetYaw,
						ref m_EngageYawVelocity,
						m_FacingTargetYawSmoothTime);
					transform.rotation = Quaternion.Euler(0f, newYaw, 0f);
					return;
				}

				if (!TryResolveEngageFacing(out Vector3 origin, out Vector3 facingForwardXZ))
				{
					mode = "engageRoot";
					detail = "noOrigin";
					return;
				}

				if (m_TargetSelector == null ||
				    !m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
				{
					mode = "engageRoot";
					detail = "noAimPoint";
					return;
				}
				Vector3 toTarget = aimPoint - origin;
				toTarget.y = 0f;
				if (toTarget.sqrMagnitude < 1e-6f)
				{
					mode = "engageRoot";
					detail = "noAimPoint";
					return;
				}

				Vector3 engageDir = toTarget.normalized;
				float yawError = Vector3.SignedAngle(facingForwardXZ, engageDir, Vector3.up);
				HandleTurnReady(Mathf.Abs(yawError));
				if (Mathf.Abs(yawError) <= m_EngageFacingDeadZoneDegrees)
				{
					m_EngageYawVelocity = 0f;
					mode = "engageRoot";
					detail = "deadzone";
					return;
				}
				mode = "engageRoot";
				detail = $"yawErr={yawError:F1}°";
				float fallbackCurrentYaw = transform.eulerAngles.y;
				float fallbackTargetYaw = fallbackCurrentYaw + yawError;
				float fallbackNewYaw = Mathf.SmoothDampAngle(
					fallbackCurrentYaw,
					fallbackTargetYaw,
					ref m_EngageYawVelocity,
					m_FacingTargetYawSmoothTime);
				transform.rotation = Quaternion.Euler(0f, fallbackNewYaw, 0f);
				return;
			}

			if (TryApplyAlertFacing(ref mode, ref detail))
				return;

			string engageGate = UnitFacingDebugLog.DiagnoseEngageGate(
				IsRunActive(),
				IsSprintActive(),
				false,
				m_ReadyHands,
				m_TargetSelector);
			m_EngageYawVelocity = 0f;

			bool readyIdleHoldFacing = m_ReadyHands != null && m_ReadyHands.WantsCombatTargetFacing();
			Vector3 direction = Vector3.zero;
			Vector3 velocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
			float planarSpeed = velocity.magnitude;

			if (planarSpeed > m_StopVelocityEpsilon)
			{
				mode = "path";
				detail = $"vel engage={engageGate}";
				direction = velocity.normalized;
			}
			else if (NavAgentHasIncompletePath())
			{
				if (readyIdleHoldFacing)
				{
					m_ReadyHands?.TryRestoreReadyAfterTurn(false);
					m_TurnSuppressedReady = false;
					mode = "idleHold";
					detail = $"pathPending engage={engageGate}";
					return;
				}

				Vector3 toSteer = m_Agent.steeringTarget - transform.position;
				toSteer.y = 0f;
				if (toSteer.sqrMagnitude < 1e-6f)
				{
					mode = "path";
					detail = $"steerEmpty engage={engageGate}";
					return;
				}

				mode = "path";
				detail = $"steer engage={engageGate}";
				direction = toSteer.normalized;
			}
			else
			{
				m_ReadyHands?.TryRestoreReadyAfterTurn(false);
				m_TurnSuppressedReady = false;
				mode = "idle";
				detail = $"engage={engageGate}";
				return;
			}

			ApplyFacingDirection(direction);
		}
		finally
		{
			m_FacingLogMode = mode;
			m_FacingLogDetail = detail;
			m_FacingLogRootDelta = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y);
		}
	}

	private void HandleTurnReady(float _angleDegrees)
	{
		if (_angleDegrees > 90f)
		{
			if (!m_TurnSuppressedReady)
			{
				m_ReadyHands?.SuppressReadyForTurnIfNeeded();
				m_TurnSuppressedReady = true;
				if (m_LogFacingSystem && UnitFacingDebugLog.ShouldLog(m_CachedRtsMember))
				{
					UnitFacingDebugLog.EmitEvent(
						this,
						"turnSuppress",
						$"angle={_angleDegrees:F1}° pose={m_ReadyHands?.EffectivePoseState}");
				}
			}
		}
		else if (_angleDegrees < 20f && m_TurnSuppressedReady)
		{
			m_ReadyHands?.TryRestoreReadyAfterTurn(false);
			m_TurnSuppressedReady = false;
			if (m_LogFacingSystem && UnitFacingDebugLog.ShouldLog(m_CachedRtsMember))
			{
				UnitFacingDebugLog.EmitEvent(
					this,
					"turnRestore",
					$"angle={_angleDegrees:F1}° pose={m_ReadyHands?.EffectivePoseState}");
			}
		}
	}

	private void LogFacingSystemIfNeeded()
	{
		if (!m_LogFacingSystem)
			return;
		if (!UnitFacingDebugLog.ShouldLog(m_CachedRtsMember))
			return;

		ResolveTargetSelector();

		bool modeChanged = m_LastEmittedFacingMode != m_FacingLogMode;
		if (!modeChanged && Time.unscaledTime < m_NextFacingLogTime)
			return;

		if (m_WeaponAiming == null)
			m_WeaponAiming = GetComponent<UnitWeaponAiming>();

		m_LastEmittedFacingMode = m_FacingLogMode;
		m_NextFacingLogTime = Time.unscaledTime + Mathf.Max(0.05f, m_LogFacingIntervalSeconds);
		UnitFacingDebugLog.EmitSnapshot(
			this,
			m_FacingLogMode,
			m_FacingLogDetail,
			m_FacingLogRootDelta,
			m_TurnSuppressedReady,
			m_ReadyHands,
			m_SpineHorizontalAim,
			m_Equipment,
			m_WeaponAiming,
			m_TargetSelector);
	}

	private bool TryApplyAlertFacing(ref string _mode, ref string _detail)
	{
		if (!HasActiveAlertFacing)
			return false;

		m_EngageYawVelocity = 0f;
		_mode = "alert";
		_detail = $"soundYaw={m_AlertFacingAngle:F1}°";
		Vector3 alertDirection = UnitHorizontalFacingUtility.YawDegreesToForwardXZ(m_AlertFacingAngle);
		ApplyFacingDirection(alertDirection);
		return true;
	}

	private bool TryApplyCombatWalkBarrelFacing(ref string _mode, ref string _detail)
	{
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (!UnitHorizontalFacingUtility.IsCombatShootWalk(
			    m_ReadyHands,
			    m_Animator,
			    IsRunActive() || IsSprintActive()))
			return false;

		if (m_ReloadController == null)
			m_ReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_ReloadController != null && m_ReloadController.IsReloadBusy)
			return false;

		ResolveTargetSelector();
		if (m_TargetSelector == null ||
		    !m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
			return false;

		if (!UnitHorizontalFacingUtility.TryGetTargetWorldYaw(transform, aimPoint, out float desiredBarrelYaw))
			return false;

		float bodyYaw = ResolveHorizontalFacingBodyYaw(desiredBarrelYaw);
		float currentYaw = transform.eulerAngles.y;
		float yawError = Mathf.DeltaAngle(currentYaw, bodyYaw);
		HandleTurnReady(Mathf.Abs(yawError));
		if (Mathf.Abs(yawError) <= m_EngageFacingDeadZoneDegrees)
		{
			m_EngageYawVelocity = 0f;
			_mode = "engageAimWalk";
			_detail = "deadzone";
			return true;
		}
		_mode = "engageAimWalk";
		_detail = $"barrelYaw={desiredBarrelYaw:F1}° bodyYaw={bodyYaw:F1}° err={yawError:F1}°";
		float newYaw = Mathf.SmoothDampAngle(
			currentYaw,
			bodyYaw,
			ref m_EngageYawVelocity,
			m_FacingTargetYawSmoothTime);
		transform.rotation = Quaternion.Euler(0f, newYaw, 0f);
		return true;
	}

	private bool IsEngagingVisibleTarget()
	{
		ResolveTargetSelector();
		return m_TargetSelector != null &&
		       m_TargetSelector.HasSelectedAimPoint &&
		       m_TargetSelector.SelectedTarget != null &&
		       ShouldRotateRootTowardVisionTarget();
	}

	private bool TryGetRootBodyToTargetYaw(out float _bodyToTargetYaw)
	{
		_bodyToTargetYaw = 0f;
		ResolveTargetSelector();
		if (m_TargetSelector == null ||
		    !m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
			return false;

		Vector3 toTarget = aimPoint - transform.position;
		toTarget.y = 0f;
		if (toTarget.sqrMagnitude < 1e-6f)
			return false;

		Vector3 bodyFwd = transform.forward;
		bodyFwd.y = 0f;
		if (bodyFwd.sqrMagnitude < 1e-6f)
			return false;

		_bodyToTargetYaw = Vector3.SignedAngle(bodyFwd.normalized, toTarget.normalized, Vector3.up);
		return true;
	}

	private bool TryResolveEngageFacing(out Vector3 _origin, out Vector3 _facingForwardXZ)
	{
		_origin = default;
		_facingForwardXZ = default;

		if (m_Vision == null)
			return false;

		bool largeBarrelOffset =
			UnitHorizontalFacingUtility.TryGetBodyBarrelYawOffset(transform, m_Equipment, out float bodyBarrel) &&
			Mathf.Abs(bodyBarrel) >= m_EngageRootFacingWhenBarrelOffsetExceeds;

		if (largeBarrelOffset)
		{
			_origin = transform.position;
			_facingForwardXZ = transform.forward;
			_facingForwardXZ.y = 0f;
			if (_facingForwardXZ.sqrMagnitude < 1e-6f)
				return false;
			_facingForwardXZ.Normalize();
			return true;
		}

		return m_Vision.TryGetEngageFacingOriginWorld(out _origin) &&
		       m_Vision.TryGetEngageFacingForwardXZ(out _facingForwardXZ);
	}

	private bool ShouldApplyManualFacingOverride()
	{
		if (!OverrideFacingAngle.HasValue)
			return false;

		if (m_CachedRtsMember != null)
		{
			RtsUnitMember.ArrowPriorityPhase phase = m_CachedRtsMember.CurrentArrowPriorityPhase;
			if (phase == RtsUnitMember.ArrowPriorityPhase.BlueHold ||
			    phase == RtsUnitMember.ArrowPriorityPhase.GreenHold)
				return true;
		}

		// Цель всегда приоритетнее жёлтой стрелки: пока есть engage — крутим корень на цель.
		// После потери/убийства цели OverrideFacingAngle остаётся и юнит возвращается к стрелке.
		if (IsEngagingVisibleTarget())
			return false;

		if (m_CachedRtsMember != null)
		{
			RtsUnitMember.ArrowPriorityPhase phase = m_CachedRtsMember.CurrentArrowPriorityPhase;
			if (phase == RtsUnitMember.ArrowPriorityPhase.Turning ||
			    phase == RtsUnitMember.ArrowPriorityPhase.YellowReturning)
				return true;
		}

		bool moving = IsPlanarMoving();
		bool hasIntent = m_CachedRtsMember != null && m_CachedRtsMember.HasActiveMovementIntent;
		if (m_CachedRtsMember != null && !m_CachedRtsMember.WantsReady &&
		    (moving || hasIntent) &&
		    !m_CachedRtsMember.AllowsInMovementManualFacingOverride &&
		    !m_CachedRtsMember.IsRotatingToRouteFacing)
		{
			return false;
		}

		return true;
	}

	private bool IsConscious()
	{
		return m_Consciousness == null || m_Consciousness.IsConscious;
	}

	private bool IsHealingBlocked()
	{
		if (m_SelfStabilization != null &&
		    (m_SelfStabilization.IsSelfHealing || m_SelfStabilization.IsHealPresentationActive))
			return true;
		if (m_StabilizeOther != null &&
		    (m_StabilizeOther.IsStabilizingOther || m_StabilizeOther.IsHealPresentationActive))
			return true;
		return false;
	}

	private bool IsNavAgentOperational()
	{
		return m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh;
	}

	private bool ShouldRotateRootTowardVisionTarget()
	{
		if (IsSprintActive() || IsRunActive())
			return false;

		UnitRocketLauncherOrderController rocketOrder = GetComponent<UnitRocketLauncherOrderController>();
		if (rocketOrder != null &&
		    rocketOrder.IsBusy &&
		    (rocketOrder.CurrentPhase == RocketLauncherOrderPhase.Aiming ||
		     rocketOrder.CurrentPhase == RocketLauncherOrderPhase.Firing))
			return true;

		ResolveTargetSelector();
		if (m_TargetSelector != null && m_TargetSelector.GetEngageableSelectedTarget() != null)
			return true;

		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		return m_ReadyHands != null && m_ReadyHands.WantsCombatTargetFacing();
	}

	private float ResolveHorizontalFacingBodyYaw(float _desiredWorldYaw)
	{
		if (m_ReadyHands == null)
			m_ReadyHands = GetComponent<UnitWeaponReadyHandsLayer>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();

		return UnitHorizontalFacingUtility.ResolveHorizontalFacingBodyYaw(
			transform,
			m_Equipment,
			m_ReadyHands,
			_desiredWorldYaw);
	}

	private void PrimeAnimatorForMoveStart()
	{
		if (m_Animator == null)
			return;

		float speedScale = GetNavSpeedScale();
		float cruise01 = Mathf.Clamp01(m_Agent.speed / speedScale);
		float floor = cruise01 * m_StartNavSpeedFloor;
		m_SmoothSpeed01 = Mathf.Max(m_SmoothSpeed01, floor);
		m_SmoothSpeedVel = 0f;
		m_ForceAnimatorPush = true;
	}

	private void ConsumePendingNavOrder()
	{
		m_HasPendingNavOrder = false;
		m_Agent.isStopped = false;

		if (m_PendingNavOverridesMode)
			m_Mode = m_PendingNavMode;

		EnsureStandingForFastMoveIfNeeded();
		ApplyTierSpeed();
		m_Agent.ResetPath();
		m_Agent.SetDestination(m_PendingNavDestination);
		PrimeAnimatorForMoveStart();
		if (m_Mode != MoveTier.Sprint)
			m_ReadyHands?.TryRestoreReadyAfterSprint(false);
		if (m_Mode != MoveTier.Run)
			m_ReadyHands?.TryRestoreReadyAfterRun(false);
		ForceNavHotPathRefresh();
	}

	private void TryRestoreReadyAfterSprintWhenStopped()
	{
		if (m_Mode != MoveTier.Sprint || m_ReadyHands == null || m_Agent == null)
			return;
		if (HasPendingSprintOrder())
			return;
		if (NavAgentHasIncompletePath())
			return;

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		if (velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon || HasActiveMoveIntent())
			return;

		ForceWalkMoveMode();
	}

	private void TryRestoreReadyAfterRunWhenStopped()
	{
		if (m_Mode != MoveTier.Run || m_ReadyHands == null || m_Agent == null)
			return;
		if (HasPendingRunOrder())
			return;
		if (NavAgentHasIncompletePath())
			return;

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		if (velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon || HasActiveMoveIntent())
			return;

		ForceWalkMoveMode();
	}

	private bool HasPendingSprintOrder()
	{
		return m_HasPendingNavOrder && m_PendingNavOverridesMode && m_PendingNavMode == MoveTier.Sprint;
	}

	private bool HasPendingRunOrder()
	{
		return m_HasPendingNavOrder && m_PendingNavOverridesMode && m_PendingNavMode == MoveTier.Run;
	}

	private void EnsureStandingForFastMoveIfNeeded()
	{
		if (m_StanceSource == null)
			return;
		if (m_Mode != MoveTier.Run && m_Mode != MoveTier.Sprint)
			return;
		if (m_StanceSource.CurrentStance == LocomotionStance.Standing)
			return;

		LocomotionStance stanceBeforeStand = m_StanceSource.CurrentStance;
		if (m_AfterStandUpWalkAnimHoldSeconds > 0.001f && stanceBeforeStand == LocomotionStance.Prone)
			m_PostStandLowNavSpeedUntil = Time.time + m_AfterStandUpWalkAnimHoldSeconds;
		m_StanceSource.ForceStanding();
		m_LastStance = LocomotionStance.Standing;
	}

	private bool IsStanceTransitionMovementBlocked()
	{
		if (m_Animator == null)
			return false;

		string[] stateNames = GetStanceBlockingStateNamesForWeaponMode(m_Animator.GetInteger(s_WeaponMode));
		if (stateNames == null || stateNames.Length == 0)
			return false;

		if (m_Animator.IsInTransition(0))
		{
			AnimatorStateInfo next = m_Animator.GetNextAnimatorStateInfo(0);
			if (AnimatorStateMatchesAnyName(ref next, stateNames))
				return true;
			AnimatorStateInfo current = m_Animator.GetCurrentAnimatorStateInfo(0);
			if (AnimatorStateMatchesAnyName(ref current, stateNames))
				return true;
			return false;
		}

		AnimatorStateInfo info = m_Animator.GetCurrentAnimatorStateInfo(0);
		if (!AnimatorStateMatchesAnyName(ref info, stateNames))
			return false;

		float normalizedTime = info.normalizedTime;
		if (info.loop)
			normalizedTime %= 1f;
		return normalizedTime < 0.999f;
	}

	private static string[] GetStanceBlockingStateNamesForWeaponMode(int _weaponMode)
	{
		return _weaponMode switch
		{
			(int)LocomotionWeaponMode.Unarmed => s_UnarmedStanceBlockingStateNames,
			(int)LocomotionWeaponMode.Rifle => s_RifleStanceBlockingStateNames,
			(int)LocomotionWeaponMode.Pistol => s_RifleStanceBlockingStateNames,
			_ => null
		};
	}

	private static bool AnimatorStateMatchesAnyName(ref AnimatorStateInfo _info, string[] _stateNames)
	{
		for (int i = 0; i < _stateNames.Length; i++)
		{
			if (_info.IsName(_stateNames[i]))
				return true;
		}

		return false;
	}

	private void ApplyAnimatorLocomotionTierCap(ref int locomotionTier)
	{
		if (m_StanceSource == null || m_Animator == null)
			return;

		if (m_StanceSource.CurrentStance == LocomotionStance.Prone)
			return;

		int wm = m_Animator.GetInteger(s_WeaponMode);
		if (wm == (int)LocomotionWeaponMode.Unarmed && m_StanceSource.CurrentStance == LocomotionStance.Crouch)
			locomotionTier = Mathf.Min(locomotionTier, (int)MoveTier.Walk);
	}

	private bool IsBodyAlignedWithLocomotionDirection(float _maxAngleDegrees = 20f)
	{
		if (m_LastLocomotionWorldDirection.sqrMagnitude < 1e-6f)
			return true;

		Vector3 flatForward = transform.forward;
		flatForward.y = 0f;
		if (flatForward.sqrMagnitude < 1e-6f)
			return true;

		float angle = Vector3.Angle(flatForward.normalized, m_LastLocomotionWorldDirection);
		return angle < _maxAngleDegrees;
	}

	private void ApplyAnimatorLocomotionDirectionConstraints(ref int locomotionTier, float navSpeedOut)
	{
		ApplyAnimatorLocomotionTierCap(ref locomotionTier);

		if (m_StanceSource == null || m_Animator == null)
			return;

		LocomotionStance stance = m_StanceSource.CurrentStance;
		if (stance == LocomotionStance.Prone)
			return;

		int wm = m_Animator.GetInteger(s_WeaponMode);
		bool axisFwdOnly = navSpeedOut > 0.02f;
		bool rtsMarchIntent = m_CachedRtsMember != null && m_CachedRtsMember.HasActiveMovementIntent;
		bool rtsNotReadyFwdOnly = m_CachedRtsMember != null && !m_CachedRtsMember.WantsReady &&
		                          (axisFwdOnly || rtsMarchIntent) &&
		                          IsBodyAlignedWithLocomotionDirection();
		bool unarmedStandFwdOnly = wm == (int)LocomotionWeaponMode.Unarmed && stance == LocomotionStance.Standing && axisFwdOnly;
		bool rifleSprintFwdOnly = (wm == (int)LocomotionWeaponMode.Rifle || wm == (int)LocomotionWeaponMode.Pistol) &&
		                          stance == LocomotionStance.Standing &&
		                          locomotionTier == (int)MoveTier.Sprint &&
		                          axisFwdOnly;

		if (rtsNotReadyFwdOnly || unarmedStandFwdOnly || rifleSprintFwdOnly)
		{
			m_SmoothDir = new Vector2(0f, 1f);
			m_SmoothDirVel = Vector2.zero;
		}
	}

	private bool IsPlanarMoving()
	{
		if (!IsNavAgentOperational())
			return HasActiveMoveIntent();

		Vector3 planarVel = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		return planarVel.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon || HasActiveMoveIntent();
	}

	private void PushAnimator()
	{
		if (m_Animator == null || !m_Animator.enabled)
			return;

		if (!IsNavAgentOperational())
			return;

		if (IsStanceTransitionMovementBlocked())
		{
			m_SmoothSpeed01 = 0f;
			m_SmoothSpeedVel = 0f;
			m_SmoothDir = Vector2.zero;
			m_SmoothDirVel = Vector2.zero;

			int locomotionTier = (int)m_Mode;
			if (m_StanceSource != null && m_StanceSource.CurrentStance == LocomotionStance.Prone)
				locomotionTier = 0;
			ApplyAnimatorLocomotionTierCap(ref locomotionTier);
			CommitAnimatorLocomotionOutputs(0f, 0f, 1f, locomotionTier, true, 0f);
			return;
		}

		Vector3 worldDirection = PlanarLocomotionDirection(out float planarSpeed, out bool hasMoveIntent);
		if (ShouldSnapEngageSteadyLocomotion(planarSpeed))
		{
			ApplyEngageSteadyLocomotionAnimatorOutputs();
			return;
		}
		if (IsEngagingVisibleTarget() && NavAgentHasIncompletePath())
		{
			Vector3 toSteer = m_Agent.steeringTarget - transform.position;
			toSteer.y = 0f;
			if (toSteer.sqrMagnitude > 1e-4f)
				worldDirection = toSteer.normalized;
		}

		bool moving = planarSpeed > m_StopVelocityEpsilon || hasMoveIntent;
		m_LastLocomotionWorldDirection = moving ? worldDirection : Vector3.zero;

		Vector3 localDirection = moving
			? transform.InverseTransformDirection(worldDirection)
			: Vector3.forward;

		float speedScale = GetNavSpeedScale();
		float target01 = 0f;
		if (moving)
			target01 = Mathf.Clamp01(planarSpeed / speedScale);

		bool inBrakeZone = false;
		if (!m_Agent.pathPending &&
		    m_BrakeAnimLeadDistance > 0.01f &&
		    m_Agent.hasPath &&
		    !float.IsPositiveInfinity(m_Agent.remainingDistance))
		{
			float remainingDistance = m_Agent.remainingDistance;
			float stoppingDistance = Mathf.Max(m_Agent.stoppingDistance, 0.02f);
			float bandEnd = stoppingDistance + m_BrakeAnimLeadDistance;
			if (remainingDistance < bandEnd)
			{
				inBrakeZone = true;
				float goalCap = Mathf.Clamp01((remainingDistance - stoppingDistance) / m_BrakeAnimLeadDistance);
				target01 = Mathf.Min(target01, goalCap);
			}
		}

		bool pathCommitted = HasActiveMoveIntent();
		if (pathCommitted && !inBrakeZone && moving)
		{
			float cruise01 = Mathf.Clamp01(m_Agent.speed / speedScale);
			float velocity01 = Mathf.Clamp01(planarSpeed / speedScale);
			if (cruise01 > 0.004f && velocity01 < cruise01 * 0.55f)
			{
				float floorTarget = cruise01 * m_StartNavSpeedFloor;
				float cappedFloor = Mathf.Min(
					floorTarget,
					velocity01 + m_StartNavSpeedFloorMaxLeadOverVelocity);
				target01 = Mathf.Max(target01, cappedFloor);
			}
		}

		float speedSmooth = target01 > m_SmoothSpeed01 + 0.002f
			? m_SpeedSmoothTimeAccelerate
			: m_SpeedSmoothTime;
		m_SmoothSpeed01 = Mathf.SmoothDamp(
			m_SmoothSpeed01,
			target01,
			ref m_SmoothSpeedVel,
			speedSmooth,
			Mathf.Infinity,
			Time.deltaTime);

		Vector2 targetDir = new Vector2(localDirection.x, localDirection.z);
		if (targetDir.sqrMagnitude > 1e-6f)
			targetDir.Normalize();

		float directionSmooth = moving && planarSpeed < m_StopVelocityEpsilon * 1.25f
				? m_DirectionSmoothTimeMoveStart
				: m_DirectionSmoothTime;

			bool engageMove = IsEngagingVisibleTarget() && moving;
			float directionSmoothUse = engageMove && m_EngageDirectionSmoothTime > 0.0001f
				? m_EngageDirectionSmoothTime
				: directionSmooth;
			if (engageMove && m_EngageDirectionSmoothTime <= 0.0001f)
			{
				m_SmoothDir = targetDir;
				m_SmoothDirVel = Vector2.zero;
			}
			else
			{
				m_SmoothDir = Vector2.SmoothDamp(
					m_SmoothDir,
					moving ? targetDir : Vector2.zero,
					ref m_SmoothDirVel,
					directionSmoothUse,
					Mathf.Infinity,
					Time.deltaTime);
			}

		float navSpeedOut = m_SmoothSpeed01;
		if (m_PostStandLowNavSpeedUntil > Time.time && HasActiveMoveIntent())
			navSpeedOut = Mathf.Min(navSpeedOut, m_StandUpNavSpeedAnimatorCeiling);

		int locomotionTierOut = (int)m_Mode;
		if (m_StanceSource != null && m_StanceSource.CurrentStance == LocomotionStance.Prone)
			locomotionTierOut = 0;
		ApplyAnimatorLocomotionDirectionConstraints(ref locomotionTierOut, navSpeedOut);

		CommitAnimatorLocomotionOutputs(
			navSpeedOut,
			m_SmoothDir.x,
			m_SmoothDir.y,
			locomotionTierOut,
			false,
			planarSpeed);
	}

	private void CommitAnimatorLocomotionOutputs(
		float _navSpeedOut,
		float _navStrafe,
		float _navForward,
		int _locomotionTier,
		bool _stanceBlocked,
		float _planarSpeed)
	{
		float playbackSpeed = ResolveAnimatorPlaybackSpeedMultiplier(_navSpeedOut, _planarSpeed);
		bool force = m_ForceAnimatorPush;
		bool bypass = PerformanceIsolation.BypassNavAnimatorPushGate;
		int fingerprint = NavAnimatorPushPolicy.BuildFingerprint(
			_navSpeedOut,
			_navStrafe,
			_navForward,
			_locomotionTier,
			_stanceBlocked,
			playbackSpeed,
			m_AnimatorPushConfig);
		var output = new NavAnimatorPushPolicy.Output { Fingerprint = fingerprint };
		if (!NavAnimatorPushPolicy.ShouldCommit(m_AnimatorPushState, output, force, bypass))
		{
			PerfDiagWork.NoteNavAnimatorPushGateResult(false, force && !bypass);
			m_ForceAnimatorPush = false;
			return;
		}

		m_Animator.SetFloat(s_NavSpeed, _navSpeedOut);
		m_Animator.SetFloat(s_NavStrafe, _navStrafe);
		m_Animator.SetFloat(s_NavForward, _navForward);
		SetAnimatorLocomotionTier(_locomotionTier);
		AnimatorPlaybackSpeedMultiplier = playbackSpeed;
		ApplyAnimatorPlaybackSpeedDirect(playbackSpeed);
		m_AnimatorPushState = NavAnimatorPushPolicy.RecordCommit(fingerprint);
		PerfDiagWork.NoteNavAnimatorPushGateResult(true, force && !bypass);
		m_ForceAnimatorPush = false;
	}

	private float ResolveAnimatorPlaybackSpeedMultiplier(float _navSpeedOut, float _planarSpeed)
	{
		if (!m_SyncAnimatorPlaybackToGroundSpeed)
			return 1f;

		const float moveThreshold = 0.055f;
		if (_navSpeedOut < moveThreshold || _planarSpeed < m_StopVelocityEpsilon)
			return 1f;

		float ground01 = Mathf.Clamp01(_planarSpeed / GetNavSpeedScale());
		float ratio = ground01 / Mathf.Max(_navSpeedOut, 0.02f);
		return Mathf.Clamp(ratio, m_PlaybackSyncMin, m_PlaybackSyncMax);
	}

	private void ApplyAnimatorPlaybackSpeedDirect(float _multiplier)
	{
		if (m_Animator == null || m_CachedRtsMember != null)
			return;

		m_Animator.speed = _multiplier;
	}

	private bool ShouldSnapEngageSteadyLocomotion(float _planarSpeed)
	{
		if (!m_SteadyAnimatorLocomotionWhileEngagingAndFiring || !IsEngagingVisibleTarget())
			return false;

		if (m_SteadyLocomotionRequiresFireCommand)
		{
			if (m_FireController == null)
				m_FireController = GetComponent<UnitWeaponFireController>();
			if (m_FireController == null || !m_FireController.IsFiringCommandActive)
				return false;
		}

		if (m_SteadyLocomotionOnlyWhenNearlyStationary)
		{
			if (_planarSpeed > m_StopVelocityEpsilon || HasActiveMoveIntent())
				return false;
		}

		return true;
	}

	private void ApplyEngageSteadyLocomotionAnimatorOutputs()
	{
		m_SmoothSpeed01 = 0f;
		m_SmoothSpeedVel = 0f;
		m_SmoothDir = new Vector2(0f, 1f);
		m_SmoothDirVel = Vector2.zero;

		int locomotionTierOut = (int)m_Mode;
		if (m_StanceSource != null && m_StanceSource.CurrentStance == LocomotionStance.Prone)
			locomotionTierOut = 0;
		ApplyAnimatorLocomotionTierCap(ref locomotionTierOut);
		CommitAnimatorLocomotionOutputs(0f, 0f, 1f, locomotionTierOut, false, 0f);
	}

	private void SetAnimatorLocomotionTier(int _tier)
	{
		m_Animator.SetInteger(s_LocomotionTier, _tier);
		m_Animator.SetFloat(s_LocomotionTierBlend, _tier);
	}

	private void SnapAnimatorNavSpeedToCurrentVelocity()
	{
		if (m_Agent == null)
		{
			m_SmoothSpeed01 = 0f;
			m_SmoothSpeedVel = 0f;
			return;
		}

		Vector3 velocity = m_Agent.velocity;
		velocity.y = 0f;
		m_SmoothSpeed01 = Mathf.Clamp01(velocity.magnitude / GetNavSpeedScale());
		m_SmoothSpeedVel = 0f;
	}

	private void ForceNavHotPathRefresh()
	{
		m_ForceFacingApply = true;
		m_ForceAnimatorPush = true;
		m_PresentationDirty.MarkAll();
		SyncNavStateFromRuntime();
	}

	private void BindNavStateEvents()
	{
		EnsureNavState();
		if (m_NavState == null || m_NavStateEventsBound)
			return;

		m_NavState.DestinationChanged += OnNavStateDestinationChanged;
		m_NavState.MoveTierChanged += OnNavStateMoveTierChanged;
		m_NavState.StanceChanged += OnNavStateStanceChanged;
		m_NavState.FacingChanged += OnNavStateFacingChanged;
		m_NavState.MovementStateChanged += OnNavStateMovementStateChanged;
		m_NavState.ArrivalChanged += OnNavStateArrivalChanged;
		m_NavStateEventsBound = true;
	}

	private void UnbindNavStateEvents()
	{
		if (m_NavState == null || !m_NavStateEventsBound)
			return;

		m_NavState.DestinationChanged -= OnNavStateDestinationChanged;
		m_NavState.MoveTierChanged -= OnNavStateMoveTierChanged;
		m_NavState.StanceChanged -= OnNavStateStanceChanged;
		m_NavState.FacingChanged -= OnNavStateFacingChanged;
		m_NavState.MovementStateChanged -= OnNavStateMovementStateChanged;
		m_NavState.ArrivalChanged -= OnNavStateArrivalChanged;
		m_NavStateEventsBound = false;
	}

	private void OnNavStateDestinationChanged() => m_PresentationDirty.OnDestinationChanged();
	private void OnNavStateMoveTierChanged() => m_PresentationDirty.OnMoveTierChanged();
	private void OnNavStateStanceChanged() => m_PresentationDirty.OnStanceChanged();
	private void OnNavStateFacingChanged() => m_PresentationDirty.OnFacingChanged();
	private void OnNavStateMovementStateChanged() => m_PresentationDirty.OnMovementStateChanged();
	private void OnNavStateArrivalChanged() => m_PresentationDirty.OnArrivalChanged();

	private void EnsureNavState()
	{
		if (m_NavState == null)
			m_NavState = GetComponent<UnitNavState>();
		if (m_NavState == null)
			m_NavState = gameObject.AddComponent<UnitNavState>();
	}

	private void SyncNavStateFromRuntime()
	{
		EnsureNavState();
		if (m_NavState == null)
			return;

		m_NavState.SetMoveTier(m_Mode);
		if (m_StanceSource != null)
			m_NavState.SetStance(m_StanceSource.CurrentStance);

		bool operational = IsNavAgentOperational();
		bool hasIncompletePath = operational && NavAgentHasIncompletePath();
		bool moving = operational && IsPlanarMoving();
		UnitNavState.MovementMode mode = m_HasPendingNavOrder
			? UnitNavState.MovementMode.Pending
			: hasIncompletePath || moving
				? UnitNavState.MovementMode.Moving
				: UnitNavState.MovementMode.Idle;
		m_NavState.SetMovementMode(mode, moving || hasIncompletePath);

		if (operational && m_Agent.hasPath)
			m_NavState.SetDestination(m_Agent.destination);
		else if (m_HasLastIssuedDestination)
			m_NavState.SetDestination(m_LastIssuedDestination);

		m_NavState.SetDesiredFacing(OverrideFacingAngle);
		m_NavState.SetArrived(!hasIncompletePath && !m_HasPendingNavOrder);
	}

	private int ComputeFacingInputFingerprint()
	{
		unchecked
		{
			int hash = 17;
			hash = hash * 31 + (m_HasPendingNavOrder ? 1 : 0);
			hash = hash * 31 + (int)m_Mode;
			hash = hash * 31 + (m_StanceSource != null ? (int)m_StanceSource.CurrentStance : 0);
			hash = hash * 31 + (IsPlanarMoving() ? 1 : 0);
			hash = hash * 31 + (NavAgentHasIncompletePath() ? 1 : 0);
			hash = hash * 31 + (m_Agent != null && m_Agent.isStopped ? 1 : 0);

			if (m_HasLastIssuedDestination)
				hash = hash * 31 + QuantizeWorldPosition(m_LastIssuedDestination);

			if (m_Agent != null && m_Agent.hasPath)
				hash = hash * 31 + QuantizeWorldPosition(m_Agent.destination);

			if (OverrideFacingAngle.HasValue)
				hash = hash * 31 + Mathf.RoundToInt(OverrideFacingAngle.Value);

			if (HasActiveAlertFacing)
				hash = hash * 31 + Mathf.RoundToInt(m_AlertFacingAngle);

			if (m_GrenadeThrowController != null &&
			    (m_GrenadeThrowController.IsAiming || m_GrenadeThrowController.IsThrowAnimPlaying))
				hash = hash * 31 + 1001;

			if (m_CachedRtsMember != null &&
			    m_CachedRtsMember.IsRotatingToRouteFacing &&
			    !m_CachedRtsMember.ShouldYieldRouteFacingToCombatTarget)
				hash = hash * 31 + 1002;

			if (ShouldApplyManualFacingOverride())
				hash = hash * 31 + 1003;

			bool engaging = IsEngagingVisibleTarget();
			hash = hash * 31 + (engaging ? 1 : 0);
			if (engaging)
			{
				ResolveTargetSelector();
				if (m_TargetSelector != null &&
				    m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
					hash = hash * 31 + QuantizeWorldPosition(aimPoint);

				if (m_SpineHorizontalAim != null)
					hash = hash * 31 + (m_SpineHorizontalAim.IsActive ? 1 : 0);
			}

			if (IsRunActive() || IsSprintActive())
				hash = hash * 31 + 2001;
			else if (TryGetMovementFacingDirection(out Vector3 moveDirection))
				hash = hash * 31 + QuantizePlanarDirection(moveDirection);
			else if (m_Agent != null && NavAgentHasIncompletePath())
			{
				Vector3 toSteer = m_Agent.steeringTarget - transform.position;
				toSteer.y = 0f;
				hash = hash * 31 + QuantizePlanarDirection(toSteer);
			}

			return hash;
		}
	}

	private float EstimateFacingYawErrorDegrees()
	{
		if (m_GrenadeThrowController != null &&
		    (m_GrenadeThrowController.IsAiming || m_GrenadeThrowController.IsThrowAnimPlaying))
			return 0f;

		if (ShouldApplyManualFacingOverride())
		{
			float bodyYaw = ResolveHorizontalFacingBodyYaw(OverrideFacingAngle.Value);
			Vector3 overrideDir = UnitHorizontalFacingUtility.YawDegreesToForwardXZ(bodyYaw);
			return PlanarAngleToDirection(overrideDir);
		}

		if (m_CachedRtsMember != null &&
		    m_CachedRtsMember.IsRotatingToRouteFacing &&
		    !m_CachedRtsMember.ShouldYieldRouteFacingToCombatTarget)
			return 0f;

		if (IsRunActive() || IsSprintActive())
		{
			if (TryGetMovementFacingDirection(out Vector3 moveDirection))
				return PlanarAngleToDirection(moveDirection);
			return 0f;
		}

		if (IsEngagingVisibleTarget())
		{
			if (m_SpineHorizontalAim == null)
				m_SpineHorizontalAim = GetComponent<UnitSpineHorizontalAim>();

			if (m_SpineHorizontalAim != null && m_SpineHorizontalAim.IsActive)
			{
				if (!m_SpineHorizontalAim.WantsRootRecenter)
					return 0f;
				if (TryGetRootBodyToTargetYaw(out float bodyToTargetYaw))
					return Mathf.Abs(bodyToTargetYaw);
				return 0f;
			}

			if (!TryResolveEngageFacing(out Vector3 origin, out Vector3 facingForwardXZ))
				return 0f;

			ResolveTargetSelector();
			if (m_TargetSelector == null ||
			    !m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
				return 0f;

			Vector3 toTarget = aimPoint - origin;
			toTarget.y = 0f;
			if (toTarget.sqrMagnitude < 1e-6f)
				return 0f;

			Vector3 engageDir = toTarget.normalized;
			return Mathf.Abs(Vector3.SignedAngle(facingForwardXZ, engageDir, Vector3.up));
		}

		if (HasActiveAlertFacing)
		{
			Vector3 alertDirection = UnitHorizontalFacingUtility.YawDegreesToForwardXZ(m_AlertFacingAngle);
			return PlanarAngleToDirection(alertDirection);
		}

		Vector3 velocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		float planarSpeed = velocity.magnitude;
		if (planarSpeed > m_StopVelocityEpsilon)
			return PlanarAngleToDirection(velocity.normalized);

		if (NavAgentHasIncompletePath())
		{
			Vector3 toSteer = m_Agent.steeringTarget - transform.position;
			toSteer.y = 0f;
			if (toSteer.sqrMagnitude > 1e-6f)
				return PlanarAngleToDirection(toSteer.normalized);
		}

		return 0f;
	}

	private float PlanarAngleToDirection(Vector3 _worldDirection)
	{
		Vector3 flatForward = transform.forward;
		flatForward.y = 0f;
		_worldDirection.y = 0f;
		if (flatForward.sqrMagnitude < 1e-6f || _worldDirection.sqrMagnitude < 1e-6f)
			return 0f;

		return Vector3.Angle(flatForward.normalized, _worldDirection.normalized);
	}

	private static int QuantizeWorldPosition(Vector3 _position, float _step = 0.25f)
	{
		int x = Mathf.RoundToInt(_position.x / _step);
		int z = Mathf.RoundToInt(_position.z / _step);
		unchecked
		{
			return (x * 397) ^ z;
		}
	}

	private static int QuantizePlanarDirection(Vector3 _direction, float _bucketDegrees = 2f)
	{
		if (_direction.sqrMagnitude < 1e-6f)
			return 0;

		float yaw = Mathf.Atan2(_direction.x, _direction.z) * Mathf.Rad2Deg;
		return Mathf.RoundToInt(yaw / _bucketDegrees);
	}
	#endregion
}
