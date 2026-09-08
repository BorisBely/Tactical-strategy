using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15A.2 physically valid zone options for preference ranking.
/// Calls the frozen <see cref="ZonePositionSolver"/> as-is — does not invent stand points
/// and does not turn a role into NoPosition. Preference never runs before this list exists.
/// </summary>
public static class WeaponTacticalZoneOptions
{
	#region Constants
	public const int MaxCandidates = 4;
	#endregion

	#region Public Methods
	public static void Collect(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in PositionExclusion _boardExclusion,
		List<ZoneReservationFootprint> _footprintScratch,
		List<ZonePositionResult> _results)
	{
		_results.Clear();
		if (_footprintScratch == null || _results == null || _zone == null)
			return;

		if (_boardExclusion.IsEmpty)
			_footprintScratch.Clear();
		else
			_boardExclusion.CopyTo(_footprintScratch);

		int zoneId = _zone.ZoneId;
		int ignoreUnitId = _unit.UnitId;
		float radius = ZoneReservationBoard.DefaultFootprintRadius;
		for (int i = 0; i < MaxCandidates; i++)
		{
			PositionExclusion exclusion = _footprintScratch.Count == 0
				? _boardExclusion
				: PositionExclusion.FromFootprints(zoneId, ignoreUnitId, radius, _footprintScratch);
			ZonePositionResult solved = ZonePositionSolver.Solve(
				_zone, in _threat, in _unit, in _nav, in exclusion);
			if (!solved.HasDesiredPosition)
				break;
			if (ContainsNear(_results, solved.DesiredPosition, 0.25f))
				break;
			_results.Add(solved);
			_footprintScratch.Add(new ZoneReservationFootprint(solved.DesiredPosition, radius));
		}
	}

	public static WeaponPositionCandidate ToCandidate(
		int _candidateId,
		in ZonePositionResult _result,
		in ThreatDirectionKnowledge _threat,
		Vector3 _unitPosition,
		WeaponDefinition _weapon,
		bool _available)
	{
		float workingRange = WeaponTacticalRuntimeBinding.WorkingRangeMeters(_weapon);
		Vector3 threatPoint = _unitPosition;
		if (_threat.HasValue)
			threatPoint = _unitPosition + _threat.Direction * workingRange;
		float distance = UnitDiagnosticCoverIdentity.PlanarDistance(_result.DesiredPosition, threatPoint);
		float normalized = WeaponFireDisciplineProfile.NormalizeDistance(distance, workingRange);
		WeaponFireDisciplineDistanceBand band = WeaponFireDisciplineProfile.ResolveBand(normalized, null);
		bool cqb = band == WeaponFireDisciplineDistanceBand.Close ||
		           band == WeaponFireDisciplineDistanceBand.Near;
		float los = 0.7f;
		float stability = 0.5f;
		if (_result.HasDesiredPosition)
		{
			if (_result.ExposureMode == ZoneExposureMode.Hidden)
			{
				los = 0.95f;
				stability = 0.85f;
			}
			else if (_result.ExposureMode == ZoneExposureMode.Peek)
			{
				los = 0.8f;
				stability = 0.65f;
			}
			else
			{
				los = 0.55f;
				stability = 0.35f;
			}
		}

		return new WeaponPositionCandidate(
			_candidateId,
			_result.DesiredPosition,
			band,
			WeaponTacticalSectorWidth.Standard,
			los,
			cqb,
			stability,
			_available);
	}

	public static void ToCandidates(
		IReadOnlyList<ZonePositionResult> _results,
		in ThreatDirectionKnowledge _threat,
		Vector3 _unitPosition,
		WeaponDefinition _weapon,
		List<WeaponPositionCandidate> _candidates)
	{
		_candidates.Clear();
		if (_results == null)
			return;
		for (int i = 0; i < _results.Count; i++)
		{
			if (!_results[i].HasDesiredPosition)
				continue;
			_candidates.Add(ToCandidate(i + 1, _results[i], in _threat, _unitPosition, _weapon, true));
		}
	}
	#endregion

	#region Private Methods
	private static bool ContainsNear(
		List<ZonePositionResult> _results,
		Vector3 _position,
		float _planarMeters)
	{
		float maxSq = _planarMeters * _planarMeters;
		for (int i = 0; i < _results.Count; i++)
		{
			if (CoverSpatialMath.PlanarDistanceSqr(_results[i].DesiredPosition, _position) <= maxSq)
				return true;
		}

		return false;
	}
	#endregion
}
