using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hover/demo planner (revision 4): plans all covers in the dynamic radius around the cursor
/// for the selected units. Event-driven with a same-point cache; no Update.
/// </summary>
public sealed class CoverHoverPreview
{
	#region Private Fields
	private readonly CoverSlotService m_Slots;
	private readonly CoverAssignmentService m_Assignments;
	private readonly List<CoverAssignmentResult> m_Results = new List<CoverAssignmentResult>(16);
	private Vector3 m_LastPoint;
	private Vector3 m_LastApproach;
	private int m_LastSelectionHash;
	private int m_LastGeometryVersion;
	private int m_LastExplicitZoneId;
	private Vector3 m_LastExplicitDirection;
	private float m_LastRadius;
	private bool m_HasCache;
	private int m_PreviewSessionToken;
	private int m_QueryCount;
	private int m_CacheHitCount;
	private int m_EvaluationCount;
	#endregion

	#region Public Properties
	public CoverSlotService Slots => m_Slots;
	public CoverAssignmentService Assignments => m_Assignments;
	public IReadOnlyList<CoverAssignmentResult> Results => m_Results;
	public int ResultCount => m_Results.Count;
	public int CandidateCount => m_Assignments != null ? m_Assignments.CandidateCount : 0;
	public int QueryCount => m_QueryCount;
	public int CacheHitCount => m_CacheHitCount;
	public int EvaluationCount => m_EvaluationCount;
	#endregion

	#region Public Constructors
	public CoverHoverPreview(CoverSlotService _slots, CoverAssignmentService _assignments)
	{
		m_Slots = _slots;
		m_Assignments = _assignments;
	}
	#endregion

	#region Public Methods
	public void Clear()
	{
		if (m_Assignments != null)
			m_Assignments.ReleasePreview(m_PreviewSessionToken);
		m_PreviewSessionToken = 0;
		m_Results.Clear();
		m_HasCache = false;
		m_LastExplicitZoneId = 0;
		m_LastExplicitDirection = Vector3.zero;
	}

	public bool Evaluate(
		Vector3 _cursorPoint,
		IReadOnlyList<CoverAssignmentRequest> _requests,
		int _selectionHash,
		float _now,
		out bool _updated,
		Vector3 _viewPoint = default,
		bool _hasHint = false,
		Vector3 _hintPoint = default,
		Vector3 _hintNormal = default,
		Component _hitSource = null)
	{
		_updated = false;
		if (m_Slots == null || m_Assignments == null)
			return false;
		int geometryVersion = m_Slots.GeometryVersion;
		int unitCount = _requests != null ? _requests.Count : 0;
		float radius = CoverSystemSettings.ClickSearchRadius(unitCount);
		Vector3 approach = AverageStartPoint(_requests, _cursorPoint);
		Vector3 fallbackApproach = NearestStartPoint(_requests, _cursorPoint);
		CoverPlanIntent intent = default;
		if (_hasHint)
			m_Slots.TryResolveOpeningIntent(_hintPoint, _hintNormal, _hitSource, out intent);
		if (m_HasCache &&
		    m_LastSelectionHash == _selectionHash &&
		    m_LastGeometryVersion == geometryVersion &&
		    m_LastRadius == radius &&
		    m_LastExplicitZoneId == intent.ExplicitZoneId &&
		    PlanarSqr(intent.ExplicitApproachDirection, m_LastExplicitDirection) <= 0.01f &&
		    m_PreviewSessionToken == m_Assignments.PreviewSessionToken &&
		    PlanarSqr(_cursorPoint, m_LastPoint) <= 0.0001f &&
		    PlanarSqr(approach, m_LastApproach) <= 0.01f)
		{
			m_CacheHitCount++;
			if (m_Assignments.PreviewCount > 0)
				m_Assignments.RefreshPreview(_now, CoverSlotSpec.PreviewTtlSeconds);
			return HasAnySlot();
		}

		m_EvaluationCount++;
		m_QueryCount++;
		m_HasCache = true;
		m_LastSelectionHash = _selectionHash;
		m_LastGeometryVersion = geometryVersion;
		m_LastRadius = radius;
		m_LastPoint = _cursorPoint;
		m_LastApproach = approach;
		m_LastExplicitZoneId = intent.ExplicitZoneId;
		m_LastExplicitDirection = intent.ExplicitApproachDirection;
		if (_requests == null || _requests.Count == 0)
		{
			m_Assignments.ReleasePreview(m_PreviewSessionToken);
			m_PreviewSessionToken = 0;
			m_Results.Clear();
			_updated = true;
			return false;
		}

		m_Assignments.BuildOrderPlan(
			_requests,
			_cursorPoint,
			radius,
			approach,
			geometryVersion,
			_now,
			CoverSlotSpec.PreviewTtlSeconds,
			m_Results,
			intent,
			fallbackApproach);
		m_PreviewSessionToken = m_Assignments.PreviewSessionToken;
		if (!HasAnySlot())
			m_Results.Clear();
		_updated = true;
		return HasAnySlot();
	}

	private bool HasAnySlot()
	{
		for (int i = 0; i < m_Results.Count; i++)
		{
			if (m_Results[i].HasSlot)
				return true;
		}

		return false;
	}
	#endregion

	#region Private Methods
	private static Vector3 NearestStartPoint(IReadOnlyList<CoverAssignmentRequest> _requests, Vector3 _fallback)
	{
		if (_requests == null || _requests.Count == 0)
			return _fallback;
		Vector3 best = _requests[0].StartPoint;
		float bestSqr = PlanarSqr(best, _fallback);
		for (int i = 1; i < _requests.Count; i++)
		{
			float sqr = PlanarSqr(_requests[i].StartPoint, _fallback);
			if (sqr < bestSqr)
			{
				bestSqr = sqr;
				best = _requests[i].StartPoint;
			}
		}

		return best;
	}

	private static Vector3 AverageStartPoint(IReadOnlyList<CoverAssignmentRequest> _requests, Vector3 _fallback)
	{
		if (_requests == null || _requests.Count == 0)
			return _fallback;
		Vector3 sum = Vector3.zero;
		int count = 0;
		for (int i = 0; i < _requests.Count; i++)
		{
			sum += _requests[i].StartPoint;
			count++;
		}

		return count > 0 ? sum / count : _fallback;
	}

	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
	#endregion
}
