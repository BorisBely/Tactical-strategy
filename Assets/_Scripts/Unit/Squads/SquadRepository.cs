using System;
using System.Collections.Generic;

public readonly struct SquadMembership
{
	public SquadMembership(SquadId _squadId, SubgroupId _subgroupId)
	{
		SquadId = _squadId;
		SubgroupId = _subgroupId;
	}

	public SquadId SquadId { get; }
	public SubgroupId SubgroupId { get; }
}

public sealed class SquadRepository
{
	private readonly Dictionary<SquadId, SquadDefinition> m_Squads =
		new Dictionary<SquadId, SquadDefinition>();
	private readonly List<SquadId> m_Order = new List<SquadId>(8);
	private readonly Dictionary<UnitId, SquadMembership> m_Membership =
		new Dictionary<UnitId, SquadMembership>();
	private readonly Dictionary<VehicleId, SquadId> m_VehicleAssignments =
		new Dictionary<VehicleId, SquadId>();
	private readonly Dictionary<SubgroupId, SquadId> m_SubgroupOwners =
		new Dictionary<SubgroupId, SquadId>();

	public int Count => m_Squads.Count;
	public IReadOnlyList<SquadId> Order => m_Order;
	public IEnumerable<SquadDefinition> Squads => m_Squads.Values;
	public int AssignedVehicleCount => m_VehicleAssignments.Count;

	public bool TryGetSquad(SquadId _squadId, out SquadDefinition _squad)
	{
		return m_Squads.TryGetValue(_squadId, out _squad);
	}

	public SquadDefinition GetSquad(SquadId _squadId)
	{
		m_Squads.TryGetValue(_squadId, out SquadDefinition squad);
		return squad;
	}

	public SquadDefinition GetSquadAt(int _index)
	{
		if (_index < 0 || _index >= m_Order.Count)
			return null;

		return GetSquad(m_Order[_index]);
	}

	public bool TryGetMembership(UnitId _unitId, out SquadMembership _membership)
	{
		return m_Membership.TryGetValue(_unitId, out _membership);
	}

	public bool TryGetSubgroupOwner(SubgroupId _subgroupId, out SquadId _squadId)
	{
		return m_SubgroupOwners.TryGetValue(_subgroupId, out _squadId);
	}

	public bool TryGetSquadForVehicle(VehicleId _vehicleId, out SquadId _squadId)
	{
		return m_VehicleAssignments.TryGetValue(_vehicleId, out _squadId);
	}

	public bool ContainsUnit(UnitId _unitId)
	{
		return m_Membership.ContainsKey(_unitId);
	}

	public int CountUnits(SquadId _squadId)
	{
		SquadDefinition squad = GetSquad(_squadId);
		return squad != null ? squad.UnitCount : 0;
	}

