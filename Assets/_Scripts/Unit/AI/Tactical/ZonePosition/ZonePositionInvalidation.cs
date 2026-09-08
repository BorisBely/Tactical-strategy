using System;
using UnityEngine;

/// <summary>
/// #13.2D.12 command identity for invalidation only. Does not select or issue commands.
/// </summary>
public enum ZonePositionCommandKind
{
	None = 0,
	Attack = 1,
	Defense = 2,
	Search = 3,
	Stay = 4,
	Reposition = 5
}

/// <summary>
/// Why a re-solve is requested. Flags coalesce in one tick.
/// </summary>
[Flags]
public enum ZonePositionResolveReason
{
	None = 0,
	InitialSolve = 1 << 0,
	ThreatDirectionChanged = 1 << 1,
	TargetChanged = 1 << 2,
	CommandChanged = 1 << 3,
	GeometryChanged = 1 << 4,
	CapabilitiesChanged = 1 << 5,
	CurrentPositionInvalid = 1 << 6
}

/// <summary>
/// Runtime inputs the scheduler may observe. Score is not a position-context key.
/// </summary>
public readonly struct ZonePositionRuntimeContext
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int TargetId;
	public readonly float TargetScore;
	public readonly ZonePositionCommandKind Command;
	public readonly ThreatDirectionKnowledge Threat;
	public readonly ZonePositionUnitContext Unit;
	public readonly ProtectionZone Zone;
	public readonly ZonePositionNavContext Nav;
	#endregion

	#region Constructors
	public ZonePositionRuntimeContext(
		int _unitId,
		int _targetId,
		float _targetScore,
		ZonePositionCommandKind _command,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		ProtectionZone _zone,
		in ZonePositionNavContext _nav)
	{
		UnitId = _unitId;
		TargetId = _targetId;
		TargetScore = _targetScore;
		Command = _command;
		Threat = _threat;
		Unit = _unit;
		Zone = _zone;
		Nav = _nav;
	}
	#endregion
}

/// <summary>
/// Last accepted solve snapshot. Not DesiredPosition cache for other units.
/// </summary>
public readonly struct ZonePositionAcceptedContext
{
	#region Public Fields
	public readonly bool HasResult;
	public readonly int SolveId;
	public readonly int UnitId;
	public readonly int TargetId;
	public readonly ZonePositionCommandKind Command;
	public readonly Vector3 ThreatDirection;
	public readonly ThreatDirectionState ThreatState;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly ProtectionCapabilities Capabilities;
	public readonly ProtectionZoneType GeometryType;
	public readonly Vector3 ZoneCenter;
	public readonly Vector3 ZoneAxis;
	public readonly float ZoneWidth;
	public readonly float ZoneDepth;
	public readonly Vector3 SurfaceNormal;
	public readonly bool NavMeshValid;
	public readonly Vector3 WorldPosition;
	public readonly ZonePositionResult Result;
	#endregion

	#region Constructors
	public ZonePositionAcceptedContext(
		bool _hasResult,
		int _solveId,
		int _unitId,
		int _targetId,
		ZonePositionCommandKind _command,
		Vector3 _threatDirection,
		ThreatDirectionState _threatState,
		int _zoneId,
		int _geometryVersion,
		ProtectionCapabilities _capabilities,
		ProtectionZoneType _geometryType,
		Vector3 _zoneCenter,
		Vector3 _zoneAxis,
		float _zoneWidth,
		float _zoneDepth,
		Vector3 _surfaceNormal,
		bool _navMeshValid,
		Vector3 _worldPosition,
		in ZonePositionResult _result)
	{
		HasResult = _hasResult;
		SolveId = _solveId;
		UnitId = _unitId;
		TargetId = _targetId;
		Command = _command;
		ThreatDirection = _threatDirection;
		ThreatState = _threatState;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		Capabilities = _capabilities;
		GeometryType = _geometryType;
		ZoneCenter = _zoneCenter;
		ZoneAxis = _zoneAxis;
		ZoneWidth = _zoneWidth;
		ZoneDepth = _zoneDepth;
		SurfaceNormal = _surfaceNormal;
		NavMeshValid = _navMeshValid;
		WorldPosition = _worldPosition;
		Result = _result;
	}
	#endregion

	#region Public Properties
	public static ZonePositionAcceptedContext Empty => default;
	#endregion

	#region Public Methods
	public static ZonePositionAcceptedContext Capture(
		in ZonePositionRuntimeContext _current,
		in ZonePositionResult _result,
		int _solveId)
	{
		ProtectionZone zone = _current.Zone;
		return new ZonePositionAcceptedContext(
			true,
			_solveId,
			_current.UnitId,
			_current.TargetId,
			_current.Command,
			_current.Threat.Direction,
			_current.Threat.State,
			zone != null ? zone.ZoneId : 0,
			zone != null ? zone.GeometryVersion : 0,
			zone != null ? zone.Capabilities : ProtectionCapabilities.None,
			zone != null ? zone.GeometryType : ProtectionZoneType.Wall,
			zone != null ? zone.Center : Vector3.zero,
			zone != null ? zone.Axis : Vector3.zero,
			zone != null ? zone.Width : 0f,
			zone != null ? zone.Depth : 0f,
			zone != null ? zone.SurfaceNormal : Vector3.zero,
			zone != null && zone.NavMeshValid,
			_current.Unit.WorldPosition,
			in _result);
	}
	#endregion
}

