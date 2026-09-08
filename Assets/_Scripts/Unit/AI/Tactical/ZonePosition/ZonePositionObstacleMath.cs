using UnityEngine;

/// <summary>
/// #13.2D.5 Obstacle OBB math. One baked zone, four runtime sides. Not Edge / Corner / CoverPoint.
/// </summary>
public static class ZonePositionObstacleMath
{
	#region Constants
	private const float c_MinExtent = 0.05f;
	#endregion

	#region Public Methods
	public static bool HasBakeGeometry(ProtectionZone _zone)
	{
		if (_zone == null || _zone.GeometryType != ProtectionZoneType.Obstacle)
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.Axis, out _))
			return false;
		Vector3 extents = _zone.ObstacleExtents;
		return extents.x >= c_MinExtent && extents.z >= c_MinExtent;
	}

	public static bool TryCreateDomain(ProtectionZone _zone, out ObstaclePositionDomain _domain)
	{
		_domain = default;
		if (!HasBakeGeometry(_zone))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.Axis, out Vector3 axis))
			return false;
		Vector3 side = Vector3.Cross(Vector3.up, axis);
		if (side.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		side.Normalize();
		Vector3 extents = _zone.ObstacleExtents;
		_domain = new ObstaclePositionDomain(
			_zone.Center,
			axis,
			side,
			extents.z * 0.5f,
			extents.x * 0.5f,
			Mathf.Max(0f, extents.y));
		return _domain.HalfAlong >= c_MinExtent * 0.5f && _domain.HalfAcross >= c_MinExtent * 0.5f;
	}

	public static bool TryCreateSides(
		in ObstaclePositionDomain _domain,
		in ZonePositionUnitContext _unit,
		in ZonePositionSurfaceProfile _profile,
		out ObstacleSide _north,
		out ObstacleSide _east,
		out ObstacleSide _south,
		out ObstacleSide _west)
	{
		_north = CreateSide(
			ObstacleSideKind.North,
			_domain.Axis,
			_domain.Side,
			_domain.Center,
			_domain.HalfAcross,
			_domain.HalfAlong,
			in _unit,
			in _profile);
		_east = CreateSide(
			ObstacleSideKind.East,
			_domain.Side,
			_domain.Axis,
			_domain.Center,
			_domain.HalfAlong,
			_domain.HalfAcross,
			in _unit,
			in _profile);
		_south = CreateSide(
			ObstacleSideKind.South,
			-_domain.Axis,
			_domain.Side,
			_domain.Center,
			_domain.HalfAcross,
			_domain.HalfAlong,
			in _unit,
			in _profile);
		_west = CreateSide(
			ObstacleSideKind.West,
			-_domain.Side,
			_domain.Axis,
			_domain.Center,
			_domain.HalfAlong,
			_domain.HalfAcross,
			in _unit,
			in _profile);
		return _north.HasInterval || _east.HasInterval || _south.HasInterval || _west.HasInterval;
	}

	public static bool IsProtectedFromThreat(Vector3 _threatDirection, Vector3 _outwardNormal)
	{
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_threatDirection, out Vector3 threat))
			return true;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_outwardNormal, out Vector3 normal))
			return false;
		return Vector3.Dot(threat, normal) < -ZonePositionSurfaceMath.ProtectionSideDot;
	}

	public static float OutsideOffset(float _standoffMeters)
	{
		return Mathf.Max(0.05f, _standoffMeters);
	}

	public static Vector3 StandPosition(in ObstacleSide _side, float _t, float _outsideOffset)
	{
		return _side.FaceCenter + _side.Tangent * _t + _side.Normal * _outsideOffset;
	}

	/// <summary>
	/// Face the OBB from the chosen side. Derived from the selected face, not Obstacle.SurfaceNormal
	/// and not a copy of ThreatDirection.
	/// </summary>
	public static Vector3 DesiredFacing(in ObstacleSide _side)
	{
		return -_side.Normal;
	}

	/// <summary>
	/// Outward normal of the OBB face the stance sits outside. Does not re-solve position.
	/// </summary>
	public static bool TryIdentifyOutwardNormal(
		in ObstaclePositionDomain _domain,
		Vector3 _world,
		out Vector3 _outward)
	{
		_outward = default;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_domain.Axis, out Vector3 axis))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_domain.Side, out Vector3 side))
			return false;
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		Vector3 best = axis;
		float bestDot = float.NegativeInfinity;
		TryFace(delta, axis, ref bestDot, ref best);
		TryFace(delta, side, ref bestDot, ref best);
		TryFace(delta, -axis, ref bestDot, ref best);
		TryFace(delta, -side, ref bestDot, ref best);
		_outward = best;
		return best.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr;
	}

	public static ObstacleStanceCandidate EvaluateSide(
		in ObstacleSide _side,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		float _outsideOffset)
	{
		if (!_side.HasInterval)
			return new ObstacleStanceCandidate(
				_side.Kind,
				Vector3.zero,
				Vector3.zero,
				false,
				ZonePositionFailureReason.NoUnitFit);
		if (!IsProtectedFromThreat(_threat.Direction, _side.Normal))
			return new ObstacleStanceCandidate(
				_side.Kind,
				Vector3.zero,
				Vector3.zero,
				false,
				ZonePositionFailureReason.NoCandidatePosition);

		float t = (_side.TMin + _side.TMax) * 0.5f;
		if (_profile.Sampler != null)
			t = Mathf.Clamp(_profile.Sampler.SampleT(_side.TMin, _side.TMax), _side.TMin, _side.TMax);
		Vector3 stance = StandPosition(in _side, t, _outsideOffset);
		Vector3 facing = DesiredFacing(in _side);
		Vector3 snapped = stance;
		if (_nav.Sampler != null && !_nav.Sampler.TrySample(stance, out snapped))
			return new ObstacleStanceCandidate(
				_side.Kind,
				stance,
				facing,
				false,
				ZonePositionFailureReason.NoNavMesh);

		if (_profile.Clearance != null && !_profile.Clearance.HasClearance(snapped, _side.Normal))
			return new ObstacleStanceCandidate(
				_side.Kind,
				snapped,
				facing,
				false,
				ZonePositionFailureReason.NoUnitFit);

		return new ObstacleStanceCandidate(
			_side.Kind,
			snapped,
			facing,
			true,
			ZonePositionFailureReason.None);
	}

	public static ZonePositionFailureReason CombineSideFailures(
		in ObstacleStanceCandidate _north,
		in ObstacleStanceCandidate _east,
		in ObstacleStanceCandidate _south,
		in ObstacleStanceCandidate _west)
	{
		if (HasReason(ZonePositionFailureReason.NoNavMesh, in _north, in _east, in _south, in _west))
			return ZonePositionFailureReason.NoNavMesh;
		if (HasReason(ZonePositionFailureReason.NoUnitFit, in _north, in _east, in _south, in _west))
			return ZonePositionFailureReason.NoUnitFit;
		if (HasReason(ZonePositionFailureReason.NoValidRegion, in _north, in _east, in _south, in _west))
			return ZonePositionFailureReason.NoValidRegion;
		return ZonePositionFailureReason.NoCandidatePosition;
	}

	public static ObstacleSideKind IdentifySide(in ObstaclePositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		float along = Vector3.Dot(delta, _domain.Axis);
		float across = Vector3.Dot(delta, _domain.Side);
		if (Mathf.Abs(along) >= Mathf.Abs(across))
			return along >= 0f ? ObstacleSideKind.North : ObstacleSideKind.South;
		return across >= 0f ? ObstacleSideKind.East : ObstacleSideKind.West;
	}

	public static bool IsInsideObb(in ObstaclePositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		float along = Mathf.Abs(Vector3.Dot(delta, _domain.Axis));
		float across = Mathf.Abs(Vector3.Dot(delta, _domain.Side));
		return along < _domain.HalfAlong - 0.001f && across < _domain.HalfAcross - 0.001f;
	}
	#endregion

	#region Private Methods
	private static ObstacleSide CreateSide(
		ObstacleSideKind _kind,
		Vector3 _normal,
		Vector3 _tangent,
		Vector3 _center,
		float _halfLength,
		float _halfOut,
		in ZonePositionUnitContext _unit,
		in ZonePositionSurfaceProfile _profile)
	{
		ZonePositionSurfaceMath.TryBuildInterval(
			_halfLength * 2f,
			_unit.CapsuleRadius,
			_unit.ClearanceMeters,
			_profile.EndMarginMeters,
			out float tMin,
			out float tMax);
		Vector3 faceCenter = _center + _normal * _halfOut;
		faceCenter.y = _center.y;
		return new ObstacleSide(_kind, _normal, _tangent, faceCenter, _halfLength, _halfOut, tMin, tMax);
	}

	private static void TryFace(Vector3 _delta, Vector3 _normal, ref float _bestDot, ref Vector3 _best)
	{
		float dot = Vector3.Dot(_delta, _normal);
		if (dot <= _bestDot)
			return;
		_bestDot = dot;
		_best = _normal;
	}

	private static bool HasReason(
		ZonePositionFailureReason _reason,
		in ObstacleStanceCandidate _north,
		in ObstacleStanceCandidate _east,
		in ObstacleStanceCandidate _south,
		in ObstacleStanceCandidate _west)
	{
		return _north.Reason == _reason ||
		       _east.Reason == _reason ||
		       _south.Reason == _reason ||
		       _west.Reason == _reason;
	}
	#endregion
}
