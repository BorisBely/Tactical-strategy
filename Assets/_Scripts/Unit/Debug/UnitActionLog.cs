using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// File-only infantry action log. Never writes to the Unity console.
/// One file per unit plus a session timeline. See <see cref="UnitActionLogSession"/>.
/// </summary>
public static class UnitActionLog
{
	#region Constants
	public const string Spawn = "SPAWN";
	public const string Scan = "SCAN";
	public const string Vision = "VISION";
	public const string Sound = "SOUND";
	public const string Shared = "SHARED";
	public const string Select = "SELECT";
	public const string TargetSelect = "TARGET_SELECT";
	public const string TargetSwitch = "TARGET_SWITCH";
	public const string TargetClear = "TARGET_CLEAR";
	public const string TargetHold = "TARGET_HOLD";
	public const string TargetRelation = "TARGET_RELATION";
	public const string LofCheck = "LOF_CHECK";
	public const string LofState = "LOF_STATE";
	public const string SpawnSummary = "SPAWN_SUMMARY";
	public const string G6 = "G6";
	public const string Disc = "DISC";
	public const string Cadence = "CADENCE";
	public const string Gate = "GATE";
	public const string Shot = "SHOT";
	public const string ShotAttempt = "SHOT_ATTEMPT";
	public const string ShotResult = "SHOT_RESULT";
	public const string Identity = "IDENTITY";
	public const string IdentityCommit = "IDENTITY_COMMIT";
	public const string RoeChange = "ROE_CHANGE";
	public const string ReadinessDecision = "READINESS_DECISION";
	public const string NavState = "NAV_STATE";
	public const string NavStateChange = "NAV_STATE_CHANGE";
	public const string NavPassage = "NAV_PASSAGE";
	public const string NavIssue = "NAV_ISSUE";
	public const string PositionChange = "POSITION_CHANGE";
	public const string SearchTransition = "SEARCH_TRANSITION";
	public const string SearchExit = "SEARCH_EXIT";
	public const string CoverCacheSummary = "COVER_CACHE_SUMMARY";
	public const string Projectile = "PROJECTILE";
	public const string Move = "MOVE";
	public const string RouteInput = "ROUTE_INPUT";
	public const string RouteQueue = "ROUTE_QUEUE";
	public const string RouteWait = "ROUTE_WAIT";
	public const string RouteAdvance = "ROUTE_ADV";
	public const string RouteArrow = "ROUTE_ARROW";
	public const string RouteHold = "ROUTE_HOLD";
	public const string RouteAnim = "ROUTE_ANIM";
	public const string RouteTrace = "ROUTE_TRACE";
	public const string Ai = "AI";
	public const string Cmd = "CMD";
	public const string GameCmd = "GAMECMD";
	public const string Input = "INPUT";
	public const string Snap = "SNAP";
	public const string Death = "DEATH";
	public const string Threat = "THREAT";
	public const string Search = "SEARCH";
	public const string CmdPriority = "CMD_PRIORITY";
	public const string CoverQuery = "COVER_QUERY";
	public const string ZoneUsabilityCheck = "ZONE_USABILITY_CHECK";
	public const string ZoneUsabilitySummary = "ZONE_USABILITY_SUMMARY";
	public const string ZonePositionSolve = "ZONE_POSITION_SOLVE";
	public const string ExposureEvaluation = "EXPOSURE_EVALUATION";
	public const string ExposureValidation = "EXPOSURE_VALIDATION";
	public const string ExposureValidationMismatch = "EXPOSURE_VALIDATION_MISMATCH";
	public const string ZoneTacticalDestination = "ZONE_TACTICAL_DESTINATION";
	public const string ZoneReservation = "ZONE_RESERVATION";
	public const string ZonePositionLifecycle = "ZONE_POSITION_LIFECYCLE";
	public const string ZoneTacticalFailure = "ZONE_TACTICAL_FAILURE";
	public const string ZoneTacticalFallback = "ZONE_TACTICAL_FALLBACK";
	public const string LegacyCoverUse = "LEGACY_COVER_USE";
	public const string ZoneCoverUse = "ZONE_COVER_USE";
	public const string WeaponTacticalProfile = "WEAPON_TACTICAL_PROFILE";
	public const string WeaponPositionPreference = "WEAPON_POSITION_PREFERENCE";
	public const string WeaponPositionSelection = "WEAPON_POSITION_SELECTION";
	public const string RankBehaviour = "RANK_BEHAVIOUR";
	public const string RankDecision = "RANK_DECISION";
	public const string RankFallback = "RANK_FALLBACK";
	public const string RankReevaluation = "RANK_REEVALUATION";
	public const string WeaponRankPositionDecision = "WEAPON_RANK_POSITION_DECISION";
	public const string GroupCreated = "GROUP_CREATED";
	public const string GroupFormation = "GROUP_FORMATION";
	public const string GroupIntent = "GROUP_INTENT";
	public const string FormationDistribution = "FORMATION_DISTRIBUTION";
	public const string FormationBias = "FORMATION_BIAS";
	public const string GroupCohesion = "GROUP_COHESION";
	public const string GroupMovementIntent = "GROUP_MOVEMENT_INTENT";
	public const string CqbEntryContract = "CQB_ENTRY_CONTRACT";
	public const string CqbPositionDistribution = "CQB_POSITION_DISTRIBUTION";
	public const string WoundStateChange = "WOUND_STATE_CHANGE";
	public const string WoundSafetySelect = "WOUND_SAFETY_SELECT";
	public const string WoundSafetyReject = "WOUND_SAFETY_REJECT";
	public const string WoundSafetyMoveRequest = "WOUND_SAFETY_MOVE_REQUEST";
	public const string LegacyBoundary = "LEGACY_COVER_BOUNDARY";
	public const string SurfaceDistribution = "SURFACE_DISTRIBUTION";
	public const string SurfaceDistributionSummary = "SURFACE_DISTRIBUTION_SUMMARY";
	public const string SurfaceEndEvaluation = "SURFACE_END_EVALUATION";
	public const string SharedGeometry = "SHARED_GEOMETRY";
	public const string ZonePositionResolveRequest = "ZONE_POSITION_RESOLVE_REQUEST";
	public const string ZonePositionSolveSummary = "ZONE_POSITION_SOLVE_SUMMARY";
	public const string NavTransition = "NAV_TRANSITION";
	public const string NavInvalidCompletion = "NAV_INVALID_COMPLETION";
	public const string CoverDestination = "COVER_DESTINATION";
	public const string MoveRequest = "MOVE_REQUEST";
	public const string PositionState = "POSITION_STATE";
	public const string PositionAcquire = "POSITION_ACQUIRE";
	public const string NavReset = "NAV_RESET";
	public const string ArrivalFailure = "ARRIVAL_FAILURE";
	public const string SpatialConvergence = "SPATIAL_CONVERGENCE";
	public const string CombatRange = "COMBAT_RANGE";
	public const string CoverCache = "COVER_CACHE";
	public const string LegacyCoverCandidate = "COVER_CANDIDATE";
	public const string PositionScore = "POSITION_SCORE";
	public const string PositionSelect = "POSITION_SELECT";
	public const string PositionSwitch = "POSITION_SWITCH";
	public const string PositionDecision = "POSITION_DECISION";
	public const string PositionReservation = "POSITION_RESERVATION";
	public const string EmergencyCover = "EMERGENCY_COVER";
	public const string Peek = "PEEK";
	public const string Lean = "LEAN";
	public const string RouteQuery = "ROUTE_QUERY";
	public const string RouteDecision = "ROUTE_DECISION";
	public const string RouteCandidate = "ROUTE_CANDIDATE";
	public const string RouteScore = "ROUTE_SCORE";
	public const string RouteSelect = "ROUTE_SELECT";
	public const string RouteReplan = "ROUTE_REPLAN";
	public const string RouteEvent = "ROUTE_EVENT";
	public const string ReplanCheck = "REPLAN_CHECK";
	public const string RouteArrival = "ROUTE_ARRIVAL";
	public const string RoutePlan = "ROUTE_PLAN";
	public const string RouteHop = "ROUTE_HOP";
	public const string CoverHop = "COVER_HOP";
	public const string ExposureProfile = "EXPOSURE_PROFILE";
	public const string UnderFire = "UNDER_FIRE";
	public const string UnderFireShot = "UNDER_FIRE_SHOT";
	public const string SuppressionStimulus = "SUPPRESSION_STIMULUS";
	public const string SuppressionChange = "SUPPRESSION_CHANGE";
	public const string SuppressionDecay = "SUPPRESSION_DECAY";
	public const string Arrival = "ARRIVAL";
	public const string PositionRelease = "POSITION_RELEASE";
	public const string CoverState = "COVER_STATE";
	public const string CoverDecision = "COVER_DECISION";
	public const string CoverRef = "COVER_REF";
	public const string CoverInvalid = "COVER_INVALID";
	public const string CoverHeartbeat = "COVER_HEARTBEAT";
	public const string MoveCover = "MOVE_COVER";
	public const string AiTransition = "AI_TRANSITION";
	public const string Life = "LIFE";
	public const string MovingLean = "MOVING_LEAN";
	public const string MovingLeanExit = "MOVING_LEAN_EXIT";
	public const string TacticalLod = "TACTICAL_LOD";
	public const string TacticalScheduler = "TACTICAL_SCHEDULER";
	public const string Readiness = "READINESS";
	public const string ReadinessPose = "READINESS_POSE";
	public const string ReadinessEvent = "READINESS_EVENT";
	public const string ReadinessTransition = "READINESS_TRANSITION";
	public const string ReadinessDecay = "READINESS_DECAY";
	public const string ArmFatigue = "ARM_FATIGUE";
	public const string ArmFatigueEffect = "ARM_FATIGUE_EFFECT";
	public const string ReadinessEffect = "READINESS_EFFECT";
	public const string ThreatDirection = "THREAT_DIRECTION";
	public const string ThreatDirectionUpdate = "THREAT_DIRECTION_UPDATE";
	public const string CoverDirection = "COVER_DIRECTION";
	public const string FacingDirection = "FACING_DIRECTION";
	public const string TacticalPosition = "TACTICAL_POSITION";
	public const string ThreatDirectionChanged = "THREAT_DIRECTION_CHANGED";
	public const string FacingUpdate = "FACING_UPDATE";
	public const string CoverThreatFit = "COVER_THREAT_FIT";
	public const string ThreatReposition = "THREAT_REPOSITION";
	#endregion

