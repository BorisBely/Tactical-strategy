using System.Collections.Generic;

public sealed class SquadVehicleSeatState
{
	private readonly Dictionary<VehicleId, Dictionary<VehicleSeatId, UnitId>> m_ByVehicle =
		new Dictionary<VehicleId, Dictionary<VehicleSeatId, UnitId>>(8);
	private readonly Dictionary<UnitId, VehicleSeatPlacement> m_ByUnit =
		new Dictionary<UnitId, VehicleSeatPlacement>();

	public int Count
	{
		get
		{
			int count = 0;
			foreach (KeyValuePair<VehicleId, Dictionary<VehicleSeatId, UnitId>> pair in m_ByVehicle)
				count += pair.Value.Count;
			return count;
		}
	}

	public bool IsSeated(UnitId _unitId)
	{
		return !_unitId.IsEmpty && m_ByUnit.ContainsKey(_unitId);
	}

	public bool TryGetSeatUnit(VehicleId _vehicleId, VehicleSeatId _seatId, out UnitId _unitId)
	{
		_unitId = UnitId.Empty;
		return m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats)
		       && seats.TryGetValue(_seatId, out _unitId);
	}

	public bool TryGetUnitSeat(UnitId _unitId, out VehicleSeatPlacement _placement)
	{
		return m_ByUnit.TryGetValue(_unitId, out _placement);
	}

	public int CountVehicle(VehicleId _vehicleId)
	{
		return m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats)
			? seats.Count
			: 0;
	}

	public void GetVehicleSeats(VehicleId _vehicleId, List<VehicleSeatPlacement> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		if (!m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats))
			return;

		foreach (KeyValuePair<VehicleSeatId, UnitId> pair in seats)
			_buffer.Add(new VehicleSeatPlacement(_vehicleId, pair.Key, pair.Value));
	}

	public bool Assign(VehicleId _vehicleId, VehicleSeatId _seatId, UnitId _unitId)
	{
		if (_vehicleId.IsEmpty || _unitId.IsEmpty)
			return false;

		if (m_ByUnit.TryGetValue(_unitId, out VehicleSeatPlacement existing)
		    && existing.VehicleId == _vehicleId
		    && existing.SeatId == _seatId)
		{
			return false;
		}

		ClearUnit(_unitId);

		if (!m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats))
		{
			seats = new Dictionary<VehicleSeatId, UnitId>(8);
			m_ByVehicle[_vehicleId] = seats;
		}

		if (seats.TryGetValue(_seatId, out UnitId previousUnit) && !previousUnit.IsEmpty)
			m_ByUnit.Remove(previousUnit);

		seats[_seatId] = _unitId;
		m_ByUnit[_unitId] = new VehicleSeatPlacement(_vehicleId, _seatId, _unitId);
		return true;
	}

	public bool ClearSeat(VehicleId _vehicleId, VehicleSeatId _seatId)
	{
		if (!m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats))
			return false;

		if (!seats.TryGetValue(_seatId, out UnitId unitId))
			return false;

		seats.Remove(_seatId);
		m_ByUnit.Remove(unitId);
		if (seats.Count == 0)
			m_ByVehicle.Remove(_vehicleId);
		return true;
	}

	public bool ClearUnit(UnitId _unitId)
	{
		if (_unitId.IsEmpty
		    || !m_ByUnit.TryGetValue(_unitId, out VehicleSeatPlacement placement))
		{
			return false;
		}

		m_ByUnit.Remove(_unitId);
		if (m_ByVehicle.TryGetValue(placement.VehicleId, out Dictionary<VehicleSeatId, UnitId> seats))
		{
			seats.Remove(placement.SeatId);
			if (seats.Count == 0)
				m_ByVehicle.Remove(placement.VehicleId);
		}

		return true;
	}

	public bool ClearVehicle(VehicleId _vehicleId)
	{
		if (!m_ByVehicle.TryGetValue(_vehicleId, out Dictionary<VehicleSeatId, UnitId> seats))
			return false;

		foreach (KeyValuePair<VehicleSeatId, UnitId> pair in seats)
			m_ByUnit.Remove(pair.Value);

		m_ByVehicle.Remove(_vehicleId);
		return true;
	}

	public void Clear()
	{
		m_ByVehicle.Clear();
		m_ByUnit.Clear();
	}

	public IEnumerable<KeyValuePair<UnitId, VehicleSeatPlacement>> CapturePlacements()
	{
		return m_ByUnit;
	}

	public List<VehicleSeatSnapshot> CaptureSnapshot()
	{
		List<VehicleSeatSnapshot> snapshot = new List<VehicleSeatSnapshot>(Count);
		foreach (KeyValuePair<VehicleId, Dictionary<VehicleSeatId, UnitId>> vehicle in m_ByVehicle)
		{
			foreach (KeyValuePair<VehicleSeatId, UnitId> seat in vehicle.Value)
			{
				snapshot.Add(new VehicleSeatSnapshot
				{
					VehicleId = vehicle.Key,
					SeatId = seat.Key,
					UnitId = seat.Value
				});
			}
		}

		return snapshot;
	}

	public void RestoreSnapshot(IReadOnlyList<VehicleSeatSnapshot> _snapshot)
	{
		Clear();
		if (_snapshot == null)
			return;

		for (int i = 0; i < _snapshot.Count; i++)
		{
			VehicleSeatSnapshot entry = _snapshot[i];
			Assign(entry.VehicleId, entry.SeatId, entry.UnitId);
		}
	}

	public SquadVehicleSeatState Clone()
	{
		SquadVehicleSeatState clone = new SquadVehicleSeatState();
		clone.RestoreSnapshot(CaptureSnapshot());
		return clone;
	}
}

public readonly struct VehicleSeatPlacement
{
	public VehicleSeatPlacement(VehicleId _vehicleId, VehicleSeatId _seatId, UnitId _unitId)
	{
		VehicleId = _vehicleId;
		SeatId = _seatId;
		UnitId = _unitId;
	}

	public VehicleId VehicleId { get; }
	public VehicleSeatId SeatId { get; }
	public UnitId UnitId { get; }
}

public sealed class VehicleSeatSnapshot
{
	public VehicleId VehicleId { get; set; }
	public VehicleSeatId SeatId { get; set; }
	public UnitId UnitId { get; set; }
}
