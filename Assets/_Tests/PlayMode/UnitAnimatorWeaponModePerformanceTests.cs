using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Presentation pose hot-path contract: a settled armed unit keeps a stable base layer
/// without new crossfades, and pose transitions do not grow the managed heap.
/// </summary>
public sealed class UnitAnimatorWeaponModePerformanceTests
{
	[UnitySetUp]
	public IEnumerator SetUp()
	{
		yield return AIUnitPlayModeTestKit.LoadArena();
	}

	[TearDown]
	public void TearDown()
	{
		AIUnitPlayModeTestKit.DestroyAll();
	}

	[UnityTest]
	public IEnumerator SettledArmedUnit_IdleLateUpdates_DoNotRequestCrossFades()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity, "PosePerfUnit");
		UnitAnimatorWeaponMode mode = unit.GetComponentInChildren<UnitAnimatorWeaponMode>(true);
		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(mode, Is.Not.Null);
		Assert.That(animator, Is.Not.Null);

		int aimIdleHash = Animator.StringToHash(
			"Base Layer.Rifle_Standing." + UnitPoseResolver.StateStandAimIdle);
		float deadline = Time.realtimeSinceStartup + 5f;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (!animator.IsInTransition(0)
			    && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == aimIdleHash)
				break;
			yield return null;
		}

		Assert.That(animator.IsInTransition(0), Is.False, "Unit did not settle into aim idle.");
		Assert.That(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, Is.EqualTo(aimIdleHash));

		int crossFadesBefore = mode.CrossFadeRequestCount;
		for (int i = 0; i < 60; i++)
			yield return null;

		Assert.That(mode.CrossFadeRequestCount, Is.EqualTo(crossFadesBefore),
			"Settled unit requested base-layer crossfades during idle frames.");
		Assert.That(animator.IsInTransition(0), Is.False);
		Assert.That(animator.GetCurrentAnimatorStateInfo(0).fullPathHash, Is.EqualTo(aimIdleHash));

		System.GC.GetTotalMemory(false);
		long before = System.GC.GetTotalMemory(false);
		for (int i = 0; i < 1000; i++)
			mode.ReplayLocomotionIdleCrossfade();
		long allocated = System.GC.GetTotalMemory(false) - before;

		UnityEngine.Debug.Log($"[PosePerf] Idle replays=1000 allocated={allocated} B crossfades={mode.CrossFadeRequestCount - crossFadesBefore}");
		Assert.That(mode.CrossFadeRequestCount, Is.EqualTo(crossFadesBefore));
		Assert.That(allocated, Is.LessThan(256L), "Settled pose sync must not allocate.");
	}

	[UnityTest]
	public IEnumerator PoseTransitions_DoNotGrowManagedHeap()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity, "PoseAllocUnit");
		UnitAnimatorWeaponMode mode = unit.GetComponentInChildren<UnitAnimatorWeaponMode>(true);
		Animator animator = unit.GetComponentInChildren<Animator>(true);
		Assert.That(mode, Is.Not.Null);
		Assert.That(animator, Is.Not.Null);

		yield return null;
		yield return null;

		int relaxed = (int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.RelaxedIdle;
		int aim = (int)UnitAnimatorWeaponMode.WeaponStandIdleStyle.AimIdle;
		for (int i = 0; i < 20; i++)
		{
			animator.SetInteger(UnitAnimatorWeaponMode.ParamWeaponStandIdle, (i & 1) == 0 ? relaxed : aim);
			mode.ReplayLocomotionIdleCrossfade();
		}

		System.GC.GetTotalMemory(false);
		int requestsBefore = mode.CrossFadeRequestCount;
		long before = System.GC.GetTotalMemory(false);
		for (int i = 0; i < 200; i++)
		{
			animator.SetInteger(UnitAnimatorWeaponMode.ParamWeaponStandIdle, (i & 1) == 0 ? relaxed : aim);
			mode.ReplayLocomotionIdleCrossfade();
		}
		long allocated = System.GC.GetTotalMemory(false) - before;
		int requests = mode.CrossFadeRequestCount - requestsBefore;

		UnityEngine.Debug.Log(
			$"[PosePerf] UnitAnimatorWeaponMode transitions=200 requests={requests} allocated={allocated} B");
		Assert.That(requests, Is.GreaterThan(0), "Test did not exercise pose transitions.");
		Assert.That(allocated, Is.LessThan(1024L),
			"Pose transitions must not allocate on the hot path.");
	}
}
