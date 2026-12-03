using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SoundListenerSpatialIndexTests
{
	private readonly List<GameObject> m_Objects = new List<GameObject>();
	private readonly List<DetectionProcessor> m_Listeners = new List<DetectionProcessor>();
	private readonly List<DetectionProcessor> m_Results = new List<DetectionProcessor>();

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Objects.Count; i++)
		{
			if (m_Objects[i] != null)
				Object.DestroyImmediate(m_Objects[i]);
		}

		m_Objects.Clear();
		m_Listeners.Clear();
		m_Results.Clear();
	}

	[Test]
	public void Query_MatchesFullLinearPass()
	{
		for (int i = 0; i < 48; i++)
			AddListener(new Vector3((i % 8) * 37f - 120f, 0f, (i / 8) * 53f - 150f));

		var index = new SoundListenerSpatialIndex(32f);
		index.RebuildIfNeeded(m_Listeners, 0f);

		Vector3 center = new Vector3(28f, 0f, 12f);
		const float radius = 90f;
		index.Query(center, radius, m_Results);
		var indexed = new HashSet<DetectionProcessor>(m_Results);

		int linearCount = 0;
		for (int i = 0; i < m_Listeners.Count; i++)
		{
			DetectionProcessor listener = m_Listeners[i];
			float dx = listener.transform.position.x - center.x;
			float dz = listener.transform.position.z - center.z;
			bool inside = dx * dx + dz * dz <= radius * radius;

			Assert.That(indexed.Contains(listener), Is.EqualTo(inside),
				$"Index membership mismatch at listener {i}");
			if (inside)
				linearCount++;
		}

		Assert.That(m_Results.Count, Is.EqualTo(linearCount));
		Assert.That(linearCount, Is.GreaterThan(0));
	}

	[Test]
	public void Rebuild_PicksUpMovedListeners()
	{
		AddListener(Vector3.zero);
		AddListener(new Vector3(200f, 0f, 0f));

		var index = new SoundListenerSpatialIndex(32f);
		index.RebuildIfNeeded(m_Listeners, 0f);
		index.Query(Vector3.zero, 10f, m_Results);
		Assert.That(m_Results, Has.Member(m_Listeners[0]));
		Assert.That(m_Results, Has.No.Member(m_Listeners[1]));

		m_Listeners[1].transform.position = new Vector3(5f, 0f, 0f);
		index.MarkDirty();
		index.RebuildIfNeeded(m_Listeners, 0.1f);
		index.Query(Vector3.zero, 10f, m_Results);
		Assert.That(m_Results, Has.Member(m_Listeners[0]));
		Assert.That(m_Results, Has.Member(m_Listeners[1]));
	}

	private void AddListener(Vector3 _position)
	{
		var go = new GameObject("SoundIndexListener");
		go.SetActive(false);
		go.transform.position = _position;
		DetectionProcessor listener = go.AddComponent<DetectionProcessor>();
		m_Objects.Add(go);
		m_Listeners.Add(listener);
	}
}
