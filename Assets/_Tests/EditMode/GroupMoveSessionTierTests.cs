using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tier-only tests for GroupMoveSession (plan 2 §16.3).
/// Uses bare GameObjects: no scene, no NavMesh path dependency.
/// </summary>
public sealed class GroupMoveSessionTierTests
{
	private GameObject m_UnitA;
	private GameObject m_UnitB;
	private GroupMoveSession m_Session;

	[SetUp]
	public void SetUp()
	{
		m_UnitA = new GameObject("TierUnitA");
		m_UnitB = new GameObject("TierUnitB");
		m_UnitA.AddComponent<RtsUnitMember>();
		m_UnitB.AddComponent<RtsUnitMember>();

		var order = new GroupMoveOrder(
			7,
			new Vector3(0f, 0f, 10f),
			Vector3.forward,
			2,
			2,
			1.5f,
			UnitClickToMove.MoveTier.Run,
			new[] { 1, 2 });

		m_Session = new GroupMoveSession(order, Vector3.zero, -1, 0f);
		m_Session.AddMember(
			m_UnitA.GetComponent<RtsUnitMember>(), 0,
			new Vector3(-1f, 0f, 0f), new Vector3(-1f, 0f, 10f));
		m_Session.AddMember(
			m_UnitB.GetComponent<RtsUnitMember>(), 1,
			new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 10f));
	}

	[TearDown]
	public void TearDown()
	{
		m_Session?.Complete();
		if (m_UnitA != null)
			Object.DestroyImmediate(m_UnitA);
		if (m_UnitB != null)
			Object.DestroyImmediate(m_UnitB);
		m_UnitA = null;
		m_UnitB = null;
		m_Session = null;
	}

	[Test]
	public void Run_EnablesCohesionSync_SprintDisables()
	{
		Assert.That(m_Session.IsCohesionSyncEnabled, Is.True);

		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Sprint);
		Assert.That(m_Session.IsCohesionSyncEnabled, Is.False);

		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Run);
		Assert.That(m_Session.IsCohesionSyncEnabled, Is.True);
	}

	[Test]
	public void RunToSprint_DoesNotRebuildReferencePathOrSlots()
	{
		var pathReference = m_Session.ReferencePath;
		int pathCount = m_Session.ReferencePath.Count;
		Vector3 first = m_Session.ReferencePath.Count > 0 ? m_Session.ReferencePath[0] : default;
		Vector3 firstOffset = m_Session.LocalOffsets[0];
		Vector3 firstDestination = m_Session.ResolvedDestinations[0];

		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Sprint);

		Assert.That(ReferenceEquals(m_Session.ReferencePath, pathReference), Is.True,
			"ReferencePath list must not be replaced");
		Assert.That(m_Session.ReferencePath.Count, Is.EqualTo(pathCount));
		if (pathCount > 0)
			Assert.That(m_Session.ReferencePath[0], Is.EqualTo(first));
		Assert.That(m_Session.LocalOffsets[0], Is.EqualTo(firstOffset));
		Assert.That(m_Session.ResolvedDestinations[0], Is.EqualTo(firstDestination));
		Assert.That(m_Session.Members.Count, Is.EqualTo(2));
	}

	[Test]
	public void SprintToWalk_ReturnsSyncAndNeutralMultipliers()
	{
		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Sprint);
		m_Session.SetMemberMultiplierForTests(0, 0.4f);
		m_Session.SetMemberMultiplierForTests(1, 0.6f);

		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Walk);

		Assert.That(m_Session.IsCohesionSyncEnabled, Is.True);
		Assert.That(m_Session.GetMemberMultiplierForTests(0), Is.EqualTo(1f));
		Assert.That(m_Session.GetMemberMultiplierForTests(1), Is.EqualTo(1f));
	}

	[Test]
	public void RepeatedSameTier_IsNoOp()
	{
		m_Session.SetMemberMultiplierForTests(0, 0.5f);
		float multiplierBefore = m_Session.GetMemberMultiplierForTests(0);

		m_Session.SetMoveTier(UnitClickToMove.MoveTier.Run);

		Assert.That(m_Session.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Run));
		Assert.That(m_Session.GetMemberMultiplierForTests(0), Is.EqualTo(multiplierBefore));
	}

	[Test]
	public void QueuedContext_UpdatesTierWithoutChangingSlotOrDestination()
	{
		GroupMoveOrder order = m_Session.Order;
		var context = new GroupMoveQueuedContext(
			order,
			1,
			new Vector3(1f, 0f, 0f),
			new Vector3(1f, 0f, 10f));

		GroupMoveQueuedContext updated =
			context.WithOrder(context.Order.WithMoveTier(UnitClickToMove.MoveTier.Walk));

		Assert.That(updated.HasValue, Is.True);
		Assert.That(updated.Order.MoveTier, Is.EqualTo(UnitClickToMove.MoveTier.Walk));
		Assert.That(updated.Slot, Is.EqualTo(context.Slot));
		Assert.That(updated.LocalOffset, Is.EqualTo(context.LocalOffset));
		Assert.That(updated.ResolvedDestination, Is.EqualTo(context.ResolvedDestination));
		Assert.That(updated.Order.OrderId, Is.EqualTo(order.OrderId));
	}
}
