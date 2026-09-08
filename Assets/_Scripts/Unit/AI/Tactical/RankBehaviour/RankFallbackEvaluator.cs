using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15B.2 why the current tactical pick was left. Existing zone/reservation reasons only.
/// </summary>
public enum RankFallbackFailureReason
{
	None = 0,
	PreferredInvalid = 1,
	ReservationDenied = 2,
	PositionUnavailable = 3,
	Reevaluation = 4
}

/// <summary>
/// #15B.2 fallback / re-evaluation result. Does not create candidates or bypass reservation.
/// </summary>
public readonly struct RankFallbackDecision
{
	#region Public Fields
	public readonly int FromCandidateId;
	public readonly int SelectedCandidateId;
	public readonly int FallbackRank;
	public readonly RankFallbackFailureReason FailureReason;
	public readonly bool ReEvaluation;
	public readonly bool KeptCurrent;
	public readonly bool OscillationBlocked;
	public readonly bool OscillationDetected;
	#endregion

	#region Constructors
	public RankFallbackDecision(
		int _fromCandidateId,
		int _selectedCandidateId,
		int _fallbackRank,
		RankFallbackFailureReason _failureReason,
		bool _reEvaluation,
		bool _keptCurrent,
		bool _oscillationBlocked,
		bool _oscillationDetected)
	{
		FromCandidateId = _fromCandidateId;
		SelectedCandidateId = _selectedCandidateId;
		FallbackRank = _fallbackRank;
		FailureReason = _failureReason;
		ReEvaluation = _reEvaluation;
		KeptCurrent = _keptCurrent;
		OscillationBlocked = _oscillationBlocked;
		OscillationDetected = _oscillationDetected;
	}
	#endregion
}

/// <summary>
/// #15B.2 Rank → fallback / reposition discipline.
/// Uses FallbackDiscipline + DecisionStability from #15B.0/#15B.1.
/// No new event system, no Fire/G6/Readiness, no hard position bans.
/// </summary>
public static class RankFallbackEvaluator
{
	#region Constants
	public const float NoiseFloor = 0.012f;
	public const float NoiseStabilitySpan = 0.05f;
	#endregion

	#region Public Methods
	public static float NoiseBand(in RankBehaviourProfile _profile)
	{
		if (_profile.Kind == RankBehaviourKind.Neutral)
			return NoiseFloor;
		return NoiseFloor + RankDecisionEvaluator.DecisionStability(in _profile) * NoiseStabilitySpan;
	}

	/// <summary>
	/// Keep current if it is still valid and the challenger is not better by more than the noise band.
	/// Tiny score jitter must not produce A→B→A→B.
	/// </summary>
	public static bool ShouldKeepCurrent(
		in RankBehaviourProfile _profile,
		float _currentWeaponScore,
		float _challengerWeaponScore,
		bool _currentStillAvailable)
	{
		if (!_currentStillAvailable)
			return false;
		float gain = _challengerWeaponScore - _currentWeaponScore;
		if (gain <= 0.00001f)
			return true;
		return gain < NoiseBand(in _profile);
	}

	public static int IndexOfCandidate(IReadOnlyList<WeaponPositionCandidate> _candidates, int _candidateId)
	{
		if (_candidates == null || _candidateId == 0)
			return -1;
		for (int i = 0; i < _candidates.Count; i++)
		{
			if (_candidates[i].CandidateId == _candidateId)
				return i;
		}

		return -1;
	}

	public static bool IsAvailable(IReadOnlyList<WeaponPositionCandidate> _candidates, int _candidateId)
	{
		int index = IndexOfCandidate(_candidates, _candidateId);
		return index >= 0 && _candidates[index].Available;
	}

	public static RankFallbackFailureReason Classify(
		int _fromCandidateId,
		bool _fromAvailable,
		int _deniedBeforeSelect,
		bool _selected,
		int _selectedCandidateId)
	{
		if (_fromCandidateId == 0)
			return RankFallbackFailureReason.None;
		if (!_fromAvailable)
			return RankFallbackFailureReason.PreferredInvalid;
		if (_deniedBeforeSelect > 0)
			return RankFallbackFailureReason.ReservationDenied;
		if (_selected && _selectedCandidateId == _fromCandidateId)
			return RankFallbackFailureReason.Reevaluation;
		if (_selected)
			return RankFallbackFailureReason.Reevaluation;
		return RankFallbackFailureReason.PositionUnavailable;
	}

	public static string FormatTelemetry(
		string _unitSlot,
		string _rankName,
		string _weaponName,
		in RankBehaviourProfile _rank,
		in RankFallbackDecision _decision)
	{
		return
			"unit=" + _unitSlot +
			" rank=" + (string.IsNullOrEmpty(_rankName) ? _rank.Kind.ToString() : _rankName) +
			" weapon=" + (string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName) +
			" fromCandidate=" + _decision.FromCandidateId +
			" failureReason=" + _decision.FailureReason +
			" selectedFallback=" + _decision.SelectedCandidateId +
			" fallbackRank=" + _decision.FallbackRank +
			" reEvaluation=" + (_decision.ReEvaluation ? "1" : "0") +
			" kept=" + (_decision.KeptCurrent ? "1" : "0") +
			" oscillationBlocked=" + (_decision.OscillationBlocked ? "1" : "0");
	}

