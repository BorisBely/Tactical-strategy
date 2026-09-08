using UnityEngine;

/// <summary>
/// #13.2D.11 immutable geometry snapshot. No UnitId, ThreatDirection, DesiredPosition, Exposure, Occupancy.
/// </summary>
public readonly struct SharedProtectionGeometryView
{
	#region Public Fields
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly ProtectionZoneType GeometryType;
	public readonly Vector3 Center;
	public readonly Vector3 Axis;
	public readonly float Width;
	public readonly float Depth;
	public readonly Vector3 SurfaceNormal;
	public readonly ProtectionCapabilities Capabilities;
	public readonly bool NavMeshValid;
	public readonly ProtectionZone Snapshot;
	#endregion

	#region Constructors
	public SharedProtectionGeometryView(
		int _zoneId,
		int _geometryVersion,
		ProtectionZoneType _geometryType,
		Vector3 _center,
		Vector3 _axis,
		float _width,
		float _depth,
		Vector3 _surfaceNormal,
		ProtectionCapabilities _capabilities,
		bool _navMeshValid,
		ProtectionZone _snapshot)
	{
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		GeometryType = _geometryType;
		Center = _center;
		Axis = _axis;
		Width = _width;
		Depth = _depth;
		SurfaceNormal = _surfaceNormal;
		Capabilities = _capabilities;
		NavMeshValid = _navMeshValid;
		Snapshot = _snapshot;
	}
	#endregion

	#region Public Properties
	public bool IsValid => Snapshot != null;
	#endregion
}

/// <summary>
/// #13.2D.11 shared geometry prepare. Caches geometry, never DesiredPosition.
/// </summary>
public static class ZonePositionSharedGeometry
{
	#region Private Fields
	private static ProtectionZone s_Live;
	private static SharedProtectionGeometryView s_View;
	private static int s_PrepareCount;
	private static int s_SolveCount;
	private static int s_GeometryBuildCount;
	private static int s_PhysicsQueryCount;
	#endregion

	#region Public Properties
	public static int PrepareCount => s_PrepareCount;

	public static int SolveCount => s_SolveCount;

	public static int GeometryBuildCount => s_GeometryBuildCount;

