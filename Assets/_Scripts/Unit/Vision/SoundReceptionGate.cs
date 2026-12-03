using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Per-listener repeat filter for AI-audible world sounds.
/// First gunshot from a source is immediate; repeats depend on calm/combat cadence.
/// Significant position/confidence changes bypass the calm/combat interval but not the hard floor.
/// </summary>
public sealed class SoundReceptionGate
{
	#region Constants
	public const float CalmRepeatSeconds = 0.5f;
	public const float CombatRepeatSeconds = 1f;
	public const float SignificantUpdateMinSeconds = 0.1f;
	public const float PositionShiftMeters = 20f;
	public const float ConfidenceGrowth = 0.2f;
	public const float DefaultRecordMaxAgeSeconds = 10f;
	#endregion

	#region Nested
	private struct Entry
	{
		public float Time;
		public Vector3 Position;
		public float Confidence;
	}
	#endregion

	#region Private Fields
	private readonly Dictionary<Transform, Entry> m_Entries =
		new Dictionary<Transform, Entry>(16);
	private readonly List<Transform> m_PruneScratch = new List<Transform>(16);
	#endregion

	#region Public Properties
	public int Count => m_Entries.Count;
	#endregion

	#region Public Methods
	public void Reset()
	{
		m_Entries.Clear();
		m_PruneScratch.Clear();
	}

	public bool Accept(
		Transform _source,
		SoundEventType _type,
		Vector3 _position,
		float _confidence,
		bool _inCombat,
		float _nowTime)
	{
		if (_source == null)
			return false;
		if (_type != SoundEventType.Gunshot && _type != SoundEventType.Explosion)
			return false;

		if (_type == SoundEventType.Explosion)
		{
			Record(_source, _position, _confidence, _nowTime);
			return true;
		}

		if (!m_Entries.TryGetValue(_source, out Entry previous))
		{
			Record(_source, _position, _confidence, _nowTime);
			return true;
		}

		float elapsed = _nowTime - previous.Time;
		bool significant =
			(_position - previous.Position).sqrMagnitude > PositionShiftMeters * PositionShiftMeters ||
			_confidence >= previous.Confidence + ConfidenceGrowth - 0.0001f;
		float minInterval = significant
			? SignificantUpdateMinSeconds
			: (_inCombat ? CombatRepeatSeconds : CalmRepeatSeconds);
		if (elapsed < minInterval)
			return false;

		Record(_source, _position, _confidence, _nowTime);
		return true;
	}

	public void Prune(float _nowTime, float _maxAgeSeconds = DefaultRecordMaxAgeSeconds)
	{
		if (m_Entries.Count == 0)
			return;

		float maxAge = Mathf.Max(0f, _maxAgeSeconds);
		m_PruneScratch.Clear();
		foreach (KeyValuePair<Transform, Entry> pair in m_Entries)
		{
			if (pair.Key == null || _nowTime - pair.Value.Time > maxAge)
				m_PruneScratch.Add(pair.Key);
		}

		for (int i = 0; i < m_PruneScratch.Count; i++)
			m_Entries.Remove(m_PruneScratch[i]);
	}
	#endregion

	#region Private Methods
	private void Record(Transform _source, Vector3 _position, float _confidence, float _nowTime)
	{
		m_Entries[_source] = new Entry
		{
			Time = _nowTime,
			Position = _position,
			Confidence = _confidence
		};
	}
	#endregion
}
