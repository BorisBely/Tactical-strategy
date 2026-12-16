using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class ProfileSerializationTests
{
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_TemplateLibraryPath = "Assets/GameData/Profile/EquipmentTemplateLibrary.asset";
	private const string c_InjuryCatalogPath = "Assets/Resources/Health/InjuryCatalog.asset";

	private GameDataCatalog m_Catalog;
	private EquipmentTemplateLibrary m_Templates;
	private InjuryCatalog m_InjuryCatalog;
	private ProfileUnitMapper m_UnitMapper;
	private ProfileVehicleMapper m_VehicleMapper;
	private readonly List<GameObject> m_Created = new List<GameObject>();

	[SetUp]
	public void SetUp()
	{
		m_Catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		m_Templates = AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		m_InjuryCatalog = AssetDatabase.LoadAssetAtPath<InjuryCatalog>(c_InjuryCatalogPath);

		Assert.That(m_Catalog, Is.Not.Null);
		Assert.That(m_Templates, Is.Not.Null);
		Assert.That(m_InjuryCatalog, Is.Not.Null);

		m_UnitMapper = new ProfileUnitMapper(m_Catalog);
		m_VehicleMapper = new ProfileVehicleMapper(m_Catalog);
		m_Created.Clear();
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Created.Count; i++)
		{
			if (m_Created[i] != null)
				UnityEngine.Object.DestroyImmediate(m_Created[i]);
		}

		m_Created.Clear();
	}

	[Test]
	public void UnitProfile_JsonRoundTrip_RestoresLoadoutIdentityTraitsAndCondition()
	{
		GameObject source = CreateUnit("Source");
		CharacterInventory inventory = source.GetComponent<CharacterInventory>();
		Assert.That(m_Templates.TryGetTemplate("builtin.ak47", out EquipmentTemplateDefinition template), Is.True);
		template.CreateSnapshot().ApplyToInventory(inventory);
		inventory.EnsureItemInstanceIds();

		UnitRosterDisplayState roster = source.GetComponent<UnitRosterDisplayState>();
		roster.SetCallsign("Alpha");
		roster.SetName("Ivan", "Petrov");

		UnitCombatStats stats = source.GetComponent<UnitCombatStats>();
		Assert.That(m_Catalog.TryGetRank("combat.rank.soldier", out UnitCombatRankDefinition rank), Is.True);
		stats.ApplyRankPreset(rank);

		UnitIndividualTraits traits = source.GetComponent<UnitIndividualTraits>();
		var preferences = new[]
		{
			new UnitEquipmentVisualPreferenceEntry("helmet_kevlar", 2, true)
		};
		traits.RestoreState(0.05f, -0.02f, 0.03f, 0.04f, -0.01f, preferences, 5, 1, 2);

		UnitCharacterAppearance character = source.GetComponent<UnitCharacterAppearance>();
		character.InitializeGender(CharacterGender.Female);
		UnitCharacterMaterialAppearance materials = source.GetComponent<UnitCharacterMaterialAppearance>();
		materials.InitializeSkinTone(UnitSkinTone.Dark);
		materials.SetCamouflageIndex((int)UnitCamouflagePattern.Forest);
		MissionPrepUnitArmorVisualController armorVisual = source.GetComponent<MissionPrepUnitArmorVisualController>();
		armorVisual.ApplyArmorVisual(MissionPrepUnitArmorVisualController.HeavyArmorIndex, CharacterGender.Female);

		UnitArmor armor = source.GetComponent<UnitArmor>();
		armor.RestoreState(UnitArmorType.Heavy, 37.5f, 100f);

		UnitHealth health = source.GetComponent<UnitHealth>();
		InjuryDefinition injuryDefinition = FindFirstInjury();
		InjuryUiEntry injury = InjuryUiEntry.CreateFromDefinition(
			injuryDefinition,
			BodyPartType.Chest,
			WoundSeverity.Severe,
			12f,
			1,
			DamageSourceType.Bullet);
		health.SetInjuries(new[] { injury });

		UnitCombatCondition combatCondition = source.GetComponent<UnitCombatCondition>();
		combatCondition.SetInjuryFlags(true, false, true);

		CampUnitTemplateState templateState = source.GetComponent<CampUnitTemplateState>();
		templateState.SetTemplateId(template.TemplateId);
		templateState.SetLastSyncedTemplateRevision(4);
		templateState.SetHasManualOverrides(true);

		UnitProfileData captured = m_UnitMapper.Capture(source);
		Assert.That(captured, Is.Not.Null);
		Assert.That(captured.unitId, Is.Not.Empty);
		Assert.That(captured.callsign, Is.EqualTo("Alpha"));
		Assert.That(captured.rankId, Is.EqualTo("combat.rank.soldier"));
		Assert.That(captured.templateId, Is.EqualTo(template.TemplateId));
		Assert.That(captured.loadout.mainHand.definitionId, Is.EqualTo("item.weapon.ak47"));
		Assert.That(captured.loadout.mainHand.itemInstanceId, Is.Not.Empty);
		Assert.That(captured.loadout.mainHand.originTemplateEntryId, Is.Not.Empty);
		Assert.That(captured.loadout.mainHand.state.kind, Is.EqualTo((int)TemplateItemStateKind.Weapon));
		Assert.That(captured.loadout.mainHand.state.weapon.primaryMagazine.itemInstanceId, Is.Not.Empty);
		Assert.That(captured.loadout.bagItems.Count, Is.GreaterThan(0));
		Assert.That(captured.condition.injuries.Count, Is.EqualTo(1));
		Assert.That(captured.condition.armorDurability, Is.EqualTo(37.5f).Within(0.001f));
		Assert.That(captured.traits.marksmanshipModifier, Is.EqualTo(0.05f).Within(0.0001f));
		Assert.That(captured.appearance.gender, Is.EqualTo((int)CharacterGender.Female));
		Assert.That(captured.appearance.camouflageIndex, Is.EqualTo((int)UnitCamouflagePattern.Forest));

		var profile = new ProfileSaveData
		{
			profileId = "profile.test",
			units = new List<UnitProfileData> { captured }
		};
		string json = JsonUtility.ToJson(profile);
		ProfileSaveData parsed = JsonUtility.FromJson<ProfileSaveData>(json);
		Assert.That(parsed, Is.Not.Null);
		Assert.That(parsed.units.Count, Is.EqualTo(1));
		Assert.That(parsed.units[0].loadout.mainHand.itemInstanceId, Is.EqualTo(captured.loadout.mainHand.itemInstanceId));

		GameObject target = CreateUnit("Target");
		Assert.That(m_UnitMapper.TryRestore(parsed.units[0], target), Is.True);
		UnitProfileData restored = m_UnitMapper.Capture(target);

		Assert.That(restored.unitId, Is.EqualTo(captured.unitId));
		Assert.That(restored.callsign, Is.EqualTo(captured.callsign));
		Assert.That(restored.firstName, Is.EqualTo(captured.firstName));
		Assert.That(restored.lastName, Is.EqualTo(captured.lastName));
		Assert.That(restored.templateId, Is.EqualTo(captured.templateId));
		Assert.That(restored.lastSyncedTemplateRevision, Is.EqualTo(captured.lastSyncedTemplateRevision));
		Assert.That(restored.hasManualOverrides, Is.EqualTo(captured.hasManualOverrides));
		Assert.That(restored.rankId, Is.EqualTo(captured.rankId));
		Assert.That(restored.appearance.gender, Is.EqualTo(captured.appearance.gender));
		Assert.That(restored.appearance.skinTone, Is.EqualTo(captured.appearance.skinTone));
		Assert.That(restored.appearance.camouflageIndex, Is.EqualTo(captured.appearance.camouflageIndex));
		Assert.That(restored.appearance.armorVisualIndex, Is.EqualTo(captured.appearance.armorVisualIndex));
		Assert.That(restored.traits.marksmanshipModifier, Is.EqualTo(captured.traits.marksmanshipModifier).Within(0.0001f));
		Assert.That(restored.traits.fireCadenceModifier, Is.EqualTo(captured.traits.fireCadenceModifier).Within(0.0001f));
		Assert.That(restored.traits.headHairVariant, Is.EqualTo(captured.traits.headHairVariant));
		Assert.That(restored.traits.equipmentVisualPreferences.Count, Is.EqualTo(1));
		Assert.That(restored.traits.equipmentVisualPreferences[0].profileId, Is.EqualTo("helmet_kevlar"));
		Assert.That(restored.loadout.mainHand.definitionId, Is.EqualTo(captured.loadout.mainHand.definitionId));
		Assert.That(restored.loadout.mainHand.itemInstanceId, Is.EqualTo(captured.loadout.mainHand.itemInstanceId));
		Assert.That(restored.loadout.mainHand.originTemplateEntryId, Is.EqualTo(captured.loadout.mainHand.originTemplateEntryId));
		Assert.That(restored.loadout.mainHand.state.weapon.primaryMagazine.currentAmmoCount,
			Is.EqualTo(captured.loadout.mainHand.state.weapon.primaryMagazine.currentAmmoCount));
		Assert.That(restored.loadout.mainHand.state.weapon.primaryMagazine.itemInstanceId,
			Is.EqualTo(captured.loadout.mainHand.state.weapon.primaryMagazine.itemInstanceId));
		Assert.That(restored.loadout.bagItems.Count, Is.EqualTo(captured.loadout.bagItems.Count));
		Assert.That(restored.condition.armorType, Is.EqualTo(captured.condition.armorType));
		Assert.That(restored.condition.armorDurability, Is.EqualTo(captured.condition.armorDurability).Within(0.001f));
		Assert.That(restored.condition.injuries.Count, Is.EqualTo(captured.condition.injuries.Count));
		Assert.That(restored.condition.injuries[0].definitionId, Is.EqualTo(captured.condition.injuries[0].definitionId));
		Assert.That(restored.condition.injuries[0].severity, Is.EqualTo(captured.condition.injuries[0].severity));
		Assert.That(restored.condition.isDead, Is.EqualTo(captured.condition.isDead));
		Assert.That(restored.condition.armsWounded, Is.True);
		Assert.That(restored.condition.legsWounded, Is.False);
		Assert.That(restored.condition.heavyPain, Is.True);

		AssertUniqueItemIds(restored);
	}

	[Test]
	public void VehicleProfile_JsonRoundTrip_RestoresIdentityInventoryAndCondition()
	{
		GameObject source = CreateVehicle("VehicleSource");
		VehicleInventory inventory = source.GetComponent<VehicleInventory>();
		CampVehicleIdentity identity = source.GetComponent<CampVehicleIdentity>();
		identity.SetVehicleId("vehicle.test");
		identity.SetArchetypeId("light_armored_car");

		Assert.That(m_Catalog.TryGetItem("item.weapon.ak47", out ItemDefinition item), Is.True);
		InventorySlotRuntimeData slot = InventorySlotRuntimeData.FromDefinition(item);
		ProfileItemIdentity.EnsureSlot(ref slot);
		inventory.RestoreFromLoadout(default, default, default, new[] { slot });

		VehicleHealth health = source.GetComponent<VehicleHealth>();
		health.RestoreState(250f, 500f, false);

		VehicleProfileData captured = m_VehicleMapper.Capture(source);
		Assert.That(captured, Is.Not.Null);
		Assert.That(captured.vehicleId, Is.EqualTo("vehicle.test"));
		Assert.That(captured.archetypeId, Is.EqualTo("light_armored_car"));
		Assert.That(captured.inventory.bagItems.Count, Is.EqualTo(1));
		Assert.That(captured.inventory.bagItems[0].definitionId, Is.EqualTo("item.weapon.ak47"));
		Assert.That(captured.inventory.bagItems[0].itemInstanceId, Is.Not.Empty);
		Assert.That(captured.condition.currentHealth, Is.EqualTo(250f).Within(0.001f));

		string json = JsonUtility.ToJson(new ProfileSaveData
		{
			profileId = "vehicle.test.profile",
			vehicles = new List<VehicleProfileData> { captured }
		});
		ProfileSaveData parsed = JsonUtility.FromJson<ProfileSaveData>(json);

		GameObject target = CreateVehicle("VehicleTarget");
		Assert.That(m_VehicleMapper.TryRestore(parsed.vehicles[0], target), Is.True);
		VehicleProfileData restored = m_VehicleMapper.Capture(target);

		Assert.That(restored.vehicleId, Is.EqualTo(captured.vehicleId));
		Assert.That(restored.archetypeId, Is.EqualTo(captured.archetypeId));
		Assert.That(restored.inventory.bagItems.Count, Is.EqualTo(captured.inventory.bagItems.Count));
		Assert.That(restored.inventory.bagItems[0].definitionId, Is.EqualTo(captured.inventory.bagItems[0].definitionId));
		Assert.That(restored.inventory.bagItems[0].itemInstanceId, Is.EqualTo(captured.inventory.bagItems[0].itemInstanceId));
		Assert.That(restored.condition.currentHealth, Is.EqualTo(captured.condition.currentHealth).Within(0.001f));
		Assert.That(restored.condition.maxHealth, Is.EqualTo(captured.condition.maxHealth).Within(0.001f));
		Assert.That(restored.condition.isDestroyed, Is.EqualTo(captured.condition.isDestroyed));
	}

	[Test]
	public void TemplateProfiles_JsonRoundTrip_PreserveCompositionAndState()
	{
		var mapper = new ProfileTemplateMapper(m_Catalog);
		List<ProfileTemplateData> captured = mapper.CaptureTemplates(m_Templates.Templates);
		Assert.That(captured.Count, Is.EqualTo(24));

		string json = JsonUtility.ToJson(new ProfileSaveData
		{
			profileId = "template.test.profile",
			templates = captured
		});
		ProfileSaveData parsed = JsonUtility.FromJson<ProfileSaveData>(json);
		Assert.That(parsed, Is.Not.Null);
		Assert.That(parsed.templates.Count, Is.EqualTo(captured.Count));

		var restored = new List<EquipmentTemplateDefinition>();
		for (int i = 0; i < parsed.templates.Count; i++)
		{
			Assert.That(mapper.TryRestoreTemplate(parsed.templates[i], out EquipmentTemplateDefinition template), Is.True);
			restored.Add(template);
		}

		Assert.That(m_Templates.TryGetTemplate("builtin.ak47", out EquipmentTemplateDefinition sourceAk), Is.True);
		EquipmentTemplateDefinition targetAk = restored.Find(t => t.TemplateId == "builtin.ak47");
		Assert.That(targetAk, Is.Not.Null);
		Assert.That(targetAk.DisplayName, Is.EqualTo(sourceAk.DisplayName));
		Assert.That(targetAk.MainHand, Is.Not.Null);
		Assert.That(targetAk.MainHand.Item, Is.SameAs(sourceAk.MainHand.Item));
		Assert.That(targetAk.BagCount, Is.EqualTo(sourceAk.BagCount));

		MissionPrepPresetSnapshot sourceSnapshot = sourceAk.CreateSnapshot();
		MissionPrepPresetSnapshot targetSnapshot = targetAk.CreateSnapshot();
		Assert.That(targetSnapshot.ArmorVisualIndex, Is.EqualTo(sourceSnapshot.ArmorVisualIndex));
		Assert.That(targetSnapshot.CamouflageIndex, Is.EqualTo(sourceSnapshot.CamouflageIndex));
		Assert.That(targetSnapshot.MainHandEquipment.Definition, Is.SameAs(sourceSnapshot.MainHandEquipment.Definition));
		Assert.That(targetSnapshot.BagCount, Is.EqualTo(sourceSnapshot.BagCount));
		Assert.That(targetSnapshot.MainHandEquipment.InstanceState?.WeaponState?.CurrentAmmoCount,
			Is.EqualTo(sourceSnapshot.MainHandEquipment.InstanceState?.WeaponState?.CurrentAmmoCount));
	}

	[Test]
	public void ProfileItemIdentity_PreservesExistingAndGeneratesUniqueIds()
	{
		Assert.That(m_Catalog.TryGetItem("item.weapon.ak47", out ItemDefinition item), Is.True);
		InventorySlotRuntimeData first = InventorySlotRuntimeData.FromDefinition(item);
		InventorySlotRuntimeData second = InventorySlotRuntimeData.FromDefinition(item);

		ProfileItemIdentity.EnsureSlot(ref first);
		ProfileItemIdentity.EnsureSlot(ref second);

		Assert.That(first.ItemInstanceId, Is.Not.Empty);
		Assert.That(second.ItemInstanceId, Is.Not.Empty);
		Assert.That(first.ItemInstanceId, Is.Not.EqualTo(second.ItemInstanceId));

		string preserved = first.ItemInstanceId;
		ProfileItemIdentity.EnsureSlot(ref first);
		Assert.That(first.ItemInstanceId, Is.EqualTo(preserved));
	}

	private GameObject CreateUnit(string _name)
	{
		var root = new GameObject(_name);
		m_Created.Add(root);
		root.AddComponent<CharacterInventory>();
		root.AddComponent<UnitRosterDisplayState>();
		root.AddComponent<UnitCombatStats>();
		root.AddComponent<UnitArmor>();
		root.AddComponent<UnitHealth>();
		root.AddComponent<UnitCombatCondition>();
		root.AddComponent<UnitIndividualTraits>();
		root.AddComponent<UnitCharacterAppearance>();
		root.AddComponent<UnitCharacterMaterialAppearance>();
		root.AddComponent<MissionPrepUnitArmorVisualController>();
		root.AddComponent<CampUnitTemplateState>();
		return root;
	}

	private GameObject CreateVehicle(string _name)
	{
		var root = new GameObject(_name);
		m_Created.Add(root);
		root.AddComponent<VehicleInventory>();
		root.AddComponent<VehicleHealth>();
		root.AddComponent<CampVehicleIdentity>();
		return root;
	}

	private InjuryDefinition FindFirstInjury()
	{
		for (int i = 0; i < m_InjuryCatalog.Injuries.Count; i++)
		{
			InjuryDefinition injury = m_InjuryCatalog.Injuries[i];
			if (injury != null)
				return injury;
		}

		Assert.Fail("InjuryCatalog has no injuries.");
		return null;
	}

	private static void AssertUniqueItemIds(UnitProfileData _data)
	{
		var ids = new HashSet<string>(StringComparer.Ordinal);
		Assert.That(ids.Add(_data.loadout.mainHand.itemInstanceId), Is.True);
		Assert.That(ids.Add(_data.loadout.head.itemInstanceId), Is.True);
		Assert.That(ids.Add(_data.loadout.back.itemInstanceId), Is.True);

		for (int i = 0; i < _data.loadout.bagItems.Count; i++)
		{
			string id = _data.loadout.bagItems[i].itemInstanceId;
			Assert.That(string.IsNullOrWhiteSpace(id), Is.False);
			Assert.That(ids.Add(id), Is.True, $"Duplicate item instance id '{id}'.");
		}

		string magazineId = _data.loadout.mainHand.state.weapon.primaryMagazine.itemInstanceId;
		Assert.That(string.IsNullOrWhiteSpace(magazineId), Is.False);
		Assert.That(ids.Add(magazineId), Is.True, "Inserted magazine id duplicates a slot item id.");
	}
}
