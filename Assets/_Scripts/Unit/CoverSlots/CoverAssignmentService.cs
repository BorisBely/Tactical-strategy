using System;
using System.Collections.Generic;
using UnityEngine;

public struct CoverAssignmentRequest
{
	public int UnitId;
	public int ProfileSignature;
	public Vector3 StartPoint;
	public Vector3 EndPoint;
}

/// <summary>
/// One unit's planned cover slot. HasSlot=false means the unit keeps its old formation point.
/// </summary>
public struct CoverAssignmentResult
{
	public int UnitId;
	public int ProfileSignature;
	public int SlotId;
	public int ZoneId;
	public bool HasSlot;
	public bool FromCache;
	public CoverSlot Slot;
	public float PathLength;
	public float BasePathLength;
}

public struct UnitCoverAssignment
{
	public int UnitId;
	public int SlotId;
	public int ZoneId;
	public int GeometryVersion;
	public int ProfileSignature;
}

/// <summary>
/// Group cover occupancy planner (ADR-0019 / revision 4): old formation points are the base,
/// all covers in the search radius are collected, units are split evenly by water-filling with
/// capacity, and path failures leave the unit on its old formation point. No fallback rows and no
/// ordinary grid. Event-driven only; no Update, no per-frame scan.
/// </summary>
public sealed class CoverAssignmentService
{
	#region Nested Types
	private struct PathCacheKey : IEquatable<PathCacheKey>
	{
		public int UnitId;
		public int SlotId;
		public int GeometryVersion;
		public int StartX;
		public int StartZ;

		public bool Equals(PathCacheKey _other)
		{
			return UnitId == _other.UnitId &&
			       SlotId == _other.SlotId &&
			       GeometryVersion == _other.GeometryVersion &&
			       StartX == _other.StartX &&
			       StartZ == _other.StartZ;
		}

		public override bool Equals(object _obj)
		{
			return _obj is PathCacheKey other && Equals(other);
		}

		public override int GetHashCode()
		{
			unchecked
			{
				int hash = UnitId;
				hash = hash * 397 ^ SlotId;
				hash = hash * 397 ^ GeometryVersion;
				hash = hash * 397 ^ StartX;
				hash = hash * 397 ^ StartZ;
				return hash;
			}
		}
	}

	private struct CoverGroup
	{
		public int ZoneId;
		public int SlotStart;
		public int SlotCount;
		public int Assigned;
		public float ClickDistanceSqr;
	}
	#endregion

	#region Private Fields
	private readonly CoverSlotRegistry m_Registry;
	private readonly CoverSlotService m_Slots;
	private readonly ICoverPathProbe m_PathProbe;
	private readonly Dictionary<PathCacheKey, float> m_PathCache = new Dictionary<PathCacheKey, float>(256);
	private readonly Dictionary<int, UnitCoverAssignment> m_Commitments =
		new Dictionary<int, UnitCoverAssignment>(32);
	private readonly List<int> m_PreviewSlotIds = new List<int>(16);
	private readonly List<int> m_PreviewOwners = new List<int>(16);
	private readonly List<int> m_ScratchUnitIds = new List<int>(32);
	private readonly List<CoverSlot> m_CandidateSlots = new List<CoverSlot>(64);
	private readonly List<CoverGroup> m_Groups = new List<CoverGroup>(16);
	private readonly HashSet<int> m_RequestUnitIds = new HashSet<int>();
	private readonly HashSet<int> m_PlanUsedSlots = new HashSet<int>();
	private readonly List<Vector3> m_AssignedPositions = new List<Vector3>(16);
	private int m_PreviewGeometryVersion;
	private int m_PreviewSessionCounter;
	private int m_PreviewSessionToken;
	#endregion

	#region Public Properties
	public CoverSlotRegistry Registry => m_Registry;
	public CoverSlotService Slots => m_Slots;
	public int CommitmentCount => m_Commitments.Count;
	public int PreviewCount => m_PreviewSlotIds.Count;
	public int PreviewSessionToken => m_PreviewSessionToken;
	public int CandidateCount => m_CandidateSlots.Count;
	#endregion

