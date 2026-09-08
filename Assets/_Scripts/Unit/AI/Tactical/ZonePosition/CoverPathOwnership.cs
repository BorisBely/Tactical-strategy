using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// #13.2G.0 inventory of who still owns LegacyCoverCandidate / C0 / zone dest.
/// Does not delete legacy. Does not change Search / Retreat / Flee / RTS.
/// </summary>
public enum CoverPathKind
{
	None = 0,
	Zone = 1,
	Legacy = 2
}

/// <summary>
/// What to do with a leftover consumer. REMOVE is empty until later G stages.
/// </summary>
public enum CoverConsumerStatus
{
	KeepProduction = 0,
	MigrateLater = 1,
	TestOnly = 2,
	Remove = 3
}

/// <summary>
/// Named production / compatibility / test consumer of cover geometry.
/// </summary>
public enum CoverPathConsumerId
{
	Attack = 0,
	Defense = 1,
	Search = 2,
	Retreat = 3,
	Flee = 4,
	RtsMove = 5,
	Idle = 6,
	TacticalCoverOverlay = 7,
	EmergencyCoverOverlay = 8,
	CoverOccupancyBoard = 9,
	CoverPeekOverlay = 10,
	TacticalRouteEvaluator = 11,
	CoverCandidateBake = 12,
	CoverScoreMath = 13,
	DiagnosticC0 = 14,
	CoverTests = 15
}

/// <summary>
/// One row of the #13.2G.0 ownership table.
/// </summary>
public readonly struct CoverPathConsumerRecord
{
	public readonly CoverPathConsumerId Id;
	public readonly string Owner;
	public readonly string Caller;
	public readonly string Input;
	public readonly string Output;
	public readonly CoverPathKind DestinationKind;
	public readonly CoverConsumerStatus Status;
	public readonly bool Production;
	public readonly bool AllowsC0;
	public readonly string Notes;

	public CoverPathConsumerRecord(
		CoverPathConsumerId _id,
		string _owner,
		string _caller,
		string _input,
		string _output,
		CoverPathKind _destinationKind,
		CoverConsumerStatus _status,
		bool _production,
		bool _allowsC0,
		string _notes)
	{
		Id = _id;
		Owner = _owner;
		Caller = _caller;
		Input = _input;
		Output = _output;
		DestinationKind = _destinationKind;
		Status = _status;
		Production = _production;
		AllowsC0 = _allowsC0;
		Notes = _notes;
	}
}

/// <summary>
/// Who creates or reads diagnostic / mission C0. Observability of the sentinel, not a new dest type.
/// </summary>
public readonly struct CoverC0Site
{
	public readonly string Producer;
	public readonly string Reader;
	public readonly bool CanBecomeMoveRequest;
	public readonly bool AllowedOnZonePath;
	public readonly string Notes;

	public CoverC0Site(
		string _producer,
		string _reader,
		bool _canBecomeMoveRequest,
		bool _allowedOnZonePath,
		string _notes)
	{
		Producer = _producer;
		Reader = _reader;
		CanBecomeMoveRequest = _canBecomeMoveRequest;
		AllowedOnZonePath = _allowedOnZonePath;
		Notes = _notes;
	}
}

/// <summary>
/// One production / test type that still reads LegacyCoverCandidate. Owner is a catalog row.
/// </summary>
public readonly struct CoverCandidateSite
{
	public readonly string TypeName;
	public readonly CoverPathConsumerId Owner;
	public readonly bool Production;
	public readonly string Role;

	public CoverCandidateSite(
		string _typeName,
		CoverPathConsumerId _owner,
		bool _production,
		string _role)
	{
		TypeName = _typeName;
		Owner = _owner;
		Production = _production;
		Role = _role;
	}
}

/// <summary>
/// Canonical #13.2G.0 map. Attack/Defense dest is Zone when F.6 flag is on.
/// Overlay LegacyCoverCandidate still runs for Attack — MIGRATE_LATER (G.1), not a bug.
/// </summary>
public static class CoverPathOwnership
{
	#region Constants
	public const bool ZoneSolverReadsCoverCandidate = false;
	public const bool ZoneDestinationHasCandidateId = false;
	#endregion

