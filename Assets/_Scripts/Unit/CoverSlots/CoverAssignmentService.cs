using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Group assignment request for one selected unit. The list order is the order in the group/order.
/// </summary>
public struct CoverAssignmentRequest
{
	public int UnitId;
	public int ProfileSignature;
	public Vector3 StartPoint;
	public Vector3 EndPoint;
}

/// <summary>
/// One unit's assigned slot (or local fallback/ordinary point). HasSlot=false means no cover was found.
/// </summary>
public struct CoverAssignmentResult
{
	public int UnitId;
	public int ProfileSignature;
	public int SlotId;
	public int ZoneId;
	public bool IsFallback;
	public bool IsOrdinaryPoint;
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
/// One target cover face/object is chosen by CoverSlotService; units fill that side's slots in cursor order,
/// then local fallback rows of the same side, then ordinary points. Every unit gets a position.
/// Route budget rejects slots that require a long detour (e.g. around a long wall).
/// Search is limited to the target cover's side + local fallbacks; there is no global cover search.
/// </summary>
public sealed class CoverAssignmentService
{
	#region Nested
	private struct PathCacheKey : IEquatable<PathCacheKey>
	{
		public int UnitId;
		public int SlotId;
		public int GeometryVersion;
		public int StartX;
		public int StartZ;

		public bool Equals(PathCacheKey _other)
		{
			return UnitId == _other.UnitId && SlotId == _other.SlotId && GeometryVersion == _other.GeometryVersion &&
			       StartX == _other.StartX && StartZ == _other.StartZ;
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
				hash = (hash * 397) ^ SlotId;
				hash = (hash * 397) ^ GeometryVersion;
				hash = (hash * 397) ^ StartX;
				hash = (hash * 397) ^ StartZ;
				return hash;
			}
		}
	}
	#endregion

	#region Private Fields
	private readonly CoverSlotRegistry m_Registry;
	private readonly CoverSlotService m_Slots;
	private readonly ICoverPathProbe m_PathProbe;
	private readonly Dictionary<int, UnitCoverAssignment> m_Commitments = new Dictionary<int, UnitCoverAssignment>(32);
	private readonly List<int> m_PreviewSlotIds = new List<int>(32);
	private readonly List<int> m_PreviewOwners = new List<int>(32);
	private readonly List<int> m_UsedFallbackIds = new List<int>(8);
	private readonly List<Vector3> m_UsedPositions = new List<Vector3>(32);
	private readonly Dictionary<PathCacheKey, float> m_PathCache = new Dictionary<PathCacheKey, float>(128);
	private int m_PreviewGeometryVersion;
	#endregion

	#region Public Properties
	public CoverSlotRegistry Registry => m_Registry;
	public int CommitmentCount => m_Commitments.Count;
	public int PreviewCount => m_PreviewSlotIds.Count;
	#endregion

	#region Public Constructors
	public CoverAssignmentService(CoverSlotRegistry _registry, CoverSlotService _slots)
		: this(_registry, _slots, null)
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

	public int BuildPreview(
		IReadOnlyList<CoverAssignmentRequest> _requests,
		IReadOnlyList<CoverSlot> _candidates,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		List<CoverAssignmentResult> _results)
	{
		return BuildPreview(_requests, _candidates, _geometryVersion, _now, _previewTtlSeconds, _results, default);
	}

