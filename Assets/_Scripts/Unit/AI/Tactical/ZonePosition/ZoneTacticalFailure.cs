using UnityEngine;

/// <summary>
/// #13.2F.5 why the zone tactical chain failed. Explicit — not a silent C0, not a collapsed NoPosition.
/// </summary>
public enum ZoneTacticalFailureReason
{
	None = 0,
	NoZone = 1,
	NoDesiredPosition = 2,
	ReservationDenied = 3,
	DestinationInvalid = 4,
	PathInvalid = 5,
	PathCancelled = 6,
	ArrivalFailed = 7,
	AcquireFailed = 8,
	OccupancyRejected = 9,
	GeometryStale = 10,
	DestinationStale = 11
}

/// <summary>
/// #13.2F.5 fallback policy. Separate from failure. Default for a zone request is None.
/// </summary>
public enum ZoneTacticalFallbackPolicy
{
	None = 0,
	MissionDestination = 1,
	LegacyCoverCandidate = 2,
	Stop = 3
}

/// <summary>
/// Zone-integrated request vs leftover legacy Attack. They must not mix.
/// </summary>
public enum ZoneTacticalRequestKind
{
	Zone = 0,
	Legacy = 1
}

/// <summary>
/// Outcome of one zone tactical execution attempt after failure classification.
/// </summary>
public enum ZoneTacticalExecutionStatus
{
	None = 0,
	Success = 1,
	Failed = 2
}

/// <summary>
/// Origin of a DummyC0 / mission-center destination. Unknown is forbidden after classification.
/// </summary>
public enum ZoneTacticalC0Kind
{
	None = 0,
	LegacyMissionDestination = 1,
	ZoneFallback = 2,
	ExplicitRequestedFallback = 3,
	Unknown = 4
}

/// <summary>
/// #13.2F.5 unified integration result. Failure ≠ Fallback.
/// </summary>
public readonly struct ZoneTacticalExecutionResult
{
	#region Public Fields
	public readonly ZoneTacticalExecutionStatus Status;
	public readonly ZoneTacticalFailureReason FailureReason;
	public readonly ZoneTacticalFallbackPolicy FallbackPolicy;
	public readonly ZoneTacticalRequestKind RequestKind;
	public readonly ZoneTacticalC0Kind C0Kind;
	public readonly int ZoneId;
	public readonly Vector3 DesiredPosition;
	public readonly Vector3 Destination;
	public readonly int ReservationId;
	public readonly bool FallbackRequested;
	public readonly bool FallbackAllowed;
	public readonly bool FallbackUsed;
	public readonly bool FallbackDenied;
	public readonly bool Reached;
	public readonly bool Acquired;
	public readonly bool Occupied;
	#endregion

	#region Constructors
	public ZoneTacticalExecutionResult(
		ZoneTacticalExecutionStatus _status,
		ZoneTacticalFailureReason _failureReason,
		ZoneTacticalFallbackPolicy _fallbackPolicy,
		ZoneTacticalRequestKind _requestKind,
		ZoneTacticalC0Kind _c0Kind,
		int _zoneId,
		Vector3 _desiredPosition,
		Vector3 _destination,
		int _reservationId,
		bool _fallbackRequested,
		bool _fallbackAllowed,
		bool _fallbackUsed,
		bool _fallbackDenied,
		bool _reached,
		bool _acquired,
		bool _occupied)
	{
		Status = _status;
		FailureReason = _failureReason;
		FallbackPolicy = _fallbackPolicy;
		RequestKind = _requestKind;
		C0Kind = _c0Kind;
		ZoneId = _zoneId;
		DesiredPosition = _desiredPosition;
		Destination = _destination;
		ReservationId = _reservationId;
		FallbackRequested = _fallbackRequested;
		FallbackAllowed = _fallbackAllowed;
		FallbackUsed = _fallbackUsed;
		FallbackDenied = _fallbackDenied;
		Reached = _reached;
		Acquired = _acquired;
		Occupied = _occupied;
	}
	#endregion

	#region Public Properties
	public bool IsFailed => Status == ZoneTacticalExecutionStatus.Failed;

	public bool IsSuccess => Status == ZoneTacticalExecutionStatus.Success;

	public bool CreatedZoneC0 =>
		RequestKind == ZoneTacticalRequestKind.Zone &&
		(C0Kind == ZoneTacticalC0Kind.ZoneFallback ||
		 C0Kind == ZoneTacticalC0Kind.ExplicitRequestedFallback);
	#endregion
}