	#region Public Constructors
	public CoverAssignmentService(CoverSlotRegistry _registry, CoverSlotService _slots)
		: this(_registry, _slots, LinearCoverPathProbe.Instance)
	{
	}

	public CoverAssignmentService(CoverSlotRegistry _registry, CoverSlotService _slots, ICoverPathProbe _pathProbe)
	{
		m_Registry = _registry ?? new CoverSlotRegistry();
		m_Slots = _slots;
		m_PathProbe = _pathProbe ?? LinearCoverPathProbe.Instance;
	}
	#endregion

	#region Public Methods
	public void ClearPathCache()
	{
		m_PathCache.Clear();
	}

	/// <summary>
	/// Builds a deterministic group plan in the radius around the click point.
	/// Requests are processed in group/selection order; ties inside a cover are resolved by SlotId.
	/// The registry receives Preview states for assigned slots (released by ReleasePreview).
	/// </summary>
	public int BuildOrderPlan(
		IReadOnlyList<CoverAssignmentRequest> _requests,
		Vector3 _clickPoint,
		float _searchRadius,
		Vector3 _approachPoint,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		List<CoverAssignmentResult> _results)
	{
		ReleasePreview();
		m_PreviewSessionToken = ++m_PreviewSessionCounter;
		m_CandidateSlots.Clear();
		m_Groups.Clear();
		m_RequestUnitIds.Clear();
		m_PlanUsedSlots.Clear();
		m_AssignedPositions.Clear();
		if (_results == null)
			return 0;
		_results.Clear();
		if (_requests == null || _requests.Count == 0)
			return 0;

		for (int i = 0; i < _requests.Count; i++)
		{
			CoverAssignmentRequest request = _requests[i];
			m_RequestUnitIds.Add(request.UnitId);
			_results.Add(new CoverAssignmentResult
			{
				UnitId = request.UnitId,
				ProfileSignature = request.ProfileSignature,
				HasSlot = false
			});
		}

		if (_searchRadius <= 0f || m_Slots == null)
			return 0;

		Vector3 approachPoint = _approachPoint;
		if (approachPoint == default)
			approachPoint = _clickPoint;
		m_Slots.CollectCoverSideSlots(_clickPoint, _searchRadius, approachPoint, m_CandidateSlots);
		BuildGroups(_clickPoint);
		if (m_Groups.Count == 0)
			return 0;

		int assigned = 0;
		for (int r = 0; r < _requests.Count; r++)
		{
			CoverAssignmentRequest request = _requests[r];
			float basePath = ResolveBasePathLength(request);
			int bestGroup = -1;
			int bestSlotIndex = -1;
			float bestPathLength = 0f;
			float bestSlotDistanceSqr = float.MaxValue;
			for (int g = 0; g < m_Groups.Count; g++)
			{
				CoverGroup group = m_Groups[g];
				if (!FindBestSlotInGroup(
					    request,
					    in group,
					    _clickPoint,
					    _searchRadius,
					    basePath,
					    _geometryVersion,
					    _now,
					    out int slotIndex,
					    out float slotDistanceSqr,
					    out float pathLength))
					continue;

				if (!IsBetterGroup(group, g, bestGroup, _clickPoint))
					continue;
				bestGroup = g;
				bestSlotIndex = slotIndex;
				bestSlotDistanceSqr = slotDistanceSqr;
				bestPathLength = pathLength;
			}

			if (bestGroup < 0 || bestSlotIndex < 0)
				continue;
			CoverSlot selected = m_CandidateSlots[bestSlotIndex];
			bool ownedByRequestUnit = IsOwnCommittedSlot(selected.SlotId, _now);
			if (!ownedByRequestUnit &&
			    !m_Registry.TryPreview(selected.SlotId, request.UnitId, _geometryVersion, _now, _previewTtlSeconds))
				continue;
			if (!ownedByRequestUnit)
			{
				m_PreviewSlotIds.Add(selected.SlotId);
				m_PreviewOwners.Add(request.UnitId);
			}
			m_PlanUsedSlots.Add(selected.SlotId);
			m_AssignedPositions.Add(selected.Peek.Position);
			m_PreviewGeometryVersion = _geometryVersion;
			CoverGroup assignedGroup = m_Groups[bestGroup];
			assignedGroup.Assigned++;
			m_Groups[bestGroup] = assignedGroup;
			_results[r] = new CoverAssignmentResult
			{
				UnitId = request.UnitId,
				ProfileSignature = request.ProfileSignature,
				SlotId = selected.SlotId,
				ZoneId = selected.ZoneId,
				HasSlot = true,
				FromCache = false,
				Slot = selected,
				PathLength = bestPathLength,
				BasePathLength = basePath
			};
			assigned++;
		}

		return assigned;
	}

