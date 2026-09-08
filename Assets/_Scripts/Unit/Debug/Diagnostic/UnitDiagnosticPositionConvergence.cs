using System.Collections.Generic;
using UnityEngine;

/// <summary>D-01 POSITION_DECISION / COVER_DESTINATION / COVER_QUERY / POSITION_STATE / MOVE_REQUEST.</summary>
public struct DiagnosticPositionDecisionSnapshot
{
	public string Unit;
	public string Command;
	public string Request;
	public DiagnosticDestinationSource Source;
	public string Target;
	public string Zone;
	public string Candidate;
	public Vector3 DesiredPosition;
	public bool HasDesiredPosition;
	public Vector3 Destination;
	public bool HasDestination;
	public Vector3 CoverPosition;
	public bool HasCoverPosition;
	public Vector3 TargetPosition;
	public bool HasTargetPosition;
	public Vector3 MissionDestination;
	public bool HasMissionDestination;
	public float DistanceToTarget;
	public float DistanceToDestination;
	public string Reason;
}

public struct DiagnosticCoverDestinationSnapshot
{
	public string Unit;
	public string CoverRequest;
	public DiagnosticDestinationSource CoverSource;
	public int CoverId;
	public bool CoverValid;
	public DiagnosticCoverIdentity Identity;
	public Vector3 DesiredPosition;
	public bool HasDesired;
	public Vector3 Destination;
	public bool HasDestination;
	public string Fallback;
	public string FallbackReason;
	public int LegacyCoverCandidateId;
	public string Region;
	public Vector3 CandidatePosition;
	public bool HasCandidatePosition;
	public string CandidateSource;
}

public struct DiagnosticCoverQuerySnapshot
{
	public string Unit;
	public string Region;
	public int GeometryVersion;
	public int ZoneCount;
	public int SurfaceCount;
	public int OpeningCount;
	public int CornerCount;
	public int ObstacleCount;
	public int WindowCount;
	public int LegacyPointCount;
	public int UsableNow;
	public string Reason;
	public DiagnosticZoneUnusableReason UnusableReason;
}

public struct DiagnosticPositionStateSnapshot
{
	public string Unit;
	public DiagnosticPositionState State;
	public DiagnosticPositionState Previous;
	public DiagnosticDestinationSource Source;
	public Vector3 Destination;
	public bool HasDestination;
	public float Distance;
	public string Cover;
}

public struct DiagnosticMoveRequestSnapshot
{
	public string Unit;
	public string Command;
	public DiagnosticDestinationSource DestinationSource;
	public Vector3 Destination;
	public Vector3 CurrentPosition;
	public float DistanceToDestination;
	public float DistanceToEnemy;
	public bool HasEnemy;
	public float DistanceToMissionPoint;
	public bool HasMission;
	public bool DestinationIsNearEnemy;
	public int DestinationVersion;
	public int ZoneId;
	public int GeometryVersion;
	public Vector3 DesiredPosition;
	public bool HasDesiredPosition;
}

/// <summary>Position-chain diagnostics. Does not choose a destination.</summary>
public static class UnitDiagnosticPositionConvergence
{
	#region Public Methods
	public static DiagnosticPositionState ClassifyState(
		bool _hasDestination,
		bool _reserved,
		bool _navReached,
		bool _acquired,
		bool _occupied,
		bool _released,
		bool _invalidated)
	{
		if (_occupied)
			return DiagnosticPositionState.Occupied;
		if (_acquired)
			return DiagnosticPositionState.Acquired;
		if (_navReached)
			return DiagnosticPositionState.Reached;
		if (_reserved && _hasDestination)
			return DiagnosticPositionState.Approaching;
		if (_reserved)
			return DiagnosticPositionState.Reserved;
		if (_invalidated)
			return DiagnosticPositionState.Invalidated;
		if (_released)
			return DiagnosticPositionState.Released;
		if (_hasDestination)
			return DiagnosticPositionState.Requested;
		return DiagnosticPositionState.None;
	}

