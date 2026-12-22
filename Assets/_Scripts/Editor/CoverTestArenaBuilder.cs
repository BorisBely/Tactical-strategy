#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/Tests/CoverTestArena.unity:
/// - primitive-only arena, cover pieces and isolated mission-prep staging platform;
/// - NavMesh + TacticalWorld cover zones baked from those primitives;
/// - copied SampleScene UI canvas with all windows (inventory I, mission prep/preset U);
/// - RTS selection manager, RTS fly camera, manual spawner and cover arena controller.
/// Does not copy any 3D models/environment from SampleScene.
/// </summary>
public static class CoverTestArenaBuilder
{
	#region Constants
	private const string c_TargetScenePath = "Assets/Scenes/Tests/CoverTestArena.unity";
	private const string c_SampleScenePath = "Assets/Scenes/SampleScene.unity";
	private const string c_CombatArenaPath = "Assets/Scenes/CombatArena.unity";
	private const string c_NavMeshAssetPath = "Assets/Scenes/Tests/NavMesh-CoverTestArena.asset";
	private const string c_WorldProfilePath = "Assets/_Data/Tactical/CombatArenaWorldProfile.asset";
	private const string c_MaterialFolder = "Assets/GameData/CoverArena";

	private const float c_ArenaHalfX = 30f;
	private const float c_ArenaHalfZ = 20f;
	private const float c_StagingZ = -800f;
	private const float c_StagingWidth = 80f;
	private const float c_StagingDepth = 40f;
	private const float c_PlayerSpawnZ = -14f;
	private const float c_EnemySpawnZ = 14f;
	private const float c_SpawnXStart = -13.5f;
	private const float c_SpawnXStep = 3f;
	private const float c_NeutralX = 24.5f;
	private const float c_NeutralZStart = -9f;
	private const float c_NeutralZStep = 2f;
	private const int c_PlayerSpawnCount = 10;
	private const int c_EnemySpawnCount = 10;
	private const int c_NeutralSpawnCount = 20;
	private const int c_GroundLayer = 6;
	#endregion

	#region Menu / Batch
	[MenuItem("Tools/Tests/Build Primitive Cover Test Arena")]
	public static void BuildFromMenu()
	{
		Build();
	}

	/// <summary>Batch: Unity -batchmode -quit -executeMethod CoverTestArenaBuilder.BuildForBatch</summary>
	public static void BuildForBatch()
	{
		Build();
	}
	#endregion

	#region Build
	public static void Build()
	{
		EnsureFolder("Assets/Scenes");
		EnsureFolder("Assets/Scenes/Tests");
		EnsureFolder("Assets/GameData");
		EnsureFolder(c_MaterialFolder);

		AssetDatabase.DeleteAsset(c_NavMeshAssetPath);

		Scene target = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		SceneManager.SetActiveScene(target);

		Material groundMat = EnsureMaterial("CoverArena_Ground", new Color(0.35f, 0.37f, 0.32f, 1f), false);
		Material wallMat = EnsureMaterial("CoverArena_Wall", new Color(0.55f, 0.52f, 0.47f, 1f), false);
		Material fenceMat = EnsureMaterial("CoverArena_Fence", new Color(0.45f, 0.32f, 0.2f, 1f), false);
		Material glassMat = EnsureMaterial("CoverArena_Glass", new Color(0.55f, 0.8f, 0.95f, 0.35f), true);

		GameObject arenaRoot = new GameObject("CoverTestArena");

		BuildGeometry(arenaRoot.transform, groundMat, wallMat, fenceMat, glassMat);
		BuildSpawnMarkers(arenaRoot.transform);

		GameObject systemsRoot = new GameObject("GameSystems");
		GameObject arenaControllerRoot = new GameObject("ArenaController");
		GameObject spawnedUnits = new GameObject("SpawnedUnits");
		spawnedUnits.transform.SetParent(arenaRoot.transform, false);

		// Source scenes are additive read-only donors: UI canvas, bindings, camera/selection settings, loadouts.
		Scene sample = EditorSceneManager.OpenScene(c_SampleScenePath, OpenSceneMode.Additive);
		Scene combat = EditorSceneManager.OpenScene(c_CombatArenaPath, OpenSceneMode.Additive);
		SceneManager.SetActiveScene(target);

		GameObject uiClone = CopySampleUiCanvas(sample, target);
		Camera camera = BuildCamera(sample);
		CombatTestArenaSpawner sourceSpawner = FindComponentInScene<CombatTestArenaSpawner>(combat);

		CombatTestArenaSpawner spawner = arenaRoot.AddComponent<CombatTestArenaSpawner>();
		if (sourceSpawner != null)
			CopyComponentValues(sourceSpawner, spawner);
		ConfigureSpawner(spawner, spawnedUnits.transform);

		ConfigureGameSystems(systemsRoot, sample, uiClone, camera);
		ConfigureArenaController(arenaControllerRoot, spawner, camera);

		// Close donor scenes before NavMesh/TacticalWorld bake so CollectObjects.All sees only the arena.
		if (combat.IsValid())
			EditorSceneManager.CloseScene(combat, true);
		if (sample.IsValid())
			EditorSceneManager.CloseScene(sample, true);
		SceneManager.SetActiveScene(target);

		BuildLighting();
		MissionPrepSquadSpawner missionSpawner = FindComponentInChildren<MissionPrepSquadSpawner>(uiClone);
		if (missionSpawner != null)
		{
			missionSpawner.transform.position = new Vector3(0f, 0f, c_StagingZ);
			missionSpawner.gameObject.name = "MissionSpawner";
		}
		Transform unitSpawner = FindDeep(uiClone.transform, "UnitSpawner");
		if (unitSpawner != null)
			unitSpawner.position = new Vector3(-10f, 0f, c_StagingZ);

		BuildNavMeshAndTacticalWorld(arenaRoot);

		EditorSceneManager.MarkSceneDirty(target);
		EditorSceneManager.SaveScene(target, c_TargetScenePath);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		EnsureBuildSettingsScene();
		Debug.Log("[CoverTestArena] scene built: " + c_TargetScenePath);
	}
	#endregion