	public int BuildPreview(
		IReadOnlyList<CoverAssignmentRequest> _requests,
		IReadOnlyList<CoverSlot> _candidates,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		List<CoverAssignmentResult> _results,
		Vector3 _activeNormal)
	{
		ReleasePreview();
		_results.Clear();
		m_UsedPositions.Clear();
		if (_requests == null || _requests.Count == 0)
			return 0;

		int targetZoneId = 0;
		ProtectionZoneType targetZoneType = ProtectionZoneType.Wall;
		Vector3 activeNormal = _activeNormal;
		if (_candidates != null)
		{
			for (int i = 0; i < _candidates.Count; i++)
			{
				CoverSlot candidate = _candidates[i];
				if (candidate.IsFallback)
					continue;
				targetZoneId = candidate.ZoneId;
				targetZoneType = candidate.ZoneType;
				if (activeNormal.sqrMagnitude < 0.0001f)
				{
					activeNormal = -candidate.Facing;
					activeNormal.y = 0f;
				}

				break;
			}
		}

		if (activeNormal.sqrMagnitude < 0.0001f)
			activeNormal = Vector3.forward;
		else
			activeNormal.Normalize();

		int assigned = 0;
		m_UsedFallbackIds.Clear();
		for (int r = 0; r < _requests.Count; r++)
		{
			CoverAssignmentRequest request = _requests[r];
			_results.Add(new CoverAssignmentResult
			{
				UnitId = request.UnitId,
				ProfileSignature = request.ProfileSignature
			});
		}

		for (int r = 0; r < _requests.Count; r++)
		{
			CoverAssignmentRequest request = _requests[r];
			float clickLength = ResolveClickLength(request);
			CoverSlot selected = default;
			bool hasSlot = false;
			bool isFallback = false;
			int bestIndex = FindFirstEligibleFreeCandidate(request, _candidates, clickLength, _geometryVersion);
			if (bestIndex >= 0)
			{
				selected = _candidates[bestIndex];
				hasSlot = m_Registry.TryPreview(selected.SlotId, request.UnitId, _geometryVersion, _now, _previewTtlSeconds);
				if (hasSlot)
				{
					m_PreviewSlotIds.Add(selected.SlotId);
					m_PreviewOwners.Add(request.UnitId);
					m_PreviewGeometryVersion = _geometryVersion;
					m_UsedPositions.Add(selected.Peek.Position);
				}
			}

			if (!hasSlot && targetZoneId != 0 && m_Slots != null)
			{
				FindNearestCandidateAnchor(_candidates, request.EndPoint, activeNormal, out Vector3 coverReference);
				hasSlot = TryTakeClickFallback(
					request, targetZoneId, targetZoneType, activeNormal, coverReference, clickLength, _geometryVersion,
					_now, _previewTtlSeconds, out selected, out isFallback);
			}

			if (!hasSlot)
				continue;
			_results[r] = new CoverAssignmentResult
			{
				UnitId = request.UnitId,
				ProfileSignature = request.ProfileSignature,
				SlotId = selected.SlotId,
				ZoneId = selected.ZoneId,
				IsFallback = isFallback,
				IsOrdinaryPoint = false,
				HasSlot = true,
				FromCache = false,
				Slot = selected
			};
			assigned++;
		}

		if (targetZoneId != 0)
		{
			for (int r = 0; r < _requests.Count; r++)
			{
				CoverAssignmentResult pending = _results[r];
				if (pending.HasSlot)
					continue;
				CoverAssignmentRequest request = _requests[r];
				FindNearestCandidateAnchor(_candidates, request.EndPoint, activeNormal, out Vector3 coverReference);
				if (!TryTakeOrdinaryPoint(request, activeNormal, coverReference, out CoverSlot ordinary))
					continue;
				_results[r] = new CoverAssignmentResult
				{
					UnitId = request.UnitId,
					ProfileSignature = request.ProfileSignature,
					SlotId = 0,
					ZoneId = 0,
					IsFallback = false,
					IsOrdinaryPoint = true,
					HasSlot = true,
					FromCache = false,
					Slot = ordinary
				};
				assigned++;
			}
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
			if (result.IsOrdinaryPoint)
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
		m_PathCache.Clear();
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
		m_PathCache.Clear();
		m_Registry.Reset();
	}
	#endregion

	#region Private Methods
	private int FindFirstEligibleFreeCandidate(
		CoverAssignmentRequest _request,
		IReadOnlyList<CoverSlot> _candidates,
		float _clickLength,
		int _geometryVersion)
	{
		if (_candidates == null || _candidates.Count == 0)
			return -1;
		for (int i = 0; i < _candidates.Count; i++)
		{
			CoverSlot candidate = _candidates[i];
			if (candidate.IsFallback)
				continue;
			CoverSlotState state = m_Registry.GetState(candidate.SlotId, 0f);
			if (state != CoverSlotState.Free)
				continue;
			if (!IsPathEligible(_request, candidate.SlotId, candidate.Peek.Position, _clickLength, _geometryVersion))
				continue;
			return i;
		}

		return -1;
	}

	private float ResolveClickLength(CoverAssignmentRequest _request)
	{
		if (m_PathProbe.TryGetLength(_request.StartPoint, _request.EndPoint, out float pathLength))
			return pathLength;
		return PlanarDistance(_request.StartPoint, _request.EndPoint);
	}

	private bool IsPathEligible(
		CoverAssignmentRequest _request,
		int _slotId,
		Vector3 _targetPosition,
		float _clickLength,
		int _geometryVersion)
	{
		float pathLength;
		if (_slotId > 0)
		{
			var key = new PathCacheKey
			{
				UnitId = _request.UnitId,
				SlotId = _slotId,
				GeometryVersion = _geometryVersion,
				StartX = Mathf.RoundToInt(_request.StartPoint.x * 10f),
				StartZ = Mathf.RoundToInt(_request.StartPoint.z * 10f)
			};
			if (!m_PathCache.TryGetValue(key, out pathLength))
			{
				if (!m_PathProbe.TryGetLength(_request.StartPoint, _targetPosition, out pathLength))
					return false;
				if (m_PathCache.Count > 4096)
					m_PathCache.Clear();
				m_PathCache[key] = pathLength;
			}
		}
		else if (!m_PathProbe.TryGetLength(_request.StartPoint, _targetPosition, out pathLength))
		{
			return false;
		}

		float direct = PlanarDistance(_request.StartPoint, _targetPosition);
		float maxUnitPath = CoverSlotSpec.HoverRadius * CoverSlotSpec.UnitDistanceRadiusFactor;
		if (pathLength > maxUnitPath + 0.001f)
			return false;
		if (pathLength - direct > CoverSlotSpec.PathExtraDetourAllowance + 0.001f)
			return false;
		if (pathLength > _clickLength + CoverSlotSpec.PathClickAllowance + 0.001f)
			return false;
		return true;
	}

	private static void FindNearestCandidateAnchor(
		IReadOnlyList<CoverSlot> _candidates,
		Vector3 _click,
		Vector3 _activeNormal,
		out Vector3 _anchor)
	{
		_anchor = Flatten(_click - Flatten(_activeNormal).normalized * CoverSlotSpec.Standoff);
		if (_candidates == null)
			return;
		float best = float.MaxValue;
		for (int i = 0; i < _candidates.Count; i++)
		{
			CoverSlot candidate = _candidates[i];
			if (candidate.IsFallback)
				continue;
			float dx = candidate.Anchor.x - _click.x;
			float dz = candidate.Anchor.z - _click.z;
			float distance = dx * dx + dz * dz;
			if (distance >= best)
				continue;
			best = distance;
			_anchor = Flatten(candidate.Anchor);
		}
	}

	private bool TryTakeClickFallback(
		CoverAssignmentRequest _request,
		int _zoneId,
		ProtectionZoneType _zoneType,
		Vector3 _activeNormal,
		Vector3 _coverReference,
		float _clickLength,
		int _geometryVersion,
		float _now,
		float _previewTtlSeconds,
		out CoverSlot _slot,
		out bool _isFallback)
	{
		_slot = default;
		_isFallback = false;
		if (_zoneId == 0 || CoverSlotSpec.FallbackStep <= 0.001f)
			return false;
		Vector3 click = Flatten(_request.EndPoint);
		Vector3 normal = Flatten(_activeNormal);
		if (normal.sqrMagnitude < 0.0001f)
			normal = Vector3.forward;
		else
			normal.Normalize();
		Vector3 toCover = Flatten(_coverReference - click);
		if (toCover.sqrMagnitude < 0.0001f)
			toCover = -normal;
		else
			toCover.Normalize();
		Vector3 lateral = Vector3.Cross(Vector3.up, toCover);
		lateral.y = 0f;
		if (lateral.sqrMagnitude < 0.0001f)
			lateral = Vector3.right;
		else
			lateral.Normalize();
		ICoverSlotValidator validator = m_Slots != null ? m_Slots.Resolver.Validator : NullCoverSlotValidator.Instance;
		int maxSteps = Mathf.Max(0, Mathf.FloorToInt(CoverSlotSpec.HoverRadius / CoverSlotSpec.FallbackStep + 0.0001f));
		int count = 1 + maxSteps * 2;
		for (int k = 0; k < count; k++)
		{
			float offset;
			if (k == 0)
			{
				offset = 0f;
			}
			else
			{
				int step = (k + 1) / 2;
				offset = ((k & 1) == 1 ? 1f : -1f) * step * CoverSlotSpec.FallbackStep;
			}

			Vector3 candidate = click + lateral * offset;
			candidate.y = 0f;
			if (Vector3.Dot(Flatten(candidate - _coverReference), normal) < -0.05f)
				continue;
			if (!validator.TryValidate(candidate, out Vector3 snapped))
				continue;
			if (TooCloseToUsed(snapped))
				continue;
			int slotId = _zoneId * 1000 + 500 + k;
			if (m_UsedFallbackIds.Contains(slotId))
				continue;
			if (!IsPathEligible(_request, 0, snapped, _clickLength, _geometryVersion))
				continue;
			CoverSlot slot = CreatePointSlot(snapped, toCover, slotId, _zoneId, _zoneType, _geometryVersion, 500 + k, true);
			if (!m_Registry.TryPreview(slot.SlotId, _request.UnitId, _geometryVersion, _now, _previewTtlSeconds))
				continue;
			m_PreviewSlotIds.Add(slot.SlotId);
			m_PreviewOwners.Add(_request.UnitId);
			m_UsedFallbackIds.Add(slot.SlotId);
			m_UsedPositions.Add(snapped);
			_slot = slot;
			_isFallback = true;
			return true;
		}

		return false;
	}

	private bool TryTakeOrdinaryPoint(
		CoverAssignmentRequest _request,
		Vector3 _activeNormal,
		Vector3 _coverReference,
		out CoverSlot _slot)
	{
		_slot = default;
		Vector3 center = Flatten(_request.EndPoint);
		Vector3 normal = Flatten(_activeNormal);
		if (normal.sqrMagnitude < 0.0001f)
			normal = Vector3.forward;
		else
			normal.Normalize();
		Vector3 facing = Flatten(_coverReference - center);
		if (facing.sqrMagnitude < 0.0001f)
			facing = -normal;
		else
			facing.Normalize();
		ICoverSlotValidator validator = m_Slots != null ? m_Slots.Resolver.Validator : NullCoverSlotValidator.Instance;
		int maxRing = Mathf.Max(0, Mathf.FloorToInt(CoverSlotSpec.HoverRadius / CoverSlotSpec.OrdinaryPointStep + 0.0001f));
		for (int ring = 0; ring <= maxRing; ring++)
		{
			for (int dx = -ring; dx <= ring; dx++)
			{
				for (int dz = -ring; dz <= ring; dz++)
				{
					if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != ring)
						continue;
					Vector3 candidate = center + new Vector3(dx, 0f, dz) * CoverSlotSpec.OrdinaryPointStep;
					candidate.y = 0f;
					if (Vector3.Dot(Flatten(candidate - _coverReference), normal) < -0.05f)
						continue;
					if (!validator.TryValidate(candidate, out Vector3 snapped))
						continue;
					if (TooCloseToUsed(snapped))
						continue;
					_slot = CreatePointSlot(snapped, facing, 0, 0, ProtectionZoneType.Wall, 0, 0, false);
					m_UsedPositions.Add(snapped);
					return true;
				}
			}
		}

		return false;
	}

