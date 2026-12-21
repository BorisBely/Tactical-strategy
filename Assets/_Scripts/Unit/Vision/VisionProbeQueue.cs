using System.Collections.Generic;
using UnityEngine;

public enum VisionProbePriority
{
	SelectedTarget = 0,
	RecentlyLost = 1,
	NearThreat = 2,
	Normal = 3
}

public struct VisionProbe
{
	public int ObserverId;
	public int TargetId;
	public int Payload;
	public VisionProbePriority Priority;
	public float Score;
	public float DistanceSq;
	public float AngleDegrees;
	public Transform Target;
}

/// <summary>
/// Priority queue of geometry probes: selected target → RecentlyLost → near threat → rest.
/// Entries coalesce by (observer, target); ties break deterministically by IDs.
/// </summary>
public sealed class VisionProbeQueue
{
	#region Private Fields
	private readonly List<VisionProbe> m_Entries = new List<VisionProbe>(64);
	#endregion

	#region Public Properties
	public int Count => m_Entries.Count;
	#endregion

	#region Public Methods
	public void Clear()
	{
		m_Entries.Clear();
	}

	public bool Enqueue(
		int _observerId,
		int _targetId,
		VisionProbePriority _priority,
		float _score,
		float _distanceSq,
		float _angleDegrees,
		Transform _target = null,
		int _payload = 0)
	{
		var incoming = new VisionProbe
		{
			ObserverId = _observerId,
			TargetId = _targetId,
			Payload = _payload,
			Priority = _priority,
			Score = _score,
			DistanceSq = _distanceSq,
			AngleDegrees = _angleDegrees,
			Target = _target
		};
		return Enqueue(incoming);
	}

	public bool Enqueue(VisionProbe _incoming)
	{
		for (int i = 0; i < m_Entries.Count; i++)
		{
			VisionProbe existing = m_Entries[i];
			if (existing.ObserverId != _incoming.ObserverId || existing.TargetId != _incoming.TargetId)
				continue;

			if (Compare(_incoming, existing) < 0)
			{
				if (_incoming.Target == null)
					_incoming.Target = existing.Target;
				m_Entries.RemoveAt(i);
				InsertSorted(_incoming);
			}

			return false;
		}

		InsertSorted(_incoming);
		return true;
	}

	public bool TryDequeue(out VisionProbe _probe)
	{
		_probe = default;
		if (m_Entries.Count == 0)
			return false;
		_probe = m_Entries[0];
		m_Entries.RemoveAt(0);
		return true;
	}

	public bool Remove(int _observerId, int _targetId)
	{
		for (int i = 0; i < m_Entries.Count; i++)
		{
			VisionProbe entry = m_Entries[i];
			if (entry.ObserverId == _observerId && entry.TargetId == _targetId)
			{
				m_Entries.RemoveAt(i);
				return true;
			}
		}

		return false;
	}

	public bool Contains(int _observerId, int _targetId)
	{
		for (int i = 0; i < m_Entries.Count; i++)
		{
			VisionProbe entry = m_Entries[i];
			if (entry.ObserverId == _observerId && entry.TargetId == _targetId)
				return true;
		}

		return false;
	}
	#endregion

	#region Private Methods
	private void InsertSorted(VisionProbe _probe)
	{
		int index = m_Entries.Count;
		for (int i = 0; i < m_Entries.Count; i++)
		{
			if (Compare(_probe, m_Entries[i]) < 0)
			{
				index = i;
				break;
			}
		}

		m_Entries.Insert(index, _probe);
	}

	private static int Compare(VisionProbe _a, VisionProbe _b)
	{
		int priorityCmp = ((int)_a.Priority).CompareTo((int)_b.Priority);
		if (priorityCmp != 0)
			return priorityCmp;

		int scoreCmp = _b.Score.CompareTo(_a.Score);
		if (scoreCmp != 0)
			return scoreCmp;

		int angleCmp = _a.AngleDegrees.CompareTo(_b.AngleDegrees);
		if (angleCmp != 0)
			return angleCmp;

		int distanceCmp = _a.DistanceSq.CompareTo(_b.DistanceSq);
		if (distanceCmp != 0)
			return distanceCmp;

		int observerCmp = _a.ObserverId.CompareTo(_b.ObserverId);
		if (observerCmp != 0)
			return observerCmp;

		return _a.TargetId.CompareTo(_b.TargetId);
	}
	#endregion
}
