#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor bake of #13.2C ProtectionGeometry into <see cref="TacticalWorld"/>. Play only reads the bake.
/// Candidate point bake is cleared: #13 selection still uses injected sources / leftover records.
/// </summary>
public static class TacticalWorldBaker
{
	#region Public Methods
	public static int Bake(TacticalWorld _world)
	{
		if (_world == null)
			return 0;
		Bounds worldBounds = _world.ResolveWorldBakeBounds();
		Scene scene = _world.gameObject.scene;
		Physics.SyncTransforms();
		var settings = new CoverGenerationSettings { ConfirmSurfaceWithPhysics = true };
		var generator = new ProtectionZoneGenerator(
			new PhysicsCoverGeometrySource(),
			new NavMeshCoverProbe(1.2f),
			new PhysicsCoverClearanceProbe(),
			settings,
			new PhysicsCoverOcclusionProbe(),
			new CoverClassificationSettings(),
			new PhysicsCoverWindowProbe());
		var zones = new List<ProtectionZone>(64);
		try
		{
			EditorUtility.DisplayProgressBar("Bake Protection Zones", "collecting geometry", 0.35f);
			int version = _world.NextGeometryVersion();
			generator.Generate(worldBounds, version, zones);
			CalibrateArenaOpenings(zones, version, worldBounds, scene);
			zones.Sort(ProtectionZoneDedup.Compare);
			for (int i = 0; i < zones.Count; i++)
				zones[i].ZoneId = i + 1;
			EditorUtility.DisplayProgressBar("Bake Protection Zones", "writing " + zones.Count + " zones", 0.85f);
		}
		finally
		{
			EditorUtility.ClearProgressBar();
		}

		var records = new List<BakedProtectionZoneRecord>(zones.Count);
		for (int i = 0; i < zones.Count; i++)
			records.Add(BakedProtectionZoneRecord.FromZone(zones[i]));
		_world.ReplaceBake(null);
		return _world.ReplaceZones(records);
	}

	public static bool NavMeshReachable(Bounds _worldBounds)
	{
		return NavMesh.SamplePosition(_worldBounds.center, out _, 8f, NavMesh.AllAreas);
	}

	public static void CalibrateArenaOpenings(
		List<ProtectionZone> _zones,
		int _geometryVersion,
		Bounds _worldBounds,
		Scene _scene)
	{
		if (_zones == null)
			return;
		ArenaCoverPiece[] pieces = Object.FindObjectsByType<ArenaCoverPiece>(FindObjectsInactive.Exclude);
		var doors = new List<ArenaCoverPiece>(16);
		var windows = new List<ArenaCoverPiece>(8);
		for (int i = 0; i < pieces.Length; i++)
		{
			ArenaCoverPiece piece = pieces[i];
			if (piece == null)
				continue;
			if (_scene.IsValid() && piece.gameObject.scene != _scene)
				continue;
			if (!CoverSpatialMath.ContainsPlanar(_worldBounds, piece.transform.position))
				continue;
			if (piece.PieceKind != ArenaCoverPiece.Kind.WallDoor &&
			    piece.PieceKind != ArenaCoverPiece.Kind.WallWindow)
				continue;
			if (!TryGetMarkerAxes(piece, out _, out _))
			{
				Debug.LogWarning("[TacticalWorldBaker] Arena opening marker '" + piece.name +
				                 "' has unrecognized wall parent; skipped.");
				continue;
			}

			if (piece.PieceKind == ArenaCoverPiece.Kind.WallDoor)
				doors.Add(piece);
			else
				windows.Add(piece);
		}

		if (doors.Count == 0 && windows.Count == 0)
			return;

		for (int i = _zones.Count - 1; i >= 0; i--)
		{
			ProtectionZone zone = _zones[i];
			bool remove = zone.GeometryType == ProtectionZoneType.Opening ||
			              zone.GeometryType == ProtectionZoneType.Window ||
			              zone.GeometryType == ProtectionZoneType.Edge;
			if (!remove && zone.GeometryType == ProtectionZoneType.Obstacle)
			{
				for (int w = 0; w < windows.Count && !remove; w++)
				{
					if (IsWindowSillObstacle(zone, windows[w]))
						remove = true;
				}
			}

			if (remove)
				_zones.RemoveAt(i);
		}

		var occlusion = new PhysicsCoverOcclusionProbe();
		var classSettings = new CoverClassificationSettings();
		for (int i = 0; i < doors.Count; i++)
			_zones.Add(CreateMarkerZone(doors[i], false, _geometryVersion, occlusion, classSettings));
		for (int i = 0; i < windows.Count; i++)
			_zones.Add(CreateMarkerZone(windows[i], true, _geometryVersion, occlusion, classSettings));
	}

