using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lazy cover slot store and spatial index over baked ProtectionZones (stage 2).
/// Zones are resolved to slots on first local query; later queries use cached slots and buckets.
/// No Update, no per-frame work; idle cost is zero.
/// </summary>
public sealed class CoverSlotService
{
	#region Private Fields
	private readonly IReadOnlyList<BakedProtectionZoneRecord> m_Records;
	private readonly int m_FixedGeometryVersion;
	private readonly Bounds m_Bounds;
	private readonly CoverSlotResolver m_Resolver;
	private readonly Dictionary<int, ProtectionZone> m_ZonesById = new Dictionary<int, ProtectionZone>(128);
	private readonly Dictionary<int, List<CoverSlot>> m_SlotsByZone = new Dictionary<int, List<CoverSlot>>(64);
	private readonly Dictionary<int, List<CoverSlot>> m_FallbackByZone = new Dictionary<int, List<CoverSlot>>(32);
	private readonly Dictionary<int, int> m_FallbackResolvedFor = new Dictionary<int, int>(32);
	private readonly Dictionary<int, CoverSlot> m_SlotIndex = new Dictionary<int, CoverSlot>(256);
	private readonly List<ProtectionZone> m_ZoneList = new List<ProtectionZone>(128);
	private readonly List<float> m_ZoneRadius = new List<float>(128);
	private readonly List<int> m_QueryZones = new List<int>(16);
	private readonly List<CoverSlot> m_QueryScratch = new List<CoverSlot>(CoverSlotSpec.FallbackBatch);
	private readonly List<CoverSlot> m_FilteredScratch = new List<CoverSlot>(32);
	private readonly List<int> m_PrimaryZones = new List<int>(8);
	private List<int>[] m_Buckets;
	private int m_BucketDimX;
	private int m_BucketDimZ;
	private int m_MinX;
	private int m_MinZ;
	private int[] m_ZoneStamp;
	private int m_Stamp;
	private bool m_IndexBuilt;
	private int m_TotalSlotCount;
	private int m_QueryCount;
	private int m_ZoneResolveCount;
	private int m_FallbackResolveCount;
	#endregion

