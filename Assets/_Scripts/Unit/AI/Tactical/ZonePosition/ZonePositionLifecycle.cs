using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2F.4 lifecycle state. Reached, Acquired, and Occupied are not synonyms.
/// Does not insert Reached into <see cref="ZoneReservationPhase"/>.
/// </summary>
public enum ZonePositionLifecycleState
{
	None = 0,
	Bound = 1,
	Reserved = 2,
	Approaching = 3,
	Reached = 4,
	Acquired = 5,
	Occupied = 6,
	Released = 7,
	Failed = 8
}

/// <summary>
/// Why the zone position lifecycle stopped short of Occupied. Explicit — not a silent C0.
/// </summary>
public enum ZonePositionLifecycleFailureReason
{
	None = 0,
	NoDesiredPosition = 1,
	ReservationDenied = 2,
	MoveRejected = 3,
	StaleDestination = 4,
	GeometryInvalid = 5,
	OccupancyRejected = 6,
	OutsideFootprint = 7,
	AgentStopped = 8,
	DestinationChanged = 9,
	NoReached = 10,
	NoReservation = 11,
	NoAcquired = 12
}

/// <summary>
/// #13.2F.4 diagnostic snapshot. One object instead of stitching several logs.
/// </summary>
public readonly struct ZonePositionLifecycleSnapshot
{
	#region Public Fields
	public readonly int ZoneId;
	public readonly int UnitId;
	public readonly int ReservationId;
	public readonly int DestinationVersion;
	public readonly int GeometryVersion;
	public readonly int DecisionId;
	public readonly Vector3 DesiredPosition;
	public readonly Vector3 Destination;
	public readonly bool Reserved;
	public readonly bool Approaching;
	public readonly bool Reached;
	public readonly bool Acquired;
	public readonly bool Occupied;
	public readonly ZonePositionLifecycleState State;
	public readonly ZonePositionLifecycleFailureReason FailureReason;
	public readonly ZoneReservationReason ReservationReason;
	#endregion

	#region Constructors
	public ZonePositionLifecycleSnapshot(
		int _zoneId,
		int _unitId,
		int _reservationId,
		int _destinationVersion,
		int _geometryVersion,
		int _decisionId,
		Vector3 _desiredPosition,
		Vector3 _destination,
		bool _reserved,
		bool _approaching,
		bool _reached,
		bool _acquired,
		bool _occupied,
		ZonePositionLifecycleState _state,
		ZonePositionLifecycleFailureReason _failureReason,
		ZoneReservationReason _reservationReason)
	{
		ZoneId = _zoneId;
		UnitId = _unitId;
		ReservationId = _reservationId;
		DestinationVersion = _destinationVersion;
		GeometryVersion = _geometryVersion;
		DecisionId = _decisionId;
		DesiredPosition = _desiredPosition;
		Destination = _destination;
		Reserved = _reserved;
		Approaching = _approaching;
		Reached = _reached;
		Acquired = _acquired;
		Occupied = _occupied;
		State = _state;
		FailureReason = _failureReason;
		ReservationReason = _reservationReason;
	}
	#endregion
}

/// <summary>
/// #13.2F.4 coordinator. Wires DesiredPosition → Destination → Reservation → #14 →
/// Reached → Acquired → Occupied. Does not change layer semantics. Not Group AI.
/// </summary>
public sealed class ZonePositionLifecycle
{
	#region Private Fields
	private readonly List<ZonePositionLifecycleState> m_Transitions =
		new List<ZonePositionLifecycleState>(8);
	private ZoneTacticalDestination m_Destination;
	private ZoneReservationResult m_Reservation;
	private ZoneTacticalIssueResult m_Issue;
	private ZonePositionLifecycleState m_State;
	private ZonePositionLifecycleFailureReason m_Failure;
	private int m_UnitId;
	private int m_DecisionId;
	private int m_CommittedDestinationVersion;
	private int m_NextDecisionId = 1;
	private bool m_Reserved;
	private bool m_Approaching;
	private bool m_Reached;
	private bool m_Acquired;
	private bool m_Occupied;
	private bool m_ArrivalStale;
	private bool m_OccupancyAllowed = true;
	private UnitNavigationReason m_MoveReason = UnitNavigationReason.Attack;
	private ZoneReservationBoard m_Board;
	#endregion