	#region Geometry
	private static void BuildGeometry(Transform _root, Material _groundMat, Material _wallMat, Material _fenceMat, Material _glassMat)
	{
		GameObject geometry = new GameObject("CoverGeometry");
		geometry.transform.SetParent(_root, false);

		GameObject ground = CreateBox(geometry.transform, "Ground",
			new Vector3(0f, -0.1f, 0f), new Vector3(c_ArenaHalfX * 2f, 0.2f, c_ArenaHalfZ * 2f), _groundMat, c_GroundLayer);

		GameObject staging = CreateBox(geometry.transform, "StagingPlatform",
			new Vector3(0f, -0.1f, c_StagingZ), new Vector3(c_StagingWidth, 0.2f, c_StagingDepth), _groundMat, c_GroundLayer);

		// Perimeter keeps units inside the arena and creates boundary cover zones.
		float perimeterHeight = 3f;
		float perimeterThickness = 0.5f;
		CreateCoverCube(geometry.transform, "Perimeter_North", new Vector3(0f, perimeterHeight * 0.5f, c_ArenaHalfZ + perimeterThickness * 0.5f),
			new Vector3(c_ArenaHalfX * 2f + perimeterThickness * 2f, perimeterHeight, perimeterThickness), _wallMat, ArenaCoverPiece.Kind.Perimeter, perimeterHeight, c_ArenaHalfX * 2f, perimeterThickness);
		CreateCoverCube(geometry.transform, "Perimeter_South", new Vector3(0f, perimeterHeight * 0.5f, -c_ArenaHalfZ - perimeterThickness * 0.5f),
			new Vector3(c_ArenaHalfX * 2f + perimeterThickness * 2f, perimeterHeight, perimeterThickness), _wallMat, ArenaCoverPiece.Kind.Perimeter, perimeterHeight, c_ArenaHalfX * 2f, perimeterThickness);
		CreateCoverCube(geometry.transform, "Perimeter_East", new Vector3(c_ArenaHalfX + perimeterThickness * 0.5f, perimeterHeight * 0.5f, 0f),
			new Vector3(perimeterThickness, perimeterHeight, c_ArenaHalfZ * 2f), _wallMat, ArenaCoverPiece.Kind.Perimeter, perimeterHeight, c_ArenaHalfZ * 2f, perimeterThickness);
		CreateCoverCube(geometry.transform, "Perimeter_West", new Vector3(-c_ArenaHalfX - perimeterThickness * 0.5f, perimeterHeight * 0.5f, 0f),
			new Vector3(perimeterThickness, perimeterHeight, c_ArenaHalfZ * 2f), _wallMat, ArenaCoverPiece.Kind.Perimeter, perimeterHeight, c_ArenaHalfZ * 2f, perimeterThickness);

		// Tall wall modules (door + window) on the enemy side.
		CreateWallModule(geometry.transform, "Wall_Door", new Vector3(-10f, 0f, 10f), 0f, false, _wallMat, _glassMat);
		CreateWallModule(geometry.transform, "Wall_Window", new Vector3(10f, 0f, 10f), 0f, true, _wallMat, _glassMat);

		// Standing fences: fully hide standing, support standing overhead fire.
		CreateFence(geometry.transform, "Fence_Standing_W", new Vector3(-8f, 0f, 0f), 90f, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Standing_E", new Vector3(8f, 0f, 0f), 90f, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Standing_S", new Vector3(0f, 0f, -6f), 0f, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Standing_N", new Vector3(0f, 0f, 6f), 0f, ArenaCoverSpec.StandingFenceHeight, _fenceMat);

		// Low fences: crouch and standing can fire over them.
		CreateFence(geometry.transform, "Fence_Low_SW", new Vector3(-6f, 0f, -10f), 0f, ArenaCoverSpec.LowFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Low_SE", new Vector3(6f, 0f, -10f), 0f, ArenaCoverSpec.LowFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Low_NW", new Vector3(-14f, 0f, 5f), 0f, ArenaCoverSpec.LowFenceHeight, _fenceMat);
		CreateFence(geometry.transform, "Fence_Low_NE", new Vector3(14f, 0f, 5f), 0f, ArenaCoverSpec.LowFenceHeight, _fenceMat);

		// Tall corner pockets on both flanks.
		CreateCorner(geometry.transform, "Corner_W", new Vector3(-16f, 0f, -3f), 0f, _wallMat);
		CreateCorner(geometry.transform, "Corner_E", new Vector3(16f, 0f, 3f), 180f, _wallMat);

		if (ground == null || staging == null)
			throw new System.InvalidOperationException("[CoverTestArena] Failed to create ground primitives.");
	}

	private static void CreateWallModule(Transform _parent, string _name, Vector3 _position, float _yaw, bool _window, Material _wallMat, Material _glassMat)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(
			_window ? ArenaCoverPiece.Kind.WallWindow : ArenaCoverPiece.Kind.WallDoor,
			ArenaCoverSpec.TallWallHeight,
			ArenaCoverSpec.WallModuleLength,
			ArenaCoverSpec.WallThickness);

		float thickness = ArenaCoverSpec.WallThickness;
		float height = ArenaCoverSpec.TallWallHeight;
		float sideLength = ArenaCoverSpec.WallOpeningSideLength;
		float openingWidth = _window ? ArenaCoverSpec.WindowOpeningWidth : ArenaCoverSpec.DoorWidth;
		float sideCenter = openingWidth * 0.5f + sideLength * 0.5f;

		CreateBox(root.transform, "Segment_Left", new Vector3(-sideCenter, height * 0.5f, 0f),
			new Vector3(sideLength, height, thickness), _wallMat);
		CreateBox(root.transform, "Segment_Right", new Vector3(sideCenter, height * 0.5f, 0f),
			new Vector3(sideLength, height, thickness), _wallMat);

		if (_window)
		{
			float sill = ArenaCoverSpec.WindowSillHeight;
			float top = ArenaCoverSpec.WindowOpeningTopHeight;
			CreateBox(root.transform, "Window_Sill", new Vector3(0f, sill * 0.5f, 0f),
				new Vector3(openingWidth, sill, thickness), _wallMat);
			float lintelHeight = height - top;
			CreateBox(root.transform, "Window_Lintel", new Vector3(0f, top + lintelHeight * 0.5f, 0f),
				new Vector3(openingWidth, lintelHeight, thickness), _wallMat);
			GameObject pane = CreateBox(root.transform, "Window_Pane", new Vector3(0f, (sill + top) * 0.5f, 0f),
				new Vector3(openingWidth, top - sill, ArenaCoverSpec.WindowPaneThickness), _glassMat);
			pane.AddComponent<TacticalTransparent>();
		}
		else
		{
			float lintelHeight = height - ArenaCoverSpec.DoorHeight;
			CreateBox(root.transform, "Door_Lintel", new Vector3(0f, ArenaCoverSpec.DoorHeight + lintelHeight * 0.5f, 0f),
				new Vector3(openingWidth, lintelHeight, thickness), _wallMat);
		}
	}

