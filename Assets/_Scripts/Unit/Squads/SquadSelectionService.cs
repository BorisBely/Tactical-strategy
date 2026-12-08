using System;
using System.Collections.Generic;

public sealed class SquadSelectionService : IDisposable
{
	private readonly SquadRepository m_Repository;
	private readonly SquadRulesConfig m_Rules;
	private readonly ISquadSelectionAdapter m_Adapter;
	private readonly ISquadUnitAvailabilityProvider m_Availability;
	private readonly ISquadUnitEditabilityProvider m_Editability;

	public SquadSelectionService(
		SquadRepository _repository,
		SquadRulesConfig _rules,
		ISquadSelectionAdapter _adapter,
		ISquadUnitAvailabilityProvider _availability,
		ISquadUnitEditabilityProvider _editability = null)
	{
		m_Repository = _repository ?? throw new ArgumentNullException(nameof(_repository));
		m_Rules = _rules != null ? _rules : SquadRulesConfig.Default;
		m_Adapter = _adapter ?? throw new ArgumentNullException(nameof(_adapter));
		m_Availability = _availability;
		m_Editability = _editability;

		m_Adapter.SelectionChanged += HandleAdapterSelectionChanged;
	}

	public event Action SelectionChanged;

	public IReadOnlyList<UnitId> GetSelectedUnitIds()
	{
		return m_Adapter.GetSelectedUnitIds();
	}

	public bool IsSelected(UnitId _unitId)
	{
		IReadOnlyList<UnitId> selected = m_Adapter.GetSelectedUnitIds();
		for (int i = 0; i < selected.Count; i++)
		{
			if (selected[i] == _unitId)
				return true;
		}

		return false;
	}

	public void SelectSquad(SquadId _squadId, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		SquadDefinition squad = m_Repository.GetSquad(_squadId);
		if (squad == null)
			return;

		List<UnitId> scope = CollectSquadUnits(squad);
		ApplyScope(scope, _mode);
	}

	public bool SelectSquadOrVehicle(SquadId _squadId, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		SquadDefinition squad = m_Repository.GetSquad(_squadId);
		if (squad == null)
			return false;

		if (_mode == SquadSelectionMode.Replace
		    && TryGetSelectionVehicle(squad, out VehicleId vehicleId)
		    && IsFullyBoarded(squad)
		    && m_Adapter is ISquadVehicleSelectionAdapter vehicleAdapter)
		{
			return vehicleAdapter.TrySelectVehicle(vehicleId);
		}

		SelectSquad(_squadId, _mode);
		return false;
	}

	public bool SelectVehicle(VehicleId _vehicleId)
	{
		return m_Adapter is ISquadVehicleSelectionAdapter vehicleAdapter
		       && vehicleAdapter.TrySelectVehicle(_vehicleId);
	}

	public void SelectRow(SquadId _squadId, int _rowIndex, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		SquadDefinition squad = m_Repository.GetSquad(_squadId);
		if (squad == null)
			return;

		List<UnitId> scope = CollectRowUnits(squad, _rowIndex);
		if (scope.Count == 0)
			return;

		ApplyScope(scope, _mode);
	}

	public void SelectSubgroup(SubgroupId _subgroupId, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		if (!m_Repository.TryGetSubgroupOwner(_subgroupId, out SquadId squadId))
			return;

		SquadDefinition squad = m_Repository.GetSquad(squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null)
			return;

		List<UnitId> scope = new List<UnitId>(subgroup.UnitIds);
		ApplyScope(scope, _mode);
	}

	public void SelectUnit(UnitId _unitId, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		if (_unitId.IsEmpty)
			return;

		List<UnitId> scope = new List<UnitId>(1) { _unitId };
		ApplyScope(scope, _mode);
	}

	public void SelectUnits(IReadOnlyList<UnitId> _unitIds, SquadSelectionMode _mode = SquadSelectionMode.Replace)
	{
		List<UnitId> scope = NormalizeUnits(_unitIds);
		if (scope.Count == 0)
			return;

		ApplyScope(scope, _mode);
	}

	public void ClearSelection()
	{
		m_Adapter.SetSelectedUnitIds(Array.Empty<UnitId>());
	}

