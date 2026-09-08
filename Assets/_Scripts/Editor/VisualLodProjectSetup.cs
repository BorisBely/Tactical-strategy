#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Включает Unity Mesh LOD на крупных мешах и вешает <see cref="UnitVisualLod"/> на префаб юнита.
/// </summary>
public static class VisualLodProjectSetup
{
	#region Constants
	private const string c_CharactersFbx = "Assets/PolygonMilitary/Models/Characters.fbx";
	private const string c_UnitPrefab = "Assets/Prefabs/Characters/Unit.prefab";
	private const string c_PolicyFolder = "Assets/GameData/VisualLod";
	private const string c_HairFolder = "Assets/Prefabs/Characters/HeadDecorations";
	private const string c_Backpack1 = "Assets/Prefabs/Equipment/Backpacks/Equipped/Equipped_Backpack_1.prefab";
	private const string c_WeaponsFolder = "Assets/Prefabs/Weapons";
	private const int c_MeshLodTriangleThreshold = 256;
	#endregion

	#region Menu
	[MenuItem("Polygone/Visual Lod/Enable Character Mesh LOD")]
	public static void EnableCharacterMeshLod()
	{
		int enabled = 0;
		int already = 0;
		int skipped = 0;

		if (TryEnableImporter(c_CharactersFbx, out bool wasAlready))
		{
			if (wasAlready)
				already++;
			else
				enabled++;
		}
		else
			skipped++;

		HashSet<string> extraPaths = CollectLargeMeshImporterPaths();
		foreach (string path in extraPaths)
		{
			if (string.IsNullOrEmpty(path) || path == c_CharactersFbx)
				continue;

			if (TryEnableImporter(path, out wasAlready))
			{
				if (wasAlready)
					already++;
				else
					enabled++;
			}
			else
				skipped++;
		}

		AssetDatabase.SaveAssets();
		Debug.Log(
			$"[VisualLodProjectSetup] Mesh LOD import: enabled={enabled}, already={already}, skipped={skipped}.");
	}

	[MenuItem("Polygone/Visual Lod/Setup Policy And Unit Prefab")]
	public static void SetupPolicyAndUnitPrefab()
	{
		VisualLodPolicy policy = LoadOrCreatePolicy();
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefab);
		if (prefab == null)
		{
			Debug.LogError($"[VisualLodProjectSetup] Unit prefab not found: {c_UnitPrefab}");
			return;
		}

		GameObject contents = PrefabUtility.LoadPrefabContents(c_UnitPrefab);
		try
		{
			if (!contents.TryGetComponent(out UnitVisualLod visualLod))
				visualLod = contents.AddComponent<UnitVisualLod>();

			SerializedObject so = new SerializedObject(visualLod);
			so.FindProperty("m_Policy").objectReferenceValue = policy;
			if (contents.TryGetComponent(out UnitCharacterBodyDecorations body))
				so.FindProperty("m_BodyDecorations").objectReferenceValue = body;
			if (contents.TryGetComponent(out UnitInventoryBodyDecorations inventory))
				so.FindProperty("m_InventoryDecorations").objectReferenceValue = inventory;
			if (contents.TryGetComponent(out UnitCharacterHeadAppearance head))
				so.FindProperty("m_HeadAppearance").objectReferenceValue = head;
			if (contents.TryGetComponent(out UnitBackWeaponHolsterVisuals holster))
				so.FindProperty("m_Holster").objectReferenceValue = holster;
			if (contents.TryGetComponent(out UnitBodyMeshSelector bodyMesh))
				so.FindProperty("m_BodyMeshSelector").objectReferenceValue = bodyMesh;
			if (contents.TryGetComponent(out UnitEquipment equipment))
				so.FindProperty("m_Equipment").objectReferenceValue = equipment;
			if (contents.TryGetComponent(out UnitMagazineLoadingController magLoad))
				so.FindProperty("m_MagazineLoading").objectReferenceValue = magLoad;
			if (contents.TryGetComponent(out UnitWeaponReloadController reload))
				so.FindProperty("m_WeaponReload").objectReferenceValue = reload;
			if (contents.TryGetComponent(out UnitStabilizeOtherController stabilizeOther))
				so.FindProperty("m_StabilizeOther").objectReferenceValue = stabilizeOther;
			if (contents.TryGetComponent(out UnitSelfStabilizationController selfStab))
				so.FindProperty("m_SelfStabilization").objectReferenceValue = selfStab;
			if (contents.TryGetComponent(out UnitRocketLauncherOrderController rocket))
				so.FindProperty("m_RocketLauncherOrder").objectReferenceValue = rocket;
			so.ApplyModifiedPropertiesWithoutUndo();

			PrefabUtility.SaveAsPrefabAsset(contents, c_UnitPrefab);
		}
		finally
		{
			PrefabUtility.UnloadPrefabContents(contents);
		}