	#region Public Properties
	public ZonePositionLifecycleState State => m_State;
	public ZonePositionLifecycleFailureReason FailureReason => m_Failure;
	public ZoneTacticalDestination Destination => m_Destination;
	public ZoneReservationResult Reservation => m_Reservation;
	public ZoneTacticalIssueResult Issue => m_Issue;
	public int UnitId => m_UnitId;
	public int DecisionId => m_DecisionId;
	public int CommittedDestinationVersion => m_CommittedDestinationVersion;
	public bool Reserved => m_Reserved;
	public bool Approaching => m_Approaching;
	public bool Reached => m_Reached;
	public bool Acquired => m_Acquired;
	public bool Occupied => m_Occupied;
	public bool OccupancyAllowed
	{
		get => m_OccupancyAllowed;
		set => m_OccupancyAllowed = value;
	}

	public IReadOnlyList<ZonePositionLifecycleState> Transitions => m_Transitions;
	#endregion

	#region Public Methods
	public ZonePositionLifecycleSnapshot Snapshot()
	{
		return new ZonePositionLifecycleSnapshot(
			m_Destination.ZoneId,
			m_UnitId,
			m_Reservation.ReservationId,
			m_CommittedDestinationVersion != 0
				? m_CommittedDestinationVersion
				: m_Destination.DestinationVersion,
			m_Destination.GeometryVersion,
			m_DecisionId,
			m_Destination.DesiredPosition,
			m_Destination.Destination,
			m_Reserved,
			m_Approaching,
			m_Reached,
			m_Acquired,
			m_Occupied,
			m_State,
			m_Failure,
			m_Reservation.Reason);
	}

	public void BindDesired(
		in ZonePositionResult _result,
		ProtectionZone _zone,
		TacticalDestinationToken _token,
		int _unitId,
		int _decisionId = 0)
	{
		m_UnitId = _unitId;
		m_DecisionId = _decisionId > 0 ? _decisionId : m_NextDecisionId++;
		if (_decisionId >= m_NextDecisionId)
			m_NextDecisionId = _decisionId + 1;
		m_Destination = ZoneTacticalDestinationAdapter.Adapt(in _result, _zone, _token);
		m_Reservation = default;
		m_Issue = default;
		m_CommittedDestinationVersion = m_Destination.DestinationVersion;
		m_Reserved = false;
		m_Approaching = false;
		m_Reached = false;
		m_Acquired = false;
		m_Occupied = false;
		m_ArrivalStale = false;
		m_Failure = ZonePositionLifecycleFailureReason.None;
		m_Transitions.Clear();
		if (!m_Destination.IsReady)
		{
			m_Failure = ZonePositionLifecycleFailureReason.NoDesiredPosition;
			SetState(ZonePositionLifecycleState.Failed);
			return;
		}

		SetState(ZonePositionLifecycleState.Bound);
	}

	public ZoneReservationResult TryReserve(
		ZoneReservationBoard _board,
		float _now,
		Component _logActor = null)
	{
		if (_board == null || m_UnitId == 0)
		{
			Fail(ZonePositionLifecycleFailureReason.NoReservation);
			return default;
		}

		m_Board = _board;

		if (!m_Destination.IsReady)
		{
			Fail(ZonePositionLifecycleFailureReason.NoDesiredPosition);
			m_Reservation = _board.TryGrant(
				new ZoneReservationRequest(
					m_UnitId,
					m_Destination.ZoneId,
					m_Destination.GeometryVersion,
					m_Destination.DestinationVersion,
					Vector3.zero,
					false,
					0f,
					m_DecisionId),
				_now,
				_logActor);
			return m_Reservation;
		}

		var request = ZoneReservationRequest.Valid(
			m_UnitId,
			m_Destination.ZoneId,
			m_Destination.GeometryVersion,
			m_Destination.DestinationVersion,
			m_Destination.DesiredPosition,
			0f,
			m_DecisionId);
		m_Reservation = _board.TryGrant(in request, _now, _logActor);
		if (!m_Reservation.Granted)
		{
			m_Reserved = false;
			Fail(ZonePositionLifecycleFailureReason.ReservationDenied);
			ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
			return m_Reservation;
		}

		m_Reserved = true;
		m_Failure = ZonePositionLifecycleFailureReason.None;
		SetState(ZonePositionLifecycleState.Reserved);
		ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
		return m_Reservation;
	}