	#region Public Properties
	public static bool Enabled => UnitActionLogSession.IsEnabled;
	#endregion

	#region Public Methods
	public static void Write(Component _actor, string _channel, string _payload)
	{
		if (!Enabled)
			return;
		UnitActionLogSession.WriteActor(_actor, _channel, _payload);
	}

	public static void Timeline(string _channel, string _payload)
	{
		if (!Enabled)
			return;
		UnitActionLogSession.WriteTimeline(_channel, _payload);
	}

	public static string Slot(Component _component)
	{
		return UnitActionLogIdentity.Slot(_component);
	}

	public static string Slot(Transform _transform)
	{
		return UnitActionLogIdentity.Slot(_transform);
	}

	public static string Vec(Vector3 _value)
	{
		return string.Format(
			CultureInfo.InvariantCulture,
			"({0:0.0}, {1:0.0}, {2:0.0})",
			_value.x,
			_value.y,
			_value.z);
	}

	public static string TimeNow()
	{
		return Time.time.ToString("0.000", CultureInfo.InvariantCulture);
	}

	public static string F1(float _value)
	{
		return _value.ToString("0.0", CultureInfo.InvariantCulture);
	}

	public static string F2(float _value)
	{
		return _value.ToString("0.00", CultureInfo.InvariantCulture);
	}

