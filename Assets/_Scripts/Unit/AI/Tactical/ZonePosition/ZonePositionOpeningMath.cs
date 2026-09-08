using UnityEngine;

/// <summary>
/// #13.2D.6 Opening math. One baked gap + two jambs. Four runtime slots.
/// Window (#13.2D.7) reuses this geometry; it is not a second gap.
/// </summary>
public static class ZonePositionOpeningMath
{
	#region Constants
	private const float c_MinWidth = 0.05f;
	private const float c_LateralPad = 0.05f;
	#endregion

	#region Public Methods
	public static bool IsOpeningLike(ProtectionZone _zone)
	{
		return _zone != null &&
		       (_zone.GeometryType == ProtectionZoneType.Opening ||
		        _zone.GeometryType == ProtectionZoneType.Window);
	}

	public static bool HasDedicatedOpeningFields(ProtectionZone _zone)
	{
		if (_zone == null)
			return false;
		if (_zone.OpeningWidth < c_MinWidth)
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.OpeningAxis, out _))
			return false;
		return ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out _);
	}

	public static bool HasOpeningMetadata(ProtectionZone _zone)
	{
		if (HasDedicatedOpeningFields(_zone))
			return true;
		if (_zone == null || !IsOpeningLike(_zone))
			return false;
		float width = OpeningWidth(_zone);
		if (width < c_MinWidth)
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(OpeningAxis(_zone), out _))
			return false;
		return ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out _);
	}

	public static bool HasBakeGeometry(ProtectionZone _zone)
	{
		return IsOpeningLike(_zone) && HasOpeningMetadata(_zone);
	}

	public static bool TryCreateDomain(ProtectionZone _zone, out OpeningPositionDomain _domain)
	{
		_domain = default;
		if (!HasBakeGeometry(_zone))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(OpeningAxis(_zone), out Vector3 axis))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out Vector3 normal))
			return false;

		Vector3 center = OpeningCenter(_zone);
		float width = OpeningWidth(_zone);
		float leftOffset = _zone.LeftOffset > c_MinWidth ? _zone.LeftOffset : width * 0.5f;
		float rightOffset = _zone.RightOffset > c_MinWidth ? _zone.RightOffset : width * 0.5f;
		OpeningJamb left = new OpeningJamb(
			OpeningSlotKind.Left,
			center - axis * leftOffset,
			axis,
			normal,
			-axis);
		OpeningJamb right = new OpeningJamb(
			OpeningSlotKind.Right,
			center + axis * rightOffset,
			axis,
			normal,
			axis);
		_domain = new OpeningPositionDomain(
			center,
			axis,
			normal,
			width,
			Mathf.Max(0.05f, _zone.Depth),
			leftOffset,
			rightOffset,
			in left,
			in right,
			_zone.Capabilities);
		return _domain.HasBothJambs;
	}

	public static bool TryBuildUnitInterval(
		in OpeningPositionDomain _domain,
		in ZonePositionUnitContext _unit,
		in ZonePositionSurfaceProfile _profile,
		out float _tMin,
		out float _tMax)
	{
		return ZonePositionSurfaceMath.TryBuildInterval(
			_domain.Width,
			_unit.CapsuleRadius,
			_unit.ClearanceMeters,
			_profile.EndMarginMeters,
			out _tMin,
			out _tMax);
	}

	public static bool AllowsSlot(ProtectionCapabilities _capabilities, OpeningSlotKind _kind)
	{
		if (_kind == OpeningSlotKind.Left)
			return (_capabilities & ProtectionCapabilities.CanStepLeft) != 0;
		if (_kind == OpeningSlotKind.Right)
			return (_capabilities & ProtectionCapabilities.CanStepRight) != 0;
		return true;
	}

	public static bool ThreatExposesSlot(Vector3 _threatDirection, in OpeningPositionDomain _domain, OpeningSlotKind _kind)
	{
		if (_kind == OpeningSlotKind.Left)
			return ZonePositionSurfaceEndMath.ThreatExposesEnd(_threatDirection, _domain.LeftJamb.Tangent);
		if (_kind == OpeningSlotKind.Right)
			return ZonePositionSurfaceEndMath.ThreatExposesEnd(_threatDirection, _domain.RightJamb.Tangent);
		if (_kind == OpeningSlotKind.Outside)
			return ZonePositionSurfaceEndMath.ThreatExposesEnd(_threatDirection, _domain.Normal);
		return ZonePositionSurfaceEndMath.ThreatExposesEnd(_threatDirection, -_domain.Normal);
	}

	public static Vector3 StandPosition(
		in OpeningPositionDomain _domain,
		OpeningSlotKind _kind,
		in ZonePositionUnitContext _unit,
		float _outsideOffset,
		int _wallSideSign)
	{
		int sign = _wallSideSign >= 0 ? 1 : -1;
		float lateral = Mathf.Max(0.05f, _unit.CapsuleRadius) + _unit.ClearanceMeters + c_LateralPad;
		if (_kind == OpeningSlotKind.Left)
			return _domain.LeftJamb.Position + _domain.LeftJamb.Tangent * lateral + _domain.Normal * (sign * _outsideOffset);
		if (_kind == OpeningSlotKind.Right)
			return _domain.RightJamb.Position + _domain.RightJamb.Tangent * lateral + _domain.Normal * (sign * _outsideOffset);
		if (_kind == OpeningSlotKind.Outside)
			return _domain.Center + _domain.Normal * _outsideOffset;
		return _domain.Center - _domain.Normal * _outsideOffset;
	}

	/// <summary>
	/// Face the opening plane from the chosen slot. Not ThreatDirection, OpeningAxis, or jamb tangent.
	/// </summary>
	public static Vector3 DesiredFacing(in OpeningPositionDomain _domain, OpeningSlotKind _kind, int _wallSideSign)
	{
		if (_kind == OpeningSlotKind.Inside)
			return _domain.Normal;
		if (_kind == OpeningSlotKind.Outside)
			return -_domain.Normal;
		int sign = _wallSideSign >= 0 ? 1 : -1;
		return -_domain.Normal * sign;
	}

	public static OpeningStanceCandidate EvaluateSlot(
		in OpeningPositionDomain _domain,
		OpeningSlotKind _kind,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		float _outsideOffset)
	{
		if (!AllowsSlot(_domain.Capabilities, _kind))
			return new OpeningStanceCandidate(
				_kind,
				Vector3.zero,
				Vector3.zero,
				false,
				ZonePositionFailureReason.NoCandidatePosition);
		if (ThreatExposesSlot(_threat.Direction, in _domain, _kind))
			return new OpeningStanceCandidate(
				_kind,
				Vector3.zero,
				Vector3.zero,
				false,
				ZonePositionFailureReason.NoCandidatePosition);

		int wallSide = ZonePositionSurfaceMath.ProtectionSideSign(_threat.Direction, _domain.Normal);
		Vector3 stance = StandPosition(in _domain, _kind, in _unit, _outsideOffset, wallSide);
		Vector3 facing = DesiredFacing(in _domain, _kind, wallSide);
		Vector3 snapped = stance;
		if (_nav.Sampler != null && !_nav.Sampler.TrySample(stance, out snapped))
			return new OpeningStanceCandidate(
				_kind,
				stance,
				facing,
				false,
				ZonePositionFailureReason.NoNavMesh);

		if (_profile.Clearance != null && !_profile.Clearance.HasClearance(snapped, _domain.Normal * (wallSide >= 0 ? 1 : -1)))
			return new OpeningStanceCandidate(
				_kind,
				snapped,
				facing,
				false,
				ZonePositionFailureReason.NoUnitFit);

		return new OpeningStanceCandidate(_kind, snapped, facing, true, ZonePositionFailureReason.None);
	}

	public static ZonePositionFailureReason CombineSlotFailures(
		in OpeningStanceCandidate _left,
		in OpeningStanceCandidate _right,
		in OpeningStanceCandidate _inside,
		in OpeningStanceCandidate _outside)
	{
		if (HasReason(ZonePositionFailureReason.NoNavMesh, in _left, in _right, in _inside, in _outside))
			return ZonePositionFailureReason.NoNavMesh;
		if (HasReason(ZonePositionFailureReason.NoUnitFit, in _left, in _right, in _inside, in _outside))
			return ZonePositionFailureReason.NoUnitFit;
		if (HasReason(ZonePositionFailureReason.NoValidRegion, in _left, in _right, in _inside, in _outside))
			return ZonePositionFailureReason.NoValidRegion;
		return ZonePositionFailureReason.NoCandidatePosition;
	}

	public static OpeningSlotKind IdentifySlot(in OpeningPositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		float along = Vector3.Dot(delta, _domain.Axis);
		float through = Vector3.Dot(delta, _domain.Normal);
		if (along < -_domain.LeftOffset * 0.5f)
			return OpeningSlotKind.Left;
		if (along > _domain.RightOffset * 0.5f)
			return OpeningSlotKind.Right;
		return through >= 0f ? OpeningSlotKind.Outside : OpeningSlotKind.Inside;
	}

	public static bool IsBetweenJambs(in OpeningPositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		float along = Vector3.Dot(delta, _domain.Axis);
		return along >= -_domain.LeftOffset + 0.001f && along <= _domain.RightOffset - 0.001f;
	}

	public static bool IsOutsideAlongNormal(in OpeningPositionDomain _domain, Vector3 _world)
	{
		Vector3 delta = _world - _domain.Center;
		delta.y = 0f;
		return Vector3.Dot(delta, _domain.Normal) > 0f;
	}
	#endregion

	#region Private Methods
	private static Vector3 OpeningCenter(ProtectionZone _zone)
	{
		if (_zone.OpeningCenter.sqrMagnitude > ZonePositionSurfaceMath.MinAxisSqr)
			return _zone.OpeningCenter;
		return _zone.Center;
	}

	private static Vector3 OpeningAxis(ProtectionZone _zone)
	{
		if (_zone.OpeningAxis.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr)
			return _zone.OpeningAxis;
		return _zone.Axis;
	}

	private static float OpeningWidth(ProtectionZone _zone)
	{
		if (_zone.OpeningWidth >= c_MinWidth)
			return _zone.OpeningWidth;
		return _zone.Width;
	}

	private static bool HasReason(
		ZonePositionFailureReason _reason,
		in OpeningStanceCandidate _left,
		in OpeningStanceCandidate _right,
		in OpeningStanceCandidate _inside,
		in OpeningStanceCandidate _outside)
	{
		return _left.Reason == _reason ||
		       _right.Reason == _reason ||
		       _inside.Reason == _reason ||
		       _outside.Reason == _reason;
	}
	#endregion
}
