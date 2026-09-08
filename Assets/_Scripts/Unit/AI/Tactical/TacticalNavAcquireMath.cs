using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// R-14NAV.2 acquire situation sampled before Stop / path reset.
/// </summary>
public struct TacticalNavAcquireSituation
{
	public int DestinationVersion;
	public int CurrentDestinationVersion;
	public float PlanarDistance;
	public float Remaining;
	public bool RemainingFinite;
	public Vector3 Destination;
	public DiagnosticDestinationSource Source;
	public bool HasPath;
	public bool PathPending;
	public NavMeshPathStatus PathStatus;
	public bool PathComplete;
}

/// <summary>
/// R-14NAV.2. Acquire is planar ≤ 0.60 + finite remaining + current destination version.
/// Does not change 0.60, stuck 0.05, PathComplete, or occupancy.
/// </summary>
public static class TacticalNavAcquireMath
{
	#region Public Methods
	public static bool IsAcquire(in TacticalNavAcquireSituation _situation)
	{
		if (_situation.CurrentDestinationVersion <= 0)
			return false;
		if (_situation.DestinationVersion != _situation.CurrentDestinationVersion)
			return false;
		if (!_situation.RemainingFinite)
			return false;
		if (float.IsPositiveInfinity(_situation.Remaining) || float.IsNaN(_situation.Remaining))
			return false;
		return _situation.PlanarDistance <= TacticalArrivalMath.DefaultAcquireToleranceMeters;
	}

	public static void ReadAgent(
		NavMeshAgent _agent,
		out bool _hasPath,
		out bool _pathPending,
		out NavMeshPathStatus _pathStatus,
		out bool _pathComplete,
		out float _remaining,
		out bool _remainingFinite)
	{
		_hasPath = false;
		_pathPending = false;
		_pathStatus = NavMeshPathStatus.PathInvalid;
		_pathComplete = false;
		_remaining = float.PositiveInfinity;
		_remainingFinite = false;
		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return;

		_pathPending = _agent.pathPending;
		_hasPath = _agent.hasPath || _pathPending;
		_pathStatus = _agent.pathStatus;
		_pathComplete = _agent.hasPath && !_pathPending &&
		                _pathStatus == NavMeshPathStatus.PathComplete;
		if (!_hasPath)
			return;

		_remaining = _agent.remainingDistance;
		_remainingFinite = !float.IsPositiveInfinity(_remaining) && !float.IsNaN(_remaining);
	}

	public static DiagnosticDestinationSource SourceFor(UnitNavigationReason _reason)
	{
		return _reason == UnitNavigationReason.Search
			? DiagnosticDestinationSource.SearchEvidence
			: DiagnosticDestinationSource.MissionPoint;
	}
	#endregion
}
