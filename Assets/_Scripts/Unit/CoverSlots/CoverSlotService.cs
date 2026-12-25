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
	private readonly List<CoverSlot> m_QueryScratch = new List<CoverSlot>(16);
	private readonly List<CoverSlot> m_SideSlotsScratch = new List<CoverSlot>(16);
	private readonly List<Vector3> m_SideNormalsScratch = new List<Vector3>(4);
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
	/// Collects valid side slots of every cover in the radius around the click point.
	/// Each cover contributes exactly one active side chosen by approach direction from the click
	/// (or dragged cursor); if that side is physically invalid/has no slots, the next side of the
	/// same cover is tried. Result order is deterministic: ZoneId ascending, SlotId ascending.
	/// </summary>
	public int CollectCoverSideSlots(
		Vector3 _clickPoint,
		float _radius,
		Vector3 _approachPoint,
		List<CoverSlot> _results)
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

		m_CandidateZones.Clear();
		CollectZonesInGrid(_clickPoint, _radius);
		for (int i = 0; i < m_GridZoneIndices.Count; i++)
		{
			ProtectionZone zone = m_ZoneList[m_GridZoneIndices[i]];
			if (zone == null)
				continue;
			if (PlanarDistanceToZoneFootprint(zone, _clickPoint) > _radius + 0.001f)
				continue;
			InsertCandidateZoneByZoneId(zone);
		}

		for (int z = 0; z < m_CandidateZones.Count; z++)
		{
			ProtectionZone zone = m_CandidateZones[z];
			List<CoverSlot> slots = EnsureZoneSlots(zone);
			if (slots.Count == 0)
				continue;
			if (!TryCollectActiveSideSlots(zone, slots, _clickPoint, _approachPoint, _results))
				continue;
		}

		return _results.Count;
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
				Vector3 closest = center + axis * along;
				return PlanarDistance(p, closest);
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
				Vector3 closest = center + axis * along + side * across;
				return PlanarDistance(p, closest);
			}
			case ProtectionZoneType.Corner:
			{
				Vector3 vertex = _zone.CornerVertex.sqrMagnitude > 0.0001f ? _zone.CornerVertex : _zone.Center;
				return PlanarDistance(p, Flatten(vertex));
			}
			default:
				return PlanarDistance(p, center);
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

	private bool TryCollectActiveSideSlots(
		ProtectionZone _zone,
		List<CoverSlot> _slots,
		Vector3 _clickPoint,
		Vector3 _approachPoint,
		List<CoverSlot> _results)
	{
		Vector3 approach = Flatten(_approachPoint - _zone.Center);
		if (approach.sqrMagnitude < 0.04f)
			approach = Flatten(_clickPoint - _zone.Center);
		if (approach.sqrMagnitude < 0.0001f)
			approach = Vector3.forward;
		else
			approach.Normalize();

		if (_zone.GeometryType == ProtectionZoneType.Corner)
		{
			for (int i = 0; i < _slots.Count; i++)
				_results.Add(_slots[i]);
			return _slots.Count > 0;
		}

		m_SideNormalsScratch.Clear();
		switch (_zone.GeometryType)
		{
			case ProtectionZoneType.Obstacle:
			{
				Vector3 axis;
				if (!TryPlanar(_zone.Axis, out axis))
					axis = Vector3.right;
				Vector3 side = Vector3.Cross(Vector3.up, axis);
				side.y = 0f;
				side = side.sqrMagnitude < 0.0001f ? Vector3.right : side.normalized;
				m_SideNormalsScratch.Add(axis);
				m_SideNormalsScratch.Add(side);
				m_SideNormalsScratch.Add(-axis);
				m_SideNormalsScratch.Add(-side);
				break;
			}
			case ProtectionZoneType.Opening:
			case ProtectionZoneType.Window:
			{
				Vector3 normal;
				if (!TryPlanar(_zone.SurfaceNormal, out normal))
					return false;
				m_SideNormalsScratch.Add(normal);
				m_SideNormalsScratch.Add(-normal);
				break;
			}
			default:
			{
				Vector3 normal;
				if (!TryPlanar(_zone.SurfaceNormal, out normal) && !TryPlanar(-_slots[0].Facing, out normal))
					return false;
				m_SideNormalsScratch.Add(normal);
				break;
			}
		}

		for (int i = 1; i < m_SideNormalsScratch.Count; i++)
		{
			Vector3 current = m_SideNormalsScratch[i];
			float currentDot = Vector3.Dot(current, approach);
			int j = i - 1;
			while (j >= 0 && Vector3.Dot(m_SideNormalsScratch[j], approach) < currentDot - 0.0001f)
			{
				m_SideNormalsScratch[j + 1] = m_SideNormalsScratch[j];
				j--;
			}

			m_SideNormalsScratch[j + 1] = current;
		}

		bool singleFace = _zone.GeometryType != ProtectionZoneType.Obstacle &&
		                  _zone.GeometryType != ProtectionZoneType.Opening &&
		                  _zone.GeometryType != ProtectionZoneType.Window;
		for (int n = 0; n < m_SideNormalsScratch.Count; n++)
		{
			Vector3 normal = m_SideNormalsScratch[n];
			if (singleFace && Vector3.Dot(approach, normal) < -0.15f)
				return false;
			m_SideSlotsScratch.Clear();
			for (int s = 0; s < _slots.Count; s++)
			{
				CoverSlot slot = _slots[s];
				Vector3 outward = Flatten(-slot.Facing);
				if (outward.sqrMagnitude < 0.0001f)
					continue;
				outward.Normalize();
				if (Vector3.Dot(outward, normal) >= 0.7f)
					m_SideSlotsScratch.Add(slot);
			}

			if (m_SideSlotsScratch.Count == 0)
				continue;
			for (int s = 0; s < m_SideSlotsScratch.Count; s++)
				_results.Add(m_SideSlotsScratch[s]);
			return true;
		}

		return false;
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
