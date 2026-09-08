using System;
using UnityEngine;

/// <summary>
/// #13.2E.1 Expected vs Actual. Not a new ExposureMode classifier.
/// </summary>
public enum ZoneExposureValidationStatus
{
	Match = 0,
	Mismatch = 1
}

/// <summary>
/// Why Expected != Actual. Pose error is not reposition.
/// </summary>
[Flags]
public enum ZoneExposureValidationReason
{
	None = 0,
	PositionError = 1 << 0,
	FacingError = 1 << 1,
	ProtectionRayMismatch = 1 << 2
}

/// <summary>
/// #13.2E diagnostic DTO. Does not own DesiredPosition.
/// </summary>
public readonly struct ZoneExposureValidationResult
{
	#region Public Fields
	public readonly ZoneExposureValidationStatus Status;
	public readonly ZoneExposureMode Expected;
	public readonly ZoneExposureMode Actual;
	public readonly ZoneExposureValidationReason Reason;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly Vector3 DesiredPosition;
	public readonly Vector3 ActualPosition;
	public readonly Vector3 DesiredFacing;
	public readonly Vector3 ActualFacing;
	public readonly Vector3 ThreatDirection;
	public readonly float PositionErrorMeters;
	public readonly float FacingErrorDegrees;
	#endregion

	#region Constructors
	public ZoneExposureValidationResult(
		ZoneExposureValidationStatus _status,
		ZoneExposureMode _expected,
		ZoneExposureMode _actual,
		ZoneExposureValidationReason _reason,
		int _zoneId,
		int _geometryVersion,
		Vector3 _desiredPosition,
		Vector3 _actualPosition,
		Vector3 _desiredFacing,
		Vector3 _actualFacing,
		Vector3 _threatDirection,
		float _positionErrorMeters,
		float _facingErrorDegrees)
	{
		Status = _status;
		Expected = _expected;
		Actual = _actual;
		Reason = _reason;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		DesiredPosition = _desiredPosition;
		ActualPosition = _actualPosition;
		DesiredFacing = _desiredFacing;
		ActualFacing = _actualFacing;
		ThreatDirection = _threatDirection;
		PositionErrorMeters = _positionErrorMeters;
		FacingErrorDegrees = _facingErrorDegrees;
	}
	#endregion

	#region Public Properties
	public bool IsMatch => Status == ZoneExposureValidationStatus.Match;

	public bool IsMismatch => Status == ZoneExposureValidationStatus.Mismatch;
	#endregion
}

/// <summary>
/// #13.2E.1/.2 Actual exposure validation. Reuses #13.2D.9 classification.
/// Does not re-select DesiredPosition. Does not Move / Destination / Fire.
/// </summary>
public static class ZoneExposureValidation
{
	#region Constants
	public const float PositionEpsilonMeters = 0.08f;
	public const float FacingEpsilonDegrees = 10f;
	#endregion

	#region Public Methods
	public static bool TryClassifyActual(
		ProtectionZone _zone,
		Vector3 _actualPosition,
		Vector3 _actualFacing,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		out ZoneExposureMode _mode,
		out ZoneExposureReason _classifyReason)
	{
		return ZonePositionExposureMath.TryClassify(
			_zone,
			_actualPosition,
			_actualFacing,
			in _threat,
			in _unit,
			out _mode,
			out _classifyReason);
	}

	public static ZoneExposureValidationResult Validate(
		in ZonePositionResult _expected,
		Vector3 _actualPosition,
		Vector3 _actualFacing,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit)
	{
		ZoneExposureMode expected = _expected.HasDesiredPosition
			? _expected.ExposureMode
			: ZoneExposureMode.None;
		Vector3 desiredPosition = _expected.HasDesiredPosition ? _expected.DesiredPosition : Vector3.zero;
		Vector3 desiredFacing = _expected.HasDesiredFacing ? _expected.DesiredFacing : Vector3.zero;

		ZoneExposureMode actual = ZoneExposureMode.None;
		if (!TryClassifyActual(
			    _zone,
			    _actualPosition,
			    _actualFacing,
			    in _threat,
			    in _unit,
			    out actual,
			    out _))
			actual = ZoneExposureMode.None;

		float positionError = PlanarDistance(desiredPosition, _actualPosition);
		float facingError = PlanarAngleDegrees(desiredFacing, _actualFacing);
		bool modesMatch = expected == actual && expected != ZoneExposureMode.None;
		ZoneExposureValidationReason reason = ZoneExposureValidationReason.None;
		if (!modesMatch)
		{
			if (positionError > PositionEpsilonMeters)
				reason |= ZoneExposureValidationReason.PositionError;
			if (facingError > FacingEpsilonDegrees)
				reason |= ZoneExposureValidationReason.FacingError;
			if (reason == ZoneExposureValidationReason.None)
				reason = ZoneExposureValidationReason.ProtectionRayMismatch;
		}

		return new ZoneExposureValidationResult(
			modesMatch ? ZoneExposureValidationStatus.Match : ZoneExposureValidationStatus.Mismatch,
			expected,
			actual,
			reason,
			_zone != null ? _zone.ZoneId : 0,
			_zone != null ? _zone.GeometryVersion : 0,
			desiredPosition,
			_actualPosition,
			desiredFacing,
			_actualFacing,
			_threat.Direction,
			positionError,
			facingError);
	}

	public static string FormatReason(ZoneExposureValidationReason _reason)
	{
		if (_reason == ZoneExposureValidationReason.None)
			return "None";
		return _reason.ToString().Replace(", ", "|");
	}
	#endregion

	#region Private Methods
	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static float PlanarAngleDegrees(Vector3 _a, Vector3 _b)
	{
		_a.y = 0f;
		_b.y = 0f;
		if (_a.sqrMagnitude < 0.00000001f || _b.sqrMagnitude < 0.00000001f)
			return _a.sqrMagnitude < 0.00000001f && _b.sqrMagnitude < 0.00000001f ? 0f : 180f;
		return Vector3.Angle(_a, _b);
	}
	#endregion
}
