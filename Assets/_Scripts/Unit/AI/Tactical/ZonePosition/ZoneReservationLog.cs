using UnityEngine;

/// <summary>
/// #13.2F.2 telemetry. Board.TryGrant emits this. Does not Move or Adapt destination.
/// </summary>
public static class ZoneReservationLog
{
	#region Public Methods
	public static string Format(string _unit, in ZoneReservationResult _result)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " unitId=" + _result.UnitId +
		       " reservationId=" + _result.ReservationId +
		       " zoneId=" + _result.ZoneId +
		       " desiredPosition=" + UnitActionLog.Vec(_result.DesiredPosition) +
		       " footprintRadius=" + _result.Footprint.Radius.ToString("0.###") +
		       " geometryVersion=" + _result.GeometryVersion +
		       " destinationVersion=" + _result.DestinationVersion +
		       " granted=" + (_result.Granted ? "1" : "0") +
		       " reason=" + _result.Reason +
		       " phase=" + _result.Phase +
		       " sequence=" + _result.Sequence +
		       " occupied=0";
	}

	public static void Emit(Component _actor, in ZoneReservationResult _result)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload = Format(unit, in _result);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ZoneReservation, payload);
		if (_result.Granted)
			UnitDiagnosticCounters.AddZone("ZoneReservationGranted");
		else if (_result.Reason == ZoneReservationReason.DeniedOverlap ||
		         _result.Reason == ZoneReservationReason.DeniedInvalidRequest ||
		         _result.Reason == ZoneReservationReason.DeniedNoDesiredPosition ||
		         _result.Reason == ZoneReservationReason.DeniedNoSpace ||
		         _result.Reason == ZoneReservationReason.OccupancyRejected)
			UnitDiagnosticCounters.AddZone("ZoneReservationDenied");
		else if (_result.Reason == ZoneReservationReason.GeometryInvalid ||
		         _result.Reason == ZoneReservationReason.DestinationVersionChanged ||
		         _result.Reason == ZoneReservationReason.Timeout)
			UnitDiagnosticCounters.AddZone("ZoneReservationInvalidated");
		else if (_result.Phase == ZoneReservationPhase.Released)
			UnitDiagnosticCounters.AddZone("ZoneReservationReleased");
		else if (!_result.Granted)
			UnitDiagnosticCounters.AddZone("ZoneReservationDenied");
	}
	#endregion
}
