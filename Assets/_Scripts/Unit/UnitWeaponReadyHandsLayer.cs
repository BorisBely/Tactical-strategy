using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Serialization;

/// <summary>
/// Weapon pose mode selection (LowReady / HighReady / Aiming / HipFire / Auto).
/// Does not write equipped weapon local TRS: the weapon is parented to Hand_R and posed by
/// the <c>WeaponHold</c> animator layer. NotReady is the peaceful carry pose (Ctrl+E).
/// E cycles LowReady -> HighReady -> Aiming -> HipFire. Ctrl+E toggles NotReady.
/// Run/sprint/turn: LowReady stays; HipFire -> NotReady; HighReady/Aiming -> HighReady.
/// Animator bool <c>WeaponReady</c> picks the aim locomotion branch for all armed combat poses.
/// Int <c>WeaponStandIdle</c>: NotReady -> relaxed body; LowReady/HighReady/Aiming/HipFire -> aim body.
/// Vehicle seat: combat poses -> Seat_Aim plus <c>WeaponHold</c> hands; NotReady -> Seat_relax.
/// </summary>
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
public sealed class UnitWeaponReadyHandsLayer : MonoBehaviour
{
	#region Private Fields
	[SerializeField] private Animator m_Animator;
	[SerializeField] private UnitEquipment m_Equipment;
	[SerializeField] private UnitClickToMove m_ClickToMove;
	[SerializeField] private UnitNavLocomotionDriver m_LocomotionDriver;
	[SerializeField] private UnitTeam m_Team;
	[SerializeField] private UnitMagazineLoadingController m_MagazineLoadingController;
	[SerializeField] private UnitWeaponReloadController m_WeaponReloadController;
	[SerializeField] private UnitVision m_Vision;
	[SerializeField] private UnitAnimatorWeaponMode m_AnimatorWeaponMode;
	[SerializeField] private AnimatorHandIk m_LeftHandIk;
	[SerializeField] private UnitEquippedWeaponPose m_EquippedWeaponPose;
	[SerializeField] private UnitBusyState m_BusyState;
	[SerializeField] private UnitWeaponRuntime m_WeaponRuntime;
	[SerializeField] private TargetSelector m_TargetSelector;
	[SerializeField] private UnitCombatStats m_CombatStats;
	[SerializeField] private UnitIndividualTraits m_IndividualTraits;
	[SerializeField] private UnitCombatCondition m_CombatCondition;

	[Header("Ввод")]
	[SerializeField] private bool m_EnableKeyboardInput = true;
	[SerializeField] private Key m_ToggleReadyKey = Key.E;

	[Header("Звук перехода позы")]
	[FormerlySerializedAs("m_EnterNotReadyClip")]
	[Tooltip("Один клип на вход и выход из позы. Aiming ↔ HipFire без звука.")]
	[SerializeField] private AudioClip m_EnterLowReadyClip;
	[SerializeField, Range(0f, 1f)] private float m_ReadyTransitionVolume = 0.55f;
	[SerializeField, Min(0.1f)] private float m_ReadyTransitionSpatialMaxDistance = 18f;

	[Header("Auto bake")]
	[SerializeField, Min(0.05f)] private float m_AcceptableHitRadiusMeters = 0.35f;

	[Header("Отладка поз")]
	[Tooltip("Консоль: переходы позы, run/sprint suppress, restore, луч ствола вверх/вниз. Только выбранный юнит.")]
	[SerializeField] private bool m_LogPoseTransitions;

	private static readonly int s_Stance = Animator.StringToHash(UnitAnimatorWeaponMode.ParamStance);
	private static readonly int s_LocomotionTier = Animator.StringToHash(UnitClickToMove.ParamLocomotionTier);
	private static readonly int s_WeaponReady = Animator.StringToHash(UnitAnimatorWeaponMode.ParamWeaponReady);
	private static readonly int s_WeaponStandIdle = Animator.StringToHash(UnitAnimatorWeaponMode.ParamWeaponStandIdle);
	private static readonly int s_NavSpeed = Animator.StringToHash(UnitClickToMove.ParamNavSpeed);

