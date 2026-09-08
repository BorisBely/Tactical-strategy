using UnityEngine;

/// <summary>
/// #13.2F.5 telemetry. Failure and fallback are separate records.
/// </summary>
public static class ZoneTacticalFailureLog
{
	#region Public Methods
	public static string FormatFailure(string _unit, in ZoneTacticalExecutionResult _result)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " zone=" + _result.ZoneId +
		       " stage=" + _result.Status +
		       " reason=" + _result.FailureReason +
		       " requestKind=" + _result.RequestKind +
		       " fallbackPolicy=" + _result.FallbackPolicy +
		       " fallbackAllowed=" + Flag(_result.FallbackAllowed) +
		       " fallbackUsed=" + Flag(_result.FallbackUsed) +
		       " fallbackDenied=" + Flag(_result.FallbackDenied) +
		       " reservation=" + _result.ReservationId +
		       " desiredPosition=" + UnitActionLog.Vec(_result.DesiredPosition) +
		       " destination=" + UnitActionLog.Vec(_result.Destination) +
		       " reached=" + Flag(_result.Reached) +
		       " acquired=" + Flag(_result.Acquired) +
		       " occupied=" + Flag(_result.Occupied) +
		       " c0=" + _result.C0Kind;
	}

	public static string FormatFallback(string _unit, in ZoneTacticalExecutionResult _result)
	{
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " from=" + _result.FailureReason +
		       " to=" + _result.FallbackPolicy +
		       " reason=" + (_result.FallbackDenied ? "Denied" : _result.FallbackUsed ? "Used" : "None");
	}

	public static void Emit(Component _actor, in ZoneTacticalExecutionResult _result)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		if (_result.IsFailed)
		{
			UnitDiagnosticLog.Write(
				_actor, UnitActionLog.ZoneTacticalFailure, FormatFailure(unit, in _result));
			LegacyBoundaryGuard.NoteZoneFailure(_actor, _result.FailureReason.ToString());
		}

		if (_result.FallbackRequested || _result.FallbackUsed || _result.FallbackDenied)
		{
			UnitDiagnosticLog.Write(
				_actor, UnitActionLog.ZoneTacticalFallback, FormatFallback(unit, in _result));
		}
	}

	public static ZoneTacticalExecutionResult Evaluate(
		ZonePositionLifecycle _life,
		ZoneTacticalFallbackPolicy _policy,
		ZoneTacticalRequestKind _kind,
		Vector3 _missionDestination,
		Component _actor)
	{
		ZoneTacticalExecutionResult result =
			ZoneTacticalFailure.FromLifecycle(_life, _policy, _kind, _missionDestination);
		Emit(_actor, in result);
		return result;
	}
	#endregion

	#region Private Methods
	private static string Flag(bool _value)
	{
		return _value ? "1" : "0";
	}
	#endregion
}
