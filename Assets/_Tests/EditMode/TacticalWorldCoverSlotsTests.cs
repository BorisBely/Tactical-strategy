using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Stage 2 TacticalWorld contract: feature flag laziness, monotonic GeometryVersion and
/// cache/service invalidation on re-bake.
/// </summary>
public sealed class TacticalWorldCoverSlotsTests
{
	private GameObject m_Object;
	private TacticalWorld m_World;

	[SetUp]
	public void SetUp()
	{
		m_Object = new GameObject("TacticalWorldCoverSlotsTest");
		m_World = m_Object.AddComponent<TacticalWorld>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Object != null)
			Object.DestroyImmediate(m_Object);
		m_Object = null;
		m_World = null;
	}

	[Test]
	public void CoverOccupationFlag_DefaultsOn_AndCanDisableServices()
	{
		Assert.That(m_World.CoverOccupationEnabled, Is.True, "global cover occupation toggle defaults ON");
		Assert.That(m_World.UseNewCoverSlots, Is.False);
		m_World.SetCoverOccupationEnabled(false);
		Assert.That(m_World.CoverSlots, Is.Null);
		Assert.That(m_World.CoverSlotRegistry, Is.Null);
		Assert.That(m_World.CoverAssignments, Is.Null);
	}

	[Test]
	public void SetUseNewCoverSlots_CreatesServicesLazily_AndStable()
	{
		m_World.SetCoverOccupationEnabled(false);
		m_World.SetUseNewCoverSlots(true);
		Assert.That(m_World.UseNewCoverSlots, Is.True);
		CoverSlotService first = m_World.CoverSlots;
		Assert.That(first, Is.Not.Null);
		Assert.That(m_World.CoverSlots, Is.SameAs(first), "lazy service instance is reused");
		Assert.That(m_World.CoverSlotRegistry, Is.Not.Null);
		Assert.That(m_World.CoverAssignments, Is.Not.Null);
		Assert.That(first.GeometryVersion, Is.EqualTo(m_World.GeometryVersion));

		m_World.SetUseNewCoverSlots(false);
		Assert.That(m_World.CoverSlots, Is.Null);
		Assert.That(m_World.CoverSlotRegistry, Is.Null);
		Assert.That(m_World.CoverAssignments, Is.Null);
	}

	[Test]
	public void ReplaceZones_IncrementsGeometryVersionMonotonically_AndResetsServices()
	{
		m_World.SetUseNewCoverSlots(true);
		int before = m_World.GeometryVersion;
		CoverSlotService serviceBefore = m_World.CoverSlots;
		CoverSlotRegistry registryBefore = m_World.CoverSlotRegistry;
		Assert.That(m_World.CoverAssignments.CommitmentCount, Is.EqualTo(0));

		var zone = new ProtectionZone
		{
			ZoneId = 1,
			GeometryType = ProtectionZoneType.Wall,
			Center = Vector3.zero,
			Axis = Vector3.right,
			Width = 3f,
			Depth = 0.65f,
			ProtectionHeight = 0.75f,
			SurfaceNormal = Vector3.forward
		};
		var records = new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(zone) };

		m_World.ReplaceZones(records);
		int firstVersion = m_World.GeometryVersion;
		Assert.That(firstVersion, Is.GreaterThan(before), "GeometryVersion must be monotonic");
		Assert.That(m_World.Zones[0].GeometryVersion, Is.EqualTo(firstVersion), "baked records carry the new version");
		CoverSlotService serviceAfter = m_World.CoverSlots;
		Assert.That(serviceAfter, Is.Not.Null);
		Assert.That(serviceAfter, Is.Not.SameAs(serviceBefore), "new geometry creates a fresh slot service");
		Assert.That(serviceAfter.GeometryVersion, Is.EqualTo(firstVersion));
		Assert.That(m_World.CoverSlotRegistry, Is.Not.Null);
		Assert.That(m_World.CoverSlotRegistry, Is.Not.SameAs(registryBefore));

		m_World.ReplaceZones(records);
		int secondVersion = m_World.GeometryVersion;
		Assert.That(secondVersion, Is.GreaterThan(firstVersion), "second bake must bump GeometryVersion again");
		Assert.That(m_World.Zones[0].GeometryVersion, Is.EqualTo(secondVersion));
		Assert.That(m_World.NextGeometryVersion(), Is.EqualTo(secondVersion + 1));
	}

	[Test]
	public void NextGeometryVersion_IsUsedByBakeRecords()
	{
		int next = m_World.NextGeometryVersion();
		Assert.That(next, Is.EqualTo(m_World.GeometryVersion + 1));
		var zone = new ProtectionZone
		{
			ZoneId = 2,
			GeometryType = ProtectionZoneType.Wall,
			Center = Vector3.zero,
			Axis = Vector3.right,
			Width = 3f,
			Depth = 0.65f,
			ProtectionHeight = 0.75f,
			SurfaceNormal = Vector3.forward,
			GeometryVersion = next
		};
		m_World.ReplaceZones(new List<BakedProtectionZoneRecord> { BakedProtectionZoneRecord.FromZone(zone) });
		Assert.That(m_World.GeometryVersion, Is.EqualTo(next), "explicit next bake version is kept, not double-incremented");
		Assert.That(m_World.Zones[0].GeometryVersion, Is.EqualTo(next));
	}
}
