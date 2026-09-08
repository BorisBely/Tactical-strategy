using System;
using UnityEngine;

/// <summary>
/// #13.2D Zone Position Solver. Shared geometry + cheap per-unit solve. Surface + ends + Corner + Obstacle + Opening + Window + Facing + Exposure.
/// Read-only. No Destination / occupancy / CoverScore / Fire.
/// </summary>
public static class ZonePositionSolver
{
	#region Constants
	private const float c_MinWidth = 0.01f;
	#endregion

	#region Public Methods
	public static ZonePositionResult Solve(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav)
	{
		return Solve(_zone, in _threat, in _unit, in _nav, ZonePositionSurfaceProfile.Default, PositionExclusion.None);
	}

	public static ZonePositionResult Solve(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in PositionExclusion _exclusion)
	{
		return Solve(_zone, in _threat, in _unit, in _nav, ZonePositionSurfaceProfile.Default, in _exclusion);
	}

	public static ZonePositionResult Solve(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		ZonePositionSurfaceProfile _profile)
	{
		return Solve(_zone, in _threat, in _unit, in _nav, _profile, PositionExclusion.None);
	}

	public static ZonePositionResult Solve(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		ZonePositionSurfaceProfile _profile,
		in PositionExclusion _exclusion)
	{
		if (_zone == null)
		{
			ZonePositionSharedGeometry.NoteSolve();
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoZone);
		}

