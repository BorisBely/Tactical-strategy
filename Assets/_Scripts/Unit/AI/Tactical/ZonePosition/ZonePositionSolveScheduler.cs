using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// #13.2D.12 coalescing scheduler. Event source → invalidation → one Solve(). Solver stays read-only.
/// </summary>
public sealed class ZonePositionSolveScheduler
{
	#region Nested
	private struct Pending
	{
		public ZonePositionResolveReason Reasons;
		public int CoalescedCount;
		public int PreviousSolveId;
		public int ZoneId;
		public int GeometryVersion;
	}
	#endregion

	#region Private Fields
	private readonly Dictionary<int, Pending> m_Pending = new Dictionary<int, Pending>(8);
	private int m_NextSolveId = 1;
	#endregion

	#region Public Properties
	public static int NotificationCount { get; private set; }

	public static int RequestCount { get; private set; }

	public static int CoalescedFlushCount { get; private set; }

	public static int ActualSolveCount { get; private set; }

	public static int SkippedNoChangeCount { get; private set; }

	public int PendingUnitCount => m_Pending.Count;
	#endregion

	#region Public Methods
	public static void ResetCounters()
	{
		NotificationCount = 0;
		RequestCount = 0;
		CoalescedFlushCount = 0;
		ActualSolveCount = 0;
		SkippedNoChangeCount = 0;
	}

	public void ClearPending()
	{
		m_Pending.Clear();
	}

	public ZonePositionChangeReport Observe(
		in ZonePositionAcceptedContext _accepted,
		in ZonePositionRuntimeContext _current)
	{
		NotificationCount++;
		ZonePositionChangeReport report = ZonePositionInvalidation.Evaluate(in _accepted, in _current);
		if (!report.ReSolveRequested)
		{
			SkippedNoChangeCount++;
			UnitDiagnosticCounters.AddZone("EventDrivenSkipped");
			return report;
		}

		RequestCount++;
		UnitDiagnosticCounters.AddZone("EventDrivenRequest");
		int unitId = _current.UnitId;
		Pending pending;
		if (m_Pending.TryGetValue(unitId, out pending))
		{
			pending.Reasons |= report.Reasons;
			pending.CoalescedCount++;
			pending.ZoneId = _current.Zone != null ? _current.Zone.ZoneId : 0;
			pending.GeometryVersion = _current.Zone != null ? _current.Zone.GeometryVersion : 0;
			m_Pending[unitId] = pending;
			return report;
		}

		pending = new Pending
		{
			Reasons = report.Reasons,
			CoalescedCount = 1,
			PreviousSolveId = _accepted.SolveId,
			ZoneId = _current.Zone != null ? _current.Zone.ZoneId : 0,
			GeometryVersion = _current.Zone != null ? _current.Zone.GeometryVersion : 0
		};
		m_Pending.Add(unitId, pending);
		return report;
	}

	public bool HasPending(int _unitId)
	{
		return m_Pending.ContainsKey(_unitId);
	}

	public bool TryDequeue(int _unitId, out ZonePositionResolveRequest _request)
	{
		Pending pending;
		if (!m_Pending.TryGetValue(_unitId, out pending))
		{
			_request = default;
			return false;
		}

		m_Pending.Remove(_unitId);
		CoalescedFlushCount++;
		UnitDiagnosticCounters.AddZone("EventDrivenCoalesced");
		_request = new ZonePositionResolveRequest(
			_unitId,
			pending.ZoneId,
			pending.GeometryVersion,
			pending.Reasons,
			pending.CoalescedCount,
			pending.PreviousSolveId);
		return true;
	}

	public ZonePositionResult ApplySolve(
		in ZonePositionRuntimeContext _current,
		in ZonePositionResolveRequest _request,
		Component _actor,
		out ZonePositionAcceptedContext _accepted)
	{
		ZonePositionResult result = ZonePositionSolver.Solve(
			_current.Zone,
			in _current.Threat,
			in _current.Unit,
			in _current.Nav);
		int solveId = m_NextSolveId++;
		ActualSolveCount++;
		UnitDiagnosticCounters.AddZone("EventDrivenSolve");
		_accepted = ZonePositionAcceptedContext.Capture(in _current, in result, solveId);
		if (_actor != null)
		{
			ZonePositionEventDrivenLog.EmitRequest(_actor, in _request);
			ZonePositionSolveLog.Emit(_actor, _current.Zone, in _current.Threat, in result);
		}

		return result;
	}

	public ZonePositionResult FlushSolve(
		in ZonePositionAcceptedContext _accepted,
		in ZonePositionRuntimeContext _current,
		Component _actor,
		out ZonePositionAcceptedContext _next)
	{
		Observe(in _accepted, in _current);
		ZonePositionResolveRequest request;
		if (!TryDequeue(_current.UnitId, out request))
		{
			_next = _accepted;
			return _accepted.Result;
		}

		return ApplySolve(in _current, in request, _actor, out _next);
	}
	#endregion
}

/// <summary>
/// One coalesced re-solve request. Not a Destination.
/// </summary>
public readonly struct ZonePositionResolveRequest
{
	#region Public Fields
	public readonly int UnitId;
	public readonly int ZoneId;
	public readonly int GeometryVersion;
	public readonly ZonePositionResolveReason Reasons;
	public readonly int CoalescedCount;
	public readonly int PreviousSolveId;
	#endregion

	#region Constructors
	public ZonePositionResolveRequest(
		int _unitId,
		int _zoneId,
		int _geometryVersion,
		ZonePositionResolveReason _reasons,
		int _coalescedCount,
		int _previousSolveId)
	{
		UnitId = _unitId;
		ZoneId = _zoneId;
		GeometryVersion = _geometryVersion;
		Reasons = _reasons;
		CoalescedCount = _coalescedCount;
		PreviousSolveId = _previousSolveId;
	}
	#endregion

	#region Public Properties
	public bool IsValid => Reasons != ZonePositionResolveReason.None && CoalescedCount > 0;
	#endregion
}