	private static CoverSlot CreatePointSlot(
		Vector3 _position,
		Vector3 _facing,
		int _slotId,
		int _zoneId,
		ProtectionZoneType _zoneType,
		int _geometryVersion,
		int _ordinal,
		bool _isFallback)
	{
		return new CoverSlot
		{
			SlotId = _slotId,
			ZoneId = _zoneId,
			ZoneType = _zoneType,
			GeometryVersion = _geometryVersion,
			Anchor = _position,
			Facing = _facing,
			ProtectionHeight = 0f,
			SlotOrdinal = _ordinal,
			IsFallback = _isFallback,
			Peek = new CoverPeekState
			{
				Position = _position,
				Stance = CoverStance.Standing,
				PoseId = CoverPoseIds.DirectStanding,
				Kind = CoverPeekKind.None,
				Direction = _facing,
				ObservationPoint = _position + Vector3.up * CoverSlotSpec.StandingEyeHeight,
				MuzzlePoint = _position + _facing * CoverSlotSpec.MuzzleForwardOffset +
				               Vector3.up * ArenaCoverSpec.StandAimingMuzzleHeight
			},
			Hide = new CoverHideState
			{
				Position = _position,
				Stance = CoverStance.Crouch,
				PoseId = CoverPoseIds.HideCrouch,
				HidePoseId = CoverPoseIds.HideCrouch,
				Direction = _facing,
				Exposure = CoverExposure.Exposed
			}
		};
	}

	private bool TooCloseToUsed(Vector3 _position)
	{
		float minSqr = CoverSlotSpec.OrdinaryPointStep * CoverSlotSpec.OrdinaryPointStep - 0.0001f;
		for (int i = 0; i < m_UsedPositions.Count; i++)
		{
			float dx = m_UsedPositions[i].x - _position.x;
			float dz = m_UsedPositions[i].z - _position.z;
			if (dx * dx + dz * dz < minSqr)
				return true;
		}

		return false;
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private static Vector3 Flatten(Vector3 _value)
	{
		_value.y = 0f;
		return _value;
	}
	#endregion
}
