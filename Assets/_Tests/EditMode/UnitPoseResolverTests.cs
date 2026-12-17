using NUnit.Framework;

public sealed class UnitPoseResolverTests
{
	#region Spawn Pose
	[TestCase(false, false, WeaponPoseState.NotReady)]
	[TestCase(true, false, WeaponPoseState.NotReady)]
	[TestCase(false, true, WeaponPoseState.NotReady)]
	[TestCase(true, true, WeaponPoseState.HipFire)]
	public void ResolveSpawnPose_DependsOnWeaponAndStartReady(
		bool _startReady,
		bool _hasWeapon,
		WeaponPoseState _expected)
	{
		Assert.That(UnitPoseResolver.ResolveSpawnPose(_startReady, _hasWeapon), Is.EqualTo(_expected));
	}
	#endregion

	#region Base Pose Matrix
	[Test]
	public void UnarmedStandingIdle_UsesUnarmedBranch()
	{
		UnitBasePoseDecision decision = Resolve(
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Unarmed, Stance = LocomotionStance.Standing });

		Assert.That(decision.BaseLayerActive, Is.True);
		Assert.That(decision.QualifiedPath, Is.EqualTo("Base Layer.Locomotion_Unarmed.Stand_Relaxed_Idle"));
	}

	[Test]
	public void UnarmedCrouchIdle_UsesCrouchIdle()
	{
		UnitBasePoseDecision decision = Resolve(
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Unarmed, Stance = LocomotionStance.Crouch });

		Assert.That(decision.SubStateMachine, Is.EqualTo(UnitAnimatorWeaponMode.SubStateMachineUnarmed));
		Assert.That(decision.Leaf, Is.EqualTo(UnitPoseResolver.StateCrouchIdle));
	}

	[TestCase(LocomotionWeaponMode.Unarmed, LocomotionStance.Standing, UnitAnimatorWeaponMode.SubStateMachineUnarmed, UnitPoseResolver.StateStandLocomotion)]
	[TestCase(LocomotionWeaponMode.Unarmed, LocomotionStance.Crouch, UnitAnimatorWeaponMode.SubStateMachineUnarmed, UnitPoseResolver.StateCrouchLocomotion)]
	[TestCase(LocomotionWeaponMode.Rifle, LocomotionStance.Standing, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, UnitPoseResolver.StateWalkFLoop)]
	[TestCase(LocomotionWeaponMode.Rifle, LocomotionStance.Crouch, UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, UnitPoseResolver.StateCrouchWalkFLoop)]
	[TestCase(LocomotionWeaponMode.Rifle, LocomotionStance.Prone, UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, UnitPoseResolver.StateRifleCrouchMove)]
	public void Moving_SelectsLocomotionLeaf(
		LocomotionWeaponMode _mode,
		LocomotionStance _stance,
		string _expectedSubMachine,
		string _expectedLeaf)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = _mode,
			Stance = _stance,
			Moving = true,
			LocomotionTier = (int)UnitClickToMove.MoveTier.Walk
		});

		Assert.That(decision.UseLocomotion, Is.True);
		Assert.That(decision.SubStateMachine, Is.EqualTo(_expectedSubMachine));
		Assert.That(decision.Leaf, Is.EqualTo(_expectedLeaf));
	}

	[TestCase(LocomotionWeaponMode.Rifle, false, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, "Rifle_Standing.Stand_Relaxed_Idle")]
	[TestCase(LocomotionWeaponMode.Pistol, false, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, "Rifle_Standing.Stand_Relaxed_Idle")]
	[TestCase(LocomotionWeaponMode.Rifle, true, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, "Rifle_Standing.Stand_Aim_Idle")]
	[TestCase(LocomotionWeaponMode.Pistol, true, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, "Rifle_Standing.Stand_Aim_Idle")]
	public void ArmedStandingIdle_UsesWeaponBranch_NotUnarmed(
		LocomotionWeaponMode _mode,
		bool _useAimStandIdle,
		string _expectedSubMachine,
		string _expectedQualifiedSuffix)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = _mode,
			Stance = LocomotionStance.Standing,
			UseAimStandIdle = _useAimStandIdle
		});

		Assert.That(decision.BaseLayerActive, Is.True);
		Assert.That(decision.SubStateMachine, Is.EqualTo(_expectedSubMachine));
		Assert.That(decision.QualifiedPath, Is.EqualTo("Base Layer." + _expectedQualifiedSuffix));
	}

	[Test]
	public void ArmedCrouchIdle_SwitchesRelaxedAndAimIdle()
	{
		UnitBasePoseDecision relaxed = Resolve(new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = LocomotionStance.Crouch,
			UseAimStandIdle = false
		});
		UnitBasePoseDecision aim = Resolve(new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = LocomotionStance.Crouch,
			UseAimStandIdle = true
		});

		Assert.That(relaxed.QualifiedPath, Is.EqualTo("Base Layer.Rifle_Crouch.RifleCrouch_Idle"));
		Assert.That(aim.QualifiedPath, Is.EqualTo("Base Layer.Rifle_Crouch.RifleCrouch_Idle_Ready"));
	}

	[TestCase(UnitClickToMove.MoveTier.Run, false, UnitPoseResolver.StateRunFLoop)]
	[TestCase(UnitClickToMove.MoveTier.Sprint, false, UnitPoseResolver.StateSprintFLoop)]
	[TestCase(UnitClickToMove.MoveTier.Walk, true, UnitPoseResolver.StateWalkAimFLoop)]
	[TestCase(UnitClickToMove.MoveTier.Run, true, UnitPoseResolver.StateJogAimFLoop)]
	public void ArmedStandingLocomotion_SelectsTierAndAimMode(
		UnitClickToMove.MoveTier _tier,
		bool _useAimStandIdle,
		string _expectedLeaf)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = LocomotionStance.Standing,
			Moving = true,
			UseAimStandIdle = _useAimStandIdle,
			LocomotionTier = (int)_tier
		});

		Assert.That(decision.Leaf, Is.EqualTo(_expectedLeaf));
	}

	[Test]
	public void Seated_DisablesBaseLayerBranch_AndWeaponHold()
	{
		var input = new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = LocomotionStance.Standing,
			Seated = true,
			UseAimStandIdle = true,
			WeaponReady = true
		};

		UnitBasePoseDecision decision = Resolve(input);
		Assert.That(decision.BaseLayerActive, Is.False);
		Assert.That(decision.QualifiedPath, Is.Null);
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.HipFire, true), Is.False);
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.HipFire, false), Is.True);
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.NotReady, false), Is.False);
	}

	[Test]
	public void ResolveWeaponStandIdleStyle_NotReadyIsRelaxed_CombatIsAim()
	{
		Assert.That(
			UnitPoseResolver.ResolveWeaponStandIdleStyle(WeaponPoseState.NotReady),
			Is.EqualTo((int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.RelaxedIdle));
		Assert.That(
			UnitPoseResolver.ResolveWeaponStandIdleStyle(WeaponPoseState.LowReady),
			Is.EqualTo((int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.AimIdle));
		Assert.That(
			UnitPoseResolver.ResolveWeaponStandIdleStyle(WeaponPoseState.HipFire),
			Is.EqualTo((int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.AimIdle));
	}

	[Test]
	public void BasePoseKey_ChangesWithEveryInput()
	{
		var baseline = new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = LocomotionStance.Standing,
			Seated = false,
			UseAimStandIdle = false,
			WeaponReady = false,
			Moving = false,
			LocomotionTier = (int)UnitClickToMove.MoveTier.Walk
		};
		long baseKey = UnitPoseResolver.ComputeBasePoseKey(in baseline);

		var variations = new[]
		{
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Unarmed, Stance = baseline.Stance, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = baseline.WeaponReady, Moving = baseline.Moving, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = LocomotionStance.Crouch, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = baseline.WeaponReady, Moving = baseline.Moving, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = baseline.Stance, Seated = true, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = baseline.WeaponReady, Moving = baseline.Moving, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = baseline.Stance, UseAimStandIdle = true, WeaponReady = baseline.WeaponReady, Moving = baseline.Moving, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = baseline.Stance, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = true, Moving = baseline.Moving, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = baseline.Stance, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = baseline.WeaponReady, Moving = true, LocomotionTier = baseline.LocomotionTier },
			new UnitBasePoseInput { WeaponMode = baseline.WeaponMode, Stance = baseline.Stance, UseAimStandIdle = baseline.UseAimStandIdle, WeaponReady = baseline.WeaponReady, Moving = baseline.Moving, LocomotionTier = (int)UnitClickToMove.MoveTier.Run }
		};

		for (int i = 0; i < variations.Length; i++)
		{
			UnitBasePoseInput input = variations[i];
			Assert.That(UnitPoseResolver.ComputeBasePoseKey(in input), Is.Not.EqualTo(baseKey), $"variation {i}");
		}
	}
	#endregion

	#region Helpers
	private static UnitBasePoseDecision Resolve(UnitBasePoseInput _input)
	{
		return UnitPoseResolver.ResolveBasePose(in _input);
	}
	#endregion
}
