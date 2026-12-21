using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class VisionServiceLinkTests
{
	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private VisionLinkTable m_Table;

	[SetUp]
	public void SetUp()
	{
		m_Table = new VisionLinkTable();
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
	public void NewLink_IsNotReusable_ReasonNew()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.MarkWaiting();
		link.ClearWaiting();

		bool valid = m_Table.TryGetValid(
			target, 1f, Vector3.zero, new Vector3(0f, 0f, 10f), 0, 0, 0L, 0.3f, 0.35f,
			out VisionLink resolved, out VisionLinkDirtyReason reason);

		Assert.That(valid, Is.False);
		Assert.That(resolved, Is.Null);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.New));
	}

	[Test]
	public void StoreVisible_IsValidAtSameGeometry_WithinEpsAndTtl()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			10f, Vector3.zero, new Vector3(0f, 0f, 10f), new Vector3(0f, 1f, 10f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 3, 5, 77L);

		bool valid = m_Table.TryGetValid(
			target,
			10.25f,
			new Vector3(0.2f, 0f, 0f),
			new Vector3(0f, 0f, 10.2f),
			3,
			5,
			77L,
			0.3f,
			0.35f,
			out VisionLink resolved,
			out VisionLinkDirtyReason reason);

		Assert.That(valid, Is.True);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.None));
		Assert.That(resolved, Is.SameAs(link));
		Assert.That(resolved.HasLos, Is.True);
		Assert.That(resolved.Exposure01, Is.EqualTo(1f));
		Assert.That(resolved.AimPoint, Is.EqualTo(new Vector3(0f, 1f, 10f)));
	}

	[Test]
	public void EyeMoved_BeyondEpsilon_InvalidatesGeometry()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			5f, Vector3.zero, new Vector3(0f, 0f, 20f), new Vector3(0f, 1f, 20f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 0, 0, 0L);

		bool valid = m_Table.TryGetValid(
			target, 5.05f, new Vector3(0.36f, 0f, 0f), new Vector3(0f, 0f, 20f), 0, 0, 0L,
			0.3f, 0.35f, out VisionLink resolved, out VisionLinkDirtyReason reason);

		Assert.That(valid, Is.False);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.EyeMoved));
		Assert.That(link.HasGeometry, Is.False);
		Assert.That(resolved, Is.Null);
	}

	[Test]
	public void TargetMoved_BeyondEpsilon_InvalidatesGeometry()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			5f, Vector3.zero, new Vector3(0f, 0f, 20f), new Vector3(0f, 1f, 20f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 0, 0, 0L);

		bool valid = m_Table.TryGetValid(
			target, 5.05f, Vector3.zero, new Vector3(0f, 0f, 20.36f), 0, 0, 0L,
			0.3f, 0.35f, out VisionLink resolved, out VisionLinkDirtyReason reason);

		Assert.That(valid, Is.False);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.TargetMoved));
		Assert.That(link.HasGeometry, Is.False);
		Assert.That(resolved, Is.Null);
	}

	[Test]
	public void TtlExpiry_InvalidatesGeometry_AndTouchExtendsTtl()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			1f, Vector3.zero, new Vector3(0f, 0f, 15f), new Vector3(0f, 1f, 15f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 0, 0, 0L);

		bool validBeforeTtl = m_Table.TryGetValid(
			target, 1.3f, Vector3.zero, new Vector3(0f, 0f, 15f), 0, 0, 0L,
			0.3f, 0.35f, out _, out _);
		Assert.That(validBeforeTtl, Is.True);

		link.TouchValid(1.3f, Vector3.zero, new Vector3(0f, 0f, 15f), 0, 0, 0L);
		bool validAfterTouch = m_Table.TryGetValid(
			target, 1.55f, Vector3.zero, new Vector3(0f, 0f, 15f), 0, 0, 0L,
			0.3f, 0.35f, out _, out _);
		Assert.That(validAfterTouch, Is.True);

		bool expired = m_Table.TryGetValid(
			target, 1.61f, Vector3.zero, new Vector3(0f, 0f, 15f), 0, 0, 0L,
			0.3f, 0.35f, out VisionLink resolved, out VisionLinkDirtyReason reason);
		Assert.That(expired, Is.False);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.Ttl));
		Assert.That(resolved, Is.Null);
		Assert.That(link.HasGeometry, Is.False);
	}

	[Test]
	public void VersionsAndCorridor_SeparatelyInvalidateWithReasons()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			2f, Vector3.zero, new Vector3(0f, 0f, 15f), new Vector3(0f, 1f, 15f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 4, 6, 100L);

		Assert.That(
			m_Table.TryGetValid(target, 2.05f, Vector3.zero, new Vector3(0f, 0f, 15f), 5, 6, 100L,
				0.3f, 0.35f, out _, out VisionLinkDirtyReason observerReason),
			Is.False);
		Assert.That(observerReason, Is.EqualTo(VisionLinkDirtyReason.ObserverVersion));

		link.StoreVisible(
			2f, Vector3.zero, new Vector3(0f, 0f, 15f), new Vector3(0f, 1f, 15f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 4, 6, 100L);
		Assert.That(
			m_Table.TryGetValid(target, 2.05f, Vector3.zero, new Vector3(0f, 0f, 15f), 4, 7, 100L,
				0.3f, 0.35f, out _, out VisionLinkDirtyReason bodyReason),
			Is.False);
		Assert.That(bodyReason, Is.EqualTo(VisionLinkDirtyReason.TargetBodyVersion));

		link.StoreVisible(
			2f, Vector3.zero, new Vector3(0f, 0f, 15f), new Vector3(0f, 1f, 15f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 4, 6, 100L);
		Assert.That(
			m_Table.TryGetValid(target, 2.05f, Vector3.zero, new Vector3(0f, 0f, 15f), 4, 6, 101L,
				0.3f, 0.35f, out _, out VisionLinkDirtyReason corridorReason),
			Is.False);
		Assert.That(corridorReason, Is.EqualTo(VisionLinkDirtyReason.Corridor));
	}

	[Test]
	public void WaitingLink_IsNotReused_AndBlockedOrVisibleClearsWaiting()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreBlocked(3f, Vector3.zero, new Vector3(0f, 0f, 12f), 0, 0, 0L);
		link.MarkWaiting();

		bool valid = m_Table.TryGetValid(
			target, 3.05f, Vector3.zero, new Vector3(0f, 0f, 12f), 0, 0, 0L,
			0.3f, 0.35f, out _, out VisionLinkDirtyReason reason);
		Assert.That(valid, Is.False);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.Pending));

		link.StoreVisible(
			3.1f, Vector3.zero, new Vector3(0f, 0f, 12f), new Vector3(0f, 1f, 12f), 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 0, 0, 0L);
		Assert.That(link.Waiting, Is.False);
		Assert.That(
			m_Table.TryGetValid(target, 3.15f, Vector3.zero, new Vector3(0f, 0f, 12f), 0, 0, 0L,
				0.3f, 0.35f, out _, out _),
			Is.True);
	}

	[Test]
	public void StoreBlocked_IsValidNegativeDecision()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreBlocked(4f, Vector3.zero, new Vector3(0f, 0f, 12f), 1, 2, 9L);

		bool valid = m_Table.TryGetValid(
			target, 4.1f, Vector3.zero, new Vector3(0f, 0f, 12f), 1, 2, 9L,
			0.3f, 0.35f, out VisionLink resolved, out VisionLinkDirtyReason reason);
		Assert.That(valid, Is.True);
		Assert.That(reason, Is.EqualTo(VisionLinkDirtyReason.None));
		Assert.That(resolved.HasLos, Is.False);
		Assert.That(resolved.HasGeometry, Is.True);
	}

	[Test]
	public void LastSentObservation_PreservedAcrossInvalidation_AndClearedExplicitly()
	{
		Transform target = MakeTarget("T0");
		VisionLink link = m_Table.GetOrCreate(target);
		link.StoreVisible(
			1f, Vector3.zero, target.position, target.position, 1f,
			VisionVisiblePart.Chest, VisionCoverState.Open, 0, 0, 0L);
		VisionObservation observation = new VisionObservation
		{
			Target = target,
			Position = target.position,
			AimPoint = target.position,
			HasAimPoint = true,
			IsVisible = true
		};
		link.RecordSent(observation);
		Assert.That(link.HasSentVisible, Is.True);
		Assert.That(link.LastSentObservation.Target, Is.SameAs(target));

		link.MarkWaiting();
		Assert.That(link.HasSentVisible, Is.True, "pending must keep last sent state");

		link.ClearSentVisible();
		Assert.That(link.HasSentVisible, Is.False);
		Assert.That(link.LastSentObservation.Target, Is.Null);
	}

	[Test]
	public void PruneNull_RemovesDestroyedTargets_AndRemoveClears()
	{
		Transform first = MakeTarget("T0");
		Transform second = MakeTarget("T1");
		m_Table.GetOrCreate(first).StoreBlocked(1f, Vector3.zero, first.position, 0, 0, 0L);
		m_Table.GetOrCreate(second).StoreBlocked(1f, Vector3.zero, second.position, 0, 0, 0L);
		Assert.That(m_Table.Count, Is.EqualTo(2));

		Object.DestroyImmediate(first.gameObject);
		int removed = m_Table.PruneNull();
		Assert.That(removed, Is.EqualTo(1));
		Assert.That(m_Table.Count, Is.EqualTo(1));
		Assert.That(m_Table.Remove(second), Is.True);
		Assert.That(m_Table.Count, Is.EqualTo(0));
	}

	private Transform MakeTarget(string _name)
	{
		GameObject go = new GameObject(_name);
		go.transform.position = new Vector3(0f, 0f, 10f);
		m_Spawned.Add(go);
		return go.transform;
	}
}
