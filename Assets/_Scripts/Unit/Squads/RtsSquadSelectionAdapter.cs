using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class RtsSquadSelectionAdapter : ISquadSelectionAdapter, ISquadOrderRecipientProvider, ISquadVehicleSelectionAdapter, IDisposable
{
	private readonly List<RtsUnitMember> m_Buffer = new List<RtsUnitMember>(32);
	private RtsUnitSelectionManager m_Manager;

	public RtsSquadSelectionAdapter(RtsUnitSelectionManager _manager)
	{
		m_Manager = _manager;
		if (m_Manager != null)
			m_Manager.SelectionChanged += HandleSelectionChanged;
	}

	public event Action SelectionChanged;

	public IReadOnlyList<UnitId> GetSelectedUnitIds()
	{
		EnsureManager();

		List<UnitId> ids = new List<UnitId>(8);
		if (m_Manager == null)
			return ids;

		m_Manager.CopyValidSelectedUnits(m_Buffer);
		for (int i = 0; i < m_Buffer.Count; i++)
		{
			RtsUnitMember unit = m_Buffer[i];
			if (unit != null)
				ids.Add(UnitPersistentId.EnsureFor(unit.gameObject));
		}

		return ids;
	}

	public void SetSelectedUnitIds(IReadOnlyList<UnitId> _unitIds)
	{
		EnsureManager();
		if (m_Manager == null)
			return;

		List<RtsUnitMember> units = new List<RtsUnitMember>(_unitIds != null ? _unitIds.Count : 0);
		if (_unitIds != null)
		{
			for (int i = 0; i < _unitIds.Count; i++)
			{
				if (!UnitPersistentId.TryResolve(_unitIds[i], out GameObject gameObject) || gameObject == null)
					continue;

				RtsUnitMember unit = gameObject.GetComponentInChildren<RtsUnitMember>(true);
				if (unit != null)
					units.Add(unit);
			}
		}

		m_Manager.SetSelection(units);
	}

	public bool TrySelectVehicle(VehicleId _vehicleId)
	{
		EnsureManager();
		if (m_Manager == null)
			return false;

		if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
			return false;

		m_Manager.SelectVehicle(vehicle);
		return true;
	}

	public void CopyOrderRecipients(List<RtsUnitMember> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		EnsureManager();
		m_Manager?.CopyValidSelectedUnits(_buffer);
	}

	public void Dispose()
	{
		if (m_Manager != null)
			m_Manager.SelectionChanged -= HandleSelectionChanged;
	}

	private void EnsureManager()
	{
		if (m_Manager != null)
			return;

		m_Manager = RtsUnitSelectionManager.Instance;
		if (m_Manager != null)
			m_Manager.SelectionChanged += HandleSelectionChanged;
	}

	private void HandleSelectionChanged()
	{
		SelectionChanged?.Invoke();
	}
}
