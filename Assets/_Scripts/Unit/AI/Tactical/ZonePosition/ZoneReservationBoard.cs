using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2F.2 zone reservation board. Grant / Deny by runtime footprint.
/// Not ZonePositionSolver. Not CoverOccupancyBoard. Not 16 Surface slots.
/// Does not Move, Adapt destination, occupy cover, or change DesiredPosition.
/// </summary>
public sealed class ZoneReservationBoard
{
	#region Nested
	private sealed class Record
	{
		public int ReservationId;
		public int UnitId;
		public int ZoneId;
		public int GeometryVersion;
		public int DestinationVersion;
		public Vector3 DesiredPosition;
		public ZoneReservationFootprint Footprint;
		public ZoneReservationPhase Phase;
		public int Sequence;
		public float CreatedAt;
		public float ExpiresAt;
	}
	#endregion

	#region Constants
	public const float DefaultReservationTtlSeconds = 8f;
	public const float DefaultFootprintRadius = 0.9f;
	public const int FixedSurfaceSlotCount = 0;
	#endregion

	#region Private Fields
	private readonly Dictionary<int, Record> m_ByReservationId = new Dictionary<int, Record>(32);
	private readonly Dictionary<int, int> m_ByUnitId = new Dictionary<int, int>(32);
	private readonly List<int> m_Scratch = new List<int>(16);
	private readonly List<ZoneReservationFootprint> m_FootprintScratch = new List<ZoneReservationFootprint>(16);
	private int m_NextReservationId = 1;
	private int m_NextSequence = 1;
	private int m_GeometryVersion = 1;
	private float m_ReservationTtlSeconds = DefaultReservationTtlSeconds;
	private float m_DefaultFootprintRadius = DefaultFootprintRadius;
	#endregion

	#region Public Properties
	public int ActiveCount => m_ByReservationId.Count;
	public int GeometryVersion => m_GeometryVersion;

	public float ReservationTtlSeconds
	{
		get => m_ReservationTtlSeconds;
		set => m_ReservationTtlSeconds = Mathf.Max(0.05f, value);
	}

	public float FootprintRadius
	{
		get => m_DefaultFootprintRadius;
		set => m_DefaultFootprintRadius = Mathf.Max(0.05f, value);
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Lower sequence wins. Equal sequence: lower UnitId wins. Deterministic, not random.
	/// </summary>
	public static int CompareArbitration(int _sequenceA, int _unitIdA, int _sequenceB, int _unitIdB)
	{
		int sequenceCompare = _sequenceA.CompareTo(_sequenceB);
		if (sequenceCompare != 0)
			return sequenceCompare;
		return _unitIdA.CompareTo(_unitIdB);
	}

	public void Tick(float _now)
	{
		ExpireDue(_now);
	}

	public ZoneReservationResult TryGrant(
		in ZoneReservationRequest _request,
		float _now,
		Component _logActor = null)
	{
		ExpireDue(_now);
		if (!_request.HasDesiredPosition)
		{
			ZoneReservationResult noPosition = Deny(
				in _request,
				default,
				ZoneReservationReason.DeniedNoDesiredPosition,
				0,
				0);
			ZoneReservationLog.Emit(_logActor, in noPosition);
			return noPosition;
		}

		if (!_request.IsStructurallyValid)
		{
			ZoneReservationResult invalid = Deny(
				in _request,
				default,
				ZoneReservationReason.DeniedInvalidRequest,
				0,
				0);
			ZoneReservationLog.Emit(_logActor, in invalid);
			return invalid;
		}

		ZoneReservationFootprint footprint = _request.ToFootprint(m_DefaultFootprintRadius);
		if (TryGetRecord(_request.UnitId, out Record held) && held != null)
		{
			if (held.ZoneId == _request.ZoneId &&
			    held.DestinationVersion == _request.DestinationVersion)
			{
				held.ExpiresAt = ExpiryFor(held.Phase, _now);
				ZoneReservationResult same = FromRecord(
					held,
					true,
					ZoneReservationReason.Idempotent);
				ZoneReservationLog.Emit(_logActor, in same);
				return same;
			}

			RemoveRecord(held, ZoneReservationReason.DestinationVersionChanged, _now, null);
		}

		if (TryFindOverlap(_request.UnitId, _request.ZoneId, in footprint, out Record conflict) &&
		    conflict != null)
		{
			ZoneReservationResult denied = Deny(
				in _request,
				footprint,
				ZoneReservationReason.DeniedOverlap,
				conflict.UnitId,
				conflict.ReservationId);
			ZoneReservationLog.Emit(_logActor, in denied);
			return denied;
		}

		int sequence = _request.Sequence > 0 ? _request.Sequence : m_NextSequence++;
		if (_request.Sequence >= m_NextSequence)
			m_NextSequence = _request.Sequence + 1;

		var record = new Record
		{
			ReservationId = m_NextReservationId++,
			UnitId = _request.UnitId,
			ZoneId = _request.ZoneId,
			GeometryVersion = _request.GeometryVersion,
			DestinationVersion = _request.DestinationVersion,
			DesiredPosition = _request.DesiredPosition,
			Footprint = footprint,
			Phase = ZoneReservationPhase.Reserved,
			Sequence = sequence,
			CreatedAt = _now,
			ExpiresAt = _now + m_ReservationTtlSeconds
		};
		m_ByReservationId[record.ReservationId] = record;
		m_ByUnitId[record.UnitId] = record.ReservationId;
		ZoneReservationResult granted = FromRecord(record, true, ZoneReservationReason.Granted);
		ZoneReservationLog.Emit(_logActor, in granted);
		return granted;
	}

	public ZoneReservationResult Heartbeat(int _unitId, float _now)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		record.ExpiresAt = ExpiryFor(record.Phase, _now);
		return FromRecord(record, true, ZoneReservationReason.Idempotent);
	}

