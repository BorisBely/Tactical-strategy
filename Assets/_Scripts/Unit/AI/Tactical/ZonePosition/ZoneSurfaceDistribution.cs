using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2F.3 why a unit received this distribution outcome. Not CoverScore.
/// </summary>
public enum ZoneSurfaceDistributionReason
{
	None = 0,
	GrantedPreferred = 1,
	GrantedAlternative = 2,
	DeniedNoSpace = 3,
	NoDesiredPosition = 4,
	InvalidRequest = 5
}

/// <summary>
/// One unit asking for a place on a Surface. Sequence then UnitId for arbitration.
/// </summary>
public readonly struct ZoneSurfaceDistributionMember
{
	#region Public Fields
	public readonly ZonePositionUnitContext Unit;
	public readonly int Sequence;
	public readonly int DestinationVersion;
	public readonly float FootprintRadius;
	#endregion

	#region Constructors
	public ZoneSurfaceDistributionMember(
		in ZonePositionUnitContext _unit,
		int _sequence = 0,
		int _destinationVersion = 1,
		float _footprintRadius = 0f)
	{
		Unit = _unit;
		Sequence = _sequence;
		DestinationVersion = _destinationVersion > 0 ? _destinationVersion : 1;
		FootprintRadius = Mathf.Max(0f, _footprintRadius);
	}
	#endregion
}

/// <summary>
/// Per-unit outcome. DesiredPosition, Reservation, AlternativePosition, Occupied stay distinct.
/// </summary>
public readonly struct ZoneSurfaceDistributionUnitResult
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int Attempt;
	public readonly Vector3 PreferredPosition;
	public readonly Vector3 SelectedPosition;
	public readonly bool Granted;
	public readonly int ExclusionCount;
	public readonly ZonePositionResult Position;
	public readonly ZoneReservationResult Reservation;
	public readonly ZoneSurfaceDistributionReason Reason;
	#endregion

	#region Constructors
	public ZoneSurfaceDistributionUnitResult(
		int _unitId,
		int _attempt,
		Vector3 _preferredPosition,
		Vector3 _selectedPosition,
		bool _granted,
		int _exclusionCount,
		in ZonePositionResult _position,
		in ZoneReservationResult _reservation,
		ZoneSurfaceDistributionReason _reason)
	{
		UnitId = _unitId;
		Attempt = _attempt;
		PreferredPosition = _preferredPosition;
		SelectedPosition = _selectedPosition;
		Granted = _granted;
		ExclusionCount = _exclusionCount;
		Position = _position;
		Reservation = _reservation;
		Reason = _reason;
	}
	#endregion
}

/// <summary>
/// Batch outcome for one Surface. Capacity is geometric, not a formation size.
/// </summary>
public readonly struct ZoneSurfaceDistributionResult
{
	#region Public Fields
	public readonly int ZoneId;
	public readonly int GrantedCount;
	public readonly int DeniedCount;
	public readonly int CapacityUsed;
	public readonly ZoneSurfaceDistributionUnitResult[] Units;
	#endregion

	#region Constructors
	public ZoneSurfaceDistributionResult(
		int _zoneId,
		int _grantedCount,
		int _deniedCount,
		ZoneSurfaceDistributionUnitResult[] _units)
	{
		ZoneId = _zoneId;
		GrantedCount = _grantedCount;
		DeniedCount = _deniedCount;
		CapacityUsed = _grantedCount;
		Units = _units ?? System.Array.Empty<ZoneSurfaceDistributionUnitResult>();
	}
	#endregion

	#region Public Methods
	public bool TryGetUnit(int _unitId, out ZoneSurfaceDistributionUnitResult _result)
	{
		_result = default;
		for (int i = 0; i < Units.Length; i++)
		{
			if (Units[i].UnitId != _unitId)
				continue;
			_result = Units[i];
			return true;
		}

		return false;
	}
	#endregion
}

/// <summary>
/// #13.2F.3 conflict coordination. SurfaceSolver stays individual.
/// Reservation Board reports overlap. This type requests an alternative on the same Surface.
/// Not Group AI. Not Formation. Does not Move, Adapt destination, or occupy cover.
/// </summary>
public sealed class ZoneSurfaceDistribution
{
	#region Nested
	private sealed class PendingMember
	{
		public ZoneSurfaceDistributionMember Member;
		public int SourceIndex;
	}
	#endregion

	#region Private Fields
	private readonly List<PendingMember> m_Sorted = new List<PendingMember>(16);
	private readonly List<ZoneSurfaceDistributionUnitResult> m_Results =
		new List<ZoneSurfaceDistributionUnitResult>(16);
	#endregion

