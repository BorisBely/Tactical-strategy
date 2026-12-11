using NUnit.Framework;
using UnityEngine;

public sealed class AIUnitForcePolicyTests
{
	private GameObject m_TargetObject;

	[SetUp]
	public void SetUp()
	{
		m_TargetObject = new GameObject("ForcePolicyTarget");
	}

	[TearDown]
	public void TearDown()
	{
		if (m_TargetObject != null)
			UnityEngine.Object.DestroyImmediate(m_TargetObject);
	}

	[Test]
	public void MissionCombat_AllowsHostileWithoutImmediateThreat()
	{
		ForcePermission permission = Evaluate(UseOfForceLevel.MissionCombat, PerceivedRelationship.Hostile, false);
		Assert.That(permission.Allowed, Is.True);
		Assert.That(permission.Reason, Is.EqualTo(ForcePermissionReason.PolicyAllowsHostile));
	}

	[Test]
	public void SelfDefense_RequiresImmediateThreat()
	{
		ForcePermission denied = Evaluate(UseOfForceLevel.SelfDefense, PerceivedRelationship.Hostile, false);
		Assert.That(denied.Allowed, Is.False);
		Assert.That(denied.Reason, Is.EqualTo(ForcePermissionReason.SelfDefenseNoImmediateThreat));

		ForcePermission allowed = Evaluate(UseOfForceLevel.SelfDefense, PerceivedRelationship.Hostile, true);
		Assert.That(allowed.Allowed, Is.True);
		Assert.That(allowed.Reason, Is.EqualTo(ForcePermissionReason.SelfDefenseImmediateThreat));
	}

	[Test]
	public void HostileOnlyLevels_DenyUnknownAndNeutral()
	{
		UseOfForceLevel[] levels =
		{
			UseOfForceLevel.RestrictedDefense,
			UseOfForceLevel.MissionCombat,
			UseOfForceLevel.FullEngagement
		};
		for (int i = 0; i < levels.Length; i++)
		{
			ForcePermission unknown = Evaluate(levels[i], PerceivedRelationship.Unknown, true);
			ForcePermission neutral = Evaluate(levels[i], PerceivedRelationship.Neutral, true);
			Assert.That(unknown.Allowed, Is.False, levels[i].ToString());
			Assert.That(neutral.Allowed, Is.False, levels[i].ToString());
		}
	}

	[Test]
	public void Friendly_IsProtectedAtEveryLevel()
	{
		foreach (UseOfForceLevel level in System.Enum.GetValues(typeof(UseOfForceLevel)))
		{
			ForcePermission permission = Evaluate(level, PerceivedRelationship.Friendly, true);
			Assert.That(permission.Allowed, Is.False, level.ToString());
			Assert.That(permission.Reason, Is.EqualTo(ForcePermissionReason.FriendlyProtected));
		}
	}

	[Test]
	public void NoContact_IsDeniedBeforeRelationship()
	{
		ForcePermission permission = UseOfForceEvaluator.Evaluate(new UseOfForceContext
		{
			Level = UseOfForceLevel.NoFriendlyFire,
			Relationship = PerceivedRelationship.Hostile,
			HasContact = false,
			ImmediateThreat = true
		});
		Assert.That(permission.Allowed, Is.False);
		Assert.That(permission.Reason, Is.EqualTo(ForcePermissionReason.NoContact));
	}

	[Test]
	public void NoFriendlyFire_AllowsAnyNonFriendly()
	{
		Assert.That(
			Evaluate(UseOfForceLevel.NoFriendlyFire, PerceivedRelationship.Unknown, false).Allowed,
			Is.True);
		Assert.That(
			Evaluate(UseOfForceLevel.NoFriendlyFire, PerceivedRelationship.Neutral, false).Allowed,
			Is.True);
		Assert.That(
			Evaluate(UseOfForceLevel.NoFriendlyFire, PerceivedRelationship.Hostile, false).Allowed,
			Is.True);
	}

	[Test]
	public void EngagementLadder_RequiresSelectionAndKnowledge()
	{
		Assert.That(EvaluateG6(hasSelected: false), Is.EqualTo(EngagementDecision.None));
		Assert.That(EvaluateG6(hasContact: false), Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(EvaluateG6(hasKnowledge: false, confidence: 0f), Is.EqualTo(EngagementDecision.Ignore));
	}

	[Test]
	public void EngagementLadder_ProtectsFriendlyAndNeutral()
	{
		Assert.That(EvaluateG6(identity: PerceivedIdentity.Friendly), Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Friendly), Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(EvaluateG6(identity: PerceivedIdentity.Neutral), Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Neutral), Is.EqualTo(EngagementDecision.Ignore));
	}