	public ZoneTacticalIssueResult TryIssue(
		ZoneReservationBoard _board,
		TacticalNavigationExecutor _executor,
		UnitAIController _controller,
		float _now,
		UnitNavigationReason _reason = UnitNavigationReason.Attack)
	{
		m_MoveReason = _reason;
		if (_board != null)
			m_Board = _board;
		if (!m_Reserved || !m_Reservation.Granted)
		{
			Fail(m_Destination.IsReady
				? ZonePositionLifecycleFailureReason.ReservationDenied
				: ZonePositionLifecycleFailureReason.NoDesiredPosition);
			m_Issue = new ZoneTacticalIssueResult(
				ZoneTacticalIssueStatus.Rejected,
				ZoneTacticalIssueRejectReason.MoveRejected,
				ZoneTacticalDestinationSource.None,
				m_Destination.ZoneId,
				m_Destination.GeometryVersion,
				Vector3.zero,
				m_Destination.IsReady ? m_Destination.DesiredPosition : Vector3.zero,
				_controller != null ? _controller.DestinationToken.Version : 0);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return m_Issue;
		}

		m_Issue = ZoneTacticalDestinationIssuer.Issue(
			in m_Destination, _executor, _controller, _reason);
		if (!m_Issue.IsIssued)
		{
			Fail(ZonePositionLifecycleFailureReason.MoveRejected);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return m_Issue;
		}

		m_CommittedDestinationVersion = m_Issue.DestinationVersion;
		if (_board != null)
			_board.StampDestinationVersion(m_UnitId, m_CommittedDestinationVersion, _now);
		_board?.ConfirmApproaching(m_UnitId, _now);
		m_Approaching = true;
		SetState(ZonePositionLifecycleState.Approaching);
		if (_executor != null && _executor.Reached)
			NoteReached(_controller);
		ZonePositionLifecycleLog.Emit(_controller, Snapshot());
		return m_Issue;
	}

	/// <summary>
	/// #13.2F.6: bind Ready destination without a second #14 Tick.
	/// Attack handler already owns the executor.
	/// </summary>
	public void NotifyIssued(UnitAIController _controller)
	{
		if (!m_Reserved || !m_Destination.IsReady)
			return;
		if (_controller != null)
			_controller.BindZoneTacticalDestination(in m_Destination);
		int version = _controller != null
			? _controller.DestinationToken.Version
			: m_Destination.DestinationVersion;
		if (m_Approaching)
		{
			if (version != m_CommittedDestinationVersion)
			{
				m_CommittedDestinationVersion = version;
				m_Board?.StampDestinationVersion(m_UnitId, version, Time.time);
			}

			return;
		}

		UnitDiagnosticCounters.AddZone("ZoneTacticalRequest");
		UnitDiagnosticCounters.AddZone("ZoneTacticalSuccess");
		UnitDiagnosticCounters.AddZone("ZoneTacticalDestination");
		UnitDiagnosticCounters.AddZone("ZoneTacticalMoveRequest");
		UnitDiagnosticCounters.AddZone("ZoneLifecycleMove");
		ZoneTacticalDestinationLog.Emit(_controller, in m_Destination);
		m_CommittedDestinationVersion = version;
		m_Approaching = true;
		m_Issue = new ZoneTacticalIssueResult(
			ZoneTacticalIssueStatus.Issued,
			ZoneTacticalIssueRejectReason.None,
			ZoneTacticalDestinationSource.ZoneDesiredPosition,
			m_Destination.ZoneId,
			m_Destination.GeometryVersion,
			m_Destination.Destination,
			m_Destination.DesiredPosition,
			version);
		SetState(ZonePositionLifecycleState.Approaching);
		ZonePositionLifecycleLog.Emit(_controller, Snapshot());
	}