	#region Public Properties
	public int GeometryVersion => m_FixedGeometryVersion;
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
		m_ZoneRadius.Clear();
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
				m_ZoneRadius.Add(ComputeZoneRadius(zone));
			}
		}

		int bucketSize = Mathf.Max(1, Mathf.RoundToInt(CoverSlotSpec.BucketSize));
		m_MinX = Mathf.FloorToInt(m_Bounds.min.x / bucketSize) * bucketSize;
		m_MinZ = Mathf.FloorToInt(m_Bounds.min.z / bucketSize) * bucketSize;
		m_BucketDimX = Mathf.Max(1, Mathf.CeilToInt((m_Bounds.max.x - m_MinX) / CoverSlotSpec.BucketSize) + 1);
		m_BucketDimZ = Mathf.Max(1, Mathf.CeilToInt((m_Bounds.max.z - m_MinZ) / CoverSlotSpec.BucketSize) + 1);

		int bucketCount = m_BucketDimX * m_BucketDimZ;
		m_Buckets = new List<int>[bucketCount];
		for (int i = 0; i < bucketCount; i++)
			m_Buckets[i] = new List<int>(4);
		m_ZoneStamp = m_ZoneList.Count > 0 ? new int[m_ZoneList.Count] : null;

		for (int z = 0; z < m_ZoneList.Count; z++)
		{
			ProtectionZone zone = m_ZoneList[z];
			float radius = m_ZoneRadius[z];
			float minX = zone.Center.x - radius;
			float maxX = zone.Center.x + radius;
			float minZ = zone.Center.z - radius;
			float maxZ = zone.Center.z + radius;
			int bx0 = ClampBucketX(BucketIndexX(minX));
			int bx1 = ClampBucketX(BucketIndexX(maxX));
			int bz0 = ClampBucketZ(BucketIndexZ(minZ));
			int bz1 = ClampBucketZ(BucketIndexZ(maxZ));
			for (int bz = bz0; bz <= bz1; bz++)
			{
				for (int bx = bx0; bx <= bx1; bx++)
					m_Buckets[bz * m_BucketDimX + bx].Add(z);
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

		m_Stamp++;
		if (m_Stamp == int.MaxValue)
		{
			for (int i = 0; i < m_ZoneStamp.Length; i++)
				m_ZoneStamp[i] = 0;
			m_Stamp = 1;
		}

		m_QueryZones.Clear();
		int bx0 = ClampBucketX(BucketIndexX(_point.x - _radius));
		int bx1 = ClampBucketX(BucketIndexX(_point.x + _radius));
		int bz0 = ClampBucketZ(BucketIndexZ(_point.z - _radius));
		int bz1 = ClampBucketZ(BucketIndexZ(_point.z + _radius));
		for (int bz = bz0; bz <= bz1; bz++)
		{
			for (int bx = bx0; bx <= bx1; bx++)
			{
				List<int> bucket = m_Buckets[bz * m_BucketDimX + bx];
				for (int i = 0; i < bucket.Count; i++)
				{
					int zoneIndex = bucket[i];
					if (m_ZoneStamp[zoneIndex] == m_Stamp)
						continue;
					m_ZoneStamp[zoneIndex] = m_Stamp;
					m_QueryZones.Add(zoneIndex);
				}
			}
		}

		for (int q = 0; q < m_QueryZones.Count; q++)
		{
			int zoneIndex = m_QueryZones[q];
			ProtectionZone zone = m_ZoneList[zoneIndex];
			float limit = _radius + m_ZoneRadius[zoneIndex];
			float dx = zone.Center.x - _point.x;
			float dz = zone.Center.z - _point.z;
			if (dx * dx + dz * dz > limit * limit)
				continue;
			List<CoverSlot> slots = EnsureZoneSlots(zone);
			for (int s = 0; s < slots.Count; s++)
			{
				CoverSlot slot = slots[s];
				float sx = slot.Peek.Position.x - _point.x;
				float sz = slot.Peek.Position.z - _point.z;
				if (sx * sx + sz * sz > _radius * _radius)
					continue;
				_results.Add(slot);
			}
		}

		if (_results.Count == 0)
			return;
		SortAndFilterCandidates(_results, _point);
	}

	private void SortAndFilterCandidates(List<CoverSlot> _slots, Vector3 _point)
	{
		float bestSqr = float.MaxValue;
		for (int i = 0; i < _slots.Count; i++)
		{
			float d = PlanarSqr(_slots[i].Peek.Position, _point);
			if (d < bestSqr)
				bestSqr = d;
		}

		m_PrimaryZones.Clear();
		float primaryBandSqr = (Mathf.Sqrt(bestSqr) + CoverSlotSpec.PrimaryZoneBand) *
		                       (Mathf.Sqrt(bestSqr) + CoverSlotSpec.PrimaryZoneBand);
		for (int i = 0; i < _slots.Count; i++)
		{
			CoverSlot slot = _slots[i];
			if (PlanarSqr(slot.Peek.Position, _point) > primaryBandSqr)
				continue;
			if (!m_PrimaryZones.Contains(slot.ZoneId))
				m_PrimaryZones.Add(slot.ZoneId);
		}

		for (int i = 1; i < _slots.Count; i++)
		{
			CoverSlot current = _slots[i];
			int j = i - 1;
			while (j >= 0 && CompareCandidates(_slots[j], current, _point) > 0)
			{
				_slots[j + 1] = _slots[j];
				j--;
			}

			_slots[j + 1] = current;
		}

		m_FilteredScratch.Clear();
		float duplicateSqr = CoverSlotSpec.DuplicateSlotRadius * CoverSlotSpec.DuplicateSlotRadius;
		for (int i = 0; i < _slots.Count; i++)
		{
			CoverSlot slot = _slots[i];
			int priority = SlotPriority(slot);
			bool conflicts = false;
			bool outranksAllConflicts = true;
			for (int k = 0; k < m_FilteredScratch.Count; k++)
			{
				if (PlanarSqr(m_FilteredScratch[k].Peek.Position, slot.Peek.Position) >= duplicateSqr)
					continue;
				conflicts = true;
				if (SlotPriority(m_FilteredScratch[k]) <= priority)
				{
					outranksAllConflicts = false;
					break;
				}
			}

			if (conflicts && !outranksAllConflicts)
				continue;
			if (conflicts)
			{
				for (int k = m_FilteredScratch.Count - 1; k >= 0; k--)
				{
					if (PlanarSqr(m_FilteredScratch[k].Peek.Position, slot.Peek.Position) < duplicateSqr)
						m_FilteredScratch.RemoveAt(k);
				}
			}

			m_FilteredScratch.Add(slot);
		}

		_slots.Clear();
		for (int i = 0; i < m_FilteredScratch.Count; i++)
			_slots.Add(m_FilteredScratch[i]);
	}

	private int CompareCandidates(CoverSlot _a, CoverSlot _b, Vector3 _point)
	{
		bool aPrimary = m_PrimaryZones.Contains(_a.ZoneId);
		bool bPrimary = m_PrimaryZones.Contains(_b.ZoneId);
		if (aPrimary != bPrimary)
			return aPrimary ? -1 : 1;
		float da = PlanarSqr(_a.Peek.Position, _point);
		float db = PlanarSqr(_b.Peek.Position, _point);
		if (da < db)
			return -1;
		if (da > db)
			return 1;
		return _a.SlotId.CompareTo(_b.SlotId);
	}

	private static int SlotPriority(CoverSlot _slot)
	{
		if (_slot.ZoneType == ProtectionZoneType.Corner)
			return 1;
		switch (_slot.Peek.Kind)
		{
			case CoverPeekKind.Window:
				return 0;
			case CoverPeekKind.SideLeft:
			case CoverPeekKind.SideRight:
				return 2;
			case CoverPeekKind.CrouchOver:
			case CoverPeekKind.OverTop:
				return 3;
			case CoverPeekKind.DirectStanding:
				return 4;
			default:
				return 5;
		}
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
		if (_destination == null || _maxCount <= 0)
			return 0;
		_destination.Clear();
		EnsureIndex();
		if (!m_ZonesById.TryGetValue(_zoneId, out ProtectionZone zone))
			return 0;
		List<CoverSlot> zoneSlots = EnsureZoneSlots(zone);
		if (zoneSlots.Count == 0)
			return 0;
		if (!m_FallbackByZone.TryGetValue(_zoneId, out List<CoverSlot> fallbacks))
		{
			fallbacks = new List<CoverSlot>(CoverSlotSpec.FallbackBatch);
			m_FallbackByZone[_zoneId] = fallbacks;
		}

		if (!m_FallbackResolvedFor.TryGetValue(_zoneId, out int resolvedFor) || resolvedFor < _maxCount)
		{
			int target = Mathf.Max(_maxCount, CoverSlotSpec.FallbackBatch);
			fallbacks.Clear();
			m_FallbackResolveCount++;
			m_Resolver.ResolveFallback(zone, zoneSlots, target, fallbacks);
			for (int i = 0; i < fallbacks.Count; i++)
				m_SlotIndex[fallbacks[i].SlotId] = fallbacks[i];
			m_FallbackResolvedFor[_zoneId] = target;
		}

		int count = Mathf.Min(_maxCount, fallbacks.Count);
		for (int i = 0; i < count; i++)
			_destination.Add(fallbacks[i]);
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

	private static float ComputeZoneRadius(ProtectionZone _zone)
	{
		float radius = Mathf.Max(_zone.Width, _zone.Depth) * 0.5f;
		if (_zone.GeometryType == ProtectionZoneType.Corner)
			radius = Mathf.Max(radius, _zone.CornerMaxRadius);
		if (_zone.GeometryType == ProtectionZoneType.Obstacle)
			radius = Mathf.Max(radius, Mathf.Max(_zone.ObstacleExtents.x, _zone.ObstacleExtents.z) * 0.5f);
		return radius + 2.0f;
	}

	private int BucketIndexX(float _x)
	{
		return Mathf.FloorToInt((_x - m_MinX) / CoverSlotSpec.BucketSize);
	}

	private int BucketIndexZ(float _z)
	{
		return Mathf.FloorToInt((_z - m_MinZ) / CoverSlotSpec.BucketSize);
	}

	private int ClampBucketX(int _index)
	{
		return Mathf.Clamp(_index, 0, m_BucketDimX - 1);
	}

	private int ClampBucketZ(int _index)
	{
		return Mathf.Clamp(_index, 0, m_BucketDimZ - 1);
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
	#endregion
}
