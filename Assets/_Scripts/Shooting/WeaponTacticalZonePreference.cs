using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15A.1 thin bridge: WeaponTacticalProfile → preference ranking over allowed zone candidates.
/// Does not call ZonePositionSolver, ThreatDirection, DesiredFacing, or Exposure.
/// </summary>
public static class WeaponTacticalZonePreference
{
	#region Public Methods
	public static int Select(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates)
	{
		return WeaponTacticalPositionPreference.Select(in _profile, _candidates);
	}

	public static int Rank(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _order)
	{
		return WeaponTacticalPositionPreference.Rank(in _profile, _candidates, _order);
	}

	public static int SelectReserved(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		System.Func<int, bool> _tryReserveAtIndex)
	{
		return WeaponTacticalPositionPreference.SelectReserved(
			in _profile, _candidates, _rankScratch, _tryReserveAtIndex);
	}

	public static WeaponPositionPreference Evaluate(
		in WeaponTacticalProfile _profile,
		in WeaponPositionCandidate _candidate)
	{
		return WeaponTacticalPositionPreference.Evaluate(in _profile, in _candidate);
	}

	public static string FormatTelemetry(
		string _unitSlot,
		string _weaponName,
		in WeaponTacticalProfile _profile,
		in WeaponPositionCandidate _candidate,
		in WeaponPositionPreference _preference,
		bool _selected)
	{
		return
			"unit=" + _unitSlot +
			" weapon=" + _weaponName +
			" role=" + _profile.Role +
			" candidate=" + _candidate.CandidateId +
			" distanceBand=" + _candidate.DistanceBand +
			" distanceFit=" + UnitActionLog.F2(_preference.DistanceFit) +
			" sectorFit=" + UnitActionLog.F2(_preference.SectorFit) +
			" losFit=" + UnitActionLog.F2(_preference.LOSFit) +
			" cqbFit=" + UnitActionLog.F2(_preference.CQBFit) +
			" stabilityFit=" + UnitActionLog.F2(_preference.StabilityFit) +
			" strength=" + UnitActionLog.F2(_profile.PreferenceStrength) +
			" finalPreference=" + UnitActionLog.F2(_preference.Score) +
			" selected=" + (_selected ? "1" : "0");
	}

	public static void LogSelection(
		Component _actor,
		string _weaponName,
		in WeaponTacticalProfile _profile,
		in WeaponPositionCandidate _candidate,
		in WeaponPositionPreference _preference)
	{
		UnitDiagnosticCounters.AddPosition("WeaponPositionPreferenceEmitted");
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.WeaponPositionPreference,
			FormatTelemetry(UnitActionLog.Slot(_actor), _weaponName, in _profile, in _candidate,
				in _preference, true));
	}
	#endregion
}
