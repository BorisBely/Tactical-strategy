using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15B.1 snapshot for Rank decision quality. CurrentCandidateId 0 = no hold target.
/// </summary>
public readonly struct RankDecisionContext
{
	#region Public Fields
	public readonly int CurrentCandidateId;
	#endregion

	#region Constructors
	public RankDecisionContext(int _currentCandidateId)
	{
		CurrentCandidateId = _currentCandidateId;
	}
	#endregion

	#region Public Properties
	public static RankDecisionContext None => default;
	#endregion
}

/// <summary>
/// #15B.1 score of one already-valid candidate. WeaponPreferenceScore is an input,
/// never recomputed here (no distance / CQB / LOS / sector).
/// </summary>
public readonly struct RankDecisionScore
{
	#region Public Fields
	public readonly float WeaponPreferenceScore;
	public readonly float DecisionScore;
	public readonly float PreferenceAdherence;
	public readonly float DecisionStability;
	public readonly float FallbackDiscipline;
	public readonly float RankInfluence;
	#endregion

	#region Constructors
	public RankDecisionScore(
		float _weaponPreferenceScore,
		float _decisionScore,
		float _preferenceAdherence,
		float _decisionStability,
		float _fallbackDiscipline,
		float _rankInfluence)
	{
		WeaponPreferenceScore = _weaponPreferenceScore;
		DecisionScore = _decisionScore;
		PreferenceAdherence = Mathf.Clamp01(_preferenceAdherence);
		DecisionStability = Mathf.Clamp01(_decisionStability);
		FallbackDiscipline = Mathf.Clamp01(_fallbackDiscipline);
		RankInfluence = Mathf.Max(0f, _rankInfluence);
	}
	#endregion
}

/// <summary>
/// #15B.1 Rank → decision quality. Weights an existing weapon preference ranking.
/// Does not create / forbid positions, does not mutate WeaponTacticalProfile,
/// does not call ZonePositionSolver, does not fire.
/// </summary>
public static class RankDecisionEvaluator
{
	#region Constants
	public const float IndifferenceBase = 0.18f;
	public const float IndifferenceAdherenceScale = 0.28f;
	public const float ClusterScore = 2f;
	public const float ListedTieStep = 0.01f;
	public const float WeaponTieStep = 0.001f;
	public const float HoldBonus = 0.12f;
	public const float WeaponWeightFloor = 0.55f;
	public const float WeaponWeightSpan = 0.45f;
	#endregion

	#region Public Methods
	public static float PreferenceAdherence(in RankBehaviourProfile _profile)
	{
		return _profile.PositionPreferenceConfidence;
	}

	public static float DecisionStability(in RankBehaviourProfile _profile)
	{
		return _profile.DecisionConsistency;
	}

	public static float FallbackDiscipline(in RankBehaviourProfile _profile)
	{
		return _profile.FallbackQuality;
	}

	public static float WeaponWeight(in RankBehaviourProfile _profile)
	{
		if (_profile.Kind == RankBehaviourKind.Neutral)
			return 1f;
		return WeaponWeightFloor + WeaponWeightSpan * PreferenceAdherence(in _profile);
	}

	public static float IndifferenceBand(in RankBehaviourProfile _profile)
	{
		if (_profile.Kind == RankBehaviourKind.Neutral)
			return 0f;
		return Mathf.Max(0f, IndifferenceBase - PreferenceAdherence(in _profile) * IndifferenceAdherenceScale);
	}

	public static RankDecisionScore Evaluate(
		in RankBehaviourProfile _profile,
		in RankDecisionContext _context,
		float _weaponPreferenceScore,
		float _maxWeaponPreferenceScore,
		int _listedIndex,
		int _listedCount,
		int _candidateId)
	{
		float adherence = PreferenceAdherence(in _profile);
		float stability = DecisionStability(in _profile);
		float fallback = FallbackDiscipline(in _profile);
		float weapon = _weaponPreferenceScore;
		if (_profile.Kind == RankBehaviourKind.Neutral)
			return new RankDecisionScore(weapon, weapon, adherence, stability, fallback, 0f);

		float band = IndifferenceBand(in _profile);
		bool inCluster = _maxWeaponPreferenceScore - weapon <= band + 0.00001f;
		float listedBias = ListedBias(_listedIndex, _listedCount);
		float score;
		if (inCluster)
			score = ClusterScore - _listedIndex * ListedTieStep + weapon * WeaponTieStep;
		else
			score = weapon + fallback * weapon * 0.02f;
		if (_context.CurrentCandidateId != 0 && _context.CurrentCandidateId == _candidateId)
			score += stability * HoldBonus;
		return new RankDecisionScore(weapon, score, adherence, stability, fallback, band);
	}

