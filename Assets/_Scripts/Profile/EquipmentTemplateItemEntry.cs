using System;
using UnityEngine;

[Serializable]
public sealed class EquipmentTemplateItemEntry
{
	#region Serialized Fields
	[SerializeField] private string m_TemplateEntryId;
	[SerializeField] private ItemDefinition m_Item;
	[SerializeField] private TemplateItemState m_State = new TemplateItemState();
	#endregion

	#region Public Properties
	public string TemplateEntryId => m_TemplateEntryId;
	public ItemDefinition Item => m_Item;
	public TemplateItemState State => m_State;
	public bool IsEmpty => m_Item == null;
	#endregion

	#region Public Methods
	public EquipmentTemplateItemEntry()
	{
	}

	public EquipmentTemplateItemEntry(string _templateEntryId, ItemDefinition _item, TemplateItemState _state)
	{
		m_TemplateEntryId = _templateEntryId;
		m_Item = _item;
		m_State = _state ?? new TemplateItemState();
	}

	public InventorySlotRuntimeData CreateSlot()
	{
		if (m_Item == null)
			return default;

		InventorySlotRuntimeData slot = InventorySlotRuntimeData.FromDefinition(m_Item);
		slot.InstanceState = m_State.CreateInstanceState(m_Item);
		slot.OriginTemplateEntryId = m_TemplateEntryId;
		slot.WorldSource = null;
		return slot;
	}
	#endregion
}
