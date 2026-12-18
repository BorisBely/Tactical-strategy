using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitImmediateThreatPlayModeTests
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
	public IEnumerator ImmediateThreat_DoesNotChangeAttackState()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Attack(new Vector3(0f, 0f, 8f))).Accepted,
			Is.True);

		ai.NotifyHostileAttack(
			enemy.GetComponentInChildren<RtsUnitMember>(true),
			ImmediateThreatCause.IncomingFire);
		Assert.That(ai.ImmediateThreat, Is.True);
		yield return new WaitForSeconds(0.3f);

		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Attack));
	}

	[UnityTest]
	public IEnumerator ImmediateThreat_DoesNotExitSearch()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(
				TacticalCommand.Search(new Vector3(2f, 0f, 4f))).Accepted,
			Is.True);

		ai.NotifyHostileAttack(
			enemy.GetComponentInChildren<RtsUnitMember>(true),
			ImmediateThreatCause.ConfirmedHit);
		yield return new WaitForSeconds(0.3f);

		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Search));
		Assert.That(ai.ImmediateThreat, Is.True);
	}

	[UnityTest]
	public IEnumerator ImmediateThreat_ExpiresAfterConfiguredWindow()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ImmediateThreatSource source = ai.EnsureImmediateThreatSource();
		Vector3 origin = unit.transform.position;
		Vector3 attacker = enemy.transform.position;
		unit.transform.position = origin;
		enemy.transform.position = attacker;
		yield return null;

		source.SetSimulatedTime(10f);
		ai.NotifyHostileAttack(
			enemy.GetComponentInChildren<RtsUnitMember>(true),
			ImmediateThreatCause.IncomingFire);
		Assert.That(source.WindowActive, Is.True);
		Assert.That(ai.ImmediateThreat, Is.True);

		Assert.That(source.TryExpireAt(13.9f), Is.False);
		Assert.That(ai.ImmediateThreat, Is.True);
		Assert.That(source.TryExpireAt(14.1f), Is.True);
		Assert.That(ai.ImmediateThreat, Is.False);
		Assert.That(source.WindowActive, Is.False);
	}

	[UnityTest]
	public IEnumerator ImmediateThreat_IsIgnoredOnFlee()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(TacticalCommand.Flee(new Vector3(0f, 0f, -8f))).Accepted, Is.True);

		ai.NotifyHostileAttack(
			enemy.GetComponentInChildren<RtsUnitMember>(true),
			ImmediateThreatCause.HostileAttack);
		yield return new WaitForSeconds(0.3f);

		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Flee));
	}

	[UnityTest]
	public IEnumerator ImmediateThreat_DoesNotIssueFireByItself()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		UnitWeaponFireController fire = unit.GetComponentInChildren<UnitWeaponFireController>(true);
		UnitWeaponRuntime runtime = unit.GetComponentInChildren<UnitWeaponRuntime>(true);
		ai.EnsureStarted();
		Assert.That(ai.IssueCommand(TacticalCommand.Defense(Vector3.zero)).Accepted, Is.True);
		int ammoBefore = runtime.RuntimeState.CurrentAmmoCount;

		ai.ImmediateThreat = true;
		yield return new WaitForSeconds(0.5f);

		Assert.That(fire.IsFiringCommandActive, Is.False,
			"ImmediateThreat must not pull the trigger");
		Assert.That(runtime.RuntimeState.CurrentAmmoCount, Is.EqualTo(ammoBefore));
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator ClearWindow_RemovesThreatImmediately()
	{
		GameObject unit = AIUnitPlayModeTestKit.SpawnArmed(Vector3.zero, Quaternion.identity);
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12f), Quaternion.LookRotation(Vector3.back));
		yield return null;
		UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
		ai.EnsureStarted();
		ai.NotifyHostileAttack(
			enemy.GetComponentInChildren<RtsUnitMember>(true),
			ImmediateThreatCause.IncomingFire);
		Assert.That(ai.ImmediateThreat, Is.True);

		ai.ImmediateThreat = false;
		Assert.That(ai.ImmediateThreat, Is.False);
	}
}
