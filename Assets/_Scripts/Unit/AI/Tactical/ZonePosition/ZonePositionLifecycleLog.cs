using UnityEngine;

/// <summary>
/// #13.2F.4 telemetry aggregate. One channel for the whole zone position lifecycle.
/// </summary>
public static class ZonePositionLifecycleLog
{
	#region Public Methods
	public static string Format(string _unit, in ZonePositionLifecycleSnapshot _snapshot)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " unitId=" + _snapshot.UnitId +
		       " zone=" + _snapshot.ZoneId +
		       " reservation=" + _snapshot.ReservationId +
		       " destinationVersion=" + _snapshot.DestinationVersion +
		       " geometryVersion=" + _snapshot.GeometryVersion +
		       " decisionId=" + _snapshot.DecisionId +
		       " desiredPosition=" + UnitActionLog.Vec(_snapshot.DesiredPosition) +
		       " destination=" + UnitActionLog.Vec(_snapshot.Destination) +
		       " reserved=" + Flag(_snapshot.Reserved) +
		       " approaching=" + Flag(_snapshot.Approaching) +
		       " reached=" + Flag(_snapshot.Reached) +
		       " acquired=" + Flag(_snapshot.Acquired) +
		       " occupied=" + Flag(_snapshot.Occupied) +
		       " state=" + _snapshot.State +
		       " failureReason=" + _snapshot.FailureReason +
		       " reservationReason=" + _snapshot.ReservationReason;
	}

	public static void Emit(Component _actor, in ZonePositionLifecycleSnapshot _snapshot)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload = Format(unit, in _snapshot);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ZonePositionLifecycle, payload);
	}
	#endregion

	#region Private Methods
	private static string Flag(bool _value)
	{
		return _value ? "1" : "0";
	}
	#endregion
}