	private static bool TryGetMarkerAxes(ArenaCoverPiece _piece, out Vector3 _axis, out Vector3 _normal)
	{
		Transform parent = _piece.transform.parent;
		if (parent != null && parent.name.StartsWith("Wall_Z_", System.StringComparison.Ordinal))
		{
			_axis = Vector3.right;
			_normal = Vector3.forward;
			return true;
		}

		if (parent != null && parent.name.StartsWith("Wall_X_", System.StringComparison.Ordinal))
		{
			_axis = Vector3.forward;
			_normal = Vector3.right;
			return true;
		}

		_axis = default;
		_normal = default;
		return false;
	}

	private static bool IsWindowSillObstacle(ProtectionZone _obstacle, ArenaCoverPiece _window)
	{
		Vector3 window = _window.transform.position;
		float dx = _obstacle.Center.x - window.x;
		float dz = _obstacle.Center.z - window.z;
		const float c_MaxSillOffset = 0.15f;
		if (dx * dx + dz * dz > c_MaxSillOffset * c_MaxSillOffset)
			return false;
		if (_obstacle.ProtectionHeight > ArenaCoverSpec.WindowSillHeight + 0.15f)
			return false;
		return Mathf.Abs(_obstacle.Width - Mathf.Max(0.5f, _window.Width)) <= 0.3f;
	}

	private static ProtectionZone CreateMarkerZone(
		ArenaCoverPiece _piece,
		bool _window,
		int _geometryVersion,
		ICoverOcclusionProbe _occlusion,
		CoverClassificationSettings _classSettings)
	{
		Vector3 center = _piece.transform.position;
		center.y = 0f;
		TryGetMarkerAxes(_piece, out Vector3 axis, out Vector3 normal);
		float width = Mathf.Max(0.5f, _piece.Width);
		float half = width * 0.5f;
		ProtectionCapabilities capabilities = ProtectionCapabilities.CanPeek |
		                                      ProtectionCapabilities.CanStepLeft |
		                                      ProtectionCapabilities.CanStepRight;
		if (_window)
			capabilities |= ProtectionCapabilities.CanFireThrough | ProtectionCapabilities.CanObserveThrough;
		CoverClassifier.SampleProtection(
			center,
			normal,
			_occlusion,
			_classSettings,
			out CoverProtectionProfile standing,
			out CoverProtectionProfile crouch);
		float rear = 0f;
		float side = 0f;
		if (_occlusion != null)
		{
			Vector3 hip = center + Vector3.up * 1f;
			rear = _occlusion.IsBlocked(hip, hip - normal * 0.85f) ? 1f : 0f;
			Vector3 tangent = Vector3.Cross(Vector3.up, normal);
			if (tangent.sqrMagnitude > 0.01f)
			{
				tangent.Normalize();
				float a = _occlusion.IsBlocked(hip, hip + tangent * 0.85f) ? 1f : 0f;
				float b = _occlusion.IsBlocked(hip, hip - tangent * 0.85f) ? 1f : 0f;
				side = Mathf.Max(a, b);
			}
		}

		bool navMeshValid = NavMesh.SamplePosition(center + normal * 0.45f, out _, 1.5f, NavMesh.AllAreas) ||
		                    NavMesh.SamplePosition(center - normal * 0.45f, out _, 1.5f, NavMesh.AllAreas);
		var zone = new ProtectionZone
		{
			GeometryType = _window ? ProtectionZoneType.Window : ProtectionZoneType.Opening,
			Center = center,
			Axis = axis,
			Width = width,
			Depth = 0.65f,
			ProtectionHeight = 2f,
			SurfaceNormal = normal,
			Capabilities = capabilities,
			OpeningCenter = center,
			OpeningAxis = axis,
			OpeningWidth = width,
			LeftOffset = half,
			RightOffset = half,
			GeometryVersion = _geometryVersion,
			RegionId = CoverSpatialMath.WorldToRegion(center, CoverSpatialMath.DefaultRegionSizeMeters),
			NavMeshValid = navMeshValid,
			Protection = new ProtectionHeightProfile
			{
				HeightMeters = 2f,
				Standing = standing,
				Crouch = crouch,
				RearProtection = rear,
				SideProtection = side
			}
		};
		if (_window)
		{
			zone.WindowCenter = center;
			zone.WindowAxis = axis;
			zone.WindowWidth = width;
			zone.HasFrame = true;
			zone.HasTransparentPane = true;
		}

		return zone;
	}
	#endregion
}
#endif
