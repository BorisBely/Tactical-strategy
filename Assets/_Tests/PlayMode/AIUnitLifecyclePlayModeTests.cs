using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitLifecyclePlayModeTests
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
	public IEnumerator Death_ClosesCombatGatesAndRejectsCommands()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		DetectionProcessor detection = unit.GetComponentInChildren<DetectionProcessor>(true);
		TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
		EngagementDecisionController g6 = unit.GetComponentInChildren<EngagementDecisionController>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		ai.EnsureStarted();

		health.EnterDead();
		yield return null;

		Assert.That(ai.enabled, Is.False, "AI must be gated off on death");
		Assert.That(detection.enabled, Is.False, "Detection must be gated off");
		Assert.That(selector.enabled, Is.False, "TargetSelector must be gated off");
		Assert.That(g6.enabled, Is.False, "G6 must be gated off");
		Assert.That(
			ai.IssueCommand(TacticalCommand.Defense(Vector3.zero)).Accepted,
			Is.False);
	}

	[UnityTest]
	public IEnumerator Unconscious_ClosesCombatGatesAndRejectsCommands()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		UnitConsciousness consciousness = unit.GetComponentInChildren<UnitConsciousness>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		ai.EnsureStarted();

		consciousness.EnterUnconscious();
		yield return null;

		Assert.That(consciousness.IsConscious, Is.False);
		Assert.That(health.IsDead, Is.False);
		Assert.That(ai.enabled, Is.False, "AI must be gated off while unconscious");
		Assert.That(
			ai.IssueCommand(TacticalCommand.Attack(new Vector3(0f, 0f, 5f))).Accepted,
			Is.False);
	}

	[UnityTest]
	public IEnumerator ConsciousCombatIncapacitation_ClosesCombatGatesAndRejectsCommands()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		DetectionProcessor detection = unit.GetComponentInChildren<DetectionProcessor>(true);
		TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
		UnitConsciousness consciousness = unit.GetComponentInChildren<UnitConsciousness>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		UnitLifeGate lifeGate = unit.GetComponentInChildren<UnitLifeGate>(true);
		ai.EnsureStarted();

		consciousness.EnterCombatIncapacitated();
		yield return null;

		Assert.That(consciousness.IsConscious, Is.True);
		Assert.That(consciousness.IsCombatIncapacitated, Is.True);
		Assert.That(health.IsDead, Is.False);
		Assert.That(lifeGate.State, Is.EqualTo(UnitLifeState.Incapacitated));
		Assert.That(ai.enabled, Is.False, "AI must be gated off while combat-incapacitated");
		Assert.That(detection.enabled, Is.False);
		Assert.That(selector.enabled, Is.False);
		Assert.That(
			ai.IssueCommand(TacticalCommand.Attack(new Vector3(0f, 0f, 5f))).Accepted,
			Is.False);
	}

	[UnityTest]
	public IEnumerator Death_ClearsSelectionAndStopsNavigation()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Attack(new Vector3(0f, 0f, 15f))).Accepted,
			Is.True);
		member.SetSelected(true);
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.TacticalNavigationIssued,
			"attack navigation issued");

		health.EnterDead();
		yield return null;
		yield return null;

		Assert.That(member.IsSelected, Is.False, "dead unit must lose selection");
		Assert.That(member.HasActiveDestination, Is.False,
			"dead unit must lose its active destination");
	}
}
