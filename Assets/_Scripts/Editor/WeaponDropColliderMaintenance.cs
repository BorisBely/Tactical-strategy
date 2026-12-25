#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Обслуживание коллайдеров лут-префабов оружия: коллайдер подгоняется под видимую модель.
/// </summary>
public static class WeaponDropColliderMaintenance
{
	#region Constants
	private const string c_InventoryRoot = "Assets/GameData/Inventory";
	#endregion

	#region Menu
	[MenuItem("Tools/Polygone/Prefabs/Fit Weapon Drop Colliders")]
	public static void FitAllWeaponDropPrefabs()
	{
		List<string> paths = CollectWeaponDropPrefabPaths();
		int updated = 0;
		int alreadyFitted = 0;
		int skipped = 0;

		for (int i = 0; i < paths.Count; i++)
		{
			string path = paths[i];
			GameObject root = PrefabUtility.LoadPrefabContents(path);
			if (root == null)
			{
				skipped++;
				Debug.LogWarning("[WeaponDropColliderMaintenance] Failed to load prefab: " + path);
				continue;
			}

			try
			{
				if (!WeaponVisualBoundsUtility.TryGetVisibleLocalBounds(root, out _))
				{
					skipped++;
					Debug.LogWarning("[WeaponDropColliderMaintenance] No visible geometry; skipped: " + path);
					continue;
				}

				if (WeaponVisualBoundsUtility.IsColliderFitted(root))
				{
					alreadyFitted++;
					continue;
				}

				BoxCollider previous = root.GetComponent<BoxCollider>();
				string before = previous != null
					? $"center={previous.center} size={previous.size}"
					: "no root BoxCollider";

				if (!WeaponVisualBoundsUtility.FitBoxCollider(root, WeaponVisualBoundsUtility.DefaultColliderPadding))
				{
					skipped++;
					continue;
				}

				BoxCollider fitted = root.GetComponent<BoxCollider>();
				PrefabUtility.SaveAsPrefabAsset(root, path);
				updated++;
				Debug.Log($"[WeaponDropColliderMaintenance] {path}: {before} -> center={fitted.center} size={fitted.size}");
			}
			finally
			{
				PrefabUtility.UnloadPrefabContents(root);
			}
		}

		AssetDatabase.SaveAssets();
		Debug.Log($"[WeaponDropColliderMaintenance] Done. Weapon drop prefabs={paths.Count}, updated={updated}, alreadyFitted={alreadyFitted}, skipped={skipped}.");
	}
	#endregion

	#region Private Methods
	private static List<string> CollectWeaponDropPrefabPaths()
	{
		var paths = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] guids = AssetDatabase.FindAssets("t:ItemDefinition", new[] { c_InventoryRoot });

		for (int i = 0; i < guids.Length; i++)
		{
			string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
			ItemDefinition item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(assetPath);
			if (item == null || !IsWeaponItem(item) || item.DropWorldPrefab == null)
				continue;

			string prefabPath = AssetDatabase.GetAssetPath(item.DropWorldPrefab);
			if (string.IsNullOrEmpty(prefabPath) || !seen.Add(prefabPath))
				continue;

			paths.Add(prefabPath);
		}

		paths.Sort(StringComparer.OrdinalIgnoreCase);
		return paths;
	}

	private static bool IsWeaponItem(ItemDefinition _item)
	{
		return _item.WeaponDefinition != null || _item.IsRocketLauncher || _item.IsTurretWeapon;
	}

	#endregion
}
#endif