/// <summary>
/// #13.2F.5. Classifies zone-chain failure and applies fallback only when explicitly allowed.
/// Zone failure + FallbackPolicy.None never invents C0 / MissionDestination.
/// </summary>
public static class ZoneTacticalFailure
{
	#region Public Methods
	public static ZoneTacticalFailureReason ClassifyAdapter(in ZoneTacticalDestination _destination)
	{
		if (_destination.IsReady)
			return ZoneTacticalFailureReason.None;
		if (_destination.RejectReason == ZoneTacticalDestinationRejectReason.NoZone)
			return ZoneTacticalFailureReason.NoZone;
		return ZoneTacticalFailureReason.NoDesiredPosition;
	}

	public static ZoneTacticalFailureReason ClassifyLifecycle(
		in ZonePositionLifecycleSnapshot _snapshot)
	{
		return MapLifecycle(_snapshot.FailureReason, _snapshot.Destination);
	}

	public static ZoneTacticalFailureReason Classify(
		in ZoneTacticalDestination _destination,
		in ZonePositionLifecycleSnapshot _snapshot)
	{
		if (_destination.RejectReason == ZoneTacticalDestinationRejectReason.NoZone)
			return ZoneTacticalFailureReason.NoZone;
		if (_destination.RejectReason == ZoneTacticalDestinationRejectReason.NoDesiredPosition)
			return ZoneTacticalFailureReason.NoDesiredPosition;
		if (_snapshot.FailureReason != ZonePositionLifecycleFailureReason.None)
			return MapLifecycle(_snapshot.FailureReason, _snapshot.Destination);
		if (!_destination.IsReady)
			return ZoneTacticalFailureReason.NoDesiredPosition;
		return ZoneTacticalFailureReason.None;
	}

	public static ZoneTacticalFailureReason Classify(ZonePositionLifecycle _life)
	{
		if (_life == null)
			return ZoneTacticalFailureReason.NoDesiredPosition;
		return Classify(_life.Destination, _life.Snapshot());
	}

	public static bool IsFallbackAllowed(
		ZoneTacticalRequestKind _kind,
		ZoneTacticalFallbackPolicy _policy)
	{
		if (_policy == ZoneTacticalFallbackPolicy.None)
			return false;
		if (_policy == ZoneTacticalFallbackPolicy.Stop)
			return true;
		if (_policy == ZoneTacticalFallbackPolicy.LegacyCoverCandidate)
			return _kind == ZoneTacticalRequestKind.Legacy;
		if (_policy == ZoneTacticalFallbackPolicy.MissionDestination)
			return _kind == ZoneTacticalRequestKind.Legacy || _kind == ZoneTacticalRequestKind.Zone;
		return false;
	}

	public static ZoneTacticalExecutionResult Success(
		int _zoneId,
		Vector3 _desiredPosition,
		Vector3 _destination,
		int _reservationId,
		bool _reached,
		bool _acquired,
		bool _occupied)
	{
		return new ZoneTacticalExecutionResult(
			ZoneTacticalExecutionStatus.Success,
			ZoneTacticalFailureReason.None,
			ZoneTacticalFallbackPolicy.None,
			ZoneTacticalRequestKind.Zone,
			ZoneTacticalC0Kind.None,
			_zoneId,
			_desiredPosition,
			_destination,
			_reservationId,
			false,
			false,
			false,
			false,
			_reached,
			_acquired,
			_occupied);
	}

