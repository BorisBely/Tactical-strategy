/// <summary>
/// #13.2D.3 test-only context matrix. Solve() does not call Format or emit a log.
/// </summary>
public static class ZonePositionContextMatrix
{
	#region Public Methods
	public static string Format(
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionUnitContext _unit,
		in ZonePositionResult _result)
	{
		string surface = _zone != null ? _zone.ZoneId.ToString() : "none";
		string threat = _threat.Compass.ToString();
		string position = _result.HasDesiredPosition
			? UnitActionLog.Vec(_result.DesiredPosition)
			: "none";
		string facing = _result.HasDesiredFacing
			? UnitActionLog.Vec(_result.DesiredFacing)
			: "none";
		return "SURFACE_CONTEXT_MATRIX" +
		       " surface=" + surface +
		       " threat=" + threat +
		       " unit=" + _unit.UnitId +
		       " status=" + _result.Status +
		       " position=" + position +
		       " facing=" + facing +
		       " exposure=" + _result.ExposureMode +
		       " reason=" + _result.Reason;
	}
	#endregion
}
