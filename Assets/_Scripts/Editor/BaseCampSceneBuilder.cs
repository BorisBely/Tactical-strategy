#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class BaseCampSceneBuilder
{
	#region Constants
	private const string c_SourceScenePath = "Assets/Scenes/SampleScene.unity";
	private const string c_ScenePath = "Assets/Scenes/BaseCamp.unity";
	private const string c_NavMeshAssetPath = "Assets/Scenes/NavMesh-BaseCamp.asset";
	private const int c_GroundLayer = 6;
	private const string c_ProfileFolder = "Assets/GameData/Profile";
	private const string c_CatalogPath = "Assets/GameData/Catalogs/GameDataCatalog.asset";
	private const string c_DefaultsPath = c_ProfileFolder + "/NewGameDefaults.asset";
	#endregion

	#region Menu
	[MenuItem("Polygone/Profile/Build BaseCamp Scene", priority = 44)]
	public static void Build()
	{
		EnsureFolder("Assets/Scenes");

		Scene existing = SceneManager.GetSceneByPath(c_ScenePath);
		if (existing.IsValid() && existing.isLoaded)
			EditorSceneManager.CloseScene(existing, true);

		File.Copy(c_SourceScenePath, c_ScenePath, true);
		AssetDatabase.ImportAsset(c_ScenePath, ImportAssetOptions.ForceUpdate);
		Scene scene = EditorSceneManager.OpenScene(c_ScenePath, OpenSceneMode.Single);

		GameDataCatalog catalog = AssetDatabase.LoadAssetAtPath<GameDataCatalog>(c_CatalogPath);
		NewGameDefaults defaults = AssetDatabase.LoadAssetAtPath<NewGameDefaults>(c_DefaultsPath);
		if (catalog == null || defaults == null)
		{
			Debug.LogError("BaseCampSceneBuilder: catalog or NewGameDefaults is missing.");
			return;
		}

		StripShootingRangeAndTestSpawners(scene);
		StripSampleSceneEnvironment(scene);
		ConfigureCampLighting(scene);
		CampEnvironmentRefs environment = CreateCampEnvironment(scene);
		CampCinematicCameraController cinematicCamera = EnsureCinematicCamera(scene);
		CampCameraDirector cameraDirector = EnsureCameraDirector(scene);
		GameProfileService profileService = EnsureProfileService(catalog, defaults);
		CampRtsReferences rts = ResolveRtsReferences(scene);
		ConfigureSpawnerForCamp(rts.SquadSpawner, environment);
		BakeNavMesh(scene);
		CampProfileObjects profileObjects = CreateCampObjects(
			catalog,
			defaults,
			profileService,
			cinematicCamera,
			cameraDirector,
			rts);

		ConfigureCampObjects(profileObjects);
		new GameObject("CampSceneValidator").AddComponent<CampSceneValidator>();

		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene, c_ScenePath);
		AddSceneToBuildSettings(c_ScenePath);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();

		Debug.Log($"BaseCamp scene rebuilt from SampleScene at {c_ScenePath}.");
	}
	#endregion

	#region Scene Cleanup
	private static void StripShootingRangeAndTestSpawners(Scene _scene)
	{
		var toDestroy = new HashSet<GameObject>();
		CollectComponentOwners<ShootingRangeManager>(_scene, toDestroy);
		CollectComponentOwners<ShootingRangeUiController>(_scene, toDestroy);
		CollectComponentOwners<ShootingRangeTargetRegistry>(_scene, toDestroy);
		CollectComponentOwners<EnemyUnitSetup>(_scene, toDestroy);

		Transform[] transforms = UnityEngine.Object.FindObjectsByType<Transform>(
			FindObjectsInactive.Include,
			FindObjectsSortMode.None);
		var targetName = new Regex(@"^(Sphere\d+|S8_Target.*)$", RegexOptions.CultureInvariant);
		for (int i = 0; i < transforms.Length; i++)
		{
			Transform transform = transforms[i];
			if (transform == null || transform.gameObject == null)
				continue;

			string name = transform.gameObject.name;
			if (name == "ShootingRange" ||
			    name == "EnemyPatrolUnit" ||
			    name.StartsWith("VehicleTestPlatform", StringComparison.Ordinal) ||
			    targetName.IsMatch(name))
			{
				toDestroy.Add(transform.gameObject);
			}
		}

		DestroyObjects(toDestroy);
		RemoveComponentsOfType<UnitSceneSpawner>(_scene);
		RemoveComponentsOfType<EnemyPatrolAI>(_scene);
	}

	private static void StripSampleSceneEnvironment(Scene _scene)
	{
		var keepRoots = new HashSet<string>(StringComparer.Ordinal)
		{
			"Canvas",
			"EventSystem",
			"GameSystems",
			"Directional Light",
			"Global Volume",
			"MissionSpawner ",
			"Main Camera",
			"GameProfileService",
			"CampSystems",
			"CampSaveUI",
			"CampSceneValidator"
		};

		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = roots.Length - 1; i >= 0; i--)
		{
			GameObject root = roots[i];
			if (root == null)
				continue;
			if (keepRoots.Contains(root.name))
				continue;

			UnityEngine.Object.DestroyImmediate(root);
		}
	}

	private static void ConfigureSpawnerForCamp(MissionPrepSquadSpawner _spawner, CampEnvironmentRefs _environment)
	{
		if (_spawner == null)
		{
			Debug.LogError("BaseCampSceneBuilder: MissionPrepSquadSpawner is missing.");
			return;
		}

		SetObjectReference(_spawner, "m_SpawnedUnitsParent", _environment.SpawnedUnitsParent);
		SetObjectReference(_spawner, "m_SpawnAnchor", _environment.UnitMarkerRoot);
		SetObjectReference(_spawner, "m_UnitSpawnMarkerRoot", _environment.UnitMarkerRoot);
		SetObjectReference(_spawner, "m_VehicleSpawnMarkerRoot", _environment.VehicleMarkerRoot);
		EditorUtility.SetDirty(_spawner);
	}

	private static void ConfigureCampLighting(Scene _scene)
	{
		GameObject lightObject = FindSceneObject(_scene, "Directional Light");
		if (lightObject == null)
			return;

		lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
		Light light = lightObject.GetComponent<Light>();
		if (light != null)
		{
			light.type = LightType.Directional;
			light.intensity = 1.25f;
			light.shadows = LightShadows.Soft;
			EditorUtility.SetDirty(light);
		}
	}

	private static void CollectComponentOwners<T>(Scene _scene, HashSet<GameObject> _owners) where T : Component
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i] == null)
				continue;

			T[] components = roots[i].GetComponentsInChildren<T>(true);
			for (int j = 0; j < components.Length; j++)
			{
				if (components[j] != null)
					_owners.Add(components[j].gameObject);
			}
		}
	}

	private static void DestroyObjects(HashSet<GameObject> _objects)
	{
		foreach (GameObject go in _objects)
		{
			if (go == null)
				continue;

			if (IsAncestorDestroyed(go, _objects))
				continue;

			UnityEngine.Object.DestroyImmediate(go);
		}
	}

	private static bool IsAncestorDestroyed(GameObject _go, HashSet<GameObject> _objects)
	{
		Transform parent = _go.transform.parent;
		while (parent != null)
		{
			if (_objects.Contains(parent.gameObject))
				return true;
			parent = parent.parent;
		}

		return false;
	}

	private static void RemoveComponentsOfType<T>(Scene _scene) where T : Component
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i] == null)
				continue;

			T[] components = roots[i].GetComponentsInChildren<T>(true);
			for (int j = 0; j < components.Length; j++)
			{
				if (components[j] != null)
					UnityEngine.Object.DestroyImmediate(components[j]);
			}
		}
	}

	private static void BakeNavMesh(Scene _scene)
	{
		NavMeshSurface surface = null;
		GameObject campGround = FindSceneObject(_scene, "CampGround");
		if (campGround != null)
			surface = campGround.GetComponent<NavMeshSurface>();
		if (surface == null)
		{
			GameObject plane = FindSceneObject(_scene, "Plane");
			if (plane != null)
				surface = plane.GetComponent<NavMeshSurface>();
		}
		if (surface == null)
		{
			NavMeshSurface[] surfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(
				FindObjectsInactive.Include,
				FindObjectsSortMode.None);
			if (surfaces.Length > 0)
				surface = surfaces[0];
		}

		if (surface == null)
		{
			GameObject plane = FindSceneObject(_scene, "Plane");
			GameObject ground = plane != null ? plane : FindSceneObject(_scene, "Ground");
			if (ground == null)
			{
				ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
				ground.name = "CampGround";
				ground.layer = c_GroundLayer;
				ground.transform.position = Vector3.zero;
				ground.transform.localScale = new Vector3(10f, 1f, 10f);
				EditorSceneManager.MoveGameObjectToScene(ground, _scene);
			}

			surface = ground.AddComponent<NavMeshSurface>();
		}

		surface.collectObjects = CollectObjects.All;
		surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
		surface.layerMask = 1 << c_GroundLayer;
		surface.agentTypeID = 0;
		surface.BuildNavMesh();

		NavMeshData data = surface.navMeshData;
		if (data == null)
		{
			Debug.LogError("BaseCampSceneBuilder: NavMeshSurface produced no NavMeshData.");
			return;
		}

		if (AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath) != null)
			AssetDatabase.DeleteAsset(c_NavMeshAssetPath);
		AssetDatabase.CreateAsset(data, c_NavMeshAssetPath);
		surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath);
		EditorUtility.SetDirty(surface);
	}

	private static GameObject FindSceneObject(Scene _scene, string _name)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < transforms.Length; j++)
			{
				if (transforms[j] != null && transforms[j].name == _name)
					return transforms[j].gameObject;
			}
		}

		return null;
	}
	#endregion

	#region Scene Objects
	private static CampCinematicCameraController EnsureCinematicCamera(Scene _scene)
	{
		GameObject cameraObject = FindSceneObject(_scene, "Main Camera");
		if (cameraObject == null)
		{
			cameraObject = new GameObject("Main Camera");
			cameraObject.tag = "MainCamera";
			cameraObject.transform.position = new Vector3(0f, 18f, -28f);
			cameraObject.transform.LookAt(new Vector3(0f, 1f, 4f));
			cameraObject.AddComponent<Camera>();
			cameraObject.AddComponent<AudioListener>();
			EditorSceneManager.MoveGameObjectToScene(cameraObject, _scene);
		}

		cameraObject.transform.position = new Vector3(0f, 26f, -36f);
		cameraObject.transform.LookAt(new Vector3(0f, 1f, 2f));
		Camera camera = cameraObject.GetComponent<Camera>();
		if (camera == null)
			camera = cameraObject.AddComponent<Camera>();

		RtsSceneFlyCameraController flyCamera = cameraObject.GetComponent<RtsSceneFlyCameraController>();
		if (flyCamera != null)
		{
			SetObjectReference(flyCamera, "m_Camera", camera);
			SetBool(flyCamera, "m_ClampHorizontalBounds", true);
			SetBounds(flyCamera, "m_WorldBounds", new Bounds(new Vector3(0f, 0f, -8f), new Vector3(132f, 20f, 132f)));
			SetFloat(flyCamera, "m_BoundsPadding", 8f);
			SetFloat(flyCamera, "m_MinFlightY", 2f);
			SetFloat(flyCamera, "m_MaxFlightY", 60f);
			EditorUtility.SetDirty(flyCamera);
		}

		CampCinematicCameraController cinematicCamera = cameraObject.GetComponent<CampCinematicCameraController>();
		if (cinematicCamera == null)
			cinematicCamera = cameraObject.AddComponent<CampCinematicCameraController>();
		SetObjectReference(cinematicCamera, "m_Camera", camera);
		SetFloat(cinematicCamera, "m_MinDistance", 2.5f);
		SetInt(cinematicCamera, "m_ObstacleMask", ~((1 << 5) | (1 << 10)));
		SetFloat(cinematicCamera, "m_FirstTransitionDuration", 0.8f);
		SetFloat(cinematicCamera, "m_SwitchTransitionDuration", 0.8f);
		SetFloat(cinematicCamera, "m_OrbitDegrees", 10f);
		SetFloat(cinematicCamera, "m_OrbitDuration", 30f);
		EditorUtility.SetDirty(cinematicCamera);
		return cinematicCamera;
	}

	private static CampCameraDirector EnsureCameraDirector(Scene _scene)
	{
		GameObject cameraObject = FindSceneObject(_scene, "Main Camera");
		if (cameraObject == null)
			return null;

		Camera camera = cameraObject.GetComponent<Camera>();
		if (camera == null)
			camera = cameraObject.AddComponent<Camera>();

		CampCameraDirector director = cameraObject.GetComponent<CampCameraDirector>();
		if (director == null)
			director = cameraObject.AddComponent<CampCameraDirector>();
		SetObjectReference(director, "m_Camera", camera);
		SetObjectReference(director, "m_RtsController", cameraObject.GetComponent<RtsSceneFlyCameraController>());
		SetFloat(director, "m_TransitionDuration", 0.55f);
		SetFloat(director, "m_MaxAngularSpeedDegrees", 180f);
		SetFloat(director, "m_RequestCoalesceSeconds", 0.15f);
		EditorUtility.SetDirty(director);
		return director;
	}

	private static CampEnvironmentRefs CreateCampEnvironment(Scene _scene)
	{
		Material groundMaterial = EnsureMaterial("CampGround", new Color(0.25f, 0.31f, 0.2f));
		Material pathMaterial = EnsureMaterial("CampPath", new Color(0.43f, 0.39f, 0.29f));
		Material tentMaterial = EnsureMaterial("CampTent", new Color(0.48f, 0.45f, 0.31f));
		Material tentRoofMaterial = EnsureMaterial("CampTentRoof", new Color(0.38f, 0.36f, 0.26f));
		Material structureMaterial = EnsureMaterial("CampStructure", new Color(0.33f, 0.32f, 0.29f));
		Material barrierMaterial = EnsureMaterial("CampBarrier", new Color(0.4f, 0.42f, 0.39f));
		Material crateMaterial = EnsureMaterial("CampCrate", new Color(0.37f, 0.28f, 0.18f));
		Material vehiclePadMaterial = EnsureMaterial("CampVehiclePad", new Color(0.2f, 0.21f, 0.2f));
		Material accentMaterial = EnsureMaterial("CampAccent", new Color(0.55f, 0.16f, 0.1f));
		Material paradePadMaterial = EnsureMaterial("CampParadePad", new Color(0.17f, 0.2f, 0.18f));

		var campRoot = new GameObject("CampEnvironment");
		EditorSceneManager.MoveGameObjectToScene(campRoot, _scene);
		Transform root = campRoot.transform;

		GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
		ground.name = "CampGround";
		ground.layer = c_GroundLayer;
		ground.transform.SetParent(root, false);
		ground.transform.localPosition = Vector3.zero;
		ground.transform.localScale = new Vector3(14f, 1f, 14f);
		Renderer groundRenderer = ground.GetComponent<Renderer>();
		if (groundRenderer != null)
			groundRenderer.sharedMaterial = groundMaterial;
		ground.AddComponent<NavMeshSurface>();

		CreatePad("PlazaPad", root, new Vector3(0f, 0.01f, -7f), new Vector3(28f, 0.02f, 22f), pathMaterial);
		CreatePad("RoadNorth", root, new Vector3(0f, 0.01f, 24f), new Vector3(6f, 0.02f, 40f), pathMaterial);
		CreatePad("RoadSouth", root, new Vector3(0f, 0.01f, -31f), new Vector3(6f, 0.02f, 26f), pathMaterial);
		CreatePad("RoadEast", root, new Vector3(38f, 0.01f, 0f), new Vector3(5f, 0.02f, 70f), pathMaterial);
		CreatePad("RoadWest", root, new Vector3(-38f, 0.01f, 0f), new Vector3(5f, 0.02f, 70f), pathMaterial);
		CreatePad("RoadCrossNorth", root, new Vector3(0f, 0.01f, 34f), new Vector3(76f, 0.02f, 5f), pathMaterial);
		CreatePad("VehiclePad", root, new Vector3(24f, 0.01f, -18f), new Vector3(18f, 0.02f, 28f), vehiclePadMaterial);
		CreateParadeGround(root, paradePadMaterial, accentMaterial);
		CreateHomeMarkers(root);

		CreateTent(root, "Tent_W1", new Vector3(-28f, 0f, 8f), tentMaterial, tentRoofMaterial);
		CreateTent(root, "Tent_W2", new Vector3(-28f, 0f, 16f), tentMaterial, tentRoofMaterial);
		CreateTent(root, "Tent_W3", new Vector3(-28f, 0f, 24f), tentMaterial, tentRoofMaterial);
		CreateTent(root, "Tent_E1", new Vector3(28f, 0f, 8f), tentMaterial, tentRoofMaterial);
		CreateTent(root, "Tent_E2", new Vector3(28f, 0f, 16f), tentMaterial, tentRoofMaterial);
		CreateTent(root, "Tent_E3", new Vector3(28f, 0f, 24f), tentMaterial, tentRoofMaterial);

		CreateBox("CommandPost", root, new Vector3(-28f, 1.5f, -18f), new Vector3(10f, 3f, 6f), structureMaterial, c_GroundLayer, true);
		CreateBox("CommandPostRoof", root, new Vector3(-28f, 3.2f, -18f), new Vector3(11f, 0.35f, 7f), tentRoofMaterial, 0, false);
		CreateBox("CommandPostAntenna", root, new Vector3(-22.2f, 3f, -18f), new Vector3(0.22f, 6f, 0.22f), structureMaterial, c_GroundLayer, true);
		CreateBox("CommandPostFlag", root, new Vector3(-21.25f, 5.25f, -18f), new Vector3(1.5f, 1f, 0.08f), accentMaterial, 0, false);

		CreateBox("CampFlagpole", root, new Vector3(0f, 2.5f, 3.2f), new Vector3(0.22f, 5f, 0.22f), structureMaterial, c_GroundLayer, true);
		CreateBox("CampFlag", root, new Vector3(0.9f, 4.45f, 3.2f), new Vector3(1.5f, 1f, 0.08f), accentMaterial, 0, false);

		CreateBox("SupplyCrate_A", root, new Vector3(-28f, 0.7f, -26f), new Vector3(1.4f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);
		CreateBox("SupplyCrate_B", root, new Vector3(-26.4f, 0.7f, -26f), new Vector3(1.4f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);
		CreateBox("SupplyCrate_C", root, new Vector3(-28f, 0.7f, -24.4f), new Vector3(1.4f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);
		CreateBox("SupplyCrate_D", root, new Vector3(-26.4f, 0.7f, -24.4f), new Vector3(1.4f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);
		CreateBox("SupplyCrate_Top", root, new Vector3(-27.2f, 2.1f, -25.2f), new Vector3(1.4f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);
		CreateBox("SupplyCrate_Extra", root, new Vector3(-24.6f, 0.7f, -25.2f), new Vector3(1.6f, 1.4f, 1.4f), crateMaterial, c_GroundLayer, true);

		BuildPerimeterBarriers(root, barrierMaterial);

		var markersRoot = new GameObject("CampSpawnMarkers");
		markersRoot.transform.SetParent(root, false);
		var unitMarkersRoot = new GameObject("UnitSpawnMarkers");
		unitMarkersRoot.transform.SetParent(markersRoot.transform, false);
		var vehicleMarkersRoot = new GameObject("VehicleSpawnMarkers");
		vehicleMarkersRoot.transform.SetParent(markersRoot.transform, false);

		float[] unitXs = { -10f, -6f, -2f, 2f, 6f, 10f };
		float[] unitZs = { -13f, -9f, -5f, -1f };
		int unitIndex = 0;
		for (int row = 0; row < unitZs.Length; row++)
		{
			for (int column = 0; column < unitXs.Length; column++)
			{
				var markerObject = new GameObject($"UnitSpawn_{unitIndex + 1:00}");
				markerObject.transform.SetParent(unitMarkersRoot.transform, false);
				markerObject.transform.localPosition = new Vector3(unitXs[column], 0f, unitZs[row]);
				markerObject.transform.localRotation = Quaternion.identity;
				markerObject.AddComponent<CampUnitSpawnMarker>().SetIndex(unitIndex);
				unitIndex++;
			}
		}

		for (int i = 0; i < CampSquadLayoutSolver.MaxParkingSlots; i++)
		{
			var markerObject = new GameObject($"VehicleSpawn_{i + 1:00}");
			markerObject.transform.SetParent(vehicleMarkersRoot.transform, false);
			markerObject.transform.localPosition = CampSquadLayoutSolver.ResolveParkingPosition(i);
			markerObject.transform.localRotation = CampSquadLayoutSolver.ResolveParkingRotation(i);
			markerObject.AddComponent<CampVehicleSpawnMarker>().SetIndex(i);
		}

		var spawnedUnitsParent = new GameObject("CampSpawnedUnits");
		spawnedUnitsParent.transform.SetParent(root, false);

		return new CampEnvironmentRefs
		{
			Root = root,
			SpawnedUnitsParent = spawnedUnitsParent.transform,
			UnitMarkerRoot = unitMarkersRoot.transform,
			VehicleMarkerRoot = vehicleMarkersRoot.transform
		};
	}

	private static void CreatePad(string _name, Transform _parent, Vector3 _position, Vector3 _size, Material _material)
	{
		CreateBox(_name, _parent, _position, _size, _material, 0, false);
	}

	private static void CreateParadeGround(Transform _parent, Material _padMaterial, Material _accentMaterial)
	{
		var paradeRoot = new GameObject("ParadeGround");
		paradeRoot.transform.SetParent(_parent, false);

		for (int padIndex = 0; padIndex < CampSquadLayoutSolver.PadCount; padIndex++)
		{
			string suffix = (padIndex + 1).ToString("00");
			Vector3 center = CampSquadLayoutSolver.ResolvePadCenter(padIndex);
			CreateBox(
				$"SquadPad_{suffix}",
				paradeRoot.transform,
				center + new Vector3(0f, 0.01f, 0f),
				new Vector3(CampSquadLayoutSolver.PadWidth, 0.02f, CampSquadLayoutSolver.PadDepth),
				_padMaterial,
				0,
				false);

			Vector3 vehiclePosition = CampSquadLayoutSolver.ResolveVehicleSlotPosition(padIndex);
			GameObject vehicleMark = CreateBox(
				$"SquadPadVehicle_{suffix}",
				paradeRoot.transform,
				vehiclePosition + new Vector3(0f, 0.015f, 0f),
				new Vector3(4.2f, 0.02f, 4.2f),
				_accentMaterial,
				0,
				false);
			vehicleMark.transform.localRotation = CampSquadLayoutSolver.ResolveVehicleSlotRotation(padIndex);

			var padObject = new GameObject($"SquadPadMarker_{suffix}");
			padObject.transform.SetParent(paradeRoot.transform, false);
			padObject.transform.localPosition = center;
			padObject.transform.localRotation = Quaternion.identity;

			var front = new GameObject("Front");
			front.transform.SetParent(padObject.transform, false);
			front.transform.localPosition = Vector3.forward;
			front.transform.localRotation = Quaternion.identity;

			var unitSlots = new Transform[CampSquadLayoutSolver.UnitSlotsPerPad];
			for (int slot = 0; slot < unitSlots.Length; slot++)
			{
				var slotObject = new GameObject($"UnitSlot_{slot + 1:00}");
				slotObject.transform.SetParent(padObject.transform, false);
				slotObject.transform.localPosition = CampSquadLayoutSolver.ResolveUnitSlotPosition(
					padIndex,
					slot,
					CampSquadLayoutSolver.UnitSlotsPerPad) - center;
				slotObject.transform.localRotation = CampSquadLayoutSolver.ResolveUnitFacingRotation();
				unitSlots[slot] = slotObject.transform;
			}

			var vehicleSlot = new GameObject("VehicleSlot");
			vehicleSlot.transform.SetParent(padObject.transform, false);
			vehicleSlot.transform.localPosition = vehiclePosition - center;
			vehicleSlot.transform.localRotation = CampSquadLayoutSolver.ResolveVehicleSlotRotation(padIndex);

			CampSquadPadMarker marker = padObject.AddComponent<CampSquadPadMarker>();
			marker.Configure(padIndex, front.transform, unitSlots, vehicleSlot.transform);
			EditorUtility.SetDirty(marker);

			CreatePadNumber(padObject.transform, padIndex + 1);
		}
	}

	private static void CreatePadNumber(Transform _padTransform, int _number)
	{
		var labelObject = new GameObject($"PadNumber_{_number:00}");
		labelObject.transform.SetParent(_padTransform, false);
		labelObject.transform.localPosition = new Vector3(0f, 0.04f, 4.1f);
		labelObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
		TextMesh text = labelObject.AddComponent<TextMesh>();
		text.text = _number.ToString();
		text.fontSize = 80;
		text.characterSize = 0.08f;
		text.anchor = TextAnchor.MiddleCenter;
		text.alignment = TextAlignment.Center;
		text.color = new Color(0.86f, 0.86f, 0.8f, 0.9f);
		Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
		if (font == null)
			font = Resources.GetBuiltinResource<Font>("Arial.ttf");
		if (font != null)
		{
			text.font = font;
			MeshRenderer renderer = labelObject.GetComponent<MeshRenderer>();
			if (renderer != null)
				renderer.sharedMaterial = font.material;
		}
	}

	private static void CreateHomeMarkers(Transform _parent)
	{
		var homeRoot = new GameObject("HomeMarkers");
		homeRoot.transform.SetParent(_parent, false);

		int index = 0;
		for (int group = 0; group < CampHomeDistributor.GroupCount; group++)
		{
			int capacity = CampHomeDistributor.GroupCapacity(group);
			for (int slot = 0; slot < capacity; slot++)
			{
				var markerObject = new GameObject($"Home_{index + 1:00}");
				markerObject.transform.SetParent(homeRoot.transform, false);
				markerObject.transform.localPosition = CampHomeDistributor.DefaultMarkerPosition(group, slot);
				markerObject.transform.localRotation = Quaternion.identity;
				CampHomeMarker marker = markerObject.AddComponent<CampHomeMarker>();
				marker.Configure(index, group);
				EditorUtility.SetDirty(marker);
				index++;
			}
		}
	}

	private static void CreateTent(Transform _parent, string _name, Vector3 _position, Material _tentMaterial, Material _roofMaterial)
	{
		CreateBox(_name + "_Base", _parent, _position + new Vector3(0f, 1.1f, 0f), new Vector3(6.5f, 2.2f, 4.5f), _tentMaterial, c_GroundLayer, true);
		CreateBox(_name + "_Roof", _parent, _position + new Vector3(0f, 2.38f, 0f), new Vector3(7.2f, 0.36f, 5.2f), _roofMaterial, 0, false);
	}

	private static void BuildPerimeterBarriers(Transform _parent, Material _material)
	{
		const float northZ = 42f;
		const float southZ = -68f;
		const float sideX = 58f;
		for (float x = -56f; x <= 56f; x += 4f)
		{
			if (Mathf.Abs(x) < 4.5f)
				continue;
			CreateBox($"Barrier_N_{Mathf.RoundToInt(x):+0;-0}", _parent, new Vector3(x, 0.65f, northZ), new Vector3(3.2f, 1.3f, 0.5f), _material, c_GroundLayer, true);
			CreateBox($"Barrier_S_{Mathf.RoundToInt(x):+0;-0}", _parent, new Vector3(x, 0.65f, southZ), new Vector3(3.2f, 1.3f, 0.5f), _material, c_GroundLayer, true);
		}

		for (float z = -66f; z <= 40f; z += 4f)
		{
			if (Mathf.Abs(z - 18f) < 4.5f)
				continue;
			CreateBox($"Barrier_E_{Mathf.RoundToInt(z):+0;-0}", _parent, new Vector3(sideX, 0.65f, z), new Vector3(0.5f, 1.3f, 3.2f), _material, c_GroundLayer, true);
			CreateBox($"Barrier_W_{Mathf.RoundToInt(z):+0;-0}", _parent, new Vector3(-sideX, 0.65f, z), new Vector3(0.5f, 1.3f, 3.2f), _material, c_GroundLayer, true);
		}
	}

	private static GameObject CreateBox(
		string _name,
		Transform _parent,
		Vector3 _position,
		Vector3 _size,
		Material _material,
		int _layer,
		bool _keepCollider)
	{
		GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
		box.name = _name;
		box.layer = _layer;
		box.transform.SetParent(_parent, false);
		box.transform.localPosition = _position;
		box.transform.localRotation = Quaternion.identity;
		box.transform.localScale = _size;
		Renderer renderer = box.GetComponent<Renderer>();
		if (renderer != null)
			renderer.sharedMaterial = _material;
		if (!_keepCollider)
		{
			Collider collider = box.GetComponent<Collider>();
			if (collider != null)
				UnityEngine.Object.DestroyImmediate(collider);
		}

		return box;
	}

	private static Material EnsureMaterial(string _name, Color _color)
	{
		string path = $"{c_ProfileFolder}/{_name}.mat";
		Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (material == null)
		{
			Shader shader = Shader.Find("Universal Render Pipeline/Lit");
			if (shader == null)
				shader = Shader.Find("Standard");
			material = new Material(shader);
			AssetDatabase.CreateAsset(material, path);
		}

		if (material.HasProperty("_BaseColor"))
			material.SetColor("_BaseColor", _color);
		if (material.HasProperty("_Color"))
			material.SetColor("_Color", _color);
		EditorUtility.SetDirty(material);
		return material;
	}

	private static GameProfileService EnsureProfileService(GameDataCatalog _catalog, NewGameDefaults _defaults)
	{
		GameProfileService service = UnityEngine.Object.FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (service == null)
		{
			GameObject serviceObject = new GameObject("GameProfileService");
			service = serviceObject.AddComponent<GameProfileService>();
		}

		SetObjectReference(service, "m_Catalog", _catalog);
		SetObjectReference(service, "m_NewGameDefaults", _defaults);
		EditorUtility.SetDirty(service);
		return service;
	}

	private static CampRtsReferences ResolveRtsReferences(Scene _scene)
	{
		RtsUnitSelectionManager selection = UnityEngine.Object.FindAnyObjectByType<RtsUnitSelectionManager>(FindObjectsInactive.Include);
		MissionPrepSquadSpawner spawner = UnityEngine.Object.FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		MissionPrepScreenController screen = UnityEngine.Object.FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		MissionPrepLoadoutCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<MissionPrepLoadoutCoordinator>(FindObjectsInactive.Include);
		return new CampRtsReferences
		{
			Selection = selection,
			SquadSpawner = spawner,
			ScreenController = screen,
			LoadoutCoordinator = coordinator
		};
	}

	private static CampProfileObjects CreateCampObjects(
		GameDataCatalog _catalog,
		NewGameDefaults _defaults,
		GameProfileService _profileService,
		CampCinematicCameraController _cinematicCamera,
		CampCameraDirector _cameraDirector,
		CampRtsReferences _rts)
	{
		var systems = new GameObject("CampSystems");
		CampRosterService roster = systems.AddComponent<CampRosterService>();
		CampUnitLoadoutService loadout = systems.AddComponent<CampUnitLoadoutService>();
		CampProfileCaptureService capture = systems.AddComponent<CampProfileCaptureService>();
		CampMissionPrepProfileBridge bridge = systems.AddComponent<CampMissionPrepProfileBridge>();
		CampLegacyUiAdapter adapter = systems.AddComponent<CampLegacyUiAdapter>();
		CampSquadStagingService staging = systems.AddComponent<CampSquadStagingService>();
		CampSquadPreviewBridge previewBridge = systems.AddComponent<CampSquadPreviewBridge>();

		var saveUiObject = new GameObject("CampSaveUI");
		CampSaveIndicatorController saveIndicator = saveUiObject.AddComponent<CampSaveIndicatorController>();
		CampRecoveryPanelController recoveryPanel = saveUiObject.AddComponent<CampRecoveryPanelController>();

		return new CampProfileObjects
		{
			Catalog = _catalog,
			Defaults = _defaults,
			ProfileService = _profileService,
			Roster = roster,
			Loadout = loadout,
			Capture = capture,
			Bridge = bridge,
			Adapter = adapter,
			SaveIndicator = saveIndicator,
			RecoveryPanel = recoveryPanel,
			CinematicCamera = _cinematicCamera,
			CameraDirector = _cameraDirector,
			Staging = staging,
			PreviewBridge = previewBridge,
			Rts = _rts
		};
	}

	private static void ConfigureCampObjects(CampProfileObjects _objects)
	{
		SetObjectReference(_objects.Loadout, "m_Catalog", _objects.Catalog);
		SetObjectReference(_objects.Loadout, "m_ProfileService", _objects.ProfileService);

		SetObjectReference(_objects.Capture, "m_ProfileService", _objects.ProfileService);
		SetObjectReference(_objects.Capture, "m_Roster", _objects.Roster);
		SetObjectReference(_objects.Capture, "m_Catalog", _objects.Catalog);
		SetFloat(_objects.Capture, "m_AutoSaveDelay", 0.75f);
		SetFloat(_objects.Capture, "m_MaxAutoSaveWait", 5f);

		SetObjectReference(_objects.Bridge, "m_ProfileService", _objects.ProfileService);
		SetObjectReference(_objects.Bridge, "m_Catalog", _objects.Catalog);
		SetObjectReference(_objects.Bridge, "m_NewGameDefaults", _objects.Defaults);
		SetObjectReference(_objects.Bridge, "m_Roster", _objects.Roster);
		SetObjectReference(_objects.Bridge, "m_CaptureService", _objects.Capture);
		SetObjectReference(_objects.Bridge, "m_LoadoutService", _objects.Loadout);
		SetObjectReference(_objects.Bridge, "m_SquadSpawner", _objects.Rts.SquadSpawner);
		SetObjectReference(_objects.Bridge, "m_ScreenController", _objects.Rts.ScreenController);
		SetObjectReference(_objects.Bridge, "m_LoadoutCoordinator", _objects.Rts.LoadoutCoordinator);
		SetBool(_objects.Bridge, "m_CreateNewGameIfMissing", true);
		SetBool(_objects.Bridge, "m_LogBootstrap", true);

		SetObjectReference(_objects.Adapter, "m_CinematicCamera", _objects.CinematicCamera);
		SetObjectReference(_objects.Adapter, "m_CameraDirector", _objects.CameraDirector);
		SetObjectReference(_objects.Adapter, "m_RecoveryPanel", _objects.RecoveryPanel);
		SetObjectReference(_objects.Adapter, "m_RtsSelection", _objects.Rts.Selection);
		SetObjectReference(_objects.Adapter, "m_ScreenController", _objects.Rts.ScreenController);
		SetObjectReference(_objects.Adapter, "m_SquadSpawner", _objects.Rts.SquadSpawner);

		SetObjectReference(_objects.Staging, "m_ProfileService", _objects.ProfileService);
		SetObjectReference(_objects.Staging, "m_Roster", _objects.Roster);
		SetObjectReference(_objects.Staging, "m_SquadSpawner", _objects.Rts.SquadSpawner);
		SetObjectReference(_objects.Staging, "m_ProfileBridge", _objects.Bridge);
		SetObjectReference(_objects.Staging, "m_CaptureService", _objects.Capture);

		SetObjectReference(_objects.PreviewBridge, "m_CameraDirector", _objects.CameraDirector);
		SetObjectReference(_objects.PreviewBridge, "m_StagingService", _objects.Staging);

		SetObjectReference(_objects.SaveIndicator, "m_CaptureService", _objects.Capture);
		SetObjectReference(_objects.SaveIndicator, "m_ProfileService", _objects.ProfileService);
		SetBool(_objects.SaveIndicator, "m_BuildRuntimeUi", true);

		SetObjectReference(_objects.RecoveryPanel, "m_ProfileService", _objects.ProfileService);
		SetBool(_objects.RecoveryPanel, "m_ReloadSceneAfterBackup", true);
		SetBool(_objects.RecoveryPanel, "m_BuildRuntimeUi", true);

		EditorUtility.SetDirty(_objects.Loadout);
		EditorUtility.SetDirty(_objects.Capture);
		EditorUtility.SetDirty(_objects.Bridge);
		EditorUtility.SetDirty(_objects.Adapter);
		EditorUtility.SetDirty(_objects.Staging);
		EditorUtility.SetDirty(_objects.PreviewBridge);
		EditorUtility.SetDirty(_objects.SaveIndicator);
		EditorUtility.SetDirty(_objects.RecoveryPanel);
	}
	#endregion

	#region Assets And Settings
	private static void AddSceneToBuildSettings(string _scenePath)
	{
		var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
		for (int i = 0; i < scenes.Count; i++)
		{
			if (scenes[i].path == _scenePath)
				return;
		}

		scenes.Add(new EditorBuildSettingsScene(_scenePath, true));
		EditorBuildSettings.scenes = scenes.ToArray();
	}

	private static void EnsureFolder(string _folder)
	{
		if (AssetDatabase.IsValidFolder(_folder))
			return;

		string parent = Path.GetDirectoryName(_folder)?.Replace('\\', '/');
		string leaf = Path.GetFileName(_folder);
		if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
			EnsureFolder(parent);

		AssetDatabase.CreateFolder(parent, leaf);
	}
	#endregion

	#region Serialized Helpers
	private static void SetObjectReference(UnityEngine.Object _target, string _propertyName, UnityEngine.Object _value)
	{
		var serialized = new SerializedObject(_target);
		serialized.Update();
		SerializedProperty property = serialized.FindProperty(_propertyName);
		if (property == null)
		{
			Debug.LogError($"BaseCampSceneBuilder: property '{_propertyName}' not found on {_target.name}.");
			return;
		}

		property.objectReferenceValue = _value;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void SetBool(UnityEngine.Object _target, string _propertyName, bool _value)
	{
		var serialized = new SerializedObject(_target);
		serialized.Update();
		SerializedProperty property = serialized.FindProperty(_propertyName);
		if (property == null)
		{
			Debug.LogError($"BaseCampSceneBuilder: property '{_propertyName}' not found on {_target.name}.");
			return;
		}

		property.boolValue = _value;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void SetFloat(UnityEngine.Object _target, string _propertyName, float _value)
	{
		var serialized = new SerializedObject(_target);
		serialized.Update();
		SerializedProperty property = serialized.FindProperty(_propertyName);
		if (property == null)
		{
			Debug.LogError($"BaseCampSceneBuilder: property '{_propertyName}' not found on {_target.name}.");
			return;
		}

		property.floatValue = _value;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void SetInt(UnityEngine.Object _target, string _propertyName, int _value)
	{
		var serialized = new SerializedObject(_target);
		serialized.Update();
		SerializedProperty property = serialized.FindProperty(_propertyName);
		if (property == null)
		{
			Debug.LogError($"BaseCampSceneBuilder: property '{_propertyName}' not found on {_target.name}.");
			return;
		}

		property.intValue = _value;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}

	private static void SetBounds(UnityEngine.Object _target, string _propertyName, Bounds _value)
	{
		var serialized = new SerializedObject(_target);
		serialized.Update();
		SerializedProperty property = serialized.FindProperty(_propertyName);
		if (property == null)
		{
			Debug.LogError($"BaseCampSceneBuilder: property '{_propertyName}' not found on {_target.name}.");
			return;
		}

		property.boundsValue = _value;
		serialized.ApplyModifiedPropertiesWithoutUndo();
	}
	#endregion

	#region Private Types
	private struct CampEnvironmentRefs
	{
		public Transform Root;
		public Transform SpawnedUnitsParent;
		public Transform UnitMarkerRoot;
		public Transform VehicleMarkerRoot;
	}

	private struct CampRtsReferences
	{
		public RtsUnitSelectionManager Selection;
		public MissionPrepSquadSpawner SquadSpawner;
		public MissionPrepScreenController ScreenController;
		public MissionPrepLoadoutCoordinator LoadoutCoordinator;
	}

	private sealed class CampProfileObjects
	{
		public GameDataCatalog Catalog;
		public NewGameDefaults Defaults;
		public GameProfileService ProfileService;
		public CampRosterService Roster;
		public CampUnitLoadoutService Loadout;
		public CampProfileCaptureService Capture;
		public CampMissionPrepProfileBridge Bridge;
		public CampLegacyUiAdapter Adapter;
		public CampSaveIndicatorController SaveIndicator;
		public CampRecoveryPanelController RecoveryPanel;
		public CampCinematicCameraController CinematicCamera;
		public CampCameraDirector CameraDirector;
		public CampSquadStagingService Staging;
		public CampSquadPreviewBridge PreviewBridge;
		public CampRtsReferences Rts;
	}
	#endregion
}
#endif
