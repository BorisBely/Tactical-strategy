using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitMovementPlayModeTests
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
	public IEnumerator AttackCommand_IssuesNavigation()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Attack(new Vector3(0f, 0f, 6f))).Accepted,
			Is.True);

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.TacticalNavigationIssued,
			"tactical navigation issued");
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Attack));
	}

	[UnityTest]
	public IEnumerator AttackUnit_ReachesCloseDestination()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Vector3 destination = new Vector3(0f, 0f, 3f);
		Assert.That(ai.IssueCommand(TacticalCommand.Attack(destination)).Accepted, Is.True);

		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.TacticalDestinationReached ||
			      Vector3.Distance(
				      new Vector3(unit.transform.position.x, 0f, unit.transform.position.z),
				      destination) <= 0.6f,
			"attack destination reached",
			10f);
	}

	[UnityTest]
	public IEnumerator DefenseCommand_StopsAttackMovement()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Attack(new Vector3(0f, 0f, 20f))).Accepted,
			Is.True);
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.TacticalNavigationIssued,
			"attack navigation issued");

		Assert.That(ai.IssueCommand(TacticalCommand.Defense(unit.transform.position)).Accepted, Is.True);
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.CurrentState == UnitAIState.Defense,
			"defense state");
		yield return new WaitForSeconds(0.4f);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Defense));
	}

	[UnityTest]
	public IEnumerator RejectedAttackFromRetreat_KeepsRetreatDestination()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Attack(new Vector3(0f, 0f, 6f))).Accepted,
			Is.True);
		Vector3 retreatPoint = new Vector3(0f, 0f, -6f);
		Assert.That(ai.IssueCommand(TacticalCommand.Retreat(retreatPoint)).Accepted, Is.True);
		TacticalCommandResult rejected = ai.IssueCommand(
			TacticalCommand.Attack(new Vector3(0f, 0f, 6f)));
		Assert.That(rejected.Accepted, Is.False);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Retreat));
		Assert.That(ai.CurrentContext.Destination, Is.EqualTo(retreatPoint));
	}

	[UnityTest]
	public IEnumerator FleeCommand_IssuesNavigationToEscapePoint()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(TacticalCommand.Flee(new Vector3(0f, 0f, -4f))).Accepted, Is.True);
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => ai.CurrentState == UnitAIState.Flee && ai.TacticalNavigationIssued,
			"flee navigation issued",
			8f);
	}
}