	public static ZoneTacticalExecutionResult Resolve(
		ZoneTacticalRequestKind _kind,
		ZoneTacticalFailureReason _failure,
		ZoneTacticalFallbackPolicy _policy,
		int _zoneId,
		Vector3 _desiredPosition,
		Vector3 _currentDestination,
		int _reservationId,
		Vector3 _missionDestination,
		bool _reached = false,
		bool _acquired = false,
		bool _occupied = false)
	{
		if (_failure == ZoneTacticalFailureReason.None)
		{
			return new ZoneTacticalExecutionResult(
				ZoneTacticalExecutionStatus.Success,
				ZoneTacticalFailureReason.None,
				_policy,
				_kind,
				ZoneTacticalC0Kind.None,
				_zoneId,
				_desiredPosition,
				_currentDestination,
				_reservationId,
				false,
				false,
				false,
				false,
				_reached,
				_acquired,
				_occupied);
		}

		bool requested = _policy != ZoneTacticalFallbackPolicy.None;
		bool allowed = requested && IsFallbackAllowed(_kind, _policy);
		bool denied = requested && !allowed;
		bool used = false;
		Vector3 destination = Vector3.zero;
		ZoneTacticalC0Kind c0 = ZoneTacticalC0Kind.None;

		if (allowed)
		{
			used = true;
			if (_policy == ZoneTacticalFallbackPolicy.Stop)
			{
				destination = Vector3.zero;
				c0 = ZoneTacticalC0Kind.None;
			}
			else if (_policy == ZoneTacticalFallbackPolicy.MissionDestination)
			{
				destination = _missionDestination;
				c0 = ZoneTacticalC0Kind.ExplicitRequestedFallback;
				UnitDiagnosticCounters.NoteC0Kind("ExplicitRequestedFallback");
				if (IsSilentC0(destination))
					UnitDiagnosticCounters.AddPosition("DummyC0");
			}
			else if (_policy == ZoneTacticalFallbackPolicy.LegacyCoverCandidate)
			{
				destination = _currentDestination;
				c0 = ZoneTacticalC0Kind.LegacyMissionDestination;
				UnitDiagnosticCounters.NoteC0Kind("LegacyMissionDestination");
			}
		}
		else
		{
			destination = Vector3.zero;
			c0 = ZoneTacticalC0Kind.None;
		}

		if (_kind == ZoneTacticalRequestKind.Zone &&
		    _policy == ZoneTacticalFallbackPolicy.None &&
		    IsSilentC0(destination))
		{
			destination = Vector3.zero;
			c0 = ZoneTacticalC0Kind.None;
		}

		NoteC0Producer(c0);
		NoteFailureCounters(_failure, requested, allowed, used, denied);

		return new ZoneTacticalExecutionResult(
			ZoneTacticalExecutionStatus.Failed,
			_failure,
			_policy,
			_kind,
			c0,
			_zoneId,
			_desiredPosition,
			destination,
			_reservationId,
			requested,
			allowed,
			used,
			denied,
			_reached,
			_acquired,
			_occupied);
	}

	public static ZoneTacticalExecutionResult FromLifecycle(
		ZonePositionLifecycle _life,
		ZoneTacticalFallbackPolicy _policy,
		ZoneTacticalRequestKind _kind,
		Vector3 _missionDestination)
	{
		if (_life == null)
		{
			return Resolve(
				_kind,
				ZoneTacticalFailureReason.NoDesiredPosition,
				_policy,
				0,
				Vector3.zero,
				Vector3.zero,
				0,
				_missionDestination);
		}

		ZonePositionLifecycleSnapshot snap = _life.Snapshot();
		ZoneTacticalFailureReason failure = Classify(_life.Destination, in snap);
		if (failure == ZoneTacticalFailureReason.None &&
		    _life.State != ZonePositionLifecycleState.Failed)
		{
			return Success(
				snap.ZoneId,
				snap.DesiredPosition,
				snap.Destination,
				snap.ReservationId,
				snap.Reached,
				snap.Acquired,
				snap.Occupied);
		}

		if (failure == ZoneTacticalFailureReason.None)
			failure = ZoneTacticalFailureReason.DestinationInvalid;

		bool keepAcquired = failure == ZoneTacticalFailureReason.OccupancyRejected;
		return Resolve(
			_kind,
			failure,
			_policy,
			snap.ZoneId,
			snap.DesiredPosition,
			Vector3.zero,
			snap.ReservationId,
			_missionDestination,
			snap.Reached,
			keepAcquired && snap.Acquired,
			false);
	}