	[Test]
	public void EngagementLadder_TracksUnknownButDoesNotFire()
	{
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Unknown),
			Is.EqualTo(EngagementDecision.Track));
	}

	[Test]
	public void EngagementLadder_AimAndFireRequirePhysicalGates()
	{
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Hostile, hasAim: false),
			Is.EqualTo(EngagementDecision.Track));
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Hostile, weaponCanFire: false),
			Is.EqualTo(EngagementDecision.Aim));
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Hostile, aimReady: false),
			Is.EqualTo(EngagementDecision.Aim));
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Hostile),
			Is.EqualTo(EngagementDecision.Fire));
	}

	[Test]
	public void NotWorldEngageable_IsIgnored()
	{
		Assert.That(EvaluateG6(relationship: PerceivedRelationship.Hostile, worldEngageable: false),
			Is.EqualTo(EngagementDecision.Ignore));
	}

	[Test]
	public void Threat_DoesNotGateFire()
	{
		Assert.That(EvaluateG6(
				relationship: PerceivedRelationship.Hostile,
				threat: ThreatLevel.None),
			Is.EqualTo(EngagementDecision.Fire));
	}

	[Test]
	public void CombatIntent_HoldVetoesOnlyAimAndFire()
	{
		Assert.That(CombatIntentMath.FromEngageAction(true), Is.EqualTo(CombatIntent.Engage));
		Assert.That(CombatIntentMath.FromEngageAction(false), Is.EqualTo(CombatIntent.Hold));
		Assert.That(CombatIntentMath.ApplyHoldVeto(EngagementDecision.Fire, CombatIntent.Hold),
			Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(CombatIntentMath.ApplyHoldVeto(EngagementDecision.Aim, CombatIntent.Hold),
			Is.EqualTo(EngagementDecision.Ignore));
		Assert.That(CombatIntentMath.ApplyHoldVeto(EngagementDecision.Track, CombatIntent.Hold),
			Is.EqualTo(EngagementDecision.Track));
		Assert.That(CombatIntentMath.ApplyHoldVeto(EngagementDecision.Fire, CombatIntent.Engage),
			Is.EqualTo(EngagementDecision.Fire));
	}

	[Test]
	public void SelectionEligibility_RejectsFriendlyNeutralAndForgotten()
	{
		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();

		PerceivedContact friendly = MakeContact(PerceivedRelationship.Friendly, PerceivedIdentity.Unknown, 1f);
		Assert.That(ContactSelectionEligibility.Evaluate(
				friendly, true, policy, out ContactSelectionRejectReason friendlyReason, true),
			Is.False);
		Assert.That(friendlyReason, Is.EqualTo(ContactSelectionRejectReason.Friendly));

		PerceivedContact neutral = MakeContact(
			PerceivedRelationship.Unknown, PerceivedIdentity.Neutral, 1f);
		Assert.That(ContactSelectionEligibility.Evaluate(
				neutral, true, policy, out ContactSelectionRejectReason neutralReason, true),
			Is.False);
		Assert.That(neutralReason, Is.EqualTo(ContactSelectionRejectReason.NeutralIdentity));

		PerceivedContact forgotten = MakeContact(
			PerceivedRelationship.Unknown, PerceivedIdentity.Unknown, 0f);
		Assert.That(ContactSelectionEligibility.Evaluate(
				forgotten, true, policy, out ContactSelectionRejectReason forgottenReason, true),
			Is.False);
		Assert.That(forgottenReason, Is.EqualTo(ContactSelectionRejectReason.Forgotten));
	}

	[Test]
	public void SelectionEligibility_UnknownIsSelectableByDefault()
	{
		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();
		PerceivedContact unknown = MakeContact(
			PerceivedRelationship.Unknown, PerceivedIdentity.Unknown, 1f);
		Assert.That(ContactSelectionEligibility.Evaluate(
				unknown, true, policy, out _, true),
			Is.True);

		policy.AllowUnknown = false;
		Assert.That(ContactSelectionEligibility.Evaluate(
				unknown, true, policy, out ContactSelectionRejectReason reason, true),
			Is.False);
		Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.UnknownDisallowed));
	}

	[Test]
	public void SelectionEligibility_CanTargetFlagIsTheAcquireGate()
	{
		ContactSelectionPolicy policy = ContactSelectionPolicy.CreateDefault();
		PerceivedContact contact = MakeContact(
			PerceivedRelationship.Hostile, PerceivedIdentity.Unknown, 1f);
		Assert.That(ContactSelectionEligibility.Evaluate(
				contact, true, policy, out ContactSelectionRejectReason reason, false),
			Is.False);
		Assert.That(reason, Is.EqualTo(ContactSelectionRejectReason.NotDetected));
	}

	private static ForcePermission Evaluate(
		UseOfForceLevel _level,
		PerceivedRelationship _relationship,
		bool _immediateThreat)
	{
		return UseOfForceEvaluator.Evaluate(new UseOfForceContext
		{
			Level = _level,
			Relationship = _relationship,
			HasContact = true,
			ImmediateThreat = _immediateThreat
		});
	}

	private static EngagementDecision EvaluateG6(
		bool hasSelected = true,
		bool hasContact = true,
		PerceivedIdentity identity = PerceivedIdentity.Unknown,
		PerceivedRelationship relationship = PerceivedRelationship.Hostile,
		ThreatLevel threat = ThreatLevel.High,
		bool hasKnowledge = true,
		float confidence = 1f,
		bool worldEngageable = true,
		bool hasAim = true,
		bool weaponCanFire = true,
		bool aimReady = true)
	{
		return EngagementDecisionMath.Evaluate(new EngagementDecisionContext
		{
			HasSelectedTarget = hasSelected,
			HasContact = hasContact,
			Identity = identity,
			Relationship = relationship,
			Threat = threat,
			ObservationState = ObservationState.Observed,
			LastSeenConfidence = confidence,
			HasKnowledge = hasKnowledge,
			IsWorldEngageable = worldEngageable,
			HasLosConfirmedAim = hasAim,
			WeaponCanFireEventually = weaponCanFire,
			AimReadyToFire = aimReady
		});
	}

	private PerceivedContact MakeContact(
		PerceivedRelationship _relationship,
		PerceivedIdentity _identity,
		float _confidence)
	{
		return new PerceivedContact
		{
			Target = m_TargetObject.transform,
			Relationship = _relationship,
			Identity = _identity,
			ObservationState = ObservationState.Observed,
			State = DetectionState.Detected,
			LastSeenConfidence = _confidence
		};
	}
}
