using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// R-14NAV.1 path completion. Unity PathComplete is not Reached.
/// Does not change acquire tolerance (0.60) or stuck remaining (0.05).
/// </summary>
public static class TacticalNavCompletionMath
{
	#region Public Methods
	public static DiagnosticNavPathState ClassifyPathState(
		bool _hasPath,
		bool _pathPending,
		NavMeshPathStatus _pathStatus,
		bool _pathComplete,
		bool _remainingFinite,
		bool _destinationChanged)
	{
		if (_destinationChanged)
		{
			if (_hasPath || _pathPending)
				return DiagnosticNavPathState.PathComputed;
			return DiagnosticNavPathState.None;
		}

		if (_pathComplete && _remainingFinite)
			return DiagnosticNavPathState.ArrivalEligible;
		if (_pathComplete)
			return DiagnosticNavPathState.PathComplete;
		if ((_hasPath || _pathPending) && _pathStatus == NavMeshPathStatus.PathComplete)
			return DiagnosticNavPathState.PathValid;
		if (_hasPath || _pathPending)
			return DiagnosticNavPathState.PathComputed;
		return DiagnosticNavPathState.None;
	}

	public static bool IsInvalidCompletion(bool _pathComplete, bool _remainingFinite)
	{
		return _pathComplete && !_remainingFinite;
	}

	public static bool IsExplicitReach(
		float _planarDistance,
		float _arrivalRadius,
		bool _remainingFinite,
		bool _destinationChanged,
		bool _pathReset,
		bool _agentStoppedOutsideDisk)
	{
		if (_destinationChanged)
			return false;
		if (_pathReset)
			return false;
		if (_agentStoppedOutsideDisk)
			return false;
		if (!_remainingFinite)
			return false;
		return _planarDistance <= Mathf.Max(0f, _arrivalRadius);
	}

	public static bool PathCompleteMeansReached()
	{
		return false;
	}

	public static bool ShouldReissueStuckWalk(
		bool _insideArrival,
		bool _pathPending,
		bool _hasPath,
		float _remainingDistance,
		bool _unityPathComplete)
	{
		if (_insideArrival)
			return false;
		if (_pathPending)
			return false;
		if (_unityPathComplete &&
		    (float.IsPositiveInfinity(_remainingDistance) || float.IsNaN(_remainingDistance)))
			return false;
		if (!_hasPath)
			return true;
		if (float.IsPositiveInfinity(_remainingDistance) || float.IsNaN(_remainingDistance))
			return false;
		return _remainingDistance <= TacticalNavigationMath.StuckRemainingMeters;
	}
	#endregion
}
