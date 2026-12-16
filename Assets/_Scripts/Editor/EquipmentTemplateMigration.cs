#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class EquipmentTemplateMigration
{
	#region Constants
	private const string c_SampleScenePath = "Assets/Scenes/SampleScene.unity";
	private const string c_ProfileFolder = "Assets/GameData/Profile";
	private const string c_TemplateLibraryPath = c_ProfileFolder + "/EquipmentTemplateLibrary.asset";
	private const string c_AvailableLibraryPath = c_ProfileFolder + "/AvailableEquipmentLibrary.asset";
	private const string c_DataCatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private static readonly string[] c_ExtraAvailableItemPaths =
	{
		"Assets/GameData/Inventory/Helmets/Item_Helmet_1_Kevlar.asset",
		"Assets/GameData/Inventory/Helmets/Item_Helmet_2_Kevlar_Mod.asset",
		"Assets/GameData/Inventory/Helmets/Item_Helmet_3_Tactical.asset",
		"Assets/GameData/Inventory/Helmets/Item_Helmet_4_Crew.asset",
		"Assets/GameData/Inventory/Backpacks/Item_Backpack_1.asset",
		"Assets/GameData/Inventory/Backpacks/Item_Backpack_2.asset"
	};
	#endregion

	#region Menu
	[MenuItem("Polygone/Profile/Ensure Available Equipment Extras", priority = 41)]
	public static void EnsureAvailableExtras()
	{
		AvailableEquipmentLibrary library = AssetDatabase.LoadAssetAtPath<AvailableEquipmentLibrary>(c_AvailableLibraryPath);
		if (library == null)
		{
			Debug.LogError($"EquipmentTemplateMigration: missing AvailableEquipmentLibrary at {c_AvailableLibraryPath}.");
			return;
		}

		int before = library.Count;
		AppendExtraAvailableItems(library);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log($"EquipmentTemplateMigration: available equipment extras ensured ({before} -> {library.Count}).");
	}

	[MenuItem("Polygone/Profile/Migrate MissionPrep Content", priority = 42)]
	public static void Migrate()
	{
		EnsureFolder(c_ProfileFolder);

		GameDataCatalog dataCatalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_DataCatalogPath);
		if (dataCatalog == null)
		{
			Debug.LogError($"EquipmentTemplateMigration: missing GameDataCatalog at {c_DataCatalogPath}.");
			return;
		}

		bool openedScene = false;
		Scene scene = SceneManager.GetSceneByPath(c_SampleScenePath);
		if (!scene.IsValid() || !scene.isLoaded)
		{
			scene = EditorSceneManager.OpenScene(c_SampleScenePath, OpenSceneMode.Additive);
			openedScene = true;
		}

		try
		{
			MissionPrepEquipmentPresetCatalog presetCatalog =
				FindInScene<MissionPrepEquipmentPresetCatalog>(scene);
			MissionPrepAvailableEquipmentCatalog availableCatalog =
				FindInScene<MissionPrepAvailableEquipmentCatalog>(scene);

			if (presetCatalog == null)
			{
				Debug.LogError("EquipmentTemplateMigration: MissionPrepEquipmentPresetCatalog not found in SampleScene.");
				return;
			}

			if (availableCatalog == null)
			{
				Debug.LogError("EquipmentTemplateMigration: MissionPrepAvailableEquipmentCatalog not found in SampleScene.");
				return;
			}

			List<EquipmentTemplateDefinition> templates = BuildTemplates(presetCatalog, dataCatalog);

			EquipmentTemplateLibrary templateLibrary = LoadOrCreate<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
			templateLibrary.SetTemplates(templates);
			EditorUtility.SetDirty(templateLibrary);

			var availableSlots = new List<InventorySlotRuntimeData>();
			availableCatalog.BuildSlotList(availableSlots);

			AvailableEquipmentLibrary availableLibrary = LoadOrCreate<AvailableEquipmentLibrary>(c_AvailableLibraryPath);
			availableLibrary.SetItems(availableSlots);
			AppendExtraAvailableItems(availableLibrary);
			EditorUtility.SetDirty(availableLibrary);

			AssetDatabase.SaveAssets();
			AssetDatabase.Refresh();

			Debug.Log(
				$"EquipmentTemplateMigration: migrated {templates.Count} templates and {availableLibrary.Count} available equipment entries.");

			ValidateParity(presetCatalog, templates);
		}
		finally
		{
			if (openedScene && scene.IsValid())
				EditorSceneManager.CloseScene(scene, true);
		}
	}
	#endregion

	#region Build
	public static void AppendExtraAvailableItems(AvailableEquipmentLibrary _library)
	{
		if (_library == null)
			return;

		var slots = new List<InventorySlotRuntimeData>();
		_library.BuildSlotList(slots);
		var seen = new HashSet<ItemDefinition>();
		for (int i = 0; i < slots.Count; i++)
		{
			if (slots[i].Definition != null)
				seen.Add(slots[i].Definition);
		}

		for (int i = 0; i < c_ExtraAvailableItemPaths.Length; i++)
		{
			ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_ExtraAvailableItemPaths[i]);
			if (item == null)
			{
				Debug.LogWarning($"EquipmentTemplateMigration: extra available item '{c_ExtraAvailableItemPaths[i]}' was not found.");
				continue;
			}

			if (seen.Add(item))
				slots.Add(InventorySlotRuntimeData.FromDefinition(item));
		}

		_library.SetItems(slots);
		EditorUtility.SetDirty(_library);
	}

	private static List<EquipmentTemplateDefinition> BuildTemplates(
		MissionPrepEquipmentPresetCatalog _presetCatalog,
		GameDataCatalog _dataCatalog)
	{
		var templates = new List<EquipmentTemplateDefinition>(_presetCatalog.PresetCount);
		var usedTemplateIds = new HashSet<string>(StringComparer.Ordinal);
		var usedEntryIds = new HashSet<string>(StringComparer.Ordinal);

		for (int i = 0; i < _presetCatalog.PresetCount; i++)
		{
			MissionPrepEquipmentPresetCatalog.PresetEntry preset = _presetCatalog.GetPresetEntry(i);
			if (preset == null)
			{
				Debug.LogWarning($"EquipmentTemplateMigration: preset {i} is null.");
				continue;
			}

			var snapshot = new MissionPrepPresetSnapshot();
			_presetCatalog.ApplyDefaultLoadoutToSnapshot(i, snapshot);

			string templateId = ProfileStableIdUtility.MakeUnique(
				"builtin." + ProfileStableIdUtility.Slug(preset.DisplayName),
				preset.DisplayName,
				usedTemplateIds);

			EquipmentTemplateItemEntry mainHand = BuildEntry(
				templateId + ".main", snapshot.MainHandEquipment, _dataCatalog, usedEntryIds);
			EquipmentTemplateItemEntry head = BuildEntry(
				templateId + ".head", snapshot.HeadEquipment, _dataCatalog, usedEntryIds);
			EquipmentTemplateItemEntry back = BuildEntry(
				templateId + ".back", snapshot.BackEquipment, _dataCatalog, usedEntryIds);

			var bag = new List<EquipmentTemplateItemEntry>(snapshot.BagCount);
			var bagOccurrences = new Dictionary<string, int>(StringComparer.Ordinal);
			for (int bagIndex = 0; bagIndex < snapshot.BagCount; bagIndex++)
			{
				InventorySlotRuntimeData bagSlot = snapshot.BagItems[bagIndex];
				if (bagSlot.IsEmpty)
					continue;

				string itemId = ResolveItemId(bagSlot.Definition, _dataCatalog);
				bagOccurrences.TryGetValue(itemId, out int occurrence);
				occurrence++;
				bagOccurrences[itemId] = occurrence;

				string entryId = ProfileStableIdUtility.MakeUnique(
					templateId + ".bag." + itemId + "." + occurrence,
					templateId + ".bag",
					usedEntryIds);

				bag.Add(new EquipmentTemplateItemEntry(
					entryId,
					bagSlot.Definition,
					TemplateItemState.Capture(bagSlot)));
			}

			templates.Add(new EquipmentTemplateDefinition(
				templateId,
				preset.DisplayName,
				preset.DisplayName,
				true,
				snapshot.ArmorVisualIndex,
				snapshot.CamouflageIndex,
				mainHand,
				head,
				back,
				bag));
		}

		return templates;
	}

	private static EquipmentTemplateItemEntry BuildEntry(
		string _prefix,
		InventorySlotRuntimeData _slot,
		GameDataCatalog _dataCatalog,
		HashSet<string> _usedEntryIds)
	{
		if (_slot.IsEmpty)
			return null;

		string itemId = ResolveItemId(_slot.Definition, _dataCatalog);
		string entryId = ProfileStableIdUtility.MakeUnique(
			_prefix + "." + itemId,
			_prefix,
			_usedEntryIds);

		return new EquipmentTemplateItemEntry(
			entryId,
			_slot.Definition,
			TemplateItemState.Capture(_slot));
	}

	private static string ResolveItemId(ItemDefinition _item, GameDataCatalog _dataCatalog)
	{
		if (_dataCatalog != null && _dataCatalog.TryGetItemId(_item, out string id))
			return id;

		return _item != null
			? "item." + ProfileStableIdUtility.Slug(_item.name)
			: "item.missing";
	}
	#endregion

	#region Validation
	private static void ValidateParity(
		MissionPrepEquipmentPresetCatalog _presetCatalog,
		List<EquipmentTemplateDefinition> _templates)
	{
		int mismatches = 0;
		int compared = 0;

		for (int i = 0; i < _presetCatalog.PresetCount && i < _templates.Count; i++)
		{
			MissionPrepEquipmentPresetCatalog.PresetEntry preset = _presetCatalog.GetPresetEntry(i);
			EquipmentTemplateDefinition template = _templates[i];
			if (preset == null || template == null)
				continue;

			var source = new MissionPrepPresetSnapshot();
			_presetCatalog.ApplyDefaultLoadoutToSnapshot(i, source);

			if (template.ArmorVisualIndex != source.ArmorVisualIndex ||
			    template.CamouflageIndex != source.CamouflageIndex)
			{
				Debug.LogError($"EquipmentTemplateMigration parity: '{preset.DisplayName}' armor/camouflage mismatch.");
				mismatches++;
			}

			bool mainHandMatches = SlotsMatch(template.MainHand, source.MainHandEquipment);
			bool headMatches = SlotsMatch(template.Head, source.HeadEquipment);
			bool backMatches = SlotsMatch(template.Back, source.BackEquipment);
			bool bagMatches = BagSlotsMatch(template, source);

			if (!mainHandMatches || !headMatches || !backMatches || !bagMatches)
			{
				Debug.LogError(
					$"EquipmentTemplateMigration parity: '{preset.DisplayName}' loadout mismatch. " +
					$"main={mainHandMatches}, head={headMatches}, back={backMatches}, bag={bagMatches}, " +
					$"templateBag={template.BagCount}, sourceBag={source.BagCount}, " +
					$"templateMain={Describe(template.MainHand)}, sourceMain={Describe(source.MainHandEquipment)}, " +
					$"templateHead={Describe(template.Head)}, sourceHead={Describe(source.HeadEquipment)}, " +
					$"templateBack={Describe(template.Back)}, sourceBack={Describe(source.BackEquipment)}.");
				mismatches++;
			}

			compared++;
		}

		if (mismatches == 0)
			Debug.Log($"EquipmentTemplateMigration parity passed for {compared} templates.");
		else
			Debug.LogError($"EquipmentTemplateMigration parity failed: {mismatches} mismatch(es).");
	}

	private static string Describe(EquipmentTemplateItemEntry _entry)
	{
		if (_entry == null)
			return "null";

		return _entry.IsEmpty ? "empty" : Describe(_entry.CreateSlot());
	}

	private static string Describe(InventorySlotRuntimeData _slot)
	{
		if (_slot.IsEmpty)
			return "empty";

		string definition = _slot.Definition != null ? _slot.Definition.name : "null";
		if (_slot.InstanceState == null)
			return definition + ":noState";

		WeaponRuntimeState weapon = _slot.InstanceState.WeaponState;
		MagazineRuntimeState magazine = _slot.InstanceState.MagazineState;
		if (weapon != null)
		{
			string weaponDefinition = weapon.WeaponDefinition != null ? weapon.WeaponDefinition.name : "null";
			string chamberAmmo = weapon.ChamberedAmmoDefinition != null ? weapon.ChamberedAmmoDefinition.name : "null";
			return $"{definition}:weapon(def={weaponDefinition},ammo={weapon.CurrentAmmoCount},chamber={weapon.HasRoundInChamber}/{chamberAmmo}," +
			       $"fire={weapon.SelectedFireMode},wear={weapon.Wear01:F3},foul={weapon.Fouling01:F3},broken={weapon.IsTerminallyBroken}," +
			       $"magDef={weapon.CurrentMagazine?.Definition?.name ?? "null"},magAmmo={weapon.CurrentMagazine?.CurrentAmmoCount ?? -1}," +
			       $"magLoaded={weapon.CurrentMagazine?.LoadedAmmoDefinition?.name ?? "null"}," +
			       $"sec={weapon.CurrentSecondaryMagazine != null},att={weapon.EquippedAttachments?.Length ?? 0}/{weapon.EquippedAttachmentItems?.Length ?? 0})";
		}

		if (magazine != null)
			return $"{definition}:mag({magazine.CurrentAmmoCount})";

		bool hasAmmo = _slot.InstanceState.AmmoContainerState != null;
		bool hasMedkit = _slot.InstanceState.MedkitState != null;
		bool hasRocket = _slot.InstanceState.RocketLauncherState != null;
		return $"{definition}:state(ammo={hasAmmo},medkit={hasMedkit},rocket={hasRocket})";
	}

	private static bool BagSlotsMatch(
		EquipmentTemplateDefinition _template,
		MissionPrepPresetSnapshot _source)
	{
		if (_template.BagCount != _source.BagCount)
			return false;

		for (int i = 0; i < _template.BagCount; i++)
		{
			if (!SlotsMatch(_template.BagItems[i], _source.BagItems[i]))
				return false;
		}

		return true;
	}

	private static bool SlotsMatch(
		EquipmentTemplateItemEntry _templateEntry,
		InventorySlotRuntimeData _source)
	{
		if (_templateEntry == null || _templateEntry.IsEmpty)
			return _source.IsEmpty;

		InventorySlotRuntimeData slot = _templateEntry.CreateSlot();
		if (slot.Definition != _source.Definition)
			return false;

		if (slot.InstanceState == null || _source.InstanceState == null)
			return slot.InstanceState == _source.InstanceState;

		return WeaponStatesMatch(slot.InstanceState.WeaponState, _source.InstanceState.WeaponState) &&
		       MagazineStatesMatch(slot.InstanceState.MagazineState, _source.InstanceState.MagazineState) &&
		       AmmoStatesMatch(slot.InstanceState.AmmoContainerState, _source.InstanceState.AmmoContainerState) &&
		       MedkitStatesMatch(slot.InstanceState.MedkitState, _source.InstanceState.MedkitState) &&
		       RocketStatesMatch(slot.InstanceState.RocketLauncherState, _source.InstanceState.RocketLauncherState);
	}

	private static bool WeaponStatesMatch(WeaponRuntimeState _a, WeaponRuntimeState _b)
	{
		if (_a == null || _b == null)
			return _a == _b;

		if (_a.WeaponDefinition != _b.WeaponDefinition ||
		    _a.SelectedFireMode != _b.SelectedFireMode ||
		    _a.CurrentAmmoCount != _b.CurrentAmmoCount ||
		    _a.HasRoundInChamber != _b.HasRoundInChamber ||
		    _a.ChamberedAmmoDefinition != _b.ChamberedAmmoDefinition ||
		    _a.IsTerminallyBroken != _b.IsTerminallyBroken ||
		    !Mathf.Approximately(_a.Wear01, _b.Wear01) ||
		    !Mathf.Approximately(_a.Fouling01, _b.Fouling01))
			return false;

		if (!AttachmentsMatch(_a.EquippedAttachments, _b.EquippedAttachments) ||
		    !AttachmentsMatch(_a.EquippedAttachmentItems, _b.EquippedAttachmentItems))
			return false;

		return MagazineStatesMatch(_a.CurrentMagazine, _b.CurrentMagazine) &&
		       MagazineStatesMatch(_a.CurrentSecondaryMagazine, _b.CurrentSecondaryMagazine);
	}

	private static bool MagazineStatesMatch(MagazineRuntimeState _a, MagazineRuntimeState _b)
	{
		if (_a == null || _b == null)
			return _a == _b;

		return _a.Definition == _b.Definition &&
		       _a.LoadedAmmoDefinition == _b.LoadedAmmoDefinition &&
		       _a.CurrentAmmoCount == _b.CurrentAmmoCount;
	}

	private static bool AmmoStatesMatch(AmmoContainerRuntimeState _a, AmmoContainerRuntimeState _b)
	{
		if (_a == null || _b == null)
			return _a == _b;

		return _a.AmmoDefinition == _b.AmmoDefinition &&
		       _a.CurrentAmmoCount == _b.CurrentAmmoCount;
	}

	private static bool MedkitStatesMatch(MedkitRuntimeState _a, MedkitRuntimeState _b)
	{
		if (_a == null || _b == null)
			return _a == _b;

		return _a.Definition == _b.Definition &&
		       _a.CurrentResourcePoints == _b.CurrentResourcePoints;
	}

	private static bool RocketStatesMatch(RocketLauncherRuntimeState _a, RocketLauncherRuntimeState _b)
	{
		if (_a == null || _b == null)
			return _a == _b;

		return _a.IsLoaded == _b.IsLoaded &&
		       _a.LoadedRocketDefinition == _b.LoadedRocketDefinition;
	}

	private static bool AttachmentsMatch<T>(T[] _a, T[] _b) where T : UnityEngine.Object
	{
		int countA = _a?.Length ?? 0;
		int countB = _b?.Length ?? 0;
		if (countA != countB)
			return false;

		for (int i = 0; i < countA; i++)
		{
			if (_a[i] != _b[i])
				return false;
		}

		return true;
	}
	#endregion

	#region Private Methods
	private static T FindInScene<T>(Scene _scene) where T : Component
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			T component = roots[i].GetComponentInChildren<T>(true);
			if (component != null)
				return component;
		}

		return null;
	}

	private static T LoadOrCreate<T>(string _path) where T : ScriptableObject
	{
		T asset = AssetDatabase.LoadAssetAtPath<T>(_path);
		if (asset != null)
			return asset;

		asset = ScriptableObject.CreateInstance<T>();
		AssetDatabase.CreateAsset(asset, _path);
		return asset;
	}

	private static void EnsureFolder(string _folder)
	{
		if (AssetDatabase.IsValidFolder(_folder))
			return;

		string parent = System.IO.Path.GetDirectoryName(_folder)?.Replace('\\', '/');
		string leaf = System.IO.Path.GetFileName(_folder);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);

		AssetDatabase.CreateFolder(parent, leaf);
	}
	#endregion
}
#endif
