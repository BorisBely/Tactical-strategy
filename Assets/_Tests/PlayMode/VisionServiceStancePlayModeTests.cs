using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class VisionServiceStancePlayModeTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_Template;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		yield return VisionPlayModeTestKit.LoadArena();
		m_Template = VisionPlayModeTestKit.FindUnitTemplate();
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		VisionPlayModeTestKit.DisableShootingRangeTargets();
		VisionService.ResetForTests();
		VisionServiceTelemetry.Reset();
		VisionServiceBudgetSettings.ResetForTests();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
		VisionService.ResetForTests();
		VisionServiceTelemetry.Reset();
		VisionServiceBudgetSettings.ResetForTests();
		TacticalTransparency.ClearCache();
	}

	[UnityTest]
	public IEnumerator TargetAndObserverStanceChange_InvalidatesGeometry_AndForcesFreshProbe()
	{
		GameObject observer = SpawnUnit("StanceObserver", Vector3.zero, Quaternion.identity, UnitTeamId.Player);
		GameObject target = SpawnUnit("StanceTarget", new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy);
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerception perception = observer.GetComponent<UnitPerception>();
		Assert.That(vision, Is.Not.Null);
		Assert.That(perception, Is.Not.Null);

		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		lod.SetCombatRelevant(true);
		lod.NotifySelectionChanged(true);
		lod.EvaluateNow();
		UnitCombatStats stats = observer.GetComponent<UnitCombatStats>();
		if (stats != null)
			stats.SetVisionScanIntervals(0.05f, 0.05f);
		vision.enabled = true;
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		float deadline = Time.time + 2f;
		while (Time.time < deadline && !perception.TryGetObservation(target.transform, out _))
			yield return null;
		Assert.That(perception.TryGetObservation(target.transform, out VisionObservation initial), Is.True);

		UnitAnimatorStance targetStance = target.GetComponent<UnitAnimatorStance>();
		Assert.That(targetStance, Is.Not.Null, "UnitTemplate has no UnitAnimatorStance");
		VisionServiceTelemetry.Reset();
		int hitsBeforeTargetCrouch = vision.ScanStats.HitZoneCheckCount;
		targetStance.RequestCrouch();
		Assert.That(targetStance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch));
		Assert.That(VisionServiceTelemetry.DirtyTargetBodyVersion, Is.GreaterThan(0),
			"target stance change must invalidate links to the target");

		yield return new WaitForSeconds(0.25f);
		Assert.That(vision.ScanStats.HitZoneCheckCount, Is.GreaterThan(hitsBeforeTargetCrouch),
			"link invalidated by target bodyVersion must be re-probed");
		Assert.That(perception.TryGetObservation(target.transform, out VisionObservation afterTargetCrouch), Is.True);

		UnitAnimatorStance observerStance = observer.GetComponent<UnitAnimatorStance>();
		Assert.That(observerStance, Is.Not.Null, "UnitTemplate has no UnitAnimatorStance on observer");
		VisionServiceTelemetry.Reset();
		int hitsBeforeObserverCrouch = vision.ScanStats.HitZoneCheckCount;
		observerStance.RequestCrouch();
		Assert.That(observerStance.CurrentStance, Is.EqualTo(LocomotionStance.Crouch));
		Assert.That(VisionServiceTelemetry.DirtyObserverVersion, Is.GreaterThan(0),
			"observer stance change must invalidate own links");

		yield return new WaitForSeconds(0.25f);
		Assert.That(vision.ScanStats.HitZoneCheckCount, Is.GreaterThan(hitsBeforeObserverCrouch),
			"link invalidated by observerVersion must be re-probed");
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True);
		Assert.That(initial.HasAimPoint || afterTargetCrouch.HasAimPoint, Is.True);
	}

	private GameObject SpawnUnit(string _name, Vector3 _position, Quaternion _rotation, UnitTeamId _team)
	{
		GameObject unit = VisionPlayModeTestKit.SpawnUnarmed(m_Template, _position, _rotation, _team, _name);
		m_Spawned.Add(unit);
		return unit;
	}
}
