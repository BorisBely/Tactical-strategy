using UnityEngine;

/// <summary>
/// #13.2F.1 issue status. Issued is a MOVE_REQUEST through frozen #14, not Occupied.
/// </summary>
public enum ZoneTacticalIssueStatus
{
	None = 0,
	Issued = 1,
	Rejected = 2
}

/// <summary>
/// Why Issue did not send a zone destination to #14. Explicit — not a silent C0.
/// </summary>
public enum ZoneTacticalIssueRejectReason
{
	None = 0,
	NoDesiredPosition = 1,
	NoZone = 2,
	MoveRejected = 3
}

/// <summary>
/// #13.2F.1 result of handing <see cref="ZoneTacticalDestination"/> to frozen #14.
/// Does not reserve, occupy, or rewrite the executor.
/// </summary>
public readonly struct ZoneTacticalIssueResult
{
	#region Public Fields
	public readonly ZoneTacticalIssueStatus Status;
	public readonly ZoneTacticalIssueRejectReason RejectReason;
	public readonly ZoneTacticalDestinationSource Source;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly Vector3 Destination;
	public readonly Vector3 DesiredPosition;
	public readonly int DestinationVersion;
	#endregion

	#region Constructors
	public ZoneTacticalIssueResult(
		ZoneTacticalIssueStatus _status,
		ZoneTacticalIssueRejectReason _rejectReason,
		ZoneTacticalDestinationSource _source,
		int _zoneId,
		int _geometryVersion,
		Vector3 _destination,
		Vector3 _desiredPosition,
		int _destinationVersion)
	{
		Status = _status;
		RejectReason = _rejectReason;
		Source = _source;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		Destination = _destination;
		DesiredPosition = _desiredPosition;
		DestinationVersion = _destinationVersion;
	}
	#endregion

	#region Public Properties
	public bool IsIssued => Status == ZoneTacticalIssueStatus.Issued;

	public bool IsRejected => Status == ZoneTacticalIssueStatus.Rejected;
	#endregion
}

/// <summary>
/// #13.2F.1. Hands a ready zone destination to existing <see cref="TacticalNavigationExecutor"/>.
/// Does not solve, reserve, occupy, CoverScore, or invent C0 / MissionDestination.
/// </summary>
public static class ZoneTacticalDestinationIssuer
{
	#region Public Methods
	public static ZoneTacticalIssueResult Issue(
		in ZoneTacticalDestination _destination,
		TacticalNavigationExecutor _executor,
		UnitAIController _controller)
	{
		return Issue(in _destination, _executor, _controller, UnitNavigationReason.Attack);
	}

	public static ZoneTacticalIssueResult Issue(
		in ZoneTacticalDestination _destination,
		TacticalNavigationExecutor _executor,
		UnitAIController _controller,
		UnitNavigationReason _reason)
	{
		UnitDiagnosticCounters.AddZone("ZoneTacticalRequest");
		if (_controller != null)
			_controller.BindZoneTacticalDestination(in _destination);

		if (!_destination.IsReady)
		{
			ZoneTacticalIssueRejectReason reject = MapAdapterReject(_destination.RejectReason);
			UnitDiagnosticCounters.AddZone("ZoneTacticalNoPosition");
			ZoneTacticalDestinationLog.Emit(_controller, in _destination);
			return new ZoneTacticalIssueResult(
				ZoneTacticalIssueStatus.Rejected,
				reject,
				ZoneTacticalDestinationSource.None,
				_destination.ZoneId,
				_destination.GeometryVersion,
				Vector3.zero,
				Vector3.zero,
				TokenVersion(_controller));
		}

		if (_executor == null || _controller == null)
		{
			UnitDiagnosticCounters.AddZone("ZoneTacticalNoPosition");
			ZoneTacticalDestinationLog.Emit(_controller, in _destination);
			return new ZoneTacticalIssueResult(
				ZoneTacticalIssueStatus.Rejected,
				ZoneTacticalIssueRejectReason.MoveRejected,
				ZoneTacticalDestinationSource.None,
				_destination.ZoneId,
				_destination.GeometryVersion,
				Vector3.zero,
				_destination.DesiredPosition,
				TokenVersion(_controller));
		}

		ZoneTacticalDestinationLog.Emit(_controller, in _destination);
		UnitDiagnosticCounters.AddZone("ZoneTacticalSuccess");
		UnitDiagnosticCounters.AddZone("ZoneTacticalDestination");
		_executor.Tick(
			_controller,
			true,
			_destination.Destination,
			TacticalArrivalMath.WalkArrivalRadius(UnitAIState.Attack, false),
			_reason);

		if (!_executor.Issued && !_executor.Reached)
		{
			UnitDiagnosticCounters.AddZone("ZoneTacticalNoPosition");
			return new ZoneTacticalIssueResult(
				ZoneTacticalIssueStatus.Rejected,
				ZoneTacticalIssueRejectReason.MoveRejected,
				ZoneTacticalDestinationSource.None,
				_destination.ZoneId,
				_destination.GeometryVersion,
				Vector3.zero,
				_destination.DesiredPosition,
				TokenVersion(_controller));
		}

		UnitDiagnosticCounters.AddZone("ZoneTacticalMoveRequest");
		return new ZoneTacticalIssueResult(
			ZoneTacticalIssueStatus.Issued,
			ZoneTacticalIssueRejectReason.None,
			ZoneTacticalDestinationSource.ZoneDesiredPosition,
			_destination.ZoneId,
			_destination.GeometryVersion,
			_destination.Destination,
			_destination.DesiredPosition,
			TokenVersion(_controller));
	}

	public static void Continue(
		TacticalNavigationExecutor _executor,
		UnitAIController _controller,
		in ZoneTacticalDestination _destination,
		UnitNavigationReason _reason)
	{
		if (_executor == null || _controller == null || !_destination.IsReady)
			return;
		_executor.Tick(
			_controller,
			true,
			_destination.Destination,
			TacticalArrivalMath.WalkArrivalRadius(UnitAIState.Attack, false),
			_reason);
	}
	#endregion

	#region Private Methods
	private static ZoneTacticalIssueRejectReason MapAdapterReject(
		ZoneTacticalDestinationRejectReason _reason)
	{
		if (_reason == ZoneTacticalDestinationRejectReason.NoZone)
			return ZoneTacticalIssueRejectReason.NoZone;
		return ZoneTacticalIssueRejectReason.NoDesiredPosition;
	}

	private static int TokenVersion(UnitAIController _controller)
	{
		return _controller != null ? _controller.DestinationToken.Version : 0;
	}
	#endregion
}
