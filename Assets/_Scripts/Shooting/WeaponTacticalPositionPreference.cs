using System;
using System.Collections.Generic;

/// <summary>
/// #15A.2 runtime preference evaluator. Ranks already-valid Zone candidates.
/// Does not create positions, does not emit NoPosition, does not call ZonePositionSolver.
/// Mapping stays in <see cref="WeaponTacticalProfiles.FromWeapon"/>. Rank is not an input.
/// </summary>
public static class WeaponTacticalPositionPreference
{
	#region Public Methods
	public static WeaponPositionPreference Evaluate(
		in WeaponTacticalProfile _profile,
		in WeaponPositionCandidate _candidate)
	{
		return WeaponPositionPreferenceEvaluator.Evaluate(in _profile, in _candidate);
	}

	public static int Select(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates)
	{
		return WeaponPositionPreferenceEvaluator.Select(in _profile, _candidates);
	}

	public static int Rank(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _order)
	{
		return WeaponPositionPreferenceEvaluator.Rank(in _profile, _candidates, _order);
	}

	public static int SelectReserved(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		Func<int, bool> _tryReserveAtIndex)
	{
		return WeaponPositionPreferenceEvaluator.SelectReserved(
			in _profile, _candidates, _rankScratch, _tryReserveAtIndex);
	}
	#endregion
}
