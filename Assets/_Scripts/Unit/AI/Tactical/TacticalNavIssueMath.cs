using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// NAV-FIX.0 path reset / pending lifecycle. Does not change acquire 0.60 or stuck 0.05.
/// Destination slack is the existing diagnostic dest-change epsilon (0.25), not a gameplay threshold.
/// </summary>
public enum NavIssueResult
{
	Failed = 0,
	Issued = 1,
	Coalesced = 2
}

public enum DiagnosticNavRemainingKind
{
	Unknown = 0,
	Known = 1,
	Solving = 2,
	Invalid = 3
}

public enum DiagnosticPassageMotion
{
	None = 0,
	PendingSolve = 1,
	Stall = 2,
	PathInvalid = 3
}

public static class TacticalNavIssueMath
{
	#region Constants
	/// <summary>Same planar slack as <see cref="UnitDiagnosticTrace.NoteDestinationChanged"/>.</summary>
	public const float DestinationEquivalentMeters = 0.25f;
	#endregion

	#region Public Methods
	public static bool AreDestinationsEquivalent(Vector3 _a, Vector3 _b)
	{
		return UnitDiagnosticCoverIdentity.PlanarDistance(_a, _b) <= DestinationEquivalentMeters;
	}

	public static bool ShouldCoalesce(
		bool _pathPending,
		bool _hasIssuedOrder,
		Vector3 _lastDestination,
		UnitNavLocomotionDriver.MoveTier _lastTier,
		UnitNavigationReason _lastReason,
		Vector3 _newDestination,
		UnitNavLocomotionDriver.MoveTier _newTier,
		UnitNavigationReason _newReason)
	{
		return ShouldCoalesce(
			_pathPending,
			false,
			_hasIssuedOrder,
			_lastDestination,
			_lastTier,
			_lastReason,
			_newDestination,
			_newTier,
			_newReason);
	}

	public static bool ShouldCoalesce(
		bool _pathPending,
		bool _issuedThisFrame,
		bool _hasIssuedOrder,
		Vector3 _lastDestination,
		UnitNavLocomotionDriver.MoveTier _lastTier,
		UnitNavigationReason _lastReason,
		Vector3 _newDestination,
		UnitNavLocomotionDriver.MoveTier _newTier,
		UnitNavigationReason _newReason)
	{
		if (!_pathPending && !_issuedThisFrame)
			return false;
		if (!_hasIssuedOrder)
			return false;
		if (_lastTier != _newTier)
			return false;
		if (_lastReason != _newReason)
			return false;
		return AreDestinationsEquivalent(_lastDestination, _newDestination);
	}

	public static bool WouldBePendingReissue(
		bool _pathPending,
		bool _resetCalled,
		bool _destinationEquivalent)
	{
		return _pathPending && _resetCalled && _destinationEquivalent;
	}

	public static DiagnosticNavRemainingKind ClassifyRemaining(
		bool _pathPending,
		bool _hasPath,
		NavMeshPathStatus _pathStatus,
		bool _pathComplete,
		bool _remainingFinite)
	{
		if (_pathPending)
			return DiagnosticNavRemainingKind.Solving;
		if (!_hasPath || _pathStatus == NavMeshPathStatus.PathInvalid)
			return DiagnosticNavRemainingKind.Invalid;
		if (_remainingFinite)
			return DiagnosticNavRemainingKind.Known;
		if (_pathComplete)
			return DiagnosticNavRemainingKind.Unknown;
		return DiagnosticNavRemainingKind.Unknown;
	}

	public static bool RemainingIsUsableDistance(DiagnosticNavRemainingKind _kind)
	{
		return _kind == DiagnosticNavRemainingKind.Known;
	}

	public static DiagnosticPassageMotion ClassifyMotion(
		float _velocity,
		bool _hasDestination,
		bool _pathPending,
		bool _hasPath,
		NavMeshPathStatus _pathStatus,
		bool _remainingKnown,
		float _remaining,
		float _distDestination)
	{
		if (!_hasDestination)
			return DiagnosticPassageMotion.None;
		if (_velocity > UnitDiagnosticPassage.StallVelocity)
			return DiagnosticPassageMotion.None;
		if (_pathPending)
			return DiagnosticPassageMotion.PendingSolve;
		if (!_hasPath || _pathStatus == NavMeshPathStatus.PathInvalid)
			return DiagnosticPassageMotion.PathInvalid;
		if (!_remainingKnown)
			return DiagnosticPassageMotion.None;
		bool far = _remaining > UnitDiagnosticPassage.StallFarRemaining ||
		           _distDestination > TacticalArrivalMath.DefaultAcquireToleranceMeters;
		return far ? DiagnosticPassageMotion.Stall : DiagnosticPassageMotion.None;
	}
	#endregion
}