	private WeaponPoseMode m_WantedMode = WeaponPoseMode.LowReady;
	private WeaponPoseMode m_ModeBeforeSuppression = WeaponPoseMode.LowReady;
	private WeaponPoseState m_EffectivePose = WeaponPoseState.NotReady;
	private WeaponPoseAutoCapabilityCache m_CapabilityCache;
	private ItemDefinition m_LastEquipped;
	private bool m_BlockToggleInput;
	private FastMoveReadyPolicy m_FastMovePolicy;
	private bool m_RestoreReadyAfterTurn;
	private bool m_ProximityBlocksReady;
	private bool m_RocketLauncherFireReadyOverride;
	private bool m_ReadyTransitionAudioArmed;
	private bool m_HasStarted;
	private bool m_LastPushedWeaponReady;
	private int m_LastPushedStandIdle = (int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.AimIdle;
	private WeaponPoseState m_LastAudioPose = WeaponPoseState.NotReady;
	private bool m_PendingLowReady;
	private bool m_IsPeacefulNotReady = true;
	private WeaponPoseState m_PeacefulCarryPose = WeaponPoseState.NotReady;
	private float m_CombatAlertUntilTime;
	private int m_LastAttachmentFingerprint;
	private RtsUnitMember m_RtsMember;
	private UnitWeaponFireController m_FireController;
	private DetectionProcessor m_DetectionProcessor;
	private UnitFallenDragController m_FallenDragController;
	private UnitFiremanCarryController m_FiremanCarryController;
	private UnitVehicleMountState m_VehicleMountState;
	private UnitHealth m_Health;
	private UnitConsciousness m_Consciousness;
	private UnitStamina m_Stamina;
	private string m_LastPoseLogKey;
	private int m_PoseLogSilence;
	private WeaponEngagementPoseState m_EngagementState;
	private WeaponEngagementPoseOutput m_EngagementOutput;
	private bool m_ObservationRequested;
	private bool m_DefaultPoseInitialized;
	private UnitProximityReadyController m_ProximityReady;
	private UnitAllyFireStepController m_AllyFireStep;
	private const float c_CombatAlertHoldSeconds = 4f;
	private const float c_BarrelPitchLevelDeadzoneDeg = 2f;
	private const float c_AlertFacingDurationSeconds = 2f;
	#endregion

	#region Public Properties
	public WeaponPoseMode WantedMode => m_WantedMode;
	public WeaponPoseState EffectivePoseState => ResolveEffectivePose();
	public WeaponPoseAutoCapabilityCache PoseCapabilityCache => m_CapabilityCache;
	public bool IsObservationActive => m_EngagementOutput.IsObservationActive;
	public bool IsCurrentFirePoseRangeValid => m_EngagementOutput.IsCurrentFirePoseRangeValid;
	public WeaponPoseDecisionReason CurrentPoseDecisionReason => m_EngagementOutput.Reason;
	public WeaponEngagementPhase CurrentEngagementPhase => m_EngagementOutput.Phase;
	public float CurrentTargetDistanceSquared => m_EngagementOutput.DistanceSquared;
	public float CurrentEnterHipSquared => m_EngagementOutput.EnterHipSquared;
	public float CurrentExitHipSquared => m_EngagementOutput.ExitHipSquared;
	public float CurrentAcquireRemainingSeconds => m_EngagementOutput.AcquireRemainingSeconds;
	/// <summary>
	/// Fire-capable hold (HipFire / Aiming). Not the facing gate —
	/// HighReady is raised combat but cannot shoot.
	/// </summary>
	public bool WantsReady => ResolveEffectivePose().CanFireFromPose();
	public bool IsWeaponInCombatPose => IsWeaponEquipped() && ResolveEffectivePose().IsCombatPose();
	public bool IsPeacefulNotReady => m_IsPeacefulNotReady;
	public WeaponPoseState PeacefulCarryPose => m_PeacefulCarryPose;
	public bool HasCombatAlert => Time.time < m_CombatAlertUntilTime;
	public bool IsKeyboardInputEnabled => m_EnableKeyboardInput;
	public bool HasPendingReadyRestore =>
		m_FastMovePolicy.IsActive || m_RestoreReadyAfterTurn;
	public bool IsFastMoveReadyLocked => m_FastMovePolicy.IsActive;
	public bool IsFastMoveBlockedByExhaustion => m_Stamina != null && m_Stamina.IsExhausted;
	public int FastMoveBeginCount => m_FastMovePolicy.BeginCount;
	public int FastMoveRestoreCount => m_FastMovePolicy.ExitRestoreCount;
	public int FastMoveClearCount => m_FastMovePolicy.ClearCount;
	public int FastMovePlayerInterruptCount => m_FastMovePolicy.PlayerInterruptCount;
	public bool HasFastMoveSnapshot => m_FastMovePolicy.HasSnapshot;
	public WeaponPoseMode SavedWantedModeForFastMove => m_FastMovePolicy.SavedWantedMode;
	public bool SavedPeacefulNotReadyForFastMove => m_FastMovePolicy.SavedPeacefulNotReady;
	public FastMoveExitReason LastFastMoveExitReason => m_FastMovePolicy.LastExitReason;
	#endregion

	#region Public Methods
	public bool IsStandingIdleNow() =>
		m_Animator == null || m_Animator.GetFloat(s_NavSpeed) < 0.055f;

	public bool ShouldIkFollowPoseTargetImmediately() =>
		HasPendingReadyRestore && !IsStandingIdleNow();

	public string FormatStandingPoseDebug()
	{
		bool followEffective = ShouldWeaponReadyFollowEffectivePose();
		return $"effective={ResolveEffectivePose()} ikSide={ResolveStandIdlePoseSource()} " +
		       $"weaponReady={ResolveWeaponReadyParameter()} followEffective={followEffective} " +
		       $"pendingRestore={HasPendingReadyRestore} " +
		       $"fastLock={m_FastMovePolicy.IsActive} savedWanted={FormatFastSnapshot()} " +
		       $"turn={m_RestoreReadyAfterTurn} lastFastExit={m_FastMovePolicy.LastExitReason} " +
		       $"{FormatLocomotionBits()}";
	}

	/// <summary>Read-only diagnostics; formatted only when a caller asks (no per-frame allocations).</summary>
	public string FormatEngagementPoseDebug()
	{
		float distance = m_EngagementOutput.DistanceSquared >= 0f
			? Mathf.Sqrt(m_EngagementOutput.DistanceSquared)
			: -1f;
		float enterHip = Mathf.Sqrt(Mathf.Max(0f, m_EngagementOutput.EnterHipSquared));
		float exitHip = Mathf.Sqrt(Mathf.Max(0f, m_EngagementOutput.ExitHipSquared));
		return $"pose={ResolveEffectivePose()} phase={m_EngagementOutput.Phase} reason={m_EngagementOutput.Reason} " +
		       $"observation={m_EngagementOutput.IsObservationActive} distance={distance:F1} " +
		       $"enterHip={enterHip:F1} exitHip={exitHip:F1} acquireRemaining={m_EngagementOutput.AcquireRemainingSeconds:F2} " +
		       $"hipRangeValid={m_EngagementOutput.IsCurrentFirePoseRangeValid} wanted={m_WantedMode} " +
		       $"fastLock={m_FastMovePolicy.IsActive} savedWanted={FormatFastSnapshot()} " +
		       $"lastFastExit={m_FastMovePolicy.LastExitReason} " +
		       $"fastCounters=begin:{m_FastMovePolicy.BeginCount}/restore:{m_FastMovePolicy.ExitRestoreCount}/" +
		       $"clear:{m_FastMovePolicy.ClearCount}/player:{m_FastMovePolicy.PlayerInterruptCount}";
	}

	private string FormatFastSnapshot()
	{
		if (!m_FastMovePolicy.HasSnapshot)
			return "none";
		return m_FastMovePolicy.SavedPeacefulNotReady
			? $"{m_FastMovePolicy.SavedWantedMode}+peaceful"
			: m_FastMovePolicy.SavedWantedMode.ToString();
	}

	public bool IsEquippedWeaponUserNotReady()
	{
		if (m_Equipment == null)
			return false;
		ItemDefinition current = m_Equipment.EquippedDefinition;
		if (current == null || !current.IsEquipment || current.EquipmentKind != EquipmentKind.Weapon)
			return false;
		return !GetEffectiveIsReady();
	}

	public bool ShouldUseUnarmedLocomotionBranch() => false;

	/// <summary>
	/// Fire/aim-progress ready: CanFireFromPose (HipFire/Aiming) or turret/rocket.
	/// Body/spine facing uses <see cref="WantsCombatTargetFacing"/> — HighReady must still turn onto a target.
	/// </summary>
	public bool IsWeaponEquippedAndReady()
	{
		if (m_RocketLauncherFireReadyOverride && GetEffectiveIsReady())
			return true;
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		return IsWeaponEquipped() && GetEffectiveIsReady();
	}

	/// <summary>
	/// Raised combat hold for root yaw, spine aim, and barrel-centric facing:
	/// HighReady, HipFire, Aiming. Not the trigger-pull gate.
	/// </summary>
	public bool WantsCombatTargetFacing()
	{
		if (m_RocketLauncherFireReadyOverride && GetEffectiveIsReady())
			return true;
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		return IsWeaponEquipped() && ResolveEffectivePose().IsWeaponRaised();
	}

	public bool IsWeaponReadyToFire()
	{
		if (!IsWeaponEquipped() && !m_RocketLauncherFireReadyOverride)
			return false;
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		if (m_FastMovePolicy.IsActive || IsFastMoveModeNow())
			return false;
		return CanFireFromSettledCombatPose();
	}

	/// <summary>
	/// Огонь только из Aiming / HipFire.
	/// HighReady, LowReady, NotReady — выстрел запрещён.
	/// Во время бленда оба конца перехода должны разрешать выстрел.
	/// </summary>
	public bool CanFireFromSettledCombatPose()
	{
		if (m_EquippedWeaponPose != null)
		{
			if (m_EquippedWeaponPose.IsPoseBlendAnimating && m_EquippedWeaponPose.PoseBlend01 < 0.999f)
				return m_EquippedWeaponPose.CurrentPose.CanShootFromPose()
				       && m_EquippedWeaponPose.TargetPose.CanShootFromPose();
			return m_EquippedWeaponPose.TargetPose.CanShootFromPose();
		}

		return ResolveEffectivePose().CanShootFromPose();
	}

	public void EnableReadyFromStanceZInput()
	{
		if (!IsWeaponEquipped())
			return;
		if (m_WantedMode != WeaponPoseMode.LowReady || m_IsPeacefulNotReady)
			return;
		SetPoseModeWanted(WeaponPoseMode.HighReady, true);
	}

	public void SetReadyWanted(bool _ready, bool _forceWalkIfNeeded = true)
	{
		if (!_ready)
			CancelDeferredReadyRestores();
		SetPoseModeWanted(_ready ? WeaponPoseMode.HighReady : WeaponPoseMode.LowReady, _forceWalkIfNeeded);
	}

	public void SetPoseModeWanted(WeaponPoseMode _mode, bool _forceWalkIfNeeded = true)
	{
		m_IsPeacefulNotReady = false;
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		WeaponPoseMode clamped = ClampModeToCapabilities(_mode);
		ApplyPoseModeWanted(clamped, _forceWalkIfNeeded, true);
	}

	/// <summary>
	/// Game default: armed units rest at HipFire. The engagement chain raises to Aiming only for a far engageable target.
	/// Unarmed stay in peaceful NotReady.
	/// </summary>
	public void ApplyDefaultEquippedPose()
	{
		m_DefaultPoseInitialized = true;
		if (IsWeaponEquipped())
		{
			SetPoseModeWanted(WeaponPoseMode.HipFire, false);
			return;
		}

		ApplyPeacefulCarry(WeaponPoseState.NotReady);
	}

	/// <summary>
	/// Unit-owned spawn pose: armed + StartReady rest at HipFire, otherwise peaceful NotReady.
	/// The pose branch is resolved from the equipped item, stance and seat state in <see cref="UnitPoseResolver"/>.
	/// </summary>
	public void ApplySpawnPose(bool _startReady)
	{
		m_DefaultPoseInitialized = true;
		WeaponPoseState spawnPose = UnitPoseResolver.ResolveSpawnPose(_startReady, IsWeaponEquipped());
		if (spawnPose == WeaponPoseState.NotReady)
			ApplyPeacefulCarry(spawnPose);
		else
			SetPoseModeWanted(WeaponPoseMode.HipFire, false);

		m_EquippedWeaponPose?.ApplyImmediateFromEquipment();
		PushAnimatorPoseParameters();
	}

	/// <summary>Ctrl+E / non-combat menu: toggle peaceful NotReady. Exiting returns to HipFire.</summary>
	public void TogglePeacefulNotReady()
	{
		if (m_IsPeacefulNotReady)
		{
			ExitPeacefulNotReady();
			return;
		}

		EnterPeacefulCarry(WeaponPoseState.NotReady);
	}

	/// <summary>Force the peaceful carry pose (debug). Only NotReady remains.</summary>
	public void SetPeacefulCarryPose(WeaponPoseState _pose)
	{
		if (_pose != WeaponPoseState.NotReady)
			return;
		if (m_IsPeacefulNotReady)
			return;
		ApplyPeacefulCarry(WeaponPoseState.NotReady);
	}

	/// <summary>E / combat menu: peaceful/HipFire/Auto → LowReady, then LowReady → HighReady → HipFire → LowReady.</summary>
	public void CycleCombatPose()
	{
		if (!IsWeaponEquipped() && !m_RocketLauncherFireReadyOverride)
			return;
		if (m_BusyState != null && m_BusyState.HasReason(UnitBusyState.BusyReason.CarryingFallen))
			return;

		WeaponPoseMode next = GetNextCombatCycleMode(m_WantedMode);
		if (next == WeaponPoseMode.LowReady
		    && m_Animator != null
		    && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
			return;

		if (next == WeaponPoseMode.LowReady && IsWeaponActionBusy())
		{
			m_PendingLowReady = true;
			return;
		}

		m_PendingLowReady = false;
		if (next == WeaponPoseMode.LowReady)
			CancelDeferredReadyRestores();

		ApplyPoseModeWanted(next, next != WeaponPoseMode.LowReady, true);
	}

	public void NotifyCombatAlert()
	{
		m_CombatAlertUntilTime = Time.time + c_CombatAlertHoldSeconds;
	}

	/// <summary>Peaceful NotReady → combat hold on a fire command or an accepted gunshot/explosion.</summary>
	public bool TrySwitchNotReadyTo(WeaponPoseState _target)
	{
		if (_target != WeaponPoseState.HighReady && _target != WeaponPoseState.HipFire)
			return false;
		if (m_FastMovePolicy.IsActive || IsFastMoveModeNow())
		{
			LogPoseTransition($"SKIP notReady→{_target} reason=fastMove", debounce: true);
			return false;
		}
		if (!CanReactFromNotReady(out string reason))
		{
			LogPoseTransition($"SKIP notReady→{_target} reason={reason}", debounce: true);
			return false;
		}

		WeaponPoseMode mode = _target == WeaponPoseState.HipFire
			? WeaponPoseMode.HipFire
			: WeaponPoseMode.HighReady;
		ApplyPoseModeWanted(mode, false, true);
		return true;
	}

	public void CancelDeferredReadyRestores()
	{
		if (m_FastMovePolicy.IsActive)
			EndFastMoveReadySuppression(FastMoveExitReason.BlockingAction);

		if (m_RestoreReadyAfterTurn)
		{
			LogPoseTransition(
				$"CANCEL turn restore pose={ResolveEffectivePose()} wanted={m_WantedMode} saveWanted={m_ModeBeforeSuppression}",
				debounce: false);
		}

		m_RestoreReadyAfterTurn = false;
	}

	public void SetProximityReadyBlock(bool _blocked)
	{
		if (m_ProximityBlocksReady == _blocked)
			return;
		m_ProximityBlocksReady = _blocked;
		LogPoseTransition(
			$"proximity block={_blocked} pose={ResolveEffectivePose()} wanted={m_WantedMode} fastLock={m_FastMovePolicy.IsActive}",
			debounce: false);
		RefreshEffectivePose(true);
		PushAnimatorPoseParameters();
	}

	/// <summary>
	/// Single run/sprint enter. Saves WantedMode once, cancels Observe and freezes the
	/// engagement acquire history. Idempotent for Run↔Sprint and repeated orders.
	/// </summary>
	public FastMovePolicyDecision BeginFastMoveReadySuppression()
	{
		FastMovePolicyDecision decision = m_FastMovePolicy.Begin(
			m_WantedMode,
			m_IsPeacefulNotReady,
			IsWeaponEquipped(),
			UnitLifeStateMath.Resolve(m_Health, m_Consciousness) == UnitLifeState.Alive,
			m_VehicleMountState != null && m_VehicleMountState.IsMounted,
			m_Stamina != null && m_Stamina.IsExhausted);

		if (decision != FastMovePolicyDecision.Begin)
			return decision;

		m_ObservationRequested = false;
		m_EngagementState = default;
		m_EngagementOutput = default;
		m_FireController?.StopFiring();
		m_LastPoseLogKey = null;
		MarkAimPresentationDirty();
		LogPoseTransition(
			$"FAST_BEGIN savedWanted={FormatFastSnapshot()} pose={ResolveEffectivePose()} {FormatLocomotionBits()}",
			debounce: false);

		if (!IsWeaponEquipped())
			return decision;

		m_PoseLogSilence++;
		RefreshEffectivePose(true);
		m_PoseLogSilence--;
		return decision;
	}

	/// <summary>
	/// Single idempotent run/sprint exit. Restores the saved WantedMode for ordinary
	/// movement endings; player/blocking/life reasons clear the snapshot without restore.
	/// </summary>
	public FastMoveEndResult EndFastMoveReadySuppression(FastMoveExitReason _reason)
	{
		if (m_FastMovePolicy.IsActive)
		{
			if (UnitLifeStateMath.Resolve(m_Health, m_Consciousness) != UnitLifeState.Alive)
				_reason = FastMoveExitReason.Life;
			else if (m_VehicleMountState != null && m_VehicleMountState.IsMounted)
				_reason = FastMoveExitReason.Mount;
		}

		FastMoveEndResult result = m_FastMovePolicy.End(_reason);
		if (result.Decision == FastMoveEndDecision.None)
			return result;

		m_LastPoseLogKey = null;

		if (result.Decision == FastMoveEndDecision.Restore)
		{
			m_WantedMode = result.RestoreMode;
			m_IsPeacefulNotReady = result.RestorePeacefulNotReady;
			m_PeacefulCarryPose = WeaponPoseState.NotReady;
			m_ObservationRequested = false;
			m_EngagementState = default;
			m_EngagementOutput = default;
		}

		MarkAimPresentationDirty();
		LogPoseTransition(
			$"FAST_END reason={_reason} decision={result.Decision} restoreWanted={result.RestoreMode}+peaceful:{result.RestorePeacefulNotReady} " +
			$"pose={ResolveEffectivePose()} wanted={m_WantedMode}",
			debounce: false);

		if (!IsWeaponEquipped())
			return result;

		m_PoseLogSilence++;
		RefreshEffectivePose(true);
		m_PoseLogSilence--;
		return result;
	}

	/// <summary>Explicit RTS player ready/fire interrupt: clears the snapshot without restoring it.</summary>
	public void PlayerInterruptFastMove(FastMoveExitReason _reason)
	{
		if (m_FastMovePolicy.IsActive)
		{
			m_WantedMode = WeaponPoseMode.HipFire;
			m_IsPeacefulNotReady = false;
			m_PeacefulCarryPose = WeaponPoseState.NotReady;
			m_ObservationRequested = false;
		}

		EndFastMoveReadySuppression(_reason);
	}

	public void ClearFastMoveWithoutRestore(FastMoveExitReason _reason)
	{
		EndFastMoveReadySuppression(_reason);
	}

	/// <summary>Returns true when a turn suppress is active (applied now or already pending restore).</summary>
	public bool SuppressReadyForTurnIfNeeded()
	{
		if (m_RestoreReadyAfterTurn)
			return true;
		if (!IsWeaponEquipped())
			return false;
		if (IsWeaponReloadBusy())
			return false;
		if (!TryBeginLocomotionPoseSuppress(LocomotionPoseSuppressReason.Turn, "turn"))
			return false;
		m_RestoreReadyAfterTurn = true;
		return true;
	}

	public void TryRestoreReadyAfterTurn(bool _isStillTurning)
	{
		if (_isStillTurning || !m_RestoreReadyAfterTurn)
			return;
		if (IsWeaponReloadBusy())
			return;
		m_RestoreReadyAfterTurn = false;
		WeaponPoseState from = ResolveEffectivePose();
		LogPoseTransition(
			$"RESTORE turn {from} → wanted={m_ModeBeforeSuppression} stillTurn={_isStillTurning}",
			debounce: false);
		m_LastPoseLogKey = null;
		if (IsWeaponEquipped())
		{
			m_PoseLogSilence++;
			ApplyPoseModeWanted(m_ModeBeforeSuppression, false, true);
			m_PoseLogSilence--;
		}
	}

	public void SetToggleInputBlocked(bool _blocked) => m_BlockToggleInput = _blocked;
	public void SetKeyboardInputEnabled(bool _enabled) => m_EnableKeyboardInput = _enabled;

	/// <summary>
	/// Manual observation through the weapon / optic without a combat target.
	/// Visual pose is Aiming, but fire stays denied while <see cref="IsObservationActive"/> is true.
	/// </summary>
	public bool SetObservationWanted(bool _wanted)
	{
		if (!_wanted)
		{
			if (!m_ObservationRequested)
				return false;
			m_ObservationRequested = false;
			RefreshEffectivePose(true);
			return true;
		}

		if (m_ObservationRequested)
			return true;
		if (!CanUseObservation(out string reason))
		{
			LogPoseTransition($"SKIP observe reason={reason}", debounce: true);
			return false;
		}

		if (m_IsPeacefulNotReady)
		{
			m_IsPeacefulNotReady = false;
			m_PeacefulCarryPose = WeaponPoseState.NotReady;
			m_WantedMode = WeaponPoseMode.HipFire;
		}

		m_ObservationRequested = true;
		RefreshEffectivePose(true);
		return IsObservationActive;
	}

	public bool ToggleObservation() => SetObservationWanted(!m_ObservationRequested);

	public void BeginRocketLauncherFireReadyOverride()
	{
		if (m_RocketLauncherFireReadyOverride)
			return;
		m_RocketLauncherFireReadyOverride = true;
		ApplyPoseModeWanted(WeaponPoseMode.Aiming, true, true);
	}

	public void ForceNotReadyAfterRocketLauncherFire()
	{
		bool hadOverride = m_RocketLauncherFireReadyOverride;
		m_RocketLauncherFireReadyOverride = false;
		m_IsPeacefulNotReady = false;
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		if (!hadOverride && m_WantedMode == WeaponPoseMode.LowReady)
		{
			PushAnimatorPoseParameters();
			return;
		}

		bool didChange = m_WantedMode != WeaponPoseMode.LowReady;
		m_WantedMode = WeaponPoseMode.LowReady;
		m_EffectivePose = WeaponPoseState.LowReady;
		CancelDeferredReadyRestores();
		PushAnimatorPoseParameters();
		if (didChange)
		{
			NotifyPoseConsumers();
			m_Vision?.NotifyWeaponReadyChanged(false);
			ApplyVisualRefreshAfterReadyToggle();
		}
	}

	public void RebuildPoseCapabilityCache()
	{
		EnsureCombatRefs();
		WeaponDefinition weapon = null;
		WeaponAttachmentDefinition[] attachments = null;
		if (m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null)
		{
			weapon = m_WeaponRuntime.RuntimeState.WeaponDefinition;
			attachments = m_WeaponRuntime.RuntimeState.EquippedAttachments;
		}

		m_CapabilityCache = WeaponPoseAutoCapabilityBaker.Bake(
			weapon,
			attachments,
			m_CombatStats,
			m_IndividualTraits,
			m_CombatCondition,
			m_AcceptableHitRadiusMeters);

		m_ObservationRequested = false;
		ResetEngagementState();
		m_WantedMode = ClampModeToCapabilities(m_WantedMode);
		RefreshEffectivePose(true);
		m_LastAttachmentFingerprint = ComputeAttachmentFingerprint();
	}

	public void RefreshAnimatorPoseParameters() => PushAnimatorPoseParameters();

	public bool IsWeaponEquipped()
	{
		ItemDefinition current = m_Equipment != null ? m_Equipment.EquippedDefinition : null;
		return current != null && current.IsEquipment &&
		       (current.EquipmentKind == EquipmentKind.Weapon || current.EquipmentKind == EquipmentKind.TurretWeapon);
	}
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Animator == null)
			m_Animator = GetComponentInChildren<Animator>();
		if (m_Equipment == null)
			m_Equipment = GetComponent<UnitEquipment>();
		if (m_ClickToMove == null)
			m_ClickToMove = GetComponent<UnitClickToMove>();
		if (m_LocomotionDriver == null)
			m_LocomotionDriver = GetComponent<UnitNavLocomotionDriver>();
		if (m_Team == null)
			m_Team = GetComponent<UnitTeam>();
		if (m_MagazineLoadingController == null)
			m_MagazineLoadingController = GetComponent<UnitMagazineLoadingController>();
		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();
		if (m_Vision == null)
			m_Vision = GetComponent<UnitVision>();
		if (m_AnimatorWeaponMode == null)
			m_AnimatorWeaponMode = GetComponent<UnitAnimatorWeaponMode>();
		if (m_BusyState == null)
			m_BusyState = GetComponent<UnitBusyState>();
		EnsureCombatRefs();

		if (m_Animator != null && m_LeftHandIk == null)
			m_LeftHandIk = m_Animator.GetComponent<AnimatorHandIk>();
		if (m_Animator != null && m_LeftHandIk == null)
			m_LeftHandIk = m_Animator.gameObject.AddComponent<AnimatorHandIk>();

		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponent<UnitEquippedWeaponPose>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = GetComponentInParent<UnitEquippedWeaponPose>();
		if (m_EquippedWeaponPose == null)
			m_EquippedWeaponPose = gameObject.AddComponent<UnitEquippedWeaponPose>();
		if (m_RtsMember == null)
			m_RtsMember = GetComponent<RtsUnitMember>();
		if (m_FireController == null)
			m_FireController = GetComponent<UnitWeaponFireController>();
		if (m_DetectionProcessor == null)
			m_DetectionProcessor = GetComponent<DetectionProcessor>();
		if (m_FallenDragController == null)
			m_FallenDragController = GetComponent<UnitFallenDragController>();
		if (m_FiremanCarryController == null)
			m_FiremanCarryController = GetComponent<UnitFiremanCarryController>();
		if (m_VehicleMountState == null)
			m_VehicleMountState = GetComponent<UnitVehicleMountState>();
		if (m_Health == null)
			m_Health = GetComponent<UnitHealth>();
		if (m_Consciousness == null)
			m_Consciousness = GetComponent<UnitConsciousness>();
		if (m_Stamina == null)
			m_Stamina = GetComponent<UnitStamina>();
		if (m_Stamina == null)
			m_Stamina = GetComponentInParent<UnitStamina>();

		if (m_ProximityReady == null)
		{
			m_ProximityReady = GetComponent<UnitProximityReadyController>();
			if (m_ProximityReady == null)
				m_ProximityReady = gameObject.AddComponent<UnitProximityReadyController>();
		}

		if (m_AllyFireStep == null)
		{
			m_AllyFireStep = GetComponent<UnitAllyFireStepController>();
			if (m_AllyFireStep == null)
				m_AllyFireStep = gameObject.AddComponent<UnitAllyFireStepController>();
		}
	}

