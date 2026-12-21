using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class VisionServiceDynamicOccluderPlayModeTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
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
	public IEnumerator MovingOccluder_IntoCorridor_InvalidatesCachedPair_WithoutForcedScan()
	{
		GameObject observer = SpawnUnit("DynObserver", Vector3.zero, Quaternion.identity, UnitTeamId.Player);
		GameObject target = SpawnUnit("DynTarget", new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy);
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

		yield return WaitForObservation(perception, target.transform, true, 2f);
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True, "initial observation missing");

		GameObject wall = CreateWall(new Vector3(0f, 1.1f, 10f), new Vector3(6f, 2.2f, 0.6f));
		VisionServiceTelemetry.Reset();
		yield return null;

		yield return WaitForObservation(perception, target.transform, false, 2f);
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.False,
			"wall in corridor must invalidate the valid cached pair");
		Assert.That(VisionServiceTelemetry.DirtyCorridor, Is.GreaterThan(0),
			"corridor revision change must be the dirty reason");
		Assert.That(wall.GetComponent<VisionDynamicOccluder>().IsRegistered, Is.True);
	}

	[UnityTest]
	public IEnumerator OccluderOutsideCorridor_DoesNotInvalidate_AndMoveIntoCorridorDoes()
	{
		GameObject observer = SpawnUnit("DynOutObserver", Vector3.zero, Quaternion.identity, UnitTeamId.Player);
		GameObject target = SpawnUnit("DynOutTarget", new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy);
		yield return null;
		yield return null;
		yield return new WaitForSeconds(0.25f);

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerception perception = observer.GetComponent<UnitPerception>();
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
		yield return WaitForObservation(perception, target.transform, true, 2f);
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True, "initial observation missing");
		yield return new WaitForSeconds(1f);
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True,
			"observation lost before occluder scenario");

		GameObject wall = CreateWall(new Vector3(30f, 1.1f, 10f), new Vector3(6f, 2.2f, 0.6f));
		yield return null;
		yield return null;
		yield return new WaitForSeconds(0.2f);
		VisionServiceTelemetry.Reset();
		int hitsBefore = vision.ScanStats.HitZoneCheckCount;
		float waitUntil = Time.time + 0.4f;
		while (Time.time < waitUntil)
			yield return null;

		int hitsWhileOutside = vision.ScanStats.HitZoneCheckCount - hitsBefore;
		Assert.That(VisionServiceTelemetry.DirtyCorridor, Is.EqualTo(0),
			"occluder outside corridor must not dirty the pair");
		Assert.That(hitsWhileOutside, Is.EqualTo(0),
			"valid cached pair must reuse geometry while occluder stays outside the corridor");
		Assert.That(VisionServiceTelemetry.LinkCacheHits, Is.GreaterThan(0),
			"periodic scans must hit the link cache");
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True);

		wall.transform.position = new Vector3(0f, 1.1f, 10f);
		yield return null;
		yield return WaitForObservation(perception, target.transform, false, 2f);
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.False);
		Assert.That(VisionServiceTelemetry.DirtyCorridor, Is.GreaterThan(0));
	}

	private GameObject SpawnUnit(string _name, Vector3 _position, Quaternion _rotation, UnitTeamId _team)
	{
		GameObject unit = VisionPlayModeTestKit.SpawnUnarmed(m_Template, _position, _rotation, _team, _name);
		m_Spawned.Add(unit);
		return unit;
	}

	private GameObject CreateWall(Vector3 _position, Vector3 _size)
	{
		GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
		wall.name = "VisionDynamicWall";
		wall.transform.position = _position;
		wall.transform.localScale = _size;
		Renderer renderer = wall.GetComponent<Renderer>();
		if (renderer != null)
			renderer.enabled = false;
		VisionDynamicOccluder occluder = wall.AddComponent<VisionDynamicOccluder>();
		occluder.RefreshNow();
		m_Spawned.Add(wall);
		return wall;
	}

	private static IEnumerator WaitForObservation(
		UnitPerception _perception,
		Transform _target,
		bool _expectedPresent,
		float _timeoutSeconds)
	{
		float deadline = Time.time + _timeoutSeconds;
		while (Time.time < deadline)
		{
			bool present = _perception.TryGetObservation(_target, out _);
			if (present == _expectedPresent)
				yield break;
			yield return null;
		}
	}

	private static IEnumerator WaitForObservation(
		UnitPerception _perception,
		Transform _target,
		bool _expectedPresent)
	{
		yield return WaitForObservation(_perception, _target, _expectedPresent, 2f);
	}
}