	public void ReleasePreview()
	{
		if (m_PreviewSessionToken != 0)
			m_PreviewSessionToken = 0;
		for (int i = 0; i < m_PreviewSlotIds.Count; i++)
			m_Registry.ReleaseIfState(m_PreviewSlotIds[i], m_PreviewOwners[i], CoverSlotState.Preview);
		m_PreviewSlotIds.Clear();
		m_PreviewOwners.Clear();
	}

	public void ReleasePreview(int _sessionToken)
	{
		if (_sessionToken == 0 || _sessionToken != m_PreviewSessionToken)
			return;
		ReleasePreview();
	}

	public void RefreshPreview(float _now, float _ttlSeconds)
	{
		if (m_PreviewSessionToken == 0)
			return;
		for (int i = 0; i < m_PreviewSlotIds.Count; i++)
			m_Registry.TryPreview(m_PreviewSlotIds[i], m_PreviewOwners[i], m_PreviewGeometryVersion, _now, _ttlSeconds);
	}

	public int CommitPreview(IReadOnlyList<CoverAssignmentResult> _results, int _geometryVersion, float _now)
	{
		if (_results == null)
			return 0;
		ReleasePreview();
		int committed = 0;
		for (int i = 0; i < _results.Count; i++)
		{
			CoverAssignmentResult result = _results[i];
			if (m_Commitments.ContainsKey(result.UnitId))
				ReleaseUnit(result.UnitId);
		}

		for (int i = 0; i < _results.Count; i++)
		{
			CoverAssignmentResult result = _results[i];
			if (!result.HasSlot)
				continue;
			if (!m_Registry.TryReserve(result.SlotId, result.UnitId, _geometryVersion, _now))
				continue;
			m_Commitments[result.UnitId] = new UnitCoverAssignment
			{
				UnitId = result.UnitId,
				SlotId = result.SlotId,
				ZoneId = result.ZoneId,
				GeometryVersion = _geometryVersion,
				ProfileSignature = result.ProfileSignature
			};
			committed++;
		}

		return committed;
	}

	public bool TryOccupy(int _unitId, float _now)
	{
		if (!m_Commitments.TryGetValue(_unitId, out UnitCoverAssignment assignment))
			return false;
		return m_Registry.TryOccupy(assignment.SlotId, _unitId, assignment.GeometryVersion);
	}

	public bool TryGetAssignment(int _unitId, out UnitCoverAssignment _assignment)
	{
		return m_Commitments.TryGetValue(_unitId, out _assignment);
	}

	public bool IsAssignmentValid(int _unitId, int _geometryVersion, int _profileSignature)
	{
		if (!m_Commitments.TryGetValue(_unitId, out UnitCoverAssignment assignment))
			return false;
		return assignment.GeometryVersion == _geometryVersion && assignment.ProfileSignature == _profileSignature;
	}

	public bool ReleaseUnit(int _unitId)
	{
		if (!m_Commitments.TryGetValue(_unitId, out UnitCoverAssignment assignment))
			return false;
		m_Registry.Release(assignment.SlotId, _unitId);
		m_Commitments.Remove(_unitId);
		return true;
	}