		SharedProtectionGeometryView geometry = ZonePositionSharedGeometry.GetOrPrepare(_zone);
		return Solve(in geometry, in _threat, in _unit, in _nav, _profile, in _exclusion);
	}

	public static ZonePositionResult Solve(
		in SharedProtectionGeometryView _geometry,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav)
	{
		return Solve(in _geometry, in _threat, in _unit, in _nav, ZonePositionSurfaceProfile.Default, PositionExclusion.None);
	}

	public static ZonePositionResult Solve(
		in SharedProtectionGeometryView _geometry,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		ZonePositionSurfaceProfile _profile)
	{
		return Solve(in _geometry, in _threat, in _unit, in _nav, _profile, PositionExclusion.None);
	}

	public static ZonePositionResult Solve(
		in SharedProtectionGeometryView _geometry,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		ZonePositionSurfaceProfile _profile,
		in PositionExclusion _exclusion)
	{
		ZonePositionSharedGeometry.NoteSolve();
		ProtectionZone zone = _geometry.Snapshot;
		if (zone == null || !_geometry.IsValid)
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoZone);
		if (!IsZoneValid(zone))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidZone);
		if (!_nav.HasQuery || !_nav.MeshAvailable)
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoNavMesh);
		if (!HasUnitDimensions(in _unit))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);
		if (!zone.NavMeshValid)
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoValidRegion);
		if (zone.GeometryType == ProtectionZoneType.Wall)
			return FinishResult(
				SolveSurface(zone, in _threat, in _unit, in _nav, ResolveProfile(_profile), in _exclusion),
				zone,
				in _threat,
				in _unit,
				in _nav);
		if (zone.GeometryType == ProtectionZoneType.Corner)
			return FinishExcluded(
				SolveCorner(zone, in _threat, in _unit, in _nav, ResolveProfile(_profile)),
				zone,
				in _threat,
				in _unit,
				in _nav,
				in _exclusion);
		if (zone.GeometryType == ProtectionZoneType.Obstacle)
			return FinishExcluded(
				SolveObstacle(zone, in _threat, in _unit, in _nav, ResolveProfile(_profile)),
				zone,
				in _threat,
				in _unit,
				in _nav,
				in _exclusion);
		if (zone.GeometryType == ProtectionZoneType.Opening ||
		    zone.GeometryType == ProtectionZoneType.Window)
			return FinishExcluded(
				SolveOpening(zone, in _threat, in _unit, in _nav, ResolveProfile(_profile)),
				zone,
				in _threat,
				in _unit,
				in _nav,
				in _exclusion);
		return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition);
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// #13.2D.8/.9 post-pass. Position solvers do not run again.
	/// </summary>
	private static ZonePositionResult FinishResult(
		in ZonePositionResult _position,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav)
	{
		ZonePositionResult faced = ZonePositionFacingSolver.SolveDesiredFacing(
			in _position,
			_zone,
			in _threat,
			in _unit);
		return ZonePositionExposureSolver.EvaluateExposure(in faced, _zone, in _threat, in _unit, in _nav);
	}

	/// <summary>
	/// Non-Surface geometry has one stance. Exclusion may reject it; it does not invent a second CoverPoint.
	/// </summary>
	private static ZonePositionResult FinishExcluded(
		in ZonePositionResult _position,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in PositionExclusion _exclusion)
	{
		ZonePositionResult finished = FinishResult(in _position, _zone, in _threat, in _unit, in _nav);
		if (!finished.HasDesiredPosition || _zone == null || !_exclusion.AppliesTo(_zone.ZoneId))
			return finished;
		float radius = _exclusion.ResolvedRadius(ZoneReservationBoard.DefaultFootprintRadius);
		if (!_exclusion.OverlapsPosition(finished.DesiredPosition, radius))
			return finished;
		return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoSpaceOnSurface);
	}

	private static ZonePositionResult SolveSurface(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		in PositionExclusion _exclusion)
	{
		if (!ZonePositionSurfaceEndMath.TryEvaluateEnds(
			    _zone,
			    in _threat,
			    in _unit,
			    in _nav,
			    in _profile,
			    out SurfaceEndSuitability left,
			    out SurfaceEndSuitability right))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidZone);

		SurfaceEndSelection selection = ZonePositionSurfaceEndMath.SelectEnd(in left, in right);
		float preferredT;
		ZonePositionResult preferred;
		if (selection == SurfaceEndSelection.Left)
		{
			preferredT = left.IntervalT;
			preferred = SuccessFromSuitability(in left);
		}
		else if (selection == SurfaceEndSelection.Right)
		{
			preferredT = right.IntervalT;
			preferred = SuccessFromSuitability(in right);
		}
		else if (selection == SurfaceEndSelection.None)
		{
			return ZonePositionResult.NoPosition(
				ZonePositionSurfaceEndMath.CombineEndFailures(in left, in right));
		}
		else
		{
			if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.Axis, out Vector3 axis))
				return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidZone);
			if (!ZonePositionSurfaceMath.TryBuildInterval(
				    _zone.Width,
				    _unit.CapsuleRadius,
				    _unit.ClearanceMeters,
				    _profile.EndMarginMeters,
				    out float tMin,
				    out float tMax))
				return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);

			int side = left.SideSign;
			float outside = ZonePositionSurfaceMath.OutsideOffset(
				ResolveStandoff(in _unit, in _profile),
				_zone.Depth);
			preferredT = Mathf.Clamp(_profile.Sampler.SampleT(tMin, tMax), tMin, tMax);
			SurfaceStanceCandidate interior = ZonePositionSurfaceEndMath.EvaluateInterior(
				preferredT,
				_zone.Center,
				axis,
				left.Normal,
				in _nav,
				in _profile,
				side,
				outside);
			if (!interior.Suitable)
				return ZonePositionResult.NoPosition(interior.Reason);
			preferred = SuccessFromCandidate(in interior, left.Normal, side);
		}

		if (!_exclusion.AppliesTo(_zone.ZoneId) || !preferred.HasDesiredPosition)
			return preferred;

		float radius = _exclusion.ResolvedRadius(ZoneReservationBoard.DefaultFootprintRadius);
		if (!_exclusion.OverlapsPosition(preferred.DesiredPosition, radius))
			return preferred;

		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.Axis, out Vector3 scanAxis))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoSpaceOnSurface);
		if (!ZonePositionSurfaceMath.TryBuildInterval(
			    _zone.Width,
			    _unit.CapsuleRadius,
			    _unit.ClearanceMeters,
			    _profile.EndMarginMeters,
			    out float scanMin,
			    out float scanMax))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoSpaceOnSurface);

		int scanSide = left.SideSign;
		float scanOutside = ZonePositionSurfaceMath.OutsideOffset(
			ResolveStandoff(in _unit, in _profile),
			_zone.Depth);
		if (TryFindUnexcludedStance(
			    _zone.Center,
			    scanAxis,
			    left.Normal,
			    in left,
			    in right,
			    in _nav,
			    in _profile,
			    in _exclusion,
			    scanMin,
			    scanMax,
			    scanSide,
			    scanOutside,
			    preferredT,
			    radius,
			    out SurfaceStanceCandidate alternative))
			return SuccessFromCandidate(in alternative, left.Normal, scanSide);

		return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoSpaceOnSurface);
	}

	private static bool TryFindUnexcludedStance(
		Vector3 _center,
		Vector3 _axis,
		Vector3 _normal,
		in SurfaceEndSuitability _left,
		in SurfaceEndSuitability _right,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		in PositionExclusion _exclusion,
		float _tMin,
		float _tMax,
		int _sideSign,
		float _outsideOffset,
		float _preferredT,
		float _radius,
		out SurfaceStanceCandidate _candidate)
	{
		_candidate = default;
		float step = _radius * 2f + 0.05f;
		int maxSteps = Mathf.Max(1, Mathf.CeilToInt((_tMax - _tMin) / Mathf.Max(0.1f, step)) + 2);
		for (int i = 1; i <= maxSteps; i++)
		{
			float delta = i * step;
			if (TryEvaluateUnexcluded(
				    _preferredT - delta,
				    _center,
				    _axis,
				    _normal,
				    in _left,
				    in _right,
				    in _nav,
				    in _profile,
				    in _exclusion,
				    _tMin,
				    _tMax,
				    _sideSign,
				    _outsideOffset,
				    _radius,
				    out _candidate))
				return true;
			if (TryEvaluateUnexcluded(
				    _preferredT + delta,
				    _center,
				    _axis,
				    _normal,
				    in _left,
				    in _right,
				    in _nav,
				    in _profile,
				    in _exclusion,
				    _tMin,
				    _tMax,
				    _sideSign,
				    _outsideOffset,
				    _radius,
				    out _candidate))
				return true;
		}

		if (TryEvaluateUnexcluded(
			    _tMin,
			    _center,
			    _axis,
			    _normal,
			    in _left,
			    in _right,
			    in _nav,
			    in _profile,
			    in _exclusion,
			    _tMin,
			    _tMax,
			    _sideSign,
			    _outsideOffset,
			    _radius,
			    out _candidate))
			return true;
		return TryEvaluateUnexcluded(
			_tMax,
			_center,
			_axis,
			_normal,
			in _left,
			in _right,
			in _nav,
			in _profile,
			in _exclusion,
			_tMin,
			_tMax,
			_sideSign,
			_outsideOffset,
			_radius,
			out _candidate);
	}

	private static bool TryEvaluateUnexcluded(
		float _t,
		Vector3 _center,
		Vector3 _axis,
		Vector3 _normal,
		in SurfaceEndSuitability _left,
		in SurfaceEndSuitability _right,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		in PositionExclusion _exclusion,
		float _tMin,
		float _tMax,
		int _sideSign,
		float _outsideOffset,
		float _radius,
		out SurfaceStanceCandidate _candidate)
	{
		_candidate = default;
		if (_t < _tMin - 0.001f || _t > _tMax + 0.001f)
			return false;
		float t = Mathf.Clamp(_t, _tMin, _tMax);
		const float c_EndEpsilon = 0.05f;
		if (!_left.Valid && t <= _tMin + c_EndEpsilon)
			return false;
		if (!_right.Valid && t >= _tMax - c_EndEpsilon)
			return false;

		SurfaceStanceCandidate stance = ZonePositionSurfaceEndMath.EvaluateInterior(
			t,
			_center,
			_axis,
			_normal,
			in _nav,
			in _profile,
			_sideSign,
			_outsideOffset);
		if (!stance.Suitable)
			return false;
		if (_exclusion.OverlapsPosition(stance.StancePosition, _radius))
			return false;
		_candidate = stance;
		return true;
	}

	private static ZonePositionResult SolveCorner(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile)
	{
		if (!ZonePositionCornerMath.TryCreateDomain(_zone, out CornerPositionDomain domain))
			return ZonePositionResult.NoPosition(
				_zone.CornerOrientation == CoverCornerOrientation.Outer
					? ZonePositionFailureReason.NoCandidatePosition
					: ZonePositionFailureReason.InvalidZone);

		if (!ZonePositionCornerMath.TryBuildUnitRadius(
			    in domain,
			    _unit.CapsuleRadius,
			    _unit.ClearanceMeters,
			    out float radiusMin,
			    out float radiusMax))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);

		if (!ZonePositionCornerMath.HasRearAndSideProtection(_threat.Direction, in domain))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition);

		float radius = ZonePositionCornerMath.SelectRadius(
			in domain,
			radiusMin,
			radiusMax,
			_unit.PreferredStandoffMeters);
		float angle = ZonePositionCornerMath.SelectSignedAngle(_threat.Direction, in domain);
		Vector3 stance = domain.Point(radius, angle);

		Vector3 snapped = stance;
		if (_nav.Sampler != null && !_nav.Sampler.TrySample(stance, out snapped))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoNavMesh);

		if (_profile.Clearance != null && !_profile.Clearance.HasClearance(snapped, domain.Facing))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);

		Vector3 facing = ZonePositionCornerMath.DesiredFacing(domain.Vertex, snapped, domain.Facing);
		return ZonePositionResult.Success(snapped, facing, ZoneExposureMode.Hidden);
	}

	private static ZonePositionResult SolveObstacle(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile)
	{
		if (!ZonePositionObstacleMath.TryCreateDomain(_zone, out ObstaclePositionDomain domain))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidZone);

		if (!ZonePositionObstacleMath.TryCreateSides(
			    in domain,
			    in _unit,
			    in _profile,
			    out ObstacleSide north,
			    out ObstacleSide east,
			    out ObstacleSide south,
			    out ObstacleSide west))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);

		float outside = ZonePositionObstacleMath.OutsideOffset(ResolveStandoff(in _unit, in _profile));
		ObstacleStanceCandidate northCandidate = ZonePositionObstacleMath.EvaluateSide(
			in north,
			in _threat,
			in _nav,
			in _profile,
			outside);
		ObstacleStanceCandidate eastCandidate = ZonePositionObstacleMath.EvaluateSide(
			in east,
			in _threat,
			in _nav,
			in _profile,
			outside);
		ObstacleStanceCandidate southCandidate = ZonePositionObstacleMath.EvaluateSide(
			in south,
			in _threat,
			in _nav,
			in _profile,
			outside);
		ObstacleStanceCandidate westCandidate = ZonePositionObstacleMath.EvaluateSide(
			in west,
			in _threat,
			in _nav,
			in _profile,
			outside);

		if (northCandidate.Suitable)
			return SuccessFromObstacle(in northCandidate);
		if (eastCandidate.Suitable)
			return SuccessFromObstacle(in eastCandidate);
		if (southCandidate.Suitable)
			return SuccessFromObstacle(in southCandidate);
		if (westCandidate.Suitable)
			return SuccessFromObstacle(in westCandidate);

		return ZonePositionResult.NoPosition(
			ZonePositionObstacleMath.CombineSideFailures(
				in northCandidate,
				in eastCandidate,
				in southCandidate,
				in westCandidate));
	}

	private static ZonePositionResult SolveOpening(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile)
	{
		if (!ZonePositionOpeningMath.TryCreateDomain(_zone, out OpeningPositionDomain domain))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.InvalidZone);

		if (!ZonePositionOpeningMath.TryBuildUnitInterval(
			    in domain,
			    in _unit,
			    in _profile,
			    out _,
			    out _))
			return ZonePositionResult.NoPosition(ZonePositionFailureReason.NoUnitFit);

		float outside = ZonePositionSurfaceMath.OutsideOffset(
			ResolveStandoff(in _unit, in _profile),
			domain.Depth);
		OpeningStanceCandidate left = ZonePositionOpeningMath.EvaluateSlot(
			in domain,
			OpeningSlotKind.Left,
			in _threat,
			in _unit,
			in _nav,
			in _profile,
			outside);
		OpeningStanceCandidate right = ZonePositionOpeningMath.EvaluateSlot(
			in domain,
			OpeningSlotKind.Right,
			in _threat,
			in _unit,
			in _nav,
			in _profile,
			outside);
		OpeningStanceCandidate inside = ZonePositionOpeningMath.EvaluateSlot(
			in domain,
			OpeningSlotKind.Inside,
			in _threat,
			in _unit,
			in _nav,
			in _profile,
			outside);
		OpeningStanceCandidate outsideSlot = ZonePositionOpeningMath.EvaluateSlot(
			in domain,
			OpeningSlotKind.Outside,
			in _threat,
			in _unit,
			in _nav,
			in _profile,
			outside);

		if (left.Suitable)
			return SuccessFromOpening(in left);
		if (right.Suitable)
			return SuccessFromOpening(in right);
		if (inside.Suitable)
			return SuccessFromOpening(in inside);
		if (outsideSlot.Suitable)
			return SuccessFromOpening(in outsideSlot);

		return ZonePositionResult.NoPosition(
			ZonePositionOpeningMath.CombineSlotFailures(in left, in right, in inside, in outsideSlot));
	}

	private static ZonePositionResult SuccessFromOpening(in OpeningStanceCandidate _candidate)
	{
		return ZonePositionResult.Success(
			_candidate.StancePosition,
			_candidate.DesiredFacing,
			ZoneExposureMode.Hidden);
	}

	private static ZonePositionResult SuccessFromObstacle(in ObstacleStanceCandidate _candidate)
	{
		return ZonePositionResult.Success(
			_candidate.StancePosition,
			_candidate.DesiredFacing,
			ZoneExposureMode.Hidden);
	}

	private static ZonePositionResult SuccessFromSuitability(in SurfaceEndSuitability _end)
	{
		Vector3 facing = ZonePositionSurfaceMath.DesiredFacing(_end.Normal, _end.SideSign);
		return ZonePositionResult.Success(_end.StancePosition, facing, ZoneExposureMode.Hidden);
	}

	private static ZonePositionResult SuccessFromCandidate(
		in SurfaceStanceCandidate _candidate,
		Vector3 _normal,
		int _sideSign)
	{
		Vector3 facing = ZonePositionSurfaceMath.DesiredFacing(_normal, _sideSign);
		return ZonePositionResult.Success(_candidate.StancePosition, facing, ZoneExposureMode.Hidden);
	}

	private static float ResolveStandoff(
		in ZonePositionUnitContext _unit,
		in ZonePositionSurfaceProfile _profile)
	{
		if (_unit.PreferredStandoffMeters > 0f)
			return _unit.PreferredStandoffMeters;
		return _profile.StandoffMeters;
	}

	private static ZonePositionSurfaceProfile ResolveProfile(ZonePositionSurfaceProfile _profile)
	{
		if (_profile.Sampler == null)
			return ZonePositionSurfaceProfile.Default;
		return _profile;
	}

	private static bool IsZoneValid(ProtectionZone _zone)
	{
		if (!Enum.IsDefined(typeof(ProtectionZoneType), _zone.GeometryType))
			return false;
		if (_zone.GeometryType == ProtectionZoneType.Corner)
			return ZonePositionCornerMath.HasBakeGeometry(_zone);
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
			return ZonePositionObstacleMath.HasBakeGeometry(_zone);
		if (_zone.GeometryType == ProtectionZoneType.Opening ||
		    _zone.GeometryType == ProtectionZoneType.Window)
			return ZonePositionOpeningMath.HasBakeGeometry(_zone);
		if (_zone.Width < c_MinWidth)
			return false;
		if (_zone.GeometryType == ProtectionZoneType.Wall &&
		    _zone.Axis.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		return true;
	}

	private static bool HasUnitDimensions(in ZonePositionUnitContext _unit)
	{
		return _unit.CapsuleRadius > 0f && _unit.CapsuleHeight > 0f;
	}
	#endregion
}
