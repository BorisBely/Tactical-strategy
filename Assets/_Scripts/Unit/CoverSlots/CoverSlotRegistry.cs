using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Slot lifecycle state. Free is implicit (no entry).
/// </summary>
public enum CoverSlotState : byte
{
	Free = 0,
	Preview = 1,
	Reserved = 2,
	Occupied = 3
}

/// <summary>
/// Slot occupancy, preview session and reservation registry (stage 2).
/// Event-driven only: no Update, no per-frame scan; TTL is swept by explicit calls.
/// </summary>
public sealed class CoverSlotRegistry
{
	#region Nested Types
	private struct Entry
	{
		public CoverSlotState State;
		public int OwnerId;
		public float ExpiresAt;
		public int GeometryVersion;
	}
	#endregion

	#region Private Fields
	private readonly Dictionary<int, Entry> m_Entries = new Dictionary<int, Entry>(64);
	private readonly List<int> m_ExpiredScratch = new List<int>(16);
	#endregion

	#region Public Methods
	public CoverSlotState GetState(int _slotId, float _now)
	{
		if (!m_Entries.TryGetValue(_slotId, out Entry entry))
			return CoverSlotState.Free;
		if (entry.State == CoverSlotState.Preview && entry.ExpiresAt <= _now)
			return CoverSlotState.Free;
		return entry.State;
	}

	public bool TryGetOwner(int _slotId, float _now, out int _ownerId, out CoverSlotState _state)
	{
		if (!m_Entries.TryGetValue(_slotId, out Entry entry) || entry.State == CoverSlotState.Free)
		{
			_ownerId = 0;
			_state = CoverSlotState.Free;
			return false;
		}

		if (entry.State == CoverSlotState.Preview && entry.ExpiresAt <= _now)
		{
			_ownerId = 0;
			_state = CoverSlotState.Free;
			return false;
		}

		_ownerId = entry.OwnerId;
		_state = entry.State;
		return true;
	}

	public bool TryPreview(int _slotId, int _ownerId, int _geometryVersion, float _now, float _ttlSeconds)
	{
		if (!CanEnter(_slotId, _ownerId, CoverSlotState.Preview, _now))
			return false;
		m_Entries[_slotId] = new Entry
		{
			State = CoverSlotState.Preview,
			OwnerId = _ownerId,
			ExpiresAt = _now + Mathf.Max(0.05f, _ttlSeconds),
			GeometryVersion = _geometryVersion
		};
		return true;
	}

	public bool TryReserve(int _slotId, int _ownerId, int _geometryVersion, float _now)
	{
		if (!CanEnter(_slotId, _ownerId, CoverSlotState.Reserved, _now))
			return false;
		m_Entries[_slotId] = new Entry
		{
			State = CoverSlotState.Reserved,
			OwnerId = _ownerId,
			ExpiresAt = 0f,
			GeometryVersion = _geometryVersion
		};
		return true;
	}

	public bool TryOccupy(int _slotId, int _ownerId, int _geometryVersion)
	{
		if (!CanEnter(_slotId, _ownerId, CoverSlotState.Occupied, 0f))
			return false;
		m_Entries[_slotId] = new Entry
		{
			State = CoverSlotState.Occupied,
			OwnerId = _ownerId,
			ExpiresAt = 0f,
			GeometryVersion = _geometryVersion
		};
		return true;
	}

	public bool Release(int _slotId, int _ownerId)
	{
		if (!m_Entries.TryGetValue(_slotId, out Entry entry))
			return false;
		if (entry.OwnerId != _ownerId)
			return false;
		m_Entries.Remove(_slotId);
		return true;
	}

	public bool ReleaseIfState(int _slotId, int _ownerId, CoverSlotState _state)
	{
		if (!m_Entries.TryGetValue(_slotId, out Entry entry))
			return false;
		if (entry.OwnerId != _ownerId || entry.State != _state)
			return false;
		m_Entries.Remove(_slotId);
		return true;
	}