/// <summary>
/// ChangeDetected is not automatically ReSolveRequested.
/// </summary>
public readonly struct ZonePositionChangeReport
{
	#region Public Fields
	public readonly bool ChangeDetected;
	public readonly bool ReSolveRequested;
	public readonly ZonePositionResolveReason Reasons;
	#endregion

	#region Constructors
	public ZonePositionChangeReport(
		bool _changeDetected,
		bool _reSolveRequested,
		ZonePositionResolveReason _reasons)
	{
		ChangeDetected = _changeDetected;
		ReSolveRequested = _reSolveRequested;
		Reasons = _reasons;
	}
	#endregion
}

/// <summary>
/// Semantic change detector. Not a 50° tactical threshold. Solver does not call this.
/// </summary>
public static class ZonePositionInvalidation
{
	#region Constants
	public const float ThreatAngleEpsilonDegrees = 2f;
	public const float PositionDetectMeters = 0.01f;
	public const float PositionEnvelopeMeters = 0.35f;
	#endregion

	#region Public Methods
	public static ZonePositionChangeReport Evaluate(
		in ZonePositionAcceptedContext _accepted,
		in ZonePositionRuntimeContext _current)
	{
		if (!_accepted.HasResult)
		{
			return new ZonePositionChangeReport(
				true,
				true,
				ZonePositionResolveReason.InitialSolve);
		}

		ZonePositionResolveReason reasons = ZonePositionResolveReason.None;
		bool changeDetected = false;

		if (ThreatChanged(in _accepted, in _current.Threat, out bool threatNoise))
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.ThreatDirectionChanged;
		}
		else if (threatNoise)
			changeDetected = true;

		if (_accepted.TargetId != _current.TargetId)
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.TargetChanged;
		}

		if (_accepted.Command != _current.Command)
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.CommandChanged;
		}

		if (GeometryChanged(in _accepted, _current.Zone, out bool capabilitiesChanged))
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.GeometryChanged;
		}

		if (capabilitiesChanged)
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.CapabilitiesChanged;
		}

		float moveMeters = PlanarDistance(_accepted.WorldPosition, _current.Unit.WorldPosition);
		if (moveMeters > PositionEnvelopeMeters)
		{
			changeDetected = true;
			reasons |= ZonePositionResolveReason.CurrentPositionInvalid;
		}
		else if (moveMeters > PositionDetectMeters)
			changeDetected = true;

		return new ZonePositionChangeReport(
			changeDetected,
			reasons != ZonePositionResolveReason.None,
			reasons);
	}

	public static string FormatReasons(ZonePositionResolveReason _reasons)
	{
		if (_reasons == ZonePositionResolveReason.None)
			return "None";
		return _reasons.ToString().Replace(", ", "|");
	}
	#endregion

	#region Private Methods
	private static bool ThreatChanged(
		in ZonePositionAcceptedContext _accepted,
		in ThreatDirectionKnowledge _threat,
		out bool _noise)
	{
		_noise = false;
		if (_accepted.ThreatState != _threat.State)
			return true;
		float angle = PlanarAngleDegrees(_accepted.ThreatDirection, _threat.Direction);
		if (angle >= ThreatAngleEpsilonDegrees)
			return true;
		if (angle > 0.001f)
			_noise = true;
		return false;
	}

	private static bool GeometryChanged(
		in ZonePositionAcceptedContext _accepted,
		ProtectionZone _zone,
		out bool _capabilitiesChanged)
	{
		_capabilitiesChanged = false;
		if (_zone == null)
			return _accepted.ZoneId != 0;
		_capabilitiesChanged = _accepted.Capabilities != _zone.Capabilities;
		if (_accepted.ZoneId != _zone.ZoneId)
			return true;
		if (_accepted.GeometryVersion != _zone.GeometryVersion)
			return true;
		if (_accepted.GeometryType != _zone.GeometryType)
			return true;
		if (_accepted.ZoneCenter != _zone.Center)
			return true;
		if (_accepted.ZoneAxis != _zone.Axis)
			return true;
		if (!Mathf.Approximately(_accepted.ZoneWidth, _zone.Width))
			return true;
		if (!Mathf.Approximately(_accepted.ZoneDepth, _zone.Depth))
			return true;
		if (_accepted.SurfaceNormal != _zone.SurfaceNormal)
			return true;
		if (_accepted.NavMeshValid != _zone.NavMeshValid)
			return true;
		return false;
	}

	private static float PlanarAngleDegrees(Vector3 _a, Vector3 _b)
	{
		_a.y = 0f;
		_b.y = 0f;
		float magA = _a.sqrMagnitude;
		float magB = _b.sqrMagnitude;
		if (magA < 0.00000001f && magB < 0.00000001f)
			return 0f;
		if (magA < 0.00000001f || magB < 0.00000001f)
			return 180f;
		return Vector3.Angle(_a, _b);
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
	#endregion
}