	public int ReleaseAll()
	{
		int released = 0;
		m_ScratchUnitIds.Clear();
		foreach (KeyValuePair<int, UnitCoverAssignment> pair in m_Commitments)
			m_ScratchUnitIds.Add(pair.Key);

		for (int i = 0; i < m_ScratchUnitIds.Count; i++)
		{
			int unitId = m_ScratchUnitIds[i];
			UnitCoverAssignment assignment = m_Commitments[unitId];
			if (m_Registry.Release(assignment.SlotId, unitId))
				released++;
			m_Commitments.Remove(unitId);
		}

		m_ScratchUnitIds.Clear();
		ReleasePreview();
		return released;
	}

	public int InvalidateOnGeometry(int _geometryVersion)
	{
		m_PathCache.Clear();
		if (m_Commitments.Count == 0)
			return 0;
		m_ScratchUnitIds.Clear();
		foreach (KeyValuePair<int, UnitCoverAssignment> pair in m_Commitments)
		{
			if (pair.Value.GeometryVersion != _geometryVersion)
				m_ScratchUnitIds.Add(pair.Key);
		}

		for (int i = 0; i < m_ScratchUnitIds.Count; i++)
			ReleaseUnit(m_ScratchUnitIds[i]);
		int count = m_ScratchUnitIds.Count;
		m_ScratchUnitIds.Clear();
		return count;
	}

	public int InvalidateOnProfile(int _unitId, int _profileSignature)
	{
		if (!m_Commitments.TryGetValue(_unitId, out UnitCoverAssignment assignment))
			return 0;
		if (assignment.ProfileSignature == _profileSignature)
			return 0;
		ReleaseUnit(_unitId);
		return 1;
	}

	public void ClearAll()
	{
		m_Commitments.Clear();
		m_PreviewSlotIds.Clear();
		m_PreviewOwners.Clear();
		m_PathCache.Clear();
		m_Registry.Reset();
	}
	#endregion

	#region Private Methods
	private void BuildGroups(Vector3 _clickPoint)
	{
		m_Groups.Clear();
		int i = 0;
		while (i < m_CandidateSlots.Count)
		{
			CoverSlot first = m_CandidateSlots[i];
			int clusterKey = first.ClusterId > 0 ? first.ClusterId : 1000000 + first.ZoneId;
			int start = i;
			float minDistanceSqr = float.MaxValue;
			while (i < m_CandidateSlots.Count)
			{
				CoverSlot slot = m_CandidateSlots[i];
				int slotCluster = slot.ClusterId > 0 ? slot.ClusterId : 1000000 + slot.ZoneId;
				if (slotCluster != clusterKey)
					break;
				float distanceSqr = PlanarSqr(slot.Peek.Position, _clickPoint);
				if (distanceSqr < minDistanceSqr)
					minDistanceSqr = distanceSqr;
				i++;
			}

			m_Groups.Add(new CoverGroup
			{
				ZoneId = clusterKey,
				SlotStart = start,
				SlotCount = i - start,
				Assigned = 0,
				ClickDistanceSqr = minDistanceSqr
			});
		}
	}

	private bool FindBestSlotInGroup(
		CoverAssignmentRequest _request,
		in CoverGroup _group,
		Vector3 _clickPoint,
		float _searchRadius,
		float _basePath,
		int _geometryVersion,
		float _now,
		out int _slotIndex,
		out float _slotDistanceSqr,
		out float _pathLength)
	{
		_slotIndex = -1;
		_slotDistanceSqr = float.MaxValue;
		_pathLength = 0f;
		for (int i = _group.SlotStart; i < _group.SlotStart + _group.SlotCount; i++)
		{
			CoverSlot slot = m_CandidateSlots[i];
			if (m_PlanUsedSlots.Contains(slot.SlotId))
				continue;
			CoverSlotState state = m_Registry.GetState(slot.SlotId, _now);
			bool selectable = state == CoverSlotState.Free ||
			                  IsOwnCommittedSlot(slot.SlotId, _now, state);
			if (!selectable)
				continue;
			if (TooCloseToAssignedSlot(slot.Peek.Position))
				continue;
			float distanceSqr = PlanarSqr(slot.Peek.Position, _request.EndPoint);
			if (_slotIndex >= 0 &&
			    (distanceSqr > _slotDistanceSqr + 0.0001f ||
			     (Mathf.Abs(distanceSqr - _slotDistanceSqr) <= 0.0001f && slot.SlotId >= m_CandidateSlots[_slotIndex].SlotId)))
				continue;
			if (!IsPathEligible(
				    _request,
				    slot,
				    _searchRadius,
				    _basePath,
				    _geometryVersion,
				    out float pathLength))
				continue;
			_slotIndex = i;
			_slotDistanceSqr = distanceSqr;
			_pathLength = pathLength;
		}

		return _slotIndex >= 0;
	}

