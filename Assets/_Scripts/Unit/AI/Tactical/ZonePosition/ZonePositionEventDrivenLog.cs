using UnityEngine;

/// <summary>
/// #13.2D.12 telemetry. Solver does not call this.
/// </summary>
public static class ZonePositionEventDrivenLog
{
	#region Public Methods
	public static string FormatRequest(in ZonePositionResolveRequest _request)
	{
		return "unit=" + _request.UnitId +
		       " zoneId=" + _request.ZoneId +
		       " geometryVersion=" + _request.GeometryVersion +
		       " reasons=" + ZonePositionInvalidation.FormatReasons(_request.Reasons) +
		       " coalescedCount=" + _request.CoalescedCount +
		       " previousSolveId=" + _request.PreviousSolveId;
	}

	public static string FormatSummary()
	{
		return "requests=" + ZonePositionSolveScheduler.RequestCount +
		       " coalescedRequests=" + ZonePositionSolveScheduler.CoalescedFlushCount +
		       " actualSolves=" + ZonePositionSolveScheduler.ActualSolveCount +
		       " skippedNoChange=" + ZonePositionSolveScheduler.SkippedNoChangeCount;
	}

	public static void EmitRequest(Component _actor, in ZonePositionResolveRequest _request)
	{
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.ZonePositionResolveRequest,
			FormatRequest(in _request));
	}

	public static void EmitSummary(Component _actor)
	{
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.ZonePositionSolveSummary,
			FormatSummary());
	}
	#endregion
}
