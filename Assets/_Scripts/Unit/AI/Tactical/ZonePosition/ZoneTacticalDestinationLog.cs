using UnityEngine;

/// <summary>
/// #13.2F.0 telemetry. Adapt() does not call this.
/// </summary>
public static class ZoneTacticalDestinationLog
{
	#region Public Methods
	public static string Format(string _unit, in ZoneTacticalDestination _destination)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " zoneId=" + _destination.ZoneId +
		       " desiredPosition=" + UnitActionLog.Vec(_destination.DesiredPosition) +
		       " destination=" + UnitActionLog.Vec(_destination.Destination) +
		       " destinationSource=" + _destination.Source +
		       " destinationVersion=" + _destination.DestinationVersion +
		       " geometryVersion=" + _destination.GeometryVersion +
		       " exposure=" + _destination.ExposureMode +
		       " status=" + _destination.Status +
		       " reject=" + _destination.RejectReason +
		       " arrival=none" +
		       " acquired=0" +
		       " occupied=0";
	}

	public static void Emit(Component _actor, in ZoneTacticalDestination _destination)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload = Format(unit, in _destination);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ZoneTacticalDestination, payload);
		if (_destination.IsReady)
			UnitDiagnosticCounters.AddZone("ZoneTacticalReady");
		else
			UnitDiagnosticCounters.AddZone("ZoneTacticalRejected");
	}
	#endregion
}