	private void OnEnable()
	{
		m_LastEquipped = null;
		m_FastMovePolicy.Reset();
		m_RestoreReadyAfterTurn = false;
		m_ObservationRequested = false;
		ResetEngagementState();
		m_ReadyTransitionAudioArmed = false;
		if (m_Equipment != null)
			m_Equipment.EquipmentChanged += HandleEquipmentChanged;
		if (m_Health != null)
			m_Health.Changed += HandleLifeChanged;
		if (m_Consciousness != null)
			m_Consciousness.ConsciousnessChanged += HandleConsciousnessChanged;
		if (m_VehicleMountState != null)
			m_VehicleMountState.MountStateChanged += HandleMountStateChanged;
		if (m_FireController != null)
		{
			m_FireController.FiringCommandStarted += HandleFiringCommandStarted;
			m_FireController.FiringCommandStopped += HandleFiringCommandStopped;
		}
		if (m_DetectionProcessor != null)
			m_DetectionProcessor.CombatAlertHeard += HandleCombatAlertHeard;
		RebuildPoseCapabilityCache();
		if (m_DefaultPoseInitialized && m_IsPeacefulNotReady)
			ApplyPeacefulCarry(WeaponPoseState.NotReady);
		else
			ApplyDefaultEquippedPose();
		if (m_ProximityReady != null)
			m_ProximityReady.NotifyWeaponStateChanged();
		if (m_HasStarted)
			ArmReadyTransitionAudioBaseline();
	}

