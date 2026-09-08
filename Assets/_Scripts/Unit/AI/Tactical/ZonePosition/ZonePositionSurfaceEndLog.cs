using UnityEngine;

/// <summary>
/// #13.2D.10 telemetry. Not the production DTO. Solve() does not call this.
/// </summary>
public static class ZonePositionSurfaceEndLog
{
	#region Public Methods
	public static string Format(
		ProtectionZone _zone,
		in SurfaceEndSuitability _end)
	{
		string surface = _zone != null ? _zone.ZoneId.ToString() : "none";
		return "surface=" + surface +
		       " side=" + _end.Side +
		       " position=" + UnitActionLog.Vec(_end.Position) +
		       " nav=" + Flag(_end.NavValid) +
		       " unitFit=" + Flag(_end.UnitFit) +
		       " clearance=" + Flag(_end.ClearanceValid) +
		       " threatFit=" + Flag(_end.ThreatFit) +
		       " valid=" + Flag(_end.Valid) +
		       " reason=" + _end.Reason;
	}

	public static void Emit(
		Component _actor,
		ProtectionZone _zone,
		in SurfaceEndSuitability _end)
	{
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.SurfaceEndEvaluation,
			Format(_zone, in _end));
	}
	#endregion

	#region Private Methods
	private static string Flag(bool _value)
	{
		return _value ? "1" : "0";
	}
	#endregion
}
