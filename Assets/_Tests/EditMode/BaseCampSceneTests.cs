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
			CampLegacyUiAdapter adapter = FindInScene<CampLegacyUiAdapter>(scene);
			CampMissionPrepProfileBridge bridge = FindInScene<CampMissionPrepProfileBridge>(scene);
			CampProfileCaptureService capture = FindInScene<CampProfileCaptureService>(scene);
			CampUnitLoadoutService loadoutService = FindInScene<CampUnitLoadoutService>(scene);
			CampRosterService roster = FindInScene<CampRosterService>(scene);
			GameProfileService profileService = FindInScene<GameProfileService>(scene);
			CampSaveIndicatorController saveIndicator = FindInScene<CampSaveIndicatorController>(scene);
			CampRecoveryPanelController recoveryPanel = FindInScene<CampRecoveryPanelController>(scene);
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
			Assert.That(adapter, Is.Not.Null);
			Assert.That(bridge, Is.Not.Null);
			Assert.That(capture, Is.Not.Null);
			Assert.That(loadoutService, Is.Not.Null);
			Assert.That(roster, Is.Not.Null);
			Assert.That(profileService, Is.Not.Null);
			Assert.That(saveIndicator, Is.Not.Null);
			Assert.That(recoveryPanel, Is.Not.Null);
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
			Assert.That(vehicleMarkers, Is.EqualTo(3));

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
			AssertReference(adapter, "m_RecoveryPanel", recoveryPanel);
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