	public static string F3(float _value)
	{
		return _value.ToString("0.000", CultureInfo.InvariantCulture);
	}

	public static string ContactLine(PerceivedContact _contact)
	{
		if (_contact == null || _contact.Target == null)
			return "tgt=?";

		DetectionEvaluation e = _contact.CurrentEvaluation;
		bool hasAim = _contact.LastObservation.HasAimPoint && _contact.ObservationState == ObservationState.Observed;
		StringBuilder builder = SharedScratch.Clear();
		builder.Append("tgt=").Append(Slot(_contact.Target));
		builder.Append(" obs=").Append(_contact.ObservationState);
		builder.Append(" det=").Append(_contact.State);
		builder.Append(" Q=").Append(F3(e.VisibilityQuality));
		builder.Append(" D=").Append(F2(e.DistanceFactor));
		builder.Append(" F=").Append(F2(e.FovFactor));
		builder.Append(" E=").Append(F2(e.ExposureFactor));
		builder.Append(" M=").Append(F2(e.MovementFactor));
		builder.Append(" id=").Append(_contact.Identity);
		builder.Append(" idC=").Append(F2(_contact.IdentityConfidence));
		builder.Append(" rel=").Append(_contact.Relationship);
		builder.Append(" threat=").Append(_contact.Threat);
		builder.Append(" lastKnown=").Append(Vec(_contact.LastKnownPosition));
		builder.Append(" aim=").Append(hasAim ? "1" : "0");
		if (hasAim)
			builder.Append(" aimPt=").Append(Vec(_contact.LastObservation.AimPoint));
		builder.Append(" p=").Append(F2(_contact.DetectionProgress));
		float angle = Mathf.Abs(_contact.LastObservation.FovOffsetDegrees);
		float attMul = AttentionMath.EvaluateMultiplier(angle);
		builder.Append(" angle=").Append(angle.ToString("0.0", CultureInfo.InvariantCulture));
		builder.Append(" att=").Append(AttentionMath.EvaluateBand(angle));
		builder.Append(" attMul=").Append(attMul.ToString("0.0", CultureInfo.InvariantCulture));
		builder.Append(" memC=").Append(F2(_contact.LastSeenConfidence));
		if (_contact.SoundConfidence > 0f)
			builder.Append(" sound=").Append(F2(_contact.SoundConfidence));
		if (_contact.SharedConfidence > 0f)
			builder.Append(" shared=").Append(F2(_contact.SharedConfidence));
		return builder.ToString();
	}

	public static string CompactContact(PerceivedContact _contact)
	{
		if (_contact == null || _contact.Target == null)
			return "?";
		return Slot(_contact.Target) + ":" + _contact.ObservationState + "/" + _contact.State + "/" +
		       _contact.Identity + "/Q" + F2(_contact.VisibilityQuality);
	}

	public static string AgentPath(NavMeshAgent _agent)
	{
		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return "none";
		if (_agent.pathPending)
			return "pending";
		return _agent.pathStatus.ToString();
	}

	public static string AgentRemaining(NavMeshAgent _agent)
	{
		if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
			return "-";
		if (!_agent.hasPath && !_agent.pathPending)
			return "-";
		float remaining = _agent.remainingDistance;
		return float.IsPositiveInfinity(remaining) ? "inf" : F1(remaining);
	}
	#endregion

	#region Nested
	private static class SharedScratch
	{
		[System.ThreadStatic]
		private static StringBuilder s_Builder;

		public static StringBuilder Clear()
		{
			if (s_Builder == null)
				s_Builder = new StringBuilder(256);
			else
				s_Builder.Length = 0;
			return s_Builder;
		}
	}
	#endregion
}
