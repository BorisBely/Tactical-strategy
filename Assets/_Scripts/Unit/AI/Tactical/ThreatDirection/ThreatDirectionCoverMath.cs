using UnityEngine;

/// <summary>
/// #14C.1 overlay on frozen CoverScore. #14C.2: adjustment scaled by confidence.
/// #14C.3 stamps TacticalPositionPreference beside ThreatDirectionAdjustment.
/// Does not change Protection / Visibility / 0.60 / Reservation.
/// CoverNormal is the outward stand-off axis (wall behind the stand point).
/// A slot shields a threat when that wall lies toward the threat:
/// ShieldAlignment = -dot(CoverNormal, ThreatDirection).
/// Ranking occupies only shielding slots. Facing still looks at the threat.
/// </summary>
public static class ThreatDirectionCoverMath
{
	#region Constants
	public const float GoodDot = 0.5f;
	public const float BadDot = -0.5f;
	public const float GoodBonus = 0.85f;
	public const float SideBonus = 0.12f;
	public const float Penalty = -0.75f;
	#endregion

	#region Public Methods
	public static void Bind(ref CoverSituation _situation, in ThreatDirectionKnowledge _knowledge)
	{
		if (!_knowledge.HasValue)
		{
			_situation.HasThreatDirection = false;
			_situation.ThreatDirection = Vector3.zero;
			_situation.ThreatSource = ThreatDirectionSource.InitialEstimate;
			_situation.ThreatState = ThreatDirectionState.None;
			_situation.ThreatConfidence = 0f;
			_situation.ThreatUncertaintyDegrees = 0f;
			return;
		}

		_situation.HasThreatDirection = true;
		_situation.ThreatDirection = _knowledge.Direction;
		_situation.ThreatSource = _knowledge.Source;
		_situation.ThreatState = _knowledge.State;
		_situation.ThreatConfidence = _knowledge.Confidence;
		_situation.ThreatUncertaintyDegrees = _knowledge.UncertaintyDegrees;
	}

	public static float Alignment(Vector3 _coverNormal, Vector3 _threatDirection)
	{
		Vector3 normal = _coverNormal;
		Vector3 threat = _threatDirection;
		normal.y = 0f;
		threat.y = 0f;
		if (normal.sqrMagnitude < ThreatDirectionMath.DirectionEpsilonSqr ||
		    threat.sqrMagnitude < ThreatDirectionMath.DirectionEpsilonSqr)
			return 0f;
		return Vector3.Dot(normal.normalized, threat.normalized);
	}

	public static float ShieldAlignment(Vector3 _coverNormal, Vector3 _threatDirection)
	{
		return -Alignment(_coverNormal, _threatDirection);
	}

	public static Vector3 ShieldAxis(Vector3 _coverNormal)
	{
		Vector3 axis = _coverNormal;
		axis.y = 0f;
		if (axis.sqrMagnitude < ThreatDirectionMath.DirectionEpsilonSqr)
			return Vector3.zero;
		return -axis.normalized;
	}

	public static bool IsShielding(Vector3 _coverNormal, Vector3 _threatDirection)
	{
		return ShieldAlignment(_coverNormal, _threatDirection) >= GoodDot;
	}

	public static bool IsUsableWithThreat(
		in CoverPositionEvaluation _evaluation,
		in CoverSituation _situation)
	{
		if (!_evaluation.Valid)
			return false;
		if (!_situation.HasThreatDirection)
			return true;
		LegacyCoverCandidate candidate = _evaluation.Candidate;
		if (candidate == null || candidate.CoverType == CoverType.None)
			return false;
		return IsShielding(candidate.Normal, _situation.ThreatDirection);
	}

	public static float Adjustment(Vector3 _coverNormal, Vector3 _threatDirection)
	{
		float shield = ShieldAlignment(_coverNormal, _threatDirection);
		if (shield >= GoodDot)
			return GoodBonus;
		if (shield <= BadDot)
			return Penalty;
		return SideBonus;
	}

	public static float Adjustment(LegacyCoverCandidate _candidate, in ThreatDirectionKnowledge _knowledge)
	{
		if (_candidate == null || !_knowledge.HasValue)
			return 0f;
		return WeightedAdjustment(_candidate.Normal, _knowledge.Direction, _knowledge.Confidence);
	}

	public static float WeightedAdjustment(Vector3 _coverNormal, Vector3 _threatDirection, float _confidence)
	{
		return Adjustment(_coverNormal, _threatDirection) * ThreatDirectionMath.CoverInfluence(_confidence);
	}

	public static void Stamp(ref CoverPositionEvaluation _evaluation, in CoverSituation _situation)
	{
		if (!_situation.HasThreatDirection)
		{
			_evaluation.ThreatDirectionAdjustment = 0f;
			ThreatDirectionPositionMath.Clear(ref _evaluation);
			return;
		}

		LegacyCoverCandidate candidate = _evaluation.Candidate;
		_evaluation.ThreatDirectionAdjustment = candidate == null
			? 0f
			: WeightedAdjustment(candidate.Normal, _situation.ThreatDirection, _situation.ThreatConfidence);
		ThreatDirectionPositionMath.Stamp(ref _evaluation, in _situation);
	}

	public static CoverPositionEvaluation Stamp(CoverPositionEvaluation _evaluation, in CoverSituation _situation)
	{
		Stamp(ref _evaluation, in _situation);
		return _evaluation;
	}

	public static bool IsBetterPreference(in CoverPositionEvaluation _a, in CoverPositionEvaluation _b)
	{
		const float epsilon = 0.0001f;
		if (_a.TacticalPositionPreference > _b.TacticalPositionPreference + epsilon)
			return true;
		if (_a.TacticalPositionPreference < _b.TacticalPositionPreference - epsilon)
			return false;
		if (_a.PreferenceScore > _b.PreferenceScore + epsilon)
			return true;
		if (_a.PreferenceScore < _b.PreferenceScore - epsilon)
			return false;
		if (_a.Score > _b.Score + epsilon)
			return true;
		if (_a.Score < _b.Score - epsilon)
			return false;
		float travelA = _a.Factors.TravelCost;
		float travelB = _b.Factors.TravelCost;
		if (travelA + 0.05f < travelB)
			return true;
		if (travelB + 0.05f < travelA)
			return false;
		int idA = _a.Candidate != null ? _a.Candidate.CandidateId : 0;
		int idB = _b.Candidate != null ? _b.Candidate.CandidateId : 0;
		return idA < idB;
	}
	#endregion
}