	public SquadSelectionState GetSquadState(SquadId _squadId)
	{
		SquadDefinition squad = m_Repository.GetSquad(_squadId);
		if (squad == null)
			return SquadSelectionState.Unavailable;

		return ResolveState(CollectSquadUnits(squad));
	}

	public SquadSelectionState GetRowState(SquadId _squadId, int _rowIndex)
	{
		SquadDefinition squad = m_Repository.GetSquad(_squadId);
		if (squad == null)
			return SquadSelectionState.Unavailable;

		List<UnitId> scope = CollectRowUnits(squad, _rowIndex);
		if (scope.Count == 0)
			return SquadSelectionState.Unavailable;

		return ResolveState(scope);
	}

	public SquadSelectionState GetSubgroupState(SubgroupId _subgroupId)
	{
		if (!m_Repository.TryGetSubgroupOwner(_subgroupId, out SquadId squadId))
			return SquadSelectionState.Unavailable;

		SquadDefinition squad = m_Repository.GetSquad(squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null)
			return SquadSelectionState.Unavailable;

		return ResolveState(new List<UnitId>(subgroup.UnitIds));
	}

	public SquadSelectionState GetUnitState(UnitId _unitId)
	{
		if (!IsAvailable(_unitId))
			return SquadSelectionState.Unavailable;

		return IsSelected(_unitId) ? SquadSelectionState.Full : SquadSelectionState.None;
	}

	public void CopyOrderRecipients(List<RtsUnitMember> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		if (m_Adapter is ISquadOrderRecipientProvider provider)
			provider.CopyOrderRecipients(_buffer);
	}

	public void PruneUnavailable()
	{
		IReadOnlyList<UnitId> selected = m_Adapter.GetSelectedUnitIds();
		if (selected == null || selected.Count == 0)
			return;

		List<UnitId> filtered = null;
		for (int i = 0; i < selected.Count; i++)
		{
			UnitId unitId = selected[i];
			if (!unitId.IsEmpty && IsAvailable(unitId))
			{
				filtered?.Add(unitId);
				continue;
			}

			if (filtered == null)
			{
				filtered = new List<UnitId>(selected.Count);
				for (int j = 0; j < i; j++)
					filtered.Add(selected[j]);
			}
		}

		if (filtered != null)
			m_Adapter.SetSelectedUnitIds(filtered);
	}

	public void Dispose()
	{
		m_Adapter.SelectionChanged -= HandleAdapterSelectionChanged;
	}

	private void ApplyScope(List<UnitId> _scope, SquadSelectionMode _mode)
	{
		List<UnitId> available = FilterAvailable(_scope);
		if (available.Count == 0)
			return;

		List<UnitId> selection = CopySelection(m_Adapter.GetSelectedUnitIds());

		switch (_mode)
		{
			case SquadSelectionMode.Replace:
				selection = available;
				break;

			case SquadSelectionMode.Add:
				AddUnique(selection, available);
				break;

			case SquadSelectionMode.Toggle:
				bool allSelected = ContainsAll(selection, available);
				if (allSelected)
					RemoveAll(selection, available);
				else
					AddUnique(selection, available);
				break;
		}

		m_Adapter.SetSelectedUnitIds(selection);
	}

	private bool TryGetSelectionVehicle(SquadDefinition _squad, out VehicleId _vehicleId)
	{
		_vehicleId = default;
		if (_squad == null)
			return false;

		if (_squad.AssignedVehicle.HasValue)
		{
			_vehicleId = _squad.AssignedVehicle.Value;
			return true;
		}

		if (m_Repository.TryGetTransportHost(_squad.Id, out SquadId hostId)
		    && m_Repository.TryGetSquad(hostId, out SquadDefinition host)
		    && host != null
		    && host.AssignedVehicle.HasValue)
		{
			_vehicleId = host.AssignedVehicle.Value;
			return true;
		}

		return false;
	}

