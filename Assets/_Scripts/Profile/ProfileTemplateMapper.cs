using System.Collections.Generic;
using UnityEngine;

public sealed class ProfileTemplateMapper
{
	#region Private Fields
	private readonly ProfileItemStateSerializer m_Items;
	private readonly List<string> m_Warnings;
	#endregion

	#region Public Properties
	public IReadOnlyList<string> Warnings => m_Warnings;
	#endregion

	#region Public Methods
	public ProfileTemplateMapper(GameDataCatalog _catalog)
	{
		m_Warnings = new List<string>();
		m_Items = new ProfileItemStateSerializer(_catalog, m_Warnings);
	}

	public List<ProfileTemplateData> CaptureTemplates(IReadOnlyList<EquipmentTemplateDefinition> _templates)
	{
		m_Warnings.Clear();
		var result = new List<ProfileTemplateData>();
		if (_templates == null)
			return result;

		for (int i = 0; i < _templates.Count; i++)
		{
			EquipmentTemplateDefinition template = _templates[i];
			if (template == null || string.IsNullOrWhiteSpace(template.TemplateId))
				continue;

			var data = new ProfileTemplateData
			{
				templateId = template.TemplateId,
				displayName = template.DisplayName,
				builtInOriginName = template.BuiltInOriginName,
				builtIn = template.BuiltIn,
				armorVisualIndex = template.ArmorVisualIndex,
				camouflageIndex = template.CamouflageIndex,
				mainHand = CaptureEntry(template.MainHand),
				head = CaptureEntry(template.Head),
				back = CaptureEntry(template.Back)
			};

			for (int bagIndex = 0; bagIndex < template.BagCount; bagIndex++)
				data.bagItems.Add(CaptureEntry(template.BagItems[bagIndex]));

			result.Add(data);
		}

		return result;
	}

	public bool TryRestoreTemplate(ProfileTemplateData _data, out EquipmentTemplateDefinition _template)
	{
		_template = null;
		if (_data == null || string.IsNullOrWhiteSpace(_data.templateId))
			return false;

		EquipmentTemplateItemEntry mainHand = RestoreEntry(_data.mainHand);
		EquipmentTemplateItemEntry head = RestoreEntry(_data.head);
		EquipmentTemplateItemEntry back = RestoreEntry(_data.back);
		var bag = new List<EquipmentTemplateItemEntry>();

		if (_data.bagItems != null)
		{
			for (int i = 0; i < _data.bagItems.Count; i++)
			{
				EquipmentTemplateItemEntry entry = RestoreEntry(_data.bagItems[i]);
				if (entry != null)
					bag.Add(entry);
			}
		}

		_template = new EquipmentTemplateDefinition(
			_data.templateId,
			_data.displayName,
			_data.builtInOriginName,
			_data.builtIn,
			_data.armorVisualIndex,
			_data.camouflageIndex,
			mainHand,
			head,
			back,
			bag);
		return true;
	}
	#endregion

	#region Private Methods
	private ProfileTemplateItemData CaptureEntry(EquipmentTemplateItemEntry _entry)
	{
		var data = new ProfileTemplateItemData();
		if (_entry == null || _entry.IsEmpty)
			return data;

		ItemInstanceData item = m_Items.CaptureSlot(_entry.CreateSlot());
		data.templateEntryId = _entry.TemplateEntryId;
		data.definitionId = item.definitionId;
		data.state = item.state;
		return data;
	}

	private EquipmentTemplateItemEntry RestoreEntry(ProfileTemplateItemData _data)
	{
		if (_data == null || string.IsNullOrWhiteSpace(_data.definitionId))
			return null;

		var item = new ItemInstanceData
		{
			definitionId = _data.definitionId,
			state = _data.state
		};

		if (!m_Items.TryRestoreSlot(item, out InventorySlotRuntimeData slot, true))
			return null;

		return new EquipmentTemplateItemEntry(
			_data.templateEntryId,
			slot.Definition,
			TemplateItemState.Capture(slot));
	}
	#endregion
}
