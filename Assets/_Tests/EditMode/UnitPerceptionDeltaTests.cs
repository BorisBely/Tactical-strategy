using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class UnitPerceptionDeltaTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private UnitPerception m_Perception;

	[SetUp]
	public void SetUp()
	{
		GameObject go = new GameObject("PerceptionDeltaObserver");
		m_Spawned.Add(go);
		m_Perception = go.AddComponent<UnitPerception>();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				Object.DestroyImmediate(m_Spawned[i]);
		}

		m_Spawned.Clear();
	}

	[Test]
	public void ApplyVisionDelta_MergesVisible_RemovesLost_PreservesUnmentioned()
	{
		Transform t1 = MakeTarget("T1");
		Transform t2 = MakeTarget("T2");
		Transform t3 = MakeTarget("T3");
		VisionObservation o1 = MakeObservation(t1, new Vector3(1f, 1f, 10f));
		VisionObservation o2 = MakeObservation(t2, new Vector3(2f, 1f, 10f));
		m_Perception.ApplyVisionFrame(new[] { o1, o2 });

		VisionObservation o1Updated = MakeObservation(t1, new Vector3(1.5f, 1f, 10f));
		VisionObservation o3 = MakeObservation(t3, new Vector3(3f, 1f, 10f));
		int deltaEvents = 0;
		m_Perception.VisionDeltaApplied += () => deltaEvents++;

		m_Perception.ApplyVisionDelta(new[] { o1Updated, o3 }, new[] { t2 });

		Assert.That(deltaEvents, Is.EqualTo(1));
		Assert.That(m_Perception.ObservationCount, Is.EqualTo(2));
		Assert.That(m_Perception.TryGetObservation(t1, out VisionObservation resolved1), Is.True);
		Assert.That(resolved1.AimPoint, Is.EqualTo(o1Updated.AimPoint));
		Assert.That(m_Perception.TryGetObservation(t3, out _), Is.True);
		Assert.That(m_Perception.TryGetObservation(t2, out _), Is.False);
		Assert.That(m_Perception.LastDeltaVisible.Count, Is.EqualTo(2));
		Assert.That(m_Perception.LastDeltaLost, Is.EqualTo(new[] { t2 }));
	}

	[Test]
	public void ApplyVisionDelta_PendingUnmentionedSurvives_AndEmptyDeltaIsNoOp()
	{
		Transform t1 = MakeTarget("T1");
		Transform t2 = MakeTarget("T2");
		VisionObservation o1 = MakeObservation(t1, new Vector3(1f, 1f, 10f));
		VisionObservation o2 = MakeObservation(t2, new Vector3(2f, 1f, 10f));
		m_Perception.ApplyVisionFrame(new[] { o1, o2 });

		int deltaEvents = 0;
		m_Perception.VisionDeltaApplied += () => deltaEvents++;
		VisionObservation o1Updated = MakeObservation(t1, new Vector3(1.5f, 1f, 10f));
		m_Perception.ApplyVisionDelta(new[] { o1Updated }, System.Array.Empty<Transform>());

		Assert.That(deltaEvents, Is.EqualTo(1));
		Assert.That(m_Perception.TryGetObservation(t2, out _), Is.True,
			"unmentioned observation (budget pending) must stay in force");
		Assert.That(m_Perception.ObservationCount, Is.EqualTo(2));

		m_Perception.ApplyVisionDelta(System.Array.Empty<VisionObservation>(), System.Array.Empty<Transform>());
		Assert.That(deltaEvents, Is.EqualTo(1), "empty delta must be a no-op");
		Assert.That(m_Perception.ObservationCount, Is.EqualTo(2));
	}

	[Test]
	public void ApplyVisionDelta_LostOverlappingVisible_IsFiltered_AndFullFrameStillClearsAll()
	{
		Transform t1 = MakeTarget("T1");
		Transform t2 = MakeTarget("T2");
		VisionObservation o1 = MakeObservation(t1, new Vector3(1f, 1f, 10f));
		VisionObservation o2 = MakeObservation(t2, new Vector3(2f, 1f, 10f));
		m_Perception.ApplyVisionFrame(new[] { o1, o2 });

		VisionObservation o1Updated = MakeObservation(t1, new Vector3(1.2f, 1f, 10f));
		m_Perception.ApplyVisionDelta(new[] { o1Updated }, new[] { t1, t2 });

		Assert.That(m_Perception.TryGetObservation(t1, out _), Is.True);
		Assert.That(m_Perception.TryGetObservation(t2, out _), Is.False);
		Assert.That(m_Perception.LastDeltaLost, Is.EqualTo(new[] { t2 }),
			"lost target also present in visible must not be reported as lost");

		m_Perception.ApplyVisionFrame(System.Array.Empty<VisionObservation>());
		Assert.That(m_Perception.ObservationCount, Is.EqualTo(0),
			"full-frame compatibility: missing from frame means lost");
	}

	private Transform MakeTarget(string _name)
	{
		GameObject go = new GameObject(_name);
		go.transform.position = new Vector3(0f, 1f, 10f);
		m_Spawned.Add(go);
		return go.transform;
	}

	private static VisionObservation MakeObservation(Transform _target, Vector3 _aimPoint)
	{
		return new VisionObservation
		{
			Target = _target,
			Position = _target.position,
			AimPoint = _aimPoint,
			HasAimPoint = true,
			DistanceSq = 100f,
			IsVisible = true,
			VisiblePart = VisionVisiblePart.Chest,
			CoverState = VisionCoverState.Open,
			FovOffsetDegrees = 0f,
			Exposure01 = 1f,
			Source = VisionObservationSource.Eye,
			Zone = VisionObservationZone.Focused
		};
	}
}