	#region Public Methods
	public ZoneSurfaceDistributionResult Allocate(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		ZonePositionUnitContext[] _units,
		in ZonePositionNavContext _nav,
		ZoneReservationBoard _board,
		float _now,
		Component _logActor = null)
	{
		return Allocate(
			_zone,
			in _threat,
			ToMembers(_units),
			in _nav,
			_board,
			_now,
			ZonePositionSurfaceProfile.Default,
			_logActor);
	}

	public ZoneSurfaceDistributionResult Allocate(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		ZoneSurfaceDistributionMember[] _members,
		in ZonePositionNavContext _nav,
		ZoneReservationBoard _board,
		float _now,
		Component _logActor = null)
	{
		return Allocate(
			_zone,
			in _threat,
			_members,
			in _nav,
			_board,
			_now,
			ZonePositionSurfaceProfile.Default,
			_logActor);
	}

	public ZoneSurfaceDistributionResult Allocate(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		ZoneSurfaceDistributionMember[] _members,
		in ZonePositionNavContext _nav,
		ZoneReservationBoard _board,
		float _now,
		ZonePositionSurfaceProfile _profile,
		Component _logActor = null)
	{
		m_Results.Clear();
		int zoneId = _zone != null ? _zone.ZoneId : 0;
		if (_zone == null || _board == null)
		{
			ZoneSurfaceDistributionResult empty = new ZoneSurfaceDistributionResult(
				zoneId, 0, 0, System.Array.Empty<ZoneSurfaceDistributionUnitResult>());
			ZoneSurfaceDistributionLog.EmitSummary(_logActor, in empty);
			return empty;
		}

		BuildSorted(_members);
		for (int i = 0; i < m_Sorted.Count; i++)
			m_Results.Add(AllocateOne(_zone, in _threat, m_Sorted[i].Member, in _nav, _board, _now, _profile, _logActor));

		int granted = 0;
		int denied = 0;
		for (int i = 0; i < m_Results.Count; i++)
		{
			if (m_Results[i].Granted)
				granted++;
			else
				denied++;
		}

		var result = new ZoneSurfaceDistributionResult(zoneId, granted, denied, m_Results.ToArray());
		ZoneSurfaceDistributionLog.EmitSummary(_logActor, in result);
		return result;
	}
	#endregion

	#region Private Methods
	private static ZoneSurfaceDistributionMember[] ToMembers(ZonePositionUnitContext[] _units)
	{
		if (_units == null || _units.Length == 0)
			return System.Array.Empty<ZoneSurfaceDistributionMember>();
		var members = new ZoneSurfaceDistributionMember[_units.Length];
		for (int i = 0; i < _units.Length; i++)
			members[i] = new ZoneSurfaceDistributionMember(_units[i]);
		return members;
	}

	private void BuildSorted(ZoneSurfaceDistributionMember[] _members)
	{
		m_Sorted.Clear();
		if (_members == null)
			return;
		for (int i = 0; i < _members.Length; i++)
		{
			m_Sorted.Add(new PendingMember
			{
				Member = _members[i],
				SourceIndex = i
			});
		}

		m_Sorted.Sort(ComparePending);
	}

	private static int ComparePending(PendingMember _a, PendingMember _b)
	{
		int arbitration = ZoneReservationBoard.CompareArbitration(
			_a.Member.Sequence,
			_a.Member.Unit.UnitId,
			_b.Member.Sequence,
			_b.Member.Unit.UnitId);
		if (arbitration != 0)
			return arbitration;
		return _a.SourceIndex.CompareTo(_b.SourceIndex);
	}

	private static ZoneSurfaceDistributionUnitResult AllocateOne(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZoneSurfaceDistributionMember _member,
		in ZonePositionNavContext _nav,
		ZoneReservationBoard _board,
		float _now,
		ZonePositionSurfaceProfile _profile,
		Component _logActor)
	{
		int unitId = _member.Unit.UnitId;
		float radius = _member.FootprintRadius > 0f
			? _member.FootprintRadius
			: _board.FootprintRadius;
		int destVersion = _member.DestinationVersion;

		ZonePositionResult preferred = ZonePositionSolver.Solve(
			_zone,
			in _threat,
			in _member.Unit,
			in _nav,
			_profile,
			PositionExclusion.None);
		Vector3 preferredPos = preferred.HasDesiredPosition ? preferred.DesiredPosition : Vector3.zero;

		if (!preferred.HasDesiredPosition)
		{
			ZoneReservationResult noPos = Deny(
				unitId,
				_zone.ZoneId,
				_zone.GeometryVersion,
				destVersion,
				Vector3.zero,
				ZoneReservationReason.DeniedNoDesiredPosition);
			var failed = new ZoneSurfaceDistributionUnitResult(
				unitId,
				1,
				Vector3.zero,
				Vector3.zero,
				false,
				0,
				in preferred,
				in noPos,
				ZoneSurfaceDistributionReason.NoDesiredPosition);
			ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in failed);
			return failed;
		}

