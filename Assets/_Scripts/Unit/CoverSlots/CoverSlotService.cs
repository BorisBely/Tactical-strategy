using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lazy cover slot store over baked ProtectionZones (stage 2+): target-side queries for hover
/// and multi-cover radius collection for occupancy orders (revision 4).
/// No Update, no per-frame work; idle cost is zero.
/// </summary>
public sealed class CoverSlotService
{
	#region Constants
	private const float c_ZoneGridCellSize = 8f;
	private const float c_ZoneGridPadding = 1.5f;
	#endregion

	#region Private Fields
	private readonly IReadOnlyList<BakedProtectionZoneRecord> m_Records;
	private readonly int m_FixedGeometryVersion;
	private readonly Bounds m_Bounds;
	private readonly CoverSlotResolver m_Resolver;
	private readonly Dictionary<int, ProtectionZone> m_ZonesById = new Dictionary<int, ProtectionZone>(128);
	private readonly Dictionary<int, List<CoverSlot>> m_SlotsByZone = new Dictionary<int, List<CoverSlot>>(64);
	private readonly Dictionary<int, CoverSlot> m_SlotIndex = new Dictionary<int, CoverSlot>(256);
	private readonly List<ProtectionZone> m_ZoneList = new List<ProtectionZone>(128);
	private readonly Dictionary<long, List<int>> m_ZoneGrid = new Dictionary<long, List<int>>(128);
	private readonly List<int> m_GridZoneIndices = new List<int>(32);
	private readonly HashSet<int> m_GridSeen = new HashSet<int>();
	private readonly List<ProtectionZone> m_CandidateZones = new List<ProtectionZone>(32);
	private readonly List<ProtectionZone> m_SeedZones = new List<ProtectionZone>(16);
	private readonly List<CoverSlot> m_ApproachSlotsScratch = new List<CoverSlot>(4);
	private readonly HashSet<int> m_CandidateZoneIds = new HashSet<int>();
	private readonly Dictionary<int, List<int>> m_ZoneClusterMembers = new Dictionary<int, List<int>>(64);
	private readonly List<int> m_ClusterKeys = new List<int>(16);
	private readonly List<Vector3> m_ClusterCenters = new List<Vector3>(16);
	private readonly List<int> m_ClusterCounts = new List<int>(16);
	private readonly List<Vector3> m_ClusterApproaches = new List<Vector3>(16);
	private readonly List<Vector3> m_ClusterBestNormals = new List<Vector3>(16);
	private readonly List<float> m_ClusterBestDots = new List<float>(16);
	private readonly List<CoverSlot> m_QueryScratch = new List<CoverSlot>(16);
	private bool m_IndexBuilt;
	private int m_TotalSlotCount;
	private int m_QueryCount;
	private int m_ZoneResolveCount;
	#endregion

	#region Public Properties
	public int GeometryVersion => m_FixedGeometryVersion;
	public Bounds Bounds => m_Bounds;
	public CoverSlotResolver Resolver => m_Resolver;
	public int ZoneCount => m_ZonesById.Count;
	public int SlotCount => m_TotalSlotCount;
	public int QueryCount => m_QueryCount;
	public int ZoneResolveCount => m_ZoneResolveCount;
	#endregion

	#region Public Constructors
	public CoverSlotService(TacticalWorld _world, ICoverSlotValidator _validator)
		: this(
			_world != null ? _world.Zones : null,
			_world != null ? _world.GeometryVersion : 0,
			_validator,
			_world != null ? _world.ResolveWorldBakeBounds() : new Bounds(Vector3.zero, new Vector3(80f, 4f, 80f)))
	{
	}

	public CoverSlotService(
		IReadOnlyList<BakedProtectionZoneRecord> _records,
		int _geometryVersion,
		ICoverSlotValidator _validator,
		Bounds _bounds)
	{
		m_Records = _records;
		m_FixedGeometryVersion = _geometryVersion;
		m_Bounds = _bounds;
		m_Resolver = new CoverSlotResolver(_validator ?? NullCoverSlotValidator.Instance);
	}
	#endregion

	#region Public Methods
	public void EnsureIndex()
	{
		if (m_IndexBuilt)
			return;
		m_IndexBuilt = true;
		m_ZoneList.Clear();
		m_ZonesById.Clear();
		m_ZoneGrid.Clear();
		if (m_Records != null)
		{
			for (int i = 0; i < m_Records.Count; i++)
			{
				BakedProtectionZoneRecord record = m_Records[i];
				ProtectionZone zone = record.ToZone();
				if (zone == null || zone.ZoneId == 0)
					continue;
				m_ZonesById[zone.ZoneId] = zone;
				int zoneIndex = m_ZoneList.Count;
				m_ZoneList.Add(zone);
				RegisterZoneInGrid(zoneIndex, zone);
			}
		}

		AssignRuntimeClusterIds();
		BuildClusterMembers();
	}

	private void BuildClusterMembers()
	{
		m_ZoneClusterMembers.Clear();
		for (int i = 0; i < m_ZoneList.Count; i++)
		{
			int key = CoverClusterKey(m_ZoneList[i]);
			if (!m_ZoneClusterMembers.TryGetValue(key, out List<int> members))
			{
				members = new List<int>(4);
				m_ZoneClusterMembers[key] = members;
			}
			members.Add(i);
		}
	}

