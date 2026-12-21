using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spatial grid of dynamic occluders (cell start 4 m). Tracks occupied cells,
/// per-object versions and per-cell revisions; corridor stamps let VisionLink
/// invalidate only pairs whose eye-to-target corridor crosses a changed cell.
/// Buffers are reused so moving occluders do not allocate in the hot path.
/// </summary>
public sealed class VisionOccluderGrid
{
	#region Constants
	public const float DefaultCellSizeMeters = 4f;
	#endregion

	#region Nested Types
	private struct Entry
	{
		public Bounds Bounds;
		public long[] Cells;
		public int CellCount;
		public int Version;
	}
	#endregion

	#region Private Fields
	private readonly float m_CellSize;
	private readonly Dictionary<int, Entry> m_Entries = new Dictionary<int, Entry>(64);
	private readonly Dictionary<long, int> m_Revisions = new Dictionary<long, int>(256);
	private readonly Dictionary<long, List<int>> m_CellOccupants = new Dictionary<long, List<int>>(256);
	private readonly List<long> m_CellScratch = new List<long>(64);
	private readonly List<long> m_BuildScratch = new List<long>(64);
	private readonly List<long> m_OldScratch = new List<long>(64);
	private int m_OccupiedCellCount;
	#endregion

	#region Public Properties
	public float CellSize => m_CellSize;
	public int Count => m_Entries.Count;
	public int OccupiedCellCount => m_OccupiedCellCount;
	#endregion

	#region Construction
	public VisionOccluderGrid(float _cellSize = DefaultCellSizeMeters)
	{
		m_CellSize = Mathf.Max(0.5f, _cellSize);
	}
	#endregion

	#region Public Methods
	public void Clear()
	{
		m_Entries.Clear();
		m_Revisions.Clear();
		m_CellOccupants.Clear();
		m_OccupiedCellCount = 0;
	}

	public bool Register(int _id, Bounds _bounds)
	{
		if (m_Entries.ContainsKey(_id))
			return Update(_id, _bounds);

		FillCells(_bounds, m_BuildScratch);
		Entry entry = new Entry
		{
			Bounds = _bounds,
			Cells = new long[Mathf.Max(1, m_BuildScratch.Count)],
			CellCount = m_BuildScratch.Count,
			Version = 1
		};
		for (int i = 0; i < m_BuildScratch.Count; i++)
			entry.Cells[i] = m_BuildScratch[i];
		m_Entries[_id] = entry;
		AddOccupant(_id, entry.Cells, entry.CellCount, null, 0);
		BumpCells(entry.Cells, entry.CellCount);
		return true;
	}

	public bool Update(int _id, Bounds _bounds)
	{
		FillCells(_bounds, m_BuildScratch);
		if (!m_Entries.TryGetValue(_id, out Entry current))
		{
			Entry created = new Entry
			{
				Bounds = _bounds,
				Cells = new long[Mathf.Max(1, m_BuildScratch.Count)],
				CellCount = m_BuildScratch.Count,
				Version = 1
			};
			for (int i = 0; i < m_BuildScratch.Count; i++)
				created.Cells[i] = m_BuildScratch[i];
			m_Entries[_id] = created;
			AddOccupant(_id, created.Cells, created.CellCount, null, 0);
			BumpCells(created.Cells, created.CellCount);
			return true;
		}

		if (BoundsMatch(current.Bounds, _bounds) &&
		    CellsMatch(current.Cells, current.CellCount, m_BuildScratch))
			return false;

		m_OldScratch.Clear();
		for (int i = 0; i < current.CellCount; i++)
			m_OldScratch.Add(current.Cells[i]);

		long[] cells = current.Cells;
		if (cells == null || cells.Length < m_BuildScratch.Count)
			cells = new long[Mathf.Max(4, m_BuildScratch.Count)];
		for (int i = 0; i < m_BuildScratch.Count; i++)
			cells[i] = m_BuildScratch[i];

		Entry next = current;
		next.Cells = cells;
		next.CellCount = m_BuildScratch.Count;
		next.Bounds = _bounds;
		next.Version = current.Version + 1;

		RemoveOccupant(_id, m_OldScratch, m_OldScratch.Count, cells, next.CellCount);
		AddOccupant(_id, cells, next.CellCount, m_OldScratch, m_OldScratch.Count);

		m_CellScratch.Clear();
		for (int i = 0; i < m_OldScratch.Count; i++)
			m_CellScratch.Add(m_OldScratch[i]);
		for (int i = 0; i < next.CellCount; i++)
		{
			if (!ContainsCell(m_CellScratch, cells[i]))
				m_CellScratch.Add(cells[i]);
		}

		BumpCells(m_CellScratch);
		m_Entries[_id] = next;
		return true;
	}

