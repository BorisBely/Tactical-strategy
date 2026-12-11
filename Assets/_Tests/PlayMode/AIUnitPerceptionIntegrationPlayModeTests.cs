using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitPerceptionIntegrationPlayModeTests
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
	public IEnumerator ExplicitNearHostile_IsDetectedSelectedAndGetsCombatDecision()
	{
		GameObject shooter = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 8f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		yield return null;

		UnitVision vision = shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(shooter);
		lod.SetCombatRelevant(true);
		lod.EvaluateNow();
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		DetectionProcessor detection = shooter.GetComponentInChildren<DetectionProcessor>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		EngagementDecisionController g6 = shooter.GetComponentInChildren<EngagementDecisionController>(true);

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => detection.TryGetContact(enemy.transform, out PerceivedContact c) &&
			      c != null &&
			      c.State == DetectionState.Detected &&
			      selector.SelectedTarget == enemy.transform &&
			      g6.IsFireContact,
			"detected/selected/G6");

		detection.TryGetContact(enemy.transform, out PerceivedContact contact);
		Assert.That(contact.Relationship, Is.EqualTo(PerceivedRelationship.Hostile));
		Assert.That(contact.Identity, Is.EqualTo(PerceivedIdentity.Unknown));
	}

	[UnityTest]
	public IEnumerator LostLos_RevokesAimAndKeepsContactMemory()
	{
		GameObject shooter = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 8f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		yield return null;

		UnitVision vision = shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD.Ensure(shooter).SetCombatRelevant(true);
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		EngagementDecisionController g6 = shooter.GetComponentInChildren<EngagementDecisionController>(true);
		DetectionProcessor detection = shooter.GetComponentInChildren<DetectionProcessor>(true);

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => selector.HasSelectedAimPoint && g6.IsFireContact,
			"live aim");

		enemy.transform.position = new Vector3(0f, 0f, 400f);
		vision.RequestImmediateScan();

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => !selector.HasSelectedAimPoint && !g6.IsFireContact,
			"aim revoked");

		Assert.That(detection.TryGetContact(enemy.transform, out PerceivedContact contact), Is.True);
		Assert.That(contact.ObservationState, Is.Not.EqualTo(ObservationState.Observed));
	}

	[UnityTest]
	public IEnumerator KnownTarget_ReacquiresWithoutFreshDetectionWait()
	{
		GameObject shooter = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 8f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		yield return null;

		UnitVision vision = shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD.Ensure(shooter).SetCombatRelevant(true);
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();
		DetectionProcessor detection = shooter.GetComponentInChildren<DetectionProcessor>(true);
		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => detection.TryGetContact(enemy.transform, out PerceivedContact c) &&
			      c != null &&
			      c.State == DetectionState.Detected &&
			      selector.SelectedTarget == enemy.transform,
			"first detection");

		Vector3 knownPosition = enemy.transform.position;
		enemy.transform.position = new Vector3(0f, 0f, 400f);
		vision.RequestImmediateScan();
		yield return new WaitForSeconds(0.5f);

		enemy.transform.position = knownPosition;
		vision.RequestImmediateScan();
		float started = Time.time;
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => detection.TryGetContact(enemy.transform, out PerceivedContact c) &&
			      c != null &&
			      c.HasDetectionHistory &&
			      c.State == DetectionState.Detected &&
			      selector.SelectedTarget == enemy.transform,
			"reacquire");
		Assert.That(Time.time - started, Is.LessThan(1.5f));
	}

	[UnityTest]
	public IEnumerator SoundOnly_DoesNotCreateAimPointOrFireDecision()
	{
		GameObject shooter = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 15f), Quaternion.LookRotation(Vector3.back));
		UnitVision vision = shooter.GetComponentInChildren<UnitVision>(true);
		vision.enabled = false;
		UnitAIController ai = shooter.GetComponentInChildren<UnitAIController>(true);
		if (ai != null)
			ai.enabled = false;
		yield return null;
		yield return null;

		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		EngagementDecisionController g6 = shooter.GetComponentInChildren<EngagementDecisionController>(true);

		WorldSoundHub.PublishGunshot(enemy.transform, enemy.transform.position);
		yield return new WaitForSeconds(0.5f);

		Assert.That(selector.HasSelectedAimPoint, Is.False,
			"sound-only must not create an aim point");
		Assert.That(g6.IsFireContact, Is.False,
			"sound-only must not produce G6 Aim/Fire");
	}
}
