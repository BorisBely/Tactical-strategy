using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lazy cover slot store over baked ProtectionZones (stage 2): one target cover/active side per query,
/// side slots sorted by cursor distance, side fallback rows and path-aware assignment support.
/// No Update, no per-frame work; idle cost is zero.
/// </summary>
public sealed class CoverSlotService
{
	#region Nested
	private sealed class FallbackSideCache
	{
		public Vector3 Normal;
		public int ResolvedFor;
		public readonly List<CoverSlot> Slots = new List<CoverSlot>(CoverSlotSpec.FallbackBatch);
	}
	#endregion

	#region Private Fields
	private readonly IReadOnlyList<BakedProtectionZoneRecord> m_Records;
	private readonly int m_FixedGeometryVersion;
	private readonly Bounds m_Bounds;
	private readonly CoverSlotResolver m_Resolver;
	private readonly Dictionary<int, ProtectionZone> m_ZonesById = new Dictionary<int, ProtectionZone>(128);
	private readonly Dictionary<int, List<CoverSlot>> m_SlotsByZone = new Dictionary<int, List<CoverSlot>>(64);
	private readonly Dictionary<int, FallbackSideCache> m_FallbackByZone = new Dictionary<int, FallbackSideCache>(32);
	private readonly Dictionary<int, CoverSlot> m_SlotIndex = new Dictionary<int, CoverSlot>(256);
	private readonly List<ProtectionZone> m_ZoneList = new List<ProtectionZone>(128);
	private readonly List<CoverSlot> m_QueryScratch = new List<CoverSlot>(CoverSlotSpec.FallbackBatch);
	private readonly List<CoverSlot> m_SideSlotsScratch = new List<CoverSlot>(16);
	private bool m_IndexBuilt;
	private int m_TotalSlotCount;
	private int m_QueryCount;
	private int m_ZoneResolveCount;
	private int m_FallbackResolveCount;
	#endregion

	#region Public Properties
	public int GeometryVersion => m_FixedGeometryVersion;
	public Bounds Bounds => m_Bounds;
	public CoverSlotResolver Resolver => m_Resolver;
	public int ZoneCount => m_ZonesById.Count;
	public int SlotCount => m_TotalSlotCount;
	public int QueryCount => m_QueryCount;
	public int ZoneResolveCount => m_ZoneResolveCount;
	public int FallbackResolveCount => m_FallbackResolveCount;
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
		if (m_Records != null)
		{
			for (int i = 0; i < m_Records.Count; i++)
			{
				BakedProtectionZoneRecord record = m_Records[i];
				ProtectionZone zone = record.ToZone();
				if (zone == null || zone.ZoneId == 0)
					continue;
				m_ZonesById[zone.ZoneId] = zone;
				m_ZoneList.Add(zone);
			}
		}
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
			if (slot.IsFallback)
				continue;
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

	public int GetFallbackSlots(int _zoneId, int _maxCount, List<CoverSlot> _destination)
	{
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone))
		{
			if (_destination != null)
				_destination.Clear();
			return 0;
		}

		Vector3 normal = Flatten(zone.SurfaceNormal);
		if (normal.sqrMagnitude < 0.0001f)
		{
			List<CoverSlot> slots = EnsureZoneSlots(zone);
			if (slots.Count > 0)
				normal = Flatten(-slots[0].Facing);
		}

		if (normal.sqrMagnitude < 0.0001f)
			normal = Vector3.forward;
		else
			normal.Normalize();
		return GetFallbackSlots(_zoneId, normal, _maxCount, _destination);
	}

	public int GetFallbackSlots(int _zoneId, Vector3 _activeNormal, int _maxCount, List<CoverSlot> _destination)
	{
		if (_destination == null || _maxCount <= 0)
			return 0;
		_destination.Clear();
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone))
			return 0;
		List<CoverSlot> zoneSlots = EnsureZoneSlots(zone);
		if (zoneSlots.Count == 0)
			return 0;
		Vector3 normal = Flatten(_activeNormal);
		if (normal.sqrMagnitude < 0.0001f)
			return 0;
		normal.Normalize();
		m_SideSlotsScratch.Clear();
		for (int i = 0; i < zoneSlots.Count; i++)
		{
			CoverSlot slot = zoneSlots[i];
			if (zone.GeometryType != ProtectionZoneType.Corner)
			{
				Vector3 outward = Flatten(-slot.Facing);
				if (outward.sqrMagnitude < 0.0001f)
					continue;
				outward.Normalize();
				if (Vector3.Dot(outward, normal) < 0.7f)
					continue;
			}

			m_SideSlotsScratch.Add(slot);
		}

		if (m_SideSlotsScratch.Count == 0)
			return 0;
		if (!m_FallbackByZone.TryGetValue(_zoneId, out FallbackSideCache cache))
		{
			cache = new FallbackSideCache();
			m_FallbackByZone[_zoneId] = cache;
		}

		bool sideChanged = (cache.Normal - normal).sqrMagnitude > 0.0001f;
		if (sideChanged || cache.ResolvedFor < _maxCount)
		{
			int target = Mathf.Max(_maxCount, CoverSlotSpec.FallbackBatch);
			for (int i = 0; i < cache.Slots.Count; i++)
				m_SlotIndex.Remove(cache.Slots[i].SlotId);
			cache.Normal = normal;
			cache.ResolvedFor = target;
			cache.Slots.Clear();
			m_FallbackResolveCount++;
			m_Resolver.ResolveFallbackSide(zone, m_SideSlotsScratch, normal, target, cache.Slots);
			for (int i = 0; i < cache.Slots.Count; i++)
				m_SlotIndex[cache.Slots[i].SlotId] = cache.Slots[i];
		}

		int count = Mathf.Min(_maxCount, cache.Slots.Count);
		for (int i = 0; i < count; i++)
			_destination.Add(cache.Slots[i]);
		return count;
	}

	public bool TryGetSlot(int _slotId, out CoverSlot _slot)
	{
		EnsureIndex();
		if (m_SlotIndex.TryGetValue(_slotId, out _slot))
			return true;
		int zoneId = _slotId / 1000;
		int ordinal = _slotId % 1000;
		if (!m_ZonesById.TryGetValue(zoneId, out ProtectionZone zone))
			return false;
		EnsureZoneSlots(zone);
		if (m_SlotIndex.TryGetValue(_slotId, out _slot))
			return true;
		if (ordinal >= 500)
		{
			if (m_FallbackByZone.TryGetValue(zoneId, out FallbackSideCache cache))
			{
				for (int i = 0; i < cache.Slots.Count; i++)
				{
					if (cache.Slots[i].SlotId != _slotId)
						continue;
					_slot = cache.Slots[i];
					return true;
				}
			}

			GetFallbackSlots(zoneId, CoverSlotSpec.FallbackBatch, m_QueryScratch);
			if (m_SlotIndex.TryGetValue(_slotId, out _slot))
				return true;
		}

		return false;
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
