using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Calibration contract for bake geometry heights, tilted/sunk obstacles, arena opening markers
/// and marker protection profiles.
/// </summary>
public sealed class CoverCalibrationEditModeTests
{
	[Test]
	public void PhysicsCoverGeometrySource_BoxFaces_UseVerticalFaceTopAboveGround()
	{
		var surfaces = new List<CoverGeometrySurface>();
		var source = new PhysicsCoverGeometrySource();
		GameObject low = new GameObject("CalibrationLowFence");
		GameObject tilted = new GameObject("CalibrationTiltedBox");
		GameObject sunk = new GameObject("CalibrationSunkBox");
		try
		{
			BoxCollider lowBox = low.AddComponent<BoxCollider>();
			lowBox.size = new Vector3(3f, 0.75f, 0.25f);
			low.transform.position = new Vector3(0f, 0.375f, 0f);
			Physics.SyncTransforms();
			var bounds = new Bounds(new Vector3(0f, 1f, 0f), new Vector3(4f, 4f, 4f));
			source.Collect(CoverSpatialMath.WorldToRegion(bounds.center, CoverSpatialMath.DefaultRegionSizeMeters), bounds, surfaces);
			Assert.That(surfaces.Count, Is.EqualTo(2), "3 x 0.75 x 0.25 fence gives two long faces (narrow ends below min length)");
			for (int i = 0; i < surfaces.Count; i++)
				Assert.That(surfaces[i].Height, Is.EqualTo(0.75f).Within(0.001f), "low fence top above ground");

			BoxCollider tiltedBox = tilted.AddComponent<BoxCollider>();
			tiltedBox.size = new Vector3(1.2f, 1.35f, 1.2f);
			tilted.transform.position = new Vector3(10f, 1f, 0f);
			tilted.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
			Physics.SyncTransforms();
			surfaces.Clear();
			bounds = new Bounds(new Vector3(10f, 1f, 0f), new Vector3(4f, 4f, 4f));
			source.Collect(CoverSpatialMath.WorldToRegion(bounds.center, CoverSpatialMath.DefaultRegionSizeMeters), bounds, surfaces);
			Assert.That(surfaces.Count, Is.GreaterThan(0));
			float maxTop = tiltedBox.bounds.max.y;
			float observedMax = float.MinValue;
			for (int i = 0; i < surfaces.Count; i++)
			{
				Assert.That(surfaces[i].Height, Is.LessThanOrEqualTo(maxTop + 0.001f),
					"face top must not exceed the tilted collider world top");
				observedMax = Mathf.Max(observedMax, surfaces[i].Height);
			}

			Assert.That(observedMax, Is.EqualTo(maxTop).Within(0.001f));

			BoxCollider sunkBox = sunk.AddComponent<BoxCollider>();
			sunkBox.size = new Vector3(1.2f, 1.2f, 1.2f);
			sunk.transform.position = new Vector3(20f, -0.1f, 0f);
			Physics.SyncTransforms();
			surfaces.Clear();
			bounds = new Bounds(new Vector3(20f, 1f, 0f), new Vector3(4f, 4f, 4f));
			source.Collect(CoverSpatialMath.WorldToRegion(bounds.center, CoverSpatialMath.DefaultRegionSizeMeters), bounds, surfaces);
			Assert.That(surfaces.Count, Is.EqualTo(0), "sunk box with top 0.5 m below min face height gives no wall surfaces");
		}
		finally
		{
			Object.DestroyImmediate(low);
			Object.DestroyImmediate(tilted);
			Object.DestroyImmediate(sunk);
		}
	}

	[Test]
	public void ProtectionZoneObstacle_TiltedAndSunkBoxes_UseWorldTopAndBottom()
	{
		var settings = new CoverGenerationSettings();
		GameObject tilted = new GameObject("CalibrationTiltedCrate");
		GameObject sunkLow = new GameObject("CalibrationSunkLowCrate");
		GameObject sunkPartial = new GameObject("CalibrationSunkPartialCrate");
		try
		{
			BoxCollider tiltedBox = tilted.AddComponent<BoxCollider>();
			tiltedBox.size = new Vector3(1.2f, 1.2f, 1.2f);
			tilted.transform.position = new Vector3(0f, 0.5f, 0f);
			tilted.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
			Physics.SyncTransforms();
			Assert.That(ProtectionZoneObstacle.TryFromCollider(tiltedBox, settings, out CoverObstacleSilhouette silhouette), Is.True);
			Assert.That(silhouette.Extents.y, Is.EqualTo(tiltedBox.bounds.max.y).Within(0.001f),
				"tilted obstacle protection height is the world top, not the rotated edge length");

			BoxCollider sunkLowBox = sunkLow.AddComponent<BoxCollider>();
			sunkLowBox.size = new Vector3(1.2f, 1.2f, 1.2f);
			sunkLow.transform.position = new Vector3(0f, -0.1f, 0f);
			Physics.SyncTransforms();
			Assert.That(ProtectionZoneObstacle.TryFromCollider(sunkLowBox, settings, out _), Is.False,
				"sunk crate with top 0.5 m is below min obstacle height");

			BoxCollider sunkPartialBox = sunkPartial.AddComponent<BoxCollider>();
			sunkPartialBox.size = new Vector3(1.2f, 1.2f, 1.2f);
			sunkPartial.transform.position = new Vector3(0f, 0.2f, 0f);
			Physics.SyncTransforms();
			Assert.That(ProtectionZoneObstacle.TryFromCollider(sunkPartialBox, settings, out CoverObstacleSilhouette partial), Is.True);
			Assert.That(partial.Extents.y, Is.EqualTo(0.8f).Within(0.001f), "sunk crate top is 0.8 m above ground");
		}
		finally
		{
			Object.DestroyImmediate(tilted);
			Object.DestroyImmediate(sunkLow);
			Object.DestroyImmediate(sunkPartial);
		}
	}