	public static bool IsSilentC0(Vector3 _destination)
	{
		return _destination == CombatTestArenaSpawner.ArenaCenterLocal;
	}

	public static bool IsUnknownFailure(ZoneTacticalFailureReason _reason)
	{
		return false;
	}
	#endregion

	#region Private Methods
	private static void NoteC0Producer(ZoneTacticalC0Kind _c0)
	{
		if (_c0 == ZoneTacticalC0Kind.ZoneFallback)
			UnitDiagnosticCounters.NoteC0Producer("Zone");
		else if (_c0 == ZoneTacticalC0Kind.LegacyMissionDestination)
			UnitDiagnosticCounters.NoteC0Producer("Legacy");
		else if (_c0 == ZoneTacticalC0Kind.ExplicitRequestedFallback)
			UnitDiagnosticCounters.NoteC0Producer("ExplicitFallback");
		else if (_c0 == ZoneTacticalC0Kind.Unknown)
			UnitDiagnosticCounters.NoteC0Producer("Unknown");
	}

	private static ZoneTacticalFailureReason MapLifecycle(
		ZonePositionLifecycleFailureReason _reason,
		Vector3 _destination)
	{
		switch (_reason)
		{
			case ZonePositionLifecycleFailureReason.None:
				return ZoneTacticalFailureReason.None;
			case ZonePositionLifecycleFailureReason.NoDesiredPosition:
				return ZoneTacticalFailureReason.NoDesiredPosition;
			case ZonePositionLifecycleFailureReason.ReservationDenied:
			case ZonePositionLifecycleFailureReason.NoReservation:
				return ZoneTacticalFailureReason.ReservationDenied;
			case ZonePositionLifecycleFailureReason.MoveRejected:
				return _destination == Vector3.zero
					? ZoneTacticalFailureReason.DestinationInvalid
					: ZoneTacticalFailureReason.PathInvalid;
			case ZonePositionLifecycleFailureReason.StaleDestination:
			case ZonePositionLifecycleFailureReason.DestinationChanged:
				return ZoneTacticalFailureReason.DestinationStale;
			case ZonePositionLifecycleFailureReason.GeometryInvalid:
				return ZoneTacticalFailureReason.GeometryStale;
			case ZonePositionLifecycleFailureReason.OccupancyRejected:
			case ZonePositionLifecycleFailureReason.OutsideFootprint:
				return ZoneTacticalFailureReason.OccupancyRejected;
			case ZonePositionLifecycleFailureReason.AgentStopped:
			case ZonePositionLifecycleFailureReason.NoReached:
				return ZoneTacticalFailureReason.ArrivalFailed;
			case ZonePositionLifecycleFailureReason.NoAcquired:
				return ZoneTacticalFailureReason.AcquireFailed;
			default:
				return ZoneTacticalFailureReason.DestinationInvalid;
		}
	}

	private static void NoteFailureCounters(
		ZoneTacticalFailureReason _failure,
		bool _requested,
		bool _allowed,
		bool _used,
		bool _denied)
	{
		UnitDiagnosticCounters.AddZone("ZoneFailure");
		UnitDiagnosticCounters.AddZone("ZoneFailure_" + _failure);
		if (_requested)
			UnitDiagnosticCounters.AddZone("ZoneFallbackRequested");
		if (_allowed)
			UnitDiagnosticCounters.AddZone("ZoneFallbackAllowed");
		if (_used)
			UnitDiagnosticCounters.AddZone("ZoneFallbackUsed");
		if (_denied)
			UnitDiagnosticCounters.AddZone("ZoneFallbackDenied");
	}
	#endregion
}