	public ZoneReservationResult ConfirmApproaching(int _unitId, float _now)
	{
		return AdvancePhase(_unitId, ZoneReservationPhase.Approaching, _now);
	}

	public ZoneReservationResult ConfirmAcquired(int _unitId, float _now)
	{
		return AdvancePhase(_unitId, ZoneReservationPhase.Acquired, _now);
	}

	/// <summary>
	/// Zone-board phase only. Does not write CoverOccupancyBoard or DesiredPosition.
	/// F.2 tests may still call this. F.4 occupancy uses <see cref="TryConfirmOccupied"/>.
	/// </summary>
	public ZoneReservationResult ConfirmOccupied(int _unitId, float _now)
	{
		return AdvancePhase(_unitId, ZoneReservationPhase.Occupied, _now);
	}

	/// <summary>
	/// After MOVE_REQUEST bumps DestinationVersion, stamp the live reservation so
	/// later invalidation matches the committed token. Does not Grant, Move, or Occupy.
	/// </summary>
	public ZoneReservationResult StampDestinationVersion(
		int _unitId,
		int _destinationVersion,
		float _now)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		record.DestinationVersion = _destinationVersion;
		record.ExpiresAt = ExpiryFor(record.Phase, _now);
		return FromRecord(record, true, ZoneReservationReason.Idempotent);
	}

	/// <summary>
	/// Acquired → Occupied only when the unit is inside the reserved footprint.
	/// Does not write CoverOccupancyBoard. Reached is not enough.
	/// </summary>
	public ZoneReservationResult TryConfirmOccupied(
		int _unitId,
		Vector3 _actualPosition,
		float _now)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		if (record.Phase != ZoneReservationPhase.Acquired)
			return EmitHeldDeny(record, ZoneReservationReason.RequestInvalid);
		if (!IsInsideFootprint(in record.Footprint, _actualPosition))
			return EmitHeldDeny(record, ZoneReservationReason.OccupancyRejected);
		return AdvancePhase(_unitId, ZoneReservationPhase.Occupied, _now);
	}

	public ZoneReservationResult Release(
		int _unitId,
		ZoneReservationReason _reason,
		float _now,
		Component _logActor = null)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		return RemoveRecord(record, _reason, _now, _logActor);
	}

	public ZoneReservationResult ReleaseOnDeath(int _unitId, float _now, Component _logActor = null)
	{
		return Release(_unitId, ZoneReservationReason.Death, _now, _logActor);
	}

	public ZoneReservationResult ReleaseOnUnconscious(int _unitId, float _now, Component _logActor = null)
	{
		return Release(_unitId, ZoneReservationReason.Unconscious, _now, _logActor);
	}

	public ZoneReservationResult ReleaseOnCommandChange(int _unitId, float _now, Component _logActor = null)
	{
		return Release(_unitId, ZoneReservationReason.CommandChanged, _now, _logActor);
	}

	public ZoneReservationResult ReleaseOnPathInvalid(int _unitId, float _now, Component _logActor = null)
	{
		return Release(_unitId, ZoneReservationReason.PathInvalid, _now, _logActor);
	}

	public ZoneReservationResult ReleaseOnInvalidDestination(int _unitId, float _now, Component _logActor = null)
	{
		return Release(_unitId, ZoneReservationReason.RequestInvalid, _now, _logActor);
	}

	public void NotifyGeometryVersion(int _geometryVersion, float _now, Component _logActor = null)
	{
		if (_geometryVersion == m_GeometryVersion)
			return;
		m_GeometryVersion = _geometryVersion;
		ReleaseAll(ZoneReservationReason.GeometryInvalid, _now, _logActor);
	}

	public ZoneReservationResult InvalidateDestinationVersion(
		int _unitId,
		int _currentDestinationVersion,
		float _now,
		Component _logActor = null)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		if (record.DestinationVersion == _currentDestinationVersion)
			return FromRecord(record, true, ZoneReservationReason.Idempotent);
		return RemoveRecord(record, ZoneReservationReason.DestinationVersionChanged, _now, _logActor);
	}

	public bool TryGetHeld(int _unitId, float _now, out ZoneReservationResult _result)
	{
		ExpireDue(_now);
		_result = default;
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return false;
		_result = FromRecord(record, true, ZoneReservationReason.Granted);
		return true;
	}

	public bool HasFixedSurfaceSlots()
	{
		return FixedSurfaceSlotCount > 0;
	}

	/// <summary>
	/// Active footprints on this zone. Ignores <paramref name="_ignoreUnitId"/> (own reservation).
	/// Not occupancy.
	/// </summary>
	public PositionExclusion CreateExclusion(int _zoneId, int _ignoreUnitId, float _candidateRadius)
	{
		m_FootprintScratch.Clear();
		if (_zoneId == 0)
			return PositionExclusion.None;
		foreach (KeyValuePair<int, Record> pair in m_ByReservationId)
		{
			Record record = pair.Value;
			if (record == null || record.ZoneId != _zoneId)
				continue;
			if (_ignoreUnitId != 0 && record.UnitId == _ignoreUnitId)
				continue;
			m_FootprintScratch.Add(record.Footprint);
		}

		return PositionExclusion.FromFootprints(
			_zoneId,
			_ignoreUnitId,
			_candidateRadius,
			m_FootprintScratch);
	}

	public int CopyActiveFootprints(int _zoneId, int _ignoreUnitId, List<ZoneReservationFootprint> _dest)
	{
		if (_dest == null)
			return 0;
		_dest.Clear();
		foreach (KeyValuePair<int, Record> pair in m_ByReservationId)
		{
			Record record = pair.Value;
			if (record == null || record.ZoneId != _zoneId)
				continue;
			if (_ignoreUnitId != 0 && record.UnitId == _ignoreUnitId)
				continue;
			_dest.Add(record.Footprint);
		}

		return _dest.Count;
	}
	#endregion

	#region Private Methods
	private ZoneReservationResult AdvancePhase(int _unitId, ZoneReservationPhase _phase, float _now)
	{
		ExpireDue(_now);
		if (!TryGetRecord(_unitId, out Record record) || record == null)
			return EmptyDeny(_unitId, ZoneReservationReason.None);
		if ((int)_phase >= (int)record.Phase)
			record.Phase = _phase;
		record.ExpiresAt = ExpiryFor(record.Phase, _now);
		return FromRecord(record, true, ZoneReservationReason.Granted);
	}

	private float ExpiryFor(ZoneReservationPhase _phase, float _now)
	{
		if (_phase == ZoneReservationPhase.Acquired || _phase == ZoneReservationPhase.Occupied)
			return float.PositiveInfinity;
		return _now + m_ReservationTtlSeconds;
	}

	private bool TryGetRecord(int _unitId, out Record _record)
	{
		_record = null;
		if (_unitId == 0 || !m_ByUnitId.TryGetValue(_unitId, out int reservationId))
			return false;
		return m_ByReservationId.TryGetValue(reservationId, out _record) && _record != null;
	}

	private bool TryFindOverlap(
		int _unitId,
		int _zoneId,
		in ZoneReservationFootprint _footprint,
		out Record _conflict)
	{
		_conflict = null;
		foreach (KeyValuePair<int, Record> pair in m_ByReservationId)
		{
			Record record = pair.Value;
			if (record == null || record.UnitId == _unitId || record.ZoneId != _zoneId)
				continue;
			if (!record.Footprint.Overlaps(in _footprint))
				continue;
			_conflict = record;
			return true;
		}

		return false;
	}

	private void ExpireDue(float _now)
	{
		m_Scratch.Clear();
		foreach (KeyValuePair<int, Record> pair in m_ByReservationId)
		{
			Record record = pair.Value;
			if (record == null)
				continue;
			if (record.Phase == ZoneReservationPhase.Acquired ||
			    record.Phase == ZoneReservationPhase.Occupied)
				continue;
			if (_now <= record.ExpiresAt)
				continue;
			m_Scratch.Add(pair.Key);
		}

		for (int i = 0; i < m_Scratch.Count; i++)
		{
			if (!m_ByReservationId.TryGetValue(m_Scratch[i], out Record record) || record == null)
				continue;
			RemoveRecord(record, ZoneReservationReason.Timeout, _now, null);
		}
	}

	private void ReleaseAll(ZoneReservationReason _reason, float _now, Component _logActor)
	{
		m_Scratch.Clear();
		foreach (KeyValuePair<int, Record> pair in m_ByReservationId)
			m_Scratch.Add(pair.Key);
		for (int i = 0; i < m_Scratch.Count; i++)
		{
			if (!m_ByReservationId.TryGetValue(m_Scratch[i], out Record record) || record == null)
				continue;
			RemoveRecord(record, _reason, _now, _logActor);
		}
	}

	private ZoneReservationResult RemoveRecord(
		Record _record,
		ZoneReservationReason _reason,
		float _now,
		Component _logActor)
	{
		m_ByReservationId.Remove(_record.ReservationId);
		if (m_ByUnitId.TryGetValue(_record.UnitId, out int mapped) && mapped == _record.ReservationId)
			m_ByUnitId.Remove(_record.UnitId);
		_record.Phase = ZoneReservationPhase.Released;
		_record.ExpiresAt = _now;
		ZoneReservationResult released = FromRecord(_record, false, _reason);
		ZoneReservationLog.Emit(_logActor, in released);
		return released;
	}

	private static ZoneReservationResult FromRecord(
		Record _record,
		bool _granted,
		ZoneReservationReason _reason)
	{
		return new ZoneReservationResult(
			_granted,
			_record.ReservationId,
			_record.UnitId,
			_record.ZoneId,
			_record.GeometryVersion,
			_record.DestinationVersion,
			_record.DesiredPosition,
			_record.Footprint,
			_reason,
			_record.Phase,
			_record.UnitId,
			_record.Sequence);
	}

	private static ZoneReservationResult Deny(
		in ZoneReservationRequest _request,
		ZoneReservationFootprint _footprint,
		ZoneReservationReason _reason,
		int _ownerUnitId,
		int _reservationId)
	{
		return new ZoneReservationResult(
			false,
			_reservationId,
			_request.UnitId,
			_request.ZoneId,
			_request.GeometryVersion,
			_request.DestinationVersion,
			_request.HasDesiredPosition ? _request.DesiredPosition : Vector3.zero,
			_footprint,
			_reason,
			ZoneReservationPhase.None,
			_ownerUnitId,
			_request.Sequence);
	}

	private static bool IsInsideFootprint(in ZoneReservationFootprint _footprint, Vector3 _actual)
	{
		float radius = _footprint.Radius;
		float dx = _actual.x - _footprint.Center.x;
		float dz = _actual.z - _footprint.Center.z;
		return dx * dx + dz * dz <= radius * radius;
	}

	private static ZoneReservationResult HeldDeny(Record _record, ZoneReservationReason _reason)
	{
		return new ZoneReservationResult(
			false,
			_record.ReservationId,
			_record.UnitId,
			_record.ZoneId,
			_record.GeometryVersion,
			_record.DestinationVersion,
			_record.DesiredPosition,
			_record.Footprint,
			_reason,
			_record.Phase,
			_record.UnitId,
			_record.Sequence);
	}

	private static ZoneReservationResult EmitHeldDeny(Record _record, ZoneReservationReason _reason)
	{
		ZoneReservationResult denied = HeldDeny(_record, _reason);
		ZoneReservationLog.Emit(null, in denied);
		return denied;
	}

	private static ZoneReservationResult EmptyDeny(int _unitId, ZoneReservationReason _reason)
	{
		return new ZoneReservationResult(
			false,
			0,
			_unitId,
			0,
			0,
			0,
			Vector3.zero,
			default,
			_reason,
			ZoneReservationPhase.None,
			0,
			0);
	}
	#endregion
}
