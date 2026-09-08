using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15A.3 reservation outcome of one selection attempt. Not a ZonePositionFailureReason.
/// Preference never invents a new no-position branch.
/// </summary>
public enum WeaponTacticalReservationOutcome
{
	None = 0,
	Granted = 1,
	DeniedNext = 2,
	AllDenied = 3
}

/// <summary>
/// #15A.3 tactical selection of ONE valid candidate. PreferenceScore is influence only —
/// <see cref="WeaponTacticalProfile"/> is not the decision.
/// </summary>
public readonly struct WeaponTacticalPositionSelection
{
	#region Public Fields
	public readonly int CandidateIndex;
	public readonly int CandidateId;
	public readonly Vector3 Position;
	public readonly float PreferenceScore;
	public readonly int PreferenceRank;
	public readonly WeaponTacticalReservationOutcome ReservationResult;
	public readonly bool Selected;
	public readonly int CandidateCount;
	public readonly int DeniedBeforeSelect;
	#endregion

	#region Constructors
	public WeaponTacticalPositionSelection(
		int _candidateIndex,
		int _candidateId,
		Vector3 _position,
		float _preferenceScore,
		int _preferenceRank,
		WeaponTacticalReservationOutcome _reservationResult,
		bool _selected,
		int _candidateCount,
		int _deniedBeforeSelect)
	{
		CandidateIndex = _candidateIndex;
		CandidateId = _candidateId;
		Position = _position;
		PreferenceScore = _preferenceScore;
		PreferenceRank = _preferenceRank;
		ReservationResult = _reservationResult;
		Selected = _selected;
		CandidateCount = _candidateCount;
		DeniedBeforeSelect = _deniedBeforeSelect;
	}
	#endregion

	#region Public Properties
	public static WeaponTacticalPositionSelection None => default;
	#endregion
}

/// <summary>
/// #15A.3 production selector: rank valid candidates, then reserve in that order.
/// No CoverScore / SafetyScore / CombatScore. No weapon-role → NoPosition.
/// </summary>
public static class WeaponTacticalPositionSelector
{
	#region Public Methods
	public static WeaponTacticalPositionSelection Select(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		Func<int, bool> _tryReserveAtIndex)
	{
		return Select(
			in _profile,
			RankBehaviourProfiles.Neutral(),
			RankDecisionContext.None,
			_candidates,
			_rankScratch,
			_tryReserveAtIndex);
	}

	/// <summary>
	/// #15B.1: weapon preference first, then Rank decision quality, then reservation.
	/// Neutral rank is identity with #15A weapon ranking.
	/// </summary>
	public static WeaponTacticalPositionSelection Select(
		in WeaponTacticalProfile _profile,
		in RankBehaviourProfile _rank,
		in RankDecisionContext _context,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		Func<int, bool> _tryReserveAtIndex)
	{
		int count = _candidates != null ? _candidates.Count : 0;
		if (count == 0 || _tryReserveAtIndex == null)
			return new WeaponTacticalPositionSelection(
				-1, 0, Vector3.zero, 0f, 0, WeaponTacticalReservationOutcome.AllDenied, false, count, 0);

		return Select(
			in _profile,
			in _rank,
			in _context,
			_candidates,
			_rankScratch,
			_tryReserveAtIndex,
			FormationBiasContext.None);
	}

