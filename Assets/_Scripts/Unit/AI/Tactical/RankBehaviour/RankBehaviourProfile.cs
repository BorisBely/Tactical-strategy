using UnityEngine;

/// <summary>
/// #15B.0 behavioural rank. Matches existing rank assets:
/// Rank_Recruit, Rank_Soldier, Rank_Veteran (DisplayName Corporal), Rank_Specialist (Veteran), Rank_Elite.
/// Neutral = missing / unknown. Neutral ≠ NoPosition.
/// </summary>
public enum RankBehaviourKind
{
	Recruit = 0,
	Soldier = 1,
	Corporal = 2,
	Veteran = 3,
	Elite = 4,
	Neutral = 5
}

/// <summary>
/// #15B.0 immutable competence contract. Answers only:
/// «насколько качественно / уверенно этот ранг действует?».
/// Never forbids a position, never fires, never mutates WeaponTacticalProfile / G6 / Readiness / RoE / Zone.
/// All fields 0..1. Read-only after construction.
/// </summary>
public readonly struct RankBehaviourProfile
{
	#region Public Fields
	public readonly RankBehaviourKind Kind;
	public readonly float DecisionConsistency;
	public readonly float PositionPreferenceConfidence;
	public readonly float RepositionDiscipline;
	public readonly float FallbackQuality;
	public readonly float TacticalCommitment;
	#endregion

	#region Constructors
	public RankBehaviourProfile(
		RankBehaviourKind _kind,
		float _decisionConsistency,
		float _positionPreferenceConfidence,
		float _repositionDiscipline,
		float _fallbackQuality,
		float _tacticalCommitment)
	{
		Kind = _kind;
		DecisionConsistency = Mathf.Clamp01(_decisionConsistency);
		PositionPreferenceConfidence = Mathf.Clamp01(_positionPreferenceConfidence);
		RepositionDiscipline = Mathf.Clamp01(_repositionDiscipline);
		FallbackQuality = Mathf.Clamp01(_fallbackQuality);
		TacticalCommitment = Mathf.Clamp01(_tacticalCommitment);
	}
	#endregion

	#region Public Properties
	public bool IsValid =>
		DecisionConsistency >= 0f && DecisionConsistency <= 1f &&
		PositionPreferenceConfidence >= 0f && PositionPreferenceConfidence <= 1f &&
		RepositionDiscipline >= 0f && RepositionDiscipline <= 1f &&
		FallbackQuality >= 0f && FallbackQuality <= 1f &&
		TacticalCommitment >= 0f && TacticalCommitment <= 1f;

	public bool HasBehaviour => Kind != RankBehaviourKind.Neutral;
	#endregion
}

/// <summary>#15B.0 evaluator output. Not a tactical decision and not runtime state.</summary>
public readonly struct RankBehaviourEvaluation
{
	#region Public Fields
	public readonly RankBehaviourKind Kind;
	public readonly float CompetenceScore;
	public readonly bool Applied;
	#endregion

	#region Constructors
	public RankBehaviourEvaluation(RankBehaviourKind _kind, float _competenceScore, bool _applied)
	{
		Kind = _kind;
		CompetenceScore = Mathf.Clamp01(_competenceScore);
		Applied = _applied;
	}
	#endregion
}

/// <summary>
/// #15B.0 canonical profiles. Deterministic, immutable, shared.
/// WeaponTacticalProfile is NOT an input.
/// </summary>
public static class RankBehaviourProfiles
{
	#region Public Methods
	public static RankBehaviourProfile Neutral()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Neutral, 0f, 0f, 0f, 0f, 0f);
	}

	public static RankBehaviourProfile Recruit()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Recruit, 0.25f, 0.20f, 0.20f, 0.20f, 0.25f);
	}

	public static RankBehaviourProfile Soldier()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Soldier, 0.50f, 0.50f, 0.50f, 0.50f, 0.50f);
	}

	public static RankBehaviourProfile Corporal()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Corporal, 0.62f, 0.60f, 0.58f, 0.60f, 0.62f);
	}

	public static RankBehaviourProfile Veteran()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Veteran, 0.75f, 0.72f, 0.70f, 0.74f, 0.76f);
	}

	public static RankBehaviourProfile Elite()
	{
		return new RankBehaviourProfile(RankBehaviourKind.Elite, 0.88f, 0.85f, 0.82f, 0.86f, 0.90f);
	}

	public static RankBehaviourProfile Resolve(RankBehaviourKind _kind)
	{
		switch (_kind)
		{
			case RankBehaviourKind.Recruit:
				return Recruit();
			case RankBehaviourKind.Soldier:
				return Soldier();
			case RankBehaviourKind.Corporal:
				return Corporal();
			case RankBehaviourKind.Veteran:
				return Veteran();
			case RankBehaviourKind.Elite:
				return Elite();
			default:
				return Neutral();
		}
	}

	public static RankBehaviourKind KindFromAssetIndex(int _index)
	{
		if (_index < 0 || _index > (int)RankBehaviourKind.Elite)
			return RankBehaviourKind.Neutral;
		return (RankBehaviourKind)_index;
	}

	public static RankBehaviourProfile FromRank(UnitCombatRankDefinition _rank)
	{
		return Resolve(KindFromRank(_rank));
	}

	public static RankBehaviourKind KindFromRank(UnitCombatRankDefinition _rank)
	{
		if (_rank == null)
			return RankBehaviourKind.Neutral;

		int assetIndex = UnitCombatRankCycle.GetRankAssetNameIndex(_rank);
		if (assetIndex >= 0)
			return KindFromAssetIndex(assetIndex);

		string label = _rank.DisplayName;
		if (string.Equals(label, "Recruit", System.StringComparison.OrdinalIgnoreCase) ||
		    string.Equals(_rank.name, "Rank_Recruit", System.StringComparison.OrdinalIgnoreCase))
			return RankBehaviourKind.Recruit;
		if (string.Equals(label, "Soldier", System.StringComparison.OrdinalIgnoreCase) ||
		    string.Equals(_rank.name, "Rank_Soldier", System.StringComparison.OrdinalIgnoreCase))
			return RankBehaviourKind.Soldier;
		if (string.Equals(label, "Corporal", System.StringComparison.OrdinalIgnoreCase) ||
		    string.Equals(_rank.name, "Rank_Veteran", System.StringComparison.OrdinalIgnoreCase))
			return RankBehaviourKind.Corporal;
		if (string.Equals(label, "Veteran", System.StringComparison.OrdinalIgnoreCase) ||
		    string.Equals(_rank.name, "Rank_Specialist", System.StringComparison.OrdinalIgnoreCase))
			return RankBehaviourKind.Veteran;
		if (string.Equals(label, "Elite", System.StringComparison.OrdinalIgnoreCase) ||
		    string.Equals(_rank.name, "Rank_Elite", System.StringComparison.OrdinalIgnoreCase))
			return RankBehaviourKind.Elite;
		return RankBehaviourKind.Neutral;
	}
	#endregion
}

/// <summary>
/// #15B.0 independent evaluator. Profile in → evaluation out. Does not select positions.
/// </summary>
public static class RankBehaviourEvaluator
{
	#region Public Methods
	public static RankBehaviourEvaluation Evaluate(in RankBehaviourProfile _profile)
	{
		float score =
			(_profile.DecisionConsistency +
			 _profile.PositionPreferenceConfidence +
			 _profile.RepositionDiscipline +
			 _profile.FallbackQuality +
			 _profile.TacticalCommitment) * 0.2f;
		return new RankBehaviourEvaluation(_profile.Kind, score, _profile.IsValid);
	}
	#endregion
}