	public static int PhysicsQueryCount => s_PhysicsQueryCount;
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_Live = null;
		s_View = default;
		s_PrepareCount = 0;
		s_SolveCount = 0;
		s_GeometryBuildCount = 0;
		s_PhysicsQueryCount = 0;
	}

	public static void NoteSolve()
	{
		s_SolveCount++;
	}

	public static SharedProtectionGeometryView Prepare(ProtectionZone _zone)
	{
		if (_zone == null)
			return default;

		ProtectionZone snapshot = Clone(_zone);
		s_View = new SharedProtectionGeometryView(
			snapshot.ZoneId,
			snapshot.GeometryVersion,
			snapshot.GeometryType,
			snapshot.Center,
			snapshot.Axis,
			snapshot.Width,
			snapshot.Depth,
			snapshot.SurfaceNormal,
			snapshot.Capabilities,
			snapshot.NavMeshValid,
			snapshot);
		s_Live = _zone;
		s_PrepareCount++;
		s_GeometryBuildCount++;
		return s_View;
	}

	public static SharedProtectionGeometryView GetOrPrepare(ProtectionZone _zone)
	{
		if (_zone == null)
			return default;
		if (CanReuse(_zone))
			return s_View;
		return Prepare(_zone);
	}

	public static bool IsSnapshotCurrent(ProtectionZone _zone)
	{
		return CanReuse(_zone);
	}
	#endregion

	#region Private Methods
	private static bool CanReuse(ProtectionZone _zone)
	{
		if (_zone == null || s_Live == null || !s_View.IsValid)
			return false;
		if (!ReferenceEquals(s_Live, _zone))
			return false;
		if (s_View.ZoneId != _zone.ZoneId || s_View.GeometryVersion != _zone.GeometryVersion)
			return false;
		return GeometryUnchanged(_zone, s_View.Snapshot);
	}

	private static bool GeometryUnchanged(ProtectionZone _live, ProtectionZone _snapshot)
	{
		if (_live == null || _snapshot == null)
			return false;
		return _live.ZoneId == _snapshot.ZoneId &&
		       _live.GeometryType == _snapshot.GeometryType &&
		       _live.Center == _snapshot.Center &&
		       _live.Axis == _snapshot.Axis &&
		       _live.Width == _snapshot.Width &&
		       _live.Depth == _snapshot.Depth &&
		       _live.ProtectionHeight == _snapshot.ProtectionHeight &&
		       _live.Protection.Equals(_snapshot.Protection) &&
		       _live.SurfaceNormal == _snapshot.SurfaceNormal &&
		       _live.Capabilities == _snapshot.Capabilities &&
		       _live.RegionId.Equals(_snapshot.RegionId) &&
		       _live.GeometryVersion == _snapshot.GeometryVersion &&
		       _live.NavMeshValid == _snapshot.NavMeshValid &&
		       _live.OpeningCenter == _snapshot.OpeningCenter &&
		       _live.OpeningAxis == _snapshot.OpeningAxis &&
		       _live.OpeningWidth == _snapshot.OpeningWidth &&
		       _live.LeftOffset == _snapshot.LeftOffset &&
		       _live.RightOffset == _snapshot.RightOffset &&
		       _live.WindowCenter == _snapshot.WindowCenter &&
		       _live.WindowAxis == _snapshot.WindowAxis &&
		       _live.WindowWidth == _snapshot.WindowWidth &&
		       _live.HasFrame == _snapshot.HasFrame &&
		       _live.HasTransparentPane == _snapshot.HasTransparentPane &&
		       _live.CornerFacing == _snapshot.CornerFacing &&
		       _live.CornerNormalA == _snapshot.CornerNormalA &&
		       _live.CornerNormalB == _snapshot.CornerNormalB &&
		       _live.CornerDirectionA == _snapshot.CornerDirectionA &&
		       _live.CornerDirectionB == _snapshot.CornerDirectionB &&
		       _live.CornerVertex == _snapshot.CornerVertex &&
		       _live.CornerMinRadius == _snapshot.CornerMinRadius &&
		       _live.CornerMaxRadius == _snapshot.CornerMaxRadius &&
		       _live.CornerHalfAngleDegrees == _snapshot.CornerHalfAngleDegrees &&
		       _live.CornerOrientation == _snapshot.CornerOrientation &&
		       _live.EdgeDirection == _snapshot.EdgeDirection &&
		       _live.EdgeKind == _snapshot.EdgeKind &&
		       _live.ObstacleExtents == _snapshot.ObstacleExtents;
	}

	private static ProtectionZone Clone(ProtectionZone _source)
	{
		return new ProtectionZone
		{
			ZoneId = _source.ZoneId,
			GeometryType = _source.GeometryType,
			Center = _source.Center,
			Axis = _source.Axis,
			Width = _source.Width,
			Depth = _source.Depth,
			ProtectionHeight = _source.ProtectionHeight,
			Protection = _source.Protection,
			SurfaceNormal = _source.SurfaceNormal,
			Capabilities = _source.Capabilities,
			RegionId = _source.RegionId,
			GeometryVersion = _source.GeometryVersion,
			NavMeshValid = _source.NavMeshValid,
			OpeningCenter = _source.OpeningCenter,
			OpeningAxis = _source.OpeningAxis,
			OpeningWidth = _source.OpeningWidth,
			LeftOffset = _source.LeftOffset,
			RightOffset = _source.RightOffset,
			WindowCenter = _source.WindowCenter,
			WindowAxis = _source.WindowAxis,
			WindowWidth = _source.WindowWidth,
			HasFrame = _source.HasFrame,
			HasTransparentPane = _source.HasTransparentPane,
			CornerFacing = _source.CornerFacing,
			CornerNormalA = _source.CornerNormalA,
			CornerNormalB = _source.CornerNormalB,
			CornerDirectionA = _source.CornerDirectionA,
			CornerDirectionB = _source.CornerDirectionB,
			CornerVertex = _source.CornerVertex,
			CornerMinRadius = _source.CornerMinRadius,
			CornerMaxRadius = _source.CornerMaxRadius,
			CornerHalfAngleDegrees = _source.CornerHalfAngleDegrees,
			CornerOrientation = _source.CornerOrientation,
			EdgeDirection = _source.EdgeDirection,
			EdgeKind = _source.EdgeKind,
			ObstacleExtents = _source.ObstacleExtents
		};
	}
	#endregion
}
