#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds Assets/Scenes/Tests/CoverTestArena.unity:
/// - expanded 72x64 primitive-only level polygon: three corridor routes, six rooms,
///   a large central hall, two plazas, doors/windows, diverse cover and static vehicle silhouettes;
/// - NavMesh + TacticalWorld cover zones baked from those primitives in the editor only;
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

	private const float c_StagingZ = -800f;
	private const float c_StagingWidth = 80f;
	private const float c_StagingDepth = 40f;
	private const float c_PlayerSpawnZ = -28f;
	private const float c_EnemySpawnZ = 28f;
	private const float c_SpawnXStart = -13.5f;
	private const float c_SpawnXStep = 3f;
	private const float c_NeutralLeftXStart = -29f;
	private const float c_NeutralRightXStart = 19f;
	private const float c_NeutralColumnStep = 2.5f;
	private const float c_NeutralRowZStart = -28.5f;
	private const float c_NeutralRowStep = 2f;
	private const int c_PlayerSpawnCount = 10;
	private const int c_EnemySpawnCount = 10;
	private const int c_NeutralSpawnCount = 20;
	private const int c_GroundLayer = 6;
	private const float c_WallHeight = ArenaCoverSpec.TallWallHeight;
	private const float c_WallThickness = ArenaCoverSpec.WallThickness;
	#endregion

	#region Nested Types
	private struct WallOpening
	{
		public float Center;
		public float Width;
		public float Bottom;
		public float Top;
		public bool IsWindow;
		public string Label;
	}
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
		Material vehicleMat = EnsureMaterial("CoverArena_Vehicle", new Color(0.24f, 0.29f, 0.23f, 1f), false);
		Material glassMat = EnsureMaterial("CoverArena_Glass", new Color(0.55f, 0.8f, 0.95f, 0.35f), true);

		GameObject arenaRoot = new GameObject("CoverTestArena");

		BuildGeometry(arenaRoot.transform, groundMat, wallMat, fenceMat, vehicleMat, glassMat);
		ValidateCoverPlacement(arenaRoot.transform);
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

		int zones = BuildNavMeshAndTacticalWorld(arenaRoot);

		EditorSceneManager.MarkSceneDirty(target);
		EditorSceneManager.SaveScene(target, c_TargetScenePath);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		EnsureBuildSettingsScene();
		Debug.Log("[CoverTestArena] scene built: " + c_TargetScenePath + " zones=" + zones);
	}
	#endregion

	#region Geometry
	private static void BuildGeometry(Transform _root, Material _groundMat, Material _wallMat, Material _fenceMat, Material _vehicleMat, Material _glassMat)
	{
		GameObject geometry = new GameObject("CoverGeometry");
		geometry.transform.SetParent(_root, false);

		GameObject ground = CreateBox(geometry.transform, "Ground",
			new Vector3(0f, -0.1f, 0f),
			new Vector3(ArenaCoverSpec.ArenaGroundWidth, 0.2f, ArenaCoverSpec.ArenaGroundDepth),
			_groundMat, c_GroundLayer);

		GameObject staging = CreateBox(geometry.transform, "StagingPlatform",
			new Vector3(0f, -0.1f, c_StagingZ), new Vector3(c_StagingWidth, 0.2f, c_StagingDepth), _groundMat, c_GroundLayer);

		BuildPerimeter(geometry.transform, _wallMat);

		Transform walls = CreateGroup(geometry.transform, "Walls");
		BuildWalls(walls, _wallMat, _glassMat);

		Transform rooms = CreateGroup(geometry.transform, "Rooms");
		BuildRooms(rooms, _fenceMat, _wallMat, _vehicleMat);

		Transform corridors = CreateGroup(geometry.transform, "Corridors");
		BuildCorridors(corridors, _fenceMat, _wallMat);

		if (ground == null || staging == null)
			throw new InvalidOperationException("[CoverTestArena] Failed to create ground primitives.");
	}

	private static Transform CreateGroup(Transform _parent, string _name)
	{
		GameObject group = new GameObject(_name);
		group.transform.SetParent(_parent, false);
		return group.transform;
	}

	private static void BuildPerimeter(Transform _geometry, Material _wallMat)
	{
		Transform perimeter = CreateGroup(_geometry, "Perimeter");
		float halfX = ArenaCoverSpec.ArenaHalfX;
		float halfZ = ArenaCoverSpec.ArenaHalfZ;
		float height = ArenaCoverSpec.PerimeterHeight;
		float thickness = ArenaCoverSpec.PerimeterThickness;
		float width = ArenaCoverSpec.ArenaGroundWidth;
		float depth = ArenaCoverSpec.ArenaGroundDepth;

		CreateCoverCube(perimeter, "Perimeter_North", new Vector3(0f, height * 0.5f, halfZ + thickness * 0.5f),
			new Vector3(width + thickness * 2f, height, thickness), _wallMat, ArenaCoverPiece.Kind.Perimeter, height, width, thickness);
		CreateCoverCube(perimeter, "Perimeter_South", new Vector3(0f, height * 0.5f, -halfZ - thickness * 0.5f),
			new Vector3(width + thickness * 2f, height, thickness), _wallMat, ArenaCoverPiece.Kind.Perimeter, height, width, thickness);
		CreateCoverCube(perimeter, "Perimeter_East", new Vector3(halfX + thickness * 0.5f, height * 0.5f, 0f),
			new Vector3(thickness, height, depth), _wallMat, ArenaCoverPiece.Kind.Perimeter, height, depth, thickness);
		CreateCoverCube(perimeter, "Perimeter_West", new Vector3(-halfX - thickness * 0.5f, height * 0.5f, 0f),
			new Vector3(thickness, height, depth), _wallMat, ArenaCoverPiece.Kind.Perimeter, height, depth, thickness);
	}

	private static void BuildWalls(Transform _walls, Material _wallMat, Material _glassMat)
	{
		// Horizontal walls along X (fixed Z).
		BuildHorizontalWall(_walls, "Z_SouthRoomLine", -10f, -30.5f, 30.5f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			HallDoor("Door_Hall_S", 0f));
		BuildHorizontalWall(_walls, "Z_NorthRoomLine", 10f, -30.5f, 30.5f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			HallDoor("Door_Hall_N", 0f));
		BuildHorizontalWall(_walls, "Z_South_W", -25f, -30.5f, -3f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_W_S", -24f));
		BuildHorizontalWall(_walls, "Z_South_E", -25f, 3f, 30.5f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_E_S", 24f));
		BuildHorizontalWall(_walls, "Z_North_W", 25f, -30.5f, -3f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_W_N", -24f));
		BuildHorizontalWall(_walls, "Z_North_E", 25f, 3f, 30.5f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_E_N", 24f));

		// Vertical walls along Z (fixed X).
		BuildVerticalWall(_walls, "X_W_S_West", -30.5f, -25f, -10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_W_S_West", -17.5f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_W_N_West", -30.5f, 10f, 25f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_W_N_West", 18f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_E_S_East", 30.5f, -25f, -10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_E_S_East", -17f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_E_N_East", 30.5f, 10f, 25f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_E_N_East", 20f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_W_M_West", -29f, -10f, 10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_W_M_West", 4f, ArenaCoverSpec.RoomDoorWidth),
			WindowOpening("Window_W_M_West", -4f));
		BuildVerticalWall(_walls, "X_E_M_East", 29f, -10f, 10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_E_M_East", 4f),
			Door("Door_E_M_East", -4f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_C_S_West", -3f, -25f, -10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_W_S_Center", -13.5f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_C_S_East", 3f, -25f, -10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_E_S_Center", -16.5f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_C_N_West", -3f, 10f, 25f, c_WallThickness, c_WallHeight, _wallMat, _glassMat);
		BuildVerticalWall(_walls, "X_C_N_East", 3f, 10f, 25f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_E_N_Center", 14f, ArenaCoverSpec.RoomDoorWidth));
		BuildVerticalWall(_walls, "X_Hall_West", -12.5f, -10f, 10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			Door("Door_W_M_Hall", -4f, ArenaCoverSpec.RoomDoorWidth),
			WindowOpening("Window_W_M_Hall", 4f));
		BuildVerticalWall(_walls, "X_Hall_East", 12.5f, -10f, 10f, c_WallThickness, c_WallHeight, _wallMat, _glassMat,
			WindowOpening("Window_E_M_Hall", -4f),
			Door("Door_E_M_Hall", 4f, ArenaCoverSpec.RoomDoorWidth));
	}

	private static void BuildHorizontalWall(
		Transform _parent,
		string _name,
		float _z,
		float _xMin,
		float _xMax,
		float _thickness,
		float _height,
		Material _wallMat,
		Material _glassMat,
		params WallOpening[] _openings)
	{
		GameObject root = new GameObject("Wall_" + _name);
		root.transform.SetParent(_parent, false);
		WallOpening[] sorted = SortOpenings(_openings);
		float cursor = _xMin;
		for (int i = 0; i < sorted.Length; i++)
		{
			WallOpening opening = sorted[i];
			float spanMin = opening.Center - opening.Width * 0.5f;
			float spanMax = opening.Center + opening.Width * 0.5f;
			if (spanMin < _xMin - 0.001f || spanMax > _xMax + 0.001f)
				throw new InvalidOperationException("[CoverTestArena] Opening outside wall " + _name + ": " + opening.Label);
			if (spanMin < cursor - 0.001f)
				throw new InvalidOperationException("[CoverTestArena] Overlapping openings in wall " + _name + ": " + opening.Label);
			if (spanMin - cursor > 0.01f)
				CreateBox(root.transform, "Segment", new Vector3((cursor + spanMin) * 0.5f, _height * 0.5f, _z),
					new Vector3(spanMin - cursor, _height, _thickness), _wallMat);
			CreateWallModule(root.transform, opening, true, opening.Center, _z, _thickness, _height, _wallMat, _glassMat);
			cursor = spanMax;
		}

		if (_xMax - cursor > 0.01f)
			CreateBox(root.transform, "Segment", new Vector3((cursor + _xMax) * 0.5f, _height * 0.5f, _z),
				new Vector3(_xMax - cursor, _height, _thickness), _wallMat);
	}

	private static void BuildVerticalWall(
		Transform _parent,
		string _name,
		float _x,
		float _zMin,
		float _zMax,
		float _thickness,
		float _height,
		Material _wallMat,
		Material _glassMat,
		params WallOpening[] _openings)
	{
		GameObject root = new GameObject("Wall_" + _name);
		root.transform.SetParent(_parent, false);
		WallOpening[] sorted = SortOpenings(_openings);
		float cursor = _zMin;
		for (int i = 0; i < sorted.Length; i++)
		{
			WallOpening opening = sorted[i];
			float spanMin = opening.Center - opening.Width * 0.5f;
			float spanMax = opening.Center + opening.Width * 0.5f;
			if (spanMin < _zMin - 0.001f || spanMax > _zMax + 0.001f)
				throw new InvalidOperationException("[CoverTestArena] Opening outside wall " + _name + ": " + opening.Label);
			if (spanMin < cursor - 0.001f)
				throw new InvalidOperationException("[CoverTestArena] Overlapping openings in wall " + _name + ": " + opening.Label);
			if (spanMin - cursor > 0.01f)
				CreateBox(root.transform, "Segment", new Vector3(_x, _height * 0.5f, (cursor + spanMin) * 0.5f),
					new Vector3(_thickness, _height, spanMin - cursor), _wallMat);
			CreateWallModule(root.transform, opening, false, _x, opening.Center, _thickness, _height, _wallMat, _glassMat);
			cursor = spanMax;
		}

		if (_zMax - cursor > 0.01f)
			CreateBox(root.transform, "Segment", new Vector3(_x, _height * 0.5f, (cursor + _zMax) * 0.5f),
				new Vector3(_thickness, _height, _zMax - cursor), _wallMat);
	}

	private static WallOpening[] SortOpenings(WallOpening[] _openings)
	{
		if (_openings == null || _openings.Length == 0)
			return Array.Empty<WallOpening>();
		WallOpening[] copy = new WallOpening[_openings.Length];
		Array.Copy(_openings, copy, _openings.Length);
		Array.Sort(copy, (a, b) => a.Center.CompareTo(b.Center));
		return copy;
	}

	private static void CreateWallModule(
		Transform _wallRoot,
		WallOpening _opening,
		bool _horizontal,
		float _x,
		float _z,
		float _thickness,
		float _height,
		Material _wallMat,
		Material _glassMat)
	{
		GameObject root = new GameObject(_opening.Label);
		root.transform.SetParent(_wallRoot, false);
		root.transform.localPosition = new Vector3(_x, 0f, _z);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(_opening.IsWindow ? ArenaCoverPiece.Kind.WallWindow : ArenaCoverPiece.Kind.WallDoor,
			_height, _opening.Width, _thickness);

		float openingHeight = _opening.Top - _opening.Bottom;
		float lintelHeight = _height - _opening.Top;
		if (_opening.IsWindow && _opening.Bottom > 0.01f)
		{
			float sillY = _opening.Bottom * 0.5f;
			Vector3 sillScale = _horizontal
				? new Vector3(_opening.Width, _opening.Bottom, _thickness)
				: new Vector3(_thickness, _opening.Bottom, _opening.Width);
			CreateBox(root.transform, "Sill", new Vector3(0f, sillY, 0f), sillScale, _wallMat);
		}

		if (lintelHeight > 0.01f)
		{
			float lintelY = _opening.Top + lintelHeight * 0.5f;
			Vector3 lintelScale = _horizontal
				? new Vector3(_opening.Width, lintelHeight, _thickness)
				: new Vector3(_thickness, lintelHeight, _opening.Width);
			CreateBox(root.transform, "Lintel", new Vector3(0f, lintelY, 0f), lintelScale, _wallMat);
		}

		if (!_opening.IsWindow)
			return;

		Vector3 paneScale = _horizontal
			? new Vector3(_opening.Width, openingHeight, ArenaCoverSpec.WindowPaneThickness)
			: new Vector3(ArenaCoverSpec.WindowPaneThickness, openingHeight, _opening.Width);
		GameObject pane = CreateBox(root.transform, "Pane",
			new Vector3(0f, _opening.Bottom + openingHeight * 0.5f, 0f), paneScale, _glassMat);
		pane.AddComponent<TacticalTransparent>();
	}

	private static WallOpening Door(string _label, float _center, float _width)
	{
		return new WallOpening
		{
			Center = _center,
			Width = _width,
			Bottom = 0f,
			Top = ArenaCoverSpec.RoomDoorHeight,
			IsWindow = false,
			Label = _label
		};
	}

	private static WallOpening HallDoor(string _label, float _center)
	{
		return new WallOpening
		{
			Center = _center,
			Width = ArenaCoverSpec.HallOpeningWidth,
			Bottom = 0f,
			Top = ArenaCoverSpec.HallOpeningHeight,
			IsWindow = false,
			Label = _label
		};
	}

	private static WallOpening WindowOpening(string _label, float _center)
	{
		return new WallOpening
		{
			Center = _center,
			Width = ArenaCoverSpec.WindowOpeningWidth,
			Bottom = ArenaCoverSpec.WindowSillHeight,
			Top = ArenaCoverSpec.WindowOpeningTopHeight,
			IsWindow = true,
			Label = _label
		};
	}

	private static void BuildRooms(Transform _rooms, Material _fenceMat, Material _wallMat, Material _vehicleMat)
	{
		Transform wS = CreateGroup(_rooms, "Room_W_S");
		CreateFence(wS, "Low_W_S_1", new Vector3(-26f, 0f, -12.5f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(wS, "Low_W_S_2", new Vector3(-20f, 0f, -21f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(wS, "Standing_W_S_1", new Vector3(-25.5f, 0f, -21.5f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(wS, "Standing_W_S_2", new Vector3(-28.2f, 0f, -15.8f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(wS, "Corner_W_S", new Vector3(-29.5f, 0f, -23.8f), 0f, _wallMat);
		CreateCrate(wS, "CrateLow_W_S", new Vector3(-10f, 0f, -21f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(wS, "CrateTall_W_S", new Vector3(-5.7f, 0f, -12.3f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);

		Transform eS = CreateGroup(_rooms, "Room_E_S");
		CreateFence(eS, "Low_E_S_1", new Vector3(26f, 0f, -12.5f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(eS, "Standing_E_S_1", new Vector3(28f, 0f, -19f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(eS, "Standing_E_S_2", new Vector3(17f, 0f, -14f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(eS, "Corner_E_S", new Vector3(29.5f, 0f, -23.8f), 270f, _wallMat);
		CreateCrate(eS, "CrateLow_E_S", new Vector3(10f, 0f, -21f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(eS, "CrateTall_E_S", new Vector3(5.7f, 0f, -14.8f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateVehicle(eS, "Vehicle_E_S", new Vector3(22.5f, 0f, -17f), 0f, _vehicleMat);

		Transform wM = CreateGroup(_rooms, "Room_W_M");
		CreateFence(wM, "Low_W_M", new Vector3(-26.6f, 0f, 5.8f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(wM, "Standing_W_M_1", new Vector3(-14.4f, 0f, -6.2f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(wM, "Standing_W_M_2", new Vector3(-16.5f, 0f, 5.5f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(wM, "Corner_W_M", new Vector3(-13.6f, 0f, 9f), 180f, _wallMat);
		CreateCrate(wM, "CrateLow_W_M", new Vector3(-21.5f, 0f, -6.8f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(wM, "CrateTall_W_M", new Vector3(-18.5f, 0f, -6f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateVehicle(wM, "Vehicle_W_M", new Vector3(-24f, 0f, -3f), 90f, _vehicleMat);

		Transform eM = CreateGroup(_rooms, "Room_E_M");
		CreateFence(eM, "Low_E_M_1", new Vector3(24f, 0f, 7.3f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(eM, "Low_E_M_2", new Vector3(24f, 0f, -7.3f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(eM, "Standing_E_M", new Vector3(14.5f, 0f, 1.6f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(eM, "Corner_E_M", new Vector3(13.4f, 0f, -8.9f), 0f, _wallMat);
		CreateCrate(eM, "CrateLow_E_M", new Vector3(26.4f, 0f, -2.5f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(eM, "CrateTall_E_M", new Vector3(15.5f, 0f, 7f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreatePartial(eM, "Partial_E_M", new Vector3(21.5f, 0f, 5f), 0f, _fenceMat);

		Transform wN = CreateGroup(_rooms, "Room_W_N");
		CreateFence(wN, "Low_W_N", new Vector3(-28f, 0f, 16f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(wN, "Standing_W_N_1", new Vector3(-25.5f, 0f, 21.5f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(wN, "Standing_W_N_2", new Vector3(-15.5f, 0f, 16.5f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(wN, "Corner_W_N", new Vector3(-4.2f, 0f, 23.8f), 180f, _wallMat);
		CreateCrate(wN, "CrateLow_W_N", new Vector3(-20f, 0f, 22.2f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(wN, "CrateTall_W_N", new Vector3(-10f, 0f, 13.3f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreatePartial(wN, "Partial_W_N", new Vector3(-22f, 0f, 16f), 0f, _fenceMat);

		Transform eN = CreateGroup(_rooms, "Room_E_N");
		CreateFence(eN, "Low_E_N_1", new Vector3(26f, 0f, 12.5f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(eN, "Low_E_N_2", new Vector3(19.5f, 0f, 21f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(eN, "Standing_E_N", new Vector3(28.1f, 0f, 21.8f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCorner(eN, "Corner_E_N", new Vector3(7f, 0f, 23.8f), 180f, _wallMat);
		CreateCrate(eN, "CrateLow_E_N", new Vector3(13f, 0f, 22f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(eN, "CrateTall_E_N", new Vector3(5.7f, 0f, 15.6f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateVehicle(eN, "Vehicle_E_N", new Vector3(23f, 0f, 16.5f), 0f, _vehicleMat);

		Transform hall = CreateGroup(_rooms, "Room_CentralHall");
		CreateFence(hall, "Low_Hall_1", new Vector3(-2.5f, 0f, -8.1f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(hall, "Low_Hall_2", new Vector3(7f, 0f, 5f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(hall, "Standing_Hall_1", new Vector3(-10.25f, 0f, -1.7f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(hall, "Standing_Hall_2", new Vector3(10.35f, 0f, 1.7f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateTallWall(hall, "TallWall_Hall_1", new Vector3(7f, 0f, -8f), 0f, 3f, _wallMat);
		CreateTallWall(hall, "TallWall_Hall_2", new Vector3(-7f, 0f, 8f), 0f, 3f, _wallMat);
		CreateCorner(hall, "Corner_Hall_SW", new Vector3(-11f, 0f, -8.6f), 0f, _wallMat);
		CreateCorner(hall, "Corner_Hall_NE", new Vector3(11f, 0f, 8.6f), 180f, _wallMat);
		CreateColumn(hall, "Column_Hall_W", new Vector3(-9f, 0f, 0f), _wallMat);
		CreateColumn(hall, "Column_Hall_E", new Vector3(9f, 0f, 0f), _wallMat);
		CreateCrate(hall, "CrateLow_Hall", new Vector3(3.5f, 0f, -7f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(hall, "CrateTall_Hall", new Vector3(-2.6f, 0f, 8.4f), ArenaCoverSpec.CrateTallSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreatePartial(hall, "Partial_Hall", new Vector3(-3.8f, 0f, 6f), 0f, _fenceMat);
		CreateVehicle(hall, "Vehicle_Hall", new Vector3(-4.5f, 0f, 0f), 0f, _vehicleMat);

		Transform southPlaza = CreateGroup(_rooms, "Plaza_South");
		CreateFence(southPlaza, "Low_Plaza_SW", new Vector3(-33.5f, 0f, -27.2f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(southPlaza, "Standing_Plaza_SE", new Vector3(33.5f, 0f, -27.2f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);

		Transform northPlaza = CreateGroup(_rooms, "Plaza_North");
		CreateFence(northPlaza, "Low_Plaza_NW", new Vector3(-33.5f, 0f, 27.2f), 0f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(northPlaza, "Standing_Plaza_NE", new Vector3(33.5f, 0f, 27.2f), 0f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
	}

	private static void BuildCorridors(Transform _corridors, Material _fenceMat, Material _wallMat)
	{
		float centerHalfClear = 3f - c_WallThickness * 0.5f;
		float centerBaffleWidth = centerHalfClear * 2f - ArenaCoverSpec.CorridorPinchWidth;
		float centerBaffleOffset = centerHalfClear - centerBaffleWidth * 0.5f;

		Transform corrW = CreateGroup(_corridors, "Corr_W");
		CreateCoverCube(corrW, "Baffle_W_S", new Vector3(-32f, c_WallHeight * 0.5f, -13f),
			new Vector3(3f, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, 3f, 3f);
		CreateCoverCube(corrW, "Baffle_W_N", new Vector3(-34.6f, c_WallHeight * 0.5f, 13f),
			new Vector3(2.8f, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, 3f, 2.8f);
		CreateFence(corrW, "Low_W_Bay", new Vector3(-31.4f, 0f, -7.6f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(corrW, "Standing_W_Bay", new Vector3(-31.4f, 0f, -1.8f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(corrW, "Low_W_South", new Vector3(-32.9f, 0f, -22.8f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(corrW, "Standing_W_North", new Vector3(-32.9f, 0f, 22.5f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCrate(corrW, "CrateLow_W_S_DoorOut", new Vector3(-33.05f, 0f, -19.35f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(corrW, "CrateStanding_W_M_DoorOut", new Vector3(-31.6f, 0f, 5.85f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateCrate(corrW, "CrateStanding_W_N_DoorOut", new Vector3(-33.05f, 0f, 19.8f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);

		Transform corrE = CreateGroup(_corridors, "Corr_E");
		CreateCoverCube(corrE, "Baffle_E_S", new Vector3(32f, c_WallHeight * 0.5f, -13f),
			new Vector3(3f, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, 3f, 3f);
		CreateCoverCube(corrE, "Baffle_E_N", new Vector3(34.6f, c_WallHeight * 0.5f, 13f),
			new Vector3(2.8f, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, 3f, 2.8f);
		CreateFence(corrE, "Standing_E_Bay", new Vector3(31.4f, 0f, -1f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(corrE, "Low_E_Bay", new Vector3(31.4f, 0f, 7.6f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(corrE, "Low_E_South", new Vector3(32.9f, 0f, -22.8f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(corrE, "Standing_E_North", new Vector3(32.9f, 0f, 22.5f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.FenceSegmentLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateCrate(corrE, "CrateLow_E_S_DoorOut", new Vector3(33.05f, 0f, -18.8f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingAimCoverHeight, _fenceMat);
		CreateCrate(corrE, "CrateStanding_E_M_DoorOut", new Vector3(31.6f, 0f, -5.85f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);
		CreateCrate(corrE, "CrateStanding_E_N_DoorOut", new Vector3(33.05f, 0f, 18.2f), ArenaCoverSpec.CrateLowSize, ArenaCoverSpec.StandingFenceHeight, _fenceMat);

		Transform corrCS = CreateGroup(_corridors, "Corr_C_S");
		CreateCoverCube(corrCS, "Baffle_C_S_W", new Vector3(-centerBaffleOffset, c_WallHeight * 0.5f, -18.5f),
			new Vector3(centerBaffleWidth, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, centerBaffleWidth, 3f);
		CreateCoverCube(corrCS, "Baffle_C_S_E", new Vector3(centerBaffleOffset, c_WallHeight * 0.5f, -13f),
			new Vector3(centerBaffleWidth, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, centerBaffleWidth, 3f);
		CreateFence(corrCS, "Low_C_S", new Vector3(2.66f, 0f, -19.3f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.CorridorFenceLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
		CreateFence(corrCS, "Standing_C_S", new Vector3(-2.66f, 0f, -11.4f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.CorridorFenceLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);

		Transform corrCN = CreateGroup(_corridors, "Corr_C_N");
		CreateCoverCube(corrCN, "Baffle_C_N_E", new Vector3(centerBaffleOffset, c_WallHeight * 0.5f, 17.5f),
			new Vector3(centerBaffleWidth, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, centerBaffleWidth, 3f);
		CreateCoverCube(corrCN, "Baffle_C_N_W", new Vector3(-centerBaffleOffset, c_WallHeight * 0.5f, 23.5f),
			new Vector3(centerBaffleWidth, c_WallHeight, 3f), _wallMat, ArenaCoverPiece.Kind.TallWall, c_WallHeight, centerBaffleWidth, 3f);
		CreateFence(corrCN, "Standing_C_N", new Vector3(-2.66f, 0f, 11.6f), 90f, ArenaCoverSpec.StandingFenceHeight, ArenaCoverSpec.CorridorFenceLength, ArenaCoverPiece.Kind.StandingFence, _fenceMat);
		CreateFence(corrCN, "Low_C_N", new Vector3(2.66f, 0f, 11.9f), 90f, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.CorridorFenceLength, ArenaCoverPiece.Kind.StandingAimFence, _fenceMat);
	}

	private static void CreateFence(
		Transform _parent,
		string _name,
		Vector3 _position,
		float _yaw,
		float _height,
		float _length,
		ArenaCoverPiece.Kind _kind,
		Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(_kind, _height, _length, ArenaCoverSpec.FenceThickness);
		CreateBox(root.transform, "Slab", new Vector3(0f, _height * 0.5f, 0f),
			new Vector3(_length, _height, ArenaCoverSpec.FenceThickness), _material);
	}

	private static void CreateTallWall(Transform _parent, string _name, Vector3 _position, float _yaw, float _length, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.TallWall, c_WallHeight, _length, c_WallThickness);
		CreateBox(root.transform, "Slab", new Vector3(0f, c_WallHeight * 0.5f, 0f),
			new Vector3(_length, c_WallHeight, c_WallThickness), _material);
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

	private static void CreateCrate(Transform _parent, string _name, Vector3 _position, float _size, float _height, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.Obstacle, _height, _size, _size);
		CreateBox(root.transform, "Box", new Vector3(0f, _height * 0.5f, 0f),
			new Vector3(_size, _height, _size), _material);
	}

	private static void CreateColumn(Transform _parent, string _name, Vector3 _position, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.Column, ArenaCoverSpec.ColumnHeight, ArenaCoverSpec.ColumnWidth, ArenaCoverSpec.ColumnWidth);
		CreateBox(root.transform, "Pillar", new Vector3(0f, ArenaCoverSpec.ColumnHeight * 0.5f, 0f),
			new Vector3(ArenaCoverSpec.ColumnWidth, ArenaCoverSpec.ColumnHeight, ArenaCoverSpec.ColumnWidth), _material);
	}

	private static void CreatePartial(Transform _parent, string _name, Vector3 _position, float _yaw, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.Partial, ArenaCoverSpec.TallWallHeight, ArenaCoverSpec.PartialFenceLength, ArenaCoverSpec.FenceThickness);
		CreateBox(root.transform, "Slab", new Vector3(0f, ArenaCoverSpec.StandingAimCoverHeight * 0.5f, 0f),
			new Vector3(ArenaCoverSpec.PartialFenceLength, ArenaCoverSpec.StandingAimCoverHeight, ArenaCoverSpec.FenceThickness), _material);
		float pierX = ArenaCoverSpec.PartialFenceLength * 0.5f - ArenaCoverSpec.PartialPierWidth * 0.5f;
		CreateBox(root.transform, "TallPier", new Vector3(pierX, ArenaCoverSpec.TallWallHeight * 0.5f, 0f),
			new Vector3(ArenaCoverSpec.PartialPierWidth, ArenaCoverSpec.TallWallHeight, ArenaCoverSpec.FenceThickness * 1.6f), _material);
	}

	private static void CreateVehicle(Transform _parent, string _name, Vector3 _position, float _yaw, Material _material)
	{
		GameObject root = new GameObject(_name);
		root.transform.SetParent(_parent, false);
		root.transform.localPosition = _position;
		root.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = root.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.Vehicle, ArenaCoverSpec.VehicleSilhouetteHeight,
			ArenaCoverSpec.VehicleSilhouetteWidth, ArenaCoverSpec.VehicleSilhouetteLength);

		float width = ArenaCoverSpec.VehicleSilhouetteWidth;
		float length = ArenaCoverSpec.VehicleSilhouetteLength;
		float bodyHeight = 1.05f;
		float bodyCenterY = 0.3f + bodyHeight * 0.5f;
		CreateBox(root.transform, "Hull", new Vector3(0f, bodyCenterY, 0f),
			new Vector3(width, bodyHeight, length - 0.4f), _material);
		CreateBox(root.transform, "Cabin", new Vector3(0f, 1.35f + ArenaCoverSpec.VehicleCabinHeight * 0.5f - 0.1f, -0.3f),
			new Vector3(width - 0.3f, ArenaCoverSpec.VehicleCabinHeight - 0.1f, ArenaCoverSpec.VehicleCabinLength), _material);
		float wheelX = width * 0.5f - 0.25f;
		float wheelZ = length * 0.5f - 0.9f;
		CreateBox(root.transform, "Wheel_FL", new Vector3(-wheelX, 0.3f, wheelZ), new Vector3(0.4f, 0.6f, 0.9f), _material);
		CreateBox(root.transform, "Wheel_FR", new Vector3(wheelX, 0.3f, wheelZ), new Vector3(0.4f, 0.6f, 0.9f), _material);
		CreateBox(root.transform, "Wheel_RL", new Vector3(-wheelX, 0.3f, -wheelZ), new Vector3(0.4f, 0.6f, 0.9f), _material);
		CreateBox(root.transform, "Wheel_RR", new Vector3(wheelX, 0.3f, -wheelZ), new Vector3(0.4f, 0.6f, 0.9f), _material);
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
			int index = leftSide ? i : i - c_NeutralSpawnCount / 2;
			int column = index % 5;
			int row = index / 5;
			float x = (leftSide ? c_NeutralLeftXStart : c_NeutralRightXStart) + column * c_NeutralColumnStep;
			float z = c_NeutralRowZStart + row * c_NeutralRowStep;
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
		cameraGo.transform.position = new Vector3(0f, 34f, -28f);
		cameraGo.transform.rotation = Quaternion.Euler(46f, 0f, 0f);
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
		SetBounds(so, "m_WorldBounds", new Bounds(new Vector3(0f, 0f, 0f), new Vector3(80f, 20f, 72f)));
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
			throw new InvalidOperationException("[CoverTestArena] SampleScene Canvas not found");
		if (missionSpawner == null)
			throw new InvalidOperationException("[CoverTestArena] SampleScene MissionPrepSquadSpawner not found");

		GameObject temp = new GameObject("__CoverArenaUiCopyRoot");
		SceneManager.MoveGameObjectToScene(temp, _sample);
		canvas.transform.SetParent(temp.transform, true);
		if (eventSystem != null)
			eventSystem.transform.SetParent(temp.transform, true);
		missionSpawner.transform.SetParent(temp.transform, true);
		if (unitSpawner != null)
			unitSpawner.transform.SetParent(temp.transform, true);

		GameObject clone = UnityEngine.Object.Instantiate(temp);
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
				UnityEngine.Object.DestroyImmediate(straySceneSpawner, true);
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
			throw new InvalidOperationException("[CoverTestArena] Copied InventoryScreenBindings missing");
		if (unitPanel == null || groundPanel == null)
			throw new InvalidOperationException("[CoverTestArena] Copied inventory panels missing");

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
	private static int BuildNavMeshAndTacticalWorld(GameObject _arenaRoot)
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		NavMeshSurface surface = _arenaRoot.AddComponent<NavMeshSurface>();
		surface.collectObjects = CollectObjects.All;
		surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
		surface.layerMask = ~0;
		Physics.SyncTransforms();
		surface.BuildNavMesh();
		long navMeshMs = watch.ElapsedMilliseconds;
		NavMeshData data = surface.navMeshData;
		if (data == null)
			throw new InvalidOperationException("[CoverTestArena] NavMeshSurface produced no NavMeshData");
		AssetDatabase.CreateAsset(data, c_NavMeshAssetPath);
		surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath);
		EditorUtility.SetDirty(surface);

		GameObject worldGo = new GameObject("TacticalWorld");
		worldGo.transform.SetParent(_arenaRoot.transform, false);
		TacticalWorld world = worldGo.AddComponent<TacticalWorld>();
		TacticalWorldProfile profile = AssetDatabase.LoadAssetAtPath<TacticalWorldProfile>(c_WorldProfilePath);
		if (profile == null)
			throw new InvalidOperationException("[CoverTestArena] Missing world profile: " + c_WorldProfilePath);
		world.AssignProfile(profile);
		world.SetBakeBounds(new Bounds(new Vector3(0f, 1f, 0f), new Vector3(ArenaCoverSpec.ArenaGroundWidth, 4f, ArenaCoverSpec.ArenaGroundDepth)), true);
		world.SetEnableZoneTacticalIntegration(true);

		GameObject occupancyHost = new GameObject("CoverOccupancyBoard");
		occupancyHost.transform.SetParent(worldGo.transform, false);

		watch.Restart();
		int zones = TacticalWorldBaker.Bake(world);
		long zoneBakeMs = watch.ElapsedMilliseconds;
		int wallZones = 0;
		int openingZones = 0;
		int windowZones = 0;
		int cornerZones = 0;
		int obstacleZones = 0;
		int edgeZones = 0;
		for (int i = 0; i < world.Zones.Count; i++)
		{
			switch (world.Zones[i].GeometryType)
			{
				case ProtectionZoneType.Wall: wallZones++; break;
				case ProtectionZoneType.Opening: openingZones++; break;
				case ProtectionZoneType.Window: windowZones++; break;
				case ProtectionZoneType.Corner: cornerZones++; break;
				case ProtectionZoneType.Obstacle: obstacleZones++; break;
				case ProtectionZoneType.Edge: edgeZones++; break;
			}
		}

		EditorUtility.SetDirty(world);
		Debug.Log("[CoverTestArena] baked zones=" + zones + " wall=" + wallZones + " opening=" + openingZones +
			" window=" + windowZones + " corner=" + cornerZones + " obstacle=" + obstacleZones + " edge=" + edgeZones +
			" navMeshMs=" + navMeshMs + " zoneBakeMs=" + zoneBakeMs +
			" navReachable=" + TacticalWorldBaker.NavMeshReachable(world.ResolveWorldBakeBounds()));
		return zones;
	}
	#endregion

	#region Helpers
	private static void ValidateCoverPlacement(Transform _arenaRoot)
	{
		const int coverProbeMask = (1 << 0) | (1 << 9) | (1 << 11);
		const float probeBottomY = 0.30f;
		const float probeTopY = 1.50f;
		Physics.SyncTransforms();
		ArenaCoverPiece[] pieces = _arenaRoot.GetComponentsInChildren<ArenaCoverPiece>(true);
		var violations = new List<string>(8);
		int checkedCount = 0;
		float probeTravel = CoverSlotSpec.OpenApproachDepth - CoverSlotSpec.Standoff - CoverSlotSpec.CapsuleRadius;
		var normals = new List<Vector3>(4);
		for (int i = 0; i < pieces.Length; i++)
		{
			ArenaCoverPiece piece = pieces[i];
			if (piece == null || !IsFreeStandingCover(piece.PieceKind))
				continue;
			checkedCount++;
			bool hasBounds = false;
			Bounds bounds = default;
			Collider[] colliders = piece.GetComponentsInChildren<Collider>(true);
			for (int c = 0; c < colliders.Length; c++)
			{
				if (colliders[c] == null)
					continue;
				if (!hasBounds)
				{
					bounds = colliders[c].bounds;
					hasBounds = true;
				}
				else
				{
					bounds.Encapsulate(colliders[c].bounds);
				}
			}

			if (!hasBounds)
			{
				violations.Add(piece.name + ": no collider bounds");
				continue;
			}

			CollectPlacementProbeNormals(piece, normals);
			bool anyOpen = false;
			for (int n = 0; n < normals.Count; n++)
			{
				Vector3 normal = normals[n];
				Vector3 extents = bounds.extents;
				float halfSupport = Mathf.Abs(normal.x) * extents.x + Mathf.Abs(normal.z) * extents.z;
				Vector3 facePoint = new Vector3(
					bounds.center.x + normal.x * halfSupport,
					0f,
					bounds.center.z + normal.z * halfSupport);
				Vector3 anchor = facePoint + normal * CoverSlotSpec.Standoff;
				anchor.y = 0f;
				Vector3 bottom = anchor + Vector3.up * probeBottomY;
				Vector3 top = anchor + Vector3.up * probeTopY;
				bool blocked = Physics.CheckCapsule(bottom, top, CoverSlotSpec.CapsuleRadius, coverProbeMask, QueryTriggerInteraction.Ignore);
				if (!blocked && probeTravel > 0f)
				{
					blocked = Physics.CapsuleCast(bottom, top, CoverSlotSpec.CapsuleRadius, normal, out _,
						probeTravel, coverProbeMask, QueryTriggerInteraction.Ignore);
				}
				if (!blocked)
				{
					anyOpen = true;
					break;
				}
			}

			if (!anyOpen)
				violations.Add(piece.name + " kind=" + piece.PieceKind + " pos=" + piece.transform.position +
					": no open approach side (need free depth " + CoverSlotSpec.OpenApproachDepth.ToString("F2") + " m)");
		}

		if (violations.Count > 0)
		{
			var builder = new StringBuilder();
			builder.Append("[CoverTestArena] cover placement violations: ").Append(violations.Count);
			for (int i = 0; i < violations.Count; i++)
				builder.Append("\n  ").Append(violations[i]);
			Debug.LogError(builder.ToString());
			throw new InvalidOperationException("CoverTestArena cover placement validation failed: " + violations.Count + " violations");
		}

		Debug.Log("[CoverTestArena] cover placement validated: " + checkedCount + " free-standing covers face open approaches");
	}

	private static bool IsFreeStandingCover(ArenaCoverPiece.Kind _kind)
	{
		switch (_kind)
		{
			case ArenaCoverPiece.Kind.StandingAimFence:
			case ArenaCoverPiece.Kind.StandingFence:
			case ArenaCoverPiece.Kind.Obstacle:
			case ArenaCoverPiece.Kind.Vehicle:
			case ArenaCoverPiece.Kind.Column:
				return true;
			default:
				return false;
		}
	}

	private static void CollectPlacementProbeNormals(ArenaCoverPiece _piece, List<Vector3> _normals)
	{
		_normals.Clear();
		Vector3 right = FlattenDirection(_piece.transform.right);
		Vector3 forward = FlattenDirection(_piece.transform.forward);
		switch (_piece.PieceKind)
		{
			case ArenaCoverPiece.Kind.StandingAimFence:
			case ArenaCoverPiece.Kind.StandingFence:
				_normals.Add(forward);
				_normals.Add(-forward);
				break;
			default:
				_normals.Add(right);
				_normals.Add(-right);
				_normals.Add(forward);
				_normals.Add(-forward);
				break;
		}
	}

	private static Vector3 FlattenDirection(Vector3 _direction)
	{
		_direction.y = 0f;
		return _direction.sqrMagnitude > 0.0001f ? _direction.normalized : Vector3.forward;
	}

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
			throw new InvalidOperationException("[CoverTestArena] Scene GUID missing: " + c_TargetScenePath);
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

	private static void SetObjectReference(SerializedObject _so, string _name, UnityEngine.Object _value)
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
