/// <summary>
/// D-01 arrival failure classifier. Does not change #14 acquire math.
/// Unknown is forbidden once a mapped nav/arrival/life input exists.
/// </summary>
public static class UnitDiagnosticArrivalFailure
{
	#region Public Methods
	public static DiagnosticArrivalFailureReason Classify(
		in DiagnosticNavSnapshot _nav,
		TacticalArrivalResult _arrival,
		TacticalArrivalFailureReason _arrivalReason,
		bool _lifeAllowsMovement,
		bool _destinationChanged,
		bool _targetChanged,
		bool _commandChanged)
	{
		if (!_lifeAllowsMovement)
			return DiagnosticArrivalFailureReason.LifeGate;

		if (_arrivalReason != TacticalArrivalFailureReason.None)
			return MapArrivalReason(_arrivalReason);

		if (_arrival == TacticalArrivalResult.OutOfTolerance)
			return DiagnosticArrivalFailureReason.DistanceTooLarge;
		if (_arrival == TacticalArrivalResult.Occupied)
			return DiagnosticArrivalFailureReason.CoverInvalid;
		if (_arrival == TacticalArrivalResult.Invalid || _arrival == TacticalArrivalResult.Rejected)
			return DiagnosticArrivalFailureReason.CoverInvalid;
		if (_arrival == TacticalArrivalResult.Reevaluate)
			return DiagnosticArrivalFailureReason.CoverInvalid;

		if (_commandChanged)
			return DiagnosticArrivalFailureReason.CommandChanged;
		if (_targetChanged)
			return DiagnosticArrivalFailureReason.TargetChanged;
		if (_destinationChanged)
			return DiagnosticArrivalFailureReason.DestinationChanged;

		if (_nav.ArrivalState == DiagnosticNavArrivalState.InvalidNavigationState ||
		    (_nav.PathComplete && !_nav.RemainingFinite))
			return DiagnosticArrivalFailureReason.RemainingInf;
		if (_nav.ArrivalState == DiagnosticNavArrivalState.NoPath || !_nav.HasPath)
			return DiagnosticArrivalFailureReason.NoPath;
		if (_nav.PathStatus == UnityEngine.AI.NavMeshPathStatus.PathInvalid)
			return DiagnosticArrivalFailureReason.InvalidPath;
		if (_nav.ArrivalState == DiagnosticNavArrivalState.Moving && _nav.Velocity <= 0.05f &&
		    _nav.RemainingFinite && _nav.Remaining > 0.35f)
			return DiagnosticArrivalFailureReason.AgentStopped;

		if (_arrival == TacticalArrivalResult.Acquired ||
		    _arrival == TacticalArrivalResult.Traversed ||
		    _nav.ArrivalState == DiagnosticNavArrivalState.Reached)
			return DiagnosticArrivalFailureReason.None;

		if (_nav.ArrivalState == DiagnosticNavArrivalState.Moving)
			return DiagnosticArrivalFailureReason.None;

		return DiagnosticArrivalFailureReason.Unknown;
	}

	public static DiagnosticArrivalFailureReason MapArrivalReason(TacticalArrivalFailureReason _reason)
	{
		switch (_reason)
		{
			case TacticalArrivalFailureReason.None:
				return DiagnosticArrivalFailureReason.None;
			case TacticalArrivalFailureReason.OutOfTolerance:
				return DiagnosticArrivalFailureReason.DistanceTooLarge;
			case TacticalArrivalFailureReason.NavigationStopped:
				return DiagnosticArrivalFailureReason.AgentStopped;
			case TacticalArrivalFailureReason.PathInvalid:
				return DiagnosticArrivalFailureReason.InvalidPath;
			case TacticalArrivalFailureReason.ReservationLost:
			case TacticalArrivalFailureReason.NotReservedByUnit:
				return DiagnosticArrivalFailureReason.ReservationLost;
			case TacticalArrivalFailureReason.RouteStale:
				return DiagnosticArrivalFailureReason.DestinationChanged;
			case TacticalArrivalFailureReason.Occupied:
			case TacticalArrivalFailureReason.InvalidPosition:
			case TacticalArrivalFailureReason.CandidateMissing:
			case TacticalArrivalFailureReason.GeometryChanged:
				return DiagnosticArrivalFailureReason.CoverInvalid;
			default:
				return DiagnosticArrivalFailureReason.Unknown;
		}
	}

	public static string Format(
		DiagnosticArrivalFailureReason _reason,
		TacticalArrivalResult _arrival,
		TacticalArrivalFailureReason _arrivalReason,
		in DiagnosticNavSnapshot _nav)
	{
		return "reason=" + _reason +
		       " arrival=" + _arrival +
		       " arrivalReason=" + _arrivalReason +
		       " pathStatus=" + _nav.PathStatus +
		       " pathComplete=" + (_nav.PathComplete ? "1" : "0") +
		       " remainingFinite=" + (_nav.RemainingFinite ? "1" : "0") +
		       " remaining=" + (_nav.RemainingFinite ? UnitActionLog.F2(_nav.Remaining) : "inf") +
		       " arrivalState=" + _nav.ArrivalState;
	}

	public static void Emit(
		UnityEngine.Component _actor,
		DiagnosticArrivalFailureReason _reason,
		TacticalArrivalResult _arrival,
		TacticalArrivalFailureReason _arrivalReason,
		in DiagnosticNavSnapshot _nav)
	{
		if (_reason == DiagnosticArrivalFailureReason.None)
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.ArrivalFailure, Format(_reason, _arrival, _arrivalReason, in _nav));
		UnitDiagnosticCounters.AddArrival(_reason.ToString());
		if (_reason == DiagnosticArrivalFailureReason.Unknown)
			UnitDiagnosticCounters.AddArrival("Unknown");
	}
	#endregion
}