	private bool IsBetterGroup(in CoverGroup _candidate, int _candidateIndex, int _bestIndex, Vector3 _clickPoint)
	{
		if (_bestIndex < 0)
			return true;
		CoverGroup best = m_Groups[_bestIndex];
		if (_candidate.Assigned != best.Assigned)
			return _candidate.Assigned < best.Assigned;
		if (Mathf.Abs(_candidate.ClickDistanceSqr - best.ClickDistanceSqr) > 0.0001f)
			return _candidate.ClickDistanceSqr < best.ClickDistanceSqr;
		return _candidate.ZoneId < best.ZoneId;
	}

	private bool TooCloseToAssignedSlot(Vector3 _position)
	{
		float minDistance = CoverSlotSpec.SlotStep - 0.001f;
		float minSqr = minDistance * minDistance;
		for (int i = 0; i < m_AssignedPositions.Count; i++)
		{
			if (PlanarSqr(_position, m_AssignedPositions[i]) < minSqr)
				return true;
		}

		return false;
	}

	private bool IsOwnCommittedSlot(int _slotId, float _now)
	{
		return IsOwnCommittedSlot(_slotId, _now, m_Registry.GetState(_slotId, _now));
	}

	private bool IsOwnCommittedSlot(int _slotId, float _now, CoverSlotState _state)
	{
		if (_state != CoverSlotState.Reserved && _state != CoverSlotState.Occupied)
			return false;
		if (!m_Registry.TryGetOwner(_slotId, _now, out int owner, out _))
			return false;
		return m_RequestUnitIds.Contains(owner);
	}

	private float ResolveBasePathLength(CoverAssignmentRequest _request)
	{
		if (m_PathProbe.TryGetLength(_request.StartPoint, _request.EndPoint, out float pathLength))
			return pathLength;
		return PlanarDistance(_request.StartPoint, _request.EndPoint);
	}

	private bool IsPathEligible(
		CoverAssignmentRequest _request,
		CoverSlot _slot,
		float _searchRadius,
		float _basePath,
		int _geometryVersion,
		out float _pathLength)
	{
		_pathLength = GetCachedPathLength(_request, _slot, _geometryVersion);
		if (_pathLength >= float.MaxValue)
			return false;
		float direct = PlanarDistance(_request.StartPoint, _slot.Peek.Position);
		if (_pathLength - direct > CoverSlotSpec.PathExtraDetourAllowance + 0.001f)
			return false;
		float baseAllowance = Mathf.Max(CoverSlotSpec.PathClickAllowance, _searchRadius + 2f);
		if (_pathLength > _basePath + baseAllowance + 0.001f)
			return false;
		return true;
	}

	private float GetCachedPathLength(
		CoverAssignmentRequest _request,
		CoverSlot _slot,
		int _geometryVersion)
	{
		var key = new PathCacheKey
		{
			UnitId = _request.UnitId,
			SlotId = _slot.SlotId,
			GeometryVersion = _geometryVersion,
			StartX = Mathf.RoundToInt(_request.StartPoint.x * 10f),
			StartZ = Mathf.RoundToInt(_request.StartPoint.z * 10f)
		};
		if (m_PathCache.TryGetValue(key, out float pathLength))
			return pathLength;
		if (!m_PathProbe.TryGetLength(_request.StartPoint, _slot.Peek.Position, out pathLength))
			return float.MaxValue;
		if (m_PathCache.Count > 4096)
			m_PathCache.Clear();
		m_PathCache[key] = pathLength;
		return pathLength;
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
	#endregion
}
