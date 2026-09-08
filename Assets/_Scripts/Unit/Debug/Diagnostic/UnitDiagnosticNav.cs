using UnityEngine;
using UnityEngine.AI;

/// <summary>NAV_STATE diagnostic. PathComplete + remaining inf is InvalidNavigationState, not arrival.</summary>
public enum DiagnosticNavArrivalState
{
	None = 0,
	Moving = 1,
	Reached = 2,
	NoPath = 3,
	InvalidNavigationState = 4
}

/// <summary>D-14NAV path pipeline. PathComplete does not mean Reached.</summary>
public enum DiagnosticNavPathState
{
	None = 0,
	PathComputed = 1,
	PathValid = 2,
	PathComplete = 3,
	ArrivalEligible = 4
}

/// <summary>Why PathComplete + remaining=inf is telemetry, not a silent success.</summary>
public enum DiagnosticNavInvalidCompletionReason
{
	None = 0,
	AgentStopped = 1,
	PathInvalid = 2,
	DestinationChanged = 3,
	NavMeshIssue = 4,
	PathPendingReset = 5,
	ArrivalNotEvaluated = 6,
	Unknown = 7
}

public struct DiagnosticNavSnapshot
{
	public string Unit;
	public string Destination;
	public string DestinationSource;
	public bool HasPath;
	public NavMeshPathStatus PathStatus;
	public bool PathComplete;
	public float Remaining;
	public bool RemainingFinite;
	public float Velocity;
	public DiagnosticNavArrivalState ArrivalState;
	public string FailureReason;
	public bool PathPending;
	public bool AgentStopped;
	public bool IsOnNavMesh;
	public bool DestinationChanged;
	public float DistanceToDestination;
	public bool HasDistanceToDestination;
	public Vector3 AgentPosition;
	public bool HasAgentPosition;
	public DiagnosticNavPathState PathState;
	public DiagnosticNavPathState PreviousPathState;
}

/// <summary>Observability for #14 remaining=inf. Does not change movement.</summary>
public static class UnitDiagnosticNav
{
	#region Public Methods
	public static DiagnosticNavArrivalState Classify(
		bool _hasPath,
		bool _pathComplete,
		bool _remainingFinite,
		bool _destinationReached)
	{
		if (_destinationReached && _remainingFinite)
			return DiagnosticNavArrivalState.Reached;
		if (_pathComplete && !_remainingFinite)
			return DiagnosticNavArrivalState.InvalidNavigationState;
		if (!_hasPath && !_remainingFinite)
			return DiagnosticNavArrivalState.NoPath;
		if (_pathComplete && _remainingFinite)
			return DiagnosticNavArrivalState.Moving;
		if (!_hasPath)
			return DiagnosticNavArrivalState.NoPath;
		return DiagnosticNavArrivalState.Moving;
	}

	public static DiagnosticNavPathState ClassifyPathState(
		bool _hasPath,
		bool _pathPending,
		NavMeshPathStatus _pathStatus,
		bool _pathComplete,
		bool _remainingFinite,
		bool _destinationChanged)
	{
		return TacticalNavCompletionMath.ClassifyPathState(
			_hasPath,
			_pathPending,
			_pathStatus,
			_pathComplete,
			_remainingFinite,
			_destinationChanged);
	}

	public static DiagnosticNavInvalidCompletionReason ClassifyInvalidCompletion(
		bool _pathComplete,
		bool _remainingFinite,
		bool _hasPath,
		bool _pathPending,
		NavMeshPathStatus _pathStatus,
		bool _isOnNavMesh,
		bool _agentStopped,
		bool _destinationChanged)
	{
		if (!_pathComplete || _remainingFinite)
			return DiagnosticNavInvalidCompletionReason.None;
		if (!_isOnNavMesh)
			return DiagnosticNavInvalidCompletionReason.NavMeshIssue;
		if (_pathPending || !_hasPath)
			return DiagnosticNavInvalidCompletionReason.PathPendingReset;
		if (_pathStatus != NavMeshPathStatus.PathComplete &&
		    _pathStatus != NavMeshPathStatus.PathPartial)
			return DiagnosticNavInvalidCompletionReason.PathInvalid;
		if (_destinationChanged)
			return DiagnosticNavInvalidCompletionReason.DestinationChanged;
		if (_agentStopped)
			return DiagnosticNavInvalidCompletionReason.AgentStopped;
		return DiagnosticNavInvalidCompletionReason.ArrivalNotEvaluated;
	}