	public void Continue(
		TacticalNavigationExecutor _executor,
		UnitAIController _controller)
	{
		if (!m_Reserved || !m_Destination.IsReady || m_ArrivalStale)
			return;
		ZoneTacticalDestinationIssuer.Continue(
			_executor, _controller, in m_Destination, m_MoveReason);
		if (_controller != null && !m_Reached)
		{
			int version = _controller.DestinationToken.Version;
			if (version != m_CommittedDestinationVersion)
			{
				m_CommittedDestinationVersion = version;
				m_Board?.StampDestinationVersion(m_UnitId, version, Time.time);
			}
		}

		if (_executor != null && _executor.Reached)
			NoteReached(_controller);
	}

	public void NoteReached(Component _logActor = null)
	{
		m_Reached = true;
		if (m_State == ZonePositionLifecycleState.Approaching ||
		    m_State == ZonePositionLifecycleState.Reserved)
			SetState(ZonePositionLifecycleState.Reached);
		UnitDiagnosticCounters.AddZone("ZoneLifecycleReached");
		UnitDiagnosticCounters.AddZone("ZoneTacticalReached");
		ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
	}

	public bool TryAcquire(
		ZoneReservationBoard _board,
		UnitAIController _controller,
		float _now)
	{
		if (!m_Reached)
		{
			Fail(ZonePositionLifecycleFailureReason.NoReached);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return false;
		}

		if (m_ArrivalStale)
		{
			Fail(m_Failure != ZonePositionLifecycleFailureReason.None
				? m_Failure
				: ZonePositionLifecycleFailureReason.StaleDestination);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return false;
		}

		if (!m_Reserved || _board == null ||
		    !_board.TryGetHeld(m_UnitId, _now, out ZoneReservationResult held) ||
		    !held.Granted)
		{
			Fail(ZonePositionLifecycleFailureReason.NoReservation);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return false;
		}

		TacticalDestinationToken token = _controller != null ? _controller.DestinationToken : null;
		int currentVersion = token != null ? token.Version : m_CommittedDestinationVersion;
		if (m_CommittedDestinationVersion > 0 && currentVersion != m_CommittedDestinationVersion)
		{
			Fail(ZonePositionLifecycleFailureReason.StaleDestination);
			ZonePositionLifecycleLog.Emit(_controller, Snapshot());
			return false;
		}

		if (token != null && m_CommittedDestinationVersion > 0)
		{
			if (!token.HasAcquireFor(m_CommittedDestinationVersion) &&
			    !token.ConfirmAcquire(m_CommittedDestinationVersion))
			{
				Fail(ZonePositionLifecycleFailureReason.StaleDestination);
				ZonePositionLifecycleLog.Emit(_controller, Snapshot());
				return false;
			}
		}

		_board.ConfirmAcquired(m_UnitId, _now);
		m_Acquired = true;
		m_Failure = ZonePositionLifecycleFailureReason.None;
		SetState(ZonePositionLifecycleState.Acquired);
		UnitDiagnosticCounters.AddZone("ZoneLifecycleAcquired");
		ZonePositionLifecycleLog.Emit(_controller, Snapshot());
		return true;
	}

	public bool TryOccupy(
		ZoneReservationBoard _board,
		Vector3 _actualPosition,
		float _now,
		Component _logActor = null)
	{
		if (!m_Acquired)
		{
			Fail(ZonePositionLifecycleFailureReason.NoAcquired);
			ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
			return false;
		}

		if (!m_OccupancyAllowed)
		{
			m_Occupied = false;
			FailKeepAcquired(ZonePositionLifecycleFailureReason.OccupancyRejected);
			ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
			return false;
		}

		if (_board == null)
		{
			FailKeepAcquired(ZonePositionLifecycleFailureReason.OccupancyRejected);
			ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
			return false;
		}

		ZoneReservationResult confirm = _board.TryConfirmOccupied(m_UnitId, _actualPosition, _now);
		if (!confirm.Granted || confirm.Phase != ZoneReservationPhase.Occupied)
		{
			m_Occupied = false;
			ZonePositionLifecycleFailureReason reason =
				confirm.Reason == ZoneReservationReason.OccupancyRejected
					? ZonePositionLifecycleFailureReason.OutsideFootprint
					: ZonePositionLifecycleFailureReason.OccupancyRejected;
			FailKeepAcquired(reason);
			ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
			return false;
		}

		m_Occupied = true;
		m_Reservation = confirm;
		m_Failure = ZonePositionLifecycleFailureReason.None;
		SetState(ZonePositionLifecycleState.Occupied);
		UnitDiagnosticCounters.AddZone("ZoneLifecycleOccupied");
		ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
		return true;
	}

