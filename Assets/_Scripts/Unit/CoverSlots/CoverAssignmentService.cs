using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Group assignment request for one selected unit. The list order is the order in the group/order.
/// </summary>
public struct CoverAssignmentRequest
{
	public int UnitId;
	public int ProfileSignature;
	public Vector3 EndPoint;
}

/// <summary>
/// One unit's assigned slot (or local fallback). HasSlot=false means no local place was found.
/// </summary>
public struct CoverAssignmentResult
{
	public int UnitId;
	public int ProfileSignature;
	public int SlotId;
	public int ZoneId;
	public bool IsFallback;
	public bool HasSlot;
	public bool FromCache;
	public CoverSlot Slot;
}

/// <summary>
/// Committed assignment cached per unit until a new order, death, re-bake or profile change.
/// </summary>
public struct UnitCoverAssignment
{
	public int UnitId;
	public int SlotId;
	public int ZoneId;
	public int GeometryVersion;
	public int ProfileSignature;
	public bool IsFallback;
}

/// <summary>
/// Group slot assignment, preview session and committed cache (stage 2).
/// Priority: explicit player choice -> nearest end point to the slot -> group/order index -> UnitId.
/// Search is limited to passed candidates + that cover's local fallbacks; there is no global cover search.
/// </summary>
public sealed class CoverAssignmentService
{
	#region Private Fields
	private readonly CoverSlotRegistry m_Registry;
	private readonly CoverSlotService m_Slots;
	private readonly Dictionary<int, UnitCoverAssignment> m_Commitments = new Dictionary<int, UnitCoverAssignment>(32);
	private readonly List<int> m_PreviewSlotIds = new List<int>(32);
	private readonly List<int> m_PreviewOwners = new List<int>(32);
	private readonly List<CoverSlot> m_FallbackScratch = new List<CoverSlot>(8);
	private readonly List<int> m_UsedFallbackIds = new List<int>(8);
	private int m_PreviewGeometryVersion;
	#endregion

	#region Public Properties
	public CoverSlotRegistry Registry => m_Registry;
	public int CommitmentCount => m_Commitments.Count;
	public int PreviewCount => m_PreviewSlotIds.Count;
	#endregion

	#region Public Constructors
	public CoverAssignmentService(CoverSlotRegistry _registry, CoverSlotService _slots)
	{
		m_Registry = _registry ?? new CoverSlotRegistry();
		m_Slots = _slots;
	}
	#endregion

	#region Public Methods
	public int BuildPreview(
		IReadOnlyList<CoverAssignmentRequest> _requests,
		IReadOnlyList<CoverSlot> _candidates,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		List<CoverAssignmentResult> _results)
	{
		ReleasePreview();
		_results.Clear();
		if (_requests == null || _requests.Count == 0)
			return 0;

		int assigned = 0;
		m_UsedFallbackIds.Clear();
		for (int r = 0; r < _requests.Count; r++)
		{
			CoverAssignmentRequest request = _requests[r];
			int bestIndex = FindBestCandidate(request.EndPoint, _candidates);
			CoverSlot selected = default;
			bool hasSlot = false;
			bool isFallback = false;
			if (bestIndex >= 0)
			{
				selected = _candidates[bestIndex];
				hasSlot = m_Registry.TryPreview(selected.SlotId, request.UnitId, _geometryVersion, _now, _previewTtlSeconds);
				if (hasSlot)
				{
					m_PreviewSlotIds.Add(selected.SlotId);
					m_PreviewOwners.Add(request.UnitId);
					m_PreviewGeometryVersion = _geometryVersion;
				}
			}

			if (!hasSlot && _candidates != null && _candidates.Count > 0 && m_Slots != null)
			{
				int zoneCandidate = bestIndex >= 0 ? bestIndex : FindNearestCandidateIndex(request.EndPoint, _candidates);
				if (zoneCandidate >= 0)
					hasSlot = TryTakeFallback(request, _candidates[zoneCandidate].ZoneId, _geometryVersion, _now, _previewTtlSeconds, out selected, out isFallback);
			}

			_results.Add(new CoverAssignmentResult
			{
				UnitId = request.UnitId,
				ProfileSignature = request.ProfileSignature,
				SlotId = hasSlot ? selected.SlotId : 0,
				ZoneId = hasSlot ? selected.ZoneId : 0,
				IsFallback = isFallback,
				HasSlot = hasSlot,
				FromCache = false,
				Slot = selected
			});
			if (hasSlot)
				assigned++;
		}

		return assigned;
	}

	public void ReleasePreview()
	{
		for (int i = 0; i < m_PreviewSlotIds.Count; i++)
			m_Registry.ReleaseIfState(m_PreviewSlotIds[i], m_PreviewOwners[i], CoverSlotState.Preview);
		m_PreviewSlotIds.Clear();
		m_PreviewOwners.Clear();
	}

