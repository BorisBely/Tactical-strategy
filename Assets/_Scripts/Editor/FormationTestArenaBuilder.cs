using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class FormationTestArenaBuilder
{
	private const string c_SourceScenePath = "Assets/Scenes/Tests/TestArena.unity";
	private const string c_TargetScenePath = "Assets/Scenes/Tests/FormationTestArena.unity";
	private const string c_NavMeshAssetPath = "Assets/Scenes/Tests/NavMesh-FormationTestArena.asset";

	[MenuItem("Tools/Tests/Build Formation Test Arena")]
	public static void BuildForBatch()
	{
		if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(c_SourceScenePath))
		{
			Debug.LogError($"[FormationTestArena] Source scene not found: {c_SourceScenePath}");
			EditorApplication.Exit(1);
			return;
		}

		AssetDatabase.DeleteAsset(c_TargetScenePath);
		AssetDatabase.DeleteAsset(c_NavMeshAssetPath);
		if (!AssetDatabase.CopyAsset(c_SourceScenePath, c_TargetScenePath))
		{
			Debug.LogError($"[FormationTestArena] Failed to copy scene to {c_TargetScenePath}");
			EditorApplication.Exit(1);
			return;
		}

		AssetDatabase.Refresh();
		EnsureBuildSettingsScene();
		Scene scene = EditorSceneManager.OpenScene(c_TargetScenePath, OpenSceneMode.Single);
		BuildObstacles();
		RebuildNavMesh();
		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();

		Debug.Log("[FormationTestArena] Scene, obstacles and NavMesh rebuilt.");
		EditorApplication.Exit(0);
	}

	private static void EnsureBuildSettingsScene()
	{
		var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
		for (int i = 0; i < scenes.Count; i++)
		{
			if (scenes[i].path == c_TargetScenePath)
				return;
		}

		scenes.Add(new EditorBuildSettingsScene(c_TargetScenePath, true));
		EditorBuildSettings.scenes = scenes.ToArray();
	}

	private static void BuildObstacles()
	{
		var root = new GameObject("FormationObstacles");
		CreateBox(root.transform, "Wall_Target", new Vector3(20f, 1.5f, 2f), new Vector3(6f, 3f, 1f));
		CreateBox(root.transform, "Wall_Corner_V", new Vector3(18f, 1.5f, -8f), new Vector3(1f, 3f, 8f));
		CreateBox(root.transform, "Wall_Corner_H", new Vector3(21f, 1.5f, -4f), new Vector3(6f, 3f, 1f));
		CreateBox(root.transform, "Wall_Corridor_Left", new Vector3(18f, 1.5f, 14f), new Vector3(1f, 3f, 10f));
		CreateBox(root.transform, "Wall_Corridor_Right", new Vector3(22f, 1.5f, 14f), new Vector3(1f, 3f, 10f));
	}

	private static void CreateBox(Transform _parent, string _name, Vector3 _position, Vector3 _scale)
	{
		GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
		box.name = _name;
		box.transform.SetParent(_parent, false);
		box.transform.position = _position;
		box.transform.localScale = _scale;
	}

	private static void RebuildNavMesh()
	{
		NavMeshSurface surface = null;
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			NavMeshSurface candidate = roots[i].GetComponentInChildren<NavMeshSurface>(true);
			if (candidate != null)
			{
				surface = candidate;
				break;
			}
		}

		if (surface == null)
		{
			Debug.LogError("[FormationTestArena] NavMeshSurface not found in scene.");
			EditorApplication.Exit(1);
			return;
		}

		surface.BuildNavMesh();
		NavMeshData data = surface.navMeshData;
		if (data == null)
		{
			Debug.LogError("[FormationTestArena] NavMeshSurface produced no NavMeshData.");
			EditorApplication.Exit(1);
			return;
		}

		AssetDatabase.DeleteAsset(c_NavMeshAssetPath);
		AssetDatabase.CreateAsset(data, c_NavMeshAssetPath);
		surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath);
		EditorUtility.SetDirty(surface);
	}
}
