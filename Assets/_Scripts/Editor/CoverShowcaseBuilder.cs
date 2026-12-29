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
/// Builds Assets/Scenes/Tests/CoverShowcase.unity: three open-ground cover stations
/// (1 — 1.25 standing aim fence, 2 — 2.50 tall wall right edge, 3 — 2.50 tall wall left edge).
/// Each station has one real player unit and its own target that travels on a clear 8 m radius
/// 360-degree orbit. Station 1 supports Blind overhead; tall walls support side blind poses
/// (BlindRight / BlindLeft) and station 3 leans left with WeaponHold_L_Aim.
/// </summary>
public static class CoverShowcaseBuilder
{
	#region Constants
	private const string c_TargetScenePath = "Assets/Scenes/Tests/CoverShowcase.unity";
	private const string c_NavMeshAssetPath = "Assets/Scenes/Tests/NavMesh-CoverShowcase.asset";
	private const string c_WorldProfilePath = "Assets/_Data/Tactical/CombatArenaWorldProfile.asset";
	private const string c_MaterialFolder = "Assets/GameData/CoverShowcase";
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const string c_WeaponItemPath = "Assets/GameData/Inventory/M4/Item_Weapon_M4_ModA_1.asset";
	private const string c_MagazineItemPath = "Assets/GameData/Inventory/M4/Item_Mag_M4_556_30.asset";
	private const string c_BackpackItemPath = "Assets/GameData/Inventory/Backpacks/Item_Backpack_1.asset";
	private const string c_AmmoPath = "Assets/GameData/Shooting/Ammo_556x45mmNATO.asset";

	private const int c_GroundLayer = 6;
	private const float c_WallHeight = ArenaCoverSpec.TallWallHeight;
	private const float c_WallThickness = ArenaCoverSpec.WallThickness;
	private const float c_CoverLength = 3.0f;
	private const float c_OrbitRadius = 8f;
	private const float c_StationLabelLift = 0.8f;
	private const float c_CameraX = 0f;
	private const float c_CameraY = 36f;
	private const float c_CameraZ = -30f;
	private const float c_CameraLookY = 0.3f;
	private static readonly float[] s_StationX = { -18f, 0f, 18f };
	#endregion

	#region Menu / Batch
	[MenuItem("Tools/Tests/Build Cover Showcase Scene")]
	public static void BuildFromMenu()
	{
		Build();
	}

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

		Material groundMat = EnsureMaterial("CoverShowcase_Ground", new Color(0.3f, 0.33f, 0.29f, 1f), false);
		Material wallMat = EnsureMaterial("CoverShowcase_Wall", new Color(0.58f, 0.55f, 0.5f, 1f), false);
		Material fenceMat = EnsureMaterial("CoverShowcase_Fence", new Color(0.47f, 0.34f, 0.22f, 1f), false);

		GameObject root = new GameObject("CoverShowcase");
		Transform geometry = CreateGroup(root.transform, "Geometry");
		CreateBox(geometry, "Ground", new Vector3(0f, -0.1f, 0f), new Vector3(70f, 0.2f, 32f),
			groundMat, c_GroundLayer);

		Transform stationsRoot = CreateGroup(root.transform, "Stations");
		List<CoverShowcaseStationSpec> specs = BuildStations(stationsRoot, wallMat, fenceMat);

		Camera camera = BuildCamera();
		BuildLighting();

		GameObject systemsRoot = new GameObject("GameSystems");
		systemsRoot.transform.SetParent(root.transform, false);
		systemsRoot.AddComponent<UnitVisionRegistry>();
		ConfigureRtsSelection(systemsRoot, camera);

		GameObject worldGo = new GameObject("TacticalWorld");
		worldGo.transform.SetParent(root.transform, false);
		TacticalWorld world = worldGo.AddComponent<TacticalWorld>();
		TacticalWorldProfile profile = AssetDatabase.LoadAssetAtPath<TacticalWorldProfile>(c_WorldProfilePath);
		if (profile == null)
			throw new InvalidOperationException("[CoverShowcase] Missing world profile: " + c_WorldProfilePath);
		world.AssignProfile(profile);
		world.SetBakeBounds(new Bounds(new Vector3(0f, 1f, 0f), new Vector3(64f, 4f, 12f)), true);
		world.SetEnableZoneTacticalIntegration(true);
		world.SetUseNewCoverSlots(true);

		int zones = BuildNavMeshAndTacticalWorld(root, world);
		ValidateFreeStandingPlacement(root.transform);
		ValidateStationZones(specs, world);

