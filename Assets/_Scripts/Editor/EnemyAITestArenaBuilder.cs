using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class EnemyAITestArenaBuilder
{
	private const string c_SourceScenePath = "Assets/Scenes/CombatArena.unity";
	private const string c_TargetScenePath = "Assets/Scenes/Tests/EnemyAITestArena.unity";
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const string c_VehiclePrefabPath = "Assets/Prefabs/Vehicles/Light_Armored_Car.prefab";
	private const string c_RpgLauncherPath = "Assets/GameData/Inventory/RocketLaunchers/Item_Weapon_Rpg7.asset";
	private const string c_RpgRocketPath = "Assets/GameData/Inventory/RocketLaunchers/Item_Ammo_RpgRocket.asset";
	private const string c_DisposablePath = "Assets/GameData/Inventory/RocketLaunchers/Item_Weapon_DisposableRocketLauncher.asset";

	[MenuItem("Tools/Tests/Build Enemy AI Test Arena")]
	public static void BuildForBatch()
	{
		if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(c_SourceScenePath))
		{
			Debug.LogError("[EnemyAITestArena] Source scene not found: " + c_SourceScenePath);
			return;
		}

		AssetDatabase.DeleteAsset(c_TargetScenePath);
		if (!AssetDatabase.CopyAsset(c_SourceScenePath, c_TargetScenePath))
		{
			Debug.LogError("[EnemyAITestArena] Failed to copy scene");
			return;
		}

		AssetDatabase.Refresh();
		Scene scene = EditorSceneManager.OpenScene(c_TargetScenePath, OpenSceneMode.Single);

		CombatTestArenaSpawner sourceSpawner = FindSpawner();
		CombatTestArenaWeaponKit[] enemyKits = CopyEnemyKits(sourceSpawner);
		ItemDefinition backpack = GetField<ItemDefinition>(sourceSpawner, "m_Backpack");
		ItemDefinition ifak = GetField<ItemDefinition>(sourceSpawner, "m_Ifak");
		ItemDefinition[] grenades = GetField<ItemDefinition[]>(sourceSpawner, "m_GrenadeTypes") ??
		                            new ItemDefinition[0];

		if (sourceSpawner != null)
			Object.DestroyImmediate(sourceSpawner);

		GameObject root = new GameObject("EnemyAITestArena");
		EnemyAITestArenaController controller = root.AddComponent<EnemyAITestArenaController>();
		SetField(controller, "m_UnitPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath));
		SetField(controller, "m_VehiclePrefab", AssetDatabase.LoadAssetAtPath<GameObject>(c_VehiclePrefabPath));
		SetField(controller, "m_EnemyKits", enemyKits);
		SetField(controller, "m_Backpack", backpack);
		SetField(controller, "m_Ifak", ifak);
		SetField(controller, "m_RpgLauncher", AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_RpgLauncherPath));
		SetField(controller, "m_RpgRocket", AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_RpgRocketPath));
		SetField(controller, "m_DisposableLauncher", AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_DisposablePath));

		ItemDefinition frag = FindGrenade(grenades, GrenadeType.Fragmentation);
		ItemDefinition smoke = FindGrenade(grenades, GrenadeType.Smoke);
		ItemDefinition flash = FindGrenade(grenades, GrenadeType.Flash);
		SetField(controller, "m_FragGrenade", frag);
		SetField(controller, "m_SmokeGrenade", smoke);
		SetField(controller, "m_FlashGrenade", flash);

		SetField(controller, "m_PlayerSpawnPoint", CreatePoint(root.transform, "PlayerTargetSpawn", new Vector3(0f, 0f, 60f)));
		SetField(controller, "m_EnemySpawnPoint", CreatePoint(root.transform, "EnemySpawn", new Vector3(0f, 0f, 90f)));
		SetField(controller, "m_PlayerVehicleSpawn", CreatePoint(root.transform, "PlayerVehicleSpawn", new Vector3(10f, 0f, 60f)));
		SetField(controller, "m_EnemyVehicleSpawn", CreatePoint(root.transform, "EnemyVehicleSpawn", new Vector3(10f, 0f, 90f)));

		BuildPalette(controller, enemyKits, grenades, frag, smoke, flash);
		AddCover(root.transform, "EnemyAITest_Cover_A", new Vector3(-6f, 1f, 75f), new Vector3(3f, 2f, 1f));
		AddCover(root.transform, "EnemyAITest_Cover_B", new Vector3(6f, 1f, 72f), new Vector3(1f, 2f, 3f));

		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene);
		EnsureBuildSettingsScene();
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		Debug.Log("[EnemyAITestArena] Scene built: " + c_TargetScenePath);
	}

	private static void EnsureBuildSettingsScene()
	{
		var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
		for (int i = 0; i < scenes.Count; i++)
			if (scenes[i].path == c_TargetScenePath)
				return;
		scenes.Add(new EditorBuildSettingsScene(c_TargetScenePath, true));
		EditorBuildSettings.scenes = scenes.ToArray();
	}

	private static CombatTestArenaSpawner FindSpawner()
	{
		return Object.FindAnyObjectByType<CombatTestArenaSpawner>();
	}

	private static CombatTestArenaWeaponKit[] CopyEnemyKits(CombatTestArenaSpawner _spawner)
	{
		if (_spawner == null)
			return new CombatTestArenaWeaponKit[0];

		var result = new List<CombatTestArenaWeaponKit>();
		AddKits(result, GetField<CombatTestArenaWeaponKit[]>(_spawner, "m_EnemyUniqueKits"));
		AddKits(result, GetField<CombatTestArenaWeaponKit[]>(_spawner, "m_EnemyFillKits"));
		return result.ToArray();
	}

	private static void AddKits(List<CombatTestArenaWeaponKit> _into, CombatTestArenaWeaponKit[] _source)
	{
		if (_source == null)
			return;
		for (int i = 0; i < _source.Length; i++)
			if (_source[i] != null && _source[i].IsValid)
				_into.Add(_source[i]);
	}

	private static ItemDefinition FindGrenade(ItemDefinition[] _grenades, GrenadeType _type)
	{
		if (_grenades == null)
			return null;
		for (int i = 0; i < _grenades.Length; i++)
			if (_grenades[i] != null && _grenades[i].IsGrenade && _grenades[i].GrenadeType == _type)
				return _grenades[i];
		return null;
	}

	private static Transform CreatePoint(Transform _parent, string _name, Vector3 _position)
	{
		GameObject point = new GameObject(_name);
		point.transform.SetParent(_parent, false);
		point.transform.position = _position;
		return point.transform;
	}

	private static void AddCover(Transform _parent, string _name, Vector3 _position, Vector3 _scale)
	{
		GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
		cover.name = _name;
		cover.transform.SetParent(_parent, false);
		cover.transform.position = _position;
		cover.transform.localScale = _scale;
	}

	private static void BuildPalette(
		EnemyAITestArenaController _controller,
		CombatTestArenaWeaponKit[] _kits,
		ItemDefinition[] _grenades,
		ItemDefinition _frag,
		ItemDefinition _smoke,
		ItemDefinition _flash)
	{
		var palette = new List<ItemDefinition>();
		if (_kits != null)
		{
			for (int i = 0; i < _kits.Length; i++)
			{
				if (_kits[i] == null)
					continue;
				AddUnique(palette, _kits[i].Weapon);
				AddUnique(palette, _kits[i].Magazine);
				AddUnique(palette, _kits[i].AmmoBox);
			}
		}

		AddUnique(palette, _frag);
		AddUnique(palette, _smoke);
		AddUnique(palette, _flash);
		AddUnique(palette, AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_RpgLauncherPath));
		AddUnique(palette, AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_RpgRocketPath));
		AddUnique(palette, AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_DisposablePath));
		SetField(_controller, "m_InventoryPalette", palette.ToArray());
	}

	private static void AddUnique(List<ItemDefinition> _into, ItemDefinition _item)
	{
		if (_item != null && !_into.Contains(_item))
			_into.Add(_item);
	}

	private static T GetField<T>(object _target, string _name) where T : class
	{
		if (_target == null)
			return null;
		FieldInfo field = _target.GetType().GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic);
		return field?.GetValue(_target) as T;
	}

	private static void SetField(object _target, string _name, object _value)
	{
		if (_target == null)
			return;
		FieldInfo field = _target.GetType().GetField(_name, BindingFlags.Instance | BindingFlags.NonPublic);
		field?.SetValue(_target, _value);
	}
}
