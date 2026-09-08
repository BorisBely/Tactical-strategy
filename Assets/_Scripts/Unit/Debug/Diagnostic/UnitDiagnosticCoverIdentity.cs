using UnityEngine;

/// <summary>
/// D-01: what log label C0 actually is. Observability only — not a cover solver.
/// C0 is never a real cover slot.
/// </summary>
public enum DiagnosticCoverIdentity
{
	None = 0,
	RealCoverSlot = 1,
	DestOnlySentinel = 2,
	MissionDestination = 3,
	NullFallback = 4,
	ZoneDesiredPosition = 5
}

/// <summary>Where the walk goal came from. Separate from CoverPosition and TargetPosition.</summary>
public enum DiagnosticDestinationSource
{
	None = 0,
	MissionPoint = 1,
	CoverSlot = 2,
	EmergencyCover = 3,
	TacticalReposition = 4,
	SearchEvidence = 5,
	ZoneDesiredPosition = 6
}

/// <summary>
/// Observed position lifecycle. Board stores Available / Reserved / Occupied;
/// Approaching / Acquired / NavReached are observed, not occupancy.
/// </summary>
public enum DiagnosticPositionState
{
	None = 0,
	Requested = 1,
	Reserved = 2,
	Approaching = 3,
	NavReached = 4,
	Acquired = 5,
	Occupied = 6,
	Released = 7,
	Invalidated = 8,
	Reached = 9
}

/// <summary>
/// Why Destination → Reached / Acquired / Occupied did not complete.
/// <see cref="Unknown"/> is only legal when no mapped input exists.
/// </summary>
public enum DiagnosticArrivalFailureReason
{
	None = 0,
	NoPath = 1,
	InvalidPath = 2,
	DestinationChanged = 3,
	TargetChanged = 4,
	CommandChanged = 5,
	DistanceTooLarge = 6,
	RemainingInf = 7,
	AgentStopped = 8,
	LifeGate = 9,
	CoverInvalid = 10,
	ReservationLost = 11,
	Unknown = 12
}

/// <summary>Facts needed to classify C0 vs a real slot. Telemetry only.</summary>
public struct DiagnosticCoverIdentitySnapshot
{
	public int CandidateId;
	public bool HasCoverCandidate;
	public bool CoverOverlayHasDestination;
	public bool HasMissionDestination;
	public bool HasNavigationDestination;
	public Vector3 MissionDestination;
	public Vector3 NavigationDestination;
	public TacticalCoverReason CoverReason;
	public DiagnosticDestinationSource DestinationSource;
}

/// <summary>C0 / dest-only / mission / fallback. Does not change #13 occupancy.</summary>
public static class UnitDiagnosticCoverIdentity
{
	#region Constants
	public const float MissionCoincidenceMeters = 2f;
	#endregion

	#region Public Methods
	public static DiagnosticCoverIdentity Classify(in DiagnosticCoverIdentitySnapshot _snap)
	{
		if (_snap.DestinationSource == DiagnosticDestinationSource.ZoneDesiredPosition)
			return DiagnosticCoverIdentity.ZoneDesiredPosition;
		if (_snap.CandidateId > 0 && _snap.HasCoverCandidate)
			return DiagnosticCoverIdentity.RealCoverSlot;
		if (_snap.CandidateId > 0 && !_snap.HasCoverCandidate)
			return DiagnosticCoverIdentity.NullFallback;

		bool hasDest = _snap.HasNavigationDestination || _snap.HasMissionDestination;
		if (!hasDest)
		{
			if (_snap.CoverReason == TacticalCoverReason.NoCandidate)
				return DiagnosticCoverIdentity.NullFallback;
			return DiagnosticCoverIdentity.None;
		}

		if (_snap.CoverOverlayHasDestination)
			return DiagnosticCoverIdentity.DestOnlySentinel;

		if (_snap.HasMissionDestination && _snap.HasNavigationDestination)
		{
			if (PlanarDistance(_snap.MissionDestination, _snap.NavigationDestination) <=
			    MissionCoincidenceMeters)
				return DiagnosticCoverIdentity.MissionDestination;
		}

		if (_snap.HasMissionDestination && !_snap.HasCoverCandidate)
			return DiagnosticCoverIdentity.MissionDestination;

		return DiagnosticCoverIdentity.DestOnlySentinel;
	}

	public static bool IsRealCoverSlot(DiagnosticCoverIdentity _identity)
	{
		return _identity == DiagnosticCoverIdentity.RealCoverSlot;
	}

	public static string CoverLabel(int _candidateId, DiagnosticCoverIdentity _identity)
	{
		if (_identity == DiagnosticCoverIdentity.None)
			return "none";
		if (_identity == DiagnosticCoverIdentity.ZoneDesiredPosition)
			return "Zone";
		if (_candidateId > 0)
			return "C" + _candidateId;
		return "C0";
	}

	public static DiagnosticDestinationSource ClassifyDestinationSource(
		UnitAIState _state,
		bool _usesCover,
		bool _emergencyCover,
		bool _hasReservedCover,
		bool _hasTacticalReposition,
		bool _currentTacticalValid)
	{
		if (_state == UnitAIState.Search)
			return DiagnosticDestinationSource.SearchEvidence;
		if (_emergencyCover)
			return DiagnosticDestinationSource.EmergencyCover;
		if (_hasReservedCover || _currentTacticalValid)
			return DiagnosticDestinationSource.CoverSlot;
		if (_hasTacticalReposition)
			return DiagnosticDestinationSource.TacticalReposition;
		if (_state == UnitAIState.Attack || _state == UnitAIState.Defense ||
		    _state == UnitAIState.Retreat || _state == UnitAIState.Flee)
			return DiagnosticDestinationSource.MissionPoint;
		if (_usesCover)
			return DiagnosticDestinationSource.MissionPoint;
		return DiagnosticDestinationSource.None;
	}

	public static string FallbackReason(in DiagnosticCoverIdentitySnapshot _snap, DiagnosticCoverIdentity _identity)
	{
		if (_identity == DiagnosticCoverIdentity.RealCoverSlot)
			return "none";
		if (_snap.CoverReason == TacticalCoverReason.NoCandidate)
			return "NoCandidate";
		if (_identity == DiagnosticCoverIdentity.MissionDestination)
			return "MissionDestination";
		if (_identity == DiagnosticCoverIdentity.NullFallback)
			return "NullFallback";
		if (_identity == DiagnosticCoverIdentity.DestOnlySentinel)
			return "DestOnlySentinel";
		if (_identity == DiagnosticCoverIdentity.ZoneDesiredPosition)
			return "ZoneDesiredPosition";
		return "none";
	}

	public static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
	#endregion
}