	public static string ClassifyCoverQueryReason(int _zoneCount, int _usableNow, int _legacyPointCount)
	{
		if (_zoneCount <= 0 && _legacyPointCount <= 0 && _usableNow <= 0)
			return "NoZone";
		if (_zoneCount <= 0 && _legacyPointCount > 0)
			return "LegacyPoints_NoZoneBake";
		if (_zoneCount > 0 && _usableNow <= 0)
			return "ZoneExists_NoUsablePosition";
		if (_zoneCount > 0 && _legacyPointCount > 0)
			return "LegacyPointPath";
		return "ZoneExists";
	}

	public static void CountGeometry(
		IReadOnlyList<BakedProtectionZoneRecord> _zones,
		out int _zoneCount,
		out int _surfaceCount,
		out int _openingCount,
		out int _cornerCount,
		out int _obstacleCount,
		out int _windowCount)
	{
		_zoneCount = 0;
		_surfaceCount = 0;
		_openingCount = 0;
		_cornerCount = 0;
		_obstacleCount = 0;
		_windowCount = 0;
		if (_zones == null)
			return;
		_zoneCount = _zones.Count;
		for (int i = 0; i < _zones.Count; i++)
		{
			switch (_zones[i].GeometryType)
			{
				case ProtectionZoneType.Wall:
					_surfaceCount++;
					break;
				case ProtectionZoneType.Opening:
					_openingCount++;
					break;
				case ProtectionZoneType.Corner:
					_cornerCount++;
					break;
				case ProtectionZoneType.Obstacle:
					_obstacleCount++;
					break;
				case ProtectionZoneType.Window:
					_windowCount++;
					break;
			}
		}
	}

	public static string FormatPositionDecision(in DiagnosticPositionDecisionSnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " request=" + OrNone(_snap.Request) +
		       " command=" + OrNone(_snap.Command) +
		       " source=" + _snap.Source +
		       " target=" + OrNone(_snap.Target) +
		       " zone=" + OrNone(_snap.Zone) +
		       " candidate=" + OrNone(_snap.Candidate) +
		       " desiredPosition=" + FormatVec(_snap.HasDesiredPosition, _snap.DesiredPosition) +
		       " destination=" + FormatVec(_snap.HasDestination, _snap.Destination) +
		       " coverPosition=" + FormatVec(_snap.HasCoverPosition, _snap.CoverPosition) +
		       " targetPosition=" + FormatVec(_snap.HasTargetPosition, _snap.TargetPosition) +
		       " missionDestination=" + FormatVec(_snap.HasMissionDestination, _snap.MissionDestination) +
		       " distanceToTarget=" + FormatDist(_snap.HasTargetPosition, _snap.DistanceToTarget) +
		       " distanceToDestination=" + FormatDist(_snap.HasDestination, _snap.DistanceToDestination) +
		       " reason=" + OrNone(_snap.Reason);
	}

	public static string FormatCoverDestination(in DiagnosticCoverDestinationSnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " coverRequest=" + OrNone(_snap.CoverRequest) +
		       " coverSource=" + _snap.CoverSource +
		       " coverId=" + UnitDiagnosticCoverIdentity.CoverLabel(_snap.CoverId, _snap.Identity) +
		       " coverValid=" + (_snap.CoverValid ? "1" : "0") +
		       " coverIdentity=" + _snap.Identity +
		       " desiredPosition=" + FormatVec(_snap.HasDesired, _snap.DesiredPosition) +
		       " destination=" + FormatVec(_snap.HasDestination, _snap.Destination) +
		       " fallback=" + OrNone(_snap.Fallback) +
		       " fallbackReason=" + OrNone(_snap.FallbackReason) +
		       " legacyCoverCandidateId=" + _snap.LegacyCoverCandidateId +
		       " region=" + OrNone(_snap.Region) +
		       " candidatePosition=" + FormatVec(_snap.HasCandidatePosition, _snap.CandidatePosition) +
		       " candidateSource=" + OrNone(_snap.CandidateSource);
	}

	public static string FormatCoverQuery(in DiagnosticCoverQuerySnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " region=" + OrNone(_snap.Region) +
		       " geometryVersion=" + _snap.GeometryVersion +
		       " zoneCount=" + _snap.ZoneCount +
		       " surfaceCount=" + _snap.SurfaceCount +
		       " openingCount=" + _snap.OpeningCount +
		       " cornerCount=" + _snap.CornerCount +
		       " obstacleCount=" + _snap.ObstacleCount +
		       " windowCount=" + _snap.WindowCount +
		       " legacyPointCount=" + _snap.LegacyPointCount +
		       " usableNow=" + _snap.UsableNow +
		       " reason=" + OrNone(_snap.Reason) +
		       " unusableReason=" + UnitDiagnosticZoneUsability.UnusableLabel(_snap.UnusableReason);
	}

