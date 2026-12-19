using System;
using System.Collections.Generic;

public static class ProfileSchema
{
	public const int CurrentVersion = 2;

	public static void Migrate(ProfileSaveData _profile)
	{
		if (_profile == null)
			return;

		if (_profile.schemaVersion < 1)
			_profile.schemaVersion = 1;

		if (_profile.schemaVersion < 2)
		{
			if (_profile.squads == null)
				_profile.squads = new SquadSaveData();
			_profile.schemaVersion = 2;
		}

		if (_profile.squads == null)
			_profile.squads = new SquadSaveData();
	}
}

[Serializable]
public sealed class ProfileSaveData
{
	public int schemaVersion = ProfileSchema.CurrentVersion;
	public string profileId;
	public ProfileMetaData meta = new ProfileMetaData();
	public List<UnitProfileData> units = new List<UnitProfileData>();
	public List<VehicleProfileData> vehicles = new List<VehicleProfileData>();
	public List<ProfileTemplateData> templates = new List<ProfileTemplateData>();
	public List<string> availableEquipmentDefinitionIds = new List<string>();
	public List<ItemInstanceData> unplacedItems = new List<ItemInstanceData>();
	public ProfileProgressionData progression = new ProfileProgressionData();
	public SquadSaveData squads = new SquadSaveData();
}

[Serializable]
public sealed class ProfileMetaData
{
	public string displayName;
	public string createdUtc;
	public string lastPlayedUtc;
	public string gameVersion;
}

[Serializable]
public sealed class ProfileProgressionData
{
}

[Serializable]
public sealed class UnitProfileData
{
	public string unitId;
	public string callsign;
	public string firstName;
	public string lastName;
	public string templateId;
	public int lastSyncedTemplateRevision;
	public bool hasManualOverrides;
	public string rankId;
	public UnitAppearanceData appearance = new UnitAppearanceData();
	public UnitTraitsData traits = new UnitTraitsData();
	public LoadoutData loadout = new LoadoutData();
	public UnitConditionData condition = new UnitConditionData();
}

[Serializable]
public sealed class UnitAppearanceData
{
	public int armorVisualIndex;
	public int camouflageIndex;
	public int skinTone;
	public int gender;
}

[Serializable]
public sealed class UnitTraitsData
{
	public float marksmanshipModifier;
	public float weaponHandlingModifier;
	public float recoilControlModifier;
	public float fireAggressionModifier;
	public float fireCadenceModifier;
	public List<EquipmentVisualPreferenceData> equipmentVisualPreferences = new List<EquipmentVisualPreferenceData>();
	public int headHairVariant;
	public int headHatVariant;
	public int headBeardVariant;
}

[Serializable]
public sealed class EquipmentVisualPreferenceData
{
	public string profileId;
	public int primaryVariant;
	public bool useChinStrap;
}

[Serializable]
public sealed class UnitConditionData
{
	public bool isDead;
	public bool isConscious = true;
	public bool isCombatIncapacitated;
	public bool armsWounded;
	public bool legsWounded;
	public bool heavyPain;
	public int armorType;
	public float armorDurability;
	public float armorMaxDurability;
	public List<InjuryData> injuries = new List<InjuryData>();
}

[Serializable]
public sealed class InjuryData
{
	public string statusDisplayName;
	public string statusLocalizationKey;
	public string conditionDisplayName;
	public string conditionLocalizationKey;
	public string descriptionDisplayName;
	public string descriptionLocalizationKey;
	public string definitionId;
	public int bodyPart;
	public int source;
	public int severity;
	public float bleedMultiplier;
	public float woundEnergy;
	public int pelletHits;
	public string[] debuffLocalizationKeys;
	public string debuffsDisplayText;
	public int sortPriority;
	public bool isStabilized;
	public float accumulatedLethalPressure;
}

[Serializable]
public sealed class LoadoutData
{
	public ItemInstanceData mainHand = new ItemInstanceData();
	public ItemInstanceData head = new ItemInstanceData();
	public ItemInstanceData back = new ItemInstanceData();
	public List<ItemInstanceData> bagItems = new List<ItemInstanceData>();
}

[Serializable]
public sealed class ItemInstanceData
{
	public string itemInstanceId;
	public string definitionId;
	public string originTemplateEntryId;
	public ItemStateData state = new ItemStateData();
}

[Serializable]
public sealed class ItemStateData
{
	public int kind;
	public WeaponStateData weapon = new WeaponStateData();
	public MagazineStateData magazine = new MagazineStateData();
	public AmmoStateData ammo = new AmmoStateData();
	public MedkitStateData medkit = new MedkitStateData();
	public RocketStateData rocket = new RocketStateData();
}

[Serializable]
public sealed class WeaponStateData
{
	public string weaponDefinitionId;
	public int selectedFireMode;
	public MagazineStateData primaryMagazine = new MagazineStateData();
	public MagazineStateData secondaryMagazine = new MagazineStateData();
	public float wear01;
	public float fouling01;
	public string[] attachmentDefinitionIds = Array.Empty<string>();
	public string[] attachmentItemDefinitionIds = Array.Empty<string>();
	public bool isTerminallyBroken;
	public bool hasRoundInChamber;
	public string chamberedAmmoDefinitionId;
}

[Serializable]
public sealed class MagazineStateData
{
	public string itemDefinitionId;
	public string magazineDefinitionId;
	public string loadedAmmoDefinitionId;
	public int currentAmmoCount;
	public string itemInstanceId;
}

[Serializable]
public sealed class AmmoStateData
{
	public string definitionId;
	public int currentAmmoCount;
}

[Serializable]
public sealed class MedkitStateData
{
	public string definitionId;
	public int resourcePoints;
}

[Serializable]
public sealed class RocketStateData
{
	public bool isLoaded;
	public string loadedRocketDefinitionId;
}

[Serializable]
public sealed class VehicleProfileData
{
	public string vehicleId;
	public string archetypeId;
	public LoadoutData inventory = new LoadoutData();
	public VehicleConditionData condition = new VehicleConditionData();
}

[Serializable]
public sealed class VehicleConditionData
{
	public float currentHealth;
	public float maxHealth;
	public bool isDestroyed;
}

[Serializable]
public sealed class ProfileTemplateData
{
	public string templateId;
	public string displayName;
	public string builtInOriginName;
	public bool builtIn;
	public int armorVisualIndex;
	public int camouflageIndex;
	public ProfileTemplateItemData mainHand = new ProfileTemplateItemData();
	public ProfileTemplateItemData head = new ProfileTemplateItemData();
	public ProfileTemplateItemData back = new ProfileTemplateItemData();
	public List<ProfileTemplateItemData> bagItems = new List<ProfileTemplateItemData>();
}

[Serializable]
public sealed class ProfileTemplateItemData
{
	public string templateEntryId;
	public string definitionId;
	public ItemStateData state = new ItemStateData();
}
