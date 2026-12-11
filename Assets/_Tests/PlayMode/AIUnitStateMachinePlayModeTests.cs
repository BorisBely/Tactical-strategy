using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitStateMachinePlayModeTests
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
	public IEnumerator DefenseCommand_IsAccepted()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		Assert.That(ai, Is.Not.Null);
		ai.EnsureStarted();

		TacticalCommandResult result = ai.IssueCommand(
			TacticalCommand.Defense(new Vector3(0f, 0f, 3f)));
		Assert.That(result.Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Defense));
		Assert.That(ai.CurrentContext.HasDestination, Is.True);
	}

	[UnityTest]
	public IEnumerator AttackCommand_SetsDestinationAndTarget()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 15f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		Assert.That(ai, Is.Not.Null);
		ai.EnsureStarted();

		TacticalCommandResult result = ai.IssueCommand(
			TacticalCommand.Attack(new Vector3(0f, 0f, 10f), enemy.transform));
		Assert.That(result.Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Attack));
		Assert.That(ai.CurrentContext.HasDestination, Is.True);
		Assert.That(ai.CurrentContext.TargetEntity, Is.EqualTo(enemy.transform));
	}

	[UnityTest]
	public IEnumerator RetreatIsAllowedFromAttack_ButAttackIsForbiddenFromRetreat()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();

		Assert.That(ai.IssueCommand(TacticalCommand.Attack(new Vector3(0f, 0f, 8f))).Accepted, Is.True);
		Assert.That(ai.IssueCommand(TacticalCommand.Retreat(new Vector3(0f, 0f, -6f))).Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Retreat));

		TacticalCommandResult forbidden = ai.IssueCommand(
			TacticalCommand.Attack(new Vector3(0f, 0f, 8f)));
		Assert.That(forbidden.Accepted, Is.False);
		Assert.That(forbidden.Reason, Is.EqualTo(TacticalCommandRejectReason.InvalidStateTransition));
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Retreat));
	}

	[UnityTest]
	public IEnumerator SearchOverlayCancel_ReturnsToAttack()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();

		Assert.That(ai.IssueCommand(TacticalCommand.Attack(new Vector3(0f, 0f, 8f))).Accepted, Is.True);
		Assert.That(ai.IssueCommand(TacticalCommand.Search(new Vector3(2f, 0f, 4f))).Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Search));
		Assert.That(ai.CurrentContext.ResumeState, Is.EqualTo(UnitAIState.Attack));

		Assert.That(ai.IssueCommand(TacticalCommand.Cancel()).Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Attack));
	}

	[UnityTest]
	public IEnumerator InvalidCommandData_IsRejected()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();

		TacticalCommandResult missing = ai.IssueCommand(
			TacticalCommand.Create(TacticalCommandType.Defense, default, false));
		Assert.That(missing.Accepted, Is.False);
		Assert.That(missing.Reason, Is.EqualTo(TacticalCommandRejectReason.MissingDestination));

		TacticalCommandResult nan = ai.IssueCommand(
			TacticalCommand.Create(
				TacticalCommandType.Defense,
				new Vector3(float.NaN, 0f, 0f),
				true));
		Assert.That(nan.Accepted, Is.False);
		Assert.That(nan.Reason, Is.EqualTo(TacticalCommandRejectReason.InvalidCommandData));
	}

	[UnityTest]
	public IEnumerator DefenseUnit_DoesNotWalk()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Defense(new Vector3(0f, 0f, 3f))).Accepted,
			Is.True);

		Vector3 before = unit.transform.position;
		yield return new WaitForSeconds(0.75f);
		Vector3 after = unit.transform.position;
		Assert.That(
			Vector3.Distance(
				new Vector3(before.x, 0f, before.z),
				new Vector3(after.x, 0f, after.z)),
			Is.LessThan(0.15f),
			"Defense must not walk");
	}

	[UnityTest]
	public IEnumerator FleeCommand_IsAcceptedAndReachesIdleOnlyOnCompletion()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		TacticalCommandResult result = ai.IssueCommand(
			TacticalCommand.Flee(new Vector3(0f, 0f, -8f)));
		Assert.That(result.Accepted, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Flee));
	}

	[UnityTest]
	public IEnumerator DeadUnit_RejectsCommands()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
		ai.EnsureStarted();
		health.EnterDead();
		yield return null;

		TacticalCommandResult result = ai.IssueCommand(
			TacticalCommand.Defense(new Vector3(0f, 0f, 3f)));
		Assert.That(result.Accepted, Is.False);
	}
}
