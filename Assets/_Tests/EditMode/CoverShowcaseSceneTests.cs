using System.Collections.Generic;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public sealed class CoverShowcaseSceneTests
{
	private const string c_ScenePath = "Assets/Scenes/Tests/CoverShowcase.unity";
	private const string c_NavMeshAssetPath = "Assets/Scenes/Tests/NavMesh-CoverShowcase.asset";

	[Test]
	public void CoverShowcaseScene_HasTwoOpenStations_OrbitSliders_AndControllerWiring()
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
			CoverShowcaseController controller = FindInScene<CoverShowcaseController>(roots);
			TacticalWorld world = FindInScene<TacticalWorld>(roots);
			NavMeshSurface navSurface = FindInScene<NavMeshSurface>(roots);
			RtsSceneFlyCameraController flyCamera = FindInScene<RtsSceneFlyCameraController>(roots);
			UnitVisionRegistry visionRegistry = FindInScene<UnitVisionRegistry>(roots);
			RtsUnitSelectionManager selection = FindInScene<RtsUnitSelectionManager>(roots);
			Assert.That(controller, Is.Not.Null, "CoverShowcaseController missing");
			Assert.That(world, Is.Not.Null, "TacticalWorld missing");
			Assert.That(navSurface, Is.Not.Null, "NavMeshSurface missing");
			Assert.That(flyCamera, Is.Not.Null, "RtsSceneFlyCameraController missing");
			Assert.That(visionRegistry, Is.Not.Null, "UnitVisionRegistry missing");
			Assert.That(selection, Is.Not.Null, "RtsUnitSelectionManager missing");

			Camera mainCamera = flyCamera.GetComponent<Camera>();
			Assert.That(mainCamera, Is.Not.Null);
			Assert.That(mainCamera.CompareTag("MainCamera"), Is.True);
			AssertReferenceInScene(scene, flyCamera, "m_Camera", mainCamera);
			AssertReferenceInScene(scene, selection, "m_SelectionCamera", mainCamera);
			Assert.That(GetSerializedInt(selection, "m_SelectionRaycastMask", -1), Is.EqualTo(128));
			Assert.That(GetSerializedInt(selection, "m_CommandGroundMask", -1), Is.EqualTo(64));
			Assert.That(GetSerializedBool(selection, "m_SelectFirstPlayerUnitOnStart", true), Is.False);
			Assert.That(GetSerializedBool(selection, "m_BlockPointerOverUi", false), Is.True);

			Assert.That(navSurface.navMeshData, Is.Not.Null);
			Assert.That(AssetDatabase.LoadAssetAtPath<NavMeshData>(c_NavMeshAssetPath), Is.Not.Null);
			Assert.That(world.EnableZoneTacticalIntegration, Is.True);
			Assert.That(world.UseNewCoverSlots, Is.True);
			Assert.That(world.Zones.Count, Is.EqualTo(10), "three showcase stations bake 10 zones");

			AssertReferenceInScene(scene, controller, "m_Camera", mainCamera);
			AssertReferenceInScene(scene, controller, "m_World", world);
			Assert.That(GetObjectReference(controller, "m_UnitPrefab"), Is.Not.Null);
			Assert.That(GetObjectReference(controller, "m_Weapon"), Is.Not.Null);
			Assert.That(GetObjectReference(controller, "m_Magazine"), Is.Not.Null);
			Assert.That(GetObjectReference(controller, "m_Backpack"), Is.Not.Null);
			Assert.That(GetObjectReference(controller, "m_Ammo"), Is.Not.Null);
			Assert.That(GetSerializedFloat(controller, "m_PeekHideTransitionSeconds", 0f), Is.EqualTo(0.25f).Within(0.001f));
			Assert.That(GetSerializedInt(controller, "m_PeekMode", -1), Is.EqualTo((int)CoverPeekMode.Aiming),
				"showcase peek mode defaults to Aiming");

			SerializedProperty stations = GetProperty(controller, "m_Stations");
			Assert.That(stations.arraySize, Is.EqualTo(3), "three stations: 1.25 fence, 2.5 wall right edge, 2.5 wall left edge");
			var expectedNumbers = new[] { "1", "2", "3" };
			var expectedPeek = new Dictionary<string, CoverPeekKind>
			{
				{ "1", CoverPeekKind.DirectStanding },
				{ "2", CoverPeekKind.SideRight },
				{ "3", CoverPeekKind.SideLeft }
			};
			var expectedCenters = new Dictionary<string, float> { { "1", -18f }, { "2", 0f }, { "3", 18f } };
			for (int i = 0; i < stations.arraySize; i++)
			{
				CoverShowcaseStationSpec spec = stations.GetArrayElementAtIndex(i).objectReferenceValue as CoverShowcaseStationSpec;
				Assert.That(spec, Is.Not.Null, "station spec missing at " + i);
				Assert.That(spec.Number, Is.EqualTo(expectedNumbers[i]));
				Assert.That(spec.Anchor, Is.Not.Null);
				Assert.That(spec.LabelAnchor, Is.Not.Null);
				Assert.That(spec.ZoneType, Is.EqualTo(ProtectionZoneType.Wall));
				Assert.That(spec.PeekKindFilter, Is.EqualTo(expectedPeek[spec.Number]));
				Assert.That(spec.TargetSliderEnabled, Is.True, "every new station has its own target slider: " + spec.Number);
				Assert.That(spec.TargetSliderMinAngleDegrees, Is.EqualTo(0f));
				Assert.That(spec.TargetSliderMaxAngleDegrees, Is.EqualTo(360f));
				Assert.That(spec.TargetOrbitRadius, Is.EqualTo(8f).Within(0.001f));
				Assert.That(spec.TargetOrbitCenter.x, Is.EqualTo(expectedCenters[spec.Number]).Within(0.01f));
				bool fixedPeek = spec.Number != "1";
				Assert.That(spec.FixedPeekEnabled, Is.EqualTo(fixedPeek));
				if (fixedPeek)
				{
					int expectedSide = spec.Number == "2" ? 1 : -1;
					float expectedOffsetX = spec.Number == "2" ? -0.45f : 0.45f;
					Assert.That(spec.FixedPeekLeanLevel, Is.EqualTo(3));
					Assert.That(spec.FixedPeekLeanSide, Is.EqualTo(expectedSide));
					Assert.That(spec.FixedPeekRightOffset, Is.EqualTo(expectedSide * 0.20f).Within(0.01f));
					Assert.That(spec.HidePositionOffset.x, Is.EqualTo(expectedOffsetX).Within(0.01f));
				}
				else
				{
					Assert.That(spec.HidePositionOffset.sqrMagnitude, Is.LessThan(0.0001f));
				}
			}

			List<ArenaCoverPiece> pieces = new List<ArenaCoverPiece>();
			List<MeshFilter> meshFilters = new List<MeshFilter>();
			for (int i = 0; i < roots.Length; i++)
			{
				pieces.AddRange(roots[i].GetComponentsInChildren<ArenaCoverPiece>(true));
				meshFilters.AddRange(roots[i].GetComponentsInChildren<MeshFilter>(true));
			}

			int standingAimFence = 0;
			int standingFence = 0;
			int tallWall = 0;
			for (int i = 0; i < pieces.Count; i++)
			{
				ArenaCoverPiece piece = pieces[i];
				switch (piece.PieceKind)
				{
					case ArenaCoverPiece.Kind.StandingAimFence:
						standingAimFence++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.StandingAimCoverHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.StandingFence:
						standingFence++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.StandingFenceHeight).Within(0.001f));
						break;
					case ArenaCoverPiece.Kind.TallWall:
						tallWall++;
						Assert.That(piece.Height, Is.EqualTo(ArenaCoverSpec.TallWallHeight).Within(0.001f));
						break;
				}
			}

			Assert.That(standingAimFence, Is.EqualTo(1), "station 1 is the 1.25 standing aim fence");
			Assert.That(standingFence, Is.Zero, "no 1.75 standing fence station in the showcase");
			Assert.That(tallWall, Is.EqualTo(2), "stations 2 and 3 are the 2.5 tall walls");
			Assert.That(pieces.Count, Is.EqualTo(3), "three station cover pieces exist");
			Assert.That(FindTransformNamed(scene, "BayWalls"), Is.Null, "open arena must not have corridor walls");

			for (int i = 0; i < meshFilters.Count; i++)
			{
				MeshFilter filter = meshFilters[i];
				if (filter != null && filter.sharedMesh != null)
					Assert.That(filter.sharedMesh.name, Is.EqualTo("Cube"), "built-in primitives only: " + filter.name);
			}

			bool inBuildSettings = false;
			string sceneGuid = AssetDatabase.AssetPathToGUID(c_ScenePath);
			EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
			for (int i = 0; i < buildScenes.Length; i++)
				if (buildScenes[i].path == c_ScenePath && buildScenes[i].enabled)
					inBuildSettings = buildScenes[i].guid.ToString() == sceneGuid;
			Assert.That(inBuildSettings, Is.True);
		}
		finally
		{
			if (opened)
				EditorSceneManager.CloseScene(scene, true);
		}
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

	private static SerializedProperty GetProperty(Object _target, string _name)
	{
		SerializedObject so = new SerializedObject(_target);
		SerializedProperty property = so.FindProperty(_name);
		Assert.That(property, Is.Not.Null, "Property not found: " + _name);
		return property;
	}

	private static Object GetObjectReference(Object _target, string _name)
	{
		return GetProperty(_target, _name).objectReferenceValue;
	}

	private static int GetSerializedInt(Object _target, string _name, int _default)
	{
		SerializedProperty property = new SerializedObject(_target).FindProperty(_name);
		return property != null ? property.intValue : _default;
	}

	private static float GetSerializedFloat(Object _target, string _name, float _default)
	{
		SerializedProperty property = new SerializedObject(_target).FindProperty(_name);
		return property != null ? property.floatValue : _default;
	}

	private static bool GetSerializedBool(Object _target, string _name, bool _default)
	{
		SerializedProperty property = new SerializedObject(_target).FindProperty(_name);
		return property != null ? property.boolValue : _default;
	}

	private static Transform FindTransformNamed(Scene _scene, string _name)
	{
		GameObject[] roots = _scene.GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int c = 0; c < children.Length; c++)
				if (children[c].name == _name)
					return children[c];
		}

		return null;
	}

	private static void AssertReferenceInScene(Scene _scene, Object _target, string _propertyName, Object _expected)
	{
		SerializedProperty property = GetProperty(_target, _propertyName);
		Assert.That(property.objectReferenceValue, Is.Not.Null, _propertyName + " is not assigned");
		Assert.That(property.objectReferenceValue, Is.SameAs(_expected), _propertyName + " points to another object");
		if (property.objectReferenceValue is Component component)
			Assert.That(component.gameObject.scene, Is.EqualTo(_scene), _propertyName + " references another scene");
	}
}
