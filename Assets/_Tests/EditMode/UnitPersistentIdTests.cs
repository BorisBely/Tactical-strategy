using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class UnitPersistentIdTests
{
	private readonly List<GameObject> m_CreatedObjects = new List<GameObject>();

	[SetUp]
	public void SetUp()
	{
		UnitPersistentId.ClearRegistry();
		m_CreatedObjects.Clear();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_CreatedObjects.Count; i++)
		{
			if (m_CreatedObjects[i] != null)
				Object.DestroyImmediate(m_CreatedObjects[i]);
		}

		m_CreatedObjects.Clear();
		UnitPersistentId.ClearRegistry();
	}

	[Test]
	public void EnsureId_IsStableAndNotEmpty()
	{
		UnitPersistentId identity = CreateIdentity();
		UnitId first = identity.EnsureId();
		UnitId second = identity.EnsureId();

		Assert.That(first.IsEmpty, Is.False);
		Assert.That(second, Is.EqualTo(first));
		Assert.That(identity.Id, Is.EqualTo(first));
	}

	[Test]
	public void EnsureId_GeneratesUniqueIdsPerComponent()
	{
		UnitPersistentId first = CreateIdentity();
		UnitPersistentId second = CreateIdentity();

		Assert.That(first.EnsureId(), Is.Not.EqualTo(second.EnsureId()));
	}

	[Test]
	public void TryAssignId_RegistersAndResolves()
	{
		UnitPersistentId identity = CreateIdentity();
		UnitId id = UnitId.New();

		Assert.That(identity.TryAssignId(id), Is.True);
		Assert.That(UnitPersistentId.TryResolve(id, out UnitPersistentId resolved), Is.True);
		Assert.That(resolved, Is.SameAs(identity));
		Assert.That(UnitPersistentId.TryResolve(id, out GameObject resolvedObject), Is.True);
		Assert.That(resolvedObject, Is.SameAs(identity.gameObject));
	}

	[Test]
	public void TryAssignId_RejectsIdOwnedByAnotherComponent()
	{
		UnitPersistentId first = CreateIdentity();
		UnitPersistentId second = CreateIdentity();
		UnitId id = UnitId.New();

		Assert.That(first.TryAssignId(id), Is.True);
		Assert.That(second.TryAssignId(id), Is.False);
		Assert.That(second.EnsureId(), Is.Not.EqualTo(id));
	}

	[Test]
	public void TryAssignId_ReplacesPreviousOwnRegistration()
	{
		UnitPersistentId identity = CreateIdentity();
		UnitId firstId = UnitId.New();
		UnitId secondId = UnitId.New();

		Assert.That(identity.TryAssignId(firstId), Is.True);
		Assert.That(identity.TryAssignId(secondId), Is.True);
		Assert.That(UnitPersistentId.TryResolve(firstId, out UnitPersistentId _), Is.False);
		Assert.That(UnitPersistentId.TryResolve(secondId, out UnitPersistentId resolved), Is.True);
		Assert.That(resolved, Is.SameAs(identity));
	}

	[Test]
	public void TryAssignId_RejectsEmptyId()
	{
		UnitPersistentId identity = CreateIdentity();

		Assert.That(identity.TryAssignId(UnitId.Empty), Is.False);
	}

	private UnitPersistentId CreateIdentity()
	{
		GameObject gameObject = new GameObject("UnitPersistentIdTest");
		m_CreatedObjects.Add(gameObject);
		return gameObject.AddComponent<UnitPersistentId>();
	}
}
