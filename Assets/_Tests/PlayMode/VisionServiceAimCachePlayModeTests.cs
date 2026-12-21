using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class VisionServiceAimCachePlayModeTests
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
		VisionRayBudget.ResetForTests();
		VisionScanScheduler.ResetForTests();
	}

	[UnityTest]
	public IEnumerator AimRotation_ReusesGeometry_UpdatesZoneWithoutNewRays()
	{
		GameObject observer = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, Vector3.zero, Quaternion.identity, UnitTeamId.Player, "AimCacheObserver");
		GameObject target = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy, "AimCacheTarget");
		m_Spawned.Add(observer);
		m_Spawned.Add(target);
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerception perception = observer.GetComponent<UnitPerception>();
		Assert.That(vision, Is.Not.Null, "observer has no UnitVision");
		Assert.That(perception, Is.Not.Null, "observer has no UnitPerception");

		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		lod.SetCombatRelevant(true);
		lod.NotifySelectionChanged(true);
		lod.EvaluateNow();

		UnitCombatStats combatStats = observer.GetComponent<UnitCombatStats>();
		if (combatStats != null)
			combatStats.SetVisionScanIntervals(60f, 60f);

		vision.enabled = true;
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		float deadline = Time.time + 3f;
		VisionObservation before = default;
		bool observed = false;
		while (Time.time < deadline)
		{
			observed = perception.TryGetObservation(target.transform, out before);
			if (observed)
				break;
			yield return null;
		}

		Assert.That(
			observed,
			Is.True,
			"initial observation missing; scans=" + vision.ScanStats.VisionScanCount +
			" los=" + vision.ScanStats.LosCheckCount);

		float beforeAbsAngle = Mathf.Abs(before.FovOffsetDegrees);
		int losBefore = vision.ScanStats.LosCheckCount;
		int hitBefore = vision.ScanStats.HitZoneCheckCount;
		int scansBefore = vision.ScanStats.VisionScanCount;

		observer.transform.rotation = Quaternion.Euler(0f, 6f, 0f);

		bool updated = false;
		VisionObservation after = default;
		deadline = Time.time + 2f;
		while (Time.time < deadline)
		{
			if (perception.TryGetObservation(target.transform, out after) &&
			    Mathf.Abs(Mathf.Abs(after.FovOffsetDegrees) - beforeAbsAngle) >= 1.5f)
			{
				updated = true;
				break;
			}

			yield return null;
		}

		int losDelta = vision.ScanStats.LosCheckCount - losBefore;
		int hitDelta = vision.ScanStats.HitZoneCheckCount - hitBefore;
		int scansDelta = vision.ScanStats.VisionScanCount - scansBefore;
		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[VisionServiceAimCache] beforeAngle={0:F2} afterAngle={1:F2} hasAfter={2} updated={3} scans={4} los={5} hits={6} tier={7} band={8} yaw={9:F1} forward={10}",
			beforeAbsAngle,
			after.HasAimPoint ? Mathf.Abs(after.FovOffsetDegrees) : -1f,
			perception.TryGetObservation(target.transform, out _),
			updated,
			scansDelta,
			losDelta,
			hitDelta,
			vision.CurrentScanTier,
			vision.CurrentFrequencyBand,
			observer.transform.eulerAngles.y,
			vision.GetGameplayVisionForwardXZ()));

		Assert.That(updated, Is.True, "aim rotation must refresh perception angle/zone");
		Assert.That(hitDelta, Is.EqualTo(0), "aim rotation with valid geometry must not cast LOS rays");
		Assert.That(losDelta, Is.EqualTo(0), "aim rotation with valid geometry must not issue LOS checks");
	}
}
