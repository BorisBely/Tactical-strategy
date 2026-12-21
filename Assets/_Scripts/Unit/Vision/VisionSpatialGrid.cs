using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spatial index of registered vision observers (cell start 32 m).
/// Answers which opposing units are nearby; eligibility and LOS stay in VisionService.
/// </summary>
public sealed class VisionSpatialGrid
{
	#region Constants
	public const float DefaultCellSizeMeters = 32f;
	#endregion

	#region Nested Types
	private struct Info
	{
		public UnitVisionRegistry Registry;
		public UnitTeamId Team;
		public int Order;
		public long CellKey;
	}

	private sealed class Cell
	{
		public readonly List<UnitVision> Units = new List<UnitVision>(8);
	}
	#endregion

	#region Private Fields
	private readonly float m_CellSize;
	private readonly Dictionary<long, Cell> m_Cells = new Dictionary<long, Cell>(64);
	private readonly Dictionary<UnitVision, Info> m_Info = new Dictionary<UnitVision, Info>(128);
	private readonly List<UnitVision> m_Units = new List<UnitVision>(128);
	private int m_NextOrder;
	#endregion

	#region Public Properties
	public float CellSize => m_CellSize;
	public int Count => m_Units.Count;
	#endregion

	#region Construction
	public VisionSpatialGrid(float _cellSize = DefaultCellSizeMeters)
	{
		m_CellSize = Mathf.Max(1f, _cellSize);
	}
	#endregion

	#region Public Methods
	public void Clear()
	{
		m_Cells.Clear();
		m_Info.Clear();
		m_Units.Clear();
		m_NextOrder = 0;
	}

	public bool Register(UnitVision _unit, UnitTeamId _team, UnitVisionRegistry _registry)
	{
		if (_unit == null)
			return false;

		Vector3 position = _unit.transform.position;
		long cellKey = CellKeyFor(position);
		if (m_Info.TryGetValue(_unit, out Info existing))
		{
			if (existing.Team == _team && existing.Registry == _registry && existing.CellKey == cellKey)
				return false;

			RemoveFromCell(_unit, existing.CellKey);
			existing.Team = _team;
			existing.Registry = _registry;
			existing.CellKey = cellKey;
			m_Info[_unit] = existing;
			AddToCell(_unit, cellKey);
			return false;
		}

		var info = new Info
		{
			Registry = _registry,
			Team = _team,
			Order = m_NextOrder++,
			CellKey = cellKey
		};
		m_Info[_unit] = info;
		m_Units.Add(_unit);
		AddToCell(_unit, cellKey);
		return true;
	}

	public bool Unregister(UnitVision _unit)
	{
		if (_unit == null)
			return false;
		if (!m_Info.TryGetValue(_unit, out Info info))
			return false;

		RemoveFromCell(_unit, info.CellKey);
		m_Info.Remove(_unit);
		m_Units.Remove(_unit);
		return true;
	}

	public bool UpdateCell(UnitVision _unit)
	{
		if (_unit == null)
			return false;
		if (!m_Info.TryGetValue(_unit, out Info info))
			return false;

		long cellKey = CellKeyFor(_unit.transform.position);
		if (cellKey == info.CellKey)
			return false;

		RemoveFromCell(_unit, info.CellKey);
		info.CellKey = cellKey;
		m_Info[_unit] = info;
		AddToCell(_unit, cellKey);
		return true;
	}