		CoverShowcaseController controller = root.AddComponent<CoverShowcaseController>();
		ConfigureController(controller, camera, world, specs);

		EditorSceneManager.MarkSceneDirty(target);
		EditorSceneManager.SaveScene(target, c_TargetScenePath);
		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
		EnsureBuildSettingsScene();
		Debug.Log("[CoverShowcase] scene built: " + c_TargetScenePath + " stations=" + specs.Count + " zones=" + zones);
	}
	#endregion

	#region Stations
	private static List<CoverShowcaseStationSpec> BuildStations(
		Transform _stationsRoot,
		Material _wallMat,
		Material _fenceMat)
	{
		var specs = new List<CoverShowcaseStationSpec>(3);

		CoverShowcaseStationSpec fence = BuildFenceStation(
			_stationsRoot, "Station_01_StandingFence", "1", "Стоячий забор",
			"StandingFence · 1.25 м · 3.0×0.25 м · второе укрытие",
			"Peek: DirectStanding — стоя в прицеливании (Aiming, ствол 1.39 м); режим «Вслепую» — Hide + стрельба поверх (Crouch_WeaponHold_Overhead, ствол 1.28 м)",
			"Hide: HighReady; тело обычный Crouch, руки CoverHideArms/Crouch_HighReady",
			"Станция 1: фиксированный пик стоя / вслепую; цель вращается по кругу 360°",
			new Vector3(s_StationX[0], 0f, 0f), 0f, c_CoverLength, ArenaCoverSpec.StandingAimCoverHeight,
			ArenaCoverPiece.Kind.StandingAimFence, _fenceMat, ProtectionZoneType.Wall, CoverPeekKind.DirectStanding, true, 1.35f, -1f);
		fence.ConfigureTargetOrbit(new Vector3(s_StationX[0], 0f, 0f), c_OrbitRadius, 0f);
		fence.SetBayBounds(s_StationX[0] - 3f, s_StationX[0] + 3f);
		specs.Add(fence);

		CoverShowcaseStationSpec tallRight = BuildTallWallStation(
			_stationsRoot, "Station_02_TallWall", "2", "Высокая стена — правый край",
			"TallWall · 2.50 м · 3.0×0.4 м · высокое укрытие",
			"Peek: SideRight — фиксированная точка пика у правого края (наклон 26°); корень не двигается",
			"Hide: HighReady стоя за стеной; полная скрытность — в переднем секторе",
			"Станция 2: фиксированный пик; цель вращается по кругу 360° (тыл/бок — юнит следит, не убегает)",
			new Vector3(s_StationX[1], 0f, 0f), _wallMat, CoverPeekKind.SideRight, 0.20f, 1);
		tallRight.ConfigureTargetOrbit(new Vector3(s_StationX[1], 0f, 0f), c_OrbitRadius, 0f);
		tallRight.SetHidePositionOffset(new Vector3(-0.45f, 0f, 0f));
		tallRight.SetBayBounds(s_StationX[1] - 3f, s_StationX[1] + 3f);
		specs.Add(tallRight);

		CoverShowcaseStationSpec tallLeft = BuildTallWallStation(
			_stationsRoot, "Station_03_TallWall_Left", "3", "Высокая стена — левый край",
			"TallWall · 2.50 м · 3.0×0.4 м · высокое укрытие",
			"Peek: SideLeft — фиксированная точка пика у левого края (наклон 26°), прицеливание с левого плеча (WeaponHold_L_Aim); корень не двигается",
			"Hide: HighReady стоя за стеной; полная скрытность — в переднем секторе",
			"Станция 3: фиксированный пик; цель вращается по кругу 360° (тыл/бок — юнит следит, не убегает)",
			new Vector3(s_StationX[2], 0f, 0f), _wallMat, CoverPeekKind.SideLeft, -0.20f, -1);
		tallLeft.ConfigureTargetOrbit(new Vector3(s_StationX[2], 0f, 0f), c_OrbitRadius, 0f);
		tallLeft.SetHidePositionOffset(new Vector3(0.45f, 0f, 0f));
		tallLeft.SetBayBounds(s_StationX[2] - 3f, s_StationX[2] + 3f);
		specs.Add(tallLeft);
		return specs;
	}

	private static CoverShowcaseStationSpec BuildFenceStation(
		Transform _root,
		string _name,
		string _number,
		string _title,
		string _coverInfo,
		string _peekInfo,
		string _hideInfo,
		string _note,
		Vector3 _position,
		float _yaw,
		float _length,
		float _height,
		ArenaCoverPiece.Kind _kind,
		Material _material,
		ProtectionZoneType _zoneType,
		CoverPeekKind _peekKind,
		bool _restrictZoneType,
		float _labelHeight,
		float _zoneCenterTolerance)
	{
		GameObject station = CreateStationRoot(_root, _name, _position);
		GameObject pieceRoot = new GameObject(_name + "_Piece");
		pieceRoot.transform.SetParent(station.transform, false);
		pieceRoot.transform.localPosition = Vector3.zero;
		pieceRoot.transform.localRotation = Quaternion.Euler(0f, _yaw, 0f);
		ArenaCoverPiece piece = pieceRoot.AddComponent<ArenaCoverPiece>();
		piece.Configure(_kind, _height, _length, ArenaCoverSpec.FenceThickness);
		CreateBox(pieceRoot.transform, "Slab", new Vector3(0f, _height * 0.5f, 0f),
			new Vector3(_length, _height, ArenaCoverSpec.FenceThickness), _material);
		Transform label = CreateLabelAnchor(station.transform, _height + _labelHeight, 0f);
		CoverShowcaseStationSpec spec = station.AddComponent<CoverShowcaseStationSpec>();
		spec.Configure(_number, _title, _coverInfo, _peekInfo, _hideInfo, _note,
			piece.transform, label, _zoneType, _restrictZoneType, _peekKind, 0.6f, _zoneCenterTolerance);
		return spec;
	}

	private static CoverShowcaseStationSpec BuildTallWallStation(
		Transform _root,
		string _name,
		string _number,
		string _title,
		string _coverInfo,
		string _peekInfo,
		string _hideInfo,
		string _note,
		Vector3 _position,
		Material _material,
		CoverPeekKind _peekKind,
		float _fixedPeekRightOffset,
		int _fixedPeekLeanSide)
	{
		GameObject station = CreateStationRoot(_root, _name, _position);
		GameObject pieceRoot = new GameObject(_name + "_Piece");
		pieceRoot.transform.SetParent(station.transform, false);
		pieceRoot.transform.localPosition = Vector3.zero;
		pieceRoot.transform.localRotation = Quaternion.identity;
		ArenaCoverPiece piece = pieceRoot.AddComponent<ArenaCoverPiece>();
		piece.Configure(ArenaCoverPiece.Kind.TallWall, c_WallHeight, c_CoverLength, c_WallThickness);
		CreateBox(pieceRoot.transform, "Slab", new Vector3(0f, c_WallHeight * 0.5f, 0f),
			new Vector3(c_CoverLength, c_WallHeight, c_WallThickness), _material);
		Transform label = CreateLabelAnchor(station.transform, c_WallHeight + c_StationLabelLift, 0f);
		CoverShowcaseStationSpec spec = station.AddComponent<CoverShowcaseStationSpec>();
		spec.Configure(_number, _title, _coverInfo, _peekInfo, _hideInfo, _note,
			piece.transform, label, ProtectionZoneType.Wall, true, _peekKind, 0.6f, -1f);
		spec.ConfigureFixedPeek(_fixedPeekRightOffset, 0.02f, 3, _fixedPeekLeanSide);
		return spec;
	}

	private static GameObject CreateStationRoot(Transform _parent, string _name, Vector3 _position)
	{
		GameObject station = new GameObject(_name);
		station.transform.SetParent(_parent, false);
		station.transform.localPosition = _position;
		return station;
	}

	private static Transform CreateLabelAnchor(Transform _station, float _y, float _z)
	{
		GameObject anchor = new GameObject("LabelAnchor");
		anchor.transform.SetParent(_station, false);
		anchor.transform.localPosition = new Vector3(0f, _y, _z);
		return anchor.transform;
	}

	private static Transform CreateGroup(Transform _parent, string _name)
	{
		GameObject group = new GameObject(_name);
		group.transform.SetParent(_parent, false);
		return group.transform;
	}

	private static GameObject CreateBox(
		Transform _parent,
		string _name,
		Vector3 _localPosition,
		Vector3 _localScale,
		Material _material,
		int _layer = 0)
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

	#region Camera / Lighting / RTS / NavMesh / Bake
	private static Camera BuildCamera()
	{
		GameObject cameraGo = new GameObject("Main Camera");
		cameraGo.tag = "MainCamera";
		cameraGo.transform.position = new Vector3(c_CameraX, c_CameraY, c_CameraZ);
		Vector3 lookTarget = new Vector3(0f, c_CameraLookY, 0f);
		cameraGo.transform.rotation = Quaternion.LookRotation(lookTarget - cameraGo.transform.position, Vector3.up);
		Camera camera = cameraGo.AddComponent<Camera>();
		camera.fieldOfView = 60f;
		camera.nearClipPlane = 0.3f;
		camera.farClipPlane = 280f;
		camera.clearFlags = CameraClearFlags.SolidColor;
		camera.backgroundColor = new Color(0.1f, 0.12f, 0.15f, 1f);
		cameraGo.AddComponent<AudioListener>();
		RtsSceneFlyCameraController fly = cameraGo.AddComponent<RtsSceneFlyCameraController>();
		SerializedObject so = new SerializedObject(fly);
		SetObjectReference(so, "m_Camera", camera);
		SetBounds(so, "m_WorldBounds", new Bounds(new Vector3(0f, 0f, 0f), new Vector3(80f, 24f, 38f)));
		SetFloat(so, "m_BoundsPadding", 6f);
		SetFloat(so, "m_MinFlightY", 2f);
		SetFloat(so, "m_MaxFlightY", 70f);
		SetBool(so, "m_ClampHorizontalBounds", true);
		SetBool(so, "m_BlockInputOverUi", false);
		so.ApplyModifiedPropertiesWithoutUndo();
		return camera;
	}

	private static void ConfigureRtsSelection(GameObject _systemsRoot, Camera _camera)
	{
		RtsUnitSelectionManager manager = _systemsRoot.AddComponent<RtsUnitSelectionManager>();
		SerializedObject so = new SerializedObject(manager);
		SetObjectReference(so, "m_SelectionCamera", _camera);
		SetInt(so, "m_SelectionRaycastMask", 128);
		SetInt(so, "m_CommandGroundMask", 64);
		SetBool(so, "m_SelectFirstPlayerUnitOnStart", false);
		SetBool(so, "m_BlockPointerOverUi", true);
		so.ApplyModifiedPropertiesWithoutUndo();
		EditorUtility.SetDirty(manager);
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
		RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
		RenderSettings.ambientLight = new Color(0.52f, 0.55f, 0.6f, 1f);
	}

	private static int BuildNavMeshAndTacticalWorld(GameObject _root, TacticalWorld _world)
	{
		NavMeshSurface surface = _root.AddComponent<NavMeshSurface>();
		surface.collectObjects = CollectObjects.All;
		surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
		surface.layerMask = ~0;
		Physics.SyncTransforms();
		surface.BuildNavMesh();
		NavMeshData data = surface.navMeshData;
		if (data == null)
			throw new InvalidOperationException("[CoverShowcase] NavMeshSurface produced no NavMeshData");
		AssetDatabase.CreateAsset(data, c_NavMeshAssetPath);
		surface.navMeshData = AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath);
		EditorUtility.SetDirty(surface);

		int zones = TacticalWorldBaker.Bake(_world);
		EditorUtility.SetDirty(_world);
		Debug.Log("[CoverShowcase] baked zones=" + zones + " navReachable=" +
			TacticalWorldBaker.NavMeshReachable(_world.ResolveWorldBakeBounds()));
		return zones;
	}
	#endregion

	#region Validation
	private static void ValidateFreeStandingPlacement(Transform _arenaRoot)
	{
		const int coverProbeMask = (1 << 0) | (1 << 9) | (1 << 11);
		const float probeBottomY = 0.30f;
		const float probeTopY = 1.50f;
		Physics.SyncTransforms();
		ArenaCoverPiece[] pieces = _arenaRoot.GetComponentsInChildren<ArenaCoverPiece>(true);
		var violations = new List<string>(8);
		var normals = new List<Vector3>(4);
		float probeTravel = CoverSlotSpec.OpenApproachDepth - CoverSlotSpec.Standoff - CoverSlotSpec.CapsuleRadius;
		int checkedCount = 0;
		for (int i = 0; i < pieces.Length; i++)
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
					bounds.center.x + normal.x * halfSupport, 0f,
					bounds.center.z + normal.z * halfSupport);
				Vector3 anchor = facePoint + normal * CoverSlotSpec.Standoff;
				anchor.y = 0f;
				Vector3 bottom = anchor + Vector3.up * probeBottomY;
				Vector3 top = anchor + Vector3.up * probeTopY;
				bool blocked = Physics.CheckCapsule(bottom, top, CoverSlotSpec.CapsuleRadius, coverProbeMask,
					QueryTriggerInteraction.Ignore);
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
					": no open approach side");
		}

		if (violations.Count > 0)
		{
			var builder = new StringBuilder();
			builder.Append("[CoverShowcase] cover placement violations: ").Append(violations.Count);
			for (int i = 0; i < violations.Count; i++)
				builder.Append("\n  ").Append(violations[i]);
			Debug.LogError(builder.ToString());
			throw new InvalidOperationException("CoverShowcase cover placement validation failed: " + violations.Count);
		}

		Debug.Log("[CoverShowcase] free-standing covers validated: " + checkedCount);
	}

	private static void ValidateStationZones(List<CoverShowcaseStationSpec> _specs, TacticalWorld _world)
	{
		IReadOnlyList<BakedProtectionZoneRecord> records = _world.Zones;
		for (int i = 0; i < _specs.Count; i++)
		{
			CoverShowcaseStationSpec spec = _specs[i];
			if (spec == null || spec.Anchor == null)
				throw new InvalidOperationException("[CoverShowcase] station spec/anchor missing at " + i);
			Collider[] colliders = spec.Anchor.GetComponentsInChildren<Collider>(true);
			Bounds bounds = colliders.Length > 0 ? colliders[0].bounds : new Bounds(spec.Anchor.position, Vector3.one);
			for (int c = 1; c < colliders.Length; c++)
				if (colliders[c] != null)
					bounds.Encapsulate(colliders[c].bounds);
			int matched = 0;
			for (int r = 0; r < records.Count; r++)
			{
				ProtectionZone zone = records[r].ToZone();
				if (zone == null)
					continue;
				Vector3 center = zone.Center;
				float pad = spec.SlotSearchPadding;
				bool near = center.x >= bounds.min.x - pad && center.x <= bounds.max.x + pad &&
				            center.z >= bounds.min.z - pad && center.z <= bounds.max.z + pad;
				if (!near || (spec.RestrictZoneType && zone.GeometryType != spec.ZoneType))
					continue;
				matched++;
			}

			if (matched == 0)
			{
				Debug.LogError("[CoverShowcase] station [" + spec.Number + "] " + spec.Title +
					": no baked zones of expected type " + spec.ZoneType + " near anchor " + spec.Anchor.position);
				throw new InvalidOperationException("CoverShowcase station has no expected baked zones: " + spec.gameObject.name);
			}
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
	#endregion

	#region Controller Wiring
	private static void ConfigureController(
		CoverShowcaseController _controller,
		Camera _camera,
		TacticalWorld _world,
		List<CoverShowcaseStationSpec> _specs)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		ItemDefinition weapon = AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_WeaponItemPath);
		ItemDefinition magazine = AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_MagazineItemPath);
		ItemDefinition backpack = AssetDatabase.LoadAssetAtPath<ItemDefinition>(c_BackpackItemPath);
		AmmoDefinition ammo = AssetDatabase.LoadAssetAtPath<AmmoDefinition>(c_AmmoPath);
		if (prefab == null)
			throw new InvalidOperationException("[CoverShowcase] Unit prefab missing: " + c_UnitPrefabPath);
		if (weapon == null)
			throw new InvalidOperationException("[CoverShowcase] Weapon item missing: " + c_WeaponItemPath);
		if (magazine == null)
			throw new InvalidOperationException("[CoverShowcase] Magazine item missing: " + c_MagazineItemPath);
		if (ammo == null)
			throw new InvalidOperationException("[CoverShowcase] Ammo missing: " + c_AmmoPath);

		SerializedObject so = new SerializedObject(_controller);
		SetObjectReference(so, "m_Camera", _camera);
		SetObjectReference(so, "m_World", _world);
		SetObjectReference(so, "m_UnitPrefab", prefab);
		SetObjectReference(so, "m_Weapon", weapon);
		SetObjectReference(so, "m_Magazine", magazine);
		SetObjectReference(so, "m_Backpack", backpack);
		SetObjectReference(so, "m_Ammo", ammo);
		SetInt(so, "m_SpareMagazines", 8);
		SetFloat(so, "m_PeekHideTransitionSeconds", 0.25f);
		SerializedProperty stations = so.FindProperty("m_Stations");
		if (stations != null)
		{
			stations.arraySize = _specs.Count;
			for (int i = 0; i < _specs.Count; i++)
				stations.GetArrayElementAtIndex(i).objectReferenceValue = _specs[i];
		}

		so.ApplyModifiedPropertiesWithoutUndo();
		EditorUtility.SetDirty(_controller);
	}
	#endregion

	#region Helpers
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
			throw new InvalidOperationException("[CoverShowcase] Scene GUID missing: " + c_TargetScenePath);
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

				return;
			}
		}

		scenes.Add(new EditorBuildSettingsScene(c_TargetScenePath, true));
		EditorBuildSettings.scenes = scenes.ToArray();
		AssetDatabase.SaveAssets();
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