	private void OnDisable()
	{
		m_ObservationRequested = false;
		m_FastMovePolicy.Reset();
		ResetEngagementState();
		if (m_Equipment != null)
			m_Equipment.EquipmentChanged -= HandleEquipmentChanged;
		if (m_Health != null)
			m_Health.Changed -= HandleLifeChanged;
		if (m_Consciousness != null)
			m_Consciousness.ConsciousnessChanged -= HandleConsciousnessChanged;
		if (m_VehicleMountState != null)
			m_VehicleMountState.MountStateChanged -= HandleMountStateChanged;
		if (m_FireController != null)
		{
			m_FireController.FiringCommandStarted -= HandleFiringCommandStarted;
			m_FireController.FiringCommandStopped -= HandleFiringCommandStopped;
		}
		if (m_DetectionProcessor != null)
			m_DetectionProcessor.CombatAlertHeard -= HandleCombatAlertHeard;
	}

	private void Start()
	{
		m_HasStarted = true;
		ArmReadyTransitionAudioBaseline();
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.WeaponReadyHands);
		try
		{
			UpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void UpdateUnguarded()
	{
		if (PerformanceIsolation.DisableAnimationIk)
			return;
		ItemDefinition current = m_Equipment != null ? m_Equipment.EquippedDefinition : null;
		if (!ReferenceEquals(current, m_LastEquipped))
		{
			m_LastEquipped = current;
			if (!m_RocketLauncherFireReadyOverride)
			{
				if (m_FastMovePolicy.IsActive)
				{
					LogPoseTransition(
						$"EQUIP reset clears fast lock savedWanted={FormatFastSnapshot()}",
						debounce: false);
					ClearFastMoveWithoutRestore(FastMoveExitReason.WeaponChanged);
				}

				ApplyEquipmentChangedPose();
			}

			RebuildPoseCapabilityCache();
			PushAnimatorPoseParameters();
		}
		else if (ComputeAttachmentFingerprint() != m_LastAttachmentFingerprint)
			RebuildPoseCapabilityCache();

		RefreshEffectivePose(false);

		TryApplyPendingLowReady();

		if (IsWeaponPoseChangeBlockedByBusyAction())
			return;

		if (!CanUseDirectKeyboardInput() || !IsWeaponEquipped())
			return;
		if (m_BlockToggleInput)
			return;
		if (!WasKeyPressedThisFrame(m_ToggleReadyKey))
			return;
		if (!HasSelectionPriorityForToggleKey())
			return;

		if (IsControlHeld())
		{
			HandleCtrlEToggle();
			return;
		}

		CycleCombatPose();
	}
	#endregion

	#region Private Methods
	private void HandleEquipmentChanged()
	{
		RebuildPoseCapabilityCache();
		if (m_FastMovePolicy.IsActive)
			ClearFastMoveWithoutRestore(FastMoveExitReason.WeaponChanged);
	}

	private void HandleLifeChanged()
	{
		if (UnitLifeStateMath.Resolve(m_Health, m_Consciousness) != UnitLifeState.Alive)
			ClearFastMoveWithoutRestore(FastMoveExitReason.Life);
	}

	private void HandleConsciousnessChanged(bool _conscious)
	{
		if (!_conscious)
			ClearFastMoveWithoutRestore(FastMoveExitReason.Life);
	}

	private void HandleMountStateChanged()
	{
		if (m_VehicleMountState != null && m_VehicleMountState.IsMounted)
			ClearFastMoveWithoutRestore(FastMoveExitReason.Mount);
	}

	private int ComputeAttachmentFingerprint()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		WeaponAttachmentDefinition[] attachments = m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null
			? m_WeaponRuntime.RuntimeState.EquippedAttachments
			: null;
		if (attachments == null || attachments.Length == 0)
			return 0;

		int hash = attachments.Length;
		for (int i = 0; i < attachments.Length; i++)
			hash = unchecked(hash * 31 + (attachments[i] != null ? attachments[i].GetEntityId().GetHashCode() : 0));
		return hash;
	}

