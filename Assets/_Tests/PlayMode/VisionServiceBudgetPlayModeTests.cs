using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class VisionServiceBudgetPlayModeTests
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
		VisionServiceTelemetry.Reset();
	}

	[UnityTest]
	public IEnumerator BudgetExhaustion_DefersPair_DoesNotReportObservedContactLost()
	{
		GameObject observer = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, Vector3.zero, Quaternion.identity, UnitTeamId.Player, "BudgetObserver");
		GameObject target = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy, "BudgetTarget");
		m_Spawned.Add(observer);
		m_Spawned.Add(target);
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerception perception = observer.GetComponent<UnitPerception>();
		DetectionProcessor detection = observer.GetComponent<DetectionProcessor>();
		Assert.That(vision, Is.Not.Null, "observer has no UnitVision");
		Assert.That(perception, Is.Not.Null, "observer has no UnitPerception");
		Assert.That(detection, Is.Not.Null, "observer has no DetectionProcessor");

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
		bool observed = false;
		while (Time.time < deadline)
		{
			observed = detection.TryGetContact(target.transform, out PerceivedContact contact) &&
			           contact != null &&
			           contact.ObservationState == ObservationState.Observed;
			if (observed)
				break;
			yield return null;
		}

		Assert.That(observed, Is.True, "initial Observed contact missing");

		int deniedBefore = VisionRayBudget.DeniedTotal;
		VisionServiceTelemetry.Reset();
		VisionRayBudget.RaysPerFrame = 0;
		try
		{
			vision.RequestImmediateScan();

			int deniedDelta = VisionRayBudget.DeniedTotal - deniedBefore;
			bool hasProbe = detection.TryGetContact(target.transform, out PerceivedContact probe);
			Debug.Log(string.Format(
				CultureInfo.InvariantCulture,
				"[VisionServiceBudget] deniedDelta={0} hasContact={1} observation={2}",
				deniedDelta,
				hasProbe,
				hasProbe ? probe.ObservationState.ToString() : "none"));

			Assert.That(deniedDelta, Is.GreaterThan(0), "ray budget must be exhausted during the forced scan");
			Assert.That(detection.TryGetContact(target.transform, out PerceivedContact after), Is.True,
				"contact must stay in perception while the pair is deferred");
			Assert.That(after.ObservationState, Is.EqualTo(ObservationState.Observed),
				"exhausted budget must defer the pair, not mark the observed contact lost");
			Assert.That(detection.HasRecentlyLostContact, Is.False,
				"exhausted budget must not produce RecentlyLost");

			yield return new WaitForSeconds(0.6f);
			vision.RequestImmediateScan();
			Assert.That(VisionServiceTelemetry.PendingMaxWaitSeconds, Is.GreaterThan(0.5f),
				"pending wait must accumulate across denied retries");
			Assert.That(VisionServiceTelemetry.PendingStarved, Is.GreaterThan(0),
				"pending pair waiting longer than 0.5 s must count as starved");
			Assert.That(detection.TryGetContact(target.transform, out PerceivedContact retried), Is.True);
			Assert.That(retried.ObservationState, Is.EqualTo(ObservationState.Observed));
		}
		finally
		{
			VisionRayBudget.RaysPerFrame = VisionRayBudget.DefaultRaysPerFrame;
		}

		yield return null;
		vision.RequestImmediateScan();
		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True,
			"observation must recover after the budget is restored");
	}

	[UnityTest]
	public IEnumerator WaitingPair_TargetDisabled_IsReportedLost_NoGhostObservation()
	{
		GameObject observer = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, Vector3.zero, Quaternion.identity, UnitTeamId.Player, "WaitingObserver");
		GameObject target = VisionPlayModeTestKit.SpawnUnarmed(
			m_Template, new Vector3(0f, 0f, 20f), Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy, "WaitingTarget");
		m_Spawned.Add(observer);
		m_Spawned.Add(target);
		yield return null;
		yield return null;

		UnitVision vision = observer.GetComponent<UnitVision>();
		UnitPerception perception = observer.GetComponent<UnitPerception>();
		DetectionProcessor detection = observer.GetComponent<DetectionProcessor>();
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(observer);
		lod.SetCombatRelevant(true);
		lod.NotifySelectionChanged(true);
		lod.EvaluateNow();
		UnitCombatStats stats = observer.GetComponent<UnitCombatStats>();
		if (stats != null)
			stats.SetVisionScanIntervals(60f, 60f);
		vision.enabled = true;
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		float deadline = Time.time + 3f;
		while (Time.time < deadline &&
		       !(detection.TryGetContact(target.transform, out PerceivedContact contact) &&
		         contact != null && contact.ObservationState == ObservationState.Observed))
		{
			yield return null;
		}

		Assert.That(perception.TryGetObservation(target.transform, out _), Is.True, "initial observation missing");
		VisionRayBudget.RaysPerFrame = 0;
		try
		{
			vision.RequestImmediateScan();
			Assert.That(perception.TryGetObservation(target.transform, out _), Is.True,
				"pending pair keeps last sent observation while budget is exhausted");

			target.SetActive(false);
			yield return null;
			vision.RequestImmediateScan();

			Assert.That(perception.TryGetObservation(target.transform, out _), Is.False,
				"waiting pair for an inactive target must not stay as a ghost observation");
			Assert.That(detection.TryGetContact(target.transform, out PerceivedContact lost), Is.True);
			Assert.That(lost.ObservationState, Is.Not.EqualTo(ObservationState.Observed),
				"waiting pair for an inactive target must be reported lost");
		}
		finally
		{
			VisionRayBudget.RaysPerFrame = VisionRayBudget.DefaultRaysPerFrame;
		}
	}
}