	private void AssignRuntimeClusterIds()
	{
		bool anyMissing = false;
		for (int i = 0; i < m_ZoneList.Count; i++)
		{
			if (m_ZoneList[i].ClusterId == 0)
			{
				anyMissing = true;
				break;
			}
		}

		if (!anyMissing)
			return;
		ArenaCoverPiece[] pieces = Object.FindObjectsByType<ArenaCoverPiece>(FindObjectsInactive.Exclude);
		if (pieces == null || pieces.Length == 0)
			return;
		System.Array.Sort(pieces, (a, b) => string.CompareOrdinal(a != null ? a.name : string.Empty, b != null ? b.name : string.Empty));
		var bounds = new Bounds[pieces.Length];
		var valid = new bool[pieces.Length];
		for (int p = 0; p < pieces.Length; p++)
		{
			ArenaCoverPiece piece = pieces[p];
			if (piece == null)
				continue;
			Collider[] colliders = piece.GetComponentsInChildren<Collider>(true);
			bool hasBounds = false;
			Bounds combined = default;
			for (int c = 0; c < colliders.Length; c++)
			{
				if (colliders[c] == null)
					continue;
				if (!hasBounds)
				{
					combined = colliders[c].bounds;
					hasBounds = true;
				}
				else
				{
					combined.Encapsulate(colliders[c].bounds);
				}
			}

			if (!hasBounds)
				combined = new Bounds(piece.transform.position, new Vector3(1f, 1f, 1f));
			bounds[p] = combined;
			valid[p] = true;
		}

		for (int z = 0; z < m_ZoneList.Count; z++)
		{
			ProtectionZone zone = m_ZoneList[z];
			if (zone.ClusterId != 0)
				continue;
			int matched = -1;
			bool ambiguous = false;
			int sampleCount = 0;
			AccumulateZonePieceMatch(zone.Center, bounds, valid, ref matched, ref ambiguous, ref sampleCount);
			if (zone.GeometryType == ProtectionZoneType.Corner && zone.CornerVertex.sqrMagnitude > 0.0001f)
				AccumulateZonePieceMatch(zone.CornerVertex, bounds, valid, ref matched, ref ambiguous, ref sampleCount);
			if (zone.GeometryType == ProtectionZoneType.Wall || zone.GeometryType == ProtectionZoneType.Edge ||
			    zone.GeometryType == ProtectionZoneType.Opening || zone.GeometryType == ProtectionZoneType.Window)
			{
				Vector3 axis = TryPlanar(zone.Axis, out Vector3 planarAxis) ? planarAxis : Vector3.right;
				float half = Mathf.Max(0f, Mathf.Max(zone.Width, zone.OpeningWidth)) * 0.45f;
				AccumulateZonePieceMatch(zone.Center + axis * half, bounds, valid, ref matched, ref ambiguous, ref sampleCount);
				AccumulateZonePieceMatch(zone.Center - axis * half, bounds, valid, ref matched, ref ambiguous, ref sampleCount);
			}

			if (!ambiguous && matched >= 0 && sampleCount > 0)
				zone.ClusterId = matched + 1;
		}
	}

	private static void AccumulateZonePieceMatch(
		Vector3 _sample,
		Bounds[] _bounds,
		bool[] _valid,
		ref int _matched,
		ref bool _ambiguous,
		ref int _sampleCount)
	{
		_sampleCount++;
		if (_ambiguous)
			return;
		const float tolerance = 0.06f;
		int found = -1;
		for (int p = 0; p < _bounds.Length; p++)
		{
			if (!_valid[p])
				continue;
			Bounds b = _bounds[p];
			if (_sample.x < b.min.x - tolerance || _sample.x > b.max.x + tolerance ||
			    _sample.z < b.min.z - tolerance || _sample.z > b.max.z + tolerance)
				continue;
			if (found >= 0 && found != p)
			{
				_ambiguous = true;
				return;
			}
			found = p;
		}

		if (found < 0)
		{
			_ambiguous = true;
			return;
		}

		if (_matched >= 0 && _matched != found)
		{
			_ambiguous = true;
			return;
		}
		_matched = found;
	}

	private void RegisterZoneInGrid(int _index, ProtectionZone _zone)
	{
		Vector3 center = Flatten(_zone.Center);
		float extent;
		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Obstacle:
			{
				float ex = Mathf.Max(Mathf.Abs(_zone.ObstacleExtents.x), Mathf.Abs(_zone.Width));
				float ez = Mathf.Max(Mathf.Abs(_zone.ObstacleExtents.z), Mathf.Abs(_zone.Depth));
				extent = 0.5f * Mathf.Sqrt(ex * ex + ez * ez) + CoverSlotSpec.Standoff + 0.5f;
				break;
			}
			case ProtectionZoneType.Corner:
				extent = Mathf.Max(Mathf.Abs(_zone.Width), Mathf.Abs(_zone.Depth)) + CoverSlotSpec.Standoff + 1f;
				break;
			default:
				extent = Mathf.Max(Mathf.Max(Mathf.Abs(_zone.Width), Mathf.Abs(_zone.Depth)),
					Mathf.Abs(_zone.OpeningWidth)) * 0.5f + Mathf.Abs(_zone.Depth) * 0.5f +
					CoverSlotSpec.Standoff + 1f;
				break;
		}