	[Test]
	public void CalibrateArenaOpenings_FiltersSceneBounds_PreservesNearbyCrates_IsIdempotent()
	{
		Scene scene = SceneManager.GetActiveScene();
		var zones = new List<ProtectionZone>
		{
			new ProtectionZone { ZoneId = 900, GeometryType = ProtectionZoneType.Opening, Center = new Vector3(0f, 0f, -2f), Width = 2.6f },
			new ProtectionZone { ZoneId = 901, GeometryType = ProtectionZoneType.Window, Center = new Vector3(2f, 0f, -2f), Width = 1.2f },
			new ProtectionZone { ZoneId = 902, GeometryType = ProtectionZoneType.Edge, Center = new Vector3(3f, 0f, -2f), Width = 0.9f },
			new ProtectionZone
			{
				ZoneId = 903,
				GeometryType = ProtectionZoneType.Obstacle,
				Center = new Vector3(5f, 0f, 0f),
				Width = 1.2f,
				ProtectionHeight = ArenaCoverSpec.WindowSillHeight,
				ObstacleExtents = new Vector3(0.4f, ArenaCoverSpec.WindowSillHeight, 1.2f)
			},
			new ProtectionZone
			{
				ZoneId = 904,
				GeometryType = ProtectionZoneType.Obstacle,
				Center = new Vector3(5.4f, 0f, 0f),
				Width = 1.0f,
				ProtectionHeight = ArenaCoverSpec.WindowSillHeight,
				ObstacleExtents = new Vector3(1f, ArenaCoverSpec.WindowSillHeight, 1f)
			},
			new ProtectionZone
			{
				ZoneId = 905,
				GeometryType = ProtectionZoneType.Obstacle,
				Center = new Vector3(2f, 0f, 4f),
				Width = 1.0f,
				ProtectionHeight = ArenaCoverSpec.WindowSillHeight,
				ObstacleExtents = new Vector3(1f, ArenaCoverSpec.WindowSillHeight, 1f)
			}
		};
		var roots = new List<GameObject>();
		Scene otherScene = EditorSceneManager.NewPreviewScene();
		GameObject otherSceneRoot = null;
		try
		{
			Transform zWall = CreateRoot("Wall_Z_Test", new Vector3(0f, 0f, 0f), scene, roots);
			CreateMarker(zWall, "Door_Z", new Vector3(0f, 0f, 0f), ArenaCoverPiece.Kind.WallDoor, 1.6f);
			CreateMarker(zWall, "Door_OutOfBounds", new Vector3(50f, 0f, 50f), ArenaCoverPiece.Kind.WallDoor, 1.6f);
			Transform xWall = CreateRoot("Wall_X_Test", new Vector3(5f, 0f, 0f), scene, roots);
			CreateMarker(xWall, "Window_X", new Vector3(0f, 0f, 0f), ArenaCoverPiece.Kind.WallWindow, 1.2f);
			Transform misc = CreateRoot("MiscWall", new Vector3(2f, 0f, 2f), scene, roots);
			CreateMarker(misc, "Door_UnknownParent", Vector3.zero, ArenaCoverPiece.Kind.WallDoor, 1.6f);
			otherSceneRoot = new GameObject("Wall_Z_OtherScene");
			otherSceneRoot.transform.position = new Vector3(3f, 0f, 3f);
			CreateMarker(otherSceneRoot.transform, "Door_OtherScene", Vector3.zero, ArenaCoverPiece.Kind.WallDoor, 1.6f);
			SceneManager.MoveGameObjectToScene(otherSceneRoot, otherScene);

			var bounds = new Bounds(new Vector3(2f, 0f, 0f), new Vector3(20f, 10f, 20f));
			LogAssert.Expect(LogType.Warning, new Regex("unrecognized wall parent"));
			TacticalWorldBaker.CalibrateArenaOpenings(zones, 7, bounds, scene);

			Assert.That(zones.Count, Is.EqualTo(4), "two kept crates + one door + one window");
			AssertKeepingObstacle(zones, 904);
			AssertKeepingObstacle(zones, 905);
			ProtectionZone door = FindZone(zones, ProtectionZoneType.Opening);
			Assert.That(door, Is.Not.Null);
			Assert.That(door.Center.x, Is.EqualTo(0f).Within(0.001f));
			Assert.That(door.Center.z, Is.EqualTo(0f).Within(0.001f));
			Assert.That(door.Axis, Is.EqualTo(Vector3.right));
			Assert.That(door.SurfaceNormal, Is.EqualTo(Vector3.forward));
			Assert.That(door.Width, Is.EqualTo(1.6f).Within(0.001f));
			Assert.That((door.Capabilities & ProtectionCapabilities.CanFireThrough), Is.EqualTo(ProtectionCapabilities.None));
			ProtectionZone window = FindZone(zones, ProtectionZoneType.Window);
			Assert.That(window, Is.Not.Null);
			Assert.That(window.Center.x, Is.EqualTo(5f).Within(0.001f));
			Assert.That(window.Axis, Is.EqualTo(Vector3.forward));
			Assert.That(window.SurfaceNormal, Is.EqualTo(Vector3.right));
			Assert.That(window.Width, Is.EqualTo(1.2f).Within(0.001f));
			Assert.That((window.Capabilities & (ProtectionCapabilities.CanFireThrough | ProtectionCapabilities.CanObserveThrough)),
				Is.EqualTo(ProtectionCapabilities.CanFireThrough | ProtectionCapabilities.CanObserveThrough));
			Assert.That(window.HasTransparentPane, Is.True);
			Assert.That(window.WindowWidth, Is.EqualTo(1.2f).Within(0.001f));
			Assert.That(IsFullProtection(door), Is.False, "door marker must not claim full cover protection");
			Assert.That(IsFullProtection(window), Is.False, "window marker must not claim full cover protection");

			LogAssert.Expect(LogType.Warning, new Regex("unrecognized wall parent"));
			TacticalWorldBaker.CalibrateArenaOpenings(zones, 7, bounds, scene);
			Assert.That(zones.Count, Is.EqualTo(4), "repeated calibration must be idempotent");
			Assert.That(FindZone(zones, ProtectionZoneType.Opening), Is.Not.Null);
			Assert.That(FindZone(zones, ProtectionZoneType.Window), Is.Not.Null);
			AssertKeepingObstacle(zones, 904);
			AssertKeepingObstacle(zones, 905);
		}
		finally
		{
			if (otherSceneRoot != null)
				Object.DestroyImmediate(otherSceneRoot);
			EditorSceneManager.ClosePreviewScene(otherScene);
			for (int i = 0; i < roots.Count; i++)
			{
				if (roots[i] != null)
					Object.DestroyImmediate(roots[i]);
			}
		}
	}

