using UnityEngine;

/// <summary>
/// #13.2E telemetry. Validate() does not call this.
/// </summary>
public static class ZoneExposureValidationLog
{
	#region Public Methods
	public static string Format(string _unit, in ZoneExposureValidationResult _result)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " zoneId=" + _result.ZoneId +
		       " expected=" + _result.Expected +
		       " actual=" + _result.Actual +
		       " desiredPosition=" + UnitActionLog.Vec(_result.DesiredPosition) +
		       " actualPosition=" + UnitActionLog.Vec(_result.ActualPosition) +
		       " desiredFacing=" + UnitActionLog.Vec(_result.DesiredFacing) +
		       " actualFacing=" + UnitActionLog.Vec(_result.ActualFacing) +
		       " threatDirection=" + UnitActionLog.Vec(_result.ThreatDirection) +
		       " geometryVersion=" + _result.GeometryVersion +
		       " reason=" + ZoneExposureValidation.FormatReason(_result.Reason) +
		       " positionError=" + _result.PositionErrorMeters.ToString("0.###") +
		       " facingError=" + _result.FacingErrorDegrees.ToString("0.#") +
		       " status=" + _result.Status;
	}

	public static void Emit(Component _actor, in ZoneExposureValidationResult _result)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload = Format(unit, in _result);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ExposureValidation, payload);
		if (_result.IsMatch)
			UnitDiagnosticCounters.AddZone("ExposureValidationMatch");
		else
		{
			UnitDiagnosticCounters.AddZone("ExposureValidationMismatch");
			UnitDiagnosticLog.Write(_actor, UnitActionLog.ExposureValidationMismatch, payload);
		}
	}
	#endregion
}