	public static string Format(in DiagnosticNavSnapshot _snap)
	{
		string remaining = !_snap.RemainingFinite
			? "inf"
			: UnitActionLog.F1(_snap.Remaining);
		return "destination=" + (string.IsNullOrEmpty(_snap.Destination) ? "none" : _snap.Destination) +
		       " destinationSource=" + (string.IsNullOrEmpty(_snap.DestinationSource) ? "none" : _snap.DestinationSource) +
		       " hasPath=" + (_snap.HasPath ? "1" : "0") +
		       " pathStatus=" + _snap.PathStatus +
		       " pathComplete=" + (_snap.PathComplete ? "1" : "0") +
		       " remaining=" + remaining +
		       " remainingFinite=" + (_snap.RemainingFinite ? "1" : "0") +
		       " velocity=" + UnitActionLog.F1(_snap.Velocity) +
		       " arrivalState=" + _snap.ArrivalState +
		       " failureReason=" + (string.IsNullOrEmpty(_snap.FailureReason) ? "none" : _snap.FailureReason);
	}

	public static string FormatTransition(in DiagnosticNavSnapshot _snap)
	{
		string remaining = !_snap.RemainingFinite
			? "inf"
			: UnitActionLog.F1(_snap.Remaining);
		return "unit=" + OrNone(_snap.Unit) +
		       " destination=" + (string.IsNullOrEmpty(_snap.Destination) ? "none" : _snap.Destination) +
		       " source=" + (string.IsNullOrEmpty(_snap.DestinationSource) ? "none" : _snap.DestinationSource) +
		       " previousPathState=" + _snap.PreviousPathState +
		       " newPathState=" + _snap.PathState +
		       " hasPath=" + (_snap.HasPath ? "1" : "0") +
		       " pathStatus=" + _snap.PathStatus +
		       " pathComplete=" + (_snap.PathComplete ? "1" : "0") +
		       " remaining=" + remaining +
		       " remainingFinite=" + (_snap.RemainingFinite ? "1" : "0") +
		       " velocity=" + UnitActionLog.F1(_snap.Velocity) +
		       " distanceToDestination=" + FormatDist(_snap.HasDistanceToDestination, _snap.DistanceToDestination) +
		       " arrivalState=" + _snap.ArrivalState +
		       " reason=" + (string.IsNullOrEmpty(_snap.FailureReason) ? "none" : _snap.FailureReason);
	}