	public bool Unregister(int _id)
	{
		if (!m_Entries.TryGetValue(_id, out Entry entry))
			return false;
		m_Entries.Remove(_id);
		RemoveOccupant(_id, entry.Cells, entry.CellCount, null, 0);
		BumpCells(entry.Cells, entry.CellCount);
		return true;
	}

	public int CellRevision(int _cellX, int _cellZ)
	{
		return m_Revisions.TryGetValue(CellKey(_cellX, _cellZ), out int rev) ? rev : 0;
	}

	public int CellRevisionAt(Vector3 _worldPosition)
	{
		return CellRevision(CellCoord(_worldPosition.x), CellCoord(_worldPosition.z));
	}

	public bool IsCellOccupied(int _cellX, int _cellZ)
	{
		return m_CellOccupants.TryGetValue(CellKey(_cellX, _cellZ), out List<int> occupants) &&
		       occupants.Count > 0;
	}

	/// <summary>
	/// Combined stamp of corridor cells (excluding <paramref name="_excludedOccluderId"/>,
	/// e.g. the observer's own body). Returns 0 when no other occluder intersects the corridor.
	/// </summary>
	public long ComputeCorridorStamp(Vector3 _from, Vector3 _to, int _excludedOccluderId = 0)
	{
		if (m_Entries.Count == 0)
			return 0L;

		int cx = CellCoord(_from.x);
		int cz = CellCoord(_from.z);
		int endX = CellCoord(_to.x);
		int endZ = CellCoord(_to.z);
		float dx = _to.x - _from.x;
		float dz = _to.z - _from.z;

		int stepX = dx >= 0f ? 1 : -1;
		int stepZ = dz >= 0f ? 1 : -1;
		float tDeltaX = dx != 0f ? Mathf.Abs(m_CellSize / dx) : float.PositiveInfinity;
		float tDeltaZ = dz != 0f ? Mathf.Abs(m_CellSize / dz) : float.PositiveInfinity;
		float nextX = dx > 0f ? (cx + 1) * m_CellSize : cx * m_CellSize;
		float nextZ = dz > 0f ? (cz + 1) * m_CellSize : cz * m_CellSize;
		float tMaxX = dx != 0f ? (nextX - _from.x) / dx : float.PositiveInfinity;
		float tMaxZ = dz != 0f ? (nextZ - _from.z) / dz : float.PositiveInfinity;

		long stamp = 0L;
		int maxSteps = Mathf.Abs(endX - cx) + Mathf.Abs(endZ - cz) + 2;
		for (int step = 0; step <= maxSteps; step++)
		{
			MixCellOccupants(ref stamp, cx, cz, _excludedOccluderId);
			if (cx == endX && cz == endZ)
				break;

			if (tMaxX < tMaxZ)
			{
				cx += stepX;
				tMaxX += tDeltaX;
			}
			else if (tMaxZ < tMaxX)
			{
				cz += stepZ;
				tMaxZ += tDeltaZ;
			}
			else
			{
				cx += stepX;
				cz += stepZ;
				tMaxX += tDeltaX;
				tMaxZ += tDeltaZ;
			}
		}

		return stamp;
	}
	#endregion

	#region Private Methods
	private void FillCells(Bounds _bounds, List<long> _out)
	{
		_out.Clear();
		int minX = CellCoord(_bounds.min.x);
		int maxX = CellCoord(_bounds.max.x);
		int minZ = CellCoord(_bounds.min.z);
		int maxZ = CellCoord(_bounds.max.z);
		for (int x = minX; x <= maxX; x++)
		{
			for (int z = minZ; z <= maxZ; z++)
				_out.Add(CellKey(x, z));
		}
	}

