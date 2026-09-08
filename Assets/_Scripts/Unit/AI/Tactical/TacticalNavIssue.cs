using UnityEngine;
using UnityEngine.AI;

/// <summary>NAV-FIX.0 IssueNavOrder instrumentation. Observability only except coalesce policy in the driver.</summary>
public static class TacticalNavIssue
{
	#region Public Methods
	public static string Format(
		string _requestId,
		UnitNavigationReason _reason,
		Vector3 _oldDestination,
		bool _hasOld,
		Vector3 _newDestination,
		bool _destinationChanged,
		bool _pathPendingBefore,
		string _pathStatusBefore,
		string _remainingBefore,
		bool _resetCalled,
		NavIssueResult _result)
	{
		return "requestId=" + (string.IsNullOrEmpty(_requestId) ? "none" : _requestId) +
		       " reason=" + _reason +
		       " oldDestination=" + (_hasOld ? UnitActionLog.Vec(_oldDestination) : "none") +
		       " newDestination=" + UnitActionLog.Vec(_newDestination) +
		       " destinationChanged=" + (_destinationChanged ? "1" : "0") +
		       " pathPendingBefore=" + (_pathPendingBefore ? "1" : "0") +
		       " pathStatusBefore=" + (string.IsNullOrEmpty(_pathStatusBefore) ? "none" : _pathStatusBefore) +
		       " remainingBefore=" + (string.IsNullOrEmpty(_remainingBefore) ? "n/a" : _remainingBefore) +
		       " resetCalled=" + (_resetCalled ? "1" : "0") +
		       " result=" + _result;
	}

	public static void Emit(Component _actor, string _payload, NavIssueResult _result, bool _pendingReissue)
	{
		UnitDiagnosticCounters.AddNav("PathIssue");
		if (_result == NavIssueResult.Issued)
			UnitDiagnosticCounters.AddNav("PathIssued");
		if (_result == NavIssueResult.Coalesced)
			UnitDiagnosticCounters.AddNav("PathCoalesce");
		if (_pendingReissue)
			UnitDiagnosticCounters.AddNav("PendingReissue");
		if (!UnitActionLog.Enabled && !UnitDiagnosticLog.IsCapturing)
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.NavIssue, _payload);
	}

	public static void NoteReset()
	{
		UnitDiagnosticCounters.AddNav("PathReset");
		PerfDiagWork.NoteNavResetPath();
	}

	public static void NoteSetDestination()
	{
		UnitDiagnosticCounters.AddNav("PathSetDestination");
		PerfDiagWork.NoteNavSetDestination();
	}

	public static void NotePending()
	{
		UnitDiagnosticCounters.AddNav("PathPending");
	}

	public static void NoteRemainingUnknown()
	{
		UnitDiagnosticCounters.AddNav("RemainingUnknown");
	}

	public static void ReadAgentBefore(
		NavMeshAgent _agent,
		out bool _pathPending,
		out string _pathStatus,
		out string _remaining,
		out Vector3 _oldDest,
		out bool _hasOld)
	{
		_pathPending = false;
		_pathStatus = "none";
		_remaining = "n/a";
		_oldDest = default;
		_hasOld = false;
		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return;
		_pathPending = _agent.pathPending;
		_pathStatus = UnitActionLog.AgentPath(_agent);
		_hasOld = _agent.hasPath || _agent.pathPending;
		if (_hasOld)
			_oldDest = _agent.destination;
		if (_pathPending)
			_remaining = "solving";
		else if (_hasOld)
			_remaining = UnitActionLog.AgentRemaining(_agent);
	}
	#endregion
}
