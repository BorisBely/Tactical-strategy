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
	public bool Seated;
	public bool UseLocomotion;
	public LocomotionWeaponMode WeaponMode;
	public LocomotionStance Stance;
	public string SubStateMachine;
	public string Leaf;
	public string QualifiedPath;
	#endregion
}

/// <summary>
/// Pure unit presentation pose resolver:
/// weapon equipment + stance + seat state + ready pose -> base-layer branch/leaf.
/// Scenes configure unit data (loadout, StartReady); they never write animator pose directly.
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
		var decision = new UnitBasePoseDecision
		{
			WeaponMode = _input.WeaponMode,
			Stance = _input.Stance,
			Seated = _input.Seated
		};

		if (_input.Seated)
			return decision;

		decision.BaseLayerActive = true;
		if (_input.Moving)
		{
			decision.UseLocomotion = true;
			ResolveLocomotion(in _input, out decision.SubStateMachine, out decision.Leaf);
		}
		else
		{
			ResolveIdle(in _input, out decision.SubStateMachine, out decision.Leaf);
		}

		decision.QualifiedPath =
			$"{UnitAnimatorWeaponMode.BaseLayerAnimatorName}.{decision.SubStateMachine}.{decision.Leaf}";
		return decision;
	}
	#endregion

	#region Private Methods
	private static bool IsRifleBranch(LocomotionWeaponMode _mode) =>
		_mode == LocomotionWeaponMode.Rifle || _mode == LocomotionWeaponMode.Pistol;

	private static void ResolveIdle(in UnitBasePoseInput _input, out string _subStateMachine, out string _leaf)
	{
		if (IsRifleBranch(_input.WeaponMode))
		{
			_leaf = _input.Stance switch
			{
				LocomotionStance.Crouch => _input.UseAimStandIdle
					? StateRifleCrouchIdleReady
					: StateRifleCrouchIdle,
				LocomotionStance.Prone => _input.UseAimStandIdle
					? StateStandAimIdle
					: StateStandRelaxedIdle,
				_ => _input.UseAimStandIdle
					? StateStandAimIdle
					: StateStandRelaxedIdle
			};
			_subStateMachine = _leaf.StartsWith("RifleCrouch_", System.StringComparison.Ordinal)
				? UnitAnimatorWeaponMode.SubStateMachineRifleCrouch
				: UnitAnimatorWeaponMode.SubStateMachineRifleStanding;
			return;
		}

		_subStateMachine = UnitAnimatorWeaponMode.SubStateMachineUnarmed;
		_leaf = _input.Stance == LocomotionStance.Crouch ? StateCrouchIdle : StateStandRelaxedIdle;
	}

	private static void ResolveLocomotion(in UnitBasePoseInput _input, out string _subStateMachine, out string _leaf)
	{
		if (IsRifleBranch(_input.WeaponMode))
		{
			bool fireReady = _input.WeaponReady;
			bool aimHold = _input.UseAimStandIdle || fireReady;
			if (_input.Stance == LocomotionStance.Crouch)
			{
				_subStateMachine = UnitAnimatorWeaponMode.SubStateMachineRifleCrouch;
				_leaf = aimHold ? StateRifleCrouchMove : StateCrouchWalkFLoop;
				return;
			}

			if (_input.Stance == LocomotionStance.Prone)
			{
				_subStateMachine = UnitAnimatorWeaponMode.SubStateMachineRifleCrouch;
				_leaf = StateRifleCrouchMove;
				return;
			}

			_subStateMachine = UnitAnimatorWeaponMode.SubStateMachineRifleStanding;
			if (_input.LocomotionTier == (int)UnitClickToMove.MoveTier.Sprint && !fireReady)
				_leaf = StateSprintFLoop;
			else if (aimHold)
				_leaf = _input.LocomotionTier == (int)UnitClickToMove.MoveTier.Run
					? StateJogAimFLoop
					: StateWalkAimFLoop;
			else
				_leaf = _input.LocomotionTier switch
				{
					(int)UnitClickToMove.MoveTier.Run => StateRunFLoop,
					(int)UnitClickToMove.MoveTier.Sprint => StateSprintFLoop,
					_ => StateWalkFLoop
				};
			return;
		}

		_subStateMachine = UnitAnimatorWeaponMode.SubStateMachineUnarmed;
		_leaf = _input.Stance == LocomotionStance.Crouch
			? StateCrouchLocomotion
			: StateStandLocomotion;
	}
	#endregion
}