	public static RankDecisionScore Evaluate(
		in RankBehaviourProfile _profile,
		in RankDecisionContext _context,
		float _weaponPreferenceScore,
		int _listedIndex,
		int _listedCount,
		int _candidateId)
	{
		return Evaluate(
			in _profile,
			in _context,
			_weaponPreferenceScore,
			_weaponPreferenceScore,
			_listedIndex,
			_listedCount,
			_candidateId);
	}

	/// <summary>
	/// Deterministic ranking of AVAILABLE candidates using precomputed weapon scores.
	/// Higher DecisionScore first, then original index. Identical input → identical order.
	/// </summary>
	public static int Rank(
		in RankBehaviourProfile _profile,
		in RankDecisionContext _context,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		IReadOnlyList<float> _weaponScores,
		List<int> _order)
	{
		if (_order == null)
			return 0;
		_order.Clear();
		if (_candidates == null || _candidates.Count == 0 || _weaponScores == null)
			return 0;

		int count = _candidates.Count;
		if (_weaponScores.Count < count)
			return 0;

		for (int i = 0; i < count; i++)
		{
			if (!_candidates[i].Available)
				continue;
			_order.Add(i);
		}

		int available = _order.Count;
		if (available <= 1)
			return available;

		float maxWeapon = float.NegativeInfinity;
		for (int n = 0; n < available; n++)
		{
			int index = _order[n];
			float weapon = _weaponScores[index];
			if (weapon > maxWeapon)
				maxWeapon = weapon;
		}

		float[] decision = new float[count];
		int listedCount = count;
		for (int n = 0; n < available; n++)
		{
			int index = _order[n];
			decision[index] = Evaluate(
				in _profile,
				in _context,
				_weaponScores[index],
				maxWeapon,
				index,
				listedCount,
				_candidates[index].CandidateId).DecisionScore;
		}

		for (int i = 1; i < available; i++)
		{
			int key = _order[i];
			float keyScore = decision[key];
			int j = i - 1;
			while (j >= 0)
			{
				int other = _order[j];
				float otherScore = decision[other];
				bool keyFirst = keyScore > otherScore + 0.00001f ||
				                (Mathf.Abs(keyScore - otherScore) <= 0.00001f && key < other);
				if (!keyFirst)
					break;
				_order[j + 1] = other;
				j--;
			}

			_order[j + 1] = key;
		}

		return available;
	}

	public static int Select(
		in RankBehaviourProfile _profile,
		in RankDecisionContext _context,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		IReadOnlyList<float> _weaponScores)
	{
		var order = new List<int>(4);
		Rank(in _profile, in _context, _candidates, _weaponScores, order);
		return order.Count == 0 ? -1 : order[0];
	}

	public static string FormatTelemetry(
		string _unitSlot,
		string _rankName,
		string _weaponName,
		in WeaponTacticalProfile _weapon,
		in RankBehaviourProfile _rank,
		int _selectedCandidateId,
		in RankDecisionScore _score)
	{
		return
			"unit=" + _unitSlot +
			" rank=" + (string.IsNullOrEmpty(_rankName) ? _rank.Kind.ToString() : _rankName) +
			" weapon=" + (string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName) +
			" weaponRole=" + _weapon.Role +
			" rankProfile=" + _rank.Kind +
			" selectedCandidate=" + _selectedCandidateId +
			" rankInfluence=" + UnitActionLog.F2(_score.RankInfluence) +
			" weaponScore=" + UnitActionLog.F2(_score.WeaponPreferenceScore) +
			" decisionScore=" + UnitActionLog.F2(_score.DecisionScore) +
			" adherence=" + UnitActionLog.F2(_score.PreferenceAdherence) +
			" stability=" + UnitActionLog.F2(_score.DecisionStability) +
			" fallback=" + UnitActionLog.F2(_score.FallbackDiscipline);
	}

	public static void Log(
		Component _actor,
		string _rankName,
		string _weaponName,
		in WeaponTacticalProfile _weapon,
		in RankBehaviourProfile _rank,
		int _selectedCandidateId,
		in RankDecisionScore _score)
	{
		UnitDiagnosticCounters.NoteRankDecisionApplied(_rank.Kind, _score.RankInfluence);
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.RankDecision,
			FormatTelemetry(
				UnitActionLog.Slot(_actor),
				_rankName,
				_weaponName,
				in _weapon,
				in _rank,
				_selectedCandidateId,
				in _score));
	}
	#endregion

	#region Private Methods
	private static float ListedBias(int _listedIndex, int _listedCount)
	{
		if (_listedCount <= 1)
			return 0.5f;
		if (_listedIndex < 0)
			return 0f;
		if (_listedIndex >= _listedCount)
			return 0f;
		return 1f - _listedIndex / (float)(_listedCount - 1);
	}
	#endregion
}