	private static Transform CreateRoot(string _name, Vector3 _position, Scene _scene, List<GameObject> _roots)
	{
		GameObject root = new GameObject(_name);
		root.transform.position = _position;
		if (root.scene != _scene)
			SceneManager.MoveGameObjectToScene(root, _scene);
		_roots.Add(root);
		return root.transform;
	}

	private static void CreateMarker(
		Transform _parent,
		string _name,
		Vector3 _localPosition,
		ArenaCoverPiece.Kind _kind,
		float _width)
	{
		GameObject marker = new GameObject(_name);
		marker.transform.SetParent(_parent, false);
		marker.transform.localPosition = _localPosition;
		marker.AddComponent<ArenaCoverPiece>().Configure(_kind, ArenaCoverSpec.TallWallHeight, _width, ArenaCoverSpec.WallThickness);
	}

	private static ProtectionZone FindZone(List<ProtectionZone> _zones, ProtectionZoneType _type)
	{
		for (int i = 0; i < _zones.Count; i++)
		{
			if (_zones[i].GeometryType == _type)
				return _zones[i];
		}

		return null;
	}

	private static void AssertKeepingObstacle(List<ProtectionZone> _zones, int _zoneId)
	{
		for (int i = 0; i < _zones.Count; i++)
		{
			if (_zones[i].GeometryType == ProtectionZoneType.Obstacle && _zones[i].ZoneId == _zoneId)
				return;
		}

		Assert.Fail("obstacle zone " + _zoneId + " must be preserved");
	}

	private static bool IsFullProtection(ProtectionZone _zone)
	{
		CoverProtectionProfile s = _zone.Protection.Standing;
		CoverProtectionProfile c = _zone.Protection.Crouch;
		return s.Head >= 0.99f && s.Torso >= 0.99f && s.Pelvis >= 0.99f && s.Legs >= 0.99f &&
		       c.Head >= 0.99f && c.Torso >= 0.99f && c.Pelvis >= 0.99f && c.Legs >= 0.99f;
	}
}
