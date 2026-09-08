using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #15A.1 one allowed position option offered to the preference layer. Produced OUTSIDE the
/// frozen ZonePositionSolver (solver stays «где физически можно стоять»). DistanceBand reuses
/// the existing WeaponFireDisciplineDistanceBand; real meters stay in the weapon model.
/// </summary>
public readonly struct WeaponPositionCandidate
{
	#region Public Fields
	public readonly int CandidateId;
	public readonly Vector3 Position;
	public readonly WeaponFireDisciplineDistanceBand DistanceBand;
	public readonly WeaponTacticalSectorWidth SectorWidth;
	/// <summary>0..1 how stable the LOS from this position is.</summary>
	public readonly float LOSStability;
	/// <summary>True when the position is a close corner / room spot.</summary>
	public readonly bool IsCQB;
	/// <summary>0..1 how stable a firing position this is (not reservation, not movement).</summary>
	public readonly float Stability;
	/// <summary>False when reserved / invalid / unavailable — the candidate stays rankable but is skipped.</summary>
	public readonly bool Available;
	/// <summary>#16.1 origin of this candidate. Formation is preference, not a hard lock.</summary>
	public readonly TacticalCandidateSource Source;
	#endregion

	#region Constructors
	public WeaponPositionCandidate(
		int _candidateId,
		Vector3 _position,
		WeaponFireDisciplineDistanceBand _distanceBand,
		WeaponTacticalSectorWidth _sectorWidth,
		float _losStability,
		bool _isCQB,
		float _stability,
		bool _available,
		TacticalCandidateSource _source = TacticalCandidateSource.Tactical)
	{
		CandidateId = _candidateId;
		Position = _position;
		DistanceBand = _distanceBand;
		SectorWidth = _sectorWidth;
		LOSStability = Mathf.Clamp01(_losStability);
		IsCQB = _isCQB;
		Stability = Mathf.Clamp01(_stability);
		Available = _available;
		Source = _source;
	}
	#endregion
}

/// <summary>
/// #15A.1 immutable preference evaluation of ONE candidate for ONE WeaponTacticalProfile.
/// This is a preference estimate, not a final tactical decision. Never forbids: a low score
/// means lower ranking, the candidate remains usable.
/// </summary>
public readonly struct WeaponPositionPreference
{
	#region Public Fields
	public readonly float Score;
	public readonly float DistanceFit;
	public readonly float SectorFit;
	public readonly float LOSFit;
	public readonly float CQBFit;
	public readonly float StabilityFit;
	public readonly bool Valid;
	#endregion

	#region Constructors
	public WeaponPositionPreference(
		float _score,
		float _distanceFit,
		float _sectorFit,
		float _losFit,
		float _cqbFit,
		float _stabilityFit)
	{
		Score = Mathf.Clamp01(_score);
		DistanceFit = Mathf.Clamp01(_distanceFit);
		SectorFit = Mathf.Clamp01(_sectorFit);
		LOSFit = Mathf.Clamp01(_losFit);
		CQBFit = Mathf.Clamp01(_cqbFit);
		StabilityFit = Mathf.Clamp01(_stabilityFit);
		Valid = true;
	}
	#endregion

	#region Public Properties
	public static WeaponPositionPreference Invalid => default;
	#endregion
}

/// <summary>
/// #15A.1 pure preference layer: profile × candidate → preference, and best-available selection.
/// No Zone solver changes, no new universal CoverScore, no ThreatDirection / DesiredFacing /
/// Exposure / G6 / Readiness / RoE access. Rank is NOT an input (#15B).
/// Inputs: PreferredDistance, PreferredSectorWidth, PreferredLOSStability, CQBSuitability,
/// PositionStabilityPreference, PreferenceStrength. strength 0 → NeutralScore; strength 1 →
/// full preference, still never a restriction.
/// </summary>
public static class WeaponPositionPreferenceEvaluator
{
	#region Constants
	public const float WeightDistance = 0.30f;
	public const float WeightSector = 0.15f;
	public const float WeightLOS = 0.20f;
	public const float WeightCQB = 0.20f;
	public const float WeightStability = 0.15f;
	public const float NeutralScore = 0.5f;
	#endregion

	#region Public Methods
	public static WeaponPositionPreference Evaluate(
		in WeaponTacticalProfile _profile,
		in WeaponPositionCandidate _candidate)
	{
		float distanceFit = DistanceFit(in _profile, _candidate.DistanceBand);
		float sectorFit = SectorFit(in _profile, _candidate.SectorWidth);
		float losFit = Mathf.Lerp(
			NeutralScore,
			_candidate.LOSStability,
			Mathf.Clamp01(_profile.PreferredLOSStability));
		float cqbFit = _candidate.IsCQB ? _profile.CQBSuitability : _profile.OpenAreaSuitability;
		float stabilityFit = Mathf.Lerp(
			NeutralScore,
			_candidate.Stability,
			Mathf.Clamp01(_profile.PositionStabilityPreference));
		float weighted =
			WeightDistance * distanceFit +
			WeightSector * sectorFit +
			WeightLOS * losFit +
			WeightCQB * cqbFit +
			WeightStability * stabilityFit;
		float score = Mathf.Lerp(NeutralScore, weighted, Mathf.Clamp01(_profile.PreferenceStrength));
		return new WeaponPositionPreference(score, distanceFit, sectorFit, losFit, cqbFit, stabilityFit);
	}

