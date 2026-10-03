using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Stage 4b contract: bag limits, weight enforcement, batch coalescing,
/// drop pose, overweight flag.
/// </summary>
public sealed class CharacterInventoryTests
{
	private GameObject m_Root;
	private CharacterInventory m_Inventory;
	private int m_Events;

	[SetUp]
	public void SetUp()
	{
		m_Root = new GameObject("InventoryRoot");
		m_Inventory = m_Root.AddComponent<CharacterInventory>();
		m_Events = 0;
		m_Inventory.InventoryChanged += _ => m_Events++;
	}

	[TearDown]
	public void TearDown()
	{
		if (m_Root != null)
			Object.DestroyImmediate(m_Root);
		m_Root = null;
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
	public void TryAddEmpty_ReturnsFalse_WithoutEvent()
	{
		Assert.That(m_Inventory.TryAdd(default), Is.False);
		Assert.That(m_Inventory.BagCount, Is.EqualTo(0));
		Assert.That(m_Events, Is.EqualTo(0));
	}

	[Test]
	public void TryAddWithinLimit_AddsOnce_WithSingleEvent()
	{
		Assert.That(m_Inventory.TryAdd(Slot(1f)), Is.True);
		Assert.That(m_Inventory.BagCount, Is.EqualTo(1));
		Assert.That(m_Events, Is.EqualTo(1));
	}

	[Test]
	public void TryAddOverweight_Rejected_CountUnchanged()
	{
		// Default bag limit is 12 kg; 0.5 kg fallback items fill it at 24.
		for (int i = 0; i < 24; i++)
			Assert.That(m_Inventory.TryAdd(Slot(0f)), Is.True, "fill item " + i);
		Assert.That(m_Inventory.TryAdd(Slot(0f)), Is.False, "25th item must exceed 12 kg");
		Assert.That(m_Inventory.BagCount, Is.EqualTo(24));
	}

	[Test]
	public void ForceAddBeyondLimit_SetsOverweightFlag()
	{
		Assert.That(m_Inventory.TryAdd(Slot(50f), true), Is.True);
		Assert.That(m_Inventory.IsBagOverweight, Is.True);
	}

	[Test]
	public void Batch_CoalescesEvents()
	{
		m_Inventory.BeginBatchInventoryChanges();
		m_Inventory.TryAdd(Slot(1f));
		m_Inventory.TryAdd(Slot(1f));
		m_Inventory.TryAdd(Slot(1f));
		Assert.That(m_Events, Is.EqualTo(0));
		m_Inventory.EndBatchInventoryChanges();
		Assert.That(m_Events, Is.EqualTo(1));
		Assert.That(m_Inventory.BagCount, Is.EqualTo(3));
	}

	[Test]
	public void TryRemoveBagAt_OutOfRange_ReturnsFalse()
	{
		Assert.That(m_Inventory.TryRemoveBagAt(0, out _), Is.False);
		Assert.That(m_Inventory.TryRemoveBagAt(-1, out _), Is.False);
		m_Inventory.TryAdd(Slot(1f));
		Assert.That(m_Inventory.TryRemoveBagAt(5, out _), Is.False);
		Assert.That(m_Inventory.TryRemoveBagAt(0, out InventorySlotRuntimeData removed), Is.True);
		Assert.That(removed.Definition, Is.Not.Null);
		Assert.That(m_Inventory.BagCount, Is.EqualTo(0));
	}

	[Test]
	public void GetDropWorldPose_IsHalfMeterAhead_WithLift()
	{
		m_Root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
		m_Inventory.GetDropWorldPose(out Vector3 position, out Quaternion _);
		Assert.That(position.x, Is.EqualTo(0f).Within(0.001f));
		Assert.That(position.z, Is.EqualTo(0.5f).Within(0.001f));
		Assert.That(position.y, Is.GreaterThan(0f));
	}

	[Test]
	public void Clear_ResetsBag_AndNotifies()
	{
		m_Inventory.TryAdd(Slot(1f));
		m_Events = 0;
		m_Inventory.Clear();
		Assert.That(m_Inventory.BagCount, Is.EqualTo(0));
		Assert.That(m_Inventory.TotalItemCount, Is.EqualTo(0));
		Assert.That(m_Events, Is.EqualTo(1));
	}
}
