using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class UnitCoverRuntimePlayModeTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverShowcase.unity";

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		LogAssert.ignoreFailingMessages = true;
		UnitPresentationHub.ResetForTests();
		UnitPerformanceLOD.ResetForTests();
		UnitWeaponCombatTickScheduler.ResetForTests();
		UnitCombatLifecycleScheduler.ResetForTests();
		SceneManager.LoadScene(c_ScenePath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		yield return null;
	}

	[UnityTest]
	public IEnumerator CoverSlotRuntime_SideLeftSlot_DrivesAimLeft_BlindLeft_Hide_AndRelease()
	{
		CoverShowcaseController controller = Object.FindAnyObjectByType<CoverShowcaseController>();
		Assert.That(controller, Is.Not.Null);
		for (int i = 0; i < 30 && controller.ResolvedStationCount < 3; i++)
			yield return null;
		Assert.That(controller.ResolvedStationCount, Is.EqualTo(3));
		CoverShowcaseController.UnitState unit = controller.Units[2];
		Assert.That(unit.HasUnit, Is.True);
		controller.enabled = false;

		TacticalWorld world = TacticalWorld.Find(null);
		Assert.That(world, Is.Not.Null);
		CoverSlotService slots = world.CoverSlots;
		Assert.That(slots, Is.Not.Null);
		slots.EnsureIndex();
		var allSlots = new List<CoverSlot>(64);
		slots.CopyAllSlots(allSlots);
		CoverSlot chosen = default;
		bool found = false;
		float bestSqr = float.MaxValue;
		for (int i = 0; i < allSlots.Count; i++)
		{
			CoverSlot candidate = allSlots[i];
			if (candidate.Peek.Kind != CoverPeekKind.SideLeft)
				continue;
			if (candidate.ProtectionHeight < ArenaCoverSpec.TallWallMinHeight)
				continue;
			Vector3 delta = candidate.Anchor - unit.Root.transform.position;
			delta.y = 0f;
			float sqr = delta.sqrMagnitude;
			if (sqr >= bestSqr)
				continue;
			bestSqr = sqr;
			chosen = candidate;
			found = true;
		}

		Assert.That(found, Is.True, "showcase must bake a tall-wall SideLeft slot");
		ProtectionZone zone = slots.GetZone(chosen.ZoneId);
		Assert.That(zone, Is.Not.Null);
		Assert.That(UnitCoverRuntime.Geometry.TryCreate(chosen, zone, out UnitCoverRuntime.Geometry geometry), Is.True);
		Assert.That(geometry.HasProtectionFrame, Is.True, "SideLeft wall slot must build a protection frame");
		Assert.That(geometry.HasEdgeFrame, Is.True, "SideLeft wall slot must build an edge-peek frame");

		var runtime = new UnitCoverRuntime();
		Assert.That(runtime.Bind(UnitCoverRuntime.Bindings.Resolve(unit.Root.transform, unit.Animator), geometry), Is.True);
		runtime.SetTarget(unit.TargetRoot.transform, unit.TargetAimPoint);
		runtime.Tick(Time.time, 0f, true);
		yield return null;
		yield return null;

		Assert.That(runtime.CoverProtected, Is.True);
		Assert.That(runtime.CoverLeanNeeded, Is.True);
		Assert.That(runtime.IsCoverLeftAim, Is.True, "side-left slot needs AimLeft for the front-center target");
		Assert.That(unit.EquippedPose.IsCoverLeftAim, Is.True);
		Assert.That(unit.EquippedPose.IsCoverOverhead, Is.False);
		Assert.That(unit.Animator.GetLayerWeight(unit.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(unit.Animator.GetCurrentAnimatorStateInfo(unit.HideLayerIndex).IsName(CoverHidePose.LeftAimStateName),
			Is.True);
		Assert.That(unit.Animator.GetLayerWeight(unit.HoldLayerIndex), Is.LessThanOrEqualTo(0.05f));
		Assert.That(unit.SpineLean.CurrentLeanLevel, Is.EqualTo(3));
		Assert.That(unit.SpineLean.CurrentLeanSide, Is.EqualTo(-1));
		Assert.That(Vector3.Distance(unit.Root.transform.position, geometry.PeekRootPosition), Is.LessThan(0.12f));
		yield return WaitUntil(() => runtime.IsCoverPoseSettled() && unit.HandIk.CurrentLeftIkWeight >= 0.85f &&
		                            unit.ReadyHands.EffectivePoseState == WeaponPoseState.Aiming,
			"runtime AimLeft pose settles", 3f);
		Assert.That(unit.ReadyHands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming));

		runtime.RequestBlind(true);
		runtime.Tick(Time.time, 0.1f, true);
		yield return WaitUntil(() => unit.HandIk.CurrentRightIkWeight >= 0.8f && unit.HandIk.CurrentLeftIkWeight <= 0.02f,
			"BlindLeft support-hand IK settles", 3f);
		Assert.That(runtime.IsBlindPeek, Is.True);
		Assert.That(runtime.BlindPoseKind, Is.EqualTo(CoverBlindPoseKind.SideLeft));
		Assert.That(runtime.IsBlindLeft, Is.True);
		Assert.That(runtime.IsCoverLeftAim, Is.False);
		Assert.That(unit.EquippedPose.IsCoverBlindLeft, Is.True);
		Assert.That(unit.EquippedPose.IsCoverOverhead, Is.True);
		Assert.That(unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft, Is.True);
		Assert.That(unit.Equipment.MainWeaponRoot.parent, Is.SameAs(unit.Equipment.LeftHandAnchor));
		Assert.That(unit.Animator.GetLayerWeight(unit.HideLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(unit.Animator.GetCurrentAnimatorStateInfo(unit.HideLayerIndex).IsName(CoverHidePose.BlindLeftStateName),
			Is.True);
		Assert.That(unit.SpineLean.CurrentLeanLevel, Is.Zero);
		Assert.That(unit.Stance.CurrentStance, Is.EqualTo(LocomotionStance.Standing));
		Assert.That(unit.HandIk.CurrentMode, Is.EqualTo(HandIkMode.Hold));

		Vector3 facing = runtime.CurrentFacing;
		Vector3 right = Vector3.Cross(Vector3.up, facing);
		Vector3 expectedBlind = geometry.PeekRootPosition
		                       + right * ArenaCoverSpec.BlindLeftRootInsetMeters
		                       - facing * ArenaCoverSpec.BlindLeftRootBackOffsetMeters;
		expectedBlind.y = 0f;
		Assert.That(Vector3.Distance(unit.Root.transform.position, expectedBlind), Is.LessThan(0.05f),
			"runtime uses the mirrored BlindLeft root offset from the slot peek point");

		runtime.RequestPeek(false);
		runtime.Tick(Time.time, 0.1f, true);
		yield return WaitUntil(() => !unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft &&
		                            unit.Equipment.MainWeaponRoot.parent == unit.Equipment.RightHandAnchor &&
		                            unit.ReadyHands.EffectivePoseState == WeaponPoseState.HighReady &&
		                            !unit.Busy.HasReason(UnitBusyState.BusyReason.StanceTransition),
			"runtime Hide restores right-hand weapon and HighReady", 3f);
		Assert.That(runtime.IsCoverHidden, Is.True);
		Assert.That(unit.EquippedPose.IsCoverHidden, Is.True);
		Assert.That(unit.EquippedPose.IsCoverBlindLeft, Is.False);
		Assert.That(unit.EquippedPose.IsCoverLeftAim, Is.False);
		Assert.That(unit.Animator.GetLayerWeight(unit.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(unit.Animator.GetLayerWeight(unit.ArmsLayerIndex), Is.GreaterThanOrEqualTo(0.99f));
		Assert.That(Vector3.Distance(unit.Equipment.MainWeaponRoot.localScale, Vector3.one), Is.LessThan(0.005f));
		yield return WaitUntil(() => unit.HandIk.CurrentLeftIkWeight >= 0.85f && unit.HandIk.CurrentRightIkWeight <= 0.02f,
			"Hide left-hand IK restores", 3f);

		runtime.Release();
		Assert.That(runtime.IsBound, Is.False);
		Assert.That(unit.EquippedPose.IsCoverHidden, Is.False);
		Assert.That(unit.EquippedPose.IsCoverBlindLeft, Is.False);
		Assert.That(unit.Animator.GetLayerWeight(unit.HideLayerIndex), Is.LessThan(0.01f));
		Assert.That(unit.Animator.GetLayerWeight(unit.ArmsLayerIndex), Is.LessThan(0.01f));
		Assert.That(unit.Equipment.IsWeaponHeldInLeftHandForBlindLeft, Is.False);
		Assert.That(unit.Equipment.MainWeaponRoot.parent, Is.SameAs(unit.Equipment.RightHandAnchor));
	}

	private IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout)
	{
		float elapsed = 0f;
		bool ok = false;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (!ok)
			{
				yield return null;
				elapsed += Time.deltaTime;
			}
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what + " elapsed=" + elapsed.ToString("0.00"));
	}
}
