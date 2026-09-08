using UnityEngine;

/// <summary>
/// #13.2D.4 CornerPocket sector math. Vertex + two shoulders, not point O, not SurfaceEnd.
/// </summary>
public static class ZonePositionCornerMath
{
	#region Constants
	private const float c_ExposeEpsilonDegrees = 0.05f;
	private const float c_ThreatWeightFloor = 0.1f;
	#endregion

	#region Public Methods
	public static bool HasBakeGeometry(ProtectionZone _zone)
	{
		if (_zone == null || _zone.GeometryType != ProtectionZoneType.Corner)
			return false;
		if (_zone.CornerOrientation == CoverCornerOrientation.Outer)
			return true;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerFacing, out _))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerNormalA, out _))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerNormalB, out _))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerDirectionA, out _))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerDirectionB, out _))
			return false;
		if (_zone.CornerMaxRadius <= _zone.CornerMinRadius)
			return false;
		if (_zone.CornerMaxRadius < 0.05f)
			return false;
		return _zone.CornerOrientation == CoverCornerOrientation.Inner ||
		       _zone.CornerOrientation == CoverCornerOrientation.None;
	}

	public static bool TryCreateDomain(ProtectionZone _zone, out CornerPositionDomain _domain)
	{
		_domain = default;
		if (!HasBakeGeometry(_zone) || _zone.CornerOrientation == CoverCornerOrientation.Outer)
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerFacing, out Vector3 facing))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerDirectionA, out Vector3 shoulderA))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerDirectionB, out Vector3 shoulderB))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerNormalA, out Vector3 normalA))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.CornerNormalB, out Vector3 normalB))
			return false;

		float minRadius = Mathf.Max(0f, _zone.CornerMinRadius);
		float maxRadius = Mathf.Max(minRadius + 0.01f, _zone.CornerMaxRadius);
		float halfAngle = Mathf.Clamp(_zone.CornerHalfAngleDegrees, 10f, 80f);
		_domain = new CornerPositionDomain(
			_zone.CornerVertex,
			facing,
			shoulderA,
			shoulderB,
			normalA,
			normalB,
			minRadius,
			maxRadius,
			halfAngle);
		return _domain.HasBothShoulders;
	}

	public static bool TryBuildUnitRadius(
		in CornerPositionDomain _domain,
		float _capsuleRadius,
		float _clearanceMeters,
		out float _radiusMin,
		out float _radiusMax)
	{
		float inset = Mathf.Max(0f, _capsuleRadius) + Mathf.Max(0f, _clearanceMeters);
		_radiusMin = Mathf.Max(_domain.RadiusMin, inset);
		_radiusMax = _domain.RadiusMax;
		return _radiusMin <= _radiusMax;
	}

	public static bool ThreatExposesOpenSector(
		Vector3 _threatDirection,
		in CornerPositionDomain _domain)
	{
		Vector3 threat = _threatDirection;
		threat.y = 0f;
		if (threat.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		threat.Normalize();
		return Vector3.Angle(_domain.Facing, threat) + c_ExposeEpsilonDegrees < _domain.HalfAngleDegrees;
	}

	public static bool HasRearAndSideProtection(
		Vector3 _threatDirection,
		in CornerPositionDomain _domain)
	{
		if (!_domain.HasBothShoulders)
			return false;
		return !ThreatExposesOpenSector(_threatDirection, in _domain);
	}

	public static float SelectSignedAngle(
		Vector3 _threatDirection,
		in CornerPositionDomain _domain)
	{
		Vector3 threat = _threatDirection;
		threat.y = 0f;
		if (threat.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return 0f;
		threat.Normalize();
		float weightA = Mathf.Max(0f, Vector3.Dot(threat, _domain.NormalA));
		float weightB = Mathf.Max(0f, Vector3.Dot(threat, _domain.NormalB));
		if (weightA + weightB < c_ThreatWeightFloor)
			return 0f;
		float angleA = Vector3.SignedAngle(_domain.Facing, _domain.ShoulderA, Vector3.up);
		float angleB = Vector3.SignedAngle(_domain.Facing, _domain.ShoulderB, Vector3.up);
		float mixed = (weightA * angleA + weightB * angleB) / (weightA + weightB);
		return Mathf.Clamp(mixed, -_domain.HalfAngleDegrees, _domain.HalfAngleDegrees);
	}

	public static float SelectRadius(
		in CornerPositionDomain _domain,
		float _radiusMin,
		float _radiusMax,
		float _preferredStandoffMeters)
	{
		if (_preferredStandoffMeters > 0f)
			return Mathf.Clamp(_radiusMin + _preferredStandoffMeters, _radiusMin, _radiusMax);
		return (_radiusMin + _radiusMax) * 0.5f;
	}

	public static Vector3 DesiredFacing(Vector3 _vertex, Vector3 _stance, Vector3 _fallbackFacing)
	{
		Vector3 delta = _stance - _vertex;
		delta.y = 0f;
		if (delta.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return _fallbackFacing;
		delta.Normalize();
		return delta;
	}

	public static bool IsInsideSector(in CornerPositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Vertex;
		delta.y = 0f;
		float radius = delta.magnitude;
		if (radius + 0.05f < _domain.RadiusMin || radius - 0.05f > _domain.RadiusMax)
			return false;
		if (delta.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		return Vector3.Angle(_domain.Facing, delta) <= _domain.HalfAngleDegrees + c_ExposeEpsilonDegrees;
	}
	#endregion
}
