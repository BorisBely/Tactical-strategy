using UnityEngine;

/// <summary>
/// #13.2D.2/.10 Surface end geometry and runtime suitability. Does not create bake zones.
/// End suitability and interior Surface sampling stay separate.
/// </summary>
public static class ZonePositionSurfaceEndMath
{
	#region Public Methods
	public static bool TryCreateEnds(ProtectionZone _zone, out SurfaceEnd _left, out SurfaceEnd _right)
	{
		_left = default;
		_right = default;
		if (_zone == null || _zone.GeometryType != ProtectionZoneType.Wall)
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.Axis, out Vector3 axis))
			return false;
		if (!ZonePositionSurfaceMath.TryPlanarUnit(_zone.SurfaceNormal, out Vector3 normal))
			return false;

		float half = _zone.Width * 0.5f;
		Vector3 center = _zone.Center;
		_left = new SurfaceEnd(
			SurfaceEndSide.Left,
			center - axis * half,
			axis,
			normal,
			-axis,
			-half);
		_right = new SurfaceEnd(
			SurfaceEndSide.Right,
			center + axis * half,
			axis,
			normal,
			axis,
			half);
		return true;
	}

	public static bool TryEvaluateEnds(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		out SurfaceEndSuitability _left,
		out SurfaceEndSuitability _right)
	{
		_left = default;
		_right = default;
		if (!TryCreateEnds(_zone, out SurfaceEnd leftEnd, out SurfaceEnd rightEnd))
			return false;

		ZonePositionSurfaceProfile profile = ResolveProfile(in _profile);
		bool unitFit = ZonePositionSurfaceMath.TryBuildInterval(
			_zone.Width,
			_unit.CapsuleRadius,
			_unit.ClearanceMeters,
			profile.EndMarginMeters,
			out float tMin,
			out float tMax);
		int side = ZonePositionSurfaceMath.ProtectionSideSign(_threat.Direction, leftEnd.Normal);
		float outside = ZonePositionSurfaceMath.OutsideOffset(
			ResolveStandoff(in _unit, in profile),
			_zone.Depth);
		_left = EvaluateEndSuitability(
			in leftEnd,
			_zone.Center,
			unitFit ? tMin : leftEnd.GeometricT,
			in _threat,
			in _nav,
			in profile,
			side,
			outside,
			unitFit);
		_right = EvaluateEndSuitability(
			in rightEnd,
			_zone.Center,
			unitFit ? tMax : rightEnd.GeometricT,
			in _threat,
			in _nav,
			in profile,
			side,
			outside,
			unitFit);
		return true;
	}

	public static SurfaceEndSelection SelectEnd(
		in SurfaceEndSuitability _left,
		in SurfaceEndSuitability _right)
	{
		if (_left.Valid && !_right.Valid)
			return SurfaceEndSelection.Left;
		if (!_left.Valid && _right.Valid)
			return SurfaceEndSelection.Right;
		if (_left.Valid && _right.Valid)
			return SurfaceEndSelection.BothValidUseInterior;
		return SurfaceEndSelection.None;
	}

	public static bool ThreatExposesEnd(Vector3 _threatDirection, Vector3 _outwardTangent)
	{
		Vector3 threat = _threatDirection;
		threat.y = 0f;
		if (threat.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr ||
		    _outwardTangent.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		threat.Normalize();
		return Vector3.Dot(threat, _outwardTangent) > ZonePositionSurfaceMath.ProtectionSideDot;
	}

	public static SurfaceStanceCandidate EvaluateEnd(
		in SurfaceEnd _end,
		float _intervalT,
		Vector3 _center,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		int _sideSign,
		float _outsideOffset)
	{
		return EvaluateEndSuitability(
			in _end,
			_center,
			_intervalT,
			in _threat,
			in _nav,
			in _profile,
			_sideSign,
			_outsideOffset,
			true).ToCandidate();
	}

	public static SurfaceStanceCandidate EvaluateInterior(
		float _intervalT,
		Vector3 _center,
		Vector3 _axis,
		Vector3 _normal,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		int _sideSign,
		float _outsideOffset)
	{
		Vector3 surfacePoint = ZonePositionSurfaceMath.SurfacePoint(_center, _axis, _intervalT);
		Vector3 stance = ZonePositionSurfaceMath.StandPosition(surfacePoint, _normal, _sideSign, _outsideOffset);
		return EvaluateStance(false, SurfaceEndSide.Left, _intervalT, stance, _normal, _sideSign, in _nav, in _profile);
	}

	public static ZonePositionFailureReason CombineEndFailures(
		in SurfaceEndSuitability _left,
		in SurfaceEndSuitability _right)
	{
		return CombineEndFailures(_left.ToCandidate(), _right.ToCandidate());
	}

	public static ZonePositionFailureReason CombineEndFailures(
		in SurfaceStanceCandidate _left,
		in SurfaceStanceCandidate _right)
	{
		if (_left.Reason == _right.Reason && _left.Reason != ZonePositionFailureReason.None)
			return _left.Reason;
		if (_left.Reason == ZonePositionFailureReason.NoNavMesh ||
		    _right.Reason == ZonePositionFailureReason.NoNavMesh)
			return ZonePositionFailureReason.NoNavMesh;
		if (_left.Reason == ZonePositionFailureReason.NoUnitFit ||
		    _right.Reason == ZonePositionFailureReason.NoUnitFit)
			return ZonePositionFailureReason.NoUnitFit;
		if (_left.Reason != ZonePositionFailureReason.None)
			return _left.Reason;
		if (_right.Reason != ZonePositionFailureReason.None)
			return _right.Reason;
		return ZonePositionFailureReason.NoCandidatePosition;
	}
	#endregion

	#region Private Methods
	private static SurfaceEndSuitability EvaluateEndSuitability(
		in SurfaceEnd _end,
		Vector3 _center,
		float _intervalT,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile,
		int _sideSign,
		float _outsideOffset,
		bool _unitFit)
	{
		bool geometric = _end.Axis.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr &&
		                 _end.Normal.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr;
		Vector3 surfacePoint = ZonePositionSurfaceMath.SurfacePoint(_center, _end.Axis, _intervalT);
		Vector3 stance = ZonePositionSurfaceMath.StandPosition(
			surfacePoint,
			_end.Normal,
			_sideSign,
			_outsideOffset);
		bool threatFit = !ThreatExposesEnd(_threat.Direction, _end.Tangent);

		bool navValid = true;
		Vector3 snapped = stance;
		if (_nav.Sampler != null && !_nav.Sampler.TrySample(stance, out snapped))
			navValid = false;

		bool clearanceValid = true;
		Vector3 protectionNormal = _end.Normal * (_sideSign >= 0 ? 1 : -1);
		if (_profile.Clearance != null && !_profile.Clearance.HasClearance(snapped, protectionNormal))
			clearanceValid = false;

		ZonePositionFailureReason reason = ZonePositionFailureReason.None;
		if (!geometric)
			reason = ZonePositionFailureReason.InvalidZone;
		else if (!_unitFit)
			reason = ZonePositionFailureReason.NoUnitFit;
		else if (!clearanceValid)
			reason = ZonePositionFailureReason.NoUnitFit;
		else if (!navValid)
			reason = ZonePositionFailureReason.NoNavMesh;
		else if (!threatFit)
			reason = ZonePositionFailureReason.NoCandidatePosition;

		bool valid = geometric && _unitFit && clearanceValid && navValid && threatFit;
		return new SurfaceEndSuitability(
			_end.Side,
			_end.Position,
			snapped,
			_end.Normal,
			_intervalT,
			_sideSign,
			geometric,
			navValid,
			_unitFit,
			clearanceValid,
			threatFit,
			valid,
			reason);
	}

	private static SurfaceStanceCandidate EvaluateStance(
		bool _isEnd,
		SurfaceEndSide _side,
		float _intervalT,
		Vector3 _stance,
		Vector3 _normal,
		int _sideSign,
		in ZonePositionNavContext _nav,
		in ZonePositionSurfaceProfile _profile)
	{
		Vector3 snapped = _stance;
		if (_nav.Sampler != null && !_nav.Sampler.TrySample(_stance, out snapped))
			return new SurfaceStanceCandidate(
				_isEnd,
				_side,
				_intervalT,
				_stance,
				false,
				ZonePositionFailureReason.NoNavMesh);

		Vector3 protectionNormal = _normal * (_sideSign >= 0 ? 1 : -1);
		if (_profile.Clearance != null && !_profile.Clearance.HasClearance(snapped, protectionNormal))
			return new SurfaceStanceCandidate(
				_isEnd,
				_side,
				_intervalT,
				snapped,
				false,
				ZonePositionFailureReason.NoUnitFit);

		return new SurfaceStanceCandidate(
			_isEnd,
			_side,
			_intervalT,
			snapped,
			true,
			ZonePositionFailureReason.None);
	}

	private static float ResolveStandoff(
		in ZonePositionUnitContext _unit,
		in ZonePositionSurfaceProfile _profile)
	{
		if (_unit.PreferredStandoffMeters > 0f)
			return _unit.PreferredStandoffMeters;
		return _profile.StandoffMeters;
	}

	private static ZonePositionSurfaceProfile ResolveProfile(in ZonePositionSurfaceProfile _profile)
	{
		if (_profile.Sampler == null)
			return ZonePositionSurfaceProfile.Default;
		return _profile;
	}
	#endregion
}
