using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class BaseCampSceneTests
{
	private const string c_ScenePath = "Assets/Scenes/BaseCamp.unity";
	private const string c_ProfileFolder = "Assets/GameData/Profile";

	[Test]
	public void BaseCampScene_UsesLegacySystemsAndProfileBridge()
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
			MissionPrepSquadSpawner spawner = FindInScene<MissionPrepSquadSpawner>(scene);
			MissionPrepScreenBindings screenBindings = FindInScene<MissionPrepScreenBindings>(scene);
			MissionPrepScreenController screenController = FindInScene<MissionPrepScreenController>(scene);
			MissionPrepLoadoutCoordinator loadoutCoordinator = FindInScene<MissionPrepLoadoutCoordinator>(scene);
			MissionPrepEquipmentPanelView equipmentPanel = FindInScene<MissionPrepEquipmentPanelView>(scene);
			InventoryScreenBindings inventoryBindings = FindInScene<InventoryScreenBindings>(scene);
			RtsUnitSelectionManager rtsSelection = FindInScene<RtsUnitSelectionManager>(scene);
			RtsSceneFlyCameraController rtsCamera = FindInScene<RtsSceneFlyCameraController>(scene);
			CampCinematicCameraController cinematicCamera = FindInScene<CampCinematicCameraController>(scene);
			CampCameraDirector cameraDirector = FindInScene<CampCameraDirector>(scene);
			CampLegacyUiAdapter adapter = FindInScene<CampLegacyUiAdapter>(scene);
			CampMissionPrepProfileBridge bridge = FindInScene<CampMissionPrepProfileBridge>(scene);
			CampProfileCaptureService capture = FindInScene<CampProfileCaptureService>(scene);
			CampUnitLoadoutService loadoutService = FindInScene<CampUnitLoadoutService>(scene);
			CampRosterService roster = FindInScene<CampRosterService>(scene);
			GameProfileService profileService = FindInScene<GameProfileService>(scene);
			CampSaveIndicatorController saveIndicator = FindInScene<CampSaveIndicatorController>(scene);
			CampRecoveryPanelController recoveryPanel = FindInScene<CampRecoveryPanelController>(scene);
			CampSquadStagingService staging = FindInScene<CampSquadStagingService>(scene);
			CampSquadPreviewBridge previewBridge = FindInScene<CampSquadPreviewBridge>(scene);
			CampSceneValidator validator = FindInScene<CampSceneValidator>(scene);
			Component navSurface = FindInSceneByTypeName(scene, "NavMeshSurface");
			GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>("Assets/GameData/Catalogs/GameDataCatalog.asset");
			NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_ProfileFolder + "/NewGameDefaults.asset");

			Assert.That(spawner, Is.Not.Null);
			Assert.That(screenBindings, Is.Not.Null);
			Assert.That(screenController, Is.Not.Null);
			Assert.That(loadoutCoordinator, Is.Not.Null);
			Assert.That(equipmentPanel, Is.Not.Null);
			Assert.That(inventoryBindings, Is.Not.Null);
			Assert.That(rtsSelection, Is.Not.Null);
			Assert.That(rtsCamera, Is.Not.Null);
			Assert.That(cinematicCamera, Is.Not.Null);
			Assert.That(cameraDirector, Is.Not.Null);
			Assert.That(adapter, Is.Not.Null);
			Assert.That(bridge, Is.Not.Null);
			Assert.That(capture, Is.Not.Null);
			Assert.That(loadoutService, Is.Not.Null);
			Assert.That(roster, Is.Not.Null);
			Assert.That(profileService, Is.Not.Null);
			Assert.That(saveIndicator, Is.Not.Null);
			Assert.That(recoveryPanel, Is.Not.Null);
			Assert.That(staging, Is.Not.Null);
			Assert.That(previewBridge, Is.Not.Null);
			Assert.That(validator, Is.Not.Null);
			Assert.That(navSurface, Is.Not.Null);
			Assert.That(catalog, Is.Not.Null);
			Assert.That(defaults, Is.Not.Null);

			var navSerialized = new SerializedObject(navSurface);
			SerializedProperty navMeshDataProperty = navSerialized.FindProperty("m_NavMeshData");
			Assert.That(navMeshDataProperty, Is.Not.Null);
			Assert.That(navMeshDataProperty.objectReferenceValue, Is.Not.Null);

			Assert.That(FindInScene<CampRosterSpawner>(scene), Is.Null);
			Assert.That(FindInScene<CampPresetScreenController>(scene), Is.Null);
			Assert.That(FindInScene<CampInventoryPanelController>(scene), Is.Null);
			Assert.That(FindInScene<CampInventoryEditService>(scene), Is.Null);
			Assert.That(FindInScene<CampTemplateEditService>(scene), Is.Null);
			Assert.That(FindInScene<CampWindowCoordinator>(scene), Is.Null);
			Assert.That(FindInScene<UnitSceneSpawner>(scene), Is.Null);
			Assert.That(FindInScene<ShootingRangeManager>(scene), Is.Null);
			Assert.That(FindInScene<ShootingRangeUiController>(scene), Is.Null);
			Assert.That(FindInScene<ShootingRangeTargetRegistry>(scene), Is.Null);
			Assert.That(FindInScene<EnemyUnitSetup>(scene), Is.Null);

			int unitMarkers = 0;
			int vehicleMarkers = 0;
			bool hasCampEnvironment = false;
			bool hasOldEnvironment = false;
			GameObject[] roots = scene.GetRootGameObjects();
			for (int i = 0; i < roots.Length; i++)
			{
				GameObject root = roots[i];
				if (root == null)
					continue;
				unitMarkers += root.GetComponentsInChildren<CampUnitSpawnMarker>(true).Length;
				vehicleMarkers += root.GetComponentsInChildren<CampVehicleSpawnMarker>(true).Length;
				if (root.name == "CampEnvironment")
					hasCampEnvironment = true;
				if (root.name == "Plane" || root.name == "NavTestPolygon" || root.name == "UnitSpawner")
					hasOldEnvironment = true;
			}

			Assert.That(hasCampEnvironment, Is.True);
			Assert.That(hasOldEnvironment, Is.False);
			Assert.That(unitMarkers, Is.EqualTo(24));
			Assert.That(vehicleMarkers, Is.EqualTo(CampSquadLayoutSolver.MaxParkingSlots));

			AssertReference(bridge, "m_ProfileService", profileService);
			AssertReference(bridge, "m_Catalog", catalog);
			AssertReference(bridge, "m_NewGameDefaults", defaults);
			AssertReference(bridge, "m_Roster", roster);
			AssertReference(bridge, "m_CaptureService", capture);
			AssertReference(bridge, "m_LoadoutService", loadoutService);
			AssertReference(bridge, "m_SquadSpawner", spawner);
			AssertReference(bridge, "m_ScreenController", screenController);
			AssertReference(bridge, "m_LoadoutCoordinator", loadoutCoordinator);
			AssertReference(adapter, "m_CinematicCamera", cinematicCamera);
			AssertReference(adapter, "m_CameraDirector", cameraDirector);
			AssertReference(adapter, "m_RecoveryPanel", recoveryPanel);
			AssertReference(staging, "m_ProfileService", profileService);
			AssertReference(staging, "m_Roster", roster);
			AssertReference(staging, "m_SquadSpawner", spawner);
			AssertReference(staging, "m_ProfileBridge", bridge);
			AssertReference(staging, "m_CaptureService", capture);
			AssertReference(previewBridge, "m_CameraDirector", cameraDirector);
			AssertReference(previewBridge, "m_StagingService", staging);
			AssertReference(cameraDirector, "m_Camera", cinematicCamera.GetComponent<Camera>());
			AssertReference(cameraDirector, "m_RtsController", rtsCamera);
			AssertReference(adapter, "m_RtsSelection", rtsSelection);
			AssertReference(adapter, "m_ScreenController", screenController);
			AssertReference(adapter, "m_SquadSpawner", spawner);
			AssertReference(capture, "m_ProfileService", profileService);
			AssertReference(capture, "m_Roster", roster);
			AssertReference(capture, "m_Catalog", catalog);
			AssertReference(loadoutService, "m_ProfileService", profileService);
			AssertReference(loadoutService, "m_Catalog", catalog);
			AssertReference(saveIndicator, "m_CaptureService", capture);
			AssertReference(saveIndicator, "m_ProfileService", profileService);
			AssertReference(recoveryPanel, "m_ProfileService", profileService);
			AssertReference(cinematicCamera, "m_Camera");
			var cinematicSerialized = new SerializedObject(cinematicCamera);
			SerializedProperty obstacleMask = cinematicSerialized.FindProperty("m_ObstacleMask");
			SerializedProperty minDistance = cinematicSerialized.FindProperty("m_MinDistance");
			Assert.That(obstacleMask, Is.Not.Null);
			Assert.That(minDistance, Is.Not.Null);
			Assert.That(obstacleMask.intValue & (1 << 7), Is.Not.Zero, "Camp cinematic camera must treat Unit layer as an obstacle.");
			Assert.That(minDistance.floatValue, Is.GreaterThanOrEqualTo(2.5f));
			AssertReference(profileService, "m_Catalog", catalog);
			AssertReference(profileService, "m_NewGameDefaults", defaults);

			bool sceneInBuild = false;
			EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
			for (int i = 0; i < buildScenes.Length; i++)
			{
				if (buildScenes[i].path == c_ScenePath)
				{
					sceneInBuild = true;
					break;
				}
			}

			Assert.That(sceneInBuild, Is.True);
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
	}

	[Test]
	public void BaseCampScene_ContainsSquadStagingAndPreviewGeometry()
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
			var pads = new List<CampSquadPadMarker>(CampSquadLayoutSolver.PadCount);
			var homes = new List<CampHomeMarker>(CampHomeDistributor.MarkerCount);
			var parking = new List<CampVehicleSpawnMarker>(CampSquadLayoutSolver.MaxParkingSlots);
			for (int i = 0; i < roots.Length; i++)
			{
				if (roots[i] == null)
					continue;
				pads.AddRange(roots[i].GetComponentsInChildren<CampSquadPadMarker>(true));
				homes.AddRange(roots[i].GetComponentsInChildren<CampHomeMarker>(true));
				parking.AddRange(roots[i].GetComponentsInChildren<CampVehicleSpawnMarker>(true));
			}

			Assert.That(pads.Count, Is.EqualTo(CampSquadLayoutSolver.PadCount));
			Assert.That(homes.Count, Is.EqualTo(CampHomeDistributor.MarkerCount));
			Assert.That(parking.Count, Is.EqualTo(CampSquadLayoutSolver.MaxParkingSlots));

			var seenPads = new HashSet<int>();
			for (int i = 0; i < pads.Count; i++)
			{
				CampSquadPadMarker pad = pads[i];
				Assert.That(pad, Is.Not.Null);
				Assert.That(seenPads.Add(pad.PadIndex), Is.True, $"Duplicate pad index {pad.PadIndex}.");
				Assert.That(pad.PadIndex, Is.InRange(0, CampSquadLayoutSolver.PadCount - 1));
				Assert.That(Vector3.Distance(pad.transform.position, CampSquadLayoutSolver.ResolvePadCenter(pad.PadIndex)),
					Is.LessThanOrEqualTo(0.05f), $"Pad {pad.PadIndex} center mismatch.");
				Assert.That(Vector3.Dot(pad.ResolveFrontDirection(), CampSquadLayoutSolver.PadFront),
					Is.GreaterThanOrEqualTo(0.999f), $"Pad {pad.PadIndex} front mismatch.");
				Assert.That(pad.UnitSlotCount, Is.EqualTo(CampSquadLayoutSolver.UnitSlotsPerPad));
				for (int slot = 0; slot < pad.UnitSlotCount; slot++)
				{
					Assert.That(pad.TryGetUnitSlot(slot, out Transform slotTransform), Is.True);
					Assert.That(slotTransform, Is.Not.Null);
					Vector3 expected = CampSquadLayoutSolver.ResolveUnitSlotPosition(
						pad.PadIndex,
						slot,
						CampSquadLayoutSolver.UnitSlotsPerPad);
					Assert.That(Vector3.Distance(slotTransform.position, expected), Is.LessThanOrEqualTo(0.05f),
						$"Pad {pad.PadIndex} slot {slot} position mismatch.");
				}

				Assert.That(pad.VehicleSlot, Is.Not.Null);
				Assert.That(Vector3.Distance(
						pad.VehicleSlot.position,
						CampSquadLayoutSolver.ResolveVehicleSlotPosition(pad.PadIndex)),
					Is.LessThanOrEqualTo(0.05f), $"Pad {pad.PadIndex} vehicle slot mismatch.");
				float expectedYaw = CampSquadLayoutSolver.ResolveVehicleSlotRotation(pad.PadIndex).eulerAngles.y;
				Assert.That(Mathf.Abs(Mathf.DeltaAngle(pad.VehicleSlot.eulerAngles.y, expectedYaw)),
					Is.LessThanOrEqualTo(0.5f), $"Pad {pad.PadIndex} vehicle slot yaw mismatch.");
			}

			var groupCounts = new int[CampHomeDistributor.GroupCount];
			var seenHomes = new HashSet<int>();
			for (int i = 0; i < homes.Count; i++)
			{
				CampHomeMarker marker = homes[i];
				Assert.That(marker, Is.Not.Null);
				Assert.That(seenHomes.Add(marker.Index), Is.True, $"Duplicate home marker index {marker.Index}.");
				Assert.That(marker.GroupIndex, Is.InRange(0, CampHomeDistributor.GroupCount - 1));
				groupCounts[marker.GroupIndex]++;
			}

			for (int group = 0; group < groupCounts.Length; group++)
			{
				Assert.That(groupCounts[group], Is.EqualTo(CampHomeDistributor.GroupCapacity(group)),
					$"Home group {group} capacity mismatch.");
			}

			var parkingIndices = new HashSet<int>();
			for (int i = 0; i < parking.Count; i++)
			{
				CampVehicleSpawnMarker marker = parking[i];
				Assert.That(marker, Is.Not.Null);
				Assert.That(parkingIndices.Add(marker.Index), Is.True, $"Duplicate parking marker index {marker.Index}.");
				Assert.That(Vector3.Distance(
						marker.transform.position,
						CampSquadLayoutSolver.ResolveParkingPosition(marker.Index)),
					Is.LessThanOrEqualTo(0.05f), $"Parking marker {marker.Index} mismatch.");
			}
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
	}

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

	private static Component FindInSceneByTypeName(Scene _scene, string _typeName)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Component[] components = roots[i].GetComponentsInChildren<Component>(true);
			for (int j = 0; j < components.Length; j++)
			{
				if (components[j] != null && components[j].GetType().Name == _typeName)
					return components[j];
			}
		}

		return null;
	}

	private static void AssertReference(Object _target, string _propertyName, Object _expected = null)
	{
		var serialized = new SerializedObject(_target);
		SerializedProperty property = serialized.FindProperty(_propertyName);
		Assert.That(property, Is.Not.Null, $"Property '{_propertyName}' not found on {_target.name}.");
		Assert.That(property.objectReferenceValue, Is.Not.Null, $"Property '{_propertyName}' is not assigned.");
		if (_expected != null)
			Assert.That(property.objectReferenceValue, Is.SameAs(_expected), $"Property '{_propertyName}' points to another object.");
	}
}