	public static string FormatInvalidCompletion(in DiagnosticNavSnapshot _snap, DiagnosticNavInvalidCompletionReason _reason)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " destination=" + (string.IsNullOrEmpty(_snap.Destination) ? "none" : _snap.Destination) +
		       " pathStatus=" + _snap.PathStatus +
		       " hasPath=" + (_snap.HasPath ? "1" : "0") +
		       " pathComplete=" + (_snap.PathComplete ? "1" : "0") +
		       " remainingFinite=" + (_snap.RemainingFinite ? "1" : "0") +
		       " agentPosition=" + (_snap.HasAgentPosition ? UnitActionLog.Vec(_snap.AgentPosition) : "none") +
		       " reason=" + _reason;
	}

	public static void EmitIfChanged(Component _actor, in DiagnosticNavSnapshot _snap)
	{
		DiagnosticNavSnapshot snap = _snap;
		snap.PathState = ClassifyPathState(
			snap.HasPath,
			snap.PathPending,
			snap.PathStatus,
			snap.PathComplete,
			snap.RemainingFinite,
			snap.DestinationChanged);
		if (snap.ArrivalState == DiagnosticNavArrivalState.Reached &&
		    (!snap.RemainingFinite || snap.DestinationChanged))
			snap.ArrivalState = Classify(
				snap.HasPath,
				snap.PathComplete,
				snap.RemainingFinite,
				false);

		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null)
		{
			snap.PreviousPathState = trace.LastNavPathState;
			if (string.IsNullOrEmpty(snap.Unit))
				snap.Unit = UnitActionLog.Slot(_actor);
		}

		DiagnosticNavPathState previousPath = snap.PreviousPathState;
		DiagnosticNavArrivalState previousArrival = trace != null
			? trace.LastNavArrivalState
			: DiagnosticNavArrivalState.None;

		string key = Format(in snap);
		if (trace == null || trace.NoteNavKey(key))
		{
			UnitDiagnosticLog.Write(_actor, UnitActionLog.NavState, key);
			UnitDiagnosticLog.Write(_actor, UnitActionLog.NavStateChange, key);
			if (!snap.RemainingFinite)
			{
				UnitDiagnosticCounters.AddNav("remainingInf");
				if (snap.PathComplete)
					UnitDiagnosticCounters.AddNav("RemainingUnknown");
			}
			if (snap.ArrivalState == DiagnosticNavArrivalState.InvalidNavigationState &&
			    previousArrival != DiagnosticNavArrivalState.InvalidNavigationState)
				UnitDiagnosticCounters.AddNav("invalidNavigationState");
			if (snap.ArrivalState == DiagnosticNavArrivalState.NoPath &&
			    previousArrival != DiagnosticNavArrivalState.NoPath)
				UnitDiagnosticCounters.AddNav("NoPath");
		}

		if (snap.PathState == DiagnosticNavPathState.PathComplete &&
		    previousPath != DiagnosticNavPathState.PathComplete &&
		    previousPath != DiagnosticNavPathState.ArrivalEligible)
		{
			UnitDiagnosticCounters.AddNav("PathComplete");
			UnitDiagnosticCounters.AddMovement("PathComplete");
		}

		if (snap.PathState == DiagnosticNavPathState.ArrivalEligible &&
		    previousPath != DiagnosticNavPathState.ArrivalEligible)
		{
			UnitDiagnosticCounters.AddNav("ArrivalEligible");
			if (previousPath != DiagnosticNavPathState.PathComplete)
			{
				UnitDiagnosticCounters.AddNav("PathComplete");
				UnitDiagnosticCounters.AddMovement("PathComplete");
			}
		}

		if (snap.ArrivalState == DiagnosticNavArrivalState.Reached &&
		    previousArrival != DiagnosticNavArrivalState.Reached)
		{
			if (trace == null || !trace.AcquireReachedCounted)
			{
				UnitDiagnosticCounters.AddNav("Reached");
				UnitDiagnosticCounters.AddMovement("Reached");
				if (trace != null)
					trace.NoteNavReached();
			}
		}

		string transitionKey = previousPath + "|" + snap.PathState + "|" +
		                       snap.ArrivalState + "|" +
		                       (snap.RemainingFinite ? "1" : "0") + "|" +
		                       (snap.PathComplete ? "1" : "0") + "|" +
		                       (snap.Destination ?? string.Empty);
		if (trace == null || trace.NoteNavTransitionKey(transitionKey))
		{
			if (snap.PathState != previousPath ||
			    snap.DestinationChanged ||
			    TacticalNavCompletionMath.IsInvalidCompletion(snap.PathComplete, snap.RemainingFinite))
			{
				UnitDiagnosticLog.Write(_actor, UnitActionLog.NavTransition, FormatTransition(in snap));
			}
		}

		if (trace != null)
		{
			trace.NoteNavPathState(snap.PathState);
			trace.NoteNavArrivalState(snap.ArrivalState);
		}

		if (TacticalNavCompletionMath.IsInvalidCompletion(snap.PathComplete, snap.RemainingFinite))
		{
			DiagnosticNavInvalidCompletionReason invalid = ClassifyInvalidCompletion(
				snap.PathComplete,
				snap.RemainingFinite,
				snap.HasPath,
				snap.PathPending,
				snap.PathStatus,
				snap.IsOnNavMesh,
				snap.AgentStopped,
				snap.DestinationChanged);
			if (invalid == DiagnosticNavInvalidCompletionReason.Unknown)
				invalid = DiagnosticNavInvalidCompletionReason.ArrivalNotEvaluated;
			string invalidKey = (snap.Destination ?? string.Empty) + "|" + invalid;
			if (trace == null || trace.NoteNavInvalidCompletionKey(invalidKey))
			{
				UnitDiagnosticLog.Write(
					_actor,
					UnitActionLog.NavInvalidCompletion,
					FormatInvalidCompletion(in snap, invalid));
				UnitDiagnosticCounters.AddNav("PathCompleteInf");
				UnitDiagnosticCounters.AddNav("InvalidCompletion");
			}
		}
	}
	#endregion

	#region Private Methods
	private static string OrNone(string _value)
	{
		return string.IsNullOrEmpty(_value) ? "none" : _value;
	}

	private static string FormatDist(bool _has, float _value)
	{
		if (!_has || float.IsNaN(_value) || float.IsInfinity(_value) || _value < 0f)
			return "none";
		return UnitActionLog.F2(_value);
	}
	#endregion
}