	private static bool BoundsMatch(Bounds _a, Bounds _b)
	{
		const float eps = 0.001f;
		return (_a.center - _b.center).sqrMagnitude <= eps * eps &&
		       (_a.size - _b.size).sqrMagnitude <= eps * eps;
	}

	private static bool CellsMatch(long[] _cells, int _count, List<long> _next)
	{
		if (_cells == null || _count != _next.Count)
			return false;
		for (int i = 0; i < _count; i++)
		{
			if (_cells[i] != _next[i])
				return false;
		}

		return true;
	}

	private static bool ContainsCell(IReadOnlyList<long> _cells, int _count, long _cell)
	{
		if (_cells == null)
			return false;
		for (int i = 0; i < _count; i++)
		{
			if (_cells[i] == _cell)
				return true;
		}

		return false;
	}

	private static bool ContainsCell(List<long> _cells, long _cell)
	{
		for (int i = 0; i < _cells.Count; i++)
		{
			if (_cells[i] == _cell)
				return true;
		}

		return false;
	}

	private void AddOccupant(
		int _id,
		IReadOnlyList<long> _cells,
		int _count,
		IReadOnlyList<long> _skip,
		int _skipCount)
	{
		if (_cells == null)
			return;
		for (int i = 0; i < _count; i++)
		{
			long key = _cells[i];
			if (_skip != null && ContainsCell(_skip, _skipCount, key))
				continue;
			if (!m_CellOccupants.TryGetValue(key, out List<int> occupants))
			{
				occupants = new List<int>(4);
				m_CellOccupants[key] = occupants;
			}

			if (occupants.Count == 0)
				m_OccupiedCellCount++;
			if (!occupants.Contains(_id))
				occupants.Add(_id);
		}
	}

	private void RemoveOccupant(
		int _id,
		IReadOnlyList<long> _cells,
		int _count,
		IReadOnlyList<long> _keep,
		int _keepCount)
	{
		if (_cells == null)
			return;
		for (int i = 0; i < _count; i++)
		{
			long key = _cells[i];
			if (_keep != null && ContainsCell(_keep, _keepCount, key))
				continue;
			if (!m_CellOccupants.TryGetValue(key, out List<int> occupants))
				continue;
			bool wasEmpty = occupants.Count == 0;
			occupants.Remove(_id);
			if (!wasEmpty && occupants.Count == 0)
				m_OccupiedCellCount--;
		}
	}

	private void BumpCells(IReadOnlyList<long> _cells)
	{
		for (int i = 0; i < _cells.Count; i++)
		{
			long key = _cells[i];
			m_Revisions.TryGetValue(key, out int rev);
			m_Revisions[key] = rev + 1;
		}
	}

	private void BumpCells(long[] _cells, int _count)
	{
		if (_cells == null)
			return;
		for (int i = 0; i < _count; i++)
		{
			long key = _cells[i];
			m_Revisions.TryGetValue(key, out int rev);
			m_Revisions[key] = rev + 1;
		}
	}

	private void MixCellOccupants(ref long _stamp, int _cellX, int _cellZ, int _excludedOccluderId)
	{
		if (!m_CellOccupants.TryGetValue(CellKey(_cellX, _cellZ), out List<int> occupants))
			return;
		for (int i = 0; i < occupants.Count; i++)
		{
			int id = occupants[i];
			if (id == _excludedOccluderId)
				continue;
			if (!m_Entries.TryGetValue(id, out Entry entry))
				continue;
			unchecked
			{
				long contribution = (long)_cellX * 73856093L ^
				                    (long)_cellZ * 19349663L ^
				                    (long)id * 83492791L ^
				                    entry.Version;
				_stamp = _stamp * 31L + contribution;
			}
		}
	}

	private int CellCoord(float _value)
	{
		return Mathf.FloorToInt(_value / m_CellSize);
	}

	private static long CellKey(int _x, int _z)
	{
		return ((long)_x << 32) | (uint)_z;
	}
	#endregion
}
