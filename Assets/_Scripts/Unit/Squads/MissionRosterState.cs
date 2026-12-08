using System.Collections.Generic;

public sealed class MissionRosterState
{
	private readonly List<UnitId> m_Units = new List<UnitId>(24);
	private readonly HashSet<UnitId> m_UnitSet = new HashSet<UnitId>();
	private readonly List<VehicleId> m_Vehicles = new List<VehicleId>(8);
	private readonly HashSet<VehicleId> m_VehicleSet = new HashSet<VehicleId>();

	public IReadOnlyList<UnitId> MissionUnitIds => m_Units;
	public IReadOnlyList<VehicleId> MissionVehicleIds => m_Vehicles;
	public int UnitCount => m_Units.Count;
	public int VehicleCount => m_Vehicles.Count;

	public bool ContainsUnit(UnitId _unitId)
	{
		return m_UnitSet.Contains(_unitId);
	}

	public bool ContainsVehicle(VehicleId _vehicleId)
	{
		return m_VehicleSet.Contains(_vehicleId);
	}

	public void GetFreeMissionUnits(SquadRepository _repository, List<UnitId> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		for (int i = 0; i < m_Units.Count; i++)
		{
			if (_repository == null || !_repository.TryGetMembership(m_Units[i], out _))
				_buffer.Add(m_Units[i]);
		}
	}

	public void SyncWithRepository(SquadRepository _repository)
	{
		if (_repository == null)
			return;

		HashSet<UnitId> validUnits = new HashSet<UnitId>();
		HashSet<VehicleId> validVehicles = new HashSet<VehicleId>();
		List<UnitId> orderedUnits = new List<UnitId>(24);
		List<VehicleId> orderedVehicles = new List<VehicleId>(8);

		for (int i = 0; i < _repository.Order.Count; i++)
		{
			SquadDefinition squad = _repository.GetSquad(_repository.Order[i]);
			if (squad == null)
				continue;

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
				{
					UnitId unitId = subgroup.UnitIds[k];
					validUnits.Add(unitId);
					if (!m_UnitSet.Contains(unitId))
						orderedUnits.Add(unitId);
				}
			}

			if (squad.AssignedVehicle.HasValue)
			{
				VehicleId vehicleId = squad.AssignedVehicle.Value;
				validVehicles.Add(vehicleId);
				if (!m_VehicleSet.Contains(vehicleId))
					orderedVehicles.Add(vehicleId);
			}
		}

		for (int i = m_Units.Count - 1; i >= 0; i--)
		{
			if (!validUnits.Contains(m_Units[i]))
				RemoveUnit(m_Units[i]);
		}

		for (int i = m_Vehicles.Count - 1; i >= 0; i--)
		{
			if (!validVehicles.Contains(m_Vehicles[i]))
				RemoveVehicle(m_Vehicles[i]);
		}

		for (int i = 0; i < orderedUnits.Count; i++)
			AddUnit(orderedUnits[i]);

		for (int i = 0; i < orderedVehicles.Count; i++)
			AddVehicle(orderedVehicles[i]);
	}

	public bool IsFreeOnMission(UnitId _unitId, SquadRepository _repository)
	{
		return m_UnitSet.Contains(_unitId)
		       && (_repository == null || !_repository.TryGetMembership(_unitId, out _));
	}

	public MissionRosterSnapshot Capture()
	{
		MissionRosterSnapshot snapshot = new MissionRosterSnapshot();
		for (int i = 0; i < m_Units.Count; i++)
			snapshot.UnitIds.Add(m_Units[i]);
		for (int i = 0; i < m_Vehicles.Count; i++)
			snapshot.VehicleIds.Add(m_Vehicles[i]);
		return snapshot;
	}

	public void ApplySnapshot(MissionRosterSnapshot _snapshot)
	{
		Clear();
		if (_snapshot == null)
			return;

		for (int i = 0; i < _snapshot.UnitIds.Count; i++)
			AddUnit(_snapshot.UnitIds[i]);
		for (int i = 0; i < _snapshot.VehicleIds.Count; i++)
			AddVehicle(_snapshot.VehicleIds[i]);
	}

	public MissionRosterState Clone()
	{
		MissionRosterState clone = new MissionRosterState();
		clone.ApplySnapshot(Capture());
		return clone;
	}

	internal bool AddUnit(UnitId _unitId)
	{
		if (_unitId.IsEmpty || !m_UnitSet.Add(_unitId))
			return false;

		m_Units.Add(_unitId);
		return true;
	}

	internal bool RemoveUnit(UnitId _unitId)
	{
		if (!m_UnitSet.Remove(_unitId))
			return false;

		m_Units.Remove(_unitId);
		return true;
	}

	internal bool AddVehicle(VehicleId _vehicleId)
	{
		if (_vehicleId.IsEmpty || !m_VehicleSet.Add(_vehicleId))
			return false;

		m_Vehicles.Add(_vehicleId);
		return true;
	}

	internal bool RemoveVehicle(VehicleId _vehicleId)
	{
		if (!m_VehicleSet.Remove(_vehicleId))
			return false;

		m_Vehicles.Remove(_vehicleId);
		return true;
	}

	internal void Clear()
	{
		m_Units.Clear();
		m_UnitSet.Clear();
		m_Vehicles.Clear();
		m_VehicleSet.Clear();
	}
}

public sealed class MissionRosterSnapshot
{
	public List<UnitId> UnitIds { get; } = new List<UnitId>(24);
	public List<VehicleId> VehicleIds { get; } = new List<VehicleId>(8);

	public MissionRosterSnapshot Clone()
	{
		MissionRosterSnapshot clone = new MissionRosterSnapshot();
		clone.UnitIds.AddRange(UnitIds);
		clone.VehicleIds.AddRange(VehicleIds);
		return clone;
	}
}
