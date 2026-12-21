using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Scene-level contract for the primitive-cover test arena:
/// copied UI canvas, full RTS wiring, primitive-only geometry, baked zones and build settings.
/// </summary>
public sealed class CoverTestArenaSceneTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverTestArena.unity";

	[Test]
	public void CoverArenaScene_HasPrimitiveCover_NavMeshZones_AndRtsWiring()
	{
		bool opened = false;
		Scene scene = SceneManager.GetSceneByPath(c_ScenePath);
		if (!scene.IsValid() || !scene.isLoaded)
		{
			scene = EditorSceneManager.OpenScene(c_ScenePath, OpenSceneMode.Additive);
			opened = true;
		}

		try
		{
			AssertNoMissingScripts(scene);

			GameObject[] roots = scene.GetRootGameObjects();
			CoverTestArenaController controller = FindInScene<CoverTestArenaController>(roots);
			CombatTestArenaSpawner spawner = FindInScene<CombatTestArenaSpawner>(roots);
			RtsUnitSelectionManager selection = FindInScene<RtsUnitSelectionManager>(roots);
			RtsSceneFlyCameraController flyCamera = FindInScene<RtsSceneFlyCameraController>(roots);
			NavMeshSurface navSurface = FindInScene<NavMeshSurface>(roots);
			TacticalWorld world = FindInScene<TacticalWorld>(roots);
			InventoryScreenBindings inventoryBindings = FindInScene<InventoryScreenBindings>(roots);
			MissionPrepScreenBindings missionBindings = FindInScene<MissionPrepScreenBindings>(roots);
			MissionPrepScreenController missionController = FindInScene<MissionPrepScreenController>(roots);
			MissionPrepLoadoutCoordinator loadoutCoordinator = FindInScene<MissionPrepLoadoutCoordinator>(roots);
			MissionPrepSquadSpawner missionSpawner = FindInScene<MissionPrepSquadSpawner>(roots);
			UnitVisionRegistry visionRegistry = FindInScene<UnitVisionRegistry>(roots);

			Assert.That(controller, Is.Not.Null, "CoverTestArenaController missing");
			Assert.That(spawner, Is.Not.Null, "CombatTestArenaSpawner missing");
			Assert.That(selection, Is.Not.Null, "RtsUnitSelectionManager missing");
			Assert.That(flyCamera, Is.Not.Null, "RtsSceneFlyCameraController missing");
			Assert.That(navSurface, Is.Not.Null, "NavMeshSurface missing");
			Assert.That(world, Is.Not.Null, "TacticalWorld missing");
			Assert.That(inventoryBindings, Is.Not.Null, "InventoryScreenBindings missing");
			Assert.That(missionBindings, Is.Not.Null, "MissionPrepScreenBindings missing");
			Assert.That(missionController, Is.Not.Null, "MissionPrepScreenController missing");
			Assert.That(loadoutCoordinator, Is.Not.Null, "MissionPrepLoadoutCoordinator missing");
			Assert.That(missionSpawner, Is.Not.Null, "MissionPrepSquadSpawner missing");
			Assert.That(visionRegistry, Is.Not.Null, "UnitVisionRegistry missing");

			// Camera + fly controller.
			Camera mainCamera = flyCamera.GetComponent<Camera>();
			Assert.That(mainCamera, Is.Not.Null);
			Assert.That(mainCamera.CompareTag("MainCamera"), Is.True);
			AssertReferenceInScene(scene, flyCamera, "m_Camera", mainCamera);
			AssertSerializedBool(flyCamera, "m_ClampHorizontalBounds", true);
			Vector3 cameraStart = mainCamera.transform.position;
			Bounds flyBounds = GetSerializedBounds(flyCamera, "m_WorldBounds");
			float padding = GetSerializedFloat(flyCamera, "m_BoundsPadding", 8f);
			Assert.That(cameraStart.x, Is.InRange(flyBounds.min.x - padding, flyBounds.max.x + padding));
			Assert.That(cameraStart.z, Is.InRange(flyBounds.min.z - padding, flyBounds.max.z + padding));
			Assert.That(GetSerializedFloat(flyCamera, "m_MinFlightY", 0f), Is.GreaterThanOrEqualTo(2f));
			Assert.That(GetSerializedFloat(flyCamera, "m_MaxFlightY", 0f), Is.GreaterThanOrEqualTo(cameraStart.y));

			// RTS selection manager uses camera, layers and copied inventory.
			AssertReferenceInScene(scene, selection, "m_SelectionCamera", mainCamera);
			AssertReferenceInScene(scene, selection, "m_InventoryBindings", inventoryBindings);
			InventoryPanelView unitPanel = FindNamed<InventoryPanelView>(roots, "RuntimeUnitInventoryPanel");
			InventoryPanelView groundPanel = FindNamed<InventoryPanelView>(roots, "RuntimeGroundOrPartnerPanel");
			Assert.That(unitPanel, Is.Not.Null, "copied unit inventory panel missing");
			Assert.That(groundPanel, Is.Not.Null, "copied ground inventory panel missing");
			AssertReferenceInScene(scene, selection, "m_CharacterInventoryPanel", unitPanel);
			AssertReferenceInScene(scene, selection, "m_GroundPanel", groundPanel);
			Assert.That(GetSerializedInt(selection, "m_SelectionRaycastMask"), Is.EqualTo(128));
			Assert.That(GetSerializedInt(selection, "m_CommandGroundMask"), Is.EqualTo(64));
			Assert.That(GetSerializedBool(selection, "m_SelectFirstPlayerUnitOnStart", true), Is.False);
			Assert.That(GetObjectReference(selection, "m_DestinationMarkerPrefab"), Is.Not.Null);
			Assert.That(GetObjectReference(selection, "m_GrenadeThrowData"), Is.Not.Null);

			// Controller + spawner.
			AssertReferenceInScene(scene, controller, "m_Spawner", spawner);
			AssertReferenceInScene(scene, controller, "m_Camera", mainCamera);
			Assert.That(GetSerializedBool(spawner, "m_SpawnOnStart", true), Is.False);
			Assert.That(GetSerializedBool(spawner, "m_AutoSpawnEnabled", true), Is.False);
			Assert.That(GetSerializedBool(spawner, "m_DisableAutoAttackOnSpawn", false), Is.True);
			Assert.That(GetObjectReference(spawner, "m_UnitPrefab"), Is.Not.Null);
			Assert.That(GetObjectReference(spawner, "m_SpawnedUnitsParent"), Is.Not.Null);
			Assert.That(GetSerializedArraySize(spawner, "m_EnemyFillKits"), Is.GreaterThan(0));
			Assert.That(GetSerializedArraySize(spawner, "m_NeutralTemplates"), Is.GreaterThan(0));

			// NavMesh + baked protection zones.
			Assert.That(navSurface.navMeshData, Is.Not.Null, "NavMeshSurface has no baked NavMeshData");
			Assert.That(world.EnableZoneTacticalIntegration, Is.True);
			Assert.That(world.Zones.Count, Is.GreaterThan(0), "TacticalWorld has no baked zones");
			bool hasWall = false;
			bool hasCorner = false;
			bool hasObstacle = false;
			int openingZones = 0;
			int windowZones = 0;
			int crouchCoverZones = 0;
			for (int i = 0; i < world.Zones.Count; i++)
			{
				BakedProtectionZoneRecord zone = world.Zones[i];
				if (zone.GeometryType == ProtectionZoneType.Wall) hasWall = true;
				if (zone.GeometryType == ProtectionZoneType.Opening) openingZones++;
				if (zone.GeometryType == ProtectionZoneType.Window) windowZones++;
				if (zone.GeometryType == ProtectionZoneType.Corner) hasCorner = true;
				if (zone.GeometryType == ProtectionZoneType.Obstacle) hasObstacle = true;
				if (zone.GeometryType == ProtectionZoneType.Wall &&
				    Mathf.Abs(zone.ProtectionHeight - ArenaCoverSpec.CrouchCoverHeight) <= 0.01f)
					crouchCoverZones++;
				Assert.That(zone.Center.z, Is.GreaterThan(-50f), "staging platform must not be in cover bake");
			}

			Assert.That(hasWall, Is.True, "no Wall zones baked");
			Assert.That(openingZones, Is.EqualTo(2), "door and empty window openings must bake two Opening zones");
			Assert.That(windowZones, Is.EqualTo(0), "empty window has no glass pane, so no Window zones expected");
			Assert.That(hasCorner, Is.True, "no Corner zones baked");
			Assert.That(hasObstacle, Is.True, "window sill obstacle zone expected");
			Assert.That(crouchCoverZones, Is.EqualTo(8), "each of the 4 crouch cover fences must bake 2 wall zones");
			Assert.That(world.ResolveWorldBakeBounds().Contains(new Vector3(0f, 0f, -800f)), Is.False);

			// Primitive cover pieces and spec values.
			List<ArenaCoverPiece> pieces = new List<ArenaCoverPiece>();
			List<MeshFilter> meshFilters = new List<MeshFilter>();
			List<CombatTestSpawnMarker> markers = new List<CombatTestSpawnMarker>();
			for (int i = 0; i < roots.Length; i++)
			{
				pieces.AddRange(roots[i].GetComponentsInChildren<ArenaCoverPiece>(true));
				meshFilters.AddRange(roots[i].GetComponentsInChildren<MeshFilter>(true));
				markers.AddRange(roots[i].GetComponentsInChildren<CombatTestSpawnMarker>(true));
			}

			int crouchCovers = 0;
			int fullCoverFences = 0;
			int wallDoors = 0;
			int wallWindows = 0;
			int corners = 0;
			int perimeter = 0;
			int transparentPanes = 0;
			for (int i = 0; i < pieces.Count; i++)
			{
				ArenaCoverPiece piece = pieces[i];
				switch (piece.PieceKind)
				{
					case ArenaCoverPiece.Kind.CrouchCover:
						crouchCovers++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.CrouchCoverHeight).Within(0.001f));
						Assert.That(ArenaCoverSpec.IsCrouchCover(piece.Height), Is.True,
							"crouch cover must stay inside the firing cover band");
						break;
					case ArenaCoverPiece.Kind.FullCoverFence:
						fullCoverFences++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.FullCoverFenceHeight).Within(0.001f));
						Assert.That(ArenaCoverSpec.IsPracticalFullCover(piece.Height), Is.True,
							"full cover fence must hide standing and block over-fire");
						break;
					case ArenaCoverPiece.Kind.TallWall:
						Assert.That(ArenaCoverSpec.IsFullCover(piece.Height), Is.True);
						break;
					case ArenaCoverPiece.Kind.WallDoor:
						wallDoors++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						Assert.That(ArenaCoverSpec.IsFullCover(piece.Height), Is.True);
						break;
					case ArenaCoverPiece.Kind.WallWindow:
						wallWindows++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						Assert.That(ArenaCoverSpec.IsFullCover(piece.Height), Is.True);
						break;
					case ArenaCoverPiece.Kind.Corner:
						corners++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.CornerHeight).Within(0.001f));
						Assert.That(ArenaCoverSpec.IsFullCover(piece.Height), Is.True);
						Assert.That(piece.Width, Is.GreaterThanOrEqualTo(ArenaCoverSpec.CornerMinArmLength));
						break;
					case ArenaCoverPiece.Kind.Perimeter:
						perimeter++;
						Assert.That(ArenaCoverSpec.IsFullCover(piece.Height), Is.True);
						break;
				}

				bool isSolid = piece.PieceKind != ArenaCoverPiece.Kind.WallDoor &&
				               piece.PieceKind != ArenaCoverPiece.Kind.WallWindow;
				if (isSolid)
				{
					Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(piece.Height), Is.False,
						$"{piece.name}: solid cover height {piece.Height:F2} m is in a forbidden band");
					Assert.That(ArenaCoverSpec.IsCrouchCover(piece.Height) || ArenaCoverSpec.IsPracticalFullCover(piece.Height),
						Is.True, $"{piece.name}: solid cover height {piece.Height:F2} m is not in a cover class");
				}

				transparentPanes += piece.GetComponentsInChildren<TacticalTransparent>(true).Length;
			}

			Assert.That(crouchCovers, Is.EqualTo(4));
			Assert.That(fullCoverFences, Is.EqualTo(4));
			Assert.That(wallDoors, Is.EqualTo(1));
			Assert.That(wallWindows, Is.EqualTo(1));
			Assert.That(corners, Is.EqualTo(2));
			Assert.That(perimeter, Is.EqualTo(4));
			Assert.That(transparentPanes, Is.EqualTo(0), "window must be an empty opening without glass pane");
			Assert.That(ArenaCoverSpec.IsDoorOpeningValid(ArenaCoverSpec.DoorWidth, ArenaCoverSpec.DoorHeight), Is.True,
				"door must satisfy the minimum opening size");
			Assert.That(ArenaCoverSpec.IsWindowOpeningValid(
				ArenaCoverSpec.WindowOpeningWidth, ArenaCoverSpec.WindowSillHeight, ArenaCoverSpec.WindowOpeningTopHeight), Is.True,
				"window must satisfy the minimum opening size");

			Assert.That(meshFilters.Count, Is.GreaterThanOrEqualTo(25));
			for (int i = 0; i < meshFilters.Count; i++)
			{
				MeshFilter filter = meshFilters[i];
				if (filter == null || filter.sharedMesh == null)
					continue;
				Assert.That(filter.sharedMesh.name, Is.EqualTo("Cube"), "arena geometry must use built-in primitives only: " + filter.name);
			}

			// Spawn markers.
			int playerMarkers = 0;
			int enemyMarkers = 0;
			int neutralMarkers = 0;
			for (int i = 0; i < markers.Count; i++)
			{
				if (markers[i].Side == CombatTestSpawnMarker.MarkerSide.Player) playerMarkers++;
				else if (markers[i].Side == CombatTestSpawnMarker.MarkerSide.Enemy) enemyMarkers++;
				else neutralMarkers++;
			}

			Assert.That(playerMarkers, Is.EqualTo(10));
			Assert.That(enemyMarkers, Is.EqualTo(10));
			Assert.That(neutralMarkers, Is.EqualTo(20));

			// Copied UI canvas references.
			Transform inventoryRoot = FindTransformNamed(scene, "InventoryRoot");
			Assert.That(inventoryRoot, Is.Not.Null, "InventoryRoot missing in copied UI canvas");
			AssertReferenceInScene(scene, inventoryBindings, "m_InventoryCanvasRoot", inventoryRoot.gameObject);
			Assert.That(GetObjectReference(inventoryBindings, "m_InventoryTitleText"), Is.Not.Null);
			AssertReferenceInScene(scene, missionBindings, "m_MissionPrepCanvasRoot", missionController.gameObject);
			AssertReferenceInScene(scene, missionBindings, "m_ScreenController", missionController);
			AssertReferenceInScene(scene, missionController, "m_SquadSpawner", missionSpawner);
			AssertReferenceInScene(scene, missionController, "m_LoadoutCoordinator", loadoutCoordinator);
			Assert.That(GetObjectReference(missionController, "m_UnitList"), Is.Not.Null);
			Assert.That(GetObjectReference(missionController, "m_VehicleList"), Is.Not.Null);
			Assert.That(GetObjectReference(missionController, "m_EquipmentPanel"), Is.Not.Null);
			Assert.That(GetObjectReference(missionController, "m_PresetInventoryPanel"), Is.Not.Null);
			Assert.That(GetObjectReference(missionController, "m_AvailableEquipmentPanel"), Is.Not.Null);
			Assert.That(GetObjectReference(missionController, "m_SquadSpawner"), Is.Not.Null);
			Assert.That(GetObjectReference(missionSpawner, "m_UnitPrefab"), Is.Not.Null);
			Assert.That(GetObjectReference(missionSpawner, "m_VehiclePrefab"), Is.Not.Null);
			Assert.That(GetObjectReference(missionSpawner, "m_SpawnedUnitsParent"), Is.Not.Null);
			Assert.That(GetObjectReference(missionSpawner, "m_SpawnAnchor"), Is.Not.Null);
			Assert.That(GetSerializedBool(missionSpawner, "m_SpawnOnStart", true), Is.False);
			Assert.That(loadoutCoordinator, Is.Not.Null);
			Assert.That(GetObjectReference(loadoutCoordinator, "m_PresetCatalog"), Is.Not.Null);
			Assert.That(GetObjectReference(loadoutCoordinator, "m_PresetInventoryPanel"), Is.Not.Null);
			Assert.That(GetObjectReference(loadoutCoordinator, "m_AvailableEquipmentPanel"), Is.Not.Null);

			Transform unitSpawner = FindTransformNamed(scene, "UnitSpawner");
			Assert.That(unitSpawner, Is.Not.Null, "mission prep UnitSpawner missing");
			Assert.That(missionSpawner.transform.position.z, Is.LessThan(-700f), "mission prep roster must be staged far from arena");
			Assert.That(unitSpawner.position.z, Is.LessThan(-700f), "mission prep spawn points must be staged far from arena");
			Transform staging = FindTransformNamed(scene, "StagingPlatform");
			Assert.That(staging, Is.Not.Null);
			Assert.That(staging.position.z, Is.LessThan(-700f));

			// No pack/3D donor scene assets referenced; build settings point to this scene.
			AssertNoPolygonMilitaryAssetsInSceneYaml(scene);
			bool inBuildSettings = false;
			string sceneGuid = AssetDatabase.AssetPathToGUID(c_ScenePath);
			EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
			for (int i = 0; i < buildScenes.Length; i++)
			{
				if (buildScenes[i].path != c_ScenePath)
					continue;
				inBuildSettings = buildScenes[i].enabled;
				Assert.That(buildScenes[i].guid.ToString(), Is.EqualTo(sceneGuid), "build settings scene GUID is invalid");
			}

			Assert.That(inBuildSettings, Is.True, "CoverTestArena must be enabled in EditorBuildSettings");
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
	}

	[Test]
	public void WindowOpening_AllowsStandingFire_ThroughEmptyOpening()
	{
		bool opened = false;
		Scene scene = SceneManager.GetSceneByPath(c_ScenePath);
		if (!scene.IsValid() || !scene.isLoaded)
		{
			scene = EditorSceneManager.OpenScene(c_ScenePath, OpenSceneMode.Additive);
			opened = true;
		}

		try
		{
			GameObject[] roots = scene.GetRootGameObjects();
			Transform wallWindow = FindTransformNamed(scene, "Wall_Window");
			Assert.That(wallWindow, Is.Not.Null, "Wall_Window missing");
			Assert.That(wallWindow.position.x, Is.EqualTo(10f).Within(0.01f));
			Assert.That(wallWindow.position.z, Is.EqualTo(10f).Within(0.01f));
			Assert.That(FindTransformNamed(scene, "Window_Pane"), Is.Null, "window must have no glass pane");
			for (int i = 0; i < roots.Length; i++)
			{
				Assert.That(roots[i].GetComponentsInChildren<TacticalTransparent>(true).Length, Is.EqualTo(0),
					"no TacticalTransparent glass pane expected in the arena");
			}

			Physics.SyncTransforms();
			// Standing Aiming muzzle/sight and standing eye pass through the 1.2 m wide x 0.75..1.95 m opening.
			AssertOpeningClear(ArenaCoverSpec.StandAimingMuzzleHeight, "standing aim muzzle");
			AssertOpeningClear(ArenaCoverSpec.StandAimingSightHeight, "standing aim sight");
			AssertOpeningClear(ArenaCoverSpec.ObservationEyeHeight, "standing eye");
			AssertOpeningBlockedBy(0.5f, "Window_Sill");
			AssertOpeningBlockedBy(2.2f, "Window_Lintel");
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
	}

	private static void AssertOpeningClear(float _height, string _label)
	{
		Vector3 origin = new Vector3(10f, _height, 8.6f);
		RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.forward, 2.8f, ~0, QueryTriggerInteraction.Ignore);
		for (int i = 0; i < hits.Length; i++)
		{
			Collider collider = hits[i].collider;
			if (collider == null || collider.GetComponentInParent<ArenaCoverPiece>() == null)
				continue;
			Assert.Fail($"window opening blocked at y={_height:F3} ({_label}) by {collider.name} at z={hits[i].point.z:F2}");
		}
	}

	private static void AssertOpeningBlockedBy(float _height, string _expectedCollider)
	{
		Vector3 origin = new Vector3(10f, _height, 8.6f);
		RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.forward, 2.8f, ~0, QueryTriggerInteraction.Ignore);
		string found = null;
		for (int i = 0; i < hits.Length; i++)
		{
			Collider collider = hits[i].collider;
			if (collider == null || collider.GetComponentInParent<ArenaCoverPiece>() == null)
				continue;
			found = collider.name;
			break;
		}

		Assert.That(found, Is.EqualTo(_expectedCollider),
			$"expected {_expectedCollider} to block the window at y={_height:F3}");
	}

	private static void AssertNoMissingScripts(Scene _scene)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Component[] components = roots[i].GetComponentsInChildren<Component>(true);
			for (int c = 0; c < components.Length; c++)
				Assert.That(components[c], Is.Not.Null, "Missing script component under " + roots[i].name);
		}
	}

	private static void AssertNoPolygonMilitaryAssetsInSceneYaml(Scene _scene)
	{
		string path = _scene.path;
		Assert.That(File.Exists(path), Is.True);
		string text = File.ReadAllText(path);
		var matches = Regex.Matches(text, @"guid:\s*([0-9a-f]{32})");
		var seen = new HashSet<string>();
		for (int i = 0; i < matches.Count; i++)
		{
			string guid = matches[i].Groups[1].Value;
			if (!seen.Add(guid))
				continue;
			string assetPath = AssetDatabase.GUIDToAssetPath(guid);
			if (string.IsNullOrEmpty(assetPath))
				continue;
			Assert.That(assetPath.StartsWith("Assets/Polygon"), Is.False,
				"Scene must not reference pack assets: " + assetPath);
		}
	}

	private static T FindInScene<T>(GameObject[] _roots) where T : Component
	{
		for (int i = 0; i < _roots.Length; i++)
		{
			T component = _roots[i].GetComponentInChildren<T>(true);
			if (component != null)
				return component;
		}

		return null;
	}

	private static T FindNamed<T>(GameObject[] _roots, string _name) where T : Component
	{
		for (int i = 0; i < _roots.Length; i++)
		{
			Transform[] children = _roots[i].GetComponentsInChildren<Transform>(true);
			for (int c = 0; c < children.Length; c++)
			{
				if (children[c].name != _name)
					continue;
				T component = children[c].GetComponent<T>();
				if (component != null)
					return component;
			}
		}

		return null;
	}

	private static Transform FindTransformNamed(Scene _scene, string _name)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int c = 0; c < children.Length; c++)
			{
				if (children[c].name == _name)
					return children[c];
			}
		}

		return null;
	}

	private static SerializedProperty GetProperty(Object _target, string _name)
	{
		SerializedObject so = new SerializedObject(_target);
		SerializedProperty property = so.FindProperty(_name);
		Assert.That(property, Is.Not.Null, $"Property '{_name}' not found on {_target.name}");
		return property;
	}

	private static Object GetObjectReference(Object _target, string _name)
	{
		return GetProperty(_target, _name).objectReferenceValue;
	}

	private static int GetSerializedInt(Object _target, string _name)
	{
		return GetProperty(_target, _name).intValue;
	}

	private static int GetSerializedArraySize(Object _target, string _name)
	{
		return GetProperty(_target, _name).arraySize;
	}

	private static bool GetSerializedBool(Object _target, string _name, bool _default)
	{
		SerializedObject so = new SerializedObject(_target);
		SerializedProperty property = so.FindProperty(_name);
		return property != null ? property.boolValue : _default;
	}

	private static float GetSerializedFloat(Object _target, string _name, float _default)
	{
		SerializedObject so = new SerializedObject(_target);
		SerializedProperty property = so.FindProperty(_name);
		return property != null ? property.floatValue : _default;
	}

	private static Bounds GetSerializedBounds(Object _target, string _name)
	{
		return GetProperty(_target, _name).boundsValue;
	}

	private static void AssertSerializedBool(Object _target, string _name, bool _expected)
	{
		Assert.That(GetSerializedBool(_target, _name, !_expected), Is.EqualTo(_expected), _name);
	}

	private static void AssertReferenceInScene(Scene _scene, Object _target, string _propertyName, Object _expected)
	{
		SerializedProperty property = GetProperty(_target, _propertyName);
		Assert.That(property.objectReferenceValue, Is.Not.Null, $"{_propertyName} is not assigned");
		Assert.That(property.objectReferenceValue, Is.SameAs(_expected), $"{_propertyName} points to another object");
		AssertObjectInScene(_scene, property.objectReferenceValue, _propertyName);
	}

	private static void AssertObjectInScene(Scene _scene, Object _value, string _label)
	{
		if (_value == null || AssetDatabase.Contains(_value))
			return;
		GameObject go = _value as GameObject;
		if (go != null)
		{
			Assert.That(go.scene, Is.EqualTo(_scene), _label + " references another scene");
			return;
		}
		Component component = _value as Component;
		if (component != null)
			Assert.That(component.gameObject.scene, Is.EqualTo(_scene), _label + " references another scene");
	}
}
