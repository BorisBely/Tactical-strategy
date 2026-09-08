using UnityEngine;

/// <summary>
/// R-14NAV.2 atomic POSITION_ACQUIRE. Emits Reached before Stop. Does not occupy.
/// </summary>
public static class TacticalNavAcquire
{
	#region Public Methods
	public static bool TryConfirm(
		Component _actor,
		in TacticalNavAcquireSituation _situation,
		TacticalDestinationToken _token)
	{
		if (_token == null)
			return false;
		if (!TacticalNavAcquireMath.IsAcquire(in _situation))
			return false;
		if (!_token.ConfirmAcquire(_situation.CurrentDestinationVersion))
			return false;

		EmitAcquire(_actor, in _situation);
		return true;
	}

	public static void EmitReset(Component _actor, int _destinationVersion)
	{
		UnitDiagnosticLog.Write(
			_actor,
			UnitActionLog.NavReset,
			"reason=Reached destinationVersion=" + _destinationVersion);
	}

	public static string Format(in TacticalNavAcquireSituation _situation, string _unit)
	{
		DiagnosticNavPathState pathState = TacticalNavCompletionMath.ClassifyPathState(
			_situation.HasPath,
			_situation.PathPending,
			_situation.PathStatus,
			_situation.PathComplete,
			_situation.RemainingFinite,
			false);
		string remaining = !_situation.RemainingFinite
			? "inf"
			: UnitActionLog.F2(_situation.Remaining);
		return "unit=" + (string.IsNullOrEmpty(_unit) ? "none" : _unit) +
		       " destinationVersion=" + _situation.CurrentDestinationVersion +
		       " destination=" + UnitActionLog.Vec(_situation.Destination) +
		       " planarDistance=" + UnitActionLog.F2(_situation.PlanarDistance) +
		       " remaining=" + remaining +
		       " pathState=" + pathState +
		       " source=" + _situation.Source +
		       " result=Acquired";
	}
	#endregion

	#region Private Methods
	private static void EmitAcquire(Component _actor, in TacticalNavAcquireSituation _situation)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		string payload = Format(in _situation, unit);
		UnitDiagnosticLog.Write(_actor, UnitActionLog.PositionAcquire, payload);
		UnitDiagnosticCounters.AddNav("Reached");
		UnitDiagnosticCounters.AddMovement("Reached");
		UnitDiagnosticCounters.AddPosition("PositionAcquire");

		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null)
			trace.NoteAcquireReached();

		var state = new DiagnosticPositionStateSnapshot
		{
			Unit = unit,
			State = DiagnosticPositionState.Reached,
			Previous = trace != null ? trace.LastPositionState : DiagnosticPositionState.None,
			Source = _situation.Source,
			Destination = _situation.Destination,
			HasDestination = true,
			Distance = _situation.PlanarDistance,
			Cover = "C0"
		};
		UnitDiagnosticPositionConvergence.EmitPositionState(_actor, in state);
	}
	#endregion
}