	public void RefreshPreview(float _now, float _ttlSeconds)
	{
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
			if (!result.HasSlot)
				continue;
			if (result.IsFallback)
				continue;
			if (m_Commitments.ContainsKey(result.UnitId))
				ReleaseUnit(result.UnitId);
			if (!m_Registry.TryReserve(result.SlotId, result.UnitId, _geometryVersion, _now))
				continue;
			m_Commitments[result.UnitId] = new UnitCoverAssignment
			{
				UnitId = result.UnitId,
				SlotId = result.SlotId,
				ZoneId = result.ZoneId,
				GeometryVersion = _geometryVersion,
				ProfileSignature = result.ProfileSignature,
				IsFallback = false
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
		m_UsedFallbackIds.Clear();
		foreach (KeyValuePair<int, UnitCoverAssignment> pair in m_Commitments)
			m_UsedFallbackIds.Add(pair.Key);

		for (int i = 0; i < m_UsedFallbackIds.Count; i++)
		{
			int unitId = m_UsedFallbackIds[i];
			UnitCoverAssignment assignment = m_Commitments[unitId];
			if (m_Registry.Release(assignment.SlotId, unitId))
				released++;
			m_Commitments.Remove(unitId);
		}

		m_UsedFallbackIds.Clear();
		ReleasePreview();
		return released;
	}

	public int InvalidateOnGeometry(int _geometryVersion)
	{
		if (m_Commitments.Count == 0)
			return 0;
		m_UsedFallbackIds.Clear();
		foreach (KeyValuePair<int, UnitCoverAssignment> pair in m_Commitments)
		{
			if (pair.Value.GeometryVersion != _geometryVersion)
				m_UsedFallbackIds.Add(pair.Key);
		}

		for (int i = 0; i < m_UsedFallbackIds.Count; i++)
			ReleaseUnit(m_UsedFallbackIds[i]);
		int count = m_UsedFallbackIds.Count;
		m_UsedFallbackIds.Clear();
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
		m_UsedFallbackIds.Clear();
		m_Registry.Reset();
	}
	#endregion

	#region Private Methods
	private int FindBestCandidate(Vector3 _endPoint, IReadOnlyList<CoverSlot> _candidates)
	{
		if (_candidates == null || _candidates.Count == 0)
			return -1;
		int bestIndex = -1;
		float bestDistance = float.MaxValue;
		for (int i = 0; i < _candidates.Count; i++)
		{
			CoverSlot candidate = _candidates[i];
			if (candidate.IsFallback)
				continue;
			CoverSlotState state = m_Registry.GetState(candidate.SlotId, 0f);
			if (state != CoverSlotState.Free)
				continue;
			float dx = candidate.Peek.Position.x - _endPoint.x;
			float dz = candidate.Peek.Position.z - _endPoint.z;
			float distance = dx * dx + dz * dz;
			if (distance < bestDistance)
			{
				bestDistance = distance;
				bestIndex = i;
			}
		}

		return bestIndex;
	}

	private static int FindNearestCandidateIndex(Vector3 _endPoint, IReadOnlyList<CoverSlot> _candidates)
	{
		int bestIndex = -1;
		float bestDistance = float.MaxValue;
		for (int i = 0; i < _candidates.Count; i++)
		{
			CoverSlot candidate = _candidates[i];
			if (candidate.IsFallback)
				continue;
			float dx = candidate.Peek.Position.x - _endPoint.x;
			float dz = candidate.Peek.Position.z - _endPoint.z;
			float distance = dx * dx + dz * dz;
			if (distance < bestDistance)
			{
				bestDistance = distance;
				bestIndex = i;
			}
		}

		return bestIndex;
	}

	private bool TryTakeFallback(
		CoverAssignmentRequest _request,
		int _zoneId,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		out CoverSlot _slot,
		out bool _isFallback)
	{
		_slot = default;
		_isFallback = false;
		m_FallbackScratch.Clear();
		if (m_Slots.GetFallbackSlots(_zoneId, CoverSlotSpec.FallbackBatch, m_FallbackScratch) == 0)
			return false;

		CoverSlot chosen = default;
		bool found = false;
		int best = -1;
		float bestDistance = float.MaxValue;
		for (int i = 0; i < m_FallbackScratch.Count; i++)
		{
			CoverSlot fallback = m_FallbackScratch[i];
			if (m_Registry.GetState(fallback.SlotId, _now) != CoverSlotState.Free)
				continue;
			if (m_UsedFallbackIds.Contains(fallback.SlotId))
				continue;
			float dx = fallback.Peek.Position.x - _request.EndPoint.x;
			float dz = fallback.Peek.Position.z - _request.EndPoint.z;
			float distance = dx * dx + dz * dz;
			if (distance < bestDistance)
			{
				bestDistance = distance;
				best = i;
			}
		}

		if (best >= 0)
		{
			chosen = m_FallbackScratch[best];
			if (m_Registry.TryPreview(chosen.SlotId, _request.UnitId, _geometryVersion, _now, _previewTtlSeconds))
			{
				m_PreviewSlotIds.Add(chosen.SlotId);
				m_PreviewOwners.Add(_request.UnitId);
				m_UsedFallbackIds.Add(chosen.SlotId);
				found = true;
			}
		}

		m_FallbackScratch.Clear();
		_slot = chosen;
		_isFallback = found;
		return found;
	}
	#endregion
}