		float pad = c_ZoneGridPadding;
		float minX = center.x - extent - pad;
		float maxX = center.x + extent + pad;
		float minZ = center.z - extent - pad;
		float maxZ = center.z + extent + pad;
		int cellMinX = Mathf.FloorToInt(minX / c_ZoneGridCellSize);
		int cellMaxX = Mathf.FloorToInt(maxX / c_ZoneGridCellSize);
		int cellMinZ = Mathf.FloorToInt(minZ / c_ZoneGridCellSize);
		int cellMaxZ = Mathf.FloorToInt(maxZ / c_ZoneGridCellSize);
		for (int cx = cellMinX; cx <= cellMaxX; cx++)
		{
			for (int cz = cellMinZ; cz <= cellMaxZ; cz++)
			{
				long key = ZoneGridKey(cx, cz);
				if (!m_ZoneGrid.TryGetValue(key, out List<int> bucket))
				{
					bucket = new List<int>(4);
					m_ZoneGrid[key] = bucket;
				}

				bucket.Add(_index);
			}
		}
	}

	private void CollectZonesInGrid(Vector3 _point, float _radius)
	{
		m_GridZoneIndices.Clear();
		m_GridSeen.Clear();
		float extent = _radius + c_ZoneGridPadding;
		int cellMinX = Mathf.FloorToInt((_point.x - extent) / c_ZoneGridCellSize);
		int cellMaxX = Mathf.FloorToInt((_point.x + extent) / c_ZoneGridCellSize);
		int cellMinZ = Mathf.FloorToInt((_point.z - extent) / c_ZoneGridCellSize);
		int cellMaxZ = Mathf.FloorToInt((_point.z + extent) / c_ZoneGridCellSize);
		for (int cx = cellMinX; cx <= cellMaxX; cx++)
		{
			for (int cz = cellMinZ; cz <= cellMaxZ; cz++)
			{
				if (!m_ZoneGrid.TryGetValue(ZoneGridKey(cx, cz), out List<int> bucket))
					continue;
				for (int i = 0; i < bucket.Count; i++)
				{
					int zoneIndex = bucket[i];
					if (m_GridSeen.Add(zoneIndex))
						m_GridZoneIndices.Add(zoneIndex);
				}
			}
		}
	}

	private static long ZoneGridKey(int _cellX, int _cellZ)
	{
		return ((long)(_cellX + 65536) << 32) | (uint)(_cellZ + 65536);
	}

	public void QuerySlotsNear(Vector3 _point, float _radius, List<CoverSlot> _results)
	{
		if (_results == null)
			return;
		_results.Clear();
		m_QueryCount++;
		EnsureIndex();
		if (m_ZoneList.Count == 0)
			return;
		if (!TrySelectTargetZone(_point, _radius, _point, false, default, default, out CoverSlotTarget target))
			return;
		QueryTargetSlots(target, _point, _results);
	}

	/// <summary>
	/// Collects valid slots of every cover cluster in the radius around the click point.
	/// A cluster is one physical cover (e.g. an L-corner consists of several zones but one cluster)
	/// and contributes exactly one active approach side; opposite/adjacent sides of the same cluster
	/// are excluded. Result order is deterministic: ZoneId ascending, SlotId ascending.
	/// </summary>
	public int CollectCoverSideSlots(
		Vector3 _clickPoint,
		float _radius,
		Vector3 _approachPoint,
		List<CoverSlot> _results)
	{
		return CollectCoverSideSlots(_clickPoint, _radius, _approachPoint, _results, default);
	}

	public int CollectCoverSideSlots(
		Vector3 _clickPoint,
		float _radius,
		Vector3 _approachPoint,
		List<CoverSlot> _results,
		CoverPlanIntent _intent,
		Vector3 _fallbackApproachPoint = default)
	{
		if (_results == null)
			return 0;
		_results.Clear();
		if (_radius <= 0f)
			return 0;
		m_QueryCount++;
		EnsureIndex();
		if (m_ZoneList.Count == 0)
			return 0;
		int explicitClusterKey = int.MinValue;
		Vector3 explicitApproach = Vector3.zero;
		if (_intent.HasExplicitOpeningSide &&
		    m_ZonesById.TryGetValue(_intent.ExplicitZoneId, out ProtectionZone explicitZone) &&
		    explicitZone != null &&
		    (explicitZone.GeometryType == ProtectionZoneType.Opening || explicitZone.GeometryType == ProtectionZoneType.Window) &&
		    TryPlanar(_intent.ExplicitApproachDirection, out explicitApproach))
		{
			explicitClusterKey = CoverClusterKey(explicitZone);
		}
		else
		{
			explicitApproach = Vector3.zero;
		}

		m_CandidateZones.Clear();
		m_SeedZones.Clear();
		m_CandidateZoneIds.Clear();
		CollectZonesInGrid(_clickPoint, _radius);
		for (int i = 0; i < m_GridZoneIndices.Count; i++)
		{
			ProtectionZone zone = m_ZoneList[m_GridZoneIndices[i]];
			if (zone == null)
				continue;
			if (PlanarDistanceToZoneFootprint(zone, _clickPoint) > _radius + 0.001f)
				continue;
			if (m_CandidateZoneIds.Add(zone.ZoneId))
				m_SeedZones.Add(zone);
		}

		m_CandidateZoneIds.Clear();
		for (int i = 0; i < m_SeedZones.Count; i++)
		{
			ProtectionZone seed = m_SeedZones[i];
			if (m_CandidateZoneIds.Add(seed.ZoneId))
				m_CandidateZones.Add(seed);
			int key = CoverClusterKey(seed);
			if (m_ZoneClusterMembers.TryGetValue(key, out List<int> members))
			{
				for (int m = 0; m < members.Count; m++)
				{
					ProtectionZone member = m_ZoneList[members[m]];
					if (member != null && m_CandidateZoneIds.Add(member.ZoneId))
						m_CandidateZones.Add(member);
				}
			}
		}

		for (int i = 1; i < m_CandidateZones.Count; i++)
		{
			ProtectionZone current = m_CandidateZones[i];
			int j = i - 1;
			while (j >= 0 && m_CandidateZones[j].ZoneId > current.ZoneId)
			{
				m_CandidateZones[j + 1] = m_CandidateZones[j];
				j--;
			}
			m_CandidateZones[j + 1] = current;
		}

		m_ClusterKeys.Clear();
		m_ClusterCenters.Clear();
		m_ClusterCounts.Clear();
		m_ClusterApproaches.Clear();
		m_ClusterBestNormals.Clear();
		m_ClusterBestDots.Clear();
		for (int z = 0; z < m_CandidateZones.Count; z++)
		{
			ProtectionZone zone = m_CandidateZones[z];
			int key = CoverClusterKey(zone);
			int cluster = FindOrAddCluster(key);
			m_ClusterCenters[cluster] = m_ClusterCenters[cluster] + zone.Center;
			m_ClusterCounts[cluster] = m_ClusterCounts[cluster] + 1;
		}

		for (int c = 0; c < m_ClusterKeys.Count; c++)
		{
			if (explicitClusterKey != int.MinValue && m_ClusterKeys[c] == explicitClusterKey && explicitApproach.sqrMagnitude > 0.0001f)
			{
				m_ClusterApproaches.Add(explicitApproach);
			}
			else
			{
				Vector3 center = m_ClusterCenters[c] / Mathf.Max(1, m_ClusterCounts[c]);
				Vector3 approach = Flatten(_approachPoint - center);
				if (approach.sqrMagnitude < 0.04f)
					approach = Flatten(_clickPoint - center);
				if (approach.sqrMagnitude < 0.04f && _fallbackApproachPoint != default)
					approach = Flatten(_fallbackApproachPoint - center);
				if (approach.sqrMagnitude < 0.0001f)
				{
					Vector3 best = Vector3.zero;
					float bestScore = float.MinValue;
					for (int z = 0; z < m_CandidateZones.Count; z++)
					{
						ProtectionZone zone = m_CandidateZones[z];
						if (FindClusterIndex(CoverClusterKey(zone)) != c)
							continue;
						Vector3 normal = Flatten(zone.SurfaceNormal);
						if (normal.sqrMagnitude <= 0.0001f)
							normal = Flatten(zone.CornerFacing);
						if (normal.sqrMagnitude <= 0.0001f)
							continue;
						normal.Normalize();
						float score = Vector3.Dot(normal, Flatten(_clickPoint - zone.Center));
						if (score > bestScore)
						{
							bestScore = score;
							best = normal;
						}
					}
					approach = best.sqrMagnitude > 0.0001f ? best : Vector3.forward;
				}
				else
				{
					approach.Normalize();
				}
				m_ClusterApproaches.Add(approach);
			}
			m_ClusterBestNormals.Add(Vector3.zero);
			m_ClusterBestDots.Add(-2f);
		}

		for (int z = 0; z < m_CandidateZones.Count; z++)
		{
			ProtectionZone zone = m_CandidateZones[z];
			int cluster = FindClusterIndex(CoverClusterKey(zone));
			if (cluster < 0)
				continue;
			Vector3 approach = m_ClusterApproaches[cluster];
			if (!IsZoneApproachable(zone, approach))
				continue;
			List<CoverSlot> slots = GetZoneSlotsForApproach(zone, approach);
			for (int s = 0; s < slots.Count; s++)
			{
				Vector3 normal = GetSlotSideNormal(slots[s]);
				if (normal.sqrMagnitude < 0.0001f)
					continue;
				float dot = Vector3.Dot(normal, approach);
				if (dot > m_ClusterBestDots[cluster] + 0.0001f)
				{
					m_ClusterBestDots[cluster] = dot;
					m_ClusterBestNormals[cluster] = normal;
				}
			}
		}

		for (int z = 0; z < m_CandidateZones.Count; z++)
		{
			ProtectionZone zone = m_CandidateZones[z];
			int cluster = FindClusterIndex(CoverClusterKey(zone));
			if (cluster < 0)
				continue;
			Vector3 approach = m_ClusterApproaches[cluster];
			if (!IsZoneApproachable(zone, approach))
				continue;
			Vector3 bestNormal = m_ClusterBestNormals[cluster];
			if (bestNormal.sqrMagnitude < 0.0001f)
				continue;
			List<CoverSlot> slots = GetZoneSlotsForApproach(zone, approach);
			for (int s = 0; s < slots.Count; s++)
			{
				Vector3 normal = GetSlotSideNormal(slots[s]);
				if (normal.sqrMagnitude < 0.0001f)
					continue;
				if (Vector3.Dot(normal, bestNormal) < 0.85f)
					continue;
				_results.Add(slots[s]);
			}
		}

		for (int i = 1; i < _results.Count; i++)
		{
			CoverSlot current = _results[i];
			int currentKey = current.ClusterId > 0 ? current.ClusterId : 1000000 + current.ZoneId;
			int j = i - 1;
			while (j >= 0)
			{
				CoverSlot other = _results[j];
				int otherKey = other.ClusterId > 0 ? other.ClusterId : 1000000 + other.ZoneId;
				bool swap = otherKey > currentKey ||
				            (otherKey == currentKey &&
				             (other.ZoneId > current.ZoneId ||
				              (other.ZoneId == current.ZoneId && other.SlotId > current.SlotId)));
				if (!swap)
					break;
				_results[j + 1] = _results[j];
				j--;
			}

			_results[j + 1] = current;
		}

		return _results.Count;
	}

	private List<CoverSlot> GetZoneSlotsForApproach(ProtectionZone _zone, Vector3 _approach)
	{
		if (_zone.GeometryType != ProtectionZoneType.Corner)
			return EnsureZoneSlots(_zone);
		m_ApproachSlotsScratch.Clear();
		m_Resolver.ResolveCornerForApproach(_zone, _approach, m_ApproachSlotsScratch);
		return m_ApproachSlotsScratch;
	}

	private static int CoverClusterKey(ProtectionZone _zone)
	{
		return _zone.ClusterId > 0 ? _zone.ClusterId : 1000000 + _zone.ZoneId;
	}

	private int FindClusterIndex(int _key)
	{
		for (int i = 0; i < m_ClusterKeys.Count; i++)
		{
			if (m_ClusterKeys[i] == _key)
				return i;
		}

		return -1;
	}

	private int FindOrAddCluster(int _key)
	{
		int index = FindClusterIndex(_key);
		if (index >= 0)
			return index;
		index = m_ClusterKeys.Count;
		m_ClusterKeys.Add(_key);
		m_ClusterCenters.Add(Vector3.zero);
		m_ClusterCounts.Add(0);
		return index;
	}

	private static bool IsZoneApproachable(ProtectionZone _zone, Vector3 _approach)
	{
		if (_zone.GeometryType != ProtectionZoneType.Wall && _zone.GeometryType != ProtectionZoneType.Edge)
			return true;
		if (!TryPlanar(_zone.SurfaceNormal, out Vector3 normal))
			return false;
		return Vector3.Dot(normal, _approach) >= -0.15f;
	}

	private static Vector3 GetSlotSideNormal(CoverSlot _slot)
	{
		Vector3 normal = _slot.ZoneType == ProtectionZoneType.Corner ? _slot.Facing : -_slot.Facing;
		normal.y = 0f;
		if (normal.sqrMagnitude < 0.0001f)
			return Vector3.zero;
		normal.Normalize();
		return normal;
	}

	public bool TryResolveOpeningIntent(Vector3 _hitPoint, Vector3 _hitNormal, out CoverPlanIntent _intent)
	{
		return TryResolveOpeningIntent(_hitPoint, _hitNormal, null, out _intent);
	}

	public bool TryResolveOpeningIntent(Vector3 _hitPoint, Vector3 _hitNormal, Component _hitSource, out CoverPlanIntent _intent)
	{
		_intent = default;
		EnsureIndex();
		if (m_ZoneList.Count == 0)
			return false;
		float tolerance = 0.15f;
		if (_hitSource != null)
		{
			ArenaCoverPiece piece = _hitSource.GetComponentInParent<ArenaCoverPiece>();
			if (piece != null)
			{
				bool openingPiece = piece.PieceKind == ArenaCoverPiece.Kind.WallDoor || piece.PieceKind == ArenaCoverPiece.Kind.WallWindow;
				if (!openingPiece)
					return false;
				tolerance = Mathf.Max(1.25f, CoverSystemSettings.OpeningClickZoneRadius);
			}
			else if (TacticalTransparency.IsMarked(_hitSource))
			{
				tolerance = Mathf.Max(0.6f, CoverSystemSettings.OpeningClickZoneRadius);
			}
		}

		float bestDistance = float.MaxValue;
		ProtectionZone best = null;
		CollectZonesInGrid(_hitPoint, tolerance + 0.5f);
		for (int i = 0; i < m_GridZoneIndices.Count; i++)
		{
			ProtectionZone zone = m_ZoneList[m_GridZoneIndices[i]];
			if (zone == null || (zone.GeometryType != ProtectionZoneType.Opening && zone.GeometryType != ProtectionZoneType.Window))
				continue;
			float distance = PlanarDistanceToZoneFootprint(zone, _hitPoint);
			if (distance > tolerance + 0.001f)
				continue;
			if (distance > bestDistance + 0.0001f)
				continue;
			if (Mathf.Abs(distance - bestDistance) <= 0.0001f && best != null && zone.ZoneId >= best.ZoneId)
				continue;
			bestDistance = distance;
			best = zone;
		}

		if (best == null)
			return false;
		Vector3 normal;
		if (!TryPlanar(best.SurfaceNormal, out normal))
		{
			if (!TryPlanar(best.OpeningAxis, out normal))
				return false;
		}
		float sideSign;
		Vector3 hitNormalPlanar = Flatten(_hitNormal);
		if (hitNormalPlanar.sqrMagnitude > 0.0001f && Mathf.Abs(Vector3.Dot(hitNormalPlanar.normalized, normal)) > 0.25f)
		{
			sideSign = Vector3.Dot(hitNormalPlanar, normal) >= 0f ? 1f : -1f;
		}
		else
		{
			float sideCoord = Vector3.Dot(Flatten(_hitPoint - best.Center), normal);
			sideSign = sideCoord >= 0f ? 1f : -1f;
		}

		_intent.ExplicitZoneId = best.ZoneId;
		_intent.ExplicitApproachDirection = normal * sideSign;
		return true;
	}

	public bool TrySnapToCoverFootprint(Vector3 _point, float _maxDistance, out Vector3 _footprintPoint)
	{
		_footprintPoint = _point;
		if (_maxDistance <= 0f)
			return false;
		EnsureIndex();
		if (m_ZoneList.Count == 0)
			return false;
		float bestScore = float.MaxValue;
		bool found = false;
		Vector3 bestPoint = _point;
		CollectZonesInGrid(_point, _maxDistance);
		for (int i = 0; i < m_GridZoneIndices.Count; i++)
		{
			ProtectionZone zone = m_ZoneList[m_GridZoneIndices[i]];
			if (zone == null)
				continue;
			float distance = PlanarDistanceToZoneFootprint(zone, _point);
			if (distance > _maxDistance + 0.001f || distance >= bestScore - 0.0001f)
				continue;
			bestScore = distance;
			bestPoint = ClosestPointOnZoneFootprint(zone, _point);
			found = true;
		}

		if (!found)
			return false;
		_footprintPoint = bestPoint;
		return true;
	}

	public bool TrySelectTargetZone(Vector3 _point, float _radius, out CoverSlotTarget _target)
	{
		return TrySelectTargetZone(_point, _radius, _point, false, default, default, out _target);
	}

	public bool TrySelectTargetZone(
		Vector3 _point,
		float _radius,
		Vector3 _viewPoint,
		bool _hasHint,
		Vector3 _hintPoint,
		Vector3 _hintNormal,
		out CoverSlotTarget _target)
	{
		_target = default;
		EnsureIndex();
		if (m_ZoneList.Count == 0)
			return false;
		float bestScore = float.MaxValue;
		bool found = false;
		bool horizontalHint = _hasHint && Mathf.Abs(_hintNormal.y) < 0.7f;
		bool verticalHint = _hasHint && !horizontalHint;
		for (int z = 0; z < m_ZoneList.Count; z++)
		{
			ProtectionZone zone = m_ZoneList[z];
			float score;
			if (_hasHint)
			{
				score = PlanarDistanceToZoneFootprint(zone, _hintPoint);
				if (score > 1.25f)
					continue;
			}
			else
			{
				score = PlanarDistanceToZoneFootprint(zone, _point);
				if (score > _radius)
					continue;
			}

			if (zone.GeometryType == ProtectionZoneType.Wall || zone.GeometryType == ProtectionZoneType.Edge)
			{
				if (TryPlanar(zone.SurfaceNormal, out Vector3 wallNormal))
				{
					if (verticalHint)
					{
						if (Vector3.Dot(wallNormal, Flatten(_viewPoint - zone.Center)) < 0f)
							score += 0.5f;
					}
					else if (!_hasHint)
					{
						if (Vector3.Dot(Flatten(_point - zone.Center), wallNormal) < -0.05f)
							score += 1.0f;
					}
				}
			}

			if (!TryResolveZoneActiveNormal(zone, _point, _viewPoint, _hasHint, _hintPoint, _hintNormal, out Vector3 activeNormal))
				continue;
			List<CoverSlot> slots = EnsureZoneSlots(zone);
			if (!HasSlotsOnSide(zone, slots, activeNormal))
				continue;
			if (found && score > bestScore + 0.0001f)
				continue;
			if (found && Mathf.Abs(score - bestScore) <= 0.0001f && zone.ZoneId >= _target.ZoneId)
				continue;
			bestScore = score;
			_target = new CoverSlotTarget
			{
				ZoneId = zone.ZoneId,
				ActiveNormal = activeNormal,
				IsValid = true
			};
			found = true;
		}

		return found;
	}

	public int QueryTargetSlots(CoverSlotTarget _target, Vector3 _point, List<CoverSlot> _results)
	{
		if (_results == null)
			return 0;
		_results.Clear();
		if (!_target.IsValid)
			return 0;
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_target.ZoneId, out ProtectionZone zone))
			return 0;
		List<CoverSlot> slots = EnsureZoneSlots(zone);
		Vector3 normal = Flatten(_target.ActiveNormal);
		if (normal.sqrMagnitude > 0.0001f)
			normal.Normalize();
		for (int i = 0; i < slots.Count; i++)
		{
			CoverSlot slot = slots[i];
			if (zone.GeometryType != ProtectionZoneType.Corner)
			{
				Vector3 outward = Flatten(-slot.Facing);
				if (outward.sqrMagnitude > 0.0001f)
					outward.Normalize();
				if (Vector3.Dot(outward, normal) < 0.7f)
					continue;
			}

			_results.Add(slot);
		}

		for (int i = 1; i < _results.Count; i++)
		{
			CoverSlot current = _results[i];
			float currentDistance = PlanarSqr(current.Peek.Position, _point);
			int j = i - 1;
			while (j >= 0)
			{
				float otherDistance = PlanarSqr(_results[j].Peek.Position, _point);
				bool swap = otherDistance > currentDistance + 0.0001f ||
				            (Mathf.Abs(otherDistance - currentDistance) <= 0.0001f && _results[j].SlotId > current.SlotId);
				if (!swap)
					break;
				_results[j + 1] = _results[j];
				j--;
			}

			_results[j + 1] = current;
		}

		return _results.Count;
	}

	public int GetZoneSlots(int _zoneId, List<CoverSlot> _destination)
	{
		if (_destination == null)
			return 0;
		_destination.Clear();
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone))
			return 0;
		List<CoverSlot> slots = EnsureZoneSlots(zone);
		for (int i = 0; i < slots.Count; i++)
			_destination.Add(slots[i]);
		return slots.Count;
	}

	public bool TryGetSlot(int _slotId, out CoverSlot _slot)
	{
		EnsureIndex();
		if (m_SlotIndex.TryGetValue(_slotId, out _slot))
			return true;
		int zoneId = _slotId / 1000;
		if (!m_ZonesById.TryGetValue(zoneId, out ProtectionZone zone))
			return false;
		EnsureZoneSlots(zone);
		return m_SlotIndex.TryGetValue(_slotId, out _slot);
	}

	public ProtectionZone GetZone(int _zoneId)
	{
		EnsureIndex();
		return m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone) ? zone : null;
	}

	public int CopyZones(List<ProtectionZone> _destination)
	{
		if (_destination == null)
			return 0;
		_destination.Clear();
		EnsureIndex();
		for (int i = 0; i < m_ZoneList.Count; i++)
			_destination.Add(m_ZoneList[i]);
		return m_ZoneList.Count;
	}

	public int CopyAllSlots(List<CoverSlot> _destination)
	{
		if (_destination == null)
			return 0;
		_destination.Clear();
		EnsureIndex();
		for (int z = 0; z < m_ZoneList.Count; z++)
		{
			List<CoverSlot> slots = EnsureZoneSlots(m_ZoneList[z]);
			for (int s = 0; s < slots.Count; s++)
				_destination.Add(slots[s]);
		}

		return _destination.Count;
	}

	public int CountSlotsForZone(int _zoneId)
	{
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone))
			return 0;
		return EnsureZoneSlots(zone).Count;
	}
	#endregion

	#region Private Methods
	private bool TryResolveZoneActiveNormal(
		ProtectionZone _zone,
		Vector3 _point,
		Vector3 _viewPoint,
		bool _hasHint,
		Vector3 _hintPoint,
		Vector3 _hintNormal,
		out Vector3 _activeNormal)
	{
		_activeNormal = default;
		Vector3 toPoint = Flatten(_point - _zone.Center);
		Vector3 toView = Flatten(_viewPoint - _zone.Center);
		bool horizontalHint = _hasHint && Mathf.Abs(_hintNormal.y) < 0.7f;
		bool verticalHint = _hasHint && !horizontalHint;
		Vector3 hint = horizontalHint ? Flatten(_hintNormal) : Vector3.zero;
		if (hint.sqrMagnitude > 0.0001f)
			hint.Normalize();
		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Corner:
				if (TryPlanar(_zone.CornerFacing, out Vector3 cornerFacing))
					_activeNormal = cornerFacing;
				else if (TryPlanar(_zone.Axis, out Vector3 cornerAxis))
					_activeNormal = cornerAxis;
				else
					_activeNormal = Vector3.forward;
				return true;
			case ProtectionZoneType.Obstacle:
			{
				Vector3 axis;
				if (!TryPlanar(_zone.Axis, out axis))
					axis = Vector3.right;
				Vector3 side = Vector3.Cross(Vector3.up, axis);
				side.y = 0f;
				if (side.sqrMagnitude < 0.0001f)
					side = Vector3.right;
				else
					side.Normalize();
				Vector3 preferred = hint;
				if (preferred.sqrMagnitude < 0.0001f)
				{
					if (verticalHint && toView.sqrMagnitude > 0.04f)
						preferred = toView.normalized;
					else if (toPoint.sqrMagnitude > 0.04f)
						preferred = toPoint.normalized;
					else if (toView.sqrMagnitude > 0.04f)
						preferred = toView.normalized;
					else
						preferred = axis;
				}

				Vector3 best = axis;
				float bestDot = Vector3.Dot(best, preferred);
				for (int i = 0; i < 4; i++)
				{
					Vector3 candidate = i == 0 ? axis : i == 1 ? -axis : i == 2 ? side : -side;
					float dot = Vector3.Dot(candidate, preferred);
					if (dot > bestDot)
					{
						bestDot = dot;
						best = candidate;
					}
				}

				_activeNormal = best;
				return true;
			}
			case ProtectionZoneType.Opening:
			case ProtectionZoneType.Window:
			{
				Vector3 normal;
				if (!TryPlanar(_zone.SurfaceNormal, out normal))
					return false;
				float sideSign;
				if (hint.sqrMagnitude > 0.0001f)
					sideSign = Vector3.Dot(hint, normal) >= 0f ? 1f : -1f;
				else if (toView.sqrMagnitude > 0.04f)
					sideSign = Vector3.Dot(toView, normal) >= 0f ? 1f : -1f;
				else if (toPoint.sqrMagnitude > 0.04f)
					sideSign = Vector3.Dot(toPoint, normal) >= 0f ? 1f : -1f;
				else
					sideSign = 1f;
				_activeNormal = normal * sideSign;
				return true;
			}
			default:
			{
				Vector3 normal;
				if (!TryPlanar(_zone.SurfaceNormal, out normal))
					return false;
				if (hint.sqrMagnitude > 0.0001f && Vector3.Dot(hint, normal) < 0.2f)
					return false;
				if (!verticalHint)
				{
					float sideCoord = Vector3.Dot(toPoint, normal);
					if (sideCoord < -0.15f && Vector3.Dot(toView, normal) < 0.2f)
						return false;
				}
				_activeNormal = normal;
				return true;
			}
		}
	}

	private static bool HasSlotsOnSide(ProtectionZone _zone, List<CoverSlot> _slots, Vector3 _activeNormal)
	{
		if (_slots == null || _slots.Count == 0)
			return false;
		if (_zone.GeometryType == ProtectionZoneType.Corner)
			return true;
		Vector3 normal = Flatten(_activeNormal);
		if (normal.sqrMagnitude < 0.0001f)
			return false;
		normal.Normalize();
		for (int i = 0; i < _slots.Count; i++)
		{
			Vector3 outward = Flatten(-_slots[i].Facing);
			if (outward.sqrMagnitude < 0.0001f)
				continue;
			outward.Normalize();
			if (Vector3.Dot(outward, normal) >= 0.7f)
				return true;
		}

		return false;
	}

	private static float PlanarDistanceToZoneFootprint(ProtectionZone _zone, Vector3 _point)
	{
		Vector3 closest = ClosestPointOnZoneFootprint(_zone, _point);
		return PlanarDistance(Flatten(_point), closest);
	}

	private static Vector3 ClosestPointOnZoneFootprint(ProtectionZone _zone, Vector3 _point)
	{
		Vector3 p = Flatten(_point);
		Vector3 center = Flatten(_zone.Center);
		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Wall:
			case ProtectionZoneType.Edge:
			case ProtectionZoneType.Opening:
			case ProtectionZoneType.Window:
			{
				Vector3 axis;
				if (!TryPlanar(_zone.Axis, out axis))
					axis = Vector3.right;
				float half = Mathf.Max(0f, _zone.Width) * 0.5f;
				float along = Mathf.Clamp(Vector3.Dot(p - center, axis), -half, half);
				return center + axis * along;
			}
			case ProtectionZoneType.Obstacle:
			{
				Vector3 axis;
				if (!TryPlanar(_zone.Axis, out axis))
					axis = Vector3.right;
				Vector3 side = Vector3.Cross(Vector3.up, axis);
				side.y = 0f;
				if (side.sqrMagnitude < 0.0001f)
					side = Vector3.right;
				else
					side.Normalize();
				Vector3 rel = p - center;
				float halfAlong = Mathf.Max(0f, _zone.ObstacleExtents.z) * 0.5f;
				float halfAcross = Mathf.Max(0f, _zone.ObstacleExtents.x) * 0.5f;
				float along = Mathf.Clamp(Vector3.Dot(rel, axis), -halfAlong, halfAlong);
				float across = Mathf.Clamp(Vector3.Dot(rel, side), -halfAcross, halfAcross);
				return center + axis * along + side * across;
			}
			case ProtectionZoneType.Corner:
			{
				Vector3 vertex = _zone.CornerVertex.sqrMagnitude > 0.0001f ? _zone.CornerVertex : _zone.Center;
				return Flatten(vertex);
			}
			default:
				return center;
		}
	}

	private static bool TryPlanar(Vector3 _value, out Vector3 _planar)
	{
		_planar = _value;
		_planar.y = 0f;
		if (_planar.sqrMagnitude < 0.0001f)
		{
			_planar = Vector3.zero;
			return false;
		}

		_planar.Normalize();
		return true;
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private void InsertCandidateZoneByZoneId(ProtectionZone _zone)
	{
		int i = m_CandidateZones.Count;
		m_CandidateZones.Add(_zone);
		while (i > 0 && m_CandidateZones[i - 1].ZoneId > _zone.ZoneId)
		{
			m_CandidateZones[i] = m_CandidateZones[i - 1];
			i--;
		}

		m_CandidateZones[i] = _zone;
	}

	private List<CoverSlot> EnsureZoneSlots(ProtectionZone _zone)
	{
		if (m_SlotsByZone.TryGetValue(_zone.ZoneId, out List<CoverSlot> cached))
			return cached;
		var slots = new List<CoverSlot>(4);
		m_ZoneResolveCount++;
		m_Resolver.ResolveZone(_zone, slots);
		m_SlotsByZone[_zone.ZoneId] = slots;
		m_TotalSlotCount += slots.Count;
		for (int i = 0; i < slots.Count; i++)
			m_SlotIndex[slots[i].SlotId] = slots[i];
		return slots;
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
	#endregion
}
