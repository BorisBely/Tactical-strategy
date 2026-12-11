using System;
using NUnit.Framework;
using UnityEngine;

public sealed class CombatReactionPolicyTests
{
	[Test]
	public void MissionCombat_AllowsHostileWithoutImmediateThreat()
	{
		ForcePermission permission = UseOfForceEvaluator.Evaluate(new UseOfForceContext
		{
			Level = UseOfForceLevel.MissionCombat,
			Relationship = PerceivedRelationship.Hostile,
			HasContact = true,
			ImmediateThreat = false
		});

		Assert.That(permission.Allowed, Is.True);
	}

	[Test]
	public void SelfDefense_StillRequiresImmediateThreat()
	{
		ForcePermission denied = UseOfForceEvaluator.Evaluate(new UseOfForceContext
		{
			Level = UseOfForceLevel.SelfDefense,
			Relationship = PerceivedRelationship.Hostile,
			HasContact = true,
			ImmediateThreat = false
		});
		Assert.That(denied.Allowed, Is.False);

		ForcePermission allowed = UseOfForceEvaluator.Evaluate(new UseOfForceContext
		{
			Level = UseOfForceLevel.SelfDefense,
			Relationship = PerceivedRelationship.Hostile,
			HasContact = true,
			ImmediateThreat = true
		});
		Assert.That(allowed.Allowed, Is.True);
	}

	[Test]
	public void UnknownRelationship_TracksButDoesNotFire()
	{
		Assert.That(EvaluateG6(PerceivedRelationship.Unknown),
			Is.EqualTo(EngagementDecision.Track));
	}

	[Test]
	public void HostileRelationship_CanReachFire()
	{
		Assert.That(EvaluateG6(PerceivedRelationship.Hostile),
			Is.EqualTo(EngagementDecision.Fire));
	}

	[Test]
	public void FriendlyAndNeutral_AreIgnored()
	{
		Assert.That(EvaluateG6(PerceivedRelationship.Friendly),
			Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(EvaluateG6(PerceivedRelationship.Neutral),
			Is.EqualTo(EngagementDecision.Ignore));
	}

	[Test]
	public void IdleAndSearch_CanEngageVisibleHostile()
	{
		Transform target = new GameObject("ActionResolverTarget").transform;
		try
		{
			AIPerceptionFrame frame = BuildHostileVisibleFrame(target);
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Idle, in frame),
				Is.EqualTo(UnitAIAction.Engage));
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Search, in frame),
				Is.EqualTo(UnitAIAction.Engage));
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Defense, in frame),
				Is.EqualTo(UnitAIAction.Engage));
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Attack, in frame),
				Is.EqualTo(UnitAIAction.Engage));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void RetreatAndFlee_DoNotAutonomouslyEngage()
	{
		Transform target = new GameObject("RetreatResolverTarget").transform;
		try
		{
			AIPerceptionFrame frame = BuildHostileVisibleFrame(target);
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Retreat, in frame),
				Is.EqualTo(UnitAIAction.None));
			Assert.That(UnitAIActionResolver.Resolve(UnitAIState.Flee, in frame),
				Is.EqualTo(UnitAIAction.None));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(target.gameObject);
		}
	}

	[Test]
	public void FriendlyRelationship_IsRejectedBeforeIdentityCommit()
	{
		var contact = new PerceivedContact
		{
			Target = new GameObject("EligibilityTarget").transform,
			Identity = PerceivedIdentity.Unknown,
			Relationship = PerceivedRelationship.Friendly,
			LastSeenConfidence = 1f,
			ObservationState = ObservationState.Observed
		};
		try
		{
			bool eligible = ContactSelectionEligibility.Evaluate(
				contact,
				true,
				ContactSelectionPolicy.CreateDefault(),
				out ContactSelectionRejectReason reason,
				true);
			Assert.That(eligible, Is.False);
			Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.Friendly));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(contact.Target.gameObject);
		}
	}

	[Test]
	public void UnknownRelationship_RemainsSelectable()
	{
		var contact = new PerceivedContact
		{
			Target = new GameObject("UnknownEligibilityTarget").transform,
			Identity = PerceivedIdentity.Unknown,
			Relationship = PerceivedRelationship.Unknown,
			LastSeenConfidence = 1f,
			ObservationState = ObservationState.Observed
		};
		try
		{
			bool eligible = ContactSelectionEligibility.Evaluate(
				contact,
				true,
				ContactSelectionPolicy.CreateDefault(),
				out _,
				true);
			Assert.That(eligible, Is.True);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(contact.Target.gameObject);
		}
	}

	private static EngagementDecision EvaluateG6(PerceivedRelationship _relationship)
	{
		return EngagementDecisionMath.Evaluate(new EngagementDecisionContext
		{
			HasSelectedTarget = true,
			HasContact = true,
			Identity = PerceivedIdentity.Unknown,
			Relationship = _relationship,
			Threat = ThreatLevel.High,
			ObservationState = ObservationState.Observed,
			LastSeenConfidence = 1f,
			HasKnowledge = true,
			IsWorldEngageable = true,
			HasLosConfirmedAim = true,
			WeaponCanFireEventually = true,
			AimReadyToFire = true
		});
	}

	private static AIPerceptionFrame BuildHostileVisibleFrame(Transform _target)
	{
		var contact = new PerceivedContact
		{
			Target = _target,
			State = DetectionState.Detected,
			ObservationState = ObservationState.Observed,
			Identity = PerceivedIdentity.Unknown,
			Relationship = PerceivedRelationship.Hostile,
			Threat = ThreatLevel.High,
			LastSeenConfidence = 1f
		};
		AIContactKnowledge knowledge = AIContactKnowledge.From(contact);
		var one = new[] { knowledge };
		return new AIPerceptionFrame(
			one,
			one,
			Array.Empty<AIContactKnowledge>(),
			Array.Empty<AIContactKnowledge>(),
			one,
			one,
			ThreatLevel.High);
	}
}