		ZoneReservationResult firstGrant = _board.TryGrant(
			ZoneReservationRequest.Valid(
				unitId,
				_zone.ZoneId,
				_zone.GeometryVersion,
				destVersion,
				preferred.DesiredPosition,
				radius,
				_member.Sequence),
			_now,
			_logActor);
		if (firstGrant.Granted)
		{
			var granted = new ZoneSurfaceDistributionUnitResult(
				unitId,
				1,
				preferredPos,
				firstGrant.DesiredPosition,
				true,
				0,
				in preferred,
				in firstGrant,
				ZoneSurfaceDistributionReason.GrantedPreferred);
			ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in granted);
			return granted;
		}

		if (firstGrant.Reason != ZoneReservationReason.DeniedOverlap)
		{
			var other = new ZoneSurfaceDistributionUnitResult(
				unitId,
				1,
				preferredPos,
				Vector3.zero,
				false,
				0,
				in preferred,
				in firstGrant,
				firstGrant.Reason == ZoneReservationReason.DeniedInvalidRequest
					? ZoneSurfaceDistributionReason.InvalidRequest
					: ZoneSurfaceDistributionReason.DeniedNoSpace);
			ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in other);
			return other;
		}

		PositionExclusion exclusion = _board.CreateExclusion(_zone.ZoneId, unitId, radius);
		ZonePositionResult alternative = ZonePositionSolver.Solve(
			_zone,
			in _threat,
			in _member.Unit,
			in _nav,
			_profile,
			in exclusion);
		if (!alternative.HasDesiredPosition)
		{
			ZoneReservationResult noSpace = Deny(
				unitId,
				_zone.ZoneId,
				_zone.GeometryVersion,
				destVersion,
				preferredPos,
				ZoneReservationReason.DeniedNoSpace);
			var denied = new ZoneSurfaceDistributionUnitResult(
				unitId,
				2,
				preferredPos,
				Vector3.zero,
				false,
				exclusion.Count,
				in alternative,
				in noSpace,
				ZoneSurfaceDistributionReason.DeniedNoSpace);
			ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in denied);
			return denied;
		}

		ZoneReservationResult secondGrant = _board.TryGrant(
			ZoneReservationRequest.Valid(
				unitId,
				_zone.ZoneId,
				_zone.GeometryVersion,
				destVersion,
				alternative.DesiredPosition,
				radius,
				_member.Sequence),
			_now,
			_logActor);
		if (secondGrant.Granted)
		{
			var altGranted = new ZoneSurfaceDistributionUnitResult(
				unitId,
				2,
				preferredPos,
				secondGrant.DesiredPosition,
				true,
				exclusion.Count,
				in alternative,
				in secondGrant,
				ZoneSurfaceDistributionReason.GrantedAlternative);
			ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in altGranted);
			return altGranted;
		}

		ZoneReservationResult stillDenied = Deny(
			unitId,
			_zone.ZoneId,
			_zone.GeometryVersion,
			destVersion,
			alternative.DesiredPosition,
			ZoneReservationReason.DeniedNoSpace);
		var failedAlt = new ZoneSurfaceDistributionUnitResult(
			unitId,
			2,
			preferredPos,
			Vector3.zero,
			false,
			exclusion.Count,
			in alternative,
			in stillDenied,
			ZoneSurfaceDistributionReason.DeniedNoSpace);
		ZoneSurfaceDistributionLog.Emit(_logActor, _zone, in failedAlt);
		return failedAlt;
	}

	private static ZoneReservationResult Deny(
		int _unitId,
		int _zoneId,
		int _geometryVersion,
		int _destinationVersion,
		Vector3 _desired,
		ZoneReservationReason _reason)
	{
		return new ZoneReservationResult(
			false,
			0,
			_unitId,
			_zoneId,
			_geometryVersion,
			_destinationVersion,
			_desired,
			default,
			_reason,
			ZoneReservationPhase.None,
			0,
			0);
	}
	#endregion
}