		AssetDatabase.SaveAssets();
		Debug.Log($"[VisualLodProjectSetup] Policy '{policy.name}' assigned on Unit.prefab.");
	}
	#endregion

	#region Private Methods
	private static VisualLodPolicy LoadOrCreatePolicy()
	{
		VisualLodPolicy existing = AssetDatabase.LoadAssetAtPath<VisualLodPolicy>(VisualLodPolicy.AssetPath);
		if (existing != null)
			return existing;

		if (!AssetDatabase.IsValidFolder(c_PolicyFolder))
		{
			if (!AssetDatabase.IsValidFolder("Assets/GameData"))
				AssetDatabase.CreateFolder("Assets", "GameData");
			AssetDatabase.CreateFolder("Assets/GameData", "VisualLod");
		}

		VisualLodPolicy created = ScriptableObject.CreateInstance<VisualLodPolicy>();
		AssetDatabase.CreateAsset(created, VisualLodPolicy.AssetPath);
		AssetDatabase.SaveAssets();
		return created;
	}

	private static bool TryEnableImporter(string _assetPath, out bool _alreadyEnabled)
	{
		_alreadyEnabled = false;
		ModelImporter importer = AssetImporter.GetAtPath(_assetPath) as ModelImporter;
		if (importer == null)
			return false;

		if (importer.generateMeshLods)
		{
			_alreadyEnabled = true;
			return true;
		}

		importer.generateMeshLods = true;
		importer.maximumMeshLod = -1;
		importer.SaveAndReimport();
		return true;
	}

	private static HashSet<string> CollectLargeMeshImporterPaths()
	{
		var paths = new HashSet<string>();
		AddPrefabMeshPaths(c_Backpack1, paths);

		string[] hairGuids = AssetDatabase.FindAssets("t:Prefab Head_Hair_", new[] { c_HairFolder });
		for (int i = 0; i < hairGuids.Length; i++)
			AddPrefabMeshPaths(AssetDatabase.GUIDToAssetPath(hairGuids[i]), paths);

		string[] weaponGuids = AssetDatabase.FindAssets("t:Prefab Equipped_", new[] { c_WeaponsFolder });
		for (int i = 0; i < weaponGuids.Length; i++)
			AddPrefabMeshPaths(AssetDatabase.GUIDToAssetPath(weaponGuids[i]), paths);

		return paths;
	}

	private static void AddPrefabMeshPaths(string _prefabPath, HashSet<string> _paths)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(_prefabPath);
		if (prefab == null)
			return;

		Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < renderers.Length; i++)
		{
			Mesh mesh = null;
			MeshFilter filter = renderers[i].GetComponent<MeshFilter>();
			if (filter != null)
				mesh = filter.sharedMesh;

			SkinnedMeshRenderer skinned = renderers[i] as SkinnedMeshRenderer;
			if (skinned != null)
				mesh = skinned.sharedMesh;

			if (mesh == null || mesh.triangles.Length / 3 < c_MeshLodTriangleThreshold)
				continue;

			string meshPath = AssetDatabase.GetAssetPath(mesh);
			if (!string.IsNullOrEmpty(meshPath))
				_paths.Add(meshPath);
		}
	}
	#endregion
}
#endif
