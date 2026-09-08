using System;
using UnityEngine;

/// <summary>
/// #13.2D.3 diagnostic input identity. Not a production log record. Solve() does not emit this.
/// </summary>
public readonly struct ZonePositionSolveSignature : IEquatable<ZonePositionSolveSignature>
{
	#region Public Fields
	public readonly int SurfaceId;
	public readonly int GeometryVersion;
	public readonly Vector3 ThreatDirection;
	public readonly ThreatDirectionState ThreatState;
	public readonly int UnitId;
	public readonly float CapsuleRadius;
	public readonly float CapsuleHeight;
	public readonly float ClearanceMeters;
	public readonly float PreferredStandoffMeters;
	public readonly int NavContextVersion;
	#endregion

	#region Constructors
	public ZonePositionSolveSignature(
		int _surfaceId,
		int _geometryVersion,
		Vector3 _threatDirection,
		ThreatDirectionState _threatState,
		int _unitId,
		float _capsuleRadius,
		float _capsuleHeight,
		float _clearanceMeters,
		float _preferredStandoffMeters,
		int _navContextVersion)
	{
		SurfaceId = _surfaceId;
		GeometryVersion = _geometryVersion;
		ThreatDirection = _threatDirection;
		ThreatState = _threatState;
		UnitId = _unitId;
		CapsuleRadius = _capsuleRadius;
		CapsuleHeight = _capsuleHeight;
		ClearanceMeters = _clearanceMeters;
		PreferredStandoffMeters = _preferredStandoffMeters;
		NavContextVersion = _navContextVersion;
	}
	#endregion

	#region Public Methods
	public static ZonePositionSolveSignature From(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav)
	{
		int surfaceId = _zone != null ? _zone.ZoneId : 0;
		int geometryVersion = _zone != null ? _zone.GeometryVersion : 0;
		return new ZonePositionSolveSignature(
			surfaceId,
			geometryVersion,
			_threat.Direction,
			_threat.State,
			_unit.UnitId,
			_unit.CapsuleRadius,
			_unit.CapsuleHeight,
			_unit.ClearanceMeters,
			_unit.PreferredStandoffMeters,
			NavVersion(in _nav));
	}

	public static int NavVersion(in ZonePositionNavContext _nav)
	{
		if (!_nav.HasQuery)
			return 0;
		if (!_nav.MeshAvailable)
			return 1;
		return _nav.Sampler != null ? 3 : 2;
	}

	public string Format()
	{
		return "surface=" + SurfaceId +
		       " geom=" + GeometryVersion +
		       " threat=" + UnitActionLog.Vec(ThreatDirection) +
		       " threatState=" + ThreatState +
		       " unit=" + UnitId +
		       " radius=" + CapsuleRadius.ToString("0.###") +
		       " height=" + CapsuleHeight.ToString("0.###") +
		       " clearance=" + ClearanceMeters.ToString("0.###") +
		       " standoff=" + PreferredStandoffMeters.ToString("0.###") +
		       " nav=" + NavContextVersion;
	}

	public bool Equals(ZonePositionSolveSignature _other)
	{
		return SurfaceId == _other.SurfaceId &&
		       GeometryVersion == _other.GeometryVersion &&
		       ThreatDirection == _other.ThreatDirection &&
		       ThreatState == _other.ThreatState &&
		       UnitId == _other.UnitId &&
		       CapsuleRadius.Equals(_other.CapsuleRadius) &&
		       CapsuleHeight.Equals(_other.CapsuleHeight) &&
		       ClearanceMeters.Equals(_other.ClearanceMeters) &&
		       PreferredStandoffMeters.Equals(_other.PreferredStandoffMeters) &&
		       NavContextVersion == _other.NavContextVersion;
	}

	public override bool Equals(object _obj)
	{
		return _obj is ZonePositionSolveSignature other && Equals(other);
	}

	public override int GetHashCode()
	{
		unchecked
		{
			int hash = SurfaceId;
			hash = (hash * 397) ^ GeometryVersion;
			hash = (hash * 397) ^ ThreatDirection.GetHashCode();
			hash = (hash * 397) ^ (int)ThreatState;
			hash = (hash * 397) ^ UnitId;
			hash = (hash * 397) ^ CapsuleRadius.GetHashCode();
			hash = (hash * 397) ^ CapsuleHeight.GetHashCode();
			hash = (hash * 397) ^ ClearanceMeters.GetHashCode();
			hash = (hash * 397) ^ PreferredStandoffMeters.GetHashCode();
			hash = (hash * 397) ^ NavContextVersion;
			return hash;
		}
	}

	public static bool operator ==(ZonePositionSolveSignature _left, ZonePositionSolveSignature _right)
	{
		return _left.Equals(_right);
	}

	public static bool operator !=(ZonePositionSolveSignature _left, ZonePositionSolveSignature _right)
	{
		return !_left.Equals(_right);
	}
	#endregion
}