	/// <summary>
	/// Best AVAILABLE candidate by preference score. Ties resolve to the earliest candidate in
	/// the given order (deterministic). Returns -1 when nothing is available — never NoPosition
	/// because of a preference: an unavailable preferred candidate simply falls through to the
	/// next ranked one.
	/// </summary>
	public static int Select(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates)
	{
		if (_candidates == null || _candidates.Count == 0)
			return -1;

		int best = -1;
		float bestScore = float.NegativeInfinity;
		for (int i = 0; i < _candidates.Count; i++)
		{
			if (!_candidates[i].Available)
				continue;
			WeaponPositionCandidate candidate = _candidates[i];
			WeaponPositionPreference preference = Evaluate(in _profile, in candidate);
			if (preference.Score > bestScore)
			{
				bestScore = preference.Score;
				best = i;
			}
		}

		return best;
	}

	/// <summary>
	/// Deterministic ranking of AVAILABLE candidates: higher score first, then original index.
	/// Identical input → identical order. Never uses Random or HashSet iteration.
	/// Unavailable candidates are omitted (they stay invalid; preference does not resurrect them).
	/// </summary>
	public static int Rank(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _order)
	{
		if (_order == null)
			return 0;
		_order.Clear();
		if (_candidates == null || _candidates.Count == 0)
			return 0;

		for (int i = 0; i < _candidates.Count; i++)
		{
			if (!_candidates[i].Available)
				continue;
			_order.Add(i);
		}

		int count = _order.Count;
		if (count <= 1)
			return count;

		float[] scores = new float[_candidates.Count];
		for (int i = 0; i < count; i++)
		{
			int index = _order[i];
			WeaponPositionCandidate candidate = _candidates[index];
			scores[index] = Evaluate(in _profile, in candidate).Score;
		}

		for (int i = 1; i < count; i++)
		{
			int key = _order[i];
			float keyScore = scores[key];
			int j = i - 1;
			while (j >= 0)
			{
				int other = _order[j];
				float otherScore = scores[other];
				bool keyFirst = keyScore > otherScore + 0.00001f ||
				                (Mathf.Abs(keyScore - otherScore) <= 0.00001f && key < other);
				if (!keyFirst)
					break;
				_order[j + 1] = other;
				j--;
			}

			_order[j + 1] = key;
		}

		return count;
	}

	/// <summary>
	/// Rank then attempt reservation in that order. A denied preferred candidate is skipped;
	/// never NoPosition solely because the role liked a blocked spot.
	/// </summary>
	public static int SelectReserved(
		in WeaponTacticalProfile _profile,
		IReadOnlyList<WeaponPositionCandidate> _candidates,
		List<int> _rankScratch,
		System.Func<int, bool> _tryReserveAtIndex)
	{
		if (_tryReserveAtIndex == null)
			return Select(in _profile, _candidates);
		Rank(in _profile, _candidates, _rankScratch);
		if (_rankScratch == null)
			return -1;
		for (int i = 0; i < _rankScratch.Count; i++)
		{
			int index = _rankScratch[i];
			if (_tryReserveAtIndex(index))
				return index;
		}

		return -1;
	}
	#endregion

	#region Private Methods
	private static float DistanceFit(in WeaponTacticalProfile _profile, WeaponFireDisciplineDistanceBand _band)
	{
		int preferred = PreferredBandValue(_profile.PreferredDistance);
		int diff = Mathf.Abs((int)_band - preferred);
		return Mathf.Clamp01(1f - diff * 0.34f);
	}

	private static float SectorFit(in WeaponTacticalProfile _profile, WeaponTacticalSectorWidth _width)
	{
		int diff = Mathf.Abs((int)_width - (int)_profile.PreferredSectorWidth);
		return Mathf.Clamp01(1f - diff * 0.4f);
	}

	private static int PreferredBandValue(WeaponTacticalDistance _distance)
	{
		return _distance switch
		{
			WeaponTacticalDistance.Near => (int)WeaponFireDisciplineDistanceBand.Near,
			WeaponTacticalDistance.Far => (int)WeaponFireDisciplineDistanceBand.Far,
			_ => (int)WeaponFireDisciplineDistanceBand.Mid
		};
	}
	#endregion
}
