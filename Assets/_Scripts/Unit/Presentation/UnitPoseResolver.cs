using UnityEngine;

public struct UnitBasePoseInput
{
	#region Public Fields
	public LocomotionWeaponMode WeaponMode;
	public LocomotionStance Stance;
	public bool Seated;
	public bool UseAimStandIdle;
	public bool WeaponReady;
	public bool Moving;
	public int LocomotionTier;
	#endregion
}

public struct UnitBasePoseDecision
{
	#region Public Fields
	public bool BaseLayerActive;
	public bool UseLocomotion;
	public string SubStateMachine;
	public string Leaf;
	public string QualifiedPath;
	public int QualifiedPathHash;
	public int LeafHash;
	#endregion
}

/// <summary>
/// Pure unit presentation pose resolver:
/// weapon equipment + stance + seat state + ready pose -> base-layer branch/leaf.
/// Scenes configure unit data (loadout, StartReady); they never write animator pose directly.
/// Routes are precomputed (strings + hashes), so repeated resolves do not allocate.
/// </summary>
public static class UnitPoseResolver
{
	#region Constants
	public const string StateStandAimIdle = "Stand_Aim_Idle";
	public const string StateStandRelaxedIdle = "Stand_Relaxed_Idle";
	public const string StateStandLocomotion = "Stand_Locomotion";
	public const string StateCrouchIdle = "Crouch_Idle";
	public const string StateCrouchLocomotion = "Crouch_Locomotion";
	public const string StateRifleCrouchIdle = "RifleCrouch_Idle";
	public const string StateRifleCrouchIdleReady = "RifleCrouch_Idle_Ready";
	public const string StateRifleCrouchMove = "RifleCrouch_Move";
	public const string StateCrouchWalkFLoop = "CrouchWalk_F_Loop";
	public const string StateWalkFLoop = "Walk_F_Loop";
	public const string StateRunFLoop = "Run_F_Loop";
	public const string StateSprintFLoop = "Sprint_F_Loop";
	public const string StateWalkAimFLoop = "Walk_Aim_F_Loop";
	public const string StateJogAimFLoop = "Jog_Aim_F_Loop";

	private const string c_BaseLayerPrefix = UnitAnimatorWeaponMode.BaseLayerAnimatorName + ".";
	private const string c_UnarmedPrefix = c_BaseLayerPrefix + UnitAnimatorWeaponMode.SubStateMachineUnarmed + ".";
	private const string c_RifleStandingPrefix = c_BaseLayerPrefix + UnitAnimatorWeaponMode.SubStateMachineRifleStanding + ".";
	private const string c_RifleCrouchPrefix = c_BaseLayerPrefix + UnitAnimatorWeaponMode.SubStateMachineRifleCrouch + ".";
	#endregion

