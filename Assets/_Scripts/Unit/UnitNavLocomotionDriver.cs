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

	private struct NavAgentFrameSnapshot
	{
		public bool Operational;
		public bool IsStopped;
		public bool HasIncompletePath;
		public bool HasMoveIntent;
		public Vector3 PlanarVelocity;
		public float PlanarSpeed;
		public Vector3 SteeringTarget;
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
	[SerializeField, Min(0.1f)] private float m_RunSpeed = 4.69f;
	[Tooltip("Бег с оружием, ready/aim. Jog_Aim_F_Loop.")]
	[SerializeField, Min(0.1f)] private float m_RunSpeedReady = 3.06f;
	[Tooltip("Бег без оружия. RunFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_RunSpeedNoWeapon = 3.41f;
	[Tooltip("Спринт с оружием. Rifle SprintFwdLoop.")]
	[SerializeField, Min(0.1f)] private float m_SprintSpeed = 5.88f;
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
	[Tooltip("Maximum root turn rate while walking / manual facing.")]
	[SerializeField, Min(0f)] private float m_WalkTurnRateDegreesPerSecond = 360f;
	[Tooltip("Maximum root turn rate while Run/Sprint and desired movement yaw is tracked.")]
	[SerializeField, Min(0f)] private float m_RunTurnRateDegreesPerSecond = 540f;
	[Tooltip("Movement facing sleeps once the yaw error is inside this tolerance. Keeps small NavMesh velocity noise from re-applying every frame.")]
	[SerializeField, Min(0.1f)] private float m_MovementFacingApplyToleranceDegrees = 2f;
	[Tooltip("Exponential catch-up rate for movement facing. Higher than precise manual turns so walking converges inside the max turn rate.")]
	[SerializeField, Min(0.1f)] private float m_MovementTurnSmoothingRate = 20f;
	[SerializeField, Min(0.02f)] private float m_FacingTargetYawSmoothTime = 0.18f;
	[SerializeField, Range(0f, 15f)] private float m_EngageFacingDeadZoneDegrees = 2.5f;
	[Tooltip("Blue/Green/manual hold: stop root corrections once the barrel yaw is this close.")]
	[SerializeField, Min(0.1f)] private float m_PersistentHoldApplyToleranceDegrees = 2f;
	[Tooltip("Root rotation is written only when the yaw actually changes by at least this much.")]
	[SerializeField, Min(0f)] private float m_RootWriteEpsilonDegrees = 0.01f;
	[Tooltip("When the remaining error is within this value the root snaps to the target and stops writing.")]
	[SerializeField, Min(0f)] private float m_RootSnapToleranceDegrees = 0.05f;

	[Header("Facing arbitration")]
	[Tooltip("HighReady walk: target outside this world movement↔target angle takes root ownership.")]
	[SerializeField, Range(10f, 80f)] private float m_HighReadyTargetEnterAngleDegrees = 35f;
	[Tooltip("HighReady walk: root returns to movement when movement↔target angle drops to this value.")]
	[SerializeField, Range(5f, 75f)] private float m_HighReadyMovementReturnAngleDegrees = 30f;
	[Tooltip("After target loss keep the current root yaw for this pause before falling back to override/sound/path.")]
	[SerializeField, Min(0f)] private float m_CombatFacingReleaseGraceSeconds = 0.35f;

	[Header("Arrival settle")]
	[SerializeField, Min(0f)] private float m_ArrivalSettleMaxSeconds = 0.75f;
	[SerializeField, Min(0.1f)] private float m_ArrivalSettleToleranceDegrees = 2f;

	[Header("Legacy manual facing")]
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
	private float m_LastPushedNavSpeed = -1f;
#endif
	private Vector2 m_SmoothDir;
	private Vector2 m_SmoothDirVel;
	private float m_EngageYawVelocity;
	private bool m_TurnSuppressedReady;
	private Vector3 m_LastLocomotionWorldDirection;
	private Vector3 m_LastTravelDirection;
	private bool m_HasLastTravelDirection;
	private bool m_HadMoveIntentLastFrame;
	private bool m_ArrivalSettleActive;
	private float m_ArrivalSettleUntilTime;
	private Vector3 m_ArrivalSettleDirection;
	private NavFacingMode m_LastDemandMode = NavFacingMode.Idle;
	private bool m_HighReadyTargetMode;
	private Transform m_LastFacingTarget;
	private bool m_WasEngagingTarget;
	private float m_CombatFacingLostTime = -1f;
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
	private UnitAllyFireStepController m_AllyFireStep;
	private bool m_AllyFireStepArrivalPending;
	private float m_AllyFireStepEarlyStopGraceUntil;
	private float m_TargetAgentSpeed;
	public float FormationSpeedMultiplier = 1f;
	public float StaminaSpeedMultiplier = 1f;
	[System.NonSerialized] public float InjurySpeedMultiplier = 1f;
	[System.NonSerialized] public bool InjuryBlocksFastMove;
	[System.NonSerialized] public float? OverrideFacingAngle;
	private float m_AlertFacingAngle;
	private float m_AlertFacingUntilTime;
	private const float c_AlertFacingMinDurationSeconds = 0.05f;

	/// <summary>
	/// Ниже этого порога сглаженный NavSpeed считается осевшим, а сам параметр —
	/// равным нулю. Пуш аниматора продолжается, пока сглаженная скорость не осядет,
	/// иначе при резком стопе NavSpeed замирает на последнем значении и клип
	/// движения крутится на месте.
	/// </summary>
	private const float c_NavSpeedSettleEpsilon = 0.01f;
	/// <summary>В high ready — world yaw линии огня (ствол); иначе yaw корня.</summary>
	public bool SuppressEarlyArrivalStop { get; set; }

	public bool ExternalRootFacingOwned { get; set; }

	/// <summary>
	/// Временный разворот корня на точку приказа РПГ. Не заменяет маршрутный facing
	/// и не переживает завершение приказа.
	/// </summary>
	public void SetTransientAimFacing(Vector3 _worldPoint)
	{
		m_TransientAimFacingPoint = _worldPoint;
		m_TransientAimFacingActive = true;
		m_ForceFacingApply = true;
		m_PresentationDirty.MarkFacing();
	}

	public void ClearTransientAimFacing()
	{
		if (!m_TransientAimFacingActive)
			return;
		m_TransientAimFacingActive = false;
		m_ForceFacingApply = true;
		m_PresentationDirty.MarkFacing();
	}

	public bool HasTransientAimFacing => m_TransientAimFacingActive;
	private bool m_StanceMovementWasBlocked;
	private bool m_StanceMovementBlockedThisFrame;
	private bool m_TransientAimFacingActive;
	private Vector3 m_TransientAimFacingPoint;
	private bool m_MovingNowThisFrame;
	private RtsUnitMember m_CachedRtsMember;
	private UnitRocketLauncherOrderController m_RocketLauncherOrder;
	private UnitFallenDragController m_FallenDragController;
	private UnitFallenDragVictimFollower m_DragVictimFollower;
	private UnitFiremanCarryController m_FiremanCarryController;
	private VehiclePassengerState m_VehiclePassengerState;
	private UnitRagdollController m_RagdollController;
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
	private int m_MoveDirectionCacheFrame = -1;
	private Vector3 m_MoveDirectionCache;
	private bool m_HasMoveDirectionCache;
	private int m_ReadyFacingCacheFrame = -1;
	private WeaponPoseState m_ReadyPoseCache = WeaponPoseState.NotReady;
	private bool m_ReadyWantsCombatFacingCache;
	private int m_EngagingCacheFrame = -1;
	private bool m_EngagingCacheValue;
	[SerializeField, Range(0.5f, 15f)] private float m_MovementFacingDirectionThresholdDegrees = 2f;
	private bool m_NavStateEventsBound;
	private bool m_CompositionReferencesResolved;
	private int m_NavSnapshotFrame = -1;
	private NavAgentFrameSnapshot m_NavSnapshot;
	private int m_FacingRotationWriteCount;
	#endregion

	#region Public Properties
	public bool IsSprintMoveMode => IsSprintActive();
	public bool IsRunMoveMode => IsRunActive();
	public bool IsWalkOrRunMoveMode => m_Mode == MoveTier.Walk || m_Mode == MoveTier.Run;
	public MoveTier CurrentMoveTier => m_Mode;
	public bool HasMoveIntent => IsConscious() && IsNavAgentOperational() && HasActiveMoveIntent();
	public bool IsMovingForPresentation => IsPlanarMoving() || HasActiveMoveIntent();
	/// <summary>Last arbitrated facing owner (diagnostics/tests only).</summary>
	public NavFacingMode CurrentFacingMode => m_LastDemandMode;
	/// <summary>Actual root rotation writes performed by this driver (diagnostics/tests only).</summary>
	public int FacingRotationWriteCount => m_FacingRotationWriteCount;
	/// <summary>Множитель скорости проигрывания клипов (1 = без подстройки). См. <see cref="RtsUnitMember"/>.</summary>
	public float AnimatorPlaybackSpeedMultiplier { get; private set; } = 1f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
	public float DebugSmoothedNavSpeed => m_SmoothSpeed01;
	public float DebugLastPushedNavSpeed => m_LastPushedNavSpeed;
	public string DebugFacingMode => m_FacingLogMode;
	public string DebugFacingDetail => m_FacingLogDetail;
	public bool DebugShouldRunAnimatorPush => ShouldRunAnimatorPush();
	public float DebugAnimatorNavSpeed
	{
		get
		{
			if (m_Animator == null)
				return -1f;
			return m_Animator.GetFloat(s_NavSpeed);
		}
	}
#endif
	#endregion

	private bool IsSprintActive()
	{
		if (m_Mode != MoveTier.Sprint)
			return false;
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		if (nav.HasIncompletePath)
			return true;
		return nav.Operational && nav.PlanarSpeed > m_StopVelocityEpsilon;
	}

	private bool IsRunActive()
	{
		if (m_Mode != MoveTier.Run)
			return false;
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		if (nav.HasIncompletePath)
			return true;
		return nav.Operational && nav.PlanarSpeed > m_StopVelocityEpsilon;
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
		ForceWalkMoveMode(FastMoveExitReason.WalkOrder);
	}

	public void ForceWalkMoveMode(FastMoveExitReason _reason)
	{
		if (m_HasPendingNavOrder && m_PendingNavOverridesMode)
			m_PendingNavMode = MoveTier.Walk;

		bool wasFast = m_Mode == MoveTier.Run || m_Mode == MoveTier.Sprint;
		if (m_Mode == MoveTier.Walk)
		{
			if (m_ReadyHands != null && m_ReadyHands.IsFastMoveReadyLocked)
				m_ReadyHands.EndFastMoveReadySuppression(_reason);
			return;
		}

		m_Mode = MoveTier.Walk;
		SnapAnimatorNavSpeedToCurrentVelocity();
		if (m_Agent != null)
			ApplyTierSpeed();
		if (wasFast)
			m_ReadyHands?.EndFastMoveReadySuppression(_reason);
	}

	public void SetMoveTier(MoveTier _moveTier)
	{
		_moveTier = NormalizeFastMoveTier(_moveTier);

		if (m_Mode == _moveTier)
		{
			if (_moveTier == MoveTier.Run || _moveTier == MoveTier.Sprint)
				m_ReadyHands?.BeginFastMoveReadySuppression();
			else if (m_ReadyHands != null && m_ReadyHands.IsFastMoveReadyLocked)
				m_ReadyHands.EndFastMoveReadySuppression(FastMoveExitReason.WalkOrder);
			return;
		}

		bool wasFast = m_Mode == MoveTier.Run || m_Mode == MoveTier.Sprint;
		bool isFast = _moveTier == MoveTier.Run || _moveTier == MoveTier.Sprint;
		m_Mode = _moveTier;

		if (isFast)
		{
			EnsureStandingForFastMoveIfNeeded();
			m_ReadyHands?.BeginFastMoveReadySuppression();
		}

		if (m_Agent != null)
			ApplyTierSpeed();

		if (!isFast && wasFast)
			m_ReadyHands?.EndFastMoveReadySuppression(FastMoveExitReason.WalkOrder);
	}

	private MoveTier NormalizeFastMoveTier(MoveTier _moveTier)
	{
		if (_moveTier == MoveTier.Walk)
			return MoveTier.Walk;
		if (InjuryBlocksFastMove)
			return MoveTier.Walk;
		if (m_ReadyHands != null && m_ReadyHands.IsFastMoveBlockedByExhaustion)
			return MoveTier.Walk;
		return _moveTier;
	}

	public void SetInjuryMovement(bool _blocksFastMove, float _speedMultiplier)
	{
		float speed = Mathf.Max(0.01f, _speedMultiplier);
		bool blockChanged = InjuryBlocksFastMove != _blocksFastMove;
		bool speedChanged = !Mathf.Approximately(InjurySpeedMultiplier, speed);
		InjuryBlocksFastMove = _blocksFastMove;
		InjurySpeedMultiplier = speed;
		if (!blockChanged && !speedChanged)
			return;

		if (_blocksFastMove &&
		    (m_Mode == MoveTier.Run || m_Mode == MoveTier.Sprint ||
		     (m_HasPendingNavOrder && m_PendingNavOverridesMode &&
		      (m_PendingNavMode == MoveTier.Run || m_PendingNavMode == MoveTier.Sprint))))
		{
			ForceWalkMoveMode(FastMoveExitReason.Life);
		}

		if (m_Agent != null)
			ApplyTierSpeed();
	}

	private void ApplyFastMoveReadyForTier(MoveTier _moveTier)
	{
		if (m_ReadyHands == null)
			return;

		if (_moveTier == MoveTier.Run || _moveTier == MoveTier.Sprint)
		{
			FastMovePolicyDecision decision = m_ReadyHands.BeginFastMoveReadySuppression();
			if (decision == FastMovePolicyDecision.NormalizeToWalk)
			{
				m_Mode = MoveTier.Walk;
				ApplyTierSpeed();
			}
			return;
		}

		if (m_ReadyHands.IsFastMoveReadyLocked)
			m_ReadyHands.EndFastMoveReadySuppression(FastMoveExitReason.WalkOrder);
	}

	internal void RegisterAllyFireStepController(UnitAllyFireStepController _controller)
	{
		m_AllyFireStep = _controller;
	}

	internal void ClearAllyFireStepController(UnitAllyFireStepController _controller)
	{
		if (ReferenceEquals(m_AllyFireStep, _controller))
			m_AllyFireStep = null;
	}

	private void NotifyAllyFireStepExternalOrder()
	{
		m_AllyFireStepArrivalPending = false;
		if (m_AllyFireStep != null)
			m_AllyFireStep.NotifyExternalOrder();
	}

	private void NotifyAllyFireStepArrived()
	{
		if (!m_AllyFireStepArrivalPending)
			return;
		m_AllyFireStepArrivalPending = false;
		if (m_AllyFireStep != null)
			m_AllyFireStep.NotifyStepArrived();
	}

	/// <summary>Short lazy lateral step issued by <see cref="UnitAllyFireStepController"/>. Not an external order.</summary>
	public bool IssueAllyFireStep(Vector3 _destination)
	{
		if (IsConscious() == false || IsHealingBlocked())
			return false;
		if (!IsNavAgentOperational() || IsStanceTransitionMovementBlocked())
			return false;

		CancelArrivalSettle();
		InvalidateMoveDirectionCache();
		m_Mode = MoveTier.Walk;
		m_Agent.isStopped = false;
		m_Agent.ResetPath();
		m_Agent.SetDestination(_destination);
		m_AllyFireStepArrivalPending = true;
		m_AllyFireStepEarlyStopGraceUntil = Time.time + 0.25f;
		ApplyTierSpeed();
		PrimeAnimatorForMoveStart();
		ForceNavHotPathRefresh();
		return true;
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

		NotifyAllyFireStepExternalOrder();

		if (IsStanceTransitionMovementBlocked())
		{
			m_PendingNavDestination = hit.position;
			m_PendingNavOverridesMode = false;
			m_HasPendingNavOrder = true;
			InvalidateMoveDirectionCache();
			ForceNavHotPathRefresh();
			return true;
		}

		m_Agent.isStopped = false;
		ApplyTierSpeed();
		m_Agent.ResetPath();
		m_Agent.SetDestination(hit.position);
		InvalidateMoveDirectionCache();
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
		NotifyAllyFireStepExternalOrder();
		bool hadMove = ClearIssuedNavStateForTransition();
		m_ReadyHands?.EndFastMoveReadySuppression(FastMoveExitReason.HardStop);
		StopAgentForTransition(hadMove, _logStop: true);
	}

	/// <summary>
	/// Stops the agent for a route facing turn without ending fast-move readiness.
	/// The next fast segment keeps the same NotReady pose and snapshot.
	/// </summary>
	public void PauseNavForRouteTransition()
	{
		NotifyAllyFireStepExternalOrder();
		bool hadMove = ClearIssuedNavStateForTransition();
		StopAgentForTransition(hadMove, _logStop: false);
	}

	private bool ClearIssuedNavStateForTransition()
	{
		bool hadMove = m_HasPendingNavOrder ||
		               (IsNavAgentOperational() && m_Agent.hasPath && !m_Agent.isStopped);
		CancelArrivalSettle();
		InvalidateMoveDirectionCache();
		m_HadMoveIntentLastFrame = false;
		m_HasLastTravelDirection = false;
		m_HasPendingNavOrder = false;
		m_HasLastIssuedDestination = false;
		m_LastIssuedReason = UnitNavigationReason.None;
		m_LastIssueFrame = -1;
		return hadMove;
	}

	private void StopAgentForTransition(bool _hadMove, bool _logStop)
	{
		if (!IsNavAgentOperational())
		{
			if (_hadMove && _logStop)
				LogNavMove("stop", transform.position, transform.position, m_Mode, true, "no_agent");
			return;
		}

		m_Agent.isStopped = true;
		m_Agent.ResetPath();
		if (_hadMove && _logStop)
			LogNavMove("stop", transform.position, transform.position, m_Mode, true, null);
		ForceNavHotPathRefresh();
	}

	/// <summary>Resume agent without clearing path (route wait gates).</summary>
	public void ResumeLocomotion()
	{
		if (!IsNavAgentOperational())
			return;

		m_Agent.isStopped = false;
		InvalidateMoveDirectionCache();
		ForceNavHotPathRefresh();
	}

	private void TryEarlyArrivalStop()
	{
		if (SuppressEarlyArrivalStop)
			return;
		if (m_AllyFireStepArrivalPending && Time.time < m_AllyFireStepEarlyStopGraceUntil)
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
		CaptureTravelDirection();
		PerfDiagWork.NoteNavEarlyArrival();
		m_Agent.isStopped = true;
		m_Agent.ResetPath();
		InvalidateMoveDirectionCache();
		TryStartArrivalSettle();
		NotifyAllyFireStepArrived();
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
			m_Animator = GetComponentInChildren<Animator>(true);
		RefreshUnitCompositionReferences();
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
		ResolveComponent(ref m_TargetSelector);
	}

	/// <summary>
	/// Some role components (self-stabilization, stabilize-other, drag) are added
	/// by UnitFactionConfigurator after Awake. Resolve the whole composition once
	/// here and after role changes; missing optional components are never searched
	/// every frame.
	/// </summary>
	public void RefreshUnitCompositionReferences(Transform _unitRoot = null)
	{
		m_CompositionReferencesResolved = false;
		Transform resolvedRoot = ResolveUnitRoot(_unitRoot);

		m_Animator = FindUnitComponent(resolvedRoot, m_Animator);
		m_StanceSource = FindUnitComponent(resolvedRoot, m_StanceSource);
		m_TargetSelector = FindUnitComponent(resolvedRoot, m_TargetSelector);
		m_Vision = FindUnitComponent(resolvedRoot, m_Vision);
		m_ReadyHands = FindUnitComponent(resolvedRoot, m_ReadyHands);
		m_Equipment = FindUnitComponent(resolvedRoot, m_Equipment);
		m_FireController = FindUnitComponent(resolvedRoot, m_FireController);
		m_GrenadeThrowController = FindUnitComponent(resolvedRoot, m_GrenadeThrowController);
		m_SpineHorizontalAim = FindUnitComponent(resolvedRoot, m_SpineHorizontalAim);
		m_WeaponAiming = FindUnitComponent(resolvedRoot, m_WeaponAiming);
		m_Consciousness = FindUnitComponent(resolvedRoot, m_Consciousness);
		m_SelfStabilization = FindUnitComponent(resolvedRoot, m_SelfStabilization);
		m_StabilizeOther = FindUnitComponent(resolvedRoot, m_StabilizeOther);
		m_CachedRtsMember = FindUnitComponent(resolvedRoot, m_CachedRtsMember);
		m_RocketLauncherOrder = FindUnitComponent(resolvedRoot, m_RocketLauncherOrder);
		m_FallenDragController = FindUnitComponent(resolvedRoot, m_FallenDragController);
		m_DragVictimFollower = FindUnitComponent(resolvedRoot, m_DragVictimFollower);
		m_FiremanCarryController = FindUnitComponent(resolvedRoot, m_FiremanCarryController);
		m_ReloadController = FindUnitComponent(resolvedRoot, m_ReloadController);
		m_VehiclePassengerState = FindUnitComponent(resolvedRoot, m_VehiclePassengerState);
		m_RagdollController = FindUnitComponent(resolvedRoot, m_RagdollController);

		m_CompositionReferencesResolved = true;
		PerfDiagWork.NoteFacingCompositionRefresh();
	}

	private Transform ResolveUnitRoot(Transform _explicitRoot)
	{
		if (_explicitRoot != null)
			return _explicitRoot;

		// Prefer the nearest unit-identity ancestor over transform.root: units
		// can live under a shared container/vehicle, and root.GetComponentInChildren
		// would otherwise be able to pick up a neighbour's component.
		Transform current = transform;
		while (current != null)
		{
			if (current.GetComponent<UnitFactionConfigurator>() != null ||
			    current.GetComponent<RtsUnitMember>() != null ||
			    current.GetComponent<UnitTeam>() != null)
				return current;
			current = current.parent;
		}

		return transform.root;
	}

	private T FindUnitComponent<T>(Transform _unitRoot, T _current) where T : Component
	{
		if (_current != null)
			return _current;

		PerfDiagWork.NoteFacingComponentSearch();
		T found = GetComponent<T>();
		if (found != null)
			return found;

		if (_unitRoot != null)
		{
			found = _unitRoot.GetComponentInChildren<T>(true);
			if (found != null)
				return found;
		}

		return GetComponentInChildren<T>(true);
	}

	private T ResolveComponent<T>(ref T _cached) where T : Component
	{
		if (_cached == null && !m_CompositionReferencesResolved)
			RefreshUnitCompositionReferences();
		return _cached;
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
				m_StanceMovementBlockedThisFrame = stanceMovementBlocked;
				if (stanceMovementBlocked)
				{
					m_Agent.isStopped = true;
					InvalidateMoveDirectionCache();
				}
				else if (m_StanceMovementWasBlocked && m_Agent.isStopped && NavAgentHasIncompletePath())
				{
					m_Agent.isStopped = false;
					InvalidateMoveDirectionCache();
				}

				m_StanceMovementWasBlocked = stanceMovementBlocked;

				if (!stanceMovementBlocked)
					TryEarlyArrivalStop();

				UpdateMoveTierForStanceChanges();
				UpdateAgentSpeedToTarget();
				UpdateAlertFacingLifetime();
				bool movingNow = ObserveContinuousPresentationDirty();
				m_MovingNowThisFrame = movingNow;
				UpdateTravelDirectionAndArrivalSettle(movingNow);
				if (!PerformanceIsolation.DisableNavFacing && !ExternalRootFacingOwned)
				{
					using (InfantryProfilerMarkers.NavFacingTotal.Auto())
					{
						PerfDiagCpu.Begin(PerfDiagBucket.NavFacingTotal);
						PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingTotal);
						try
						{
							PerfDiagWork.NoteFacingCandidateCheck();
							bool hasCandidate;
							using (InfantryProfilerMarkers.NavFacingCandidate.Auto())
							{
								PerfDiagCpu.Begin(PerfDiagBucket.NavFacingCandidate);
								PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingCandidate);
								try
								{
									hasCandidate = HasAnyFacingCandidate();
								}
								finally
								{
									PerfDiagAlloc.End();
									PerfDiagCpu.End();
								}
							}

							if (!hasCandidate)
							{
								m_LastDemandMode = NavFacingMode.Idle;
								PerfDiagWork.NoteNavFacingEarlySkip();
							}
							else
							{
								FacingFrameContext context = BuildFacingFrameContext();
								HandleFacingTargetChange(context.SelectedTarget);
								UpdateCombatGraceFromContext(ref context);

								NavFacingMode mode;
								using (InfantryProfilerMarkers.NavFacingArbitrate.Auto())
								{
									PerfDiagCpu.Begin(PerfDiagBucket.NavFacingArbitrate);
									PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingArbitrate);
									try
									{
										PerfDiagWork.NoteFacingArbitration();
										FacingArbitrationResult arbitration = FacingArbiter.Resolve(
											BuildArbiterInput(in context),
											m_HighReadyTargetMode,
											m_HighReadyTargetEnterAngleDegrees,
											m_HighReadyMovementReturnAngleDegrees);
										mode = arbitration.Mode;
										m_HighReadyTargetMode = arbitration.HighReadyTargetMode;
										if (arbitration.CancelArrivalSettle)
											CancelArrivalSettle();
										if (arbitration.ResetCombatVelocity)
											m_EngageYawVelocity = 0f;
										if (arbitration.RestoreTurnReady)
										{
											m_ReadyHands?.TryRestoreReadyAfterTurn(false);
											m_TurnSuppressedReady = false;
										}
									}
									finally
									{
										PerfDiagAlloc.End();
										PerfDiagCpu.End();
									}
								}

								bool modeChanged = mode != m_LastDemandMode;
								if (modeChanged)
									PerfDiagWork.NoteFacingModeTransition();
								m_LastDemandMode = mode;
								if (mode == NavFacingMode.CombatTarget)
									PerfDiagWork.NoteFacingCombatTargetFrame();
								float yawError;
								using (InfantryProfilerMarkers.NavFacingError.Auto())
								{
									PerfDiagCpu.Begin(PerfDiagBucket.NavFacingError);
									PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingError);
									try
									{
										yawError = EstimateFacingYawErrorDegrees(ref context, mode);
									}
									finally
									{
										PerfDiagAlloc.End();
										PerfDiagCpu.End();
									}
								}

								bool activeMode = IsActiveFacingMode(mode);
								bool demand =
									PerformanceIsolation.BypassNavFacingGate ||
									m_ForceFacingApply ||
									HasActiveAlertFacing ||
									mode == NavFacingMode.ArrivalSettle ||
									(modeChanged && activeMode) ||
									(activeMode && yawError >= ResolveFacingApplyTolerance(mode));
								if (demand)
								{
									RunFacingSampled(ref context, mode, yawError);
								}
								else
								{
									m_PresentationDirty.ClearFacing();
									PerfDiagWork.NoteNavFacingEarlySkip();
								}
							}
						}
						finally
						{
							PerfDiagAlloc.End();
							PerfDiagCpu.End();
						}
					}
				}
				if (!PerformanceIsolation.DisableNavAnimatorPush)
				{
					if (ShouldRunAnimatorPush())
						RunPushAnimatorSampled();
					else
						PerfDiagWork.NoteNavAnimatorEarlySkip();
				}
				TryEndFastMoveWhenStopped();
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

	private void RunFacingSampled(ref FacingFrameContext _context, NavFacingMode _mode, float _yawError)
	{
		using (InfantryProfilerMarkers.NavFacing.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavFacing);
			try
			{
				var input = new NavFacingApplyPolicy.Input
				{
					Fingerprint = (int)_mode,
					YawErrorDegrees = _yawError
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

				PerfDiagWork.NoteFacingGatePassed();
				PerfDiagWork.NoteFacingApplyCall();
				using (InfantryProfilerMarkers.NavFacingApply.Auto())
				{
					PerfDiagCpu.Begin(PerfDiagBucket.NavFacingApply);
					PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingApply);
					try
					{
						UpdateFacing(ref _context, _mode);
					}
					finally
					{
						PerfDiagAlloc.End();
						PerfDiagCpu.End();
					}
				}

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
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		return nav.PlanarSpeed > m_StopVelocityEpsilon ||
		       nav.HasMoveIntent ||
		       m_SmoothSpeed01 > c_NavSpeedSettleEpsilon;
	}

	private bool ObserveContinuousPresentationDirty()
	{
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		bool moving = nav.PlanarSpeed > m_StopVelocityEpsilon || nav.HasMoveIntent;
		if (!moving)
		{
			m_HasLastObservedMoveDirection = false;
			m_HasLastObservedSpeed01 = false;
			return false;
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

		if (!nav.Operational)
			return true;

		float speedScale = GetNavSpeedScale();
		float speed01 = speedScale > 0.0001f ? Mathf.Clamp01(nav.PlanarSpeed / speedScale) : 0f;
		if (NavAnimatorSpeedDirtyPolicy.ShouldMarkAnimatorDirty(
			    speed01,
			    ref m_LastObservedSpeed01,
			    m_AnimatorPushConfig.QuantizeStep,
			    m_HasLastObservedSpeed01))
		{
			m_HasLastObservedSpeed01 = true;
			m_PresentationDirty.MarkAnimator();
		}

		return true;
	}

	private void UpdateTravelDirectionAndArrivalSettle(bool _movingNow)
	{
		bool movingNow = _movingNow;
		if (movingNow)
		{
			CaptureTravelDirection();
			CancelArrivalSettle();
			m_HadMoveIntentLastFrame = true;
			return;
		}

		if (m_HadMoveIntentLastFrame &&
		    !m_HasPendingNavOrder &&
		    IsNavAgentOperational() &&
		    !m_Agent.isStopped &&
		    !m_Agent.pathPending)
		{
			TryStartArrivalSettle();
		}

		m_HadMoveIntentLastFrame = false;

		if (m_ArrivalSettleActive && Time.time >= m_ArrivalSettleUntilTime)
			CancelArrivalSettle();
	}

	private void CaptureTravelDirection()
	{
		if (m_HasLastObservedMoveDirection &&
		    m_LastObservedMoveDirection.sqrMagnitude > 1e-6f)
		{
			m_LastTravelDirection = m_LastObservedMoveDirection.normalized;
			m_HasLastTravelDirection = true;
			return;
		}

		if (TryGetMovementFacingDirection(out Vector3 direction))
		{
			m_LastTravelDirection = direction;
			m_HasLastTravelDirection = true;
			return;
		}

		if (m_LastLocomotionWorldDirection.sqrMagnitude > 1e-6f)
		{
			m_LastTravelDirection = m_LastLocomotionWorldDirection.normalized;
			m_HasLastTravelDirection = true;
		}
	}

	private void TryStartArrivalSettle()
	{
		if (m_ArrivalSettleActive || !m_HasLastTravelDirection)
			return;
		if (m_LastTravelDirection.sqrMagnitude < 1e-6f)
			return;
		if (IsFacingBlockedByExternalState() || IsDragOrCarryActive() || IsProneNow())
			return;
		if (m_CachedRtsMember != null && m_CachedRtsMember.HasArrivalFacingIntent)
			return;
		if (IsEngagingVisibleTarget() || HasActiveAlertFacing)
			return;

		m_ArrivalSettleDirection = m_LastTravelDirection;
		m_ArrivalSettleUntilTime = Time.time + Mathf.Max(0f, m_ArrivalSettleMaxSeconds);
		m_ArrivalSettleActive = true;
	}

	private void CancelArrivalSettle()
	{
		m_ArrivalSettleActive = false;
		m_ArrivalSettleUntilTime = 0f;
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

		NotifyAllyFireStepExternalOrder();
		_moveTier = NormalizeFastMoveTier(_moveTier);
		ApplyFastMoveReadyForTier(_moveTier);

		CancelArrivalSettle();
		InvalidateMoveDirectionCache();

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

		NotifyAllyFireStepExternalOrder();
		_moveTier = NormalizeFastMoveTier(_moveTier);
		ApplyFastMoveReadyForTier(_moveTier);

		CancelArrivalSettle();
		InvalidateMoveDirectionCache();

		if (IsStanceTransitionMovementBlocked())
		{
			m_PendingNavDestination = _destination;
			m_PendingNavOverridesMode = true;
			m_PendingNavMode = _moveTier;
			m_HasPendingNavOrder = true;
			return;
		}

		m_Agent.isStopped = false;
		if (_moveTier != m_Mode)
		{
			m_Mode = _moveTier;
			EnsureStandingForFastMoveIfNeeded();
			ApplyTierSpeed();
		}
		else if (_moveTier == MoveTier.Run || _moveTier == MoveTier.Sprint)
		{
			EnsureStandingForFastMoveIfNeeded();
		}

		m_Agent.SetDestination(_destination);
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
			if (!HasPendingSprintOrder() && !HasPendingRunOrder())
				m_ReadyHands?.EndFastMoveReadySuppression(FastMoveExitReason.StanceChange);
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
		// Cruise resolve (Animator.GetBool + equipment reads) runs only when moving -
		// the idle branch below uses the stale m_TargetAgentSpeed exactly as before.
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		bool moving = nav.PlanarSpeed > m_StopVelocityEpsilon ||
		              nav.HasMoveIntent ||
		              ShouldHoldFastMoveForRouteTransition();
		if (!moving)
		{
			m_Agent.speed = 0f;
			float targetWhileStopped = Mathf.Max(0.01f, m_TargetAgentSpeed);
			float accelBasisWhileStopped = Mathf.Max(m_Agent.speed, targetWhileStopped);
			m_Agent.acceleration = Mathf.Max(m_AgentAcceleration, accelBasisWhileStopped * 4.5f);
			return;
		}

		m_TargetAgentSpeed = ResolveCurrentCruiseSpeed();

		float target = Mathf.Max(
			0.01f,
			m_TargetAgentSpeed * FormationSpeedMultiplier * StaminaSpeedMultiplier * InjurySpeedMultiplier);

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
		return GetNavAgentFrameSnapshot().HasMoveIntent;
	}

	private NavAgentFrameSnapshot GetNavAgentFrameSnapshot()
	{
		int frame = Time.frameCount;
		if (m_NavSnapshotFrame == frame)
			return m_NavSnapshot;

		m_NavSnapshotFrame = frame;
		NavAgentFrameSnapshot snapshot = default;
		snapshot.Operational = IsNavAgentOperational();
		if (snapshot.Operational)
		{
			snapshot.IsStopped = m_Agent.isStopped;
			bool pathPending = m_Agent.pathPending;
			NavMeshPathStatus pathStatus = m_Agent.pathStatus;
			bool hasPath = m_Agent.hasPath;
			float remaining = m_Agent.remainingDistance;
			float stopDistance = m_Agent.stoppingDistance;

			snapshot.HasIncompletePath =
				pathPending ||
				pathStatus == NavMeshPathStatus.PathPartial ||
				(hasPath && (float.IsPositiveInfinity(remaining) ||
				             remaining > stopDistance + 0.02f));
			snapshot.HasMoveIntent = !snapshot.IsStopped && snapshot.HasIncompletePath;

			Vector3 velocity = m_Agent.velocity;
			velocity.y = 0f;
			snapshot.PlanarVelocity = velocity;
			snapshot.PlanarSpeed = velocity.magnitude;
			snapshot.SteeringTarget = m_Agent.steeringTarget;
		}

		m_NavSnapshot = snapshot;
		PerfDiagWork.NoteNavAgentSnapshot();
		return snapshot;
	}

	private void InvalidateNavSnapshot()
	{
		m_NavSnapshotFrame = -1;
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
		return GetNavAgentFrameSnapshot().HasIncompletePath;
	}

	private Vector3 PlanarLocomotionDirection(out float _planarSpeed, out bool _hasGoalAhead)
	{
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		_planarSpeed = nav.PlanarSpeed;
		_hasGoalAhead = nav.HasMoveIntent;

		if (_planarSpeed > m_StopVelocityEpsilon)
			return nav.PlanarVelocity / _planarSpeed;

		if (_hasGoalAhead)
		{
			Vector3 toGoal = nav.SteeringTarget - transform.position;
			toGoal.y = 0f;
			return toGoal.sqrMagnitude > 1e-4f ? toGoal.normalized : transform.forward;
		}

		return transform.forward;
	}

	private void InvalidateMoveDirectionCache()
	{
		m_MoveDirectionCacheFrame = -1;
		m_HasMoveDirectionCache = false;
		m_MoveDirectionCache = Vector3.zero;
		InvalidateNavSnapshot();
	}

	private bool TryGetMovementFacingDirection(out Vector3 _direction)
	{
		int frame = Time.frameCount;
		if (m_MoveDirectionCacheFrame == frame)
		{
			_direction = m_MoveDirectionCache;
			return m_HasMoveDirectionCache;
		}

		m_MoveDirectionCacheFrame = frame;
		m_MoveDirectionCache = Vector3.zero;
		m_HasMoveDirectionCache = false;
		_direction = Vector3.zero;

		Vector3 velocity = new Vector3(m_Agent.velocity.x, 0f, m_Agent.velocity.z);
		if (velocity.sqrMagnitude > m_StopVelocityEpsilon * m_StopVelocityEpsilon)
		{
			m_MoveDirectionCache = velocity.normalized;
			m_HasMoveDirectionCache = true;
			_direction = m_MoveDirectionCache;
			return true;
		}

		if (!NavAgentHasIncompletePath())
			return false;

		Vector3 toSteer = m_Agent.steeringTarget - transform.position;
		toSteer.y = 0f;
		if (toSteer.sqrMagnitude < 1e-6f)
			return false;

		m_MoveDirectionCache = toSteer.normalized;
		m_HasMoveDirectionCache = true;
		_direction = m_MoveDirectionCache;
		return true;
	}

	private void WriteRootRotation(Quaternion _rotation, Quaternion _targetRotation)
	{
		// Quaternion.Angle has a ~0.16° equality cutoff, so tiny exponential
		// steps at high FPS would be treated as "no change". All facing
		// rotations are yaw-only; compare yaw deltas instead.
		float currentYaw = transform.eulerAngles.y;
		float newYaw = _rotation.eulerAngles.y;
		float targetYaw = _targetRotation.eulerAngles.y;
		float delta = Mathf.Abs(Mathf.DeltaAngle(currentYaw, newYaw));
		if (delta <= 1e-5f)
		{
			PerfDiagWork.NoteFacingWriteSkipped();
			return;
		}

		// The epsilon only suppresses a sub-visible final snap. Intermediate
		// exponential steps must be written even at very high FPS, otherwise
		// the root can stall just above the target angle.
		bool atTarget = Mathf.Abs(Mathf.DeltaAngle(newYaw, targetYaw)) <= m_RootSnapToleranceDegrees;
		if (atTarget && delta < m_RootWriteEpsilonDegrees)
		{
			PerfDiagWork.NoteFacingWriteSkipped();
			return;
		}

		using (InfantryProfilerMarkers.NavFacingRotationWrite.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.NavFacingRotationWrite);
			try
			{
				transform.rotation = _rotation;
				m_FacingRotationWriteCount++;
				PerfDiagWork.NoteFacingRotationWrite();
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
	}

	private void WriteRootYaw(float _yawDegrees, float _targetYawDegrees)
	{
		WriteRootRotation(
			Quaternion.Euler(0f, _yawDegrees, 0f),
			Quaternion.Euler(0f, _targetYawDegrees, 0f));
	}

	private void ApplyFacingDirection(
		Vector3 _direction,
		float _maxTurnRateDegreesPerSecond,
		float _smoothingRate)
	{
		if (_direction.sqrMagnitude < 1e-6f)
		{
			PerfDiagWork.NoteFacingSkippedNoDirection();
			return;
		}

		Quaternion targetRotation = Quaternion.LookRotation(_direction, Vector3.up);
		float angleDiff = Quaternion.Angle(transform.rotation, targetRotation);
		HandleTurnReady(angleDiff);

		Quaternion next = NavFacingRotationMath.Step(
			transform.rotation,
			targetRotation,
			_smoothingRate,
			_maxTurnRateDegreesPerSecond,
			Time.deltaTime);
		if (Mathf.Abs(Mathf.DeltaAngle(next.eulerAngles.y, targetRotation.eulerAngles.y)) <= m_RootSnapToleranceDegrees)
			next = targetRotation;
		WriteRootRotation(next, targetRotation);
	}

	private float ResolveTurnRate(NavFacingMode _mode, in FacingFrameContext _context)
	{
		if (_mode == NavFacingMode.RunMovement || _context.RunActive || _context.SprintActive)
			return m_RunTurnRateDegreesPerSecond;
		return m_WalkTurnRateDegreesPerSecond;
	}

	private float ResolveTurnSmoothingRate(NavFacingMode _mode)
	{
		if (_mode == NavFacingMode.PathMovement || _mode == NavFacingMode.RunMovement)
			return m_MovementTurnSmoothingRate;
		if (_mode == NavFacingMode.Alert || _mode == NavFacingMode.ArrivalSettle)
			return Mathf.Max(m_RotateSpeed, 12f);
		return m_RotateSpeed;
	}

	private void ApplyFacingYawSmooth(float _targetYaw)
	{
		float currentYaw = transform.eulerAngles.y;
		float newYaw = Mathf.SmoothDampAngle(
			currentYaw,
			_targetYaw,
			ref m_EngageYawVelocity,
			m_FacingTargetYawSmoothTime);
		if (Mathf.Abs(Mathf.DeltaAngle(newYaw, _targetYaw)) <= m_RootSnapToleranceDegrees)
		{
			newYaw = _targetYaw;
			m_EngageYawVelocity = 0f;
		}

		WriteRootYaw(newYaw, _targetYaw);
	}

	private void UpdateFacing(ref FacingFrameContext _context, NavFacingMode _mode)
	{
		ResolveTargetSelector();
		float yawBefore = transform.eulerAngles.y;
		string mode = FacingModeName(_mode);
		string detail = "";
		try
		{
			switch (_mode)
			{
				case NavFacingMode.Manual:
					m_EngageYawVelocity = 0f;
					if (!_context.HasDesiredBodyYaw)
						return;
					if (m_LogFacingSystem)
						detail = $"overrideYaw={OverrideFacingAngle.GetValueOrDefault():F1}";
					ApplyFacingDirection(
						UnitHorizontalFacingUtility.YawDegreesToForwardXZ(_context.DesiredBodyYaw),
						ResolveTurnRate(_mode, in _context),
						ResolveTurnSmoothingRate(_mode));
					return;

				case NavFacingMode.RunMovement:
				case NavFacingMode.PathMovement:
					m_EngageYawVelocity = 0f;
					if (!_context.HasMovementDirection)
					{
						PerfDiagWork.NoteFacingSkippedNoDirection();
						return;
					}

					detail = _mode == NavFacingMode.RunMovement ? "run/sprint" : "path";
					ApplyFacingDirection(
						_context.MovementDirection,
						ResolveTurnRate(_mode, in _context),
						ResolveTurnSmoothingRate(_mode));
					return;

				case NavFacingMode.CombatBarrel:
					if (!_context.HasDesiredBodyYaw)
						return;
					float barrelCurrentYaw = transform.eulerAngles.y;
					float barrelYawError = Mathf.DeltaAngle(barrelCurrentYaw, _context.DesiredBodyYaw);
					HandleTurnReady(Mathf.Abs(barrelYawError));
					if (Mathf.Abs(barrelYawError) <= m_EngageFacingDeadZoneDegrees)
					{
						m_EngageYawVelocity = 0f;
						detail = "deadzone";
						PerfDiagWork.NoteFacingSkippedDeadzone();
						return;
					}

					if (m_LogFacingSystem)
						detail = $"bodyYaw={_context.DesiredBodyYaw:F1}° err={barrelYawError:F1}°";
					ApplyFacingYawSmooth(_context.DesiredBodyYaw);
					return;

				case NavFacingMode.CombatTarget:
					TryApplyCombatTargetFacing(ref _context, ref detail);
					return;

				case NavFacingMode.CombatSpine:
					TryApplyCombatSpineFacing(ref _context, ref detail);
					return;

				case NavFacingMode.Alert:
					TryApplyAlertFacing(ref _context, ref detail);
					return;

				case NavFacingMode.ArrivalSettle:
					m_EngageYawVelocity = 0f;
					if (m_LogFacingSystem)
						detail = $"settle dir={m_ArrivalSettleDirection}";
					ApplyFacingDirection(
						m_ArrivalSettleDirection,
						m_WalkTurnRateDegreesPerSecond,
						ResolveTurnSmoothingRate(_mode));
					if (m_ArrivalSettleDirection.sqrMagnitude > 1e-6f &&
					    PlanarAngleToDirection(m_ArrivalSettleDirection) <= m_ArrivalSettleToleranceDegrees)
						CancelArrivalSettle();
					return;

				case NavFacingMode.CombatReleaseHold:
					m_EngageYawVelocity = 0f;
					detail = "combat release hold";
					return;

				case NavFacingMode.Blocked:
					m_EngageYawVelocity = 0f;
					detail = "blocked";
					return;

				default:
					m_EngageYawVelocity = 0f;
					detail = "idle";
					return;
			}
		}
		finally
		{
			m_FacingLogMode = mode;
			m_FacingLogDetail = detail;
			m_FacingLogRootDelta = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y);
		}
	}

	private float ResolveFacingApplyTolerance(NavFacingMode _mode)
	{
		if (_mode == NavFacingMode.PathMovement || _mode == NavFacingMode.RunMovement)
			return Mathf.Max(m_FacingApplyConfig.MinYawErrorDegrees, m_MovementFacingApplyToleranceDegrees);
		if (_mode == NavFacingMode.ArrivalSettle)
			return m_ArrivalSettleToleranceDegrees;
		if (_mode == NavFacingMode.Manual && IsPersistentManualHold())
			return Mathf.Max(m_FacingApplyConfig.MinYawErrorDegrees, m_PersistentHoldApplyToleranceDegrees);
		return m_FacingApplyConfig.MinYawErrorDegrees;
	}

	private bool IsPersistentManualHold()
	{
		if (m_CachedRtsMember == null)
			return false;
		RtsUnitMember.ArrowPriorityPhase phase = m_CachedRtsMember.CurrentArrowPriorityPhase;
		return phase == RtsUnitMember.ArrowPriorityPhase.BlueHold ||
		       phase == RtsUnitMember.ArrowPriorityPhase.GreenHold;
	}

	private static string FacingModeName(NavFacingMode _mode)
	{
		switch (_mode)
		{
			case NavFacingMode.Manual: return "manual";
			case NavFacingMode.RunMovement: return "run";
			case NavFacingMode.CombatBarrel: return "engageAimWalk";
			case NavFacingMode.CombatTarget: return "engageRoot";
			case NavFacingMode.CombatSpine: return "engageSpine";
			case NavFacingMode.Alert: return "alert";
			case NavFacingMode.PathMovement: return "path";
			case NavFacingMode.ArrivalSettle: return "settle";
			case NavFacingMode.CombatReleaseHold: return "combatHold";
			case NavFacingMode.Blocked: return "blocked";
			default: return "idle";
		}
	}

	private bool HasAnyFacingCandidate()
	{
		if (m_PresentationDirty.FacingDirty || m_ForceFacingApply || HasActiveAlertFacing)
			return true;
		if (m_TransientAimFacingActive)
			return true;
		if (m_MovingNowThisFrame || m_ArrivalSettleActive)
			return true;
		if (OverrideFacingAngle.HasValue)
			return true;
		if (m_WasEngagingTarget || m_CombatFacingLostTime >= 0f)
			return true;
		if (m_TargetSelector != null && m_TargetSelector.SelectedTarget != null)
			return true;
		return false;
	}

	private static bool IsActiveFacingMode(NavFacingMode _mode)
	{
		switch (_mode)
		{
			case NavFacingMode.Manual:
			case NavFacingMode.RunMovement:
			case NavFacingMode.CombatBarrel:
			case NavFacingMode.CombatTarget:
			case NavFacingMode.CombatSpine:
			case NavFacingMode.Alert:
			case NavFacingMode.PathMovement:
			case NavFacingMode.ArrivalSettle:
				return true;
			default:
				return false;
		}
	}

	private FacingFrameContext BuildFacingFrameContext()
	{
		PerfDiagWork.NoteFacingContextBuild();
		var context = default(FacingFrameContext);

		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		context.HasMoveIntent = nav.HasMoveIntent;
		context.HasIncompletePath = nav.HasIncompletePath;
		context.AgentIsStopped = nav.IsStopped;
		context.PlanarSpeed = nav.PlanarSpeed;

		int frame = Time.frameCount;
		if (m_MoveDirectionCacheFrame == frame)
		{
			context.HasMovementDirection = m_HasMoveDirectionCache;
			context.MovementDirection = m_MoveDirectionCache;
		}
		else
		{
			m_MoveDirectionCacheFrame = frame;
			m_HasMoveDirectionCache = false;
			m_MoveDirectionCache = Vector3.zero;
			if (nav.PlanarSpeed > m_StopVelocityEpsilon)
			{
				context.MovementDirection = nav.PlanarVelocity / nav.PlanarSpeed;
				context.HasMovementDirection = true;
			}
			else if (nav.HasIncompletePath)
			{
				Vector3 toSteer = nav.SteeringTarget - transform.position;
				toSteer.y = 0f;
				if (toSteer.sqrMagnitude >= 1e-6f)
				{
					context.MovementDirection = toSteer.normalized;
					context.HasMovementDirection = true;
				}
			}

			m_HasMoveDirectionCache = context.HasMovementDirection;
			m_MoveDirectionCache = context.MovementDirection;
		}

		context.IsPlanarMoving = context.PlanarSpeed > m_StopVelocityEpsilon || context.HasMoveIntent;
		bool moveTierActive =
			context.HasMoveIntent ||
			context.HasIncompletePath ||
			context.PlanarSpeed > m_StopVelocityEpsilon;
		context.RunActive = m_Mode == MoveTier.Run && moveTierActive;
		context.SprintActive = m_Mode == MoveTier.Sprint && moveTierActive;

		context.Pose = GetReadyPoseState();
		context.WantsCombatFacing = ReadyHandsWantCombatFacing();
		context.CanShootFromPose = context.Pose.CanShootFromPose();
		context.HighReadyPose = context.Pose == WeaponPoseState.HighReady;
		UnitWeaponReloadController reload = ResolveComponent(ref m_ReloadController);
		context.ReloadBusy = reload != null && reload.IsReloadBusy;
		context.IsWalkLocomotion = UnitHorizontalFacingUtility.IsWalkLocomotion(
			m_Animator,
			context.RunActive || context.SprintActive);

		ResolveTargetSelector();
		context.SelectedTarget = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		if (context.SelectedTarget != null)
		{
			using (InfantryProfilerMarkers.NavFacingTargetAim.Auto())
			{
				PerfDiagCpu.Begin(PerfDiagBucket.NavFacingTargetAim);
				PerfDiagAlloc.Begin(PerfDiagBucket.NavFacingTargetAim);
				try
				{
					PerfDiagWork.NoteFacingTargetAimRead();
					if (m_TargetSelector.TryGetEngageableAimPointWorld(out Vector3 aimPoint))
					{
						Vector3 toTarget = aimPoint - transform.position;
						toTarget.y = 0f;
						if (toTarget.sqrMagnitude > 1e-6f)
						{
							context.TargetAimPoint = aimPoint;
							context.TargetDirection = toTarget.normalized;
							context.HasTarget = true;
						}
					}
				}
				finally
				{
					PerfDiagAlloc.End();
					PerfDiagCpu.End();
				}
			}
		}

		if (m_TransientAimFacingActive)
		{
			Vector3 toAim = m_TransientAimFacingPoint - transform.position;
			toAim.y = 0f;
			if (toAim.sqrMagnitude > 1e-6f)
			{
				context.TargetAimPoint = m_TransientAimFacingPoint;
				context.TargetDirection = toAim.normalized;
				context.HasTarget = true;
			}
		}

		context.Engaging = context.HasTarget && !context.RunActive && !context.SprintActive;
		m_EngagingCacheFrame = frame;
		m_EngagingCacheValue = context.Engaging;

		if (context.HasMovementDirection && context.HasTarget)
			context.MoveToTargetAngleDegrees = Vector3.Angle(context.MovementDirection, context.TargetDirection);

		UnitSpineHorizontalAim spine = ResolveComponent(ref m_SpineHorizontalAim);
		context.SpineActive = spine != null && spine.IsActive;
		context.SpineWantsRootRecenter = context.SpineActive && spine.WantsRootRecenter;

		context.ExternalBlocked = IsFacingBlockedByExternalState();
		UnitFallenDragVictimFollower victim = ResolveComponent(ref m_DragVictimFollower);
		context.BeingDraggedOrCarried = victim != null &&
		                                (victim.IsBeingDragged || victim.IsBeingCarried);
		context.CarrierOrDragger = IsDragOrCarryActive();
		context.Prone = IsProneNow();
		context.SelfHealing = IsSelfHealingNow();
		context.StabilizingOther = IsStabilizingOtherNow();
		UnitStabilizeOtherController stabilize = ResolveComponent(ref m_StabilizeOther);
		context.HasVictimFacingOverride = stabilize != null && stabilize.HasVictimFacingOverride;
		context.HasManualOverride = OverrideFacingAngle.HasValue;
		context.ArrowHoldActive = m_CachedRtsMember != null &&
		                          (m_CachedRtsMember.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.BlueHold ||
		                           m_CachedRtsMember.CurrentArrowPriorityPhase == RtsUnitMember.ArrowPriorityPhase.GreenHold);
		context.ManualFacingAllowed = ShouldApplyManualFacingOverride(
			context.IsPlanarMoving,
			context.Engaging,
			context.Pose.CanFireFromPose());
		context.HasAlert = HasActiveAlertFacing;
		context.ArrivalSettleActive = m_ArrivalSettleActive;

		return context;
	}

	private static FacingArbiterInput BuildArbiterInput(in FacingFrameContext _context)
	{
		return new FacingArbiterInput
		{
			ExternalBlocked = _context.ExternalBlocked,
			BeingDraggedOrCarried = _context.BeingDraggedOrCarried,
			CarrierOrDragger = _context.CarrierOrDragger,
			Prone = _context.Prone,
			SelfHealing = _context.SelfHealing,
			StabilizingOther = _context.StabilizingOther,
			HasVictimFacingOverride = _context.HasVictimFacingOverride,
			ManualFacingAllowed = _context.ManualFacingAllowed,
			ArrowHoldActive = _context.ArrowHoldActive,
			RunSprintActive = _context.RunActive || _context.SprintActive,
			CombatGraceActive = _context.CombatGraceActive,
			Engaging = _context.Engaging,
			ReloadBusy = _context.ReloadBusy,
			Moving = _context.IsPlanarMoving,
			HasMovementDirection = _context.HasMovementDirection,
			HighReadyPose = _context.HighReadyPose,
			CombatShootWalk = _context.CanShootFromPose && _context.IsWalkLocomotion,
			SpineActive = _context.SpineActive,
			SpineWantsRootRecenter = _context.SpineWantsRootRecenter,
			HasAlert = _context.HasAlert,
			ArrivalSettleActive = _context.ArrivalSettleActive,
			MoveToTargetAngleDegrees = _context.MoveToTargetAngleDegrees
		};
	}

	private void HandleFacingTargetChange(Transform _target)
	{
		if (_target == m_LastFacingTarget)
			return;

		m_LastFacingTarget = _target;
		m_EngageYawVelocity = 0f;
		m_HighReadyTargetMode = false;

		// A target switch/loss must wake facing even when the mode and the old
		// error-gate fingerprint would otherwise stay unchanged.
		m_ForceFacingApply = true;
		m_PresentationDirty.MarkFacing();
	}

	private void RefreshReadyFacingCache()
	{
		int frame = Time.frameCount;
		if (m_ReadyFacingCacheFrame == frame)
			return;

		m_ReadyFacingCacheFrame = frame;
		ResolveComponent(ref m_ReadyHands);
		if (m_ReadyHands == null)
		{
			m_ReadyPoseCache = WeaponPoseState.NotReady;
			m_ReadyWantsCombatFacingCache = false;
			return;
		}

		m_ReadyPoseCache = m_ReadyHands.EffectivePoseState;
		m_ReadyWantsCombatFacingCache = m_ReadyHands.WantsCombatTargetFacing();
	}

	private WeaponPoseState GetReadyPoseState()
	{
		RefreshReadyFacingCache();
		return m_ReadyPoseCache;
	}

	private bool ReadyHandsWantCombatFacing()
	{
		RefreshReadyFacingCache();
		return m_ReadyWantsCombatFacingCache;
	}

	private bool IsHighReadyPose()
	{
		return GetReadyPoseState() == WeaponPoseState.HighReady;
	}

	private bool IsFacingBlockedByExternalState()
	{
		UnitGrenadeThrowController grenade = ResolveComponent(ref m_GrenadeThrowController);
		if (grenade != null && (grenade.IsAiming || grenade.IsThrowAnimPlaying))
			return true;

		UnitRagdollController ragdoll = ResolveComponent(ref m_RagdollController);
		if (ragdoll != null && ragdoll.IsRagdollActive)
			return true;

		VehiclePassengerState vehicle = ResolveComponent(ref m_VehiclePassengerState);
		if (vehicle != null && (vehicle.IsVehicleReady || vehicle.IsPreparing))
			return true;

		UnitVision vision = ResolveComponent(ref m_Vision);
		if (vision != null && vision.IsReadyBoreRootCorrectionActive)
			return true;

		if (m_StanceMovementBlockedThisFrame)
			return true;

		return false;
	}

	private bool IsDragOrCarryActive()
	{
		UnitFallenDragController drag = ResolveComponent(ref m_FallenDragController);
		if (drag != null && drag.IsDragging)
			return true;
		UnitFiremanCarryController carry = ResolveComponent(ref m_FiremanCarryController);
		if (carry != null && (carry.IsCarryingFallen || carry.IsCarryPresentationActive))
			return true;
		return false;
	}

	private bool IsProneNow()
	{
		return m_StanceSource != null && m_StanceSource.CurrentStance == LocomotionStance.Prone;
	}

	private bool IsStabilizingOtherNow()
	{
		UnitStabilizeOtherController stabilize = ResolveComponent(ref m_StabilizeOther);
		return stabilize != null &&
		       (stabilize.IsStabilizingOther || stabilize.IsHealPresentationActive);
	}

	private bool IsSelfHealingNow()
	{
		UnitSelfStabilizationController selfHeal = ResolveComponent(ref m_SelfStabilization);
		return selfHeal != null &&
		       (selfHeal.IsSelfHealing || selfHeal.IsHealPresentationActive);
	}

	private void UpdateCombatFacingGrace(bool _engaging)
	{
		if (_engaging)
		{
			m_WasEngagingTarget = true;
			m_CombatFacingLostTime = -1f;
			return;
		}

		if (!m_WasEngagingTarget)
			return;

		m_WasEngagingTarget = false;
		if (m_CombatFacingReleaseGraceSeconds > 0.0001f)
			m_CombatFacingLostTime = Time.time;
	}

	private void ResetCombatFacingGrace()
	{
		m_WasEngagingTarget = false;
		m_CombatFacingLostTime = -1f;
	}

	private bool IsCombatFacingGraceActive()
	{
		if (m_CombatFacingLostTime < 0f)
			return false;

		if (Time.time - m_CombatFacingLostTime < m_CombatFacingReleaseGraceSeconds)
			return true;

		m_CombatFacingLostTime = -1f;
		return false;
	}

	private void UpdateCombatGraceFromContext(ref FacingFrameContext _context)
	{
		if (_context.ExternalBlocked ||
		    _context.BeingDraggedOrCarried ||
		    _context.SelfHealing ||
		    _context.StabilizingOther)
			return;

		bool runSprint = _context.RunActive || _context.SprintActive;
		if (runSprint)
			ResetCombatFacingGrace();
		UpdateCombatFacingGrace(_context.Engaging);
		_context.CombatGraceActive = !runSprint && IsCombatFacingGraceActive();
	}

	private bool TryApplyCombatTargetFacing(ref FacingFrameContext _context, ref string _detail)
	{
		if (!_context.HasEngageFacing || !_context.HasYawError)
		{
			_detail = _context.HasTarget ? "noEngageForward" : "noAimPoint";
			return false;
		}

		HandleTurnReady(Mathf.Abs(_context.YawError));
		if (Mathf.Abs(_context.YawError) <= m_EngageFacingDeadZoneDegrees)
		{
			m_EngageYawVelocity = 0f;
			_detail = "deadzone";
			PerfDiagWork.NoteFacingSkippedDeadzone();
			return true;
		}

		float targetYaw = transform.eulerAngles.y + _context.YawError;
		if (m_LogFacingSystem)
			_detail = $"yawErr={_context.YawError:F1}°";
		ApplyFacingYawSmooth(targetYaw);
		return true;
	}

	private bool TryApplyCombatSpineFacing(ref FacingFrameContext _context, ref string _detail)
	{
		if (!_context.SpineActive)
			return TryApplyCombatTargetFacing(ref _context, ref _detail);

		if (!_context.SpineWantsRootRecenter)
		{
			m_EngageYawVelocity = 0f;
			if (m_LogFacingSystem && _context.HasBodyToTargetYaw)
				_detail = $"hold body↔target={_context.BodyToTargetYaw:F1}°";
			return true;
		}

		if (!_context.HasBodyToTargetYaw)
		{
			_detail = "noBodyYaw";
			return false;
		}

		HandleTurnReady(Mathf.Abs(_context.BodyToTargetYaw));
		if (m_LogFacingSystem)
			_detail = $"recenter body↔target={_context.BodyToTargetYaw:F1}°";
		float targetYaw = transform.eulerAngles.y + _context.BodyToTargetYaw;
		ApplyFacingYawSmooth(targetYaw);
		return true;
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
			m_WeaponAiming = ResolveComponent(ref m_WeaponAiming);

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

	private bool TryApplyAlertFacing(ref FacingFrameContext _context, ref string _detail)
	{
		if (!HasActiveAlertFacing)
			return false;

		m_EngageYawVelocity = 0f;
		if (m_LogFacingSystem)
			_detail = $"soundYaw={m_AlertFacingAngle:F1}°";
		Vector3 alertDirection = UnitHorizontalFacingUtility.YawDegreesToForwardXZ(m_AlertFacingAngle);
		ApplyFacingDirection(
			alertDirection,
			m_WalkTurnRateDegreesPerSecond,
			ResolveTurnSmoothingRate(NavFacingMode.Alert));
		return true;
	}

	private bool IsEngagingVisibleTarget()
	{
		int frame = Time.frameCount;
		if (m_EngagingCacheFrame == frame)
			return m_EngagingCacheValue;

		m_EngagingCacheFrame = frame;
		ResolveTargetSelector();
		m_EngagingCacheValue =
			m_TargetSelector != null &&
			m_TargetSelector.HasSelectedAimPoint &&
			m_TargetSelector.SelectedTarget != null &&
			ShouldRotateRootTowardVisionTarget();
		return m_EngagingCacheValue;
	}

	private bool TryGetRootBodyToTargetYaw(in FacingFrameContext _context, out float _bodyToTargetYaw)
	{
		_bodyToTargetYaw = 0f;
		if (!_context.HasTarget)
			return false;

		Vector3 bodyFwd = transform.forward;
		bodyFwd.y = 0f;
		if (bodyFwd.sqrMagnitude < 1e-6f)
			return false;

		_bodyToTargetYaw = Vector3.SignedAngle(bodyFwd.normalized, _context.TargetDirection, Vector3.up);
		return true;
	}

	private bool TryResolveEngageFacing(out Vector3 _origin, out Vector3 _facingForwardXZ)
	{
		_origin = default;
		_facingForwardXZ = default;

		if (m_TransientAimFacingActive)
		{
			_origin = transform.position;
			_facingForwardXZ = transform.forward;
			_facingForwardXZ.y = 0f;
			if (_facingForwardXZ.sqrMagnitude < 1e-6f)
				return false;
			_facingForwardXZ.Normalize();
			return true;
		}

		UnitVision vision = ResolveComponent(ref m_Vision);
		if (vision == null)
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

		return vision.TryGetEngageFacingOriginWorld(out _origin) &&
		       vision.TryGetEngageFacingForwardXZ(out _facingForwardXZ);
	}

	private bool ShouldApplyManualFacingOverride(bool _isPlanarMoving, bool _engaging, bool _wantsReady)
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

		// Deferred route facing is only an intent: it must not keep the stale override alive
		// and block movement-facing during Run/Sprint.
		if (m_CachedRtsMember != null &&
		    m_CachedRtsMember.IsRotatingToRouteFacing &&
		    !m_CachedRtsMember.IsRouteFacingEffectivelyApplied)
			return false;

		// Цель всегда приоритетнее жёлтой стрелки: пока есть engage — крутим корень на цель.
		// После потери/убийства цели OverrideFacingAngle остаётся и юнит возвращается к стрелке.
		if (_engaging)
			return false;

		if (m_CachedRtsMember != null)
		{
			RtsUnitMember.ArrowPriorityPhase phase = m_CachedRtsMember.CurrentArrowPriorityPhase;
			if (phase == RtsUnitMember.ArrowPriorityPhase.Turning ||
			    phase == RtsUnitMember.ArrowPriorityPhase.YellowReturning)
				return true;
		}

		bool hasIntent = m_CachedRtsMember != null && m_CachedRtsMember.HasActiveMovementIntent;
		if (m_CachedRtsMember != null && !_wantsReady &&
		    (_isPlanarMoving || hasIntent) &&
		    !m_CachedRtsMember.AllowsInMovementManualFacingOverride &&
		    !m_CachedRtsMember.IsRouteFacingEffectivelyApplied)
		{
			return false;
		}

		return true;
	}

	private bool IsConscious()
	{
		UnitConsciousness consciousness = ResolveComponent(ref m_Consciousness);
		return consciousness == null || consciousness.CanAct;
	}

	private bool IsHealingBlocked()
	{
		UnitSelfStabilizationController selfHeal = ResolveComponent(ref m_SelfStabilization);
		if (selfHeal != null &&
		    (selfHeal.IsSelfHealing || selfHeal.IsHealPresentationActive))
			return true;
		UnitStabilizeOtherController stabilize = ResolveComponent(ref m_StabilizeOther);
		if (stabilize != null &&
		    (stabilize.IsStabilizingOther || stabilize.IsHealPresentationActive))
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

		UnitRocketLauncherOrderController rocket = ResolveComponent(ref m_RocketLauncherOrder);
		if (rocket != null &&
		    rocket.IsBusy &&
		    (rocket.CurrentPhase == RocketLauncherOrderPhase.Aiming ||
		     rocket.CurrentPhase == RocketLauncherOrderPhase.Firing))
			return true;

		ResolveTargetSelector();
		if (m_TargetSelector != null && m_TargetSelector.GetEngageableSelectedTarget() != null)
			return true;

		ResolveComponent(ref m_ReadyHands);
		return m_ReadyHands != null && ReadyHandsWantCombatFacing();
	}

	private float ResolveHorizontalFacingBodyYaw(float _desiredWorldYaw)
	{
		ResolveComponent(ref m_ReadyHands);
		ResolveComponent(ref m_Equipment);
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
			m_Mode = NormalizeFastMoveTier(m_PendingNavMode);

		ApplyFastMoveReadyForTier(m_Mode);
		EnsureStandingForFastMoveIfNeeded();
		ApplyTierSpeed();
		m_Agent.ResetPath();
		m_Agent.SetDestination(m_PendingNavDestination);
		InvalidateMoveDirectionCache();
		PrimeAnimatorForMoveStart();
		ForceNavHotPathRefresh();
	}

	private void TryEndFastMoveWhenStopped()
	{
		if (m_Agent == null)
			return;

		bool fastTier = m_Mode == MoveTier.Run || m_Mode == MoveTier.Sprint;
		bool lockActive = m_ReadyHands != null && m_ReadyHands.IsFastMoveReadyLocked;
		if (!fastTier && !lockActive)
			return;
		if (HasPendingSprintOrder() || HasPendingRunOrder())
			return;
		if (ShouldHoldFastMoveForRouteTransition())
			return;

		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		if (nav.HasIncompletePath)
			return;
		if (nav.PlanarSpeed > m_StopVelocityEpsilon || nav.HasMoveIntent)
			return;

		ForceWalkMoveMode(FastMoveExitReason.Arrived);
	}

	private bool ShouldHoldFastMoveForRouteTransition()
	{
		return m_CachedRtsMember != null &&
		       m_CachedRtsMember.ShouldHoldFastMoveThroughRouteTransition;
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
		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		return nav.PlanarSpeed > m_StopVelocityEpsilon || nav.HasMoveIntent;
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

		if (target01 <= 0f && m_SmoothSpeed01 < c_NavSpeedSettleEpsilon * 2f)
		{
			m_SmoothSpeed01 = 0f;
			m_SmoothSpeedVel = 0f;
		}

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		m_LastPushedNavSpeed = _navSpeedOut;
#endif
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
				m_FireController = ResolveComponent(ref m_FireController);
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
		InvalidateMoveDirectionCache();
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

		NavAgentFrameSnapshot nav = GetNavAgentFrameSnapshot();
		bool operational = nav.Operational;
		bool hasIncompletePath = operational && nav.HasIncompletePath;
		bool moving = operational && (nav.PlanarSpeed > m_StopVelocityEpsilon || nav.HasMoveIntent);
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

	private float EstimateFacingYawErrorDegrees(ref FacingFrameContext _context, NavFacingMode _mode)
	{
		PerfDiagWork.NoteFacingErrorEstimate();
		switch (_mode)
		{
			case NavFacingMode.Manual:
				if (!_context.HasManualOverride || !OverrideFacingAngle.HasValue)
					return 0f;
				// With an active spine aim the live body↔barrel offset contains
				// spine rotation. Compensating it would make the root chase the
				// spine; aim the root at the requested world yaw instead.
				bool bodyFacingArrow = m_CachedRtsMember != null && m_CachedRtsMember.IsBodyFacingArrowTurn;
				_context.DesiredBodyYaw = (_context.SpineActive || bodyFacingArrow)
					? OverrideFacingAngle.Value
					: ResolveHorizontalFacingBodyYaw(OverrideFacingAngle.Value);
				_context.HasDesiredBodyYaw = true;
				return PlanarAngleToDirection(
					UnitHorizontalFacingUtility.YawDegreesToForwardXZ(_context.DesiredBodyYaw));

			case NavFacingMode.RunMovement:
			case NavFacingMode.PathMovement:
				return _context.HasMovementDirection
					? PlanarAngleToDirection(_context.MovementDirection)
					: 0f;

			case NavFacingMode.CombatBarrel:
				if (!_context.HasTarget)
					return 0f;
				if (!UnitHorizontalFacingUtility.TryGetTargetWorldYaw(
					    transform,
					    _context.TargetAimPoint,
					    out float desiredBarrelYaw))
					return 0f;

				// При активном измеримом прицеле корпус доворачивается так, чтобы
				// натуральный ствол (без процедурной доводки спины) смотрел в цель;
				// спина добирает только остаток. Иначе Offset текущего ствола
				// содержал бы саму доводку и создавал самоподдерживающийся перекос.
				if (_context.SpineActive)
				{
					float naturalOffset = m_SpineHorizontalAim != null
						? m_SpineHorizontalAim.NaturalBarrelYawOffsetDegrees
						: 0f;
					_context.DesiredBodyYaw = desiredBarrelYaw - naturalOffset;
				}
				else
					_context.DesiredBodyYaw = ResolveHorizontalFacingBodyYaw(desiredBarrelYaw);
				_context.HasDesiredBodyYaw = true;
				float barrelError = Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, _context.DesiredBodyYaw));
				if (barrelError <= m_EngageFacingDeadZoneDegrees)
				{
					PerfDiagWork.NoteFacingSkippedDeadzone();
					return 0f;
				}

				return barrelError;

			case NavFacingMode.CombatTarget:
				return EstimateCombatTargetYawError(ref _context);

			case NavFacingMode.CombatSpine:
				if (!_context.SpineActive)
					return EstimateCombatTargetYawError(ref _context);
				if (!_context.SpineWantsRootRecenter)
					return 0f;
				if (!TryGetRootBodyToTargetYaw(in _context, out float bodyToTargetYaw))
					return 0f;
				_context.BodyToTargetYaw = bodyToTargetYaw;
				_context.HasBodyToTargetYaw = true;
				return Mathf.Abs(bodyToTargetYaw);

			case NavFacingMode.Alert:
				return HasActiveAlertFacing
					? PlanarAngleToDirection(
						UnitHorizontalFacingUtility.YawDegreesToForwardXZ(m_AlertFacingAngle))
					: 0f;

			case NavFacingMode.ArrivalSettle:
				return PlanarAngleToDirection(m_ArrivalSettleDirection);

			default:
				return 0f;
		}
	}

	private float EstimateCombatTargetYawError(ref FacingFrameContext _context)
	{
		if (!_context.HasTarget)
			return 0f;

		if (!_context.HasEngageFacing)
		{
			if (!TryResolveEngageFacing(out _, out Vector3 facingForwardXZ))
			{
				facingForwardXZ = transform.forward;
				facingForwardXZ.y = 0f;
				if (facingForwardXZ.sqrMagnitude < 1e-6f)
					return 0f;
				facingForwardXZ.Normalize();
			}

			_context.EngageFacingForwardXZ = facingForwardXZ;
			_context.HasEngageFacing = true;
		}

		float signedError = Vector3.SignedAngle(
			_context.EngageFacingForwardXZ,
			_context.TargetDirection,
			Vector3.up);
		_context.YawError = signedError;
		_context.HasYawError = true;

		float error = Mathf.Abs(signedError);
		if (error <= m_EngageFacingDeadZoneDegrees)
		{
			PerfDiagWork.NoteFacingSkippedDeadzone();
			return 0f;
		}

		return error;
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
	#endregion
}
