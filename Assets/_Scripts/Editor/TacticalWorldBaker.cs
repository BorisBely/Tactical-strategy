#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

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
			CalibrateArenaOpenings(zones, version);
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

	private static void CalibrateArenaOpenings(List<ProtectionZone> _zones, int _geometryVersion)
	{
		ArenaCoverPiece[] pieces = Object.FindObjectsByType<ArenaCoverPiece>(FindObjectsInactive.Exclude);
		var doors = new List<ArenaCoverPiece>(16);
		var windows = new List<ArenaCoverPiece>(8);
		for (int i = 0; i < pieces.Length; i++)
		{
			ArenaCoverPiece piece = pieces[i];
			if (piece == null)
				continue;
			if (piece.PieceKind == ArenaCoverPiece.Kind.WallDoor)
				doors.Add(piece);
			else if (piece.PieceKind == ArenaCoverPiece.Kind.WallWindow)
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
					Vector3 p = windows[w].transform.position;
					float dx = zone.Center.x - p.x;
					float dz = zone.Center.z - p.z;
					if (dx * dx + dz * dz < 0.25f)
						remove = true;
				}
			}

			if (remove)
				_zones.RemoveAt(i);
		}

		for (int i = 0; i < doors.Count; i++)
			_zones.Add(CreateMarkerZone(doors[i], false, _geometryVersion));
		for (int i = 0; i < windows.Count; i++)
			_zones.Add(CreateMarkerZone(windows[i], true, _geometryVersion));
	}

	private static ProtectionZone CreateMarkerZone(ArenaCoverPiece _piece, bool _window, int _geometryVersion)
	{
		Vector3 center = _piece.transform.position;
		center.y = 0f;
		Transform parent = _piece.transform.parent;
		bool horizontalWall = parent != null && parent.name.StartsWith("Wall_Z_", System.StringComparison.Ordinal);
		Vector3 axis = horizontalWall ? Vector3.right : Vector3.forward;
		Vector3 normal = horizontalWall ? Vector3.forward : Vector3.right;
		float width = Mathf.Max(0.5f, _piece.Width);
		float half = width * 0.5f;
		ProtectionCapabilities capabilities = ProtectionCapabilities.CanPeek |
		                                      ProtectionCapabilities.CanStepLeft |
		                                      ProtectionCapabilities.CanStepRight;
		if (_window)
			capabilities |= ProtectionCapabilities.CanFireThrough | ProtectionCapabilities.CanObserveThrough;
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
			NavMeshValid = NavMesh.SamplePosition(center + normal * 0.45f, out _, 1.5f, NavMesh.AllAreas),
			Protection = new ProtectionHeightProfile
			{
				HeightMeters = 2f,
				Standing = new CoverProtectionProfile { Head = 1f, Torso = 1f, Pelvis = 1f, Legs = 1f },
				Crouch = new CoverProtectionProfile { Head = 1f, Torso = 1f, Pelvis = 1f, Legs = 1f },
				RearProtection = 0f,
				SideProtection = 0f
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
