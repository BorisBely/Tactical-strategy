using UnityEngine;

/// <summary>
/// #13.2D telemetry. Not the production DTO. Solve() does not call this.
/// </summary>
public static class ZonePositionSolveLog
{
	#region Public Methods
	public static string Format(
		string _unit,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionResult _result)
	{
		string zoneId = _zone != null ? _zone.ZoneId.ToString() : "none";
		string zoneType = _zone != null ? _zone.GeometryType.ToString() : "none";
		string desiredPosition = _result.HasDesiredPosition
			? UnitActionLog.Vec(_result.DesiredPosition)
			: "none";
		string desiredFacing = _result.HasDesiredFacing
			? UnitActionLog.Vec(_result.DesiredFacing)
			: "none";
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " zone=" + zoneId +
		       " zoneType=" + zoneType +
		       " threatDirection=" + UnitActionLog.Vec(_threat.Direction) +
		       " result=" + _result.Status +
		       " desiredPosition=" + desiredPosition +
		       " desiredFacing=" + desiredFacing +
		       " exposureMode=" + _result.ExposureMode +
		       " reason=" + _result.Reason +
		       " canObserveThrough=" + (_zone != null && (_zone.Capabilities & ProtectionCapabilities.CanObserveThrough) != 0 ? "1" : "0") +
		       " canFireThrough=" + (_zone != null && (_zone.Capabilities & ProtectionCapabilities.CanFireThrough) != 0 ? "1" : "0") +
		       " hasFrame=" + (_zone != null && _zone.HasFrame ? "1" : "0") +
		       " hasTransparentPane=" + (_zone != null && _zone.HasTransparentPane ? "1" : "0");
	}

	public static void Emit(
		Component _actor,
		ProtectionZone _zone,
		in ThreatDirectionKnowledge _threat,
		in ZonePositionResult _result)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.ZonePositionSolve,
			Format(unit, _zone, in _threat, in _result));
	}
	#endregion
}
