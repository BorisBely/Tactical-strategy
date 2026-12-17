using System.Reflection;
using NUnit.Framework;
using UnityEngine;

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

	#region Weapon Mode
	[Test]
	public void ResolveWeaponMode_MapsEquipmentAndWeaponType()
	{
		ItemDefinition general = MakeItem(ItemCategory.General, EquipmentKind.Weapon, WeaponType.Primary);
		ItemDefinition helmet = MakeItem(ItemCategory.Equipment, EquipmentKind.Helmet, WeaponType.Primary);
		ItemDefinition rifle = MakeItem(ItemCategory.Equipment, EquipmentKind.Weapon, WeaponType.Primary);
		ItemDefinition pistol = MakeItem(ItemCategory.Equipment, EquipmentKind.Weapon, WeaponType.Secondary);
		ItemDefinition turret = MakeItem(ItemCategory.Equipment, EquipmentKind.TurretWeapon, WeaponType.Primary);
		try
		{
			Assert.That(UnitPoseResolver.ResolveWeaponMode(null), Is.EqualTo(LocomotionWeaponMode.Unarmed));
			Assert.That(UnitPoseResolver.ResolveWeaponMode(general), Is.EqualTo(LocomotionWeaponMode.Unarmed));
			Assert.That(UnitPoseResolver.ResolveWeaponMode(helmet), Is.EqualTo(LocomotionWeaponMode.Unarmed));
			Assert.That(UnitPoseResolver.ResolveWeaponMode(turret), Is.EqualTo(LocomotionWeaponMode.Unarmed));
			Assert.That(UnitPoseResolver.ResolveWeaponMode(rifle), Is.EqualTo(LocomotionWeaponMode.Rifle));
			Assert.That(UnitPoseResolver.ResolveWeaponMode(pistol), Is.EqualTo(LocomotionWeaponMode.Pistol));
			Assert.That(UnitPoseResolver.ResolveWeaponModeValue(pistol),
				Is.EqualTo((int)LocomotionWeaponMode.Pistol));
		}
		finally
		{
			Object.DestroyImmediate(general);
			Object.DestroyImmediate(helmet);
			Object.DestroyImmediate(rifle);
			Object.DestroyImmediate(pistol);
			Object.DestroyImmediate(turret);
		}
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
		Assert.That(decision.UseLocomotion, Is.False);
		Assert.That(decision.SubStateMachine, Is.Null);
		Assert.That(decision.Leaf, Is.Null);
		Assert.That(decision.QualifiedPath, Is.Null);
		Assert.That(decision.QualifiedPathHash, Is.EqualTo(0));
		Assert.That(decision.LeafHash, Is.EqualTo(0));
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.HipFire, true), Is.False);
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.HipFire, false), Is.True);
		Assert.That(UnitPoseResolver.ShowsWeaponHold(WeaponPoseState.NotReady, false), Is.False);
	}

	[TestCase(WeaponPoseState.NotReady, false, false)]
	[TestCase(WeaponPoseState.NotReady, true, false)]
	[TestCase(WeaponPoseState.LowReady, false, true)]
	[TestCase(WeaponPoseState.HighReady, false, true)]
	[TestCase(WeaponPoseState.Aiming, false, true)]
	[TestCase(WeaponPoseState.HipFire, false, true)]
	[TestCase(WeaponPoseState.HipFire, true, false)]
	public void ShowsWeaponHold_DependsOnPoseAndSeat(
		WeaponPoseState _pose,
		bool _seated,
		bool _expected)
	{
		Assert.That(UnitPoseResolver.ShowsWeaponHold(_pose, _seated), Is.EqualTo(_expected));
	}

	[TestCase(LocomotionWeaponMode.Unarmed, false, UnitAnimatorWeaponMode.SubStateMachineUnarmed, UnitPoseResolver.StateStandRelaxedIdle)]
	[TestCase(LocomotionWeaponMode.Unarmed, true, UnitAnimatorWeaponMode.SubStateMachineUnarmed, UnitPoseResolver.StateStandRelaxedIdle)]
	[TestCase(LocomotionWeaponMode.Rifle, false, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, UnitPoseResolver.StateStandRelaxedIdle)]
	[TestCase(LocomotionWeaponMode.Rifle, true, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, UnitPoseResolver.StateStandAimIdle)]
	[TestCase(LocomotionWeaponMode.Pistol, false, UnitAnimatorWeaponMode.SubStateMachineRifleStanding, UnitPoseResolver.StateStandRelaxedIdle)]
	public void ProneIdle_UsesStandingIdleRoute(
		LocomotionWeaponMode _mode,
		bool _useAimStandIdle,
		string _expectedSubMachine,
		string _expectedLeaf)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = _mode,
			Stance = LocomotionStance.Prone,
			UseAimStandIdle = _useAimStandIdle
		});

		Assert.That(decision.BaseLayerActive, Is.True);
		Assert.That(decision.UseLocomotion, Is.False);
		Assert.That(decision.SubStateMachine, Is.EqualTo(_expectedSubMachine));
		Assert.That(decision.Leaf, Is.EqualTo(_expectedLeaf));
	}

	[TestCase(LocomotionWeaponMode.Unarmed, UnitAnimatorWeaponMode.SubStateMachineUnarmed, UnitPoseResolver.StateStandLocomotion)]
	[TestCase(LocomotionWeaponMode.Rifle, UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, UnitPoseResolver.StateRifleCrouchMove)]
	[TestCase(LocomotionWeaponMode.Pistol, UnitAnimatorWeaponMode.SubStateMachineRifleCrouch, UnitPoseResolver.StateRifleCrouchMove)]
	public void ProneLocomotion_UsesExpectedRoute(
		LocomotionWeaponMode _mode,
		string _expectedSubMachine,
		string _expectedLeaf)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = _mode,
			Stance = LocomotionStance.Prone,
			Moving = true,
			LocomotionTier = (int)UnitClickToMove.MoveTier.Walk
		});

		Assert.That(decision.UseLocomotion, Is.True);
		Assert.That(decision.SubStateMachine, Is.EqualTo(_expectedSubMachine));
		Assert.That(decision.Leaf, Is.EqualTo(_expectedLeaf));
	}

	[TestCase(LocomotionStance.Standing, UnitClickToMove.MoveTier.Walk, true, false, UnitPoseResolver.StateWalkAimFLoop)]
	[TestCase(LocomotionStance.Standing, UnitClickToMove.MoveTier.Run, true, false, UnitPoseResolver.StateJogAimFLoop)]
	[TestCase(LocomotionStance.Standing, UnitClickToMove.MoveTier.Sprint, true, false, UnitPoseResolver.StateWalkAimFLoop)]
	[TestCase(LocomotionStance.Standing, UnitClickToMove.MoveTier.Sprint, false, true, UnitPoseResolver.StateSprintFLoop)]
	[TestCase(LocomotionStance.Crouch, UnitClickToMove.MoveTier.Walk, true, false, UnitPoseResolver.StateRifleCrouchMove)]
	[TestCase(LocomotionStance.Crouch, UnitClickToMove.MoveTier.Walk, false, false, UnitPoseResolver.StateCrouchWalkFLoop)]
	public void RifleLocomotion_WeaponReadyAffectsAimRoute(
		LocomotionStance _stance,
		UnitClickToMove.MoveTier _tier,
		bool _weaponReady,
		bool _useAimStandIdle,
		string _expectedLeaf)
	{
		UnitBasePoseDecision decision = Resolve(new UnitBasePoseInput
		{
			WeaponMode = LocomotionWeaponMode.Rifle,
			Stance = _stance,
			Moving = true,
			WeaponReady = _weaponReady,
			UseAimStandIdle = _useAimStandIdle,
			LocomotionTier = (int)_tier
		});

		Assert.That(decision.UseLocomotion, Is.True);
		Assert.That(decision.Leaf, Is.EqualTo(_expectedLeaf));
	}

	[Test]
	public void ResolveBasePose_HashesMatchQualifiedPathAndLeaf()
	{
		var inputs = new[]
		{
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Unarmed, Stance = LocomotionStance.Crouch, Moving = true },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Rifle, Stance = LocomotionStance.Crouch, UseAimStandIdle = true },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Pistol, Stance = LocomotionStance.Standing, Moving = true, LocomotionTier = (int)UnitClickToMove.MoveTier.Run }
		};

		for (int i = 0; i < inputs.Length; i++)
		{
			UnitBasePoseDecision decision = Resolve(inputs[i]);
			Assert.That(decision.QualifiedPathHash, Is.EqualTo(Animator.StringToHash(decision.QualifiedPath)));
			Assert.That(decision.LeafHash, Is.EqualTo(Animator.StringToHash(decision.Leaf)));
		}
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
	[Test]
	public void ResolveBasePose_RepeatedInputs_DoesNotAllocate()
	{
		var inputs = new[]
		{
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Unarmed, Stance = LocomotionStance.Standing },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Rifle, Stance = LocomotionStance.Crouch, UseAimStandIdle = true },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Rifle, Stance = LocomotionStance.Standing, Moving = true, LocomotionTier = (int)UnitClickToMove.MoveTier.Run },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Pistol, Stance = LocomotionStance.Prone, Moving = true, WeaponReady = true, LocomotionTier = (int)UnitClickToMove.MoveTier.Sprint },
			new UnitBasePoseInput { WeaponMode = LocomotionWeaponMode.Rifle, Stance = LocomotionStance.Standing, Seated = true }
		};

		for (int i = 0; i < 100; i++)
			Resolve(inputs[i % inputs.Length]);
		System.GC.GetTotalMemory(false);
		long before = System.GC.GetTotalMemory(false);
		int pathLength = 0;
		for (int i = 0; i < 1000; i++)
		{
			UnitBasePoseDecision decision = Resolve(inputs[i % inputs.Length]);
			if (decision.QualifiedPath != null)
				pathLength += decision.QualifiedPath.Length;
		}
		long allocated = System.GC.GetTotalMemory(false) - before;

		Assert.That(pathLength, Is.GreaterThan(0));
		Assert.That(allocated, Is.LessThan(256L), "ResolveBasePose must not grow the managed heap on repeated calls");
	}
	#endregion

	#region Helpers
	private static UnitBasePoseDecision Resolve(UnitBasePoseInput _input)
	{
		return UnitPoseResolver.ResolveBasePose(in _input);
	}

	private static ItemDefinition MakeItem(
		ItemCategory _category,
		EquipmentKind _equipmentKind,
		WeaponType _weaponType)
	{
		var item = ScriptableObject.CreateInstance<ItemDefinition>();
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		typeof(ItemDefinition).GetField("m_Category", flags).SetValue(item, _category);
		typeof(ItemDefinition).GetField("m_EquipmentKind", flags).SetValue(item, _equipmentKind);
		typeof(ItemDefinition).GetField("m_WeaponType", flags).SetValue(item, _weaponType);
		return item;
	}
	#endregion
}
