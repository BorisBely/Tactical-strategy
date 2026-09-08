using UnityEngine;

/// <summary>
/// #13.2F.0 adapter status. Ready is a destination payload, not a Move.
/// </summary>
public enum ZoneTacticalDestinationStatus
{
	None = 0,
	Ready = 1,
	Rejected = 2
}

/// <summary>
/// Where this destination came from. Not DiagnosticDestinationSource.
/// C0 / MissionPoint / legacy cover destination are not valid sources here.
/// </summary>
public enum ZoneTacticalDestinationSource
{
	None = 0,
	ZoneDesiredPosition = 1
}

/// <summary>
/// Why Adapt produced no destination. Explicit — not a silent C0.
/// </summary>
public enum ZoneTacticalDestinationRejectReason
{
	None = 0,
	NoDesiredPosition = 1,
	NoZone = 2
}

/// <summary>
/// #13.2F.0 ZonePositionResult → tactical destination payload.
/// Not Occupied, not MOVE_REQUEST, not a legacy cover destination.
/// </summary>
public readonly struct ZoneTacticalDestination
{
	#region Public Fields
	public readonly ZoneTacticalDestinationStatus Status;
	public readonly ZoneTacticalDestinationSource Source;
	public readonly ZoneTacticalDestinationRejectReason RejectReason;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly Vector3 Destination;
	public readonly Vector3 DesiredPosition;
	public readonly Vector3 DesiredFacing;
	public readonly ZoneExposureMode ExposureMode;
	public readonly int DestinationVersion;
	#endregion

	#region Constructors
	public ZoneTacticalDestination(
		ZoneTacticalDestinationStatus _status,
		ZoneTacticalDestinationSource _source,
		ZoneTacticalDestinationRejectReason _rejectReason,
		int _zoneId,
		int _geometryVersion,
		Vector3 _destination,
		Vector3 _desiredPosition,
		Vector3 _desiredFacing,
		ZoneExposureMode _exposureMode,
		int _destinationVersion)
	{
		Status = _status;
		Source = _source;
		RejectReason = _rejectReason;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		Destination = _destination;
		DesiredPosition = _desiredPosition;
		DesiredFacing = _desiredFacing;
		ExposureMode = _exposureMode;
		DestinationVersion = _destinationVersion;
	}
	#endregion

	#region Public Properties
	public bool IsReady => Status == ZoneTacticalDestinationStatus.Ready;

	public bool IsRejected => Status == ZoneTacticalDestinationStatus.Rejected;

	public bool HasDestination => IsReady;
	#endregion
}

/// <summary>
/// #13.2F.0 adapter. Maps solver result to a destination DTO for frozen #14.
/// Does not Move, bump TacticalDestinationToken, reserve, occupy, or call G6.
/// </summary>
public static class ZoneTacticalDestinationAdapter
{
	#region Public Methods
	public static ZoneTacticalDestination Adapt(
		in ZonePositionResult _result,
		ProtectionZone _zone)
	{
		return Adapt(in _result, _zone, null);
	}

	public static ZoneTacticalDestination Adapt(
		in ZonePositionResult _result,
		ProtectionZone _zone,
		TacticalDestinationToken _token)
	{
		int version = _token != null ? _token.Version : 0;
		int zoneId = _zone != null ? _zone.ZoneId : 0;
		int geometryVersion = _zone != null ? _zone.GeometryVersion : 0;
		Vector3 desired = _result.HasDesiredPosition ? _result.DesiredPosition : Vector3.zero;
		Vector3 facing = _result.HasDesiredFacing ? _result.DesiredFacing : Vector3.zero;
		ZoneExposureMode exposure = _result.HasDesiredPosition ? _result.ExposureMode : ZoneExposureMode.None;

		if (_zone == null)
		{
			return new ZoneTacticalDestination(
				ZoneTacticalDestinationStatus.Rejected,
				ZoneTacticalDestinationSource.None,
				ZoneTacticalDestinationRejectReason.NoZone,
				0,
				0,
				Vector3.zero,
				desired,
				facing,
				exposure,
				version);
		}

		if (_result.Status != ZonePositionStatus.Success || !_result.HasDesiredPosition)
		{
			return new ZoneTacticalDestination(
				ZoneTacticalDestinationStatus.Rejected,
				ZoneTacticalDestinationSource.None,
				ZoneTacticalDestinationRejectReason.NoDesiredPosition,
				zoneId,
				geometryVersion,
				Vector3.zero,
				Vector3.zero,
				Vector3.zero,
				ZoneExposureMode.None,
				version);
		}

		return new ZoneTacticalDestination(
			ZoneTacticalDestinationStatus.Ready,
			ZoneTacticalDestinationSource.ZoneDesiredPosition,
			ZoneTacticalDestinationRejectReason.None,
			zoneId,
			geometryVersion,
			desired,
			desired,
			facing,
			exposure,
			version);
	}
	#endregion
}