	public static void Log(
		Component _actor,
		string _rankName,
		string _weaponName,
		in RankBehaviourProfile _rank,
		in RankFallbackDecision _decision)
	{
		if (_decision.FailureReason == RankFallbackFailureReason.None && !_decision.ReEvaluation)
			return;

		bool fallback = _decision.FailureReason == RankFallbackFailureReason.PreferredInvalid ||
		                _decision.FailureReason == RankFallbackFailureReason.ReservationDenied ||
		                _decision.FailureReason == RankFallbackFailureReason.PositionUnavailable;
		if (fallback)
		{
			UnitDiagnosticCounters.NoteRankFallbackApplied();
			UnitDiagnosticCounters.AddPosition("RankFallbackCount");
			UnitDiagnosticLog.Write(
				_actor,
				UnitActionLog.RankFallback,
				FormatTelemetry(UnitActionLog.Slot(_actor), _rankName, _weaponName, in _rank, in _decision));
		}

		if (_decision.ReEvaluation)
		{
			UnitDiagnosticCounters.NoteRankFallbackApplied();
			UnitDiagnosticCounters.AddPosition("RankReevaluationCount");
			UnitDiagnosticLog.Write(
				_actor,
				UnitActionLog.RankReevaluation,
				FormatTelemetry(UnitActionLog.Slot(_actor), _rankName, _weaponName, in _rank, in _decision));
		}

		if (!_decision.KeptCurrent && _decision.SelectedCandidateId != 0 &&
		    _decision.FromCandidateId != 0 &&
		    _decision.FromCandidateId != _decision.SelectedCandidateId)
			UnitDiagnosticCounters.AddPosition("RankRepositionCount");

		if (_decision.OscillationDetected)
			UnitDiagnosticCounters.AddPosition("RankOscillationCount");
	}
	#endregion
}

/// <summary>
/// #15B.3 one production selection after Weapon preference + Rank quality + reservation.
/// Does not recompute scores. Does not create candidates.
/// </summary>
public readonly struct WeaponRankPositionDecision
{
	#region Public Fields
	public readonly int CandidateCount;
	public readonly int SelectedCandidateId;
	public readonly float WeaponPreference;
	public readonly float RankInfluence;
	public readonly bool ReEvaluation;
	public readonly WeaponTacticalReservationOutcome ReservationResult;
	#endregion

	#region Constructors
	public WeaponRankPositionDecision(
		int _candidateCount,
		int _selectedCandidateId,
		float _weaponPreference,
		float _rankInfluence,
		bool _reEvaluation,
		WeaponTacticalReservationOutcome _reservationResult)
	{
		CandidateCount = _candidateCount;
		SelectedCandidateId = _selectedCandidateId;
		WeaponPreference = _weaponPreference;
		RankInfluence = _rankInfluence;
		ReEvaluation = _reEvaluation;
		ReservationResult = _reservationResult;
	}
	#endregion
}

/// <summary>
/// #15B.3 compact chain telemetry. Weapon and Rank stay independent Frozen layers.
/// </summary>
public static class WeaponRankPositionDecisionLog
{
	#region Public Methods
	public static string FormatTelemetry(
		string _unitSlot,
		string _weaponName,
		in WeaponTacticalProfile _weapon,
		string _rankName,
		in RankBehaviourProfile _rank,
		in WeaponRankPositionDecision _decision)
	{
		return
			"unit=" + _unitSlot +
			" weapon=" + (string.IsNullOrEmpty(_weaponName) ? "none" : _weaponName) +
			" weaponRole=" + _weapon.Role +
			" rank=" + (string.IsNullOrEmpty(_rankName) ? _rank.Kind.ToString() : _rankName) +
			" rankProfile=" + _rank.Kind +
			" candidateCount=" + _decision.CandidateCount +
			" selectedCandidate=" + _decision.SelectedCandidateId +
			" weaponPreference=" + UnitActionLog.F2(_decision.WeaponPreference) +
			" rankInfluence=" + UnitActionLog.F2(_decision.RankInfluence) +
			" reEvaluation=" + (_decision.ReEvaluation ? "1" : "0") +
			" reservationResult=" + _decision.ReservationResult;
	}

	public static void Log(
		Component _actor,
		string _weaponName,
		in WeaponTacticalProfile _weapon,
		string _rankName,
		in RankBehaviourProfile _rank,
		in WeaponRankPositionDecision _decision)
	{
		UnitDiagnosticCounters.NoteWeaponRankPositionDecisionApplied();
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.WeaponRankPositionDecision,
			FormatTelemetry(
				UnitActionLog.Slot(_actor),
				_weaponName,
				in _weapon,
				_rankName,
				in _rank,
				in _decision));
	}
	#endregion
}