	public static string FormatPositionState(in DiagnosticPositionStateSnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " state=" + _snap.State +
		       " previous=" + _snap.Previous +
		       " source=" + _snap.Source +
		       " destination=" + FormatVec(_snap.HasDestination, _snap.Destination) +
		       " distance=" + FormatDist(_snap.HasDestination, _snap.Distance) +
		       " cover=" + OrNone(_snap.Cover);
	}

	public static string FormatMoveRequest(in DiagnosticMoveRequestSnapshot _snap)
	{
		return "unit=" + OrNone(_snap.Unit) +
		       " command=" + OrNone(_snap.Command) +
		       " destinationSource=" + _snap.DestinationSource +
		       " destination=" + UnitActionLog.Vec(_snap.Destination) +
		       " currentPosition=" + UnitActionLog.Vec(_snap.CurrentPosition) +
		       " distanceToDestination=" + UnitActionLog.F2(_snap.DistanceToDestination) +
		       " distanceToEnemy=" + FormatDist(_snap.HasEnemy, _snap.DistanceToEnemy) +
		       " distanceToMissionPoint=" + FormatDist(_snap.HasMission, _snap.DistanceToMissionPoint) +
		       " destinationIsNearEnemy=" + (_snap.DestinationIsNearEnemy ? "1" : "0") +
		       " destinationVersion=" + _snap.DestinationVersion +
		       " zoneId=" + _snap.ZoneId +
		       " geometryVersion=" + _snap.GeometryVersion +
		       " desiredPosition=" + FormatVec(_snap.HasDesiredPosition, _snap.DesiredPosition);
	}

