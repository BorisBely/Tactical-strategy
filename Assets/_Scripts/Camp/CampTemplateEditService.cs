using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampTemplateEditService : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampTemplateStore m_Store;
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private CampUnitLoadoutService m_LoadoutService;
	[SerializeField] private GameDataCatalog m_Catalog;
	#endregion

	#region Public Methods
	public void Configure(
		CampTemplateStore _store,
		CampRosterService _roster,
		CampUnitLoadoutService _loadoutService,
		GameDataCatalog _catalog)
	{
		m_Store = _store;
		m_Roster = _roster;
		m_LoadoutService = _loadoutService;
		m_Catalog = _catalog;
	}

	public bool CycleArmor(GameObject _unit)
	{
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;

		int nextArmor = (template.ArmorVisualIndex + 1) % MissionPrepUnitArmorVisualController.ArmorVariantCount;
		EquipmentTemplateDefinition updated = Clone(
			template,
			nextArmor,
			template.CamouflageIndex,
			template.MainHand,
			template.Head,
			template.Back,
			CopyBag(template));
		return UpdateTemplate(updated);
	}

	public bool CycleCamouflage(GameObject _unit)
	{
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;

		int nextCamouflage = (template.CamouflageIndex + 1) % UnitCamouflagePatternUtility.PatternCount;
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			nextCamouflage,
			template.MainHand,
			template.Head,
			template.Back,
			CopyBag(template));
		return UpdateTemplate(updated);
	}

	public bool ApplyAvailableItem(GameObject _unit, ItemDefinition _item)
	{
		if (_item == null)
			return false;

		switch (_item.EquipmentSlot)
		{
			case EquipmentSlotType.MainHand:
				return SetMainHand(_unit, _item);
			case EquipmentSlotType.Head:
				return SetHead(_unit, _item);
			case EquipmentSlotType.Back:
				return SetBack(_unit, _item);
			default:
				return AddBagItem(_unit, _item);
		}
	}

	public bool SetMainHand(GameObject _unit, ItemDefinition _item)
	{
		if (_item == null || _item.EquipmentSlot != EquipmentSlotType.MainHand)
			return false;
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;
		if (template.MainHand != null && template.MainHand.Item == _item)
			return false;

		EquipmentTemplateItemEntry entry = CreateEntry(template, "main", _item, CollectUsedIds(template));
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			entry,
			template.Head,
			template.Back,
			CopyBag(template));
		return UpdateTemplate(updated);
	}

	public bool SetHead(GameObject _unit, ItemDefinition _item)
	{
		if (_item == null || _item.EquipmentSlot != EquipmentSlotType.Head)
			return false;
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;
		if (template.Head != null && template.Head.Item == _item)
			return false;

		EquipmentTemplateItemEntry entry = CreateEntry(template, "head", _item, CollectUsedIds(template));
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			template.MainHand,
			entry,
			template.Back,
			CopyBag(template));
		return UpdateTemplate(updated);
	}

	public bool SetBack(GameObject _unit, ItemDefinition _item)
	{
		if (_item == null || _item.EquipmentSlot != EquipmentSlotType.Back)
			return false;
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;
		if (template.Back != null && template.Back.Item == _item)
			return false;

		EquipmentTemplateItemEntry entry = CreateEntry(template, "back", _item, CollectUsedIds(template));
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			template.MainHand,
			template.Head,
			entry,
			CopyBag(template));
		return UpdateTemplate(updated);
	}

	public bool AddBagItem(GameObject _unit, ItemDefinition _item)
	{
		if (_item == null)
			return false;
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template))
			return false;

		var bag = CopyBag(template);
		EquipmentTemplateItemEntry entry = CreateEntry(template, "bag", _item, CollectUsedIds(template));
		if (entry == null)
			return false;
		bag.Add(entry);
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			template.MainHand,
			template.Head,
			template.Back,
			bag);
		return UpdateTemplate(updated);
	}

	public bool RemoveLastBagItem(GameObject _unit)
	{
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template) || template.BagCount == 0)
			return false;

		var bag = CopyBag(template);
		bag.RemoveAt(bag.Count - 1);
		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			template.MainHand,
			template.Head,
			template.Back,
			bag);
		return UpdateTemplate(updated);
	}

	public bool ClearBag(GameObject _unit)
	{
		if (!TryGetSelectedTemplate(_unit, out EquipmentTemplateDefinition template) || template.BagCount == 0)
			return false;

		EquipmentTemplateDefinition updated = Clone(
			template,
			template.ArmorVisualIndex,
			template.CamouflageIndex,
			template.MainHand,
			template.Head,
			template.Back,
			new List<EquipmentTemplateItemEntry>());
		return UpdateTemplate(updated);
	}
	#endregion

	#region Private Methods
	private bool TryGetSelectedTemplate(GameObject _unit, out EquipmentTemplateDefinition _template)
	{
		_template = null;
		if (_unit == null)
			return false;

		ResolveReferences();
		if (m_Store == null)
			return false;

		CampUnitTemplateState state = _unit.GetComponent<CampUnitTemplateState>();
		if (state == null || string.IsNullOrWhiteSpace(state.TemplateId))
			return false;

		return m_Store.TryGetTemplate(state.TemplateId, out _template);
	}

	private bool UpdateTemplate(EquipmentTemplateDefinition _updated)
	{
		if (_updated == null)
			return false;

		ResolveReferences();
		if (m_Store == null)
			return false;

		m_Store.ReplaceTemplate(_updated);

		if (m_Roster != null)
		{
			IReadOnlyList<GameObject> units = m_Roster.Units;
			for (int i = 0; i < units.Count; i++)
			{
				GameObject unit = units[i];
				if (unit == null)
					continue;

				CampUnitTemplateState state = unit.GetComponent<CampUnitTemplateState>();
				if (state == null || !string.Equals(state.TemplateId, _updated.TemplateId, System.StringComparison.Ordinal))
					continue;

				if (m_LoadoutService != null)
					m_LoadoutService.ResyncWithTemplate(unit, _updated);
			}
		}

		return true;
	}

	private static EquipmentTemplateDefinition Clone(
		EquipmentTemplateDefinition _template,
		int _armorVisualIndex,
		int _camouflageIndex,
		EquipmentTemplateItemEntry _mainHand,
		EquipmentTemplateItemEntry _head,
		EquipmentTemplateItemEntry _back,
		List<EquipmentTemplateItemEntry> _bag)
	{
		return new EquipmentTemplateDefinition(
			_template.TemplateId,
			_template.DisplayName,
			_template.BuiltInOriginName,
			_template.BuiltIn,
			_armorVisualIndex,
			_camouflageIndex,
			_mainHand,
			_head,
			_back,
			_bag);
	}

	private static List<EquipmentTemplateItemEntry> CopyBag(EquipmentTemplateDefinition _template)
	{
		var bag = new List<EquipmentTemplateItemEntry>(_template.BagCount);
		for (int i = 0; i < _template.BagCount; i++)
		{
			EquipmentTemplateItemEntry entry = _template.BagItems[i];
			if (entry != null && !entry.IsEmpty)
				bag.Add(entry);
		}

		return bag;
	}

	private EquipmentTemplateItemEntry CreateEntry(
		EquipmentTemplateDefinition _template,
		string _slotKey,
		ItemDefinition _item,
		HashSet<string> _usedIds)
	{
		if (_item == null)
			return null;

		string itemId = ResolveItemId(_item);
		string baseId = $"{_template.TemplateId}.{_slotKey}.{itemId}";
		string entryId = baseId;
		int suffix = 2;
		while (_usedIds.Contains(entryId))
		{
			entryId = baseId + "." + suffix;
			suffix++;
		}

		_usedIds.Add(entryId);
		InventorySlotRuntimeData defaultSlot = InventorySlotRuntimeData.FromDefinition(_item);
		TemplateItemState state = TemplateItemState.Capture(defaultSlot);
		return new EquipmentTemplateItemEntry(entryId, _item, state);
	}

	private HashSet<string> CollectUsedIds(EquipmentTemplateDefinition _template)
	{
		var ids = new HashSet<string>();
		AddEntryId(ids, _template.MainHand);
		AddEntryId(ids, _template.Head);
		AddEntryId(ids, _template.Back);
		for (int i = 0; i < _template.BagCount; i++)
			AddEntryId(ids, _template.BagItems[i]);
		return ids;
	}

	private static void AddEntryId(HashSet<string> _ids, EquipmentTemplateItemEntry _entry)
	{
		if (_entry != null && !string.IsNullOrWhiteSpace(_entry.TemplateEntryId))
			_ids.Add(_entry.TemplateEntryId);
	}

	private string ResolveItemId(ItemDefinition _item)
	{
		if (m_Catalog != null && m_Catalog.TryGetItemId(_item, out string id))
			return id;

		return "item." + ProfileStableIdUtility.Slug(_item.name);
	}

	private void ResolveReferences()
	{
		if (m_Store == null)
			m_Store = GetComponent<CampTemplateStore>();
		if (m_Store == null)
			m_Store = FindAnyObjectByType<CampTemplateStore>(FindObjectsInactive.Include);
		if (m_Roster == null)
			m_Roster = CampRosterService.Instance;
		if (m_Roster == null)
			m_Roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (m_LoadoutService == null)
			m_LoadoutService = GetComponent<CampUnitLoadoutService>();
		if (m_LoadoutService == null)
			m_LoadoutService = FindAnyObjectByType<CampUnitLoadoutService>(FindObjectsInactive.Include);
		if (m_Catalog == null && GameProfileService.Instance != null)
			m_Catalog = GameProfileService.Instance.Catalog;
	}
	#endregion
}
