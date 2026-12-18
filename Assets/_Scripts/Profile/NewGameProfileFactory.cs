using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class NewGameProfileResult
{
	public bool Success;
	public string Error;
	public ProfileSaveData Profile;
	public List<string> Warnings = new List<string>();
}

public static class NewGameProfileFactory
{
	#region Public Methods
	public static NewGameProfileResult Create(
		NewGameDefaults _defaults,
		GameDataCatalog _catalog,
		string _profileId = null,
		string _displayName = null)
	{
		var result = new NewGameProfileResult();
		if (_defaults == null)
		{
			result.Error = "NewGameDefaults is missing.";
			return result;
		}

		if (_catalog == null)
		{
			result.Error = "GameDataCatalog is missing.";
			return result;
		}

		if (_defaults.TemplateLibrary == null)
		{
			result.Error = "NewGameDefaults has no EquipmentTemplateLibrary.";
			return result;
		}

		string profileId = string.IsNullOrWhiteSpace(_profileId)
			? Guid.NewGuid().ToString("N")
			: _profileId.Trim();
		string displayName = string.IsNullOrWhiteSpace(_displayName)
			? (string.IsNullOrWhiteSpace(_defaults.ProfileDisplayName) ? "Campaign" : _defaults.ProfileDisplayName)
			: _displayName.Trim();
		var profile = new ProfileSaveData
		{
			profileId = profileId,
			meta = new ProfileMetaData
			{
				displayName = displayName,
				createdUtc = DateTime.UtcNow.ToString("O"),
				lastPlayedUtc = DateTime.UtcNow.ToString("O"),
				gameVersion = Application.version
			}
		};

		var templateMapper = new ProfileTemplateMapper(_catalog);
		profile.templates = templateMapper.CaptureTemplates(_defaults.TemplateLibrary.Templates);
		AddWarnings(result, templateMapper.Warnings);

		AddAvailableEquipment(profile, _defaults.AvailableEquipmentLibrary, _catalog, result);

		var itemSerializer = new ProfileItemStateSerializer(_catalog, result.Warnings);
		for (int i = 0; i < _defaults.Units.Count; i++)
		{
			UnitProfileData unit = CreateUnit(_defaults, _defaults.Units[i], _catalog, itemSerializer, result.Warnings);
			if (unit != null)
				profile.units.Add(unit);
		}

		for (int i = 0; i < _defaults.Vehicles.Count; i++)
		{
			NewGameDefaults.VehicleEntry entry = _defaults.Vehicles[i];
			if (entry == null)
				continue;

			profile.vehicles.Add(new VehicleProfileData
			{
				vehicleId = Guid.NewGuid().ToString("N"),
				archetypeId = entry.ArchetypeId,
				inventory = new LoadoutData(),
				condition = new VehicleConditionData
				{
					currentHealth = entry.CurrentHealth,
					maxHealth = entry.MaxHealth,
					isDestroyed = entry.IsDestroyed
				}
			});
		}

		if (profile.units.Count == 0)
		{
			result.Error = "NewGameDefaults produced no units.";
			return result;
		}

		result.Success = true;
		result.Profile = profile;
		return result;
	}
	#endregion

	#region Private Methods
	private static UnitProfileData CreateUnit(
		NewGameDefaults _defaults,
		NewGameDefaults.UnitEntry _entry,
		GameDataCatalog _catalog,
		ProfileItemStateSerializer _items,
		List<string> _warnings)
	{
		if (_entry == null)
			return null;

		if (!_defaults.TemplateLibrary.TryGetTemplate(_entry.TemplateId, out EquipmentTemplateDefinition template))
		{
			AddWarning(_warnings, $"Missing template '{_entry.TemplateId}' for unit '{_entry.Callsign}'.");
			return null;
		}

		UnitCombatRankDefinition rank = _entry.Rank != null ? _entry.Rank : _defaults.DefaultRank;
		string rankId = null;
		if (rank != null && !_catalog.TryGetRankId(rank, out rankId))
			AddWarning(_warnings, $"Rank '{rank.name}' is missing in GameDataCatalog.");

		bool heavyArmor = template.ArmorVisualIndex == MissionPrepUnitArmorVisualController.HeavyArmorIndex;
		var unit = new UnitProfileData
		{
			unitId = Guid.NewGuid().ToString("N"),
			callsign = string.IsNullOrWhiteSpace(_entry.Callsign) ? template.DisplayName : _entry.Callsign,
			templateId = template.TemplateId,
			rankId = rankId,
			appearance = new UnitAppearanceData
			{
				armorVisualIndex = template.ArmorVisualIndex,
				camouflageIndex = template.CamouflageIndex,
				skinTone = _entry.SkinTone,
				gender = _entry.Gender
			},
			traits = CreateTraits(_defaults, _catalog, rank, _entry.Gender),
			loadout = CreateLoadout(template, _items),
			condition = new UnitConditionData
			{
				isDead = false,
				isConscious = true,
				isCombatIncapacitated = false,
				armsWounded = false,
				legsWounded = false,
				heavyPain = false,
				armorType = heavyArmor ? (int)UnitArmorType.Heavy : (int)UnitArmorType.Light,
				armorDurability = UnitArmorCombatDesign.MaxDurability,
				armorMaxDurability = UnitArmorCombatDesign.MaxDurability
			}
		};

		return unit;
	}

