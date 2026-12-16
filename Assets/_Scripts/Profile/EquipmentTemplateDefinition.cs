using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class EquipmentTemplateDefinition
{
	#region Serialized Fields
	[SerializeField] private string m_TemplateId;
	[SerializeField] private string m_DisplayName;
	[SerializeField] private string m_BuiltInOriginName;
	[SerializeField] private bool m_BuiltIn = true;
	[SerializeField] private int m_ArmorVisualIndex = MissionPrepUnitArmorVisualController.LightArmorIndex;
	[SerializeField] private int m_CamouflageIndex;
	[SerializeField] private EquipmentTemplateItemEntry m_MainHand;
	[SerializeField] private EquipmentTemplateItemEntry m_Head;
	[SerializeField] private EquipmentTemplateItemEntry m_Back;
	[SerializeField] private List<EquipmentTemplateItemEntry> m_BagItems = new List<EquipmentTemplateItemEntry>();
	#endregion

	#region Public Properties
	public string TemplateId => m_TemplateId;
	public string DisplayName => m_DisplayName;
	public string BuiltInOriginName => m_BuiltInOriginName;
	public bool BuiltIn => m_BuiltIn;
	public int ArmorVisualIndex => m_ArmorVisualIndex;
	public int CamouflageIndex => m_CamouflageIndex;
	public EquipmentTemplateItemEntry MainHand => m_MainHand;
	public EquipmentTemplateItemEntry Head => m_Head;
	public EquipmentTemplateItemEntry Back => m_Back;
	public IReadOnlyList<EquipmentTemplateItemEntry> BagItems => m_BagItems;
	public int BagCount => m_BagItems.Count;
	#endregion

	#region Public Methods
	public EquipmentTemplateDefinition()
	{
	}

	public EquipmentTemplateDefinition(
		string _templateId,
		string _displayName,
		string _builtInOriginName,
		bool _builtIn,
		int _armorVisualIndex,
		int _camouflageIndex,
		EquipmentTemplateItemEntry _mainHand,
		EquipmentTemplateItemEntry _head,
		EquipmentTemplateItemEntry _back,
		List<EquipmentTemplateItemEntry> _bagItems)
	{
		m_TemplateId = _templateId;
		m_DisplayName = _displayName;
		m_BuiltInOriginName = _builtInOriginName;
		m_BuiltIn = _builtIn;
		m_ArmorVisualIndex = Mathf.Clamp(
			_armorVisualIndex,
			0,
			MissionPrepUnitArmorVisualController.ArmorVariantCount - 1);
		m_CamouflageIndex = UnitCamouflagePatternUtility.ClampIndex(_camouflageIndex);
		m_MainHand = _mainHand;
		m_Head = _head;
		m_Back = _back;
		m_BagItems = _bagItems ?? new List<EquipmentTemplateItemEntry>();
	}

	public MissionPrepPresetSnapshot CreateSnapshot()
	{
		var snapshot = new MissionPrepPresetSnapshot();
		snapshot.SetArmorVisualIndex(m_ArmorVisualIndex);
		snapshot.SetCamouflageIndex(m_CamouflageIndex);

		var bag = new List<InventorySlotRuntimeData>(m_BagItems.Count);
		for (int i = 0; i < m_BagItems.Count; i++)
		{
			EquipmentTemplateItemEntry entry = m_BagItems[i];
			if (entry == null || entry.IsEmpty)
				continue;

			bag.Add(entry.CreateSlot());
		}

		snapshot.ReplaceInventory(
			CreateSlot(m_MainHand),
			CreateSlot(m_Head),
			CreateSlot(m_Back),
			bag);

		return snapshot;
	}
	#endregion

	#region Private Methods
	private static InventorySlotRuntimeData CreateSlot(EquipmentTemplateItemEntry _entry)
	{
		return _entry != null && !_entry.IsEmpty
			? _entry.CreateSlot()
			: default;
	}
	#endregion
}