	#region Nested
	private static readonly CoverPathConsumerRecord[] s_All =
	{
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Attack,
			"ZoneTacticalIntegration",
			"ZoneTacticalIntegrationDriver",
			"ProtectionZone + ZonePositionSolver",
			"ZoneTacticalDestination source=ZoneDesiredPosition",
			CoverPathKind.Zone,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"F.6 dest. Overlay LegacyCoverCandidate still ticks; dest is zone."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Defense,
			"ZoneTacticalIntegration",
			"ZoneTacticalIntegrationDriver",
			"ProtectionZone + ZonePositionSolver",
			"ZoneTacticalDestination source=ZoneDesiredPosition",
			CoverPathKind.Zone,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"Same eligibility as Attack."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Search,
			"UnitAISearchHandler",
			"UnitAIController.BeginSearchSession",
			"Search evidence / LastKnown area",
			"SearchEvidence destination, not LegacyCoverCandidate slot",
			CoverPathKind.Legacy,
			CoverConsumerStatus.MigrateLater,
			true,
			true,
			"Officially legacy. Do not delete on G.0."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Retreat,
			"UnitAIRetreatHandler",
			"UnitAIController.SetRetreat",
			"Mission / retreat point",
			"MissionPoint destination",
			CoverPathKind.Legacy,
			CoverConsumerStatus.MigrateLater,
			true,
			true,
			"TacticalCoverOverlay skipped. Do not delete on G.0."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Flee,
			"UnitAIFleeHandler",
			"UnitAIController.SetFlee",
			"Flee point",
			"MissionPoint destination",
			CoverPathKind.Legacy,
			CoverConsumerStatus.MigrateLater,
			true,
			true,
			"TacticalCoverOverlay skipped. Do not delete on G.0."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.RtsMove,
			"UnitClickToMove",
			"IssueNavOrderInternal",
			"Click / RTS order point",
			"NavMesh destination, not LegacyCoverCandidate, not ZoneSolver",
			CoverPathKind.Legacy,
			CoverConsumerStatus.KeepProduction,
			true,
			true,
			"Not UnitAIState. Click dest is allowed C0/DestOnly classification."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.Idle,
			"UnitAIIdleHandler",
			"UnitAIController",
			"none",
			"no destination owner",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"No walk goal. Overlay may still query candidates."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.TacticalCoverOverlay,
			"TacticalCoverSolver",
			"UnitAIController.UpdateTacticalCover",
			"LegacyCoverCandidate list + CoverScore",
			"Stay/Reposition decision; never writes Attack Destination",
			CoverPathKind.None,
			CoverConsumerStatus.MigrateLater,
			true,
			false,
			"Still runs on Attack/Defense/Idle. G.1 disables for migrated dest. Not a dest owner."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.EmergencyCoverOverlay,
			"EmergencyCoverSolver",
			"UnitAIController ImmediateThreat",
			"LegacyCoverCandidate",
			"Emergency cover slot dest",
			CoverPathKind.Legacy,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"#13.4 ImmediateThreat. Not zone solver."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.CoverOccupancyBoard,
			"CoverOccupancyBoard",
			"TacticalCoverOverlay / Emergency",
			"LegacyCoverCandidate.CandidateId",
			"Available/Reserved/Occupied on point slots",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"Legacy occupy board. Zone occupy is ZoneReservationBoard."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.CoverPeekOverlay,
			"CoverPeekSolver",
			"UnitAIController.UpdatePeekCover",
			"occupying LegacyCoverCandidate",
			"lean pose, not MOVE",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"Pose only."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.TacticalRouteEvaluator,
			"TacticalRouteEvaluator",
			"TacticalMovementOverlay",
			"nearby LegacyCoverCandidate for hop scoring",
			"CurrentHop, not mission dest",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"#14 route, not #13 dest."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.CoverCandidateBake,
			"BakedCoverCandidateSource",
			"TacticalWorld.EnsureRuntime",
			"scene baked LegacyCoverCandidate records",
			"SharedCoverSpatialCache",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"Scene leftover until later G. Generator is compatibility."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.CoverScoreMath,
			"CoverScoreMath",
			"TacticalCoverSolver",
			"LegacyCoverCandidate + CoverSituation",
			"PositionScore, not dest",
			CoverPathKind.None,
			CoverConsumerStatus.KeepProduction,
			true,
			false,
			"Formulas FROZEN. Do not retune."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.DiagnosticC0,
			"UnitDiagnosticCoverIdentity",
			"UnitActionLogBinder / PositionConvergence",
			"CandidateId<=0 / mission dest",
			"coverId=C0 label",
			CoverPathKind.Legacy,
			CoverConsumerStatus.KeepProduction,
			true,
			true,
			"Observability. Zone dest classifies as ZoneDesiredPosition, not C0."),
		new CoverPathConsumerRecord(
			CoverPathConsumerId.CoverTests,
			"EditMode / Play smokes",
			"DynamicCover*Tests / Cover*RuntimeSmoke",
			"authored LegacyCoverCandidate fixtures",
			"assertions",
			CoverPathKind.Legacy,
			CoverConsumerStatus.TestOnly,
			false,
			true,
			"LEGACY_TEST_ONLY. Not production dest.")
	};

	private static readonly CoverC0Site[] s_C0 =
	{
		new CoverC0Site(
			"UnitDiagnosticPositionConvergence",
			"index DummyC0 / C0 LegacyMissionDestination",
			false,
			false,
			"Classifies an already issued dest. ZoneIntegrated → C0 forbidden."),
		new CoverC0Site(
			"UnitActionLogBinder COVER_DESTINATION",
			"coverId=C0 Fallback=C0",
			false,
			false,
			"Log label when identity is not RealCoverSlot and not Zone."),
		new CoverC0Site(
			"Attack/Defense/Retreat/Flee mission point",
			"UnitNavMoveCommand MOVE_REQUEST destinationSource=MissionPoint",
			true,
			false,
			"Legacy dest can become MOVE. Zone request holds position instead."),
		new CoverC0Site(
			"UnitAIController.ResolveCoverAwareGoal",
			"Attack/Defense zone request → EmergencyCoverDestination",
			true,
			false,
			"13.2G.2 indirect boundary. Forbidden without explicit allow; suppression emits LEGACY_COVER_BOUNDARY."),
		new CoverC0Site(
			"Search evidence point",
			"MOVE_REQUEST destinationSource=SearchEvidence",
			true,
			false,
			"Legacy Search. Allowed C0/DestOnly."),
		new CoverC0Site(
			"UnitClickToMove",
			"RTS nav dest",
			true,
			false,
			"Click point. Not LegacyCoverCandidate. Not ZoneSolver."),
		new CoverC0Site(
			"ZoneTacticalFailure FallbackPolicy MissionDestination / LegacyCoverCandidate",
			"ZoneTacticalExecutionResult.Destination",
			true,
			false,
			"Zone request uses policy None — never this C0."),
		new CoverC0Site(
			"LegacyCoverCandidate.CandidateId==0",
			"UnitDiagnosticCoverIdentity.CoverLabel → C0",
			false,
			false,
			"Sentinel id, not a real slot.")
	};

	private static readonly CoverCandidateSite[] s_Candidates =
	{
		new CoverCandidateSite("LegacyCoverCandidate", CoverPathConsumerId.CoverCandidateBake, true, "point record"),
		new CoverCandidateSite("CoverCandidateGenerator", CoverPathConsumerId.CoverCandidateBake, true, "runtime generate"),
		new CoverCandidateSite("BakedCoverCandidateSource", CoverPathConsumerId.CoverCandidateBake, true, "scene leftover"),
		new CoverCandidateSite("BakedCoverCandidateRecord", CoverPathConsumerId.CoverCandidateBake, true, "serialized point"),
		new CoverCandidateSite("CoverClassifier", CoverPathConsumerId.CoverCandidateBake, true, "type / protection"),
		new CoverCandidateSite("SharedCoverSpatialCache", CoverPathConsumerId.CoverCandidateBake, true, "query cache"),
		new CoverCandidateSite("CoverSpatialReduce", CoverPathConsumerId.CoverCandidateBake, true, "reduce"),
		new CoverCandidateSite("CoverSpatialMath", CoverPathConsumerId.CoverCandidateBake, true, "region math"),
		new CoverCandidateSite("CoverOccupancyBoard", CoverPathConsumerId.CoverOccupancyBoard, true, "reserve by CandidateId"),
		new CoverCandidateSite("TacticalCoverSolver", CoverPathConsumerId.TacticalCoverOverlay, true, "Stay/Reposition"),
		new CoverCandidateSite("TacticalCoverOverlay", CoverPathConsumerId.TacticalCoverOverlay, true, "tick overlay"),
		new CoverCandidateSite("CoverSwitchMath", CoverPathConsumerId.TacticalCoverOverlay, true, "switch"),
		new CoverCandidateSite("ThreatDirectionCoverMath", CoverPathConsumerId.TacticalCoverOverlay, true, "stamp scores"),
		new CoverCandidateSite("EmergencyCoverSolver", CoverPathConsumerId.EmergencyCoverOverlay, true, "immediate threat"),
		new CoverCandidateSite("EmergencyCoverOverlay", CoverPathConsumerId.EmergencyCoverOverlay, true, "tick emergency"),
		new CoverCandidateSite("CoverEmergencyScoreMath", CoverPathConsumerId.EmergencyCoverOverlay, true, "emergency score"),
		new CoverCandidateSite("CoverPeekSolver", CoverPathConsumerId.CoverPeekOverlay, true, "lean"),
		new CoverCandidateSite("CoverPeekOverlay", CoverPathConsumerId.CoverPeekOverlay, true, "tick peek"),
		new CoverCandidateSite("CoverPeekGeometry", CoverPathConsumerId.CoverPeekOverlay, true, "lean geometry"),
		new CoverCandidateSite("CoverScoreMath", CoverPathConsumerId.CoverScoreMath, true, "PositionScore"),
		new CoverCandidateSite("CoverPositionEvaluator", CoverPathConsumerId.CoverScoreMath, true, "evaluate one"),
		new CoverCandidateSite("TacticalRouteEvaluator", CoverPathConsumerId.TacticalRouteEvaluator, true, "hop score"),
		new CoverCandidateSite("TacticalCoverToCoverPlanner", CoverPathConsumerId.TacticalRouteEvaluator, true, "cover hops"),
		new CoverCandidateSite("TacticalCoverToCoverFilter", CoverPathConsumerId.TacticalRouteEvaluator, true, "hop filter"),
		new CoverCandidateSite("TacticalMovementOverlay", CoverPathConsumerId.TacticalRouteEvaluator, true, "#14 overlay"),
		new CoverCandidateSite("TacticalArrivalMath", CoverPathConsumerId.CoverOccupancyBoard, true, "acquire disk"),
		new CoverCandidateSite("UnitAIController", CoverPathConsumerId.TacticalCoverOverlay, true, "calls overlay + zone dest"),
		new CoverCandidateSite("UnitNavMoveCommand", CoverPathConsumerId.DiagnosticC0, true, "reserved CandidateId in MOVE"),
		new CoverCandidateSite("TacticalWorld", CoverPathConsumerId.CoverCandidateBake, true, "ensure runtime"),
		new CoverCandidateSite("CoverCandidateDebugDraw", CoverPathConsumerId.CoverCandidateBake, true, "gizmo"),
		new CoverCandidateSite("CoverDiagnosticLog", CoverPathConsumerId.CoverOccupancyBoard, true, "reserve log"),
		new CoverCandidateSite("UnitActionLogBinder", CoverPathConsumerId.DiagnosticC0, true, "COVER_DESTINATION"),
		new CoverCandidateSite("UnitDiagnosticPositionConvergence", CoverPathConsumerId.DiagnosticC0, true, "DummyC0 class"),
		new CoverCandidateSite("UnitDiagnosticCoverIdentity", CoverPathConsumerId.DiagnosticC0, true, "C0 label"),
		new CoverCandidateSite("ZoneTacticalFailure", CoverPathConsumerId.DiagnosticC0, true, "legacy fallback only"),
		new CoverCandidateSite("CoverTests / *RuntimeSmoke", CoverPathConsumerId.CoverTests, false, "LEGACY_TEST_ONLY")
	};
	#endregion

	#region Public Properties
	public static IReadOnlyList<CoverPathConsumerRecord> All => s_All;

	public static IReadOnlyList<CoverC0Site> C0Sites => s_C0;

	public static IReadOnlyList<CoverCandidateSite> CandidateSites => s_Candidates;
	#endregion

	#region Public Methods
	public static bool IsDestinationState(UnitAIState _state)
	{
		return _state == UnitAIState.Attack ||
		       _state == UnitAIState.Defense ||
		       _state == UnitAIState.Search ||
		       _state == UnitAIState.Retreat ||
		       _state == UnitAIState.Flee;
	}

	public static CoverPathConsumerId DestinationConsumer(UnitAIState _state)
	{
		switch (_state)
		{
			case UnitAIState.Attack:
				return CoverPathConsumerId.Attack;
			case UnitAIState.Defense:
				return CoverPathConsumerId.Defense;
			case UnitAIState.Search:
				return CoverPathConsumerId.Search;
			case UnitAIState.Retreat:
				return CoverPathConsumerId.Retreat;
			case UnitAIState.Flee:
				return CoverPathConsumerId.Flee;
			default:
				return CoverPathConsumerId.Idle;
		}
	}

	public static CoverPathKind DestinationKind(
		UnitAIState _state,
		bool _integrationEnabled,
		bool _useCover)
	{
		if (!IsDestinationState(_state))
			return CoverPathKind.None;
		if (ZoneTacticalIntegration.IsZoneRequest(_state, _integrationEnabled, _useCover))
			return CoverPathKind.Zone;
		return CoverPathKind.Legacy;
	}

	public static CoverPathKind DestinationKind(UnitAIController _controller)
	{
		if (_controller == null)
			return CoverPathKind.None;
		if (_controller.IsZoneTacticalRequest)
			return CoverPathKind.Zone;
		if (!IsDestinationState(_controller.CurrentState))
			return CoverPathKind.None;
		return CoverPathKind.Legacy;
	}

	public static bool AllowsC0(CoverPathKind _kind)
	{
		return _kind == CoverPathKind.Legacy;
	}

	public static bool ZonePathForbidsC0 => true;

	public static bool LegacyPathCallsZoneSolver(UnitAIState _state)
	{
		return false;
	}

	public static bool TryGet(CoverPathConsumerId _id, out CoverPathConsumerRecord _record)
	{
		for (int i = 0; i < s_All.Length; i++)
		{
			if (s_All[i].Id != _id)
				continue;
			_record = s_All[i];
			return true;
		}

		_record = default;
		return false;
	}

	public static string DestinationSource(UnitAIState _state, CoverPathKind _kind)
	{
		if (_kind == CoverPathKind.Zone)
			return "ZoneDesiredPosition";
		if (_state == UnitAIState.Search)
			return "SearchEvidence";
		if (_state == UnitAIState.Idle)
			return "none";
		return "MissionPoint";
	}

	public static string FormatIndexMap()
	{
		return "COVER_PATH_MAP Attack=Zone Defense=Zone Search=Legacy Retreat=Legacy Flee=Legacy Rts=Legacy";
	}

	public static bool ZoneSolverMethodsAcceptCoverCandidate()
	{
		MethodInfo[] methods = typeof(ZonePositionSolver).GetMethods(
			BindingFlags.Public | BindingFlags.Static);
		for (int i = 0; i < methods.Length; i++)
		{
			if (methods[i].Name != "Solve")
				continue;
			ParameterInfo[] parameters = methods[i].GetParameters();
			for (int p = 0; p < parameters.Length; p++)
			{
				if (parameters[p].ParameterType == typeof(LegacyCoverCandidate) ||
				    parameters[p].ParameterType == typeof(ICoverCandidateSource))
					return true;
			}
		}

		return false;
	}

	public static bool ZoneDestinationDeclaresCandidateId()
	{
		return typeof(ZoneTacticalDestination).GetField("CandidateId") != null ||
		       typeof(ZoneTacticalDestination).GetProperty("CandidateId") != null;
	}
	#endregion
}
