using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Uniform-grid index of registered sound listeners. Used by <see cref="WorldSoundHub"/>
/// when the listener count makes a full linear pass expensive.
/// </summary>
public sealed class SoundListenerSpatialIndex
{
	#region Constants
	private const float c_DefaultCellSizeMeters = 64f;
	private const float c_RebuildIntervalSeconds = 0.5f;
	#endregion

	#region Private Fields
	private readonly Dictionary<long, List<DetectionProcessor>> m_Cells =
		new Dictionary<long, List<DetectionProcessor>>(64);
	private readonly HashSet<long> m_UsedKeys = new HashSet<long>();
	private readonly List<long> m_PruneKeys = new List<long>(16);
	private readonly float m_CellSize;
	private bool m_Dirty = true;
	private float m_NextRebuildTime;
	#endregion

	#region Public Properties
	public int CellCount => m_Cells.Count;
	#endregion

	#region Constructors
	public SoundListenerSpatialIndex(float _cellSizeMeters = c_DefaultCellSizeMeters)
	{
		m_CellSize = Mathf.Max(1f, _cellSizeMeters);
	}
	#endregion

	#region Public Methods
	public void MarkDirty() => m_Dirty = true;

	public void Clear()
	{
		m_Cells.Clear();
		m_UsedKeys.Clear();
		m_PruneKeys.Clear();
		m_Dirty = true;
		m_NextRebuildTime = 0f;
	}

	public void RebuildIfNeeded(List<DetectionProcessor> _listeners, float _nowTime)
	{
		if (!m_Dirty && _nowTime < m_NextRebuildTime)
			return;

		Rebuild(_listeners);
		m_Dirty = false;
		m_NextRebuildTime = _nowTime + c_RebuildIntervalSeconds;
	}

	public void Query(Vector3 _center, float _radius, List<DetectionProcessor> _results)
	{
		_results.Clear();
		if (_radius <= 0f)
			return;

		float radiusSq = _radius * _radius;
		int minX = Mathf.FloorToInt((_center.x - _radius) / m_CellSize);
		int maxX = Mathf.FloorToInt((_center.x + _radius) / m_CellSize);
		int minZ = Mathf.FloorToInt((_center.z - _radius) / m_CellSize);
		int maxZ = Mathf.FloorToInt((_center.z + _radius) / m_CellSize);
		for (int x = minX; x <= maxX; x++)
		{
			for (int z = minZ; z <= maxZ; z++)
			{
				if (!m_Cells.TryGetValue(CellKey(x, z), out List<DetectionProcessor> cell))
					continue;

				for (int i = 0; i < cell.Count; i++)
				{
					DetectionProcessor listener = cell[i];
					if (listener != null &&
					    (listener.transform.position - _center).sqrMagnitude <= radiusSq)
						_results.Add(listener);
				}
			}
		}
	}
	#endregion

	#region Private Methods
	private void Rebuild(List<DetectionProcessor> _listeners)
	{
		foreach (KeyValuePair<long, List<DetectionProcessor>> pair in m_Cells)
			pair.Value.Clear();

		m_UsedKeys.Clear();
		if (_listeners != null)
		{
			for (int i = 0; i < _listeners.Count; i++)
			{
				DetectionProcessor listener = _listeners[i];
				if (listener == null)
					continue;

				Vector3 position = listener.transform.position;
				long key = CellKey(
					Mathf.FloorToInt(position.x / m_CellSize),
					Mathf.FloorToInt(position.z / m_CellSize));
				if (!m_Cells.TryGetValue(key, out List<DetectionProcessor> cell))
				{
					cell = new List<DetectionProcessor>(4);
					m_Cells[key] = cell;
				}

				cell.Add(listener);
				m_UsedKeys.Add(key);
			}
		}

		if (m_Cells.Count == m_UsedKeys.Count)
			return;

		m_PruneKeys.Clear();
		foreach (KeyValuePair<long, List<DetectionProcessor>> pair in m_Cells)
		{
			if (!m_UsedKeys.Contains(pair.Key))
				m_PruneKeys.Add(pair.Key);
		}

		for (int i = 0; i < m_PruneKeys.Count; i++)
			m_Cells.Remove(m_PruneKeys[i]);
	}

	private static long CellKey(int _x, int _z)
	{
		unchecked
		{
			return ((long)_x << 32) | (uint)_z;
		}
	}
	#endregion
}
