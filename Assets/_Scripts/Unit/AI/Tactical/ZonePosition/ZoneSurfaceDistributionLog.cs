using UnityEngine;

/// <summary>
/// #13.2F.3 telemetry. Distribution does not Move or write occupancy.
/// </summary>
public static class ZoneSurfaceDistributionLog
{
	#region Public Methods
	public static string FormatUnit(ProtectionZone _zone, in ZoneSurfaceDistributionUnitResult _result)
	{
		string zoneId = _zone != null ? _zone.ZoneId.ToString() : "none";
		return "zone=" + zoneId +
		       " unit=" + _result.UnitId +
		       " attempt=" + _result.Attempt +
		       " preferredPosition=" + UnitActionLog.Vec(_result.PreferredPosition) +
		       " exclusions=" + _result.ExclusionCount +
		       " selectedPosition=" +
		       (_result.Granted ? UnitActionLog.Vec(_result.SelectedPosition) : "none") +
		       " reservation=" + (_result.Granted ? "1" : "0") +
		       " reason=" + _result.Reason;
	}

	public static string FormatSummary(in ZoneSurfaceDistributionResult _result)
	{
		return "zone=" + _result.ZoneId +
		       " units=" + _result.Units.Length +
		       " granted=" + _result.GrantedCount +
		       " denied=" + _result.DeniedCount +
		       " capacity=" + _result.CapacityUsed;
	}

	public static void Emit(Component _actor, ProtectionZone _zone, in ZoneSurfaceDistributionUnitResult _result)
	{
		string payload = FormatUnit(_zone, in _result);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.SurfaceDistribution, payload);
		if (_result.Granted)
			UnitDiagnosticCounters.AddZone("SurfaceDistributionGranted");
		else
			UnitDiagnosticCounters.AddZone("SurfaceDistributionDenied");
		if (_result.Reason == ZoneSurfaceDistributionReason.GrantedAlternative)
			UnitDiagnosticCounters.AddZone("SurfaceDistributionAlternative");
		if (_result.Reason == ZoneSurfaceDistributionReason.DeniedNoSpace)
			UnitDiagnosticCounters.AddZone("SurfaceDistributionNoSpace");
	}

	public static void EmitSummary(Component _actor, in ZoneSurfaceDistributionResult _result)
	{
		string payload = FormatSummary(in _result);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.SurfaceDistributionSummary, payload);
		UnitDiagnosticCounters.AddZone("SurfaceDistribution");
	}
	#endregion
}