	public void GetUnits(SquadId _squadId, List<UnitId> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();

		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null)
			return;

		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				_buffer.Add(subgroup.UnitIds[j]);
		}
	}

	internal SquadDefinition AddSquad(int _displayNumber = 0)
	{
		SquadId squadId = SquadId.New();
		return AddSquadWithId(squadId, _displayNumber);
	}

	internal SquadDefinition AddSquadWithId(SquadId _squadId, int _displayNumber)
	{
		if (_squadId.IsEmpty || m_Squads.ContainsKey(_squadId))
			return null;

		int displayNumber = _displayNumber > 0 ? _displayNumber : ResolveSmallestFreeDisplayNumber();
		SquadDefinition squad = new SquadDefinition(_squadId, displayNumber);

		m_Squads.Add(_squadId, squad);
		m_Order.Add(_squadId);
		return squad;
	}

	internal bool RemoveSquad(SquadId _squadId)
	{
		if (!m_Squads.TryGetValue(_squadId, out SquadDefinition squad))
			return false;

		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				m_Membership.Remove(subgroup.UnitIds[j]);

			m_SubgroupOwners.Remove(subgroup.Id);
		}

		if (squad.AssignedVehicle.HasValue)
		{
			VehicleId vehicleId = squad.AssignedVehicle.Value;
			if (m_VehicleAssignments.TryGetValue(vehicleId, out SquadId owner) && owner == _squadId)
				m_VehicleAssignments.Remove(vehicleId);
		}

		m_Squads.Remove(_squadId);
		m_Order.Remove(_squadId);
		return true;
	}

	internal SubgroupDefinition AddSubgroup(SquadId _squadId, string _displayName = null)
	{
		return AddSubgroupWithId(_squadId, SubgroupId.New(), _displayName);
	}

	internal SubgroupDefinition AddSubgroupWithId(SquadId _squadId, SubgroupId _subgroupId, string _displayName = null)
	{
		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null || _subgroupId.IsEmpty || m_SubgroupOwners.ContainsKey(_subgroupId))
			return null;

		SubgroupDefinition subgroup = squad.AddSubgroup(_subgroupId, _displayName);
		if (subgroup == null)
			return null;

		m_SubgroupOwners.Add(_subgroupId, _squadId);
		return subgroup;
	}

	internal bool RemoveSubgroup(SquadId _squadId, SubgroupId _subgroupId)
	{
		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null)
			return false;

		SubgroupDefinition subgroup = squad.FindSubgroup(_subgroupId);
		if (subgroup == null)
			return false;

		for (int i = 0; i < subgroup.UnitIds.Count; i++)
			m_Membership.Remove(subgroup.UnitIds[i]);

		subgroup.ClearUnits();
		squad.RemoveSubgroup(_subgroupId);
		m_SubgroupOwners.Remove(_subgroupId);
		return true;
	}

	internal bool MoveSubgroup(SquadId _squadId, SubgroupId _subgroupId, int _targetIndex)
	{
		SquadDefinition squad = GetSquad(_squadId);
		return squad != null && squad.MoveSubgroup(_subgroupId, _targetIndex);
	}

	internal bool TryMoveSubgroup(SubgroupId _subgroupId, SquadId _targetSquadId, int _targetIndex)
	{
		if (!m_SubgroupOwners.TryGetValue(_subgroupId, out SquadId sourceSquadId))
			return false;

		SquadDefinition sourceSquad = GetSquad(sourceSquadId);
		SquadDefinition targetSquad = GetSquad(_targetSquadId);
		if (sourceSquad == null || targetSquad == null)
			return false;

		if (sourceSquadId == _targetSquadId)
			return sourceSquad.MoveSubgroup(_subgroupId, _targetIndex);

		SubgroupDefinition subgroup = sourceSquad.FindSubgroup(_subgroupId);
		if (subgroup == null)
			return false;

		int sourceIndex = sourceSquad.IndexOfSubgroup(_subgroupId);
		sourceSquad.RemoveSubgroup(_subgroupId);
		if (!targetSquad.InsertSubgroup(_targetIndex, subgroup))
		{
			sourceSquad.InsertSubgroup(sourceIndex, subgroup);
			return false;
		}

		m_SubgroupOwners[_subgroupId] = _targetSquadId;

		for (int i = 0; i < subgroup.UnitIds.Count; i++)
			m_Membership[subgroup.UnitIds[i]] = new SquadMembership(_targetSquadId, _subgroupId);

		return true;
	}

	internal bool TryAddUnit(SquadId _squadId, SubgroupId _subgroupId, UnitId _unitId)
	{
		if (_unitId.IsEmpty || m_Membership.ContainsKey(_unitId))
			return false;

		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null)
			return false;

		SubgroupDefinition subgroup = squad.FindSubgroup(_subgroupId);
		if (subgroup == null || subgroup.Contains(_unitId))
			return false;

		if (!subgroup.AddUnit(_unitId))
			return false;

		m_Membership[_unitId] = new SquadMembership(_squadId, _subgroupId);
		return true;
	}

	internal bool TryMoveUnit(UnitId _unitId, SquadId _targetSquadId, SubgroupId _targetSubgroupId, int _targetIndex)
	{
		if (_unitId.IsEmpty || !m_Membership.TryGetValue(_unitId, out SquadMembership membership))
			return false;

		SquadDefinition targetSquad = GetSquad(_targetSquadId);
		if (targetSquad == null)
			return false;

		SubgroupDefinition targetSubgroup = targetSquad.FindSubgroup(_targetSubgroupId);
		if (targetSubgroup == null)
			return false;

		if (membership.SquadId == _targetSquadId && membership.SubgroupId == _targetSubgroupId)
			return targetSubgroup.MoveUnit(_unitId, _targetIndex);

		if (targetSubgroup.Contains(_unitId))
			return false;

		SquadDefinition sourceSquad = GetSquad(membership.SquadId);
		if (sourceSquad == null)
			return false;

		SubgroupDefinition sourceSubgroup = sourceSquad.FindSubgroup(membership.SubgroupId);
		if (sourceSubgroup == null)
			return false;

		int sourceIndex = sourceSubgroup.IndexOfUnit(_unitId);
		if (sourceIndex < 0)
			return false;

		int targetIndex = _targetIndex < 0 ? targetSubgroup.UnitCount : _targetIndex;

		sourceSubgroup.RemoveUnit(_unitId);
		if (!targetSubgroup.InsertUnit(targetIndex, _unitId))
		{
			sourceSubgroup.InsertUnit(sourceIndex, _unitId);
			return false;
		}

		m_Membership[_unitId] = new SquadMembership(_targetSquadId, _targetSubgroupId);
		return true;
	}

	internal bool TryRemoveUnit(UnitId _unitId)
	{
		if (!m_Membership.TryGetValue(_unitId, out SquadMembership membership))
			return false;

		SquadDefinition squad = GetSquad(membership.SquadId);
		if (squad != null)
		{
			SubgroupDefinition subgroup = squad.FindSubgroup(membership.SubgroupId);
			subgroup?.RemoveUnit(_unitId);
		}

		m_Membership.Remove(_unitId);
		return true;
	}

	internal bool TryAssignVehicle(SquadId _squadId, VehicleId _vehicleId)
	{
		if (_vehicleId.IsEmpty)
			return false;

		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null)
			return false;

		if (m_VehicleAssignments.TryGetValue(_vehicleId, out SquadId owner) && owner != _squadId)
			return false;

		if (squad.AssignedVehicle.HasValue && squad.AssignedVehicle.Value != _vehicleId)
		{
			VehicleId previous = squad.AssignedVehicle.Value;
			if (m_VehicleAssignments.TryGetValue(previous, out SquadId previousOwner) && previousOwner == _squadId)
				m_VehicleAssignments.Remove(previous);
		}

		squad.AssignedVehicle = _vehicleId;
		m_VehicleAssignments[_vehicleId] = _squadId;
		return true;
	}

	internal bool TryUnassignVehicle(SquadId _squadId)
	{
		SquadDefinition squad = GetSquad(_squadId);
		if (squad == null || !squad.AssignedVehicle.HasValue)
			return false;

		VehicleId vehicleId = squad.AssignedVehicle.Value;
		squad.AssignedVehicle = null;

		if (m_VehicleAssignments.TryGetValue(vehicleId, out SquadId owner) && owner == _squadId)
			m_VehicleAssignments.Remove(vehicleId);

		return true;
	}

	internal void Clear()
	{
		m_Squads.Clear();
		m_Order.Clear();
		m_Membership.Clear();
		m_VehicleAssignments.Clear();
		m_SubgroupOwners.Clear();
	}

	public SquadModelSnapshot CaptureSnapshot()
	{
		SquadModelSnapshot snapshot = new SquadModelSnapshot();

		for (int i = 0; i < m_Order.Count; i++)
		{
			SquadDefinition squad = GetSquad(m_Order[i]);
			if (squad == null)
				continue;

			SquadSnapshot squadSnapshot = new SquadSnapshot
			{
				Id = squad.Id,
				DisplayNumber = squad.DisplayNumber,
				DisplayName = squad.DisplayName,
				Hotkey = squad.Hotkey,
				AssignedVehicle = squad.AssignedVehicle,
				Deployment = squad.Deployment,
				DeploymentPoint = squad.DeploymentPoint,
				Lifecycle = squad.Lifecycle,
				Color = squad.Visuals.Color,
				IconId = squad.Visuals.IconId
			};

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				SubgroupSnapshot subgroupSnapshot = new SubgroupSnapshot
				{
					Id = subgroup.Id,
					DisplayName = subgroup.DisplayName
				};

				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					subgroupSnapshot.UnitIds.Add(subgroup.UnitIds[k]);

				squadSnapshot.Subgroups.Add(subgroupSnapshot);
			}

			snapshot.Squads.Add(squadSnapshot);
		}

		return snapshot;
	}

	public void RestoreSnapshot(SquadModelSnapshot _snapshot)
	{
		if (_snapshot == null)
			throw new ArgumentNullException(nameof(_snapshot));

		Clear();

		for (int i = 0; i < _snapshot.Squads.Count; i++)
		{
			SquadSnapshot squadSnapshot = _snapshot.Squads[i];
			SquadDefinition squad = AddSquadWithId(squadSnapshot.Id, squadSnapshot.DisplayNumber);
			if (squad == null)
			{
				Clear();
				throw new InvalidOperationException($"Cannot restore squad {squadSnapshot.Id}: duplicate or empty id.");
			}

			squad.DisplayName = squadSnapshot.DisplayName;
			squad.Hotkey = squadSnapshot.Hotkey;
			squad.Deployment = squadSnapshot.Deployment;
			squad.DeploymentPoint = squadSnapshot.DeploymentPoint;
			squad.Lifecycle = squadSnapshot.Lifecycle;
			squad.Visuals.Color = squadSnapshot.Color;
			squad.Visuals.IconId = squadSnapshot.IconId;

			for (int j = 0; j < squadSnapshot.Subgroups.Count; j++)
			{
				SubgroupSnapshot subgroupSnapshot = squadSnapshot.Subgroups[j];
				SubgroupDefinition subgroup = AddSubgroupWithId(
					squad.Id,
					subgroupSnapshot.Id,
					subgroupSnapshot.DisplayName);

				if (subgroup == null)
				{
					Clear();
					throw new InvalidOperationException($"Cannot restore subgroup {subgroupSnapshot.Id}.");
				}

				for (int k = 0; k < subgroupSnapshot.UnitIds.Count; k++)
				{
					UnitId unitId = subgroupSnapshot.UnitIds[k];
					if (!TryAddUnit(squad.Id, subgroup.Id, unitId))
					{
						Clear();
						throw new InvalidOperationException($"Cannot restore unit {unitId} into subgroup {subgroup.Id}.");
					}
				}
			}

			if (squadSnapshot.AssignedVehicle.HasValue
			    && !TryAssignVehicle(squad.Id, squadSnapshot.AssignedVehicle.Value))
			{
				Clear();
				throw new InvalidOperationException($"Cannot restore vehicle for squad {squad.Id}.");
			}
		}

		if (!TryValidateIntegrity(out string error))
		{
			Clear();
			throw new InvalidOperationException($"Restored squad state is inconsistent: {error}");
		}
	}

	public SquadRepository Clone()
	{
		SquadRepository clone = new SquadRepository();
		clone.RestoreSnapshot(CaptureSnapshot());
		return clone;
	}

	public bool TryValidateIntegrity(out string _error)
	{
		HashSet<SubgroupId> subgroupIds = new HashSet<SubgroupId>();
		HashSet<UnitId> unitIds = new HashSet<UnitId>();

		if (m_Squads.Count != m_Order.Count)
		{
			_error = "Squad order count does not match squad count.";
			return false;
		}

		for (int i = 0; i < m_Order.Count; i++)
		{
			SquadId squadId = m_Order[i];
			if (!m_Squads.TryGetValue(squadId, out SquadDefinition squad))
			{
				_error = $"Squad {squadId} is ordered but missing.";
				return false;
			}

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				if (!subgroupIds.Add(subgroup.Id))
				{
					_error = $"Duplicate subgroup id {subgroup.Id}.";
					return false;
				}

				if (!m_SubgroupOwners.TryGetValue(subgroup.Id, out SquadId owner) || owner != squadId)
				{
					_error = $"Subgroup {subgroup.Id} owner index is missing or wrong.";
					return false;
				}

				for (int k = 0; k < subgroup.UnitIds.Count; k++)
				{
					UnitId unitId = subgroup.UnitIds[k];
					if (!unitIds.Add(unitId))
					{
						_error = $"Unit {unitId} is listed more than once.";
						return false;
					}

					if (!m_Membership.TryGetValue(unitId, out SquadMembership membership)
					    || membership.SquadId != squadId
					    || membership.SubgroupId != subgroup.Id)
					{
						_error = $"Unit {unitId} membership index is missing or wrong.";
						return false;
					}
				}
			}
		}

		foreach (KeyValuePair<UnitId, SquadMembership> pair in m_Membership)
		{
			SquadDefinition squad = GetSquad(pair.Value.SquadId);
			if (squad == null)
			{
				_error = $"Unit {pair.Key} points to a missing squad.";
				return false;
			}

			SubgroupDefinition subgroup = squad.FindSubgroup(pair.Value.SubgroupId);
			if (subgroup == null || !subgroup.Contains(pair.Key))
			{
				_error = $"Unit {pair.Key} points to a missing subgroup.";
				return false;
			}
		}

		foreach (KeyValuePair<SubgroupId, SquadId> pair in m_SubgroupOwners)
		{
			SquadDefinition squad = GetSquad(pair.Value);
			if (squad == null || squad.FindSubgroup(pair.Key) == null)
			{
				_error = $"Subgroup owner {pair.Key} points to a missing subgroup.";
				return false;
			}
		}

		foreach (KeyValuePair<VehicleId, SquadId> pair in m_VehicleAssignments)
		{
			SquadDefinition squad = GetSquad(pair.Value);
			if (squad == null
			    || !squad.AssignedVehicle.HasValue
			    || squad.AssignedVehicle.Value != pair.Key)
			{
				_error = $"Vehicle {pair.Key} assignment is inconsistent.";
				return false;
			}
		}

		foreach (SquadDefinition squad in m_Squads.Values)
		{
			if (!squad.AssignedVehicle.HasValue)
				continue;

			VehicleId vehicleId = squad.AssignedVehicle.Value;
			if (!m_VehicleAssignments.TryGetValue(vehicleId, out SquadId owner) || owner != squad.Id)
			{
				_error = $"Squad {squad.Id} vehicle {vehicleId} is not indexed.";
				return false;
			}
		}

		_error = string.Empty;
		return true;
	}

	private int ResolveSmallestFreeDisplayNumber()
	{
		HashSet<int> used = new HashSet<int>();
		foreach (SquadDefinition squad in m_Squads.Values)
		{
			if (squad.DisplayNumber > 0)
				used.Add(squad.DisplayNumber);
		}

		int candidate = 1;
		while (used.Contains(candidate))
			candidate++;

		return candidate;
	}
}