	private void EnsureCombatRefs()
	{
		if (m_WeaponRuntime == null)
			m_WeaponRuntime = GetComponent<UnitWeaponRuntime>();
		if (m_TargetSelector == null)
			m_TargetSelector = GetComponent<TargetSelector>();
		if (m_CombatStats == null)
			m_CombatStats = GetComponent<UnitCombatStats>();
		if (m_IndividualTraits == null)
			m_IndividualTraits = GetComponent<UnitIndividualTraits>();
		if (m_CombatCondition == null)
			m_CombatCondition = GetComponent<UnitCombatCondition>();
	}

	private enum LocomotionPoseSuppressReason
	{
		Turn,
	}

	private WeaponPoseMode ClampModeToCapabilities(WeaponPoseMode _mode) => _mode;

	private bool TryBeginLocomotionPoseSuppress(LocomotionPoseSuppressReason _reason, string _source)
	{
		if (m_ObservationRequested)
			return false;

		WeaponPoseState current = ResolveEffectivePose();
		if (!TryGetLocomotionSuppressPose(_reason, current, out WeaponPoseState target, out _))
			return false;
		if (current == target)
			return false;

		m_ModeBeforeSuppression = m_WantedMode;
		m_PoseLogSilence++;
		ApplyLocomotionSuppressPose(target);
		m_PoseLogSilence--;
		LogPoseTransition(
			$"APPLY {_source} {current}→{ResolveEffectivePose()} saveWanted={m_ModeBeforeSuppression} nowWanted={m_WantedMode} " +
			$"peaceful={m_IsPeacefulNotReady} {FormatLocomotionBits()}",
			debounce: false);
		return true;
	}

	private static bool TryGetLocomotionSuppressPose(
		LocomotionPoseSuppressReason _reason,
		WeaponPoseState _current,
		out WeaponPoseState _target,
		out string _skipReason)
	{
		_target = _current;
		_skipReason = null;
		if (_current.IsPeacefulCarryPose())
		{
			_skipReason = "peaceful-stay";
			return false;
		}

		switch (_current)
		{
			case WeaponPoseState.LowReady:
				_target = WeaponPoseState.LowReady;
				return true;
			case WeaponPoseState.HipFire:
				_target = WeaponPoseState.NotReady;
				return true;
			case WeaponPoseState.Aiming:
			case WeaponPoseState.HighReady:
				_target = WeaponPoseState.HighReady;
				return true;
			default:
				_skipReason = "no-turn-mapping";
				return false;
		}
	}

	private void ApplyLocomotionSuppressPose(WeaponPoseState _target)
	{
		if (_target == WeaponPoseState.NotReady)
		{
			ApplyPeacefulCarry(WeaponPoseState.NotReady);
			return;
		}

		WeaponPoseMode mode = _target == WeaponPoseState.HighReady
			? WeaponPoseMode.HighReady
			: WeaponPoseMode.LowReady;
		ApplyPoseModeWanted(mode, false, true);
	}

	private WeaponPoseMode GetNextCombatCycleMode(WeaponPoseMode _current)
	{
		if (m_IsPeacefulNotReady || !_current.IsManualCombatMode())
			return WeaponPoseMode.LowReady;

		switch (_current)
		{
			case WeaponPoseMode.LowReady:
				return WeaponPoseMode.HighReady;
			case WeaponPoseMode.HighReady:
				return WeaponPoseMode.HipFire;
			case WeaponPoseMode.HipFire:
			default:
				return WeaponPoseMode.LowReady;
		}
	}

	private void HandleCtrlEToggle() => TogglePeacefulNotReady();

	private void HandleFiringCommandStarted()
	{
		if (m_FastMovePolicy.IsActive)
		{
			m_FireController?.StopFiring();
			return;
		}

		if (m_ObservationRequested)
		{
			m_ObservationRequested = false;
			ApplyPoseModeWanted(WeaponPoseMode.HipFire, false, true);
			return;
		}

		TrySwitchNotReadyTo(WeaponPoseState.HipFire);
	}

	private void HandleFiringCommandStopped()
	{
		m_LastPoseLogKey = null;
	}

	private void HandleCombatAlertHeard(SoundEventType _type, Vector3 _position)
	{
		if (!m_FastMovePolicy.IsActive && !TrySwitchNotReadyTo(WeaponPoseState.HighReady))
			return;
		if (HasExplicitLookDirection())
			return;
		if (m_LocomotionDriver == null)
			return;

		Vector3 toSound = _position - transform.position;
		toSound.y = 0f;
		if (toSound.sqrMagnitude < 0.0001f)
			return;

		float yaw = Mathf.Atan2(toSound.x, toSound.z) * Mathf.Rad2Deg;
		m_LocomotionDriver.SetAlertFacing(yaw, c_AlertFacingDurationSeconds);
	}

	private bool HasExplicitLookDirection()
	{
		if (m_RtsMember == null)
			m_RtsMember = GetComponent<RtsUnitMember>();
		return m_RtsMember != null && m_RtsMember.HasExplicitLookDirection;
	}

	private bool CanReactFromNotReady(out string _reason)
	{
		if (PerformanceIsolation.DisableCombatStack)
		{
			_reason = "perf";
			return false;
		}

		if (UnitLifeStateMath.Resolve(m_Health, m_Consciousness) != UnitLifeState.Alive)
		{
			_reason = "incapacitated";
			return false;
		}

		if (!IsWeaponEquipped())
		{
			_reason = "unarmed";
			return false;
		}

		if (m_FastMovePolicy.IsActive || IsFastMoveModeNow())
		{
			_reason = "fastMove";
			return false;
		}

		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
		{
			_reason = "turret";
			return false;
		}

		if (m_VehicleMountState != null && m_VehicleMountState.IsMounted)
		{
			_reason = "vehicle";
			return false;
		}

		if (m_RocketLauncherFireReadyOverride)
		{
			_reason = "rocket";
			return false;
		}

		if (m_FallenDragController != null && m_FallenDragController.IsDragging)
		{
			_reason = "dragging";
			return false;
		}

		if (m_FiremanCarryController != null && m_FiremanCarryController.IsCarryingFallen)
		{
			_reason = "carrying";
			return false;
		}

		if (IsWeaponActionBusy())
		{
			_reason = "weaponAction";
			return false;
		}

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
				UnitBusyState.BusyReason.DraggingFallen |
				UnitBusyState.BusyReason.ProximityRelax;
			if ((m_BusyState.Reasons & blocked) != 0)
			{
				_reason = "busy=" + (m_BusyState.Reasons & blocked);
				return false;
			}
		}

		if (IsSprintingNow())
		{
			_reason = "sprint";
			return false;
		}
		if (ResolveEffectivePose() != WeaponPoseState.NotReady)
		{
			_reason = "pose=" + ResolveEffectivePose();
			return false;
		}