	#region Static Fields
	private static readonly PoseRoute s_UnarmedStandRelaxedIdle =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineUnarmed, StateStandRelaxedIdle, c_UnarmedPrefix + StateStandRelaxedIdle);
	private static readonly PoseRoute s_UnarmedCrouchIdle =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineUnarmed, StateCrouchIdle, c_UnarmedPrefix + StateCrouchIdle);
	private static readonly PoseRoute s_UnarmedStandLocomotion =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineUnarmed, StateStandLocomotion, c_UnarmedPrefix + StateStandLocomotion);
	private static readonly PoseRoute s_UnarmedCrouchLocomotion =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineUnarmed, StateCrouchLocomotion, c_UnarmedPrefix + StateCrouchLocomotion);

	private static readonly PoseRoute s_RifleStandingAimIdle =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateStandAimIdle, c_RifleStandingPrefix + StateStandAimIdle);
	private static readonly PoseRoute s_RifleStandingRelaxedIdle =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateStandRelaxedIdle, c_RifleStandingPrefix + StateStandRelaxedIdle);
	private static readonly PoseRoute s_RifleStandingWalkFLoop =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateWalkFLoop, c_RifleStandingPrefix + StateWalkFLoop);
	private static readonly PoseRoute s_RifleStandingRunFLoop =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateRunFLoop, c_RifleStandingPrefix + StateRunFLoop);
	private static readonly PoseRoute s_RifleStandingSprintFLoop =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateSprintFLoop, c_RifleStandingPrefix + StateSprintFLoop);
	private static readonly PoseRoute s_RifleStandingWalkAimFLoop =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateWalkAimFLoop, c_RifleStandingPrefix + StateWalkAimFLoop);
	private static readonly PoseRoute s_RifleStandingJogAimFLoop =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleStanding, StateJogAimFLoop, c_RifleStandingPrefix + StateJogAimFLoop);

	private static readonly PoseRoute s_RifleCrouchIdle =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, StateRifleCrouchIdle, c_RifleCrouchPrefix + StateRifleCrouchIdle);
	private static readonly PoseRoute s_RifleCrouchIdleReady =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, StateRifleCrouchIdleReady, c_RifleCrouchPrefix + StateRifleCrouchIdleReady);
	private static readonly PoseRoute s_RifleCrouchMove =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, StateRifleCrouchMove, c_RifleCrouchPrefix + StateRifleCrouchMove);
	private static readonly PoseRoute s_RifleCrouchCrouchWalk =
		new PoseRoute(UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, StateCrouchWalkFLoop, c_RifleCrouchPrefix + StateCrouchWalkFLoop);
	#endregion

	#region Public Methods
	public static LocomotionWeaponMode ResolveWeaponMode(ItemDefinition _equipped)
	{
		if (_equipped == null || !_equipped.IsEquipment)
			return LocomotionWeaponMode.Unarmed;

		if (_equipped.EquipmentKind != EquipmentKind.Weapon)
			return LocomotionWeaponMode.Unarmed;

		return _equipped.WeaponType == WeaponType.Secondary
			? LocomotionWeaponMode.Pistol
			: LocomotionWeaponMode.Rifle;
	}

	public static int ResolveWeaponModeValue(ItemDefinition _equipped) =>
		(int)ResolveWeaponMode(_equipped);

	public static WeaponPoseState ResolveSpawnPose(bool _startReady, bool _hasWeapon)
	{
		if (!_hasWeapon)
			return WeaponPoseState.NotReady;

		return _startReady ? WeaponPoseState.HipFire : WeaponPoseState.NotReady;
	}

	public static int ResolveWeaponStandIdleStyle(WeaponPoseState _pose) =>
		_pose.UsesRelaxedStandIdle()
			? (int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.RelaxedIdle
			: (int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.AimIdle;

	public static bool ShowsWeaponHold(WeaponPoseState _pose, bool _seated) =>
		!_seated && !_pose.IsPeacefulCarryPose();

	public static long ComputeBasePoseKey(in UnitBasePoseInput _input)
	{
		long key = (long)(int)_input.WeaponMode;
		key |= (long)(int)_input.Stance << 4;
		key |= (long)(_input.Seated ? 1 : 0) << 8;
		key |= (long)(_input.UseAimStandIdle ? 1 : 0) << 9;
		key |= (long)(_input.WeaponReady ? 1 : 0) << 10;
		key |= (long)(_input.Moving ? 1 : 0) << 11;
		key |= (long)(_input.LocomotionTier & 0xFF) << 12;
		return key;
	}

	public static bool IsSeatedAnimatorState(Animator _animator)
	{
		if (_animator == null)
			return false;

		return _animator.GetBool(UnitVehicleSeatPoseController.ParamIsVehicleDriving)
		       || _animator.GetBool(UnitVehicleSeatPoseController.ParamIsVehicleGunner)
		       || _animator.GetBool(UnitStabilizedUnconsciousPoseController.ParamIsStabilizedSleeping);
	}

	public static UnitBasePoseDecision ResolveBasePose(in UnitBasePoseInput _input)
	{
		var decision = new UnitBasePoseDecision();
		if (_input.Seated)
			return decision;

		decision.BaseLayerActive = true;
		decision.UseLocomotion = _input.Moving;
		PoseRoute route = _input.Moving
			? ResolveLocomotionRoute(in _input)
			: ResolveIdleRoute(in _input);
		decision.SubStateMachine = route.SubStateMachine;
		decision.Leaf = route.Leaf;
		decision.QualifiedPath = route.QualifiedPath;
		decision.QualifiedPathHash = route.QualifiedPathHash;
		decision.LeafHash = route.LeafHash;
		return decision;
	}
	#endregion

	#region Private Methods
	private static bool IsRifleBranch(LocomotionWeaponMode _mode) =>
		_mode == LocomotionWeaponMode.Rifle || _mode == LocomotionWeaponMode.Pistol;

	private static PoseRoute ResolveIdleRoute(in UnitBasePoseInput _input)
	{
		if (IsRifleBranch(_input.WeaponMode))
		{
			if (_input.Stance == LocomotionStance.Crouch)
				return _input.UseAimStandIdle ? s_RifleCrouchIdleReady : s_RifleCrouchIdle;

			return _input.UseAimStandIdle ? s_RifleStandingAimIdle : s_RifleStandingRelaxedIdle;
		}

		return _input.Stance == LocomotionStance.Crouch ? s_UnarmedCrouchIdle : s_UnarmedStandRelaxedIdle;
	}

	private static PoseRoute ResolveLocomotionRoute(in UnitBasePoseInput _input)
	{
		if (IsRifleBranch(_input.WeaponMode))
		{
			bool fireReady = _input.WeaponReady;
			bool aimHold = _input.UseAimStandIdle || fireReady;
			if (_input.Stance == LocomotionStance.Crouch)
				return aimHold ? s_RifleCrouchMove : s_RifleCrouchCrouchWalk;

			if (_input.Stance == LocomotionStance.Prone)
				return s_RifleCrouchMove;

			if (_input.LocomotionTier == (int)UnitClickToMove.MoveTier.Sprint && !fireReady)
				return s_RifleStandingSprintFLoop;

			if (aimHold)
				return _input.LocomotionTier == (int)UnitClickToMove.MoveTier.Run
					? s_RifleStandingJogAimFLoop
					: s_RifleStandingWalkAimFLoop;

			switch (_input.LocomotionTier)
			{
				case (int)UnitClickToMove.MoveTier.Run:
					return s_RifleStandingRunFLoop;
				case (int)UnitClickToMove.MoveTier.Sprint:
					return s_RifleStandingSprintFLoop;
				default:
					return s_RifleStandingWalkFLoop;
			}
		}

		return _input.Stance == LocomotionStance.Crouch ? s_UnarmedCrouchLocomotion : s_UnarmedStandLocomotion;
	}
	#endregion

	#region Private Types
	private readonly struct PoseRoute
	{
		#region Public Fields
		public readonly string SubStateMachine;
		public readonly string Leaf;
		public readonly string QualifiedPath;
		public readonly int LeafHash;
		public readonly int QualifiedPathHash;
		#endregion

		public PoseRoute(string _subStateMachine, string _leaf, string _qualifiedPath)
		{
			SubStateMachine = _subStateMachine;
			Leaf = _leaf;
			QualifiedPath = _qualifiedPath;
			LeafHash = Animator.StringToHash(_leaf);
			QualifiedPathHash = Animator.StringToHash(_qualifiedPath);
		}
	}
	#endregion
}
