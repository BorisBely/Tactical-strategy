using UnityEngine;

/// <summary>
/// #13.2D.9 geometric exposure. Classifies an already chosen stance.
/// Does not re-select DesiredPosition. Not CoverScore, Fire, or Lean.
/// </summary>
public static class ZonePositionExposureMath
{
	#region Constants
	private const float c_OverCoverMeters = 0.15f;
	private const float c_FacingWallDot = 0.1f;
	#endregion

	#region Public Methods
	public static bool TryClassify(
		ProtectionZone _zone,
		Vector3 _stance,
		Vector3 _facing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _reason)
	{
		_mode = ZoneExposureMode.None;
		_reason = ZoneExposureReason.NoReference;
		if (_zone == null)
			return false;
		if (_zone.GeometryType == ProtectionZoneType.Wall)
			return TrySurface(_zone, _stance, _facing, in _threat, in _unit, out _mode, out _reason);
		if (_zone.GeometryType == ProtectionZoneType.Corner)
			return TryCorner(_zone, _stance, _facing, in _threat, in _unit, out _mode, out _reason);
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
			return TryObstacle(_zone, _stance, _facing, in _threat, in _unit, out _mode, out _reason);
		if (_zone.GeometryType == ProtectionZoneType.Opening ||
		    _zone.GeometryType == ProtectionZoneType.Window)
			return TryOpening(_zone, _stance, _facing, in _threat, in _unit, out _mode, out _reason);
		return false;
	}

	public static ZoneExposureReason ReasonFor(ZoneExposureMode _mode)
	{
		if (_mode == ZoneExposureMode.Hidden)
			return ZoneExposureReason.HiddenByGeometry;
		if (_mode == ZoneExposureMode.Peek)
			return ZoneExposureReason.PartialExposure;
		if (_mode == ZoneExposureMode.Exposed)
			return ZoneExposureReason.NoProtection;
		return ZoneExposureReason.NoReference;
	}
	#endregion

	#region Private Methods
	private static bool TrySurface(
		ProtectionZone _zone,
		Vector3 _stance,
		Vector3 _facing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _reason)
	{
		_mode = default;
		_reason = ZoneExposureReason.NoReference;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out Vector3 normal))
			return false;
		Vector3 delta = _stance - _zone.Center;
		delta.y = 0f;
		int sideSign = Vector3.Dot(delta, normal) >= 0f ? 1 : -1;
		Vector3 wallToUnit = normal * sideSign;
		_mode = ClassifyShielded(_threat.Direction, _facing, wallToUnit, in _unit, _zone.ProtectionHeight);
		_reason = ReasonFor(_mode);
		return true;
	}

	private static bool TryCorner(
		ProtectionZone _zone,
		Vector3 _stance,
		Vector3 _facing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _reason)
	{
		_mode = default;
		_reason = ZoneExposureReason.NoReference;
		if (!ZonePositionCornerMath.TryCreateDomain(_zone, out CornerPositionDomain domain))
			return false;

		bool inside = ZonePositionCornerMath.IsInsideSector(in domain, _stance);
		bool open = ZonePositionCornerMath.ThreatExposesOpenSector(_threat.Direction, in domain);
		if (!inside)
			_mode = ZoneExposureMode.Exposed;
		else if (open)
			_mode = ZoneExposureMode.Peek;
		else
			_mode = ZoneExposureMode.Hidden;

		_mode = ApplyFacingAndHeight(_mode, _facing, domain.Facing, in _unit, _zone.ProtectionHeight);
		_reason = ReasonFor(_mode);
		return true;
	}

	private static bool TryObstacle(
		ProtectionZone _zone,
		Vector3 _stance,
		Vector3 _facing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _reason)
	{
		_mode = default;
		_reason = ZoneExposureReason.NoReference;
		if (!ZonePositionObstacleMath.TryCreateDomain(_zone, out ObstaclePositionDomain domain))
			return false;
		if (!ZonePositionObstacleMath.TryIdentifyOutwardNormal(in domain, _stance, out Vector3 outward))
			return false;
		_mode = ClassifyShielded(_threat.Direction, _facing, outward, in _unit, _zone.ProtectionHeight);
		_reason = ReasonFor(_mode);
		return true;
	}

	private static bool TryOpening(
		ProtectionZone _zone,
		Vector3 _stance,
		Vector3 _facing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _reason)
	{
		_mode = default;
		_reason = ZoneExposureReason.NoReference;
		if (!ZonePositionOpeningMath.TryCreateDomain(_zone, out OpeningPositionDomain domain))
			return false;

		OpeningSlotKind slot = ZonePositionOpeningMath.IdentifySlot(in domain, _stance);
		bool throughGap = ZonePositionOpeningMath.ThreatExposesSlot(_threat.Direction, in domain, slot);
		if (slot == OpeningSlotKind.Inside || slot == OpeningSlotKind.Outside)
		{
			_mode = throughGap ? ZoneExposureMode.Exposed : ZoneExposureMode.Peek;
			Vector3 towardGap = slot == OpeningSlotKind.Outside ? -domain.Normal : domain.Normal;
			_mode = ApplyFacingAndHeight(_mode, _facing, towardGap, in _unit, _zone.ProtectionHeight);
		}
		else
		{
			int sideSign = Vector3.Dot(_stance - domain.Center, domain.Normal) >= 0f ? 1 : -1;
			Vector3 wallToUnit = domain.Normal * sideSign;
			_mode = ClassifyShielded(_threat.Direction, _facing, wallToUnit, in _unit, _zone.ProtectionHeight);
			if (throughGap && _mode == ZoneExposureMode.Hidden)
				_mode = ZoneExposureMode.Peek;
		}
		_reason = ReasonFor(_mode);
		return true;
	}

	private static ZoneExposureMode ClassifyShielded(
		Vector3 _threatDirection,
		Vector3 _facing,
		Vector3 _wallToUnit,
		in ZonePositionUnitContext _unit,
		float _protectionHeight)
	{
		float shield = ThreatDirectionCoverMath.ShieldAlignment(_wallToUnit, _threatDirection);
		ZoneExposureMode mode;
		if (shield <= ThreatDirectionCoverMath.BadDot)
			mode = ZoneExposureMode.Exposed;
		else if (shield >= ThreatDirectionCoverMath.GoodDot)
			mode = ZoneExposureMode.Hidden;
		else
			mode = ZoneExposureMode.Peek;
		return ApplyFacingAndHeight(mode, _facing, -_wallToUnit, in _unit, _protectionHeight);
	}

	private static ZoneExposureMode ApplyFacingAndHeight(
		ZoneExposureMode _mode,
		Vector3 _facing,
		Vector3 _towardProtection,
		in ZonePositionUnitContext _unit,
		float _protectionHeight)
	{
		ZoneExposureMode mode = _mode;
		if (mode == ZoneExposureMode.Hidden &&
		    _unit.CapsuleHeight > _protectionHeight + c_OverCoverMeters)
			mode = ZoneExposureMode.Peek;
		if (mode == ZoneExposureMode.Hidden &&
		    ZonePositionSurfaceMath.TryPlanarUnit(_facing, out Vector3 facing) &&
		    ZonePositionSurfaceMath.TryPlanarUnit(_towardProtection, out Vector3 toward) &&
		    Vector3.Dot(facing, toward) < c_FacingWallDot)
			mode = ZoneExposureMode.Peek;
		return mode;
	}
	#endregion
}
