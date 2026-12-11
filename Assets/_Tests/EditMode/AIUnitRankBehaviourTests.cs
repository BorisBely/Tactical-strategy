using NUnit.Framework;

public sealed class AIUnitRankBehaviourTests
{
	[Test]
	public void AssetIndex_MapsKnownRanksAndUnknown()
	{
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(0), Is.EqualTo(RankBehaviourKind.Recruit));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(1), Is.EqualTo(RankBehaviourKind.Soldier));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(2), Is.EqualTo(RankBehaviourKind.Corporal));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(3), Is.EqualTo(RankBehaviourKind.Veteran));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(4), Is.EqualTo(RankBehaviourKind.Elite));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(-1), Is.EqualTo(RankBehaviourKind.Neutral));
		Assert.That(RankBehaviourProfiles.KindFromAssetIndex(9), Is.EqualTo(RankBehaviourKind.Neutral));
	}

	[Test]
	public void ProfileConstructor_ClampsEveryField()
	{
		var profile = new RankBehaviourProfile(
			RankBehaviourKind.Soldier, -1f, 2f, -0.5f, 1.5f, 0.4f);
		Assert.That(profile.DecisionConsistency, Is.EqualTo(0f));
		Assert.That(profile.PositionPreferenceConfidence, Is.EqualTo(1f));
		Assert.That(profile.RepositionDiscipline, Is.EqualTo(0f));
		Assert.That(profile.FallbackQuality, Is.EqualTo(1f));
		Assert.That(profile.IsValid, Is.True);
	}

	[Test]
	public void CanonicalProfiles_HaveExpectedCompetenceScores()
	{
		Assert.That(RankBehaviourEvaluator.Evaluate(RankBehaviourProfiles.Recruit()).CompetenceScore,
			Is.EqualTo(0.22f).Within(0.0001f));
		Assert.That(RankBehaviourEvaluator.Evaluate(RankBehaviourProfiles.Soldier()).CompetenceScore,
			Is.EqualTo(0.50f).Within(0.0001f));
		Assert.That(RankBehaviourEvaluator.Evaluate(RankBehaviourProfiles.Corporal()).CompetenceScore,
			Is.EqualTo(0.604f).Within(0.0001f));
		Assert.That(RankBehaviourEvaluator.Evaluate(RankBehaviourProfiles.Veteran()).CompetenceScore,
			Is.EqualTo(0.734f).Within(0.0001f));
		Assert.That(RankBehaviourEvaluator.Evaluate(RankBehaviourProfiles.Elite()).CompetenceScore,
			Is.EqualTo(0.862f).Within(0.0001f));
	}

	[Test]
	public void NeutralProfile_IsNotApplied()
	{
		RankBehaviourEvaluation evaluation = RankBehaviourEvaluator.Evaluate(
			RankBehaviourProfiles.Neutral());
		Assert.That(evaluation.CompetenceScore, Is.EqualTo(0f));
		Assert.That(evaluation.Applied, Is.True);
		Assert.That(RankBehaviourProfiles.Neutral().HasBehaviour, Is.False);
	}

	[Test]
	public void WeaponWeight_ScalesWithPreferenceConfidence()
	{
		Assert.That(RankDecisionEvaluator.WeaponWeight(RankBehaviourProfiles.Neutral()),
			Is.EqualTo(1f));
		Assert.That(RankDecisionEvaluator.WeaponWeight(RankBehaviourProfiles.Recruit()),
			Is.EqualTo(0.64f).Within(0.0001f));
		Assert.That(RankDecisionEvaluator.WeaponWeight(RankBehaviourProfiles.Elite()),
			Is.EqualTo(0.9325f).Within(0.0001f));
	}

	[Test]
	public void IndifferenceBand_ClosesForHighRanks()
	{
		Assert.That(RankDecisionEvaluator.IndifferenceBand(RankBehaviourProfiles.Neutral()),
			Is.EqualTo(0f));
		Assert.That(RankDecisionEvaluator.IndifferenceBand(RankBehaviourProfiles.Recruit()),
			Is.EqualTo(0.124f).Within(0.0001f));
		Assert.That(RankDecisionEvaluator.IndifferenceBand(RankBehaviourProfiles.Elite()),
			Is.EqualTo(0f));
	}

	[Test]
	public void NeutralEvaluation_BypassesRankScore()
	{
		RankDecisionScore score = RankDecisionEvaluator.Evaluate(
			RankBehaviourProfiles.Neutral(),
			RankDecisionContext.None,
			0.7f,
			0.9f,
			0,
			3,
			11);
		Assert.That(score.DecisionScore, Is.EqualTo(0.7f).Within(0.0001f));
		Assert.That(score.RankInfluence, Is.EqualTo(0f));
	}

	[Test]
	public void NoiseBand_GrowsWithDecisionStability()
	{
		Assert.That(RankFallbackEvaluator.NoiseBand(RankBehaviourProfiles.Recruit()),
			Is.EqualTo(0.0245f).Within(0.0001f));
		Assert.That(RankFallbackEvaluator.NoiseBand(RankBehaviourProfiles.Elite()),
			Is.EqualTo(0.056f).Within(0.0001f));
	}

	[Test]
	public void ShouldKeepCurrent_UsesNoiseBand()
	{
		Assert.That(RankFallbackEvaluator.ShouldKeepCurrent(
				RankBehaviourProfiles.Recruit(), 1f, 1.03f, true),
			Is.False);
		Assert.That(RankFallbackEvaluator.ShouldKeepCurrent(
				RankBehaviourProfiles.Elite(), 1f, 1.03f, true),
			Is.True);
		Assert.That(RankFallbackEvaluator.ShouldKeepCurrent(
				RankBehaviourProfiles.Elite(), 1f, 1.2f, false),
			Is.False);
	}

	[Test]
	public void FallbackClassification_CoversFailureReasons()
	{
		Assert.That(RankFallbackEvaluator.Classify(0, false, 0, false, 0),
			Is.EqualTo(RankFallbackFailureReason.None));
		Assert.That(RankFallbackEvaluator.Classify(4, false, 0, false, 0),
			Is.EqualTo(RankFallbackFailureReason.PreferredInvalid));
		Assert.That(RankFallbackEvaluator.Classify(4, true, 1, false, 0),
			Is.EqualTo(RankFallbackFailureReason.ReservationDenied));
		Assert.That(RankFallbackEvaluator.Classify(4, true, 0, true, 4),
			Is.EqualTo(RankFallbackFailureReason.Reevaluation));
		Assert.That(RankFallbackEvaluator.Classify(4, true, 0, false, 0),
			Is.EqualTo(RankFallbackFailureReason.PositionUnavailable));
	}
}
