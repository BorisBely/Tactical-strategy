using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AIUnitSpawnControlPlayModeTests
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
	public IEnumerator SamePrefab_TeamSelectsPlayerOrAutonomousEnemyControl()
	{
		GameObject player = AIUnitPlayModeTestKit.SpawnPlayerUnit(
			Vector3.zero, Quaternion.identity, "RolePlayer");
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(20f, 0f, 0f), Quaternion.identity, "RoleEnemy");

		UnitAIController playerAI = ActivateAndGetAI(player);
		UnitAIController enemyAI = ActivateAndGetAI(enemy);
		UnitEnemyScenarioController playerScenario = player.GetComponent<UnitEnemyScenarioController>();
		UnitEnemyScenarioController enemyScenario = enemy.GetComponent<UnitEnemyScenarioController>();
		EnemyPatrolAI legacyPatrol = enemy.GetComponent<EnemyPatrolAI>();

		Assert.That(playerAI.enabled, Is.True);
		Assert.That(playerAI.ControlMode, Is.EqualTo(UnitAIControlMode.Player));
		Assert.That(playerAI.CurrentState, Is.EqualTo(UnitAIState.Idle));
		Assert.That(playerScenario == null || !playerScenario.IsScenarioActive, Is.True);

		Assert.That(enemyAI.enabled, Is.True);
		Assert.That(enemyAI.ControlMode, Is.EqualTo(UnitAIControlMode.Enemy));
		Assert.That(enemyAI.CurrentState, Is.EqualTo(UnitAIState.Defense));
		Assert.That(enemyAI.CurrentContext.AnchorPosition,
			Is.EqualTo(enemy.transform.position).Within(0.0001f));
		Assert.That(enemyScenario, Is.Not.Null);
		Assert.That(enemyScenario.IsScenarioActive, Is.True);
		Assert.That(legacyPatrol == null || !legacyPatrol.enabled, Is.True);
		yield break;
	}

	[UnityTest]
	public IEnumerator SpawnedEnemy_CriticalWound_StartsFlee()
	{
		GameObject enemy = AIUnitPlayModeTestKit.SpawnEnemy(
			Vector3.zero, Quaternion.identity, "WoundedEnemy");
		UnitAIController ai = ActivateAndGetAI(enemy);
		UnitHealth health = enemy.GetComponent<UnitHealth>();

		health.AddInjury(InjuryUiEntry.FromLocalizedKeys("test.critical", _sortPriority: 10));

		Assert.That(health.IsCriticallyWounded, Is.True);
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Flee));
		Assert.That(ai.CurrentContext.HasDestination, Is.True);
		yield break;
	}

	[UnityTest]
	public IEnumerator SpawnedPlayer_CriticalWound_DoesNotStartAutonomousFlee()
	{
		GameObject player = AIUnitPlayModeTestKit.SpawnPlayerUnit(
			Vector3.zero, Quaternion.identity, "WoundedPlayer");
		UnitAIController ai = ActivateAndGetAI(player);
		UnitHealth health = player.GetComponent<UnitHealth>();

		health.AddInjury(InjuryUiEntry.FromLocalizedKeys("test.critical", _sortPriority: 10));

		Assert.That(health.IsCriticallyWounded, Is.True);
		Assert.That(ai.ControlMode, Is.EqualTo(UnitAIControlMode.Player));
		Assert.That(ai.CurrentState, Is.EqualTo(UnitAIState.Idle));
		yield break;
	}

	private static UnitAIController ActivateAndGetAI(GameObject _unit)
	{
		UnitFactionConfigurator configurator = _unit.GetComponent<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null);
		configurator.ActivateSpawnedControl();
		UnitAIController ai = _unit.GetComponent<UnitAIController>();
		Assert.That(ai, Is.Not.Null);
		return ai;
	}
}
