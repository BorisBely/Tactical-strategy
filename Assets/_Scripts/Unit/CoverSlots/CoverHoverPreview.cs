using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Hover planner for the cover demo (stage 2): local slot query near the cursor, preview
/// assignment for every selected unit and a same-point cache so a stationary cursor does no work.
/// </summary>
public sealed class CoverHoverPreview
{
	#region Private Fields
	private readonly CoverSlotService m_Slots;
	private readonly CoverAssignmentService m_Assignments;
	private readonly List<CoverSlot> m_Candidates = new List<CoverSlot>(32);
	private readonly List<CoverAssignmentResult> m_Results = new List<CoverAssignmentResult>(16);
	private Vector3 m_LastPoint;
	private int m_LastSelectionHash;
	private int m_LastGeometryVersion;
	private int m_LastTargetZoneId;
	private Vector3 m_LastTargetNormal;
	private bool m_HasTarget;
	private bool m_HasCache;
	private int m_QueryCount;
	private int m_CacheHitCount;
	private int m_EvaluationCount;
	#endregion

	#region Public Properties
	public CoverSlotService Slots => m_Slots;
	public CoverAssignmentService Assignments => m_Assignments;
	public IReadOnlyList<CoverAssignmentResult> Results => m_Results;
	public int ResultCount => m_Results.Count;
	public int CandidateCount => m_Candidates.Count;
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
			m_Assignments.ReleasePreview();
		m_Results.Clear();
		m_Candidates.Clear();
		m_HasCache = false;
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
		Vector3 _hintNormal = default)
	{
		_updated = false;
		if (m_Slots == null || m_Assignments == null)
			return false;
		int geometryVersion = m_Slots.GeometryVersion;
		if (m_HasCache &&
		    m_LastSelectionHash == _selectionHash &&
		    m_LastGeometryVersion == geometryVersion &&
		    PlanarSqr(_cursorPoint, m_LastPoint) <= 0.0001f)
		{
			m_CacheHitCount++;
			if (m_Assignments.PreviewCount > 0)
				m_Assignments.RefreshPreview(_now, CoverSlotSpec.PreviewTtlSeconds);
			return m_Results.Count > 0;
		}

		m_EvaluationCount++;
		m_QueryCount++;
		m_HasCache = true;
		m_LastSelectionHash = _selectionHash;
		m_LastGeometryVersion = geometryVersion;
		m_LastPoint = _cursorPoint;
		if (_requests == null || _requests.Count == 0)
		{
			m_Assignments.ReleasePreview();
			m_Results.Clear();
			_updated = true;
			return false;
		}

		Vector3 viewPoint = _viewPoint.sqrMagnitude > 0.0001f ? _viewPoint : _cursorPoint + Vector3.up * 10f;
		if (!m_Slots.TrySelectTargetZone(_cursorPoint, CoverSlotSpec.HoverRadius, viewPoint, _hasHint, _hintPoint, _hintNormal,
			    out CoverSlotTarget target))
		{
			m_HasTarget = false;
			m_Assignments.ReleasePreview();
			m_Results.Clear();
			_updated = true;
			return false;
		}

		if (!m_HasTarget || m_LastTargetZoneId != target.ZoneId ||
		    (m_LastTargetNormal - target.ActiveNormal).sqrMagnitude > 0.0001f)
		{
			m_HasTarget = true;
			m_LastTargetZoneId = target.ZoneId;
			m_LastTargetNormal = target.ActiveNormal;
			m_Assignments.ClearPathCache();
		}

		m_Candidates.Clear();
		m_Slots.QueryTargetSlots(target, _cursorPoint, m_Candidates);
		if (m_Candidates.Count == 0)
		{
			m_Assignments.ReleasePreview();
			m_Results.Clear();
			_updated = true;
			return false;
		}

		m_Assignments.BuildPreview(_requests, m_Candidates, geometryVersion, _now, CoverSlotSpec.PreviewTtlSeconds, m_Results,
			target.ActiveNormal);
		_updated = true;
		return m_Results.Count > 0;
	}
	#endregion

	#region Private Methods
	private static float PlanarSqr(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return dx * dx + dz * dz;
	}
	#endregion
}