	public ZoneReservationResult Release(
		ZoneReservationBoard _board,
		ZoneReservationReason _reason,
		float _now,
		Component _logActor = null)
	{
		ZoneReservationResult released = default;
		if (_board != null && m_UnitId != 0)
			released = _board.Release(m_UnitId, _reason, _now, _logActor);
		ClearOccupancyHold();
		m_Reserved = false;
		m_Approaching = false;
		m_Acquired = false;
		m_Occupied = false;
		m_Reservation = released;
		m_Failure = MapReleaseFailure(_reason);
		SetState(ZonePositionLifecycleState.Released);
		ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
		return released;
	}

	public void NotifyGeometryVersion(
		ZoneReservationBoard _board,
		int _geometryVersion,
		float _now,
		TacticalNavigationExecutor _executor = null,
		UnitAIController _controller = null)
	{
		_board?.NotifyGeometryVersion(_geometryVersion, _now, _controller);
		m_ArrivalStale = true;
		ClearOccupancyHold();
		m_Reserved = false;
		m_Approaching = false;
		m_Acquired = false;
		m_Occupied = false;
		if (_executor != null && _controller != null)
			_executor.Cancel(_controller);
		m_Failure = ZonePositionLifecycleFailureReason.GeometryInvalid;
		SetState(ZonePositionLifecycleState.Released);
		ZonePositionLifecycleLog.Emit(_controller, Snapshot());
	}

	public void NotifyDestinationChanged(
		ZoneReservationBoard _board,
		int _currentDestinationVersion,
		float _now,
		TacticalNavigationExecutor _executor = null,
		UnitAIController _controller = null)
	{
		if (_board != null && m_UnitId != 0)
			m_Reservation = _board.InvalidateDestinationVersion(
				m_UnitId, _currentDestinationVersion, _now, _controller);
		m_ArrivalStale = true;
		ClearOccupancyHold();
		m_Reserved = false;
		m_Approaching = false;
		m_Acquired = false;
		m_Occupied = false;
		if (_executor != null && _controller != null)
			_executor.Cancel(_controller);
		m_Failure = ZonePositionLifecycleFailureReason.DestinationChanged;
		SetState(ZonePositionLifecycleState.Released);
		ZonePositionLifecycleLog.Emit(_controller, Snapshot());
	}

	public void NoteAgentStopped(Component _logActor = null)
	{
		if (m_Reached)
			return;
		Fail(ZonePositionLifecycleFailureReason.AgentStopped);
		ZonePositionLifecycleLog.Emit(_logActor, Snapshot());
	}
	#endregion

	#region Private Methods
	private void SetState(ZonePositionLifecycleState _state)
	{
		m_State = _state;
		if (m_Transitions.Count == 0 || m_Transitions[m_Transitions.Count - 1] != _state)
			m_Transitions.Add(_state);
	}

	private void Fail(ZonePositionLifecycleFailureReason _reason)
	{
		m_Failure = _reason;
		UnitDiagnosticCounters.AddZone("ZoneLifecycleFailure");
		SetState(ZonePositionLifecycleState.Failed);
	}

	private void FailKeepAcquired(ZonePositionLifecycleFailureReason _reason)
	{
		m_Failure = _reason;
		UnitDiagnosticCounters.AddZone("ZoneLifecycleFailure");
		SetState(ZonePositionLifecycleState.Acquired);
	}

	private void ClearOccupancyHold()
	{
		m_Occupied = false;
	}

	private static ZonePositionLifecycleFailureReason MapReleaseFailure(ZoneReservationReason _reason)
	{
		switch (_reason)
		{
			case ZoneReservationReason.Death:
			case ZoneReservationReason.Unconscious:
			case ZoneReservationReason.CommandChanged:
			case ZoneReservationReason.Released:
				return ZonePositionLifecycleFailureReason.None;
			case ZoneReservationReason.GeometryInvalid:
				return ZonePositionLifecycleFailureReason.GeometryInvalid;
			case ZoneReservationReason.DestinationVersionChanged:
				return ZonePositionLifecycleFailureReason.DestinationChanged;
			default:
				return ZonePositionLifecycleFailureReason.None;
		}
	}
	#endregion
}
