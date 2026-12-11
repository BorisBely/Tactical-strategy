using System;
using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitPerceptionDecisionTests
{
	private GameObject m_TargetObject;

	[SetUp]
	public void SetUp()
	{
		m_TargetObject = new GameObject("PerceptionTarget");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_TargetObject != null)
			UnityEngine.Object.DestroyImmediate(m_TargetObject);
	}

	[Test]
	public void DetectedObservedContact_IsVisibleNow()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.Observed,
			PerceivedRelationship.Unknown,
			1f);
		AIContactKnowledge knowledge = AIContactKnowledge.From(contact);
		Assert.That(knowledge.VisibleNow, Is.True);
		Assert.That(knowledge.HasUsefulMemory, Is.True);
		Assert.That(knowledge.RecentlyLost, Is.False);
	}

	[Test]
	public void RecentlyLostContact_IsRememberedNotVisible()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.RecentlyLost,
			PerceivedRelationship.Unknown,
			1f);
		AIContactKnowledge knowledge = AIContactKnowledge.From(contact);
		Assert.That(knowledge.VisibleNow, Is.False);
		Assert.That(knowledge.RecentlyLost, Is.True);
		Assert.That(knowledge.HasUsefulMemory, Is.True);
	}

	[Test]
	public void MemoryAtStaleThreshold_IsNotUseful()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.RecentlyLost,
			PerceivedRelationship.Unknown,
			AIPerceptionSemantics.StaleThreshold);
		Assert.That(AIPerceptionSemantics.HasUsefulMemory(contact), Is.False);
		Assert.That(AIPerceptionSemantics.IsMemoryStale(contact), Is.True);
	}

	[Test]
	public void HostileRelationship_IsHostileRegardlessOfIdentity()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.Observed,
			PerceivedRelationship.Hostile,
			1f);
		contact.Identity = PerceivedIdentity.Unknown;
		Assert.That(AIPerceptionSemantics.IsHostile(contact), Is.True);
	}

	[Test]
	public void Frame_TryGetContact_MatchesExactTransform()
	{
		AIContactKnowledge knowledge = MakeHostileVisible(ThreatLevel.High);
		AIPerceptionFrame frame = BuildFrame(knowledge);
		Assert.That(frame.TryGetContact(m_TargetObject.transform, out AIContactKnowledge found), Is.True);
		Assert.That(found.Target, Is.EqualTo(m_TargetObject.transform));
		var other = new GameObject("OtherPerceptionTarget");
		try
		{
			Assert.That(frame.TryGetContact(other.transform, out _), Is.False);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(other);
		}
	}

	[Test]
	public void ActionResolver_EngagesInIdleSearchDefenseAttack()
	{
		AIPerceptionFrame frame = BuildFrame(MakeHostileVisible(ThreatLevel.High));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Idle, in frame), Is.EqualTo(UnitAIAction.Engage));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Search, in frame), Is.EqualTo(UnitAIAction.Engage));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Defense, in frame), Is.EqualTo(UnitAIAction.Engage));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Attack, in frame), Is.EqualTo(UnitAIAction.Engage));
	}

	[Test]
	public void ActionResolver_DoesNotAutonomouslyEngageRetreatOrFlee()
	{
		AIPerceptionFrame frame = BuildFrame(MakeHostileVisible(ThreatLevel.High));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Retreat, in frame), Is.EqualTo(UnitAIAction.None));
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Flee, in frame), Is.EqualTo(UnitAIAction.None));
	}

	[Test]
	public void ActionResolver_RememberedHostile_DoesNotEngage()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.RecentlyLost,
			PerceivedRelationship.Hostile,
			1f);
		AIPerceptionFrame frame = BuildFrame(AIContactKnowledge.From(contact));
		Assert.That(UnitAIActionResolver.HasHostileVisible(in frame), Is.False);
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Defense, in frame), Is.EqualTo(UnitAIAction.Hold));
	}

	[Test]
	public void ActionResolver_UnknownRelationship_IsNotHostile()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.Observed,
			PerceivedRelationship.Unknown,
			1f);
		AIPerceptionFrame frame = BuildFrame(AIContactKnowledge.From(contact));
		Assert.That(UnitAIActionResolver.HasHostileVisible(in frame), Is.False);
		Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Idle, in frame), Is.EqualTo(UnitAIAction.Hold));
	}

	[Test]
	public void TryGetEngageContact_PrefersHighestThreatHostile()
	{
		GameObject secondObject = new GameObject("SecondTarget");
		try
		{
			PerceivedContact low = MakeContact(
				DetectionState.Detected,
				ObservationState.Observed,
				PerceivedRelationship.Hostile,
				1f,
				ThreatLevel.Low);
			PerceivedContact high = MakeContact(
				DetectionState.Detected,
				ObservationState.Observed,
				PerceivedRelationship.Hostile,
				1f,
				ThreatLevel.High);
			high.Target = secondObject.transform;
			AIPerceptionFrame frame = BuildFrame(
				AIContactKnowledge.From(low),
				AIContactKnowledge.From(high));

			Assert.That(UnitAIActionResolver.TryGetEngageContact(in frame, out AIContactKnowledge picked), Is.True);
			Assert.That(picked.Target, Is.EqualTo(secondObject.transform));
			Assert.That(picked.Threat, Is.EqualTo(ThreatLevel.High));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(secondObject);
		}
	}

	[Test]
	public void ThreatPolicy_MapsDistanceAndRelationship()
	{
		Assert.That(IdentityKnowledgeMath.EvaluateThreat(PerceivedRelationship.Hostile, 10f),
			Is.EqualTo(ThreatLevel.High));
		Assert.That(IdentityKnowledgeMath.EvaluateThreat(PerceivedRelationship.Hostile, 25f),
			Is.EqualTo(ThreatLevel.High));
		Assert.That(IdentityKnowledgeMath.EvaluateThreat(PerceivedRelationship.Hostile, 50f),
			Is.EqualTo(ThreatLevel.Medium));
		Assert.That(IdentityKnowledgeMath.EvaluateThreat(PerceivedRelationship.Hostile, 100f),
			Is.EqualTo(ThreatLevel.Low));
		Assert.That(IdentityKnowledgeMath.EvaluateThreat(PerceivedRelationship.Friendly, 10f),
			Is.EqualTo(ThreatLevel.None));
	}

	[Test]
	public void ObservedRelationship_AppliesHostileOnlyAfterDetection()
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detecting,
			ObservationState.Observed,
			PerceivedRelationship.Unknown,
			1f);
		contact.LastObservation = new VisionObservation
		{
			Target = m_TargetObject.transform,
			IsVisible = true,
			DistanceSq = 20f * 20f
		};

		IdentityKnowledgeMath.ApplyObservedRelationship(
			contact, ObservableAffiliation.Hostile, true, false);
		Assert.That(contact.Relationship, Is.EqualTo(PerceivedRelationship.Unknown));

		IdentityKnowledgeMath.ApplyObservedRelationship(
			contact, ObservableAffiliation.Hostile, true, true);
		Assert.That(contact.Relationship, Is.EqualTo(PerceivedRelationship.Hostile));
		Assert.That(contact.Threat, Is.EqualTo(ThreatLevel.High));
	}

	private PerceivedContact MakeContact(
		DetectionState _state,
		ObservationState _observation,
		PerceivedRelationship _relationship,
		float _confidence,
		ThreatLevel _threat = ThreatLevel.None)
	{
		return new PerceivedContact
		{
			Target = m_TargetObject.transform,
			State = _state,
			ObservationState = _observation,
			Relationship = _relationship,
			Identity = PerceivedIdentity.Unknown,
			LastSeenConfidence = _confidence,
			Threat = _threat
		};
	}

	private AIContactKnowledge MakeHostileVisible(ThreatLevel _threat)
	{
		PerceivedContact contact = MakeContact(
			DetectionState.Detected,
			ObservationState.Observed,
			PerceivedRelationship.Hostile,
			1f,
			_threat);
		return AIContactKnowledge.From(contact);
	}

	private static AIPerceptionFrame BuildFrame(params AIContactKnowledge[] _contacts)
	{
		var all = _contacts ?? Array.Empty<AIContactKnowledge>();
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