	/// <summary>
	/// #16.2: weapon preference, then Formation bias, then Rank decision quality, then reservation.
	/// Bias is influence only — never a hard override and never a validity pass.
	/// </summary>
	public static WeaponTacticalPositionSelection Select(
		in WeaponTacticalProfile _profile,
		in RankBehaviourProfile _rank,
		in RankDecisionContext _context,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		Func<int, bool> _tryReserveAtIndex,
		in FormationBiasContext _formationBias)
	{
		int count = _candidates != null ? _candidates.Count : 0;
		if (count == 0 || _tryReserveAtIndex == null)
			return new WeaponTacticalPositionSelection(
				-1, 0, Vector3.zero, 0f, 0, WeaponTacticalReservationOutcome.AllDenied, false, count, 0);

		float[] weaponScores = new float[count];
		FillWeaponScores(in _profile, _candidates, weaponScores);
		TacticalGroupFormationBias.Apply(weaponScores, _candidates, in _formationBias);
		RankDecisionEvaluator.Rank(in _rank, in _context, _candidates, weaponScores, _rankScratch);
		ApplyStabilityHold(in _rank, in _context, _candidates, weaponScores, _rankScratch);
		if (_rankScratch == null || _rankScratch.Count == 0)
			return new WeaponTacticalPositionSelection(
				-1, 0, Vector3.zero, 0f, 0, WeaponTacticalReservationOutcome.AllDenied, false, count, 0);

		int denied = 0;
		for (int r = 0; r < _rankScratch.Count; r++)
		{
			int index = _rankScratch[r];
			if (index < 0 || index >= count)
				continue;
			WeaponPositionCandidate candidate = _candidates[index];
			float score = weaponScores[index];
			if (_tryReserveAtIndex(index))
			{
				WeaponTacticalReservationOutcome outcome = denied == 0
					? WeaponTacticalReservationOutcome.Granted
					: WeaponTacticalReservationOutcome.DeniedNext;
				return new WeaponTacticalPositionSelection(
					index,
					candidate.CandidateId,
					candidate.Position,
					score,
					r + 1,
					outcome,
					true,
					count,
					denied);
			}

			denied++;
		}

		return new WeaponTacticalPositionSelection(
			-1, 0, Vector3.zero, 0f, 0, WeaponTacticalReservationOutcome.AllDenied, false, count, denied);
	}

	public static void FillWeaponScores(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		float[] _scores)
	{
		int count = _candidates != null ? _candidates.Count : 0;
		if (_scores == null)
			return;
		for (int i = 0; i < count && i < _scores.Length; i++)
			_scores[i] = WeaponTacticalPositionPreference.Evaluate(in _profile, _candidates[i]).Score;
	}

	private static void ApplyStabilityHold(
		in RankBehaviourProfile _rank,
		in RankDecisionContext _context,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		float[] _weaponScores,
		List<int> _rankScratch)
	{
		if (_rankScratch == null || _rankScratch.Count == 0 || _candidates == null || _weaponScores == null)
			return;
		int currentIndex = RankFallbackEvaluator.IndexOfCandidate(_candidates, _context.CurrentCandidateId);
		if (currentIndex < 0 || currentIndex >= _weaponScores.Length)
			return;
		if (!_candidates[currentIndex].Available)
			return;
		int bestIndex = _rankScratch[0];
		if (bestIndex == currentIndex)
			return;
		if (bestIndex < 0 || bestIndex >= _weaponScores.Length)
			return;
		if (!RankFallbackEvaluator.ShouldKeepCurrent(
			    in _rank,
			    _weaponScores[currentIndex],
			    _weaponScores[bestIndex],
			    true))
			return;

		_rankScratch.Remove(currentIndex);
		_rankScratch.Insert(0, currentIndex);
	}

	public static string FormatTelemetry(
		string _unitSlot,
		string _weaponName,
		in WeaponTacticalProfile _profile,
		in WeaponTacticalPositionSelection _selection)
	{
		return
			"unit=" + _unitSlot +
			" weapon=" + (string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName) +
			" role=" + _profile.Role +
			" candidateCount=" + _selection.CandidateCount +
			" selectedCandidate=" + _selection.CandidateId +
			" preferenceRank=" + _selection.PreferenceRank +
			" preferenceScore=" + UnitActionLog.F2(_selection.PreferenceScore) +
			" reservationResult=" + _selection.ReservationResult +
			" selected=" + (_selection.Selected ? "1" : "0") +
			" deniedBefore=" + _selection.DeniedBeforeSelect +
			" profileApplied=" + (_profile.HasPreference ? "1" : "0");
	}

	public static void Log(
		Component _actor,
		string _weaponName,
		in WeaponTacticalProfile _profile,
		in WeaponTacticalPositionSelection _selection)
	{
		UnitDiagnosticCounters.NoteWeaponPositionSelection(_selection.Selected, _selection.DeniedBeforeSelect);
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.WeaponPositionSelection,
			FormatTelemetry(UnitActionLog.Slot(_actor), _weaponName, in _profile, in _selection));
	}
	#endregion
}
