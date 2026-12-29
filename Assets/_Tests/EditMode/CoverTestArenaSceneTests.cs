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
			bool hasOpening = false;
			bool hasWindow = false;
			bool hasCorner = false;
			bool hasObstacle = false;
			int wallZones = 0;
			int openingZones = 0;
			int windowZones = 0;
			int cornerZones = 0;
			int obstacleZones = 0;
			int edgeZones = 0;
			int narrowOpeningZones = 0;
			int hallOpeningZones = 0;
			for (int i = 0; i < world.Zones.Count; i++)
			{
				BakedProtectionZoneRecord zone = world.Zones[i];
				switch (zone.GeometryType)
				{
					case ProtectionZoneType.Wall:
						hasWall = true;
						wallZones++;
						break;
					case ProtectionZoneType.Opening:
						hasOpening = true;
						openingZones++;
						if (Mathf.Abs(zone.Width - ArenaCoverSpec.RoomDoorWidth) < 0.01f) narrowOpeningZones++;
						else if (Mathf.Abs(zone.Width - ArenaCoverSpec.HallOpeningWidth) < 0.01f) hallOpeningZones++;
						Assert.That(IsFullProtection(zone), Is.False, "door opening must not claim full cover protection: Z" + zone.ZoneId);
						break;
					case ProtectionZoneType.Window:
						hasWindow = true;
						windowZones++;
						Assert.That(IsFullProtection(zone), Is.False, "window must not claim full cover protection: Z" + zone.ZoneId);
						break;
					case ProtectionZoneType.Corner:
						hasCorner = true;
						cornerZones++;
						break;
					case ProtectionZoneType.Obstacle:
						hasObstacle = true;
						obstacleZones++;
						break;
					case ProtectionZoneType.Edge:
						edgeZones++;
						break;
				}
				Assert.That(zone.Center.z, Is.GreaterThan(-50f), "staging platform must not be in cover bake");
			}

			Assert.That(hasWall, Is.True, "no Wall zones baked");
			Assert.That(hasOpening, Is.True, "no Opening zones baked (door expected)");
			Assert.That(hasWindow, Is.True, "no Window zones baked (window expected)");
			Assert.That(hasCorner, Is.True, "no Corner zones baked");
			Assert.That(hasObstacle, Is.True, "no Obstacle zones baked (crates expected)");
			Assert.That(world.Zones.Count, Is.EqualTo(414), "arena zone count after raising former low covers to 1.25");
			Assert.That(wallZones, Is.EqualTo(314), "Wall zone count after raising former low covers to 1.25");
			Assert.That(openingZones, Is.EqualTo(13), "exactly one Opening per arena door");
			Assert.That(narrowOpeningZones, Is.EqualTo(11));
			Assert.That(hallOpeningZones, Is.EqualTo(2));
			Assert.That(windowZones, Is.EqualTo(8), "exactly one Window per arena window");
			Assert.That(cornerZones, Is.EqualTo(59), "Corner zone count after raising former low covers to 1.25");
			Assert.That(obstacleZones, Is.EqualTo(20), "reworked Obstacle zone count (14 room crates + 6 corridor door crates)");
			Assert.That(edgeZones, Is.EqualTo(0), "marker calibration removes Edge jamb zones");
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

			int standingAimFences = 0;
			int standingFences = 0;
			int tallWalls = 0;
			int wallDoors = 0;
			int wallWindows = 0;
			int corners = 0;
			int perimeter = 0;
			int obstacles = 0;
			int vehicles = 0;
			int partials = 0;
			int columns = 0;
			int narrowDoors = 0;
			int hallDoors = 0;
			int transparentPanes = 0;
			for (int i = 0; i < pieces.Count; i++)
			{
				ArenaCoverPiece piece = pieces[i];
				Assert.That(ArenaCoverSpec.IsStandaloneSolidForbiddenBand(piece.Height), Is.False,
					"forbidden standalone cover height: " + piece.name + " h=" + piece.Height);
				switch (piece.PieceKind)
				{
					case ArenaCoverPiece.Kind.StandingAimFence:
						standingAimFences++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.StandingAimCoverHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.StandingFence:
						standingFences++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.StandingFenceHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.TallWall:
						tallWalls++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.WallDoor:
						wallDoors++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						if (Mathf.Abs(piece.Width - ArenaCoverSpec.HallOpeningWidth) < 0.001f)
							hallDoors++;
						else
						{
							narrowDoors++;
							Assert.That(piece.Width, Is.EqualTo(ArenaCoverSpec.RoomDoorWidth).Within(0.001f));
						}
						break;
					case ArenaCoverPiece.Kind.WallWindow:
						wallWindows++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						Assert.That(piece.Width, Is.EqualTo(ArenaCoverSpec.WindowOpeningWidth).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.Corner:
						corners++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.CornerHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.Perimeter:
						perimeter++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.PerimeterHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.Obstacle:
						obstacles++;
						Assert.That(piece.Height == ArenaCoverSpec.StandingAimCoverHeight || piece.Height == ArenaCoverSpec.StandingFenceHeight,
							Is.True, "crate height must be a second-cover (1.25) or standing (1.75) prototype height");
						break;
					case ArenaCoverPiece.Kind.Vehicle:
						vehicles++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.VehicleSilhouetteHeight).Within(0.001f));
						Assert.That(piece.Width, Is.EqualTo(ArenaCoverSpec.VehicleSilhouetteWidth).Within(0.001f));
						Assert.That(piece.Thickness, Is.EqualTo(ArenaCoverSpec.VehicleSilhouetteLength).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.Partial:
						partials++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.Column:
						columns++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.ColumnHeight).Within(0.001f));
						Assert.That(piece.Width, Is.EqualTo(ArenaCoverSpec.ColumnWidth).Within(0.001f));
						break;
				}

				transparentPanes += piece.GetComponentsInChildren<TacticalTransparent>(true).Length;
			}

			Assert.That(standingAimFences, Is.EqualTo(19), "former low fences are raised to the 1.25 second-cover band");
			Assert.That(standingFences, Is.EqualTo(20));
			Assert.That(tallWalls, Is.EqualTo(10), "2 hall walls + 8 corridor baffles expected");
			Assert.That(wallDoors, Is.EqualTo(13));
			Assert.That(narrowDoors, Is.EqualTo(11));
			Assert.That(hallDoors, Is.EqualTo(2));
			Assert.That(wallWindows, Is.EqualTo(8));
			Assert.That(corners, Is.EqualTo(8));
			Assert.That(perimeter, Is.EqualTo(4));
			Assert.That(obstacles, Is.EqualTo(20));
			Assert.That(vehicles, Is.EqualTo(4));
			Assert.That(partials, Is.EqualTo(3));
			Assert.That(columns, Is.EqualTo(2));
			Assert.That(transparentPanes, Is.EqualTo(8), "every window pane must carry TacticalTransparent");

			// Every room and the hall has a varied cover set; the hall has the full showcase.
			AssertRoomCover(scene, "Room_W_S", 7, false, false, false);
			AssertRoomCover(scene, "Room_E_S", 7, true, false, false);
			AssertRoomCover(scene, "Room_W_M", 7, true, false, false);
			AssertRoomCover(scene, "Room_E_M", 7, false, true, false);
			AssertRoomCover(scene, "Room_W_N", 7, false, true, false);
			AssertRoomCover(scene, "Room_E_N", 7, true, false, false);
			AssertRoomCover(scene, "Room_CentralHall", 14, true, true, true);

			// Room_W_N has exactly one door: the solid corridor-side wall must stay unbroken.
			Transform cNWestWall = FindTransformNamed(scene, "Wall_X_C_N_West");
			Assert.That(cNWestWall, Is.Not.Null, "X_C_N_West wall missing");
			Assert.That(cNWestWall.GetComponentsInChildren<ArenaCoverPiece>(true).Length, Is.EqualTo(0),
				"Room_W_N must remain a single-door room (no door/window on its center-corridor side)");

			// Corridor clearances (perimeter inner faces at +/-ArenaHalfX).
			BoxCollider baffleWS = FindBoxCollider(scene, "Baffle_W_S");
			BoxCollider baffleWN = FindBoxCollider(scene, "Baffle_W_N");
			BoxCollider baffleES = FindBoxCollider(scene, "Baffle_E_S");
			BoxCollider baffleEN = FindBoxCollider(scene, "Baffle_E_N");
			Assert.That(baffleWS.bounds.min.x, Is.EqualTo(-ArenaCoverSpec.ArenaHalfX + 2.5f).Within(0.01f), "West south baffle clearance");
			Assert.That(baffleES.bounds.max.x, Is.EqualTo(ArenaCoverSpec.ArenaHalfX - 2.5f).Within(0.01f), "East south baffle clearance");
			Assert.That(baffleWN.bounds.max.x, Is.EqualTo(-30.5f - ArenaCoverSpec.WallThickness * 0.5f - 2.5f).Within(0.01f), "West north baffle clearance");
			Assert.That(baffleEN.bounds.min.x, Is.EqualTo(30.5f + ArenaCoverSpec.WallThickness * 0.5f + 2.5f).Within(0.01f), "East north baffle clearance");
			Transform bayDoorW = FindTransformNamed(scene, "Door_W_M_West");
			Assert.That(bayDoorW, Is.Not.Null, "W_M bay door module missing");
			Assert.That(bayDoorW.position.x, Is.EqualTo(-29f).Within(0.01f), "W_M bay wall position");
			Assert.That(ArenaCoverSpec.ArenaHalfX - 29f - ArenaCoverSpec.WallThickness * 0.5f, Is.EqualTo(6.8f).Within(0.01f), "W_M/E_M bay clearance");
			BoxCollider centerBaffle = FindBoxCollider(scene, "Baffle_C_S_E");
			Assert.That(centerBaffle.bounds.min.x, Is.EqualTo(-3f + ArenaCoverSpec.WallThickness * 0.5f + ArenaCoverSpec.CorridorPinchWidth).Within(0.01f),
				"Central corridor pinch clearance");

			// Approved placement rule: a cover piece within 2-3 m beside every door on both sides.
			AssertCoverNearDoor(scene, new Vector3(-30.5f, 0f, -17.5f), true, -30.5f, 1, "W_S west inside");
			AssertCoverNearDoor(scene, new Vector3(-30.5f, 0f, -17.5f), true, -30.5f, -1, "W_S west outside");
			AssertCoverNearDoor(scene, new Vector3(-3f, 0f, -13.5f), true, -3f, -1, "W_S center inside");
			AssertCoverNearDoor(scene, new Vector3(-3f, 0f, -13.5f), true, -3f, 1, "W_S center outside");
			AssertCoverNearDoor(scene, new Vector3(3f, 0f, -16.5f), true, 3f, 1, "E_S center inside");
			AssertCoverNearDoor(scene, new Vector3(3f, 0f, -16.5f), true, 3f, -1, "E_S center outside");
			AssertCoverNearDoor(scene, new Vector3(30.5f, 0f, -17f), true, 30.5f, -1, "E_S east inside");
			AssertCoverNearDoor(scene, new Vector3(30.5f, 0f, -17f), true, 30.5f, 1, "E_S east outside");
			AssertCoverNearDoor(scene, new Vector3(-29f, 0f, 4f), true, -29f, 1, "W_M west inside");
			AssertCoverNearDoor(scene, new Vector3(-29f, 0f, 4f), true, -29f, -1, "W_M west outside");
			AssertCoverNearDoor(scene, new Vector3(29f, 0f, -4f), true, 29f, -1, "E_M east inside");
			AssertCoverNearDoor(scene, new Vector3(29f, 0f, -4f), true, 29f, 1, "E_M east outside");
			AssertCoverNearDoor(scene, new Vector3(-30.5f, 0f, 18f), true, -30.5f, 1, "W_N west inside");
			AssertCoverNearDoor(scene, new Vector3(-30.5f, 0f, 18f), true, -30.5f, -1, "W_N west outside");
			AssertCoverNearDoor(scene, new Vector3(30.5f, 0f, 20f), true, 30.5f, -1, "E_N east inside");
			AssertCoverNearDoor(scene, new Vector3(30.5f, 0f, 20f), true, 30.5f, 1, "E_N east outside");
			AssertCoverNearDoor(scene, new Vector3(3f, 0f, 14f), true, 3f, 1, "E_N center inside");
			AssertCoverNearDoor(scene, new Vector3(3f, 0f, 14f), true, 3f, -1, "E_N center outside");
			AssertCoverNearDoor(scene, new Vector3(-12.5f, 0f, -4f), true, -12.5f, 1, "Hall W inside");
			AssertCoverNearDoor(scene, new Vector3(-12.5f, 0f, -4f), true, -12.5f, -1, "Hall W outside");
			AssertCoverNearDoor(scene, new Vector3(12.5f, 0f, 4f), true, 12.5f, -1, "Hall E inside");
			AssertCoverNearDoor(scene, new Vector3(12.5f, 0f, 4f), true, 12.5f, 1, "Hall E outside");
			AssertCoverNearDoor(scene, new Vector3(0f, 0f, -10f), false, -10f, 1, "Hall S inside");
			AssertCoverNearDoor(scene, new Vector3(0f, 0f, -10f), false, -10f, -1, "Hall S outside");
			AssertCoverNearDoor(scene, new Vector3(0f, 0f, 10f), false, 10f, -1, "Hall N inside");
			AssertCoverNearDoor(scene, new Vector3(0f, 0f, 10f), false, 10f, 1, "Hall N outside");

			Assert.That(meshFilters.Count, Is.GreaterThanOrEqualTo(150));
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
	public void FreeStandingCovers_HaveAtLeastOneOpenApproachSide()
	{
		const string scenePath = c_ScenePath;
		bool opened = false;
		Scene scene = SceneManager.GetSceneByPath(scenePath);
		if (!scene.IsValid() || !scene.isLoaded)
		{
			scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
			opened = true;
		}

		try
		{
			Physics.SyncTransforms();
			GameObject[] roots = scene.GetRootGameObjects();
			var pieces = new List<ArenaCoverPiece>(96);
			for (int r = 0; r < roots.Length; r++)
				pieces.AddRange(roots[r].GetComponentsInChildren<ArenaCoverPiece>(true));
			var normals = new List<Vector3>(4);
			int checkedCount = 0;
			const int coverProbeMask = (1 << 0) | (1 << 9) | (1 << 11);
			float probeTravel = CoverSlotSpec.OpenApproachDepth - CoverSlotSpec.Standoff - CoverSlotSpec.CapsuleRadius;
			for (int i = 0; i < pieces.Count; i++)
			{
				ArenaCoverPiece piece = pieces[i];
				if (piece == null || !IsFreeStandingCover(piece.PieceKind))
					continue;
				checkedCount++;
				Collider[] colliders = piece.GetComponentsInChildren<Collider>(true);
				bool hasBounds = false;
				Bounds bounds = default;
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

				Assert.That(hasBounds, Is.True, piece.name + " has no collider bounds");
				normals.Clear();
				Vector3 right = FlattenDirection(piece.transform.right);
				Vector3 forward = FlattenDirection(piece.transform.forward);
				if (piece.PieceKind == ArenaCoverPiece.Kind.StandingAimFence || piece.PieceKind == ArenaCoverPiece.Kind.StandingFence)
				{
					normals.Add(forward);
					normals.Add(-forward);
				}
				else
				{
					normals.Add(right);
					normals.Add(-right);
					normals.Add(forward);
					normals.Add(-forward);
				}

				bool anyOpen = false;
				for (int n = 0; n < normals.Count && !anyOpen; n++)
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
					Vector3 bottom = anchor + Vector3.up * 0.30f;
					Vector3 top = anchor + Vector3.up * 1.50f;
					bool blocked = Physics.CheckCapsule(bottom, top, CoverSlotSpec.CapsuleRadius, coverProbeMask,
						QueryTriggerInteraction.Ignore);
					if (!blocked && probeTravel > 0f)
					{
						blocked = Physics.CapsuleCast(bottom, top, CoverSlotSpec.CapsuleRadius, normal, out _,
							probeTravel, coverProbeMask, QueryTriggerInteraction.Ignore);
					}
					if (!blocked)
						anyOpen = true;
				}

				Assert.That(anyOpen, Is.True,
					"free-standing cover must have an open approach side (not face a wall/dead pocket): " + piece.name +
					" kind=" + piece.PieceKind + " pos=" + piece.transform.position);
			}

			Assert.That(checkedCount, Is.EqualTo(65), "expected 65 free-standing covers in the reworked arena");
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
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

	private static Vector3 FlattenDirection(Vector3 _direction)
	{
		_direction.y = 0f;
		return _direction.sqrMagnitude > 0.0001f ? _direction.normalized : Vector3.forward;
	}

	private static bool IsFullProtection(BakedProtectionZoneRecord _zone)
	{
		return _zone.StandingHead >= 0.99f && _zone.StandingTorso >= 0.99f &&
		       _zone.StandingPelvis >= 0.99f && _zone.StandingLegs >= 0.99f &&
		       _zone.CrouchHead >= 0.99f && _zone.CrouchTorso >= 0.99f &&
		       _zone.CrouchPelvis >= 0.99f && _zone.CrouchLegs >= 0.99f;
	}

	private static void AssertRoomCover(Scene _scene, string _roomName, int _expectedPieces, bool _expectVehicle, bool _expectPartial, bool _expectColumn)
	{
		Transform room = FindTransformNamed(_scene, _roomName);
		Assert.That(room, Is.Not.Null, "room group missing: " + _roomName);
		ArenaCoverPiece[] roomPieces = room.GetComponentsInChildren<ArenaCoverPiece>(true);
		Assert.That(roomPieces.Length, Is.EqualTo(_expectedPieces), _roomName + " cover piece count mismatch");

		bool hasStandingAim = false;
		bool hasStanding = false;
		bool hasCorner = false;
		bool hasObstacle = false;
		bool hasVehicle = false;
		bool hasPartial = false;
		bool hasColumn = false;
		bool hasTallWall = false;
		for (int i = 0; i < roomPieces.Length; i++)
		{
			switch (roomPieces[i].PieceKind)
			{
				case ArenaCoverPiece.Kind.StandingAimFence: hasStandingAim = true; break;
				case ArenaCoverPiece.Kind.StandingFence: hasStanding = true; break;
				case ArenaCoverPiece.Kind.Corner: hasCorner = true; break;
				case ArenaCoverPiece.Kind.Obstacle: hasObstacle = true; break;
				case ArenaCoverPiece.Kind.Vehicle: hasVehicle = true; break;
				case ArenaCoverPiece.Kind.Partial: hasPartial = true; break;
				case ArenaCoverPiece.Kind.Column: hasColumn = true; break;
				case ArenaCoverPiece.Kind.TallWall: hasTallWall = true; break;
			}
		}

		Assert.That(hasStandingAim, Is.True, _roomName + " needs a second cover (1.25)");
		Assert.That(hasStanding, Is.True, _roomName + " needs standing cover");
		Assert.That(hasCorner, Is.True, _roomName + " needs a corner");
		Assert.That(hasObstacle, Is.True, _roomName + " needs crate obstacles");
		Assert.That(hasVehicle, Is.EqualTo(_expectVehicle), _roomName + " vehicle cover presence mismatch");
		Assert.That(hasPartial, Is.EqualTo(_expectPartial), _roomName + " partial prototype presence mismatch");
		Assert.That(hasColumn, Is.EqualTo(_expectColumn), _roomName + " hall column presence mismatch");
		if (_expectColumn)
			Assert.That(hasTallWall, Is.True, _roomName + " needs tall wall segments");
	}

	private static BoxCollider FindBoxCollider(Scene _scene, string _name)
	{
		Transform target = FindTransformNamed(_scene, _name);
		Assert.That(target, Is.Not.Null, "object missing: " + _name);
		BoxCollider collider = target.GetComponent<BoxCollider>();
		Assert.That(collider, Is.Not.Null, "BoxCollider missing: " + _name);
		return collider;
	}

	private static void AssertCoverNearDoor(Scene _scene, Vector3 _doorCenter, bool _verticalWall, float _wallCoord, int _side, string _label)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int r = 0; r < roots.Length; r++)
		{
			ArenaCoverPiece[] pieces = roots[r].GetComponentsInChildren<ArenaCoverPiece>(true);
			for (int i = 0; i < pieces.Length; i++)
			{
				ArenaCoverPiece piece = pieces[i];
				if (piece.PieceKind == ArenaCoverPiece.Kind.WallDoor ||
				    piece.PieceKind == ArenaCoverPiece.Kind.WallWindow ||
				    piece.PieceKind == ArenaCoverPiece.Kind.Perimeter)
					continue;
				Vector3 position = piece.transform.position;
				float perpendicular = _verticalWall ? position.x - _wallCoord : position.z - _wallCoord;
				if (_side > 0 ? perpendicular < 0.25f : perpendicular > -0.25f)
					continue;
				float absPerpendicular = Mathf.Abs(perpendicular);
				if (absPerpendicular > 2.8f)
					continue;
				float lateral = _verticalWall
					? Mathf.Abs(position.z - _doorCenter.z)
					: Mathf.Abs(position.x - _doorCenter.x);
				if (lateral < 0.9f || lateral > 3.0f)
					continue;
				float distance = Mathf.Sqrt(perpendicular * perpendicular + lateral * lateral);
				if (distance > 3.3f)
					continue;
				return;
			}
		}

		Assert.Fail("no cover piece 2-3 m beside door: " + _label);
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
