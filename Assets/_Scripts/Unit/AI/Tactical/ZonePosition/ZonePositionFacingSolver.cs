using UnityEngine;

/// <summary>
/// #13.2D.8 DesiredFacing. Input is an already chosen DesiredPosition.
/// Does not re-select stance. Does not copy ThreatDirection. Does not Lean / Fire / Move.
/// </summary>
public static class ZonePositionFacingSolver
{
	#region Public Methods
	public static ZonePositionResult SolveDesiredFacing(
		in ZonePositionResult _position,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit)
	{
		if (_position.Status != ZonePositionStatus.Success)
			return _position;
		if (_zone == null)
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoFacingReference);

		Vector3 stance = _position.DesiredPosition;
		if (!TryFacingFromGeometry(_zone, stance, in _threat, out Vector3 facing))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoFacingReference);
		if (!ZonePositionSurfaceMath.TryPlanarUnit(facing, out Vector3 planar))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidDirection);

		return _position.WithFacing(planar);
	}
	#endregion

	#region Private Methods
	private static bool TryFacingFromGeometry(
		ProtectionZone _zone,
		Vector3 _stance,
		in ThreatDirectionKnowledge _threat,
		out Vector3 _facing)
	{
		_facing = default;
		if (_zone.GeometryType == ProtectionZoneType.Wall)
			return TrySurfaceFacing(_zone, _stance, out _facing);
		if (_zone.GeometryType == ProtectionZoneType.Corner)
			return TryCornerFacing(_zone, _stance, out _facing);
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
			return TryObstacleFacing(_zone, _stance, out _facing);
		if (_zone.GeometryType == ProtectionZoneType.Opening ||
		    _zone.GeometryType == ProtectionZoneType.Window)
			return TryOpeningFacing(_zone, _stance, in _threat, out _facing);
		return false;
	}

	private static bool TrySurfaceFacing(ProtectionZone _zone, Vector3 _stance, out Vector3 _facing)
	{
		_facing = default;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out Vector3 normal))
			return false;
		Vector3 delta = _stance - _zone.Center;
		delta.y = 0f;
		int sideSign = Vector3.Dot(delta, normal) >= 0f ? 1 : -1;
		_facing = ZonePositionSurfaceMath.DesiredFacing(normal, sideSign);
		return true;
	}

	private static bool TryCornerFacing(ProtectionZone _zone, Vector3 _stance, out Vector3 _facing)
	{
		_facing = default;
		if (!ZonePositionCornerMath.TryCreateDomain(_zone, out CornerPositionDomain domain))
			return false;
		_facing = ZonePositionCornerMath.DesiredFacing(domain.Vertex, _stance, domain.Facing);
		return true;
	}

	private static bool TryObstacleFacing(ProtectionZone _zone, Vector3 _stance, out Vector3 _facing)
	{
		_facing = default;
		if (!ZonePositionObstacleMath.TryCreateDomain(_zone, out ObstaclePositionDomain domain))
			return false;
		if (!ZonePositionObstacleMath.TryIdentifyOutwardNormal(in domain, _stance, out Vector3 outward))
			return false;
		_facing = -outward;
		return true;
	}

	private static bool TryOpeningFacing(
		ProtectionZone _zone,
		Vector3 _stance,
		in ThreatDirectionKnowledge _threat,
		out Vector3 _facing)
	{
		_facing = default;
		if (!ZonePositionOpeningMath.TryCreateDomain(_zone, out OpeningPositionDomain domain))
			return false;
		OpeningSlotKind slot = ZonePositionOpeningMath.IdentifySlot(in domain, _stance);
		int wallSide = ZonePositionSurfaceMath.ProtectionSideSign(_threat.Direction, domain.Normal);
		_facing = ZonePositionOpeningMath.DesiredFacing(in domain, slot, wallSide);
		return true;
	}
	#endregion
}
