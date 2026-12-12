using System;
using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitControlRoleTests
{
	private GameObject m_UnitObject;
	private GameObject m_TargetObject;
	private UnitAIController m_AI;
	private UnitHealth m_Health;

	[SetUp]
	public void SetUp()
	{
		m_TargetObject = new GameObject("ControlRoleTarget");
		m_TargetObject.transform.position = new Vector3(5f, 0f, 8f);
		m_UnitObject = new GameObject("ControlRoleUnit");
		m_Health = m_UnitObject.AddComponent<UnitHealth>();
		m_AI = m_UnitObject.AddComponent<UnitAIController>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_UnitObject != null)
			UnityEngine.Object.DestroyImmediate(m_UnitObject);
		if (m_TargetObject != null)
			UnityEngine.Object.DestroyImmediate(m_TargetObject);
	}

	[Test]
	public void ControlPolicy_PlayerCanFightButCannotChooseAutonomousMission()
	{
		Assert.That(UnitAIControlPolicy.AllowsAutomaticEngage(UnitAIControlMode.Player), Is.True);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousMissionChanges(UnitAIControlMode.Player), Is.False);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousSearch(UnitAIControlMode.Player), Is.False);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousCover(UnitAIControlMode.Player), Is.False);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousEscape(UnitAIControlMode.Player), Is.False);
	}

	[Test]
	public void ControlPolicy_EnemyHasFullTacticalAutonomy()
	{
		Assert.That(UnitAIControlPolicy.AllowsAutomaticEngage(UnitAIControlMode.Enemy), Is.True);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousMissionChanges(UnitAIControlMode.Enemy), Is.True);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousSearch(UnitAIControlMode.Enemy), Is.True);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousCover(UnitAIControlMode.Enemy), Is.True);
		Assert.That(UnitAIControlPolicy.AllowsAutonomousEscape(UnitAIControlMode.Enemy), Is.True);
	}

	[Test]
	public void Player_VisibleHostile_EngagesWithoutChangingIdle()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Player);
		m_AI.SetPerceptionFrame(BuildFrame(ObservationState.Observed));

		Assert.That(m_AI.CurrentAction, Is.EqualTo(UnitAIAction.Engage));
		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Idle));
	}

	[Test]
	public void Player_RememberedHostile_DoesNotStartSearchFromDefense()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Player);
		Assert.That(m_AI.SetDefense(Vector3.zero), Is.True);
		m_AI.SetPerceptionFrame(BuildFrame(ObservationState.RecentlyLost));

		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Defense));
		Assert.That(m_AI.CurrentAction, Is.EqualTo(UnitAIAction.Hold));
	}

	[Test]
	public void Enemy_RememberedHostile_StartsSearchFromDefense()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Enemy);
		Assert.That(m_AI.SetDefense(Vector3.zero), Is.True);
		m_AI.SetPerceptionFrame(BuildFrame(ObservationState.RecentlyLost));

		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Search));
		Assert.That(m_AI.CurrentContext.ResumeState, Is.EqualTo(UnitAIState.Defense));
	}

	[Test]
	public void Player_OrderedSearchFromIdle_FoundHostileReturnsToIdleAndEngages()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Player);
		Assert.That(m_AI.SetSearch(m_TargetObject.transform.position), Is.True);
		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Search));
		Assert.That(m_AI.CurrentContext.ResumeState, Is.EqualTo(UnitAIState.Idle));

		m_AI.SetPerceptionFrame(BuildFrame(ObservationState.Observed));

		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Idle));
		Assert.That(m_AI.CurrentAction, Is.EqualTo(UnitAIAction.Engage));
		Assert.That(m_AI.LastSearchCompletionReason, Is.EqualTo(UnitAISearchCompletionReason.Found));
	}

	[Test]
	public void EscapeMath_Threat_BuildsPlanarDestinationAwayFromThreat()
	{
		Vector3 origin = new Vector3(2f, 3f, 4f);
		Vector3 threat = new Vector3(2f, 8f, 1f);
		Vector3 result = UnitEnemyEscapeMath.ResolveDestination(
			origin, true, threat, Vector3.right, 12f);

		Assert.That(result, Is.EqualTo(new Vector3(2f, 3f, 16f)).Within(0.0001f));
	}

	[Test]
	public void EscapeMath_WithoutThreat_UsesOppositeForwardAndMinimumDistance()
	{
		Vector3 result = UnitEnemyEscapeMath.ResolveDestination(
			Vector3.zero, false, default, Vector3.forward, 0f);

		Assert.That(result, Is.EqualTo(new Vector3(0f, 0f, -1f)).Within(0.0001f));
	}

	[Test]
	public void EnemyScenario_Begin_HoldsSpawnPosition()
	{
		m_UnitObject.transform.position = new Vector3(3f, 0f, -2f);
		m_AI.ConfigureControlMode(UnitAIControlMode.Enemy);
		UnitEnemyScenarioController scenario = m_UnitObject.AddComponent<UnitEnemyScenarioController>();

		scenario.BeginScenario();

		Assert.That(scenario.IsScenarioActive, Is.True);
		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Defense));
		Assert.That(m_AI.CurrentContext.AnchorPosition,
			Is.EqualTo(m_UnitObject.transform.position).Within(0.0001f));
	}

	[Test]
	public void EnemyScenario_CriticalWound_StartsFlee()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Enemy);
		UnitEnemyScenarioController scenario = m_UnitObject.AddComponent<UnitEnemyScenarioController>();
		scenario.BeginScenario();

		m_Health.AddInjury(InjuryUiEntry.FromLocalizedKeys("test.critical", _sortPriority: 10));

		Assert.That(m_Health.IsCriticallyWounded, Is.True);
		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Flee));
		Assert.That(m_AI.CurrentContext.HasDestination, Is.True);
	}

	[Test]
	public void PlayerScenario_BeginDoesNotActivate_AndCriticalWoundDoesNotStartFlee()
	{
		m_AI.ConfigureControlMode(UnitAIControlMode.Player);
		UnitEnemyScenarioController scenario = m_UnitObject.AddComponent<UnitEnemyScenarioController>();
		scenario.BeginScenario();

		m_Health.AddInjury(InjuryUiEntry.FromLocalizedKeys("test.critical", _sortPriority: 10));

		Assert.That(scenario.IsScenarioActive, Is.False);
		Assert.That(m_AI.CurrentState, Is.EqualTo(UnitAIState.Idle));
	}

	private AIPerceptionFrame BuildFrame(ObservationState _observation)
	{
		PerceivedContact contact = new PerceivedContact
		{
			Target = m_TargetObject.transform,
			State = DetectionState.Detected,
			ObservationState = _observation,
			Relationship = PerceivedRelationship.Hostile,
			Identity = PerceivedIdentity.Unknown,
			Threat = ThreatLevel.High,
			LastKnownPosition = m_TargetObject.transform.position,
			LastSeenPosition = m_TargetObject.transform.position,
			LastSeenTime = 1f,
			LastSeenConfidence = 1f
		};
		AIContactKnowledge knowledge = AIContactKnowledge.From(contact);
		var all = new[] { knowledge };
		return new AIPerceptionFrame(
			all,
			all,
			Array.Empty<AIContactKnowledge>(),
			Array.Empty<AIContactKnowledge>(),
			all,
			Array.Empty<AIContactKnowledge>(),
			ThreatLevel.High);
	}
}
