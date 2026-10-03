using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Stage 4c: preset &lt;-&gt; scene roundtrip at data level (no UI).
/// </summary>
public sealed class MissionPrepSnapshotTests
{
	private GameObject m_RootA;
	private GameObject m_RootB;
	private CharacterInventory m_InvA;
	private CharacterInventory m_InvB;

	[SetUp]
	public void SetUp()
	{
		m_RootA = new GameObject("SnapshotA");
		m_InvA = m_RootA.AddComponent<CharacterInventory>();
		m_RootB = new GameObject("SnapshotB");
		m_InvB = m_RootB.AddComponent<CharacterInventory>();
	}

	[TearDown]
	public void TearDown()
	{
		if (m_RootA != null)
			Object.DestroyImmediate(m_RootA);
		if (m_RootB != null)
			Object.DestroyImmediate(m_RootB);
	}

	private static ItemDefinition MakeItem(float _weightKg)
	{
		var def = ScriptableObject.CreateInstance<ItemDefinition>();
		typeof(ItemDefinition)
			.GetField("m_WeightKg", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
			.SetValue(def, _weightKg);
		return def;
	}

	private static InventorySlotRuntimeData Slot(float _weightKg)
	{
		return InventorySlotRuntimeData.FromDefinition(MakeItem(_weightKg));
	}

	[Test]
	public void Roundtrip_PreservesBagContentAndWeight()
	{
		m_InvA.TryAdd(Slot(1f));
		m_InvA.TryAdd(Slot(2f));

		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetFromInventory(m_InvA, 0);
		Assert.That(snapshot.HasInventoryContent(), Is.True);

		snapshot.ApplyToInventory(m_InvB);
		Assert.That(m_InvB.BagCount, Is.EqualTo(2));
		Assert.That(m_InvB.BagWeightKg, Is.EqualTo(m_InvA.BagWeightKg).Within(0.001f));
	}

	[Test]
	public void Roundtrip_EmptyInventory_StaysEmpty()
	{
		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetFromInventory(m_InvA, 0);
		Assert.That(snapshot.HasInventoryContent(), Is.False);

		snapshot.ApplyToInventory(m_InvB);
		Assert.That(m_InvB.BagCount, Is.EqualTo(0));
		Assert.That(m_InvB.TotalItemCount, Is.EqualTo(0));
	}

	[Test]
	public void ApplyToInventory_NullInventory_DoesNotThrow()
	{
		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetFromInventory(m_InvA, 0);
		Assert.DoesNotThrow(() => snapshot.ApplyToInventory(null));
	}

	[Test]
	public void SetFromInventory_NullInventory_ClearsSnapshot()
	{
		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetFromInventory(null, 0);
		Assert.That(snapshot.HasInventoryContent(), Is.False);
	}

	[Test]
	public void OverweightSnapshot_ApplyDropsExcess_ByWeightLimit()
	{
		// Documents current design: ApplyToInventory re-enforces the weight
		// limit, so overweight snapshot content is dropped, not forced in.
		m_InvA.TryAdd(Slot(50f), true);
		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetFromInventory(m_InvA, 0);
		Assert.That(snapshot.HasInventoryContent(), Is.True);

		snapshot.ApplyToInventory(m_InvB);
		Assert.That(m_InvB.BagCount, Is.EqualTo(0));
		Assert.That(m_InvB.IsBagOverweight, Is.False);
	}
}
