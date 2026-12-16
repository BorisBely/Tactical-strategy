using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "AvailableEquipmentLibrary", menuName = "Polygone/Profile/Available Equipment Library", order = 32)]
public sealed class AvailableEquipmentLibrary : ScriptableObject
{
	#region Serializable Types
	[Serializable]
	public sealed class Entry
	{
		[SerializeField] private ItemDefinition m_Item;
		[SerializeField] private TemplateItemState m_State = new TemplateItemState();

		public ItemDefinition Definition => m_Item;
		public TemplateItemState State => m_State;
		public bool IsEmpty => m_Item == null;

		public Entry()
		{
		}

		public static Entry Capture(InventorySlotRuntimeData _slot)
		{
			if (_slot.IsEmpty || _slot.Definition == null)
				return null;

			return new Entry
			{
				m_Item = _slot.Definition,
				m_State = TemplateItemState.Capture(_slot)
			};
		}

		public InventorySlotRuntimeData CreateSlot()
		{
			if (m_Item == null)
				return default;

			InventorySlotRuntimeData slot = InventorySlotRuntimeData.FromDefinition(m_Item);
			slot.InstanceState = m_State.CreateInstanceState(m_Item);
			slot.WorldSource = null;
			return slot;
		}
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private List<Entry> m_Items = new List<Entry>();
	#endregion

	#region Public Properties
	public IReadOnlyList<Entry> Items => m_Items;
	public int Count => m_Items.Count;
	#endregion

	#region Public Methods
	public void BuildSlotList(List<InventorySlotRuntimeData> _outSlots)
	{
		if (_outSlots == null)
			return;

		_outSlots.Clear();
		for (int i = 0; i < m_Items.Count; i++)
		{
			Entry entry = m_Items[i];
			if (entry == null || entry.IsEmpty)
				continue;

			InventorySlotRuntimeData copy = entry.CreateSlot();
			if (!copy.IsEmpty)
				_outSlots.Add(copy);
		}
	}

	public void SetItems(List<InventorySlotRuntimeData> _items)
	{
		m_Items = new List<Entry>();
		if (_items == null)
			return;

		for (int i = 0; i < _items.Count; i++)
		{
			Entry entry = Entry.Capture(_items[i]);
			if (entry != null)
				m_Items.Add(entry);
		}
	}
	#endregion
}