	private static UnitTraitsData CreateTraits(
		NewGameDefaults _defaults,
		GameDataCatalog _catalog,
		UnitCombatRankDefinition _rank,
		int _gender)
	{
		var traits = new UnitTraitsData
		{
			marksmanshipModifier = UnityEngine.Random.Range(
				-UnitIndividualTraits.MaxCombatModifier,
				UnitIndividualTraits.MaxCombatModifier),
			weaponHandlingModifier = UnityEngine.Random.Range(
				-UnitIndividualTraits.MaxCombatModifier,
				UnitIndividualTraits.MaxCombatModifier),
			recoilControlModifier = UnityEngine.Random.Range(
				-UnitIndividualTraits.MaxCombatModifier,
				UnitIndividualTraits.MaxCombatModifier),
			fireAggressionModifier = UnityEngine.Random.Range(
				-UnitIndividualTraits.MaxCombatModifier,
				UnitIndividualTraits.MaxCombatModifier),
			fireCadenceModifier = UnityEngine.Random.Range(
				-UnitIndividualTraits.MaxCombatModifier,
				UnitIndividualTraits.MaxCombatModifier)
		};

		CharacterGender gender = _gender == (int)CharacterGender.Female
			? CharacterGender.Female
			: CharacterGender.Male;
		UnitHeadAppearanceRankTable table = ResolveHeadAppearanceTable(_defaults);
		int hair = table.RollHair(_rank, gender);
		traits.headHairVariant = hair;
		traits.headHatVariant = table.RollHat(gender, hair);
		traits.headBeardVariant = table.RollBeard(_rank, gender);

		if (_catalog != null)
		{
			IReadOnlyList<GameDataCatalog.Entry> entries = _catalog.VisualProfileEntries;
			for (int i = 0; i < entries.Count; i++)
			{
				GameDataCatalog.Entry entry = entries[i];
				if (entry == null || !(entry.Asset is EquipmentVisualProfileDefinition profile) || profile == null)
					continue;

				UnitEquipmentVisualPreferenceEntry preference = profile.RollRandomPreference();
				traits.equipmentVisualPreferences.Add(new EquipmentVisualPreferenceData
				{
					profileId = preference.ProfileId,
					primaryVariant = preference.PrimaryVariant,
					useChinStrap = preference.UseChinStrap
				});
			}
		}

		return traits;
	}

	private static UnitHeadAppearanceRankTable ResolveHeadAppearanceTable(NewGameDefaults _defaults)
	{
		if (_defaults != null && _defaults.UnitPrefab != null)
		{
			UnitIndividualTraits prefabTraits =
				_defaults.UnitPrefab.GetComponentInChildren<UnitIndividualTraits>(true);
			if (prefabTraits != null && prefabTraits.HeadAppearanceRankTable != null)
				return prefabTraits.HeadAppearanceRankTable;
		}

		return UnitHeadAppearanceRankTable.CreateDefaultRuntimeInstance();
	}

	private static LoadoutData CreateLoadout(
		EquipmentTemplateDefinition _template,
		ProfileItemStateSerializer _items)
	{
		var loadout = new LoadoutData
		{
			mainHand = CreateItem(_template.MainHand, _items),
			head = CreateItem(_template.Head, _items),
			back = CreateItem(_template.Back, _items)
		};

		for (int i = 0; i < _template.BagCount; i++)
		{
			ItemInstanceData item = CreateItem(_template.BagItems[i], _items);
			if (!string.IsNullOrWhiteSpace(item.definitionId))
				loadout.bagItems.Add(item);
		}

		return loadout;
	}

	private static ItemInstanceData CreateItem(
		EquipmentTemplateItemEntry _entry,
		ProfileItemStateSerializer _items)
	{
		if (_entry == null || _entry.IsEmpty)
			return new ItemInstanceData();

		InventorySlotRuntimeData slot = _entry.CreateSlot();
		ProfileItemIdentity.EnsureSlot(ref slot);
		return _items.CaptureSlot(slot);
	}

	private static void AddAvailableEquipment(
		ProfileSaveData _profile,
		AvailableEquipmentLibrary _library,
		GameDataCatalog _catalog,
		NewGameProfileResult _result)
	{
		if (_library == null)
			return;

		var seen = new HashSet<string>(StringComparer.Ordinal);
		for (int i = 0; i < _library.Items.Count; i++)
		{
			AvailableEquipmentLibrary.Entry entry = _library.Items[i];
			if (entry == null || entry.Definition == null)
				continue;

			if (!_catalog.TryGetItemId(entry.Definition, out string id))
			{
				AddWarning(_result.Warnings, $"Available item '{entry.Definition.name}' is missing in GameDataCatalog.");
				continue;
			}

			if (seen.Add(id))
				_profile.availableEquipmentDefinitionIds.Add(id);
		}
	}

	private static void AddWarnings(NewGameProfileResult _result, IReadOnlyList<string> _warnings)
	{
		if (_warnings == null)
			return;

		for (int i = 0; i < _warnings.Count; i++)
			AddWarning(_result.Warnings, _warnings[i]);
	}

	private static void AddWarning(List<string> _warnings, string _message)
	{
		if (!string.IsNullOrWhiteSpace(_message) && !_warnings.Contains(_message))
			_warnings.Add(_message);
	}
	#endregion
}