	private bool IsFullyBoarded(SquadDefinition _squad)
	{
		if (m_Editability == null || _squad.UnitCount == 0)
			return false;

		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				if (m_Editability.GetEditability(subgroup.UnitIds[j]) != SquadUnitEditability.InVehicle)
					return false;
			}
		}

		return true;
	}

	private SquadSelectionState ResolveState(IReadOnlyList<UnitId> _scope)
	{
		int availableCount = 0;
		int selectedCount = 0;
		IReadOnlyList<UnitId> selected = m_Adapter.GetSelectedUnitIds();

		for (int i = 0; i < _scope.Count; i++)
		{
			UnitId unitId = _scope[i];
			if (!IsAvailable(unitId))
				continue;

			availableCount++;
			if (Contains(selected, unitId))
				selectedCount++;
		}

		if (availableCount == 0)
			return SquadSelectionState.Unavailable;

		if (selectedCount == 0)
			return SquadSelectionState.None;

		return selectedCount >= availableCount
			? SquadSelectionState.Full
			: SquadSelectionState.Partial;
	}

	private List<UnitId> CollectSquadUnits(SquadDefinition _squad)
	{
		List<UnitId> units = new List<UnitId>(_squad.UnitCount);
		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				units.Add(subgroup.UnitIds[j]);
		}

		return units;
	}

	private List<UnitId> CollectRowUnits(SquadDefinition _squad, int _rowIndex)
	{
		List<UnitId> units = new List<UnitId>(_squad.UnitCount);
		SquadCardProjection card = SquadLayoutProjector.Project(_squad, m_Rules);

		if (_rowIndex < 0 || _rowIndex >= card.Rows.Count)
			return units;

		SquadRowProjection row = card.Rows[_rowIndex];
		for (int i = 0; i < row.Subgroups.Count; i++)
		{
			SquadSubgroupProjection subgroup = row.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				units.Add(subgroup.UnitIds[j]);
		}

		return units;
	}

	private List<UnitId> FilterAvailable(IReadOnlyList<UnitId> _units)
	{
		List<UnitId> available = new List<UnitId>(_units.Count);
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!unitId.IsEmpty && IsAvailable(unitId))
				available.Add(unitId);
		}

		return available;
	}

	private bool IsAvailable(UnitId _unitId)
	{
		return m_Availability == null || m_Availability.IsAvailable(_unitId);
	}

	private static List<UnitId> NormalizeUnits(IReadOnlyList<UnitId> _units)
	{
		List<UnitId> normalized = new List<UnitId>(_units != null ? _units.Count : 0);
		if (_units == null)
			return normalized;

		HashSet<UnitId> seen = new HashSet<UnitId>();
		for (int i = 0; i < _units.Count; i++)
		{
			UnitId unitId = _units[i];
			if (!unitId.IsEmpty && seen.Add(unitId))
				normalized.Add(unitId);
		}

		return normalized;
	}

	private static List<UnitId> CopySelection(IReadOnlyList<UnitId> _selection)
	{
		List<UnitId> copy = new List<UnitId>(_selection != null ? _selection.Count : 0);
		if (_selection == null)
			return copy;

		HashSet<UnitId> seen = new HashSet<UnitId>();
		for (int i = 0; i < _selection.Count; i++)
		{
			UnitId unitId = _selection[i];
			if (!unitId.IsEmpty && seen.Add(unitId))
				copy.Add(unitId);
		}

		return copy;
	}

	private static bool Contains(IReadOnlyList<UnitId> _units, UnitId _unitId)
	{
		for (int i = 0; i < _units.Count; i++)
		{
			if (_units[i] == _unitId)
				return true;
		}

		return false;
	}

	private static bool ContainsAll(List<UnitId> _selection, List<UnitId> _scope)
	{
		for (int i = 0; i < _scope.Count; i++)
		{
			if (!_selection.Contains(_scope[i]))
				return false;
		}

		return true;
	}

	private static void AddUnique(List<UnitId> _selection, List<UnitId> _units)
	{
		for (int i = 0; i < _units.Count; i++)
		{
			if (!_selection.Contains(_units[i]))
				_selection.Add(_units[i]);
		}
	}

	private static void RemoveAll(List<UnitId> _selection, List<UnitId> _units)
	{
		for (int i = 0; i < _units.Count; i++)
			_selection.Remove(_units[i]);
	}

	private void HandleAdapterSelectionChanged()
	{
		SelectionChanged?.Invoke();
	}
}