	public int ReleaseOwner(int _ownerId)
	{
		if (m_Entries.Count == 0)
			return 0;
		m_ExpiredScratch.Clear();
		foreach (KeyValuePair<int, Entry> pair in m_Entries)
		{
			if (pair.Value.OwnerId == _ownerId)
				m_ExpiredScratch.Add(pair.Key);
		}

		for (int i = 0; i < m_ExpiredScratch.Count; i++)
			m_Entries.Remove(m_ExpiredScratch[i]);
		int released = m_ExpiredScratch.Count;
		m_ExpiredScratch.Clear();
		return released;
	}

	public int ReleaseAllPreviews()
	{
		if (m_Entries.Count == 0)
			return 0;
		m_ExpiredScratch.Clear();
		foreach (KeyValuePair<int, Entry> pair in m_Entries)
		{
			if (pair.Value.State == CoverSlotState.Preview)
				m_ExpiredScratch.Add(pair.Key);
		}

		for (int i = 0; i < m_ExpiredScratch.Count; i++)
			m_Entries.Remove(m_ExpiredScratch[i]);
		int released = m_ExpiredScratch.Count;
		m_ExpiredScratch.Clear();
		return released;
	}

	public int SweepExpired(float _now)
	{
		if (m_Entries.Count == 0)
			return 0;
		m_ExpiredScratch.Clear();
		foreach (KeyValuePair<int, Entry> pair in m_Entries)
		{
			Entry entry = pair.Value;
			if (entry.State == CoverSlotState.Preview && entry.ExpiresAt <= _now)
				m_ExpiredScratch.Add(pair.Key);
		}

		for (int i = 0; i < m_ExpiredScratch.Count; i++)
			m_Entries.Remove(m_ExpiredScratch[i]);
		int expired = m_ExpiredScratch.Count;
		m_ExpiredScratch.Clear();
		return expired;
	}

	public int CountState(CoverSlotState _state, float _now)
	{
		int count = 0;
		foreach (KeyValuePair<int, Entry> pair in m_Entries)
		{
			Entry entry = pair.Value;
			if (entry.State != _state)
				continue;
			if (entry.State == CoverSlotState.Preview && entry.ExpiresAt <= _now)
				continue;
			count++;
		}

		return count;
	}

	public int InvalidateVersion(int _geometryVersion)
	{
		if (m_Entries.Count == 0)
			return 0;
		m_ExpiredScratch.Clear();
		foreach (KeyValuePair<int, Entry> pair in m_Entries)
		{
			if (pair.Value.GeometryVersion != _geometryVersion)
				m_ExpiredScratch.Add(pair.Key);
		}

		for (int i = 0; i < m_ExpiredScratch.Count; i++)
			m_Entries.Remove(m_ExpiredScratch[i]);
		int removed = m_ExpiredScratch.Count;
		m_ExpiredScratch.Clear();
		return removed;
	}

	public void Reset()
	{
		m_Entries.Clear();
		m_ExpiredScratch.Clear();
	}
	#endregion

	#region Private Methods
	private bool CanEnter(int _slotId, int _ownerId, CoverSlotState _target, float _now)
	{
		if (!m_Entries.TryGetValue(_slotId, out Entry entry))
			return true;
		if (entry.State == CoverSlotState.Preview && entry.ExpiresAt <= _now && entry.OwnerId != _ownerId)
			return true;
		if (entry.OwnerId != _ownerId)
			return false;
		if (_target == CoverSlotState.Preview)
			return entry.State == CoverSlotState.Preview;
		if (_target == CoverSlotState.Reserved)
			return entry.State == CoverSlotState.Preview || entry.State == CoverSlotState.Reserved;
		if (_target == CoverSlotState.Occupied)
			return entry.State != CoverSlotState.Free;
		return false;
	}
	#endregion
}
