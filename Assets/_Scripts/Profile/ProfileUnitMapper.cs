using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ProfileUnitMapper
{
	#region Private Fields
	private readonly GameDataCatalog m_Catalog;
	private readonly ProfileItemStateSerializer m_Items;
	private readonly List<string> m_Warnings;
	#endregion

	#region Public Properties
	public IReadOnlyList<string> Warnings => m_Warnings;
	#endregion

	#region Public Methods
	public ProfileUnitMapper(GameDataCatalog _catalog)
	{
		m_Catalog = _catalog;
		m_Warnings = new List<string>();
		m_Items = new ProfileItemStateSerializer(_catalog, m_Warnings);
	}

	public UnitProfileData Capture(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return null;

		m_Warnings.Clear();

		var data = new UnitProfileData();
		CampUnitIdentity identity = CampUnitIdentity.GetOrCreate(_unitRoot);
		data.unitId = identity.EnsureUnitId();

		UnitRosterDisplayState roster = _unitRoot.GetComponentInChildren<UnitRosterDisplayState>(true);
		if (roster != null)
		{
			data.callsign = roster.Callsign;
			data.firstName = roster.FirstName;
			data.lastName = roster.LastName;
		}
		else
		{
			data.callsign = _unitRoot.name;
		}

		UnitCombatStats stats = _unitRoot.GetComponentInChildren<UnitCombatStats>(true);
		data.rankId = stats != null && stats.RankPreset != null && m_Catalog != null &&
		              m_Catalog.TryGetRankId(stats.RankPreset, out string rankId)
			? rankId
			: null;

		CampUnitTemplateState template = _unitRoot.GetComponentInChildren<CampUnitTemplateState>(true);
		if (template != null)
		{
			data.templateId = template.TemplateId;
			data.lastSyncedTemplateRevision = template.LastSyncedTemplateRevision;
			data.hasManualOverrides = template.HasManualOverrides;
		}

		CaptureAppearance(_unitRoot, data.appearance);
		CaptureTraits(_unitRoot, data.traits);
		CaptureLoadout(_unitRoot, data.loadout);
		CaptureCondition(_unitRoot, data.condition);
		return data;
	}

	public bool TryRestore(UnitProfileData _data, GameObject _unitRoot)
	{
		if (_data == null || _unitRoot == null)
			return false;

		m_Warnings.Clear();

		CampUnitIdentity identity = CampUnitIdentity.GetOrCreate(_unitRoot);
		identity.SetUnitId(_data.unitId);

		UnitRosterDisplayState roster = UnitRosterDisplayState.GetOrCreate(_unitRoot);
		roster.SetCallsign(_data.callsign);
		roster.SetName(_data.firstName, _data.lastName);

		CampUnitTemplateState template = CampUnitTemplateState.GetOrCreate(_unitRoot);
		template.SetTemplateId(_data.templateId);
		template.SetLastSyncedTemplateRevision(_data.lastSyncedTemplateRevision);
		template.SetHasManualOverrides(_data.hasManualOverrides);

		RestoreRank(_unitRoot, _data.rankId);
		RestoreAppearance(_unitRoot, _data.appearance);
		RestoreTraits(_unitRoot, _data.traits);
		RestoreLoadout(_unitRoot, _data.loadout);
		RestoreCondition(_unitRoot, _data.condition);
		return true;
	}
	#endregion

	#region Capture
	private static void CaptureAppearance(GameObject _unitRoot, UnitAppearanceData _data)
	{
		MissionPrepUnitArmorVisualController armorVisual =
			_unitRoot.GetComponentInChildren<MissionPrepUnitArmorVisualController>(true);
		UnitCharacterMaterialAppearance materials =
			_unitRoot.GetComponentInChildren<UnitCharacterMaterialAppearance>(true);
		UnitCharacterAppearance character =
			_unitRoot.GetComponentInChildren<UnitCharacterAppearance>(true);

		_data.armorVisualIndex = armorVisual != null
			? armorVisual.CurrentArmorIndex
			: MissionPrepUnitArmorVisualController.LightArmorIndex;
		_data.camouflageIndex = materials != null ? (int)materials.Camouflage : 0;
		_data.skinTone = materials != null ? (int)materials.SkinTone : 0;
		_data.gender = character != null ? (int)character.Gender : 0;
	}

	private static void CaptureTraits(GameObject _unitRoot, UnitTraitsData _data)
	{
		UnitIndividualTraits traits = _unitRoot.GetComponentInChildren<UnitIndividualTraits>(true);
		if (traits == null)
			return;

		_data.marksmanshipModifier = traits.MarksmanshipModifier;
		_data.weaponHandlingModifier = traits.WeaponHandlingModifier;
		_data.recoilControlModifier = traits.RecoilControlModifier;
		_data.fireAggressionModifier = traits.FireAggressionModifier;
		_data.fireCadenceModifier = traits.FireCadenceModifier;
		_data.headHairVariant = traits.HeadHairVariant;
		_data.headHatVariant = traits.HeadHatVariant;
		_data.headBeardVariant = traits.HeadBeardVariant;

		IReadOnlyList<UnitEquipmentVisualPreferenceEntry> preferences = traits.EquipmentVisualPreferences;
		for (int i = 0; i < preferences.Count; i++)
		{
			UnitEquipmentVisualPreferenceEntry preference = preferences[i];
			_data.equipmentVisualPreferences.Add(new EquipmentVisualPreferenceData
			{
				profileId = preference.ProfileId,
				primaryVariant = preference.PrimaryVariant,
				useChinStrap = preference.UseChinStrap
			});
		}
	}

	private void CaptureLoadout(GameObject _unitRoot, LoadoutData _data)
	{
		CharacterInventory inventory = _unitRoot.GetComponentInChildren<CharacterInventory>(true);
		if (inventory == null)
			return;

		inventory.EnsureItemInstanceIds();
		_data.mainHand = m_Items.CaptureSlot(inventory.MainHandEquipment);
		_data.head = m_Items.CaptureSlot(inventory.HeadEquipment);
		_data.back = m_Items.CaptureSlot(inventory.BackEquipment);

		IReadOnlyList<InventorySlotRuntimeData> bag = inventory.BagItems;
		for (int i = 0; i < bag.Count; i++)
			_data.bagItems.Add(m_Items.CaptureSlot(bag[i]));
	}

	private static void CaptureCondition(GameObject _unitRoot, UnitConditionData _data)
	{
		UnitHealth health = _unitRoot.GetComponentInChildren<UnitHealth>(true);
		if (health != null)
		{
			_data.isDead = health.IsDead;
			IReadOnlyList<InjuryUiEntry> injuries = health.GetSortedInjuryEntries();
			for (int i = 0; i < injuries.Count; i++)
				_data.injuries.Add(CaptureInjury(injuries[i]));
		}

		UnitConsciousness consciousness = _unitRoot.GetComponentInChildren<UnitConsciousness>(true);
		if (consciousness != null)
		{
			_data.isConscious = consciousness.IsConscious;
			_data.isCombatIncapacitated = consciousness.IsCombatIncapacitated;
		}

		UnitCombatCondition combatCondition = _unitRoot.GetComponentInChildren<UnitCombatCondition>(true);
		if (combatCondition != null)
		{
			_data.armsWounded = combatCondition.ArmsWounded;
			_data.legsWounded = combatCondition.LegsWounded;
			_data.heavyPain = combatCondition.HeavyPain;
		}

		UnitArmor armor = _unitRoot.GetComponentInChildren<UnitArmor>(true);
		if (armor != null)
		{
			_data.armorType = (int)armor.ArmorType;
			_data.armorDurability = armor.Durability;
			_data.armorMaxDurability = armor.MaxDurability;
		}
	}

	private static InjuryData CaptureInjury(InjuryUiEntry _entry)
	{
		return new InjuryData
		{
			statusDisplayName = _entry.StatusDisplayName,
			statusLocalizationKey = _entry.StatusLocalizationKey,
			conditionDisplayName = _entry.ConditionDisplayName,
			conditionLocalizationKey = _entry.ConditionLocalizationKey,
			descriptionDisplayName = _entry.DescriptionDisplayName,
			descriptionLocalizationKey = _entry.DescriptionLocalizationKey,
			definitionId = _entry.DefinitionId,
			bodyPart = (int)_entry.BodyPart,
			source = (int)_entry.Source,
			severity = (int)_entry.Severity,
			bleedMultiplier = _entry.BleedMultiplier,
			woundEnergy = _entry.WoundEnergy,
			pelletHits = _entry.PelletHits,
			debuffLocalizationKeys = _entry.DebuffLocalizationKeys != null
				? (string[])_entry.DebuffLocalizationKeys.Clone()
				: null,
			debuffsDisplayText = _entry.DebuffsDisplayText,
			sortPriority = _entry.SortPriority,
			isStabilized = _entry.IsStabilized,
			accumulatedLethalPressure = _entry.AccumulatedLethalPressure
		};
	}
	#endregion

	#region Restore
	private void RestoreRank(GameObject _unitRoot, string _rankId)
	{
		UnitCombatStats stats = _unitRoot.GetComponentInChildren<UnitCombatStats>(true);
		if (stats == null)
			return;

		if (string.IsNullOrWhiteSpace(_rankId))
			return;

		if (m_Catalog != null && m_Catalog.TryGetRank(_rankId, out UnitCombatRankDefinition rank))
			stats.ApplyRankPreset(rank);
		else
			AddWarning($"Missing rank '{_rankId}'.");
	}

	private void RestoreAppearance(GameObject _unitRoot, UnitAppearanceData _data)
	{
		if (_data == null)
			return;

		UnitCharacterAppearance character = UnitCharacterAppearance.GetOrCreate(_unitRoot);
		character.InitializeGender((CharacterGender)_data.gender);

		UnitCharacterMaterialAppearance materials = UnitCharacterMaterialAppearance.GetOrCreate(_unitRoot);
		materials.InitializeSkinTone((UnitSkinTone)_data.skinTone);
		materials.SetCamouflageIndex(_data.camouflageIndex);

		MissionPrepUnitArmorVisualController armorVisual =
			MissionPrepUnitArmorVisualController.GetOrCreate(_unitRoot, _data.armorVisualIndex);
		armorVisual.ApplyArmorVisual(_data.armorVisualIndex, (CharacterGender)_data.gender);
	}

	private void RestoreTraits(GameObject _unitRoot, UnitTraitsData _data)
	{
		if (_data == null)
			return;

		UnitIndividualTraits traits = UnitIndividualTraits.GetOrCreate(_unitRoot);
		var preferences = new List<UnitEquipmentVisualPreferenceEntry>();
		if (_data.equipmentVisualPreferences != null)
		{
			for (int i = 0; i < _data.equipmentVisualPreferences.Count; i++)
			{
				EquipmentVisualPreferenceData preference = _data.equipmentVisualPreferences[i];
				if (preference == null)
					continue;

				preferences.Add(new UnitEquipmentVisualPreferenceEntry(
					preference.profileId,
					preference.primaryVariant,
					preference.useChinStrap));
			}
		}

		bool legacyDefaults = preferences.Count == 0
		                      && _data.headHairVariant == 0
		                      && _data.headHatVariant == 0
		                      && _data.headBeardVariant == 0
		                      && Mathf.Approximately(_data.marksmanshipModifier, 0f)
		                      && Mathf.Approximately(_data.weaponHandlingModifier, 0f)
		                      && Mathf.Approximately(_data.recoilControlModifier, 0f)
		                      && Mathf.Approximately(_data.fireAggressionModifier, 0f)
		                      && Mathf.Approximately(_data.fireCadenceModifier, 0f);

		if (legacyDefaults)
		{
			traits.RollRandomTraits();
		}
		else
		{
			traits.RestoreState(
				_data.marksmanshipModifier,
				_data.weaponHandlingModifier,
				_data.recoilControlModifier,
				_data.fireAggressionModifier,
				_data.fireCadenceModifier,
				preferences,
				_data.headHairVariant,
				_data.headHatVariant,
				_data.headBeardVariant);
		}

		UnitCharacterAppearance appearance = _unitRoot.GetComponentInChildren<UnitCharacterAppearance>(true);
		UnitCharacterHeadAppearance headAppearance = _unitRoot.GetComponentInChildren<UnitCharacterHeadAppearance>(true);
		headAppearance?.RefreshFromTraits(traits, appearance);
		UnitCharacterBodyDecorations bodyDecorations = _unitRoot.GetComponentInChildren<UnitCharacterBodyDecorations>(true);
		bodyDecorations?.RefreshDecorations(traits, appearance);
	}

	private void RestoreLoadout(GameObject _unitRoot, LoadoutData _data)
	{
		if (_data == null)
			return;

		CharacterInventory inventory = _unitRoot.GetComponentInChildren<CharacterInventory>(true);
		if (inventory == null)
		{
			AddWarning("Unit has no CharacterInventory.");
			return;
		}

		InventorySlotRuntimeData mainHand = RestoreSlot(_data.mainHand, "mainHand");
		InventorySlotRuntimeData head = RestoreSlot(_data.head, "head");
		InventorySlotRuntimeData back = RestoreSlot(_data.back, "back");

		var bag = new List<InventorySlotRuntimeData>();
		if (_data.bagItems != null)
		{
			for (int i = 0; i < _data.bagItems.Count; i++)
			{
				ItemInstanceData item = _data.bagItems[i];
				if (item == null || string.IsNullOrWhiteSpace(item.definitionId))
					continue;

				if (m_Items.TryRestoreSlot(item, out InventorySlotRuntimeData slot, true))
					bag.Add(slot);
			}
		}

		inventory.RestoreFromLoadout(mainHand, head, back, bag);
		inventory.EnsureItemInstanceIds();

		UnitWeaponRuntime weaponRuntime = _unitRoot.GetComponentInChildren<UnitWeaponRuntime>(true);
		if (weaponRuntime != null)
			weaponRuntime.RefreshFromEquipment();

		UnitBackWeaponHolsterVisuals holster = _unitRoot.GetComponentInChildren<UnitBackWeaponHolsterVisuals>(true);
		if (holster != null)
			holster.Refresh();
	}

	private InventorySlotRuntimeData RestoreSlot(ItemInstanceData _data, string _slotName)
	{
		if (_data == null || string.IsNullOrWhiteSpace(_data.definitionId))
			return default;

		if (m_Items.TryRestoreSlot(_data, out InventorySlotRuntimeData slot, true))
			return slot;

		AddWarning($"Failed to restore {_slotName} item '{_data.definitionId}'.");
		return default;
	}

	private void RestoreCondition(GameObject _unitRoot, UnitConditionData _data)
	{
		if (_data == null)
			return;

		UnitArmor armor = _unitRoot.GetComponentInChildren<UnitArmor>(true);
		if (armor != null)
		{
			armor.RestoreState(
				(UnitArmorType)_data.armorType,
				_data.armorDurability,
				_data.armorMaxDurability);
		}

		UnitHealth health = _unitRoot.GetComponentInChildren<UnitHealth>(true);
		if (health != null)
		{
			var injuries = new List<InjuryUiEntry>(_data.injuries != null ? _data.injuries.Count : 0);
			if (_data.injuries != null)
			{
				for (int i = 0; i < _data.injuries.Count; i++)
				{
					InjuryData injury = _data.injuries[i];
					if (injury != null)
						injuries.Add(RestoreInjury(injury));
				}
			}

			health.RestoreProfileState(injuries, _data.isDead);
		}

		UnitConsciousness consciousness = _unitRoot.GetComponentInChildren<UnitConsciousness>(true);
		if (consciousness != null)
			consciousness.RestoreProfileState(_data.isConscious, _data.isCombatIncapacitated);

		UnitCombatCondition combatCondition = _unitRoot.GetComponentInChildren<UnitCombatCondition>(true);
		if (combatCondition != null)
			combatCondition.SetInjuryFlags(_data.armsWounded, _data.legsWounded, _data.heavyPain);
	}

	private static InjuryUiEntry RestoreInjury(InjuryData _data)
	{
		return new InjuryUiEntry
		{
			StatusDisplayName = _data.statusDisplayName,
			StatusLocalizationKey = _data.statusLocalizationKey,
			ConditionDisplayName = _data.conditionDisplayName,
			ConditionLocalizationKey = _data.conditionLocalizationKey,
			DescriptionDisplayName = _data.descriptionDisplayName,
			DescriptionLocalizationKey = _data.descriptionLocalizationKey,
			DefinitionId = _data.definitionId,
			BodyPart = (BodyPartType)_data.bodyPart,
			Source = (DamageSourceType)_data.source,
			Severity = (WoundSeverity)_data.severity,
			BleedMultiplier = _data.bleedMultiplier,
			WoundEnergy = _data.woundEnergy,
			PelletHits = _data.pelletHits,
			DebuffLocalizationKeys = _data.debuffLocalizationKeys != null
				? (string[])_data.debuffLocalizationKeys.Clone()
				: null,
			DebuffsDisplayText = _data.debuffsDisplayText,
			SortPriority = _data.sortPriority,
			IsStabilized = _data.isStabilized,
			AccumulatedLethalPressure = _data.accumulatedLethalPressure
		};
	}
	#endregion

	#region Private Methods
	private void AddWarning(string _message)
	{
		if (!m_Warnings.Contains(_message))
			m_Warnings.Add(_message);
	}
	#endregion
}