	public void QueryOpponentsWithin(
		UnitVisionRegistry _registry,
		UnitTeamId _viewerTeam,
		Vector3 _origin,
		float _radiusMeters,
		List<UnitVision> _results)
	{
		if (_results == null)
			return;
		_results.Clear();
		if (!HasOpponentSide(_viewerTeam))
			return;

		float radius = Mathf.Max(0f, _radiusMeters);
		float radiusSq = radius * radius;
		int minX = CellCoord(_origin.x - radius);
		int maxX = CellCoord(_origin.x + radius);
		int minZ = CellCoord(_origin.z - radius);
		int maxZ = CellCoord(_origin.z + radius);

		for (int cx = minX; cx <= maxX; cx++)
		{
			for (int cz = minZ; cz <= maxZ; cz++)
			{
				if (!m_Cells.TryGetValue(CellKey(cx, cz), out Cell cell))
					continue;
				for (int i = 0; i < cell.Units.Count; i++)
				{
					UnitVision unit = cell.Units[i];
					if (!IsOpponentCandidate(unit, _registry, _viewerTeam))
						continue;
					Vector3 position = unit.transform.position;
					float dx = position.x - _origin.x;
					float dz = position.z - _origin.z;
					if (dx * dx + dz * dz > radiusSq)
						continue;
					_results.Add(unit);
				}
			}
		}

		SortByOrder(_results);
	}

	public void QueryAllOpponents(
		UnitVisionRegistry _registry,
		UnitTeamId _viewerTeam,
		List<UnitVision> _results)
	{
		if (_results == null)
			return;
		_results.Clear();
		if (!HasOpponentSide(_viewerTeam))
			return;

		for (int i = 0; i < m_Units.Count; i++)
		{
			UnitVision unit = m_Units[i];
			if (IsOpponentCandidate(unit, _registry, _viewerTeam))
				_results.Add(unit);
		}
	}
	#endregion

	#region Private Methods
	private static bool HasOpponentSide(UnitTeamId _viewerTeam)
	{
		return _viewerTeam == UnitTeamId.Player || _viewerTeam == UnitTeamId.Enemy;
	}

	private static bool IsOpponentTeam(UnitTeamId _viewerTeam, UnitTeamId _otherTeam)
	{
		if (_viewerTeam == UnitTeamId.Player)
			return _otherTeam == UnitTeamId.Enemy;
		if (_viewerTeam == UnitTeamId.Enemy)
			return _otherTeam == UnitTeamId.Player;
		return false;
	}

	private bool IsOpponentCandidate(UnitVision _unit, UnitVisionRegistry _registry, UnitTeamId _viewerTeam)
	{
		if (_unit == null)
			return false;
		if (!m_Info.TryGetValue(_unit, out Info info))
			return false;
		if (info.Registry != _registry)
			return false;
		return IsOpponentTeam(_viewerTeam, info.Team);
	}

	private int CellCoord(float _value)
	{
		return Mathf.FloorToInt(_value / m_CellSize);
	}

	private long CellKeyFor(Vector3 _position)
	{
		return CellKey(CellCoord(_position.x), CellCoord(_position.z));
	}

	private static long CellKey(int _x, int _z)
	{
		return ((long)_x << 32) | (uint)_z;
	}

	private void AddToCell(UnitVision _unit, long _cellKey)
	{
		if (!m_Cells.TryGetValue(_cellKey, out Cell cell))
		{
			cell = new Cell();
			m_Cells[_cellKey] = cell;
		}

		cell.Units.Add(_unit);
	}

	private void RemoveFromCell(UnitVision _unit, long _cellKey)
	{
		if (!m_Cells.TryGetValue(_cellKey, out Cell cell))
			return;
		cell.Units.Remove(_unit);
		if (cell.Units.Count == 0)
			m_Cells.Remove(_cellKey);
	}

	private void SortByOrder(List<UnitVision> _units)
	{
		int count = _units.Count;
		for (int i = 1; i < count; i++)
		{
			UnitVision item = _units[i];
			int itemOrder = ResolveOrder(item);
			int j = i - 1;
			while (j >= 0 && ResolveOrder(_units[j]) > itemOrder)
			{
				_units[j + 1] = _units[j];
				j--;
			}

			_units[j + 1] = item;
		}
	}

	private int ResolveOrder(UnitVision _unit)
	{
		return m_Info.TryGetValue(_unit, out Info info) ? info.Order : int.MaxValue;
	}
	#endregion
}
