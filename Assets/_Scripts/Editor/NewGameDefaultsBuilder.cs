#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NewGameDefaultsBuilder
{
	#region Constants
	private const string c_ProfileFolder = "Assets/GameData/Profile";
	private const string c_DefaultsPath = c_ProfileFolder + "/NewGameDefaults.asset";
	private const string c_TemplateLibraryPath = c_ProfileFolder + "/EquipmentTemplateLibrary.asset";
	private const string c_AvailableLibraryPath = c_ProfileFolder + "/AvailableEquipmentLibrary.asset";
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const string c_VehiclePrefabPath = "Assets/Prefabs/Vehicles/Light_Armored_Car.prefab";
	private const string c_DefaultRankPath = "Assets/GameData/Combat/Ranks/Rank_Soldier.asset";
	private const string c_VehicleArchetypeId = "light_armored_car";
	private const int c_StartingVehicleCount = 3;
	#endregion

	#region Menu
	[MenuItem("Polygone/Profile/Rebuild New Game Defaults", priority = 43)]
	public static void Rebuild()
	{
		EnsureFolder(c_ProfileFolder);

		EquipmentTemplateLibrary templates =
			AssetDatabase.LoadAssetAtPath<EquipmentTemplateLibrary>(c_TemplateLibraryPath);
		AvailableEquipmentLibrary available =
			AssetDatabase.LoadAssetAtPath<AvailableEquipmentLibrary>(c_AvailableLibraryPath);
		GameObject unitPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		GameObject vehiclePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_VehiclePrefabPath);
		UnitCombatRankDefinition defaultRank =
			AssetDatabase.LoadAssetAtPath<UnitCombatRankDefinition>(c_DefaultRankPath);

		if (templates == null || available == null)
		{
			Debug.LogError("NewGameDefaultsBuilder: template or available equipment library is missing.");
			return;
		}

		if (unitPrefab == null || vehiclePrefab == null || defaultRank == null)
		{
			Debug.LogError("NewGameDefaultsBuilder: unit prefab, vehicle prefab or default rank is missing.");
			return;
		}

		var units = new List<NewGameDefaults.UnitEntry>(templates.Count);
		for (int i = 0; i < templates.Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = templates.Templates[i];
			if (template == null || string.IsNullOrWhiteSpace(template.TemplateId))
				continue;

			units.Add(new NewGameDefaults.UnitEntry(
				template.DisplayName,
				template.TemplateId,
				defaultRank,
				0,
				1));
		}

		var vehicles = new List<NewGameDefaults.VehicleEntry>(c_StartingVehicleCount);
		for (int i = 0; i < c_StartingVehicleCount; i++)
		{
			vehicles.Add(new NewGameDefaults.VehicleEntry(
				c_VehicleArchetypeId,
				vehiclePrefab,
				500f));
		}

		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		if (defaults == null)
		{
			defaults = ScriptableObject.CreateInstance<NewGameDefaults>();
			AssetDatabase.CreateAsset(defaults, c_DefaultsPath);
		}

		defaults.EditorConfigure(
			"Default Campaign",
			unitPrefab,
			vehiclePrefab,
			templates,
			available,
			defaultRank,
			units,
			vehicles);

		EditorUtility.SetDirty(defaults);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();

		Debug.Log($"NewGameDefaults rebuilt: units={units.Count}, vehicles={vehicles.Count}.");
	}
	#endregion

	#region Private Methods
	private static void EnsureFolder(string _folder)
	{
		if (AssetDatabase.IsValidFolder(_folder))
			return;

		string parent = Path.GetDirectoryName(_folder)?.Replace('\\', '/');
		string leaf = Path.GetFileName(_folder);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);

		AssetDatabase.CreateFolder(parent, leaf);
	}
	#endregion
}
#endif
