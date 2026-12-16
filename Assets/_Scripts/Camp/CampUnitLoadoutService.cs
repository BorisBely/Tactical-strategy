using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampUnitLoadoutService : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private GameProfileService m_ProfileService;
	#endregion

	#region Public Methods
	public bool ApplyTemplate(GameObject _unit, EquipmentTemplateDefinition _template)
	{
		return ResyncWithTemplate(_unit, _template);
	}

	public bool ResyncWithTemplate(GameObject _unit, EquipmentTemplateDefinition _template)
	{
		if (_unit == null || _template == null)
			return false;

		CharacterInventory inventory = _unit.GetComponentInChildren<CharacterInventory>(true);
		if (inventory == null)
			return false;

		var unmatched = new List<InventorySlotRuntimeData>();
		InventorySlotRuntimeData oldMainHand = inventory.MainHandEquipment;
		InventorySlotRuntimeData oldHead = inventory.HeadEquipment;
		InventorySlotRuntimeData oldBack = inventory.BackEquipment;

		InventorySlotRuntimeData newMainHand = ResyncSlot(_template.MainHand, oldMainHand, unmatched);
		InventorySlotRuntimeData newHead = ResyncSlot(_template.Head, oldHead, unmatched);
		InventorySlotRuntimeData newBack = ResyncSlot(_template.Back, oldBack, unmatched);
		List<InventorySlotRuntimeData> newBag = ResyncBag(_template, inventory, unmatched);

		inventory.RestoreFromLoadout(newMainHand, newHead, newBack, newBag);
		inventory.EnsureItemInstanceIds();
		AddUnplacedItems(unmatched);

		CampUnitTemplateState templateState = CampUnitTemplateState.GetOrCreate(_unit);
		templateState.SetTemplateId(_template.TemplateId);
		templateState.SetHasManualOverrides(false);

		MissionPrepUnitArmorVisualController armorVisual =
			MissionPrepUnitArmorVisualController.GetOrCreate(_unit, _template.ArmorVisualIndex);
		armorVisual.ApplyArmorVisual(_template.ArmorVisualIndex);

		UnitCharacterMaterialAppearance materials = UnitCharacterMaterialAppearance.GetOrCreate(_unit);
		materials.SetCamouflageIndex(_template.CamouflageIndex);

		UnitArmor armor = _unit.GetComponentInChildren<UnitArmor>(true);
		if (armor != null)
		{
			UnitArmorType targetType = _template.ArmorVisualIndex == MissionPrepUnitArmorVisualController.HeavyArmorIndex
				? UnitArmorType.Heavy
				: UnitArmorType.Light;
			if (armor.ArmorType != targetType)
			{
				armor.RestoreState(
					targetType,
					UnitArmorCombatDesign.MaxDurability,
					UnitArmorCombatDesign.MaxDurability);
			}
		}

		UnitWeaponRuntime weaponRuntime = _unit.GetComponentInChildren<UnitWeaponRuntime>(true);
		if (weaponRuntime != null)
			weaponRuntime.RefreshFromEquipment();

		UnitBackWeaponHolsterVisuals holster = _unit.GetComponentInChildren<UnitBackWeaponHolsterVisuals>(true);
		if (holster != null)
			holster.Refresh();

		return true;
	}
	#endregion

	#region Private Methods
	private static InventorySlotRuntimeData ResyncSlot(
		EquipmentTemplateItemEntry _entry,
		InventorySlotRuntimeData _oldSlot,
		List<InventorySlotRuntimeData> _unmatched)
	{
		if (_entry == null || _entry.IsEmpty)
		{
			if (!_oldSlot.IsEmpty)
				_unmatched.Add(_oldSlot);
			return default;
		}

		InventorySlotRuntimeData newSlot = _entry.CreateSlot();
		if (CanReuseOldSlot(_oldSlot, _entry, newSlot))
		{
			CopyInstanceData(_oldSlot, ref newSlot);
			return newSlot;
		}

		if (!_oldSlot.IsEmpty)
			_unmatched.Add(_oldSlot);
		ProfileItemIdentity.EnsureSlot(ref newSlot);
		return newSlot;
	}

	private static List<InventorySlotRuntimeData> ResyncBag(
		EquipmentTemplateDefinition _template,
		CharacterInventory _inventory,
		List<InventorySlotRuntimeData> _unmatched)
	{
		IReadOnlyList<InventorySlotRuntimeData> oldBag = _inventory.BagItems;
		var matched = new bool[oldBag.Count];
		var newBag = new List<InventorySlotRuntimeData>(_template.BagCount);

		for (int templateIndex = 0; templateIndex < _template.BagCount; templateIndex++)
		{
			EquipmentTemplateItemEntry entry = _template.BagItems[templateIndex];
			if (entry == null || entry.IsEmpty)
				continue;

			InventorySlotRuntimeData newSlot = entry.CreateSlot();
			int matchIndex = FindMatchingBagIndex(oldBag, matched, entry, newSlot);
			if (matchIndex >= 0)
			{
				CopyInstanceData(oldBag[matchIndex], ref newSlot);
				matched[matchIndex] = true;
			}
			else
			{
				ProfileItemIdentity.EnsureSlot(ref newSlot);
			}

			newBag.Add(newSlot);
		}

		for (int i = 0; i < oldBag.Count; i++)
		{
			if (!matched[i] && !oldBag[i].IsEmpty)
				_unmatched.Add(oldBag[i]);
		}

		return newBag;
	}

	private static int FindMatchingBagIndex(
		IReadOnlyList<InventorySlotRuntimeData> _oldBag,
		bool[] _matched,
		EquipmentTemplateItemEntry _entry,
		InventorySlotRuntimeData _newSlot)
	{
		for (int i = 0; i < _oldBag.Count; i++)
		{
			if (_matched[i])
				continue;

			if (CanReuseOldSlot(_oldBag[i], _entry, _newSlot))
				return i;
		}

		return -1;
	}

	private static bool CanReuseOldSlot(
		InventorySlotRuntimeData _oldSlot,
		EquipmentTemplateItemEntry _entry,
		InventorySlotRuntimeData _newSlot)
	{
		if (_oldSlot.IsEmpty || _newSlot.IsEmpty || _oldSlot.Definition != _newSlot.Definition)
			return false;

		if (string.IsNullOrWhiteSpace(_entry.TemplateEntryId))
			return false;

		return string.Equals(_oldSlot.OriginTemplateEntryId, _entry.TemplateEntryId, StringComparison.Ordinal);
	}

	private static void CopyInstanceData(InventorySlotRuntimeData _oldSlot, ref InventorySlotRuntimeData _newSlot)
	{
		if (_oldSlot.InstanceState != null)
			_newSlot.InstanceState = _oldSlot.InstanceState.Clone();

		_newSlot.ItemInstanceId = _oldSlot.ItemInstanceId;
		if (string.IsNullOrWhiteSpace(_newSlot.ItemInstanceId))
			ProfileItemIdentity.EnsureSlot(ref _newSlot);
	}

	private void AddUnplacedItems(List<InventorySlotRuntimeData> _unmatched)
	{
		if (_unmatched == null || _unmatched.Count == 0)
			return;

		ResolveProfileService();
		if (m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		GameDataCatalog catalog = m_Catalog != null ? m_Catalog : m_ProfileService.Catalog;
		var serializer = new ProfileItemStateSerializer(catalog);
		for (int i = 0; i < _unmatched.Count; i++)
		{
			InventorySlotRuntimeData slot = _unmatched[i];
			if (slot.IsEmpty || slot.Definition == null)
				continue;

			ProfileItemIdentity.EnsureSlot(ref slot);
			ItemInstanceData data = serializer.CaptureSlot(slot);
			if (data == null || string.IsNullOrWhiteSpace(data.definitionId))
				continue;

			if (profile.unplacedItems == null)
				profile.unplacedItems = new List<ItemInstanceData>();

			bool exists = false;
			for (int j = 0; j < profile.unplacedItems.Count; j++)
			{
				ItemInstanceData existing = profile.unplacedItems[j];
				if (existing != null && string.Equals(existing.itemInstanceId, data.itemInstanceId, StringComparison.Ordinal))
				{
					exists = true;
					break;
				}
			}

			if (!exists)
				profile.unplacedItems.Add(data);
		}
	}

	private void ResolveProfileService()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
	}
	#endregion
}