	private static void CreateFence(Transform _parent, string _name, Vector3 _position, float _yaw, float _height, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(
			Mathf.Approximately(_height, ArenaCoverSpec.LowFenceHeight)
				? ArenaCoverPiece.Kind.LowFence
				: ArenaCoverPiece.Kind.StandingFence,
			_height,
			ArenaCoverSpec.FenceSegmentLength,
			ArenaCoverSpec.FenceThickness);
		CreateBox(root.transform, "Slab", new Vector3(0f, _height * 0.5f, 0f),
			new Vector3(ArenaCoverSpec.FenceSegmentLength, _height, ArenaCoverSpec.FenceThickness), _material);
	}

	private static void CreateCorner(Transform _parent, string _name, Vector3 _position, float _yaw, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.Corner, ArenaCoverSpec.CornerHeight, ArenaCoverSpec.CornerWallLength, ArenaCoverSpec.WallThickness);
		float len = ArenaCoverSpec.CornerWallLength;
		float height = ArenaCoverSpec.CornerHeight;
		float thickness = ArenaCoverSpec.WallThickness;
		CreateBox(root.transform, "Arm_X", new Vector3(len * 0.5f, height * 0.5f, 0f),
			new Vector3(len, height, thickness), _material);
		CreateBox(root.transform, "Arm_Z", new Vector3(0f, height * 0.5f, len * 0.5f),
			new Vector3(thickness, height, len), _material);
	}

	private static GameObject CreateCoverCube(
		Transform _parent,
		string _name,
		Vector3 _localPosition,
		Vector3 _localScale,
		Material _material,
		ArenaCoverPiece.Kind _kind,
		float _height,
		float _width,
		float _thickness)
	{
		GameObject cube = CreateBox(_parent, _name, _localPosition, _localScale, _material);
		ArenaCoverPiece piece = cube.AddComponent<ArenaCoverPiece>();
		piece.Configure(_kind, _height, _width, _thickness);
		return cube;
	}

	private static GameObject CreateBox(Transform _parent, string _name, Vector3 _localPosition, Vector3 _localScale, Material _material, int _layer = 0)
	{
		GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
		box.name = _name;
		box.transform.SetParent(_parent, false);
		box.transform.localPosition = _localPosition;
		box.transform.localScale = _localScale;
		box.layer = _layer;
		Renderer renderer = box.GetComponent<Renderer>();
		if (renderer != null && _material != null)
			renderer.sharedMaterial = _material;
		return box;
	}
	#endregion

	#region Spawn Markers
	private static void BuildSpawnMarkers(Transform _root)
	{
		GameObject markersRoot = new GameObject("SpawnMarkers");
		markersRoot.transform.SetParent(_root, false);

		for (int i = 0; i < c_PlayerSpawnCount; i++)
		{
			CreateSpawnMarker(markersRoot.transform, "Spawn_Player_" + (i + 1).ToString("00"),
				new Vector3(c_SpawnXStart + i * c_SpawnXStep, 0f, c_PlayerSpawnZ), Quaternion.identity,
				CombatTestSpawnMarker.MarkerSide.Player);
		}

		for (int i = 0; i < c_EnemySpawnCount; i++)
		{
			CreateSpawnMarker(markersRoot.transform, "Spawn_Enemy_" + (i + 1).ToString("00"),
				new Vector3(c_SpawnXStart + i * c_SpawnXStep, 0f, c_EnemySpawnZ), Quaternion.Euler(0f, 180f, 0f),
				CombatTestSpawnMarker.MarkerSide.Enemy);
		}

		for (int i = 0; i < c_NeutralSpawnCount; i++)
		{
			bool leftSide = i < c_NeutralSpawnCount / 2;
			int row = leftSide ? i : i - c_NeutralSpawnCount / 2;
			float x = leftSide ? -c_NeutralX : c_NeutralX;
			float z = c_NeutralZStart + row * c_NeutralZStep;
			CreateSpawnMarker(markersRoot.transform, "Spawn_Neutral_" + (i + 1).ToString("00"),
				new Vector3(x, 0f, z), Quaternion.identity,
				CombatTestSpawnMarker.MarkerSide.Neutral);
		}
	}

	private static void CreateSpawnMarker(Transform _parent, string _name, Vector3 _position, Quaternion _rotation, CombatTestSpawnMarker.MarkerSide _side)
	{
		GameObject go = new GameObject(_name);
		go.transform.SetParent(_parent, false);
		go.transform.localPosition = _position;
		go.transform.localRotation = _rotation;
		CombatTestSpawnMarker marker = go.AddComponent<CombatTestSpawnMarker>();
		SerializedObject so = new SerializedObject(marker);
		SerializedProperty side = so.FindProperty("m_Side");
		if (side != null)
			side.enumValueIndex = (int)_side;
		so.ApplyModifiedPropertiesWithoutUndo();
	}
	#endregion

	#region Camera / Systems / Controller
	private static Camera BuildCamera(Scene _sample)
	{
		GameObject cameraGo = new GameObject("Main Camera");
		cameraGo.tag = "MainCamera";
		cameraGo.transform.position = new Vector3(0f, 28f, -30f);
		cameraGo.transform.rotation = Quaternion.Euler(43f, 0f, 0f);
		Camera camera = cameraGo.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		camera.nearClipPlane = 0.3f;
		camera.farClipPlane = 1200f;
		cameraGo.AddComponent<AudioListener>();

		RtsSceneFlyCameraController sourceController = FindComponentInScene<RtsSceneFlyCameraController>(_sample);
		RtsSceneFlyCameraController dstController = cameraGo.AddComponent<RtsSceneFlyCameraController>();
		if (sourceController != null)
			CopyComponentValues(sourceController, dstController);
		SerializedObject so = new SerializedObject(dstController);
		SetObjectReference(so, "m_Camera", camera);
		SetBounds(so, "m_WorldBounds", new Bounds(new Vector3(0f, 0f, -5f), new Vector3(60f, 20f, 50f)));
		SetFloat(so, "m_BoundsPadding", 8f);
		SetFloat(so, "m_MinFlightY", 2f);
		SetFloat(so, "m_MaxFlightY", 60f);
		SetBool(so, "m_ClampHorizontalBounds", true);
		so.ApplyModifiedPropertiesWithoutUndo();
		return camera;
	}

	private static void BuildLighting()
	{
		GameObject lightGo = new GameObject("Directional Light");
		lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
		Light light = lightGo.AddComponent<Light>();
		light.type = LightType.Directional;
		light.intensity = 1.1f;
		light.shadows = LightShadows.Soft;
		RenderSettings.sun = light;
	}

	private static GameObject CopySampleUiCanvas(Scene _sample, Scene _target)
	{
		GameObject canvas = FindNamedInScene(_sample, "Canvas");
		GameObject eventSystem = FindNamedInScene(_sample, "EventSystem");
		MissionPrepSquadSpawner missionSpawner = FindComponentInScene<MissionPrepSquadSpawner>(_sample);
		GameObject unitSpawner = FindNamedInScene(_sample, "UnitSpawner");
		if (canvas == null)
			throw new System.InvalidOperationException("[CoverTestArena] SampleScene Canvas not found");
		if (missionSpawner == null)
			throw new System.InvalidOperationException("[CoverTestArena] SampleScene MissionPrepSquadSpawner not found");

		GameObject temp = new GameObject("__CoverArenaUiCopyRoot");
		SceneManager.MoveGameObjectToScene(temp, _sample);
		canvas.transform.SetParent(temp.transform, true);
		if (eventSystem != null)
			eventSystem.transform.SetParent(temp.transform, true);
		missionSpawner.transform.SetParent(temp.transform, true);
		if (unitSpawner != null)
			unitSpawner.transform.SetParent(temp.transform, true);

		GameObject clone = Object.Instantiate(temp);
		clone.name = "ArenaUISystems";
		if (clone.scene != _target)
			SceneManager.MoveGameObjectToScene(clone, _target);

		// UnitSpawner is kept only as the mission-prep presentation spawn anchor points.
		// Its sample-scene UnitSceneSpawner would otherwise spawn an extra demo squad into the arena.
		Transform unitSpawnerClone = FindDeep(clone.transform, "UnitSpawner");
		if (unitSpawnerClone != null)
		{
			UnitSceneSpawner straySceneSpawner = unitSpawnerClone.GetComponent<UnitSceneSpawner>();
			if (straySceneSpawner != null)
				Object.DestroyImmediate(straySceneSpawner, true);
		}

		return clone;
	}

	private static void ConfigureSpawner(CombatTestArenaSpawner _spawner, Transform _spawnedUnitsParent)
	{
		SerializedObject so = new SerializedObject(_spawner);
		SetObjectReference(so, "m_SpawnedUnitsParent", _spawnedUnitsParent);
		SetBool(so, "m_SpawnOnStart", false);
		SetBool(so, "m_AutoSpawnEnabled", false);
		SetBool(so, "m_DisableAutoAttackOnSpawn", true);
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void ConfigureGameSystems(GameObject _systemsRoot, Scene _sample, GameObject _uiClone, Camera _camera)
	{
		_systemsRoot.AddComponent<UnitVisionRegistry>();

		RtsUnitSelectionManager sourceRts = FindComponentInScene<RtsUnitSelectionManager>(_sample);
		RtsUnitSelectionManager rts = _systemsRoot.AddComponent<RtsUnitSelectionManager>();
		if (sourceRts != null)
			CopyComponentValues(sourceRts, rts);

		InventoryScreenBindings bindings = FindComponentInChildren<InventoryScreenBindings>(_uiClone, true);
		Transform unitPanelTransform = FindDeep(_uiClone.transform, "RuntimeUnitInventoryPanel");
		Transform groundPanelTransform = FindDeep(_uiClone.transform, "RuntimeGroundOrPartnerPanel");
		InventoryPanelView unitPanel = unitPanelTransform != null ? unitPanelTransform.GetComponent<InventoryPanelView>() : null;
		InventoryPanelView groundPanel = groundPanelTransform != null ? groundPanelTransform.GetComponent<InventoryPanelView>() : null;
		if (bindings == null)
			throw new System.InvalidOperationException("[CoverTestArena] Copied InventoryScreenBindings missing");
		if (unitPanel == null || groundPanel == null)
			throw new System.InvalidOperationException("[CoverTestArena] Copied inventory panels missing");

		SerializedObject so = new SerializedObject(rts);
		SetObjectReference(so, "m_SelectionCamera", _camera);
		SetInt(so, "m_SelectionRaycastMask", 128);
		SetInt(so, "m_CommandGroundMask", 64);
		SetObjectReference(so, "m_InventoryBindings", bindings);
		SetObjectReference(so, "m_CharacterInventoryPanel", unitPanel);
		SetObjectReference(so, "m_GroundPanel", groundPanel);
		SetBool(so, "m_SelectFirstPlayerUnitOnStart", false);
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void ConfigureArenaController(GameObject _controllerRoot, CombatTestArenaSpawner _spawner, Camera _camera)
	{
		CoverTestArenaController controller = _controllerRoot.AddComponent<CoverTestArenaController>();
		SerializedObject so = new SerializedObject(controller);
		SetObjectReference(so, "m_Spawner", _spawner);
		SetObjectReference(so, "m_Camera", _camera);
		SetInt(so, "m_GroundMask", 1 << c_GroundLayer);
		so.ApplyModifiedPropertiesWithoutUndo();
	}
	#endregion

	#region NavMesh / TacticalWorld
	private static void BuildNavMeshAndTacticalWorld(GameObject _arenaRoot)
	{
		NavMeshSurface surface = _arenaRoot.AddComponent<NavMeshSurface>();
		surface.collectObjects = CollectObjects.All;
		surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
		surface.layerMask = ~0;
		Physics.SyncTransforms();
		surface.BuildNavMesh();
		NavMeshData data = surface.navMeshData;
		if (data == null)
			throw new System.InvalidOperationException("[CoverTestArena] NavMeshSurface produced no NavMeshData");
		AssetDatabase.CreateAsset(data, c_NavMeshAssetPath);
		surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath);
		EditorUtility.SetDirty(surface);

		GameObject worldGo = new GameObject("TacticalWorld");
		worldGo.transform.SetParent(_arenaRoot.transform, false);
		TacticalWorld world = worldGo.AddComponent<TacticalWorld>();
		TacticalWorldProfile profile = AssetDatabase.LoadAssetAtPath<TacticalWorldProfile>(c_WorldProfilePath);
		if (profile == null)
			throw new System.InvalidOperationException("[CoverTestArena] Missing world profile: " + c_WorldProfilePath);
		world.AssignProfile(profile);
		world.SetBakeBounds(new Bounds(new Vector3(0f, 1f, 0f), new Vector3(c_ArenaHalfX * 2f, 4f, c_ArenaHalfZ * 2f)), true);
		world.SetEnableZoneTacticalIntegration(true);

		GameObject occupancyHost = new GameObject("CoverOccupancyBoard");
		occupancyHost.transform.SetParent(worldGo.transform, false);

		int zones = TacticalWorldBaker.Bake(world);
		EditorUtility.SetDirty(world);
		Debug.Log("[CoverTestArena] baked zones=" + zones +
			" navReachable=" + TacticalWorldBaker.NavMeshReachable(world.ResolveWorldBakeBounds()));
	}
	#endregion

	#region Helpers
	private static void CopyComponentValues<T>(T _source, T _destination) where T : Component
	{
		UnityEditorInternal.ComponentUtility.CopyComponent(_source);
		UnityEditorInternal.ComponentUtility.PasteComponentValues(_destination);
	}

	private static Material EnsureMaterial(string _name, Color _color, bool _unlit)
	{
		string path = c_MaterialFolder + "/" + _name + ".mat";
		Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (material == null)
		{
			Shader shader = _unlit ? Shader.Find("Sprites/Default") : Shader.Find("Universal Render Pipeline/Lit");
			if (shader == null)
				shader = Shader.Find("Sprites/Default");
			material = new Material(shader);
			AssetDatabase.CreateAsset(material, path);
		}

		material.color = _color;
		EditorUtility.SetDirty(material);
		return material;
	}

	private static void EnsureBuildSettingsScene()
	{
		string guidText = AssetDatabase.AssetPathToGUID(c_TargetScenePath);
		if (string.IsNullOrEmpty(guidText))
			throw new System.InvalidOperationException("[CoverTestArena] Scene GUID missing: " + c_TargetScenePath);
		var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
		for (int i = 0; i < scenes.Count; i++)
		{
			if (scenes[i].path == c_TargetScenePath)
			{
				if (scenes[i].guid.ToString() != guidText)
				{
					scenes[i] = new EditorBuildSettingsScene(c_TargetScenePath, true);
					EditorBuildSettings.scenes = scenes.ToArray();
					AssetDatabase.SaveAssets();
				}
				Debug.Log("[CoverTestArena] buildSettings sceneGuid=" + EditorBuildSettings.scenes[i].guid);
				return;
			}
		}

		scenes.Add(new EditorBuildSettingsScene(c_TargetScenePath, true));
		EditorBuildSettings.scenes = scenes.ToArray();
		AssetDatabase.SaveAssets();
		Debug.Log("[CoverTestArena] buildSettings added sceneGuid=" + new GUID(guidText));
	}

	private static void EnsureFolder(string _path)
	{
		if (AssetDatabase.IsValidFolder(_path))
			return;
		string parent = Path.GetDirectoryName(_path)?.Replace('\\', '/');
		string leaf = Path.GetFileName(_path);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);
		if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
			AssetDatabase.CreateFolder(parent, leaf);
	}

	private static GameObject FindNamedInScene(Scene _scene, string _name)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i].name == _name)
				return roots[i];
			Transform found = FindDeep(roots[i].transform, _name);
			if (found != null)
				return found.gameObject;
		}

		return null;
	}

	private static T FindComponentInScene<T>(Scene _scene) where T : Component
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

	private static T FindComponentInChildren<T>(GameObject _root, bool _includeInactive = false) where T : Component
	{
		return _root != null ? _root.GetComponentInChildren<T>(_includeInactive) : null;
	}

	private static Transform FindDeep(Transform _root, string _name)
	{
		if (_root == null)
			return null;
		if (_root.name == _name)
			return _root;
		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindDeep(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private static void SetObjectReference(SerializedObject _so, string _name, Object _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.objectReferenceValue = _value;
	}

	private static void SetInt(SerializedObject _so, string _name, int _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.intValue = _value;
	}

	private static void SetFloat(SerializedObject _so, string _name, float _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.floatValue = _value;
	}

	private static void SetBool(SerializedObject _so, string _name, bool _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.boolValue = _value;
	}

	private static void SetBounds(SerializedObject _so, string _name, Bounds _value)
	{
		SerializedProperty property = _so.FindProperty(_name);
		if (property != null)
			property.boundsValue = _value;
	}
	#endregion
}
#endif