		_reason = "ok";
		return true;
	}

	private void EnterPeacefulCarry(WeaponPoseState _pose)
	{
		if (!_pose.IsPeacefulCarryPose())
			return;
		if (m_BusyState != null && m_BusyState.HasReason(UnitBusyState.BusyReason.CarryingFallen))
			return;
		if (IsWeaponActionBusy())
			return;

		ApplyPeacefulCarry(_pose);
	}

	private void ApplyPeacefulCarry(WeaponPoseState _pose)
	{
		if (_pose != WeaponPoseState.NotReady)
			return;

		CancelDeferredReadyRestores();
		m_IsPeacefulNotReady = true;
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		m_WantedMode = WeaponPoseMode.LowReady;
		m_ObservationRequested = false;
		ResetEngagementState();
		WeaponPoseState previous = m_EffectivePose;
		m_EffectivePose = ResolvePeacefulCarryHoldPose();
		if (previous != m_EffectivePose)
		{
			PlayPoseEnterSoundIfNeeded(previous, m_EffectivePose);
			NotifyPoseConsumers();
			m_Vision?.NotifyWeaponReadyChanged(false);
			if (m_PoseLogSilence == 0)
			{
				LogPoseTransition(
					$"TRANSITION peaceful {previous}→{m_EffectivePose} wanted={m_WantedMode}",
					debounce: false);
			}
		}

		PushAnimatorPoseParameters();
	}

	private void ExitPeacefulNotReady()
	{
		m_IsPeacefulNotReady = false;
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		ApplyPoseModeWanted(WeaponPoseMode.HipFire, false, true);
	}

	private void TryApplyPendingLowReady()
	{
		if (!m_PendingLowReady || IsWeaponActionBusy())
			return;
		m_PendingLowReady = false;
		CancelDeferredReadyRestores();
		ApplyPoseModeWanted(WeaponPoseMode.LowReady, false, true);
	}

	private bool IsWeaponActionBusy()
	{
		if (m_MagazineLoadingController != null &&
		    (m_MagazineLoadingController.IsLoadingMagazine || m_MagazineLoadingController.IsLoadingAllMagazines))
			return true;
		if (m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy)
			return true;
		return false;
	}

	private bool IsWeaponPoseChangeBlockedByBusyAction()
	{
		if (m_BusyState == null)
			return false;

		return m_BusyState.HasReason(UnitBusyState.BusyReason.Throw)
		       || m_BusyState.HasReason(UnitBusyState.BusyReason.Reload)
		       || m_BusyState.HasReason(UnitBusyState.BusyReason.SelfStabilization)
		       || m_BusyState.HasReason(UnitBusyState.BusyReason.StabilizeOther)
		       || m_BusyState.HasReason(UnitBusyState.BusyReason.CarryingFallen);
	}

	private bool CanUseDirectKeyboardInput()
	{
		if (!m_EnableKeyboardInput)
			return false;
		if (m_Team == null)
			return true;
		if (m_Team.Team != UnitTeamId.Player)
			return false;
		if (TryGetComponent(out UnitVehicleMountState mount) && mount.IsMounted)
			return false;
		return true;
	}

	private bool HasSelectionPriorityForToggleKey()
	{
		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		if (selection == null)
			return true;
		RtsUnitMember member = GetComponent<RtsUnitMember>();
		return member != null && selection.IsUnitSelected(member);
	}

	private static bool WasKeyPressedThisFrame(Key _key)
	{
		for (int i = 0; i < InputSystem.devices.Count; i++)
		{
			if (InputSystem.devices[i] is not Keyboard kb)
				continue;
			KeyControl key = kb[_key];
			if (key != null && key.wasPressedThisFrame)
				return true;
		}

		return false;
	}

	private static bool IsControlHeld()
	{
		for (int i = 0; i < InputSystem.devices.Count; i++)
		{
			if (InputSystem.devices[i] is not Keyboard kb)
				continue;
			if (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed)
				return true;
		}

		return false;
	}

	private void ApplyEquipmentChangedPose()
	{
		if (!IsWeaponEquipped())
		{
			ApplyPeacefulCarry(WeaponPoseState.NotReady);
			return;
		}

		if (m_IsPeacefulNotReady)
		{
			ApplyPeacefulCarry(WeaponPoseState.NotReady);
			return;
		}

		RefreshEffectivePose(true);
	}

	private bool GetEffectiveIsReady()
	{
		if (m_FastMovePolicy.IsActive)
			return false;
		if (m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
			return true;
		if (m_ProximityBlocksReady)
			return false;
		return ResolveEffectivePose().CanFireFromPose();
	}

	private WeaponPoseState ResolveEffectivePose()
	{
		bool prone = m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone;
		return FastMovePoseOverlay.Resolve(
			m_FastMovePolicy.IsActive,
			prone,
			m_IsPeacefulNotReady,
			m_ProximityBlocksReady,
			m_EffectivePose,
			ResolvePeacefulCarryHoldPose());
	}

	private void RefreshEffectivePose(bool _forceNotify)
	{
		WeaponPoseState previous = m_EffectivePose;
		WeaponEngagementPoseOutput output = EvaluateEngagementPolicy();

		if (output.ExitPeaceful && m_IsPeacefulNotReady)
		{
			m_IsPeacefulNotReady = false;
			m_PeacefulCarryPose = WeaponPoseState.NotReady;
		}

		m_EffectivePose = ResolvePolicyPose(in output);
		if (_forceNotify || previous != m_EffectivePose)
		{
			PlayPoseEnterSoundIfNeeded(previous, m_EffectivePose);
			NotifyPoseConsumers();
			if (previous != m_EffectivePose)
				MarkAimPresentationDirty();
			m_Vision?.NotifyWeaponReadyChanged(m_EffectivePose.CanFireFromPose());
			PushAnimatorPoseParameters();
			if (previous != m_EffectivePose && m_PoseLogSilence == 0)
			{
				string conflict = HasPendingReadyRestore
					? $" CONFLICT restore pending fastLock={m_FastMovePolicy.IsActive} savedWanted={FormatFastSnapshot()} turn={m_RestoreReadyAfterTurn} saveWanted={m_ModeBeforeSuppression}"
					: string.Empty;
				LogPoseTransition(
					$"TRANSITION refresh {previous}→{m_EffectivePose} wanted={m_WantedMode} phase={output.Phase} reason={output.Reason}{conflict}",
					debounce: false);
			}
		}
	}

	/// <summary>
	/// Single policy tick. Called from the existing Update / immediate pose requests only,
	/// never from <see cref="EffectivePoseState"/> reads.
	/// </summary>
	private WeaponEngagementPoseOutput EvaluateEngagementPolicy()
	{
		if (!m_CapabilityCache.IsValid)
			RebuildPoseCapabilityCache();

		EnsureCombatRefs();
		Transform selected = m_TargetSelector != null ? m_TargetSelector.SelectedTarget : null;
		Transform engageable = m_TargetSelector != null ? m_TargetSelector.GetEngageableSelectedTarget() : null;

		bool special = IsSpecialPoseContext();
		bool suppressed = IsEngagementPolicySuppressed();
		if (!suppressed &&
		    !special &&
		    engageable != null &&
		    m_WantedMode.IsManualCombatMode() &&
		    m_WantedMode != WeaponPoseMode.HipFire)
		{
			m_WantedMode = WeaponPoseMode.HipFire;
		}

		bool hasSelected = selected != null;
		bool hasEngageable = engageable != null;
		int targetId = engageable != null
			? engageable.GetEntityId().GetHashCode()
			: hasSelected
				? selected.GetEntityId().GetHashCode()
				: 0;
		float distanceSquared = -1f;
		if (hasEngageable && m_TargetSelector.HasSelectedAimPoint)
		{
			Vector3 toTarget = m_TargetSelector.SelectedAimPointWorld - transform.position;
			distanceSquared = toTarget.sqrMagnitude;
		}

		bool peaceful = m_IsPeacefulNotReady;

		var input = new WeaponEngagementPoseInput
		{
			HasSelectedTarget = hasSelected,
			HasEngageableTarget = hasEngageable,
			TargetId = targetId,
			DistanceSquared = distanceSquared,
			ObservationRequested = m_ObservationRequested,
			Suppressed = suppressed,
			WeaponActionBusy = IsWeaponActionBusy(),
			Peaceful = peaceful,
			SpecialPose = special,
			ManualHoldRequested = m_WantedMode == WeaponPoseMode.LowReady || m_WantedMode == WeaponPoseMode.HighReady,
			ManualPose = ResolveManualPoseForPolicy(),
			CurrentPose = ResolveEffectivePose(),
			EnterHipSquared = m_CapabilityCache.HipFireEnterSquared,
			ExitHipSquared = m_CapabilityCache.HipFireExitSquared,
			AcquireSeconds = WeaponPoseRangeMath.DefaultAcquireSeconds,
			TimeSeconds = Time.time,
		};

		WeaponEngagementPoseOutput output = WeaponEngagementPosePolicy.Evaluate(in input, ref m_EngagementState);
		if (output.ClearObservationRequest)
			m_ObservationRequested = false;
		m_EngagementOutput = output;
		return output;
	}

	private WeaponPoseState ResolvePolicyPose(in WeaponEngagementPoseOutput _output)
	{
		bool prone = m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone;
		return FastMovePoseOverlay.Resolve(
			m_FastMovePolicy.IsActive,
			prone,
			m_IsPeacefulNotReady,
			m_ProximityBlocksReady,
			_output.Pose,
			ResolvePeacefulCarryHoldPose());
	}

	private WeaponPoseState ResolvePeacefulCarryHoldPose()
	{
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		return WeaponPoseState.NotReady;
	}

	private WeaponPoseState ResolveManualPoseForPolicy()
	{
		switch (m_WantedMode)
		{
			case WeaponPoseMode.HighReady:
				return WeaponPoseState.HighReady;
			case WeaponPoseMode.HipFire:
				return WeaponPoseState.HipFire;
			case WeaponPoseMode.LowReady:
				return WeaponPoseState.LowReady;
			case WeaponPoseMode.Aiming:
				return WeaponPoseState.Aiming;
			case WeaponPoseMode.Auto:
			default:
				return WeaponPoseState.HipFire;
		}
	}

	private bool IsEngagementPolicySuppressed()
	{
		if (UnitLifeStateMath.Resolve(m_Health, m_Consciousness) != UnitLifeState.Alive)
			return true;
		if (m_ProximityBlocksReady)
			return true;
		if (m_FastMovePolicy.IsActive)
			return true;
		if (IsFastMoveModeNow())
			return true;
		if (IsWeaponActionBusy())
			return true;
		if (IsWeaponPoseChangeBlockedByBusyAction())
			return true;
		if (m_BusyState != null &&
		    (m_BusyState.HasReason(UnitBusyState.BusyReason.StanceTransition) ||
		     m_BusyState.HasReason(UnitBusyState.BusyReason.ProximityRelax)))
			return true;
		return false;
	}

	private bool IsSpecialPoseContext()
	{
		if (m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
			return true;
		if (m_RocketLauncherFireReadyOverride)
			return true;
		if (m_Equipment != null && m_Equipment.IsOperatingVehicleTurret)
			return true;
		if (m_VehicleMountState != null && m_VehicleMountState.IsMounted)
			return true;
		return false;
	}

	private bool CanUseObservation(out string _reason)
	{
		if (PerformanceIsolation.DisableCombatStack)
		{
			_reason = "perf";
			return false;
		}

		if (UnitLifeStateMath.Resolve(m_Health, m_Consciousness) != UnitLifeState.Alive)
		{
			_reason = "incapacitated";
			return false;
		}

		if (!IsWeaponEquipped() || m_Equipment == null ||
		    m_Equipment.EquippedDefinition == null ||
		    m_Equipment.EquippedDefinition.EquipmentKind != EquipmentKind.Weapon)
		{
			_reason = "noInfantryWeapon";
			return false;
		}

		if (m_Equipment.IsOperatingVehicleTurret)
		{
			_reason = "turret";
			return false;
		}

		if (m_VehicleMountState != null && m_VehicleMountState.IsMounted)
		{
			_reason = "vehicle";
			return false;
		}

		if (m_RocketLauncherFireReadyOverride)
		{
			_reason = "rocket";
			return false;
		}

		if (m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
		{
			_reason = "prone";
			return false;
		}

		if (m_FallenDragController != null && m_FallenDragController.IsDragging)
		{
			_reason = "dragging";
			return false;
		}

		if (m_FiremanCarryController != null && m_FiremanCarryController.IsCarryingFallen)
		{
			_reason = "carrying";
			return false;
		}

		if (m_TargetSelector != null && m_TargetSelector.GetEngageableSelectedTarget() != null)
		{
			_reason = "engageableTarget";
			return false;
		}

		if (m_ProximityBlocksReady)
		{
			_reason = "proximity";
			return false;
		}

		if (IsFastMoveModeNow())
		{
			_reason = "fastMove";
			return false;
		}

		if (IsWeaponActionBusy() || IsWeaponPoseChangeBlockedByBusyAction())
		{
			_reason = "weaponAction";
			return false;
		}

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
				UnitBusyState.BusyReason.DraggingFallen |
				UnitBusyState.BusyReason.ProximityRelax;
			if ((m_BusyState.Reasons & blocked) != 0)
			{
				_reason = "busy=" + (m_BusyState.Reasons & blocked);
				return false;
			}
		}

		_reason = "ok";
		return true;
	}

	private void ResetEngagementState()
	{
		m_EngagementState = default;
		m_EngagementOutput = default;
	}

	private void ApplyPoseModeWanted(WeaponPoseMode _mode, bool _forceWalkIfNeeded, bool _refreshImmediately)
	{
		_mode = ClampModeToCapabilities(_mode);
		if (!IsWeaponEquipped() && !(m_RocketLauncherFireReadyOverride && _mode != WeaponPoseMode.LowReady))
		{
			m_WantedMode = WeaponPoseMode.LowReady;
			m_EffectivePose = WeaponPoseState.LowReady;
			m_IsPeacefulNotReady = false;
			m_PeacefulCarryPose = WeaponPoseState.NotReady;
			m_ObservationRequested = false;
			PushAnimatorPoseParameters();
			return;
		}

		m_IsPeacefulNotReady = false;
		m_PeacefulCarryPose = WeaponPoseState.NotReady;
		m_ObservationRequested = false;

		WeaponPoseState previousPose = m_EffectivePose;
		bool modeChanged = m_WantedMode != _mode;
		m_WantedMode = _mode;

		WeaponEngagementPoseOutput output = EvaluateEngagementPolicy();
		m_EffectivePose = ResolvePolicyPose(in output);
		if (_mode == WeaponPoseMode.Aiming && m_EffectivePose != WeaponPoseState.Aiming)
			m_WantedMode = WeaponPoseMode.HipFire;

		bool poseChanged = previousPose != m_EffectivePose;

		if (m_EffectivePose.CanFireFromPose() && _forceWalkIfNeeded && IsFastMoveModeNow())
		{
			LogPoseTransition(
				$"CONFLICT ForceWalk pose={m_EffectivePose} canFire during run/sprint wanted={_mode} fastLock={m_FastMovePolicy.IsActive} savedWanted={FormatFastSnapshot()}",
				debounce: false);
			ForceWalkMoveModeOnAllLocomotionDrivers();
		}

		if (poseChanged)
		{
			PlayPoseEnterSoundIfNeeded(previousPose, m_EffectivePose);
			NotifyPoseConsumers();
			m_Vision?.NotifyWeaponReadyChanged(m_EffectivePose.CanFireFromPose());
		}

		if (poseChanged || modeChanged)
			MarkAimPresentationDirty();

		if ((modeChanged || poseChanged) && m_PoseLogSilence == 0)
		{
			string conflict = HasPendingReadyRestore
				? $" CONFLICT restore pending fastLock={m_FastMovePolicy.IsActive} savedWanted={FormatFastSnapshot()} turn={m_RestoreReadyAfterTurn} saveWanted={m_ModeBeforeSuppression}"
				: string.Empty;
			LogPoseTransition(
				$"TRANSITION {previousPose}→{m_EffectivePose} wanted={_mode} modeChanged={modeChanged} forceWalk={_forceWalkIfNeeded} phase={output.Phase} reason={output.Reason}{conflict}",
				debounce: false);
		}

		PushAnimatorPoseParameters();

		// The reload layer variant must follow the pose target: the blended animator
		// WeaponReady bool can lag behind the input that started this transition.
		if ((modeChanged || poseChanged) && m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy)
			m_WeaponReloadController.SyncAimReloadClipForWeaponReadyChange(
				m_IsPeacefulNotReady ? false : m_WantedMode != WeaponPoseMode.LowReady);
	}

	private void NotifyPoseConsumers()
	{
		m_EquippedWeaponPose?.OnWeaponReadyStateChanged();
		m_LeftHandIk?.OnWeaponReadyStateChanged();
		if (m_ProximityReady != null)
			m_ProximityReady.NotifyWeaponStateChanged();
	}

	private void MarkAimPresentationDirty()
	{
		UnitWeaponAiming aiming = GetComponentInParent<UnitWeaponAiming>();
		GameObject root = aiming != null ? aiming.gameObject : gameObject;
		UnitPresentationHub hub = root.GetComponent<UnitPresentationHub>();
		if (hub == null)
			hub = UnitPresentationHub.Ensure(root);
		hub?.Mark(PresentationDirtyKind.Aim | PresentationDirtyKind.Weapon);
	}

	private void ApplyVisualRefreshAfterReadyToggle()
	{
		if (ShouldReplayLocomotionCrossfadeAfterReadyChange())
			m_AnimatorWeaponMode.ReplayLocomotionIdleCrossfade();
	}

	private bool ShouldReplayLocomotionCrossfadeAfterReadyChange()
	{
		if (m_Animator == null || m_AnimatorWeaponMode == null)
			return false;
		if (m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine)
			return false;
		if (m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy)
			return false;
		return m_Animator.GetFloat(s_NavSpeed) < 0.055f;
	}

	private void ForceWalkMoveModeOnAllLocomotionDrivers()
	{
		m_ClickToMove?.ForceWalkMoveMode();
		m_LocomotionDriver?.ForceWalkMoveMode();
	}

	private bool IsSprintingNow()
	{
		if (m_ClickToMove != null && m_ClickToMove.IsSprintMoveMode)
			return true;
		if (m_LocomotionDriver != null && m_LocomotionDriver.IsSprintMoveMode)
			return true;
		if (m_ClickToMove == null && m_LocomotionDriver == null && m_Animator != null)
			return m_Animator.GetInteger(s_LocomotionTier) == 2;
		return false;
	}

	private bool IsRunningNow()
	{
		if (m_ClickToMove != null && m_ClickToMove.IsRunMoveMode)
			return true;
		if (m_LocomotionDriver != null && m_LocomotionDriver.IsRunMoveMode)
			return true;
		return false;
	}

	private bool IsFastMoveModeNow() => IsSprintingNow() || IsRunningNow();

	private bool IsWeaponReloadBusy()
	{
		if (m_WeaponReloadController == null)
			m_WeaponReloadController = GetComponent<UnitWeaponReloadController>();
		return m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy;
	}

	private void PushAnimatorPoseParameters()
	{
		bool nextReady = ResolveWeaponReadyParameter();
		int nextStandIdle = ResolveWeaponStandIdleStyle(ResolveStandIdlePoseSource());
		bool standIdleChanged = m_LastPushedStandIdle != nextStandIdle;
		bool wasReady = m_LastPushedWeaponReady;
		m_LastPushedWeaponReady = nextReady;
		m_LastPushedStandIdle = nextStandIdle;

		if (m_Animator == null)
			return;

		m_Animator.SetBool(s_WeaponReady, nextReady);
		m_Animator.SetInteger(s_WeaponStandIdle, nextStandIdle);

		if ((standIdleChanged || wasReady != nextReady) && ShouldReplayBaseLayerForPoseChange())
			m_AnimatorWeaponMode?.ReplayLocomotionIdleCrossfade();
	}

	private bool ShouldReplayBaseLayerForPoseChange()
	{
		if (m_Animator == null)
			return false;
		if (m_MagazineLoadingController != null && m_MagazineLoadingController.IsLoadingMagazine)
			return false;
		if (m_WeaponReloadController != null && m_WeaponReloadController.IsReloadBusy)
			return false;
		return true;
	}

	private WeaponPoseState ResolveStandIdlePoseSource()
	{
		if (m_EquippedWeaponPose != null)
			return m_EquippedWeaponPose.GetEffectivePoseForIk();

		return ResolveEffectivePose();
	}

	private static int ResolveWeaponStandIdleStyle(WeaponPoseState _pose) =>
		UnitPoseResolver.ResolveWeaponStandIdleStyle(_pose);

	private void PushWeaponReadyParameter() => PushAnimatorPoseParameters();

	private bool ResolveWeaponReadyParameter()
	{
		bool allow = IsWeaponEquipped() || m_RocketLauncherFireReadyOverride;
		if (!allow)
			return false;
		if (m_FastMovePolicy.IsActive)
			return false;
		if (m_Animator != null && m_Animator.GetInteger(s_Stance) == (int)LocomotionStance.Prone)
			return true;
		WeaponPoseState pose = ShouldWeaponReadyFollowEffectivePose()
			? ResolveEffectivePose()
			: ResolveStandIdlePoseSource();

		if (IsSprintingNow())
			return pose.CanFireFromPose();

		if (!IsStandingIdleNow() &&
		    (pose == WeaponPoseState.LowReady || pose == WeaponPoseState.HighReady))
			return true;

		return pose.IsArmedCombatPose();
	}

	/// <summary>
	/// Run/sprint (and pending restore) must switch locomotion clips with the gameplay pose.
	/// Standing E-cycle must not: HighReady is !CanFire, and flipping WeaponReady at blend start
	/// CrossFades Aim_Point → RelaxedIdle while IK still interpolates the authored slot.
	/// </summary>
	private bool ShouldWeaponReadyFollowEffectivePose() =>
		HasPendingReadyRestore || !IsStandingIdleNow();

	private void ArmReadyTransitionAudioBaseline()
	{
		m_LastPushedWeaponReady = ResolveWeaponReadyParameter();
		m_LastAudioPose = m_EffectivePose;
		m_ReadyTransitionAudioArmed = true;
	}

	private void PlayPoseEnterSoundIfNeeded(WeaponPoseState _from, WeaponPoseState _to)
	{
		if (!m_ReadyTransitionAudioArmed || _from == _to)
			return;
		m_LastAudioPose = _to;
		if (IsSilentCombatPoseBlend(_from, _to))
			return;
		AudioClip clip = m_EnterLowReadyClip;
		if (clip == null || m_ReadyTransitionVolume <= 0f)
			return;
		UnitNonFireAudioUtility.PlayAtPoint(
			clip,
			transform.position,
			m_ReadyTransitionVolume,
			m_ReadyTransitionSpatialMaxDistance);
	}

	private static bool IsSilentCombatPoseBlend(WeaponPoseState _from, WeaponPoseState _to)
	{
		if (_from == _to)
			return true;
		if (_from.IsPeacefulCarryPose() && _to.IsPeacefulCarryPose())
			return true;
		return (_from == WeaponPoseState.Aiming && _to == WeaponPoseState.HipFire)
			|| (_from == WeaponPoseState.HipFire && _to == WeaponPoseState.Aiming);
	}

	private bool ShouldLogPoseTransitions()
	{
		if (!m_LogPoseTransitions)
			return false;
		if (m_RtsMember == null)
			m_RtsMember = GetComponent<RtsUnitMember>();
		return m_RtsMember == null || m_RtsMember.IsSelected;
	}

	private void LogPoseTransition(string _message, bool debounce, string debounceKey = null)
	{
		if (!ShouldLogPoseTransitions())
			return;
		if (debounce)
		{
			string key = debounceKey ?? _message;
			if (m_LastPoseLogKey == key)
				return;
			m_LastPoseLogKey = key;
		}

		Debug.Log($"[PoseRun] {name} {_message} | {FormatBarrelPitch()} ik={FormatIkPose()}", this);
		DrawBarrelDebugRay(1.2f);
	}

	private string FormatIkPose()
	{
		if (m_EquippedWeaponPose == null)
			return "none";
		return $"{m_EquippedWeaponPose.CurrentPose}→{m_EquippedWeaponPose.TargetPose} blend={m_EquippedWeaponPose.IsPoseBlendAnimating}";
	}

	private string FormatLocomotionBits()
	{
		int tier = m_Animator != null ? m_Animator.GetInteger(s_LocomotionTier) : -1;
		float nav = m_Animator != null ? m_Animator.GetFloat(s_NavSpeed) : -1f;
		bool weaponReady = m_Animator != null && m_Animator.GetBool(s_WeaponReady);
		return $"tier={tier} nav={nav:F2} animReady={weaponReady} clickRun={IsRunningNow()} clickSprint={IsSprintingNow()} proximity={m_ProximityBlocksReady}";
	}

	private string FormatBarrelPitch()
	{
		if (!TryGetBarrelPitch(out _, out float pitchDeg, out string dir))
			return "barrel=none";
		return $"луч {dir} pitch={pitchDeg:F1}°";
	}

	private void DrawBarrelDebugRay(float _durationSeconds)
	{
		if (!TryGetBarrelPitch(out Transform barrel, out _, out string dir))
			return;
		Color color = dir == "ВВЕРХ"
			? new Color(1f, 0.45f, 0.1f)
			: dir == "ВНИЗ"
				? new Color(0.25f, 1f, 0.3f)
				: Color.cyan;
		Debug.DrawRay(barrel.position, barrel.forward * 5f, color, _durationSeconds, false);
	}

	private bool TryGetBarrelPitch(out Transform _barrel, out float _pitchDeg, out string _dir)
	{
		_barrel = null;
		_pitchDeg = 0f;
		_dir = "none";
		EquippedWeapon weapon = m_Equipment != null ? m_Equipment.EquippedWeapon : null;
		if (weapon != null)
			_barrel = weapon.FireOriginTransform != null ? weapon.FireOriginTransform : weapon.BarrelTransform;
		if (_barrel == null)
			return false;

		Vector3 fwd = _barrel.forward;
		float horiz = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
		_pitchDeg = Mathf.Atan2(fwd.y, Mathf.Max(horiz, 0.0001f)) * Mathf.Rad2Deg;
		_dir = _pitchDeg > c_BarrelPitchLevelDeadzoneDeg
			? "ВВЕРХ"
			: _pitchDeg < -c_BarrelPitchLevelDeadzoneDeg
				? "ВНИЗ"
				: "ГОРИЗОНТ";
		return true;
	}
	#endregion
}