	public static void EmitPositionDecision(Component _actor, in DiagnosticPositionDecisionSnapshot _snap)
	{
		string payload = FormatPositionDecision(in _snap);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NotePositionDecisionKey(payload))
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.PositionDecision, payload);
		UnitDiagnosticCounters.AddPosition("CoverRequest");
		if (_snap.HasCoverPosition)
			UnitDiagnosticCounters.AddPosition("Candidate");
		if (_snap.HasDestination)
			UnitDiagnosticCounters.AddPosition("Selected");
		if (_snap.HasDestination)
			UnitDiagnosticCounters.AddMovement("Destination");
	}

	public static void EmitCoverDestination(Component _actor, in DiagnosticCoverDestinationSnapshot _snap)
	{
		string payload = FormatCoverDestination(in _snap);
		string key = _snap.Identity + "|" + _snap.CoverSource + "|" + _snap.CoverId + "|" +
		             (_snap.FallbackReason ?? string.Empty);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NoteCoverDestinationKey(key))
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.CoverDestination, payload);
		if (_snap.Identity == DiagnosticCoverIdentity.DestOnlySentinel ||
		    _snap.Identity == DiagnosticCoverIdentity.MissionDestination)
		{
			var ai = _actor as UnitAIController;
			if (ai != null && ai.IsZoneTacticalRequest)
			{
				if (ai.HasReadyZoneTacticalDestination)
					UnitDiagnosticCounters.NoteC0Kind("ZoneIntegrated");
				else
					UnitDiagnosticCounters.NoteC0Producer("Unknown");
			}
			else
			{
				UnitDiagnosticCounters.AddPosition("DummyC0");
				UnitDiagnosticCounters.NoteC0Kind("LegacyMissionDestination");
				UnitDiagnosticCounters.NoteC0Producer("Legacy");
			}
		}
		if (_snap.Identity == DiagnosticCoverIdentity.MissionDestination)
			UnitDiagnosticCounters.AddPosition("DestOnly");
		if (_snap.CoverValid)
			UnitDiagnosticCounters.AddPosition("RealCoverSlot");
	}

	public static void EmitCoverQuery(Component _actor, in DiagnosticCoverQuerySnapshot _snap)
	{
		string payload = FormatCoverQuery(in _snap);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NoteCoverQueryKey(payload))
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.CoverQuery, payload);
		UnitDiagnosticCounters.AddCoverQuery(_snap.Reason);
		if (_snap.UnusableReason != DiagnosticZoneUnusableReason.None)
			UnitDiagnosticCounters.AddCoverQuery(_snap.UnusableReason.ToString());
	}

	public static void EmitPositionState(Component _actor, in DiagnosticPositionStateSnapshot _snap)
	{
		if (_snap.State == _snap.Previous && _snap.State != DiagnosticPositionState.None)
			return;
		string payload = FormatPositionState(in _snap);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null && !trace.NotePositionState(_snap.State, payload))
			return;
		UnitDiagnosticLog.Write(_actor, UnitActionLog.PositionState, payload);
		UnitDiagnosticCounters.AddPosition(_snap.State.ToString());
	}

	public static void EmitMoveRequest(Component _actor, in DiagnosticMoveRequestSnapshot _snap)
	{
		string payload = FormatMoveRequest(in _snap);
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace != null)
		{
			if (!trace.NoteMoveRequestKey(payload))
				return;
			trace.NoteNavDestinationSet();
		}

		UnitDiagnosticLog.Write(_actor, UnitActionLog.MoveRequest, payload);
		UnitDiagnosticCounters.NoteProductionPath(
			LegacyFinalVerification.ProductionPathFor(_snap.DestinationSource));
		UnitDiagnosticCounters.AddMovement("PathStarted");
		UnitDiagnosticCounters.AddNav("PathStarted");
		UnitDiagnosticCounters.AddMovement("Destination");
		if (_snap.DestinationIsNearEnemy)
			UnitDiagnosticCounters.AddSpatial("DestinationNearEnemy");
	}

	public static void EmitFromCoverOverlay(
		Component _actor,
		in CoverSituation _situation,
		in TacticalCoverDecision _decision,
		IReadOnlyList<LegacyCoverCandidate> _candidates,
		int _geometryVersion)
	{
		string unit = _actor != null ? UnitActionLog.Slot(_actor) : "none";
		int usable = CountUsable(_candidates);
		int legacy = _candidates != null ? _candidates.Count : 0;
		var query = QueryFromWorld(unit, _situation.RegionId, _geometryVersion, legacy, usable);
		EmitCoverQuery(_actor, in query);
		UnitDiagnosticZoneUsability.EmitForQuery(_actor, in _situation, in query, _candidates);

		bool hasCover = _decision.Selected != null && _decision.SelectedCandidateId > 0;
		var identitySnap = new DiagnosticCoverIdentitySnapshot
		{
			CandidateId = _decision.SelectedCandidateId,
			HasCoverCandidate = hasCover,
			CoverOverlayHasDestination = _decision.HasDestination,
			HasMissionDestination = false,
			HasNavigationDestination = _decision.HasDestination,
			NavigationDestination = _decision.Destination,
			CoverReason = _decision.Reason,
			DestinationSource = _decision.HasDestination
				? DiagnosticDestinationSource.TacticalReposition
				: DiagnosticDestinationSource.MissionPoint
		};
		DiagnosticCoverIdentity identity = UnitDiagnosticCoverIdentity.Classify(in identitySnap);
		string region = _situation.RegionId.LogLabel;
		var coverDest = new DiagnosticCoverDestinationSnapshot
		{
			Unit = unit,
			CoverRequest = _situation.Mission.ToString(),
			CoverSource = identitySnap.DestinationSource,
			CoverId = _decision.SelectedCandidateId,
			CoverValid = identity == DiagnosticCoverIdentity.RealCoverSlot,
			Identity = identity,
			DesiredPosition = _decision.HasDestination ? _decision.Destination : default,
			HasDesired = _decision.HasDestination,
			Destination = _decision.HasDestination ? _decision.Destination : default,
			HasDestination = _decision.HasDestination,
			Fallback = identity == DiagnosticCoverIdentity.RealCoverSlot ? "none" : "C0",
			FallbackReason = UnitDiagnosticCoverIdentity.FallbackReason(in identitySnap, identity),
			LegacyCoverCandidateId = _decision.SelectedCandidateId,
			Region = region,
			CandidatePosition = hasCover ? _decision.Selected.Position : default,
			HasCandidatePosition = hasCover,
			CandidateSource = hasCover ? "LegacyCoverCandidate" : "none"
		};
		EmitCoverDestination(_actor, in coverDest);

		Vector3 target = _situation.HasTarget ? _situation.TargetPosition : default;
		var decision = new DiagnosticPositionDecisionSnapshot
		{
			Unit = unit,
			Command = _situation.Mission.ToString(),
			Request = _decision.Decision.ToString(),
			Source = identitySnap.DestinationSource,
			Target = _situation.HasTarget ? "target" : "none",
			Zone = query.ZoneCount > 0 ? "ProtectionGeometry" : "none",
			Candidate = UnitDiagnosticCoverIdentity.CoverLabel(_decision.SelectedCandidateId, identity),
			DesiredPosition = coverDest.DesiredPosition,
			HasDesiredPosition = coverDest.HasDesired,
			Destination = coverDest.Destination,
			HasDestination = coverDest.HasDestination,
			CoverPosition = coverDest.CandidatePosition,
			HasCoverPosition = coverDest.HasCandidatePosition,
			TargetPosition = target,
			HasTargetPosition = _situation.HasTarget,
			DistanceToTarget = _situation.HasTarget
				? UnitDiagnosticCoverIdentity.PlanarDistance(_situation.UnitPosition, target)
				: -1f,
			DistanceToDestination = _decision.HasDestination
				? UnitDiagnosticCoverIdentity.PlanarDistance(_situation.UnitPosition, _decision.Destination)
				: -1f,
			Reason = _decision.Reason.ToString()
		};
		EmitPositionDecision(_actor, in decision);
	}

	private static int CountUsable(IReadOnlyList<LegacyCoverCandidate> _candidates)
	{
		if (_candidates == null)
			return 0;
		int count = 0;
		for (int i = 0; i < _candidates.Count; i++)
		{
			if (CoverScoreMath.IsSelectable(_candidates[i]))
				count++;
		}

		return count;
	}

	public static DiagnosticCoverQuerySnapshot QueryFromWorld(
		string _unit,
		CoverRegionId _region,
		int _geometryVersion,
		int _legacyPointCount,
		int _usableNow)
	{
		TacticalWorld world = TacticalWorld.Find(null);
		CountGeometry(
			world != null ? world.Zones : null,
			out int zoneCount,
			out int surface,
			out int opening,
			out int corner,
			out int obstacle,
			out int window);
		int legacy = _legacyPointCount;
		if (legacy <= 0 && world != null)
			legacy = world.BakedCount;
		string reason = ClassifyCoverQueryReason(zoneCount, _usableNow, legacy);
		DiagnosticZoneUnusableReason unusable = UnitDiagnosticZoneUsability.ClassifyCoverQueryUnusable(
			zoneCount,
			_usableNow,
			legacy);
		if (reason == "ZoneExists_NoUsablePosition" && unusable == DiagnosticZoneUnusableReason.Unknown)
			unusable = DiagnosticZoneUnusableReason.NoCandidateSource;
		return new DiagnosticCoverQuerySnapshot
		{
			Unit = _unit,
			Region = _region.LogLabel,
			GeometryVersion = _geometryVersion,
			ZoneCount = zoneCount,
			SurfaceCount = surface,
			OpeningCount = opening,
			CornerCount = corner,
			ObstacleCount = obstacle,
			WindowCount = window,
			LegacyPointCount = legacy,
			UsableNow = _usableNow,
			Reason = reason,
			UnusableReason = unusable
		};
	}
	#endregion

	#region Private Methods
	private static string OrNone(string _value)
	{
		return string.IsNullOrEmpty(_value) ? "none" : _value;
	}

	private static string FormatVec(bool _has, Vector3 _value)
	{
		return _has ? UnitActionLog.Vec(_value) : "none";
	}

	private static string FormatDist(bool _has, float _value)
	{
		if (!_has || float.IsNaN(_value) || float.IsInfinity(_value) || _value < 0f)
			return "none";
		return UnitActionLog.F2(_value);
	}
	#endregion
}
