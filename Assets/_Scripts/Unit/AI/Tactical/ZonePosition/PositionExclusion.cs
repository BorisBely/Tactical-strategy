using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2F.3 runtime input: do not propose a stance that overlaps active reservations.
/// Not occupancy. Not a list of units. Solver stays an individual function.
/// </summary>
public readonly struct PositionExclusion
{
	#region Public Fields
	public readonly int ZoneId;
	public readonly int IgnoreUnitId;
	public readonly float CandidateRadius;
	#endregion

	#region Private Fields
	private readonly ZoneReservationFootprint[] m_Footprints;
	private readonly int m_Count;
	#endregion

	#region Constructors
	public PositionExclusion(
		int _zoneId,
		int _ignoreUnitId,
		float _candidateRadius,
		ZoneReservationFootprint[] _footprints)
	{
		ZoneId = _zoneId;
		IgnoreUnitId = _ignoreUnitId;
		CandidateRadius = Mathf.Max(0f, _candidateRadius);
		m_Footprints = _footprints;
		m_Count = _footprints != null ? _footprints.Length : 0;
	}
	#endregion

	#region Public Properties
	public static PositionExclusion None => default;

	public int Count => m_Count;

	public bool IsEmpty => m_Count <= 0;
	#endregion

	#region Public Methods
	public static PositionExclusion FromFootprints(
		int _zoneId,
		int _ignoreUnitId,
		float _candidateRadius,
		List<ZoneReservationFootprint> _footprints)
	{
		if (_footprints == null || _footprints.Count == 0)
			return None;
		return new PositionExclusion(
			_zoneId,
			_ignoreUnitId,
			_candidateRadius,
			_footprints.ToArray());
	}

	public bool AppliesTo(int _zoneId)
	{
		if (IsEmpty)
			return false;
		return ZoneId == 0 || ZoneId == _zoneId;
	}

	public float ResolvedRadius(float _fallback)
	{
		if (CandidateRadius > 0f)
			return CandidateRadius;
		return Mathf.Max(0.05f, _fallback);
	}

	public bool OverlapsPosition(Vector3 _world, float _radius)
	{
		if (IsEmpty)
			return false;
		float radius = _radius > 0f ? _radius : CandidateRadius;
		var candidate = new ZoneReservationFootprint(_world, radius);
		for (int i = 0; i < m_Count; i++)
		{
			if (candidate.Overlaps(in m_Footprints[i]))
				return true;
		}

		return false;
	}

	public int CopyTo(List<ZoneReservationFootprint> _dest)
	{
		if (_dest == null)
			return 0;
		_dest.Clear();
		if (IsEmpty)
			return 0;
		for (int i = 0; i < m_Count; i++)
			_dest.Add(m_Footprints[i]);
		return m_Count;
	}
	#endregion
}
