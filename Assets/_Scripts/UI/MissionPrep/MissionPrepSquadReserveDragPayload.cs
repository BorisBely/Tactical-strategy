using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MissionPrepSquadReserveDragPayload : MonoBehaviour, IMissionPrepUnitDragPayload
{
	private readonly List<UnitId> m_SelectedUnits = new List<UnitId>(24);

	public int SelectedCount => m_SelectedUnits.Count;

	public void SetSelection(IReadOnlyList<UnitId> _units)
	{
		m_SelectedUnits.Clear();
		if (_units == null)
			return;

		for (int i = 0; i < _units.Count; i++)
			m_SelectedUnits.Add(_units[i]);
	}

	public int ResolveCount(UnitId _cellUnitId)
	{
		return m_SelectedUnits.Contains(_cellUnitId) && m_SelectedUnits.Count > 1
			? m_SelectedUnits.Count
			: 1;
	}

	public void CopyUnits(UnitId _cellUnitId, List<UnitId> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		if (m_SelectedUnits.Contains(_cellUnitId) && m_SelectedUnits.Count > 1)
		{
			_buffer.AddRange(m_SelectedUnits);
			return;
		}

		if (!_cellUnitId.IsEmpty)
			_buffer.Add(_cellUnitId);
	}
}
