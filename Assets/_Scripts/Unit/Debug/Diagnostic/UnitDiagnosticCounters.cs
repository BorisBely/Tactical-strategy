using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// Session diagnostic counters written into <c>_index.txt</c> on Play exit.
/// </summary>
public static class UnitDiagnosticCounters
{
	#region Constants
	public const string TimeToIdentity = "timeToIdentity";
	public const string TimeToFirstFire = "timeToFirstFire";
	public const string TargetHoldTime = "targetHoldTime";
	public const string PositionHoldTime = "positionHoldTime";
	public const string SearchDuration = "searchDuration";
	public const string NavigationCompletionLatency = "navigationCompletionLatency";
	public const string LofSuppressedDuration = "lofSuppressedDuration";
	public const string DistAtFirstFireCandidate = "distAtFirstFireCandidate";
	public const string DistAtFirstLos = "distAtFirstLos";
	public const string DistAtFirstAim = "distAtFirstAim";
	public const string DistAtFirstGate = "distAtFirstGate";
	public const string DistAtFirstShot = "distAtFirstShot";
	public const string NearestAllyDistance = "nearestAllyDistance";
	#endregion

	#region Nested
	private sealed class IntBag
	{
		public readonly Dictionary<string, int> Values = new Dictionary<string, int>(32);

		public void Add(string _key, int _delta = 1)
		{
			if (string.IsNullOrEmpty(_key))
				return;
			Values.TryGetValue(_key, out int current);
			Values[_key] = current + _delta;
		}

		public int Get(string _key)
		{
			return Values.TryGetValue(_key, out int value) ? value : 0;
		}
	}
	#endregion

	#region Private Fields
	private static readonly IntBag s_Target = new IntBag();
	private static readonly IntBag s_Identity = new IntBag();
	private static readonly IntBag s_Roe = new IntBag();
	private static readonly IntBag s_G6 = new IntBag();
	private static readonly IntBag s_Gate = new IntBag();
	private static readonly IntBag s_Shot = new IntBag();
	private static readonly IntBag s_Search = new IntBag();
	private static readonly IntBag s_Nav = new IntBag();
	private static readonly IntBag s_Position = new IntBag();
	private static readonly IntBag s_Lof = new IntBag();
	private static readonly IntBag s_Movement = new IntBag();
	private static readonly IntBag s_Arrival = new IntBag();
	private static readonly IntBag s_Spatial = new IntBag();
	private static readonly IntBag s_CoverQuery = new IntBag();
	private static readonly IntBag s_Zone = new IntBag();
	private static readonly IntBag s_Threat = new IntBag();
	private static readonly Dictionary<string, List<float>> s_Samples = new Dictionary<string, List<float>>(8);
	private static float s_SessionStart = -1f;
	#endregion

	#region Public Methods
	public static void Reset()
	{
		s_Target.Values.Clear();
		s_Identity.Values.Clear();
		s_Roe.Values.Clear();
		s_G6.Values.Clear();
		s_Gate.Values.Clear();
		s_Shot.Values.Clear();
		s_Search.Values.Clear();
		s_Nav.Values.Clear();
		s_Position.Values.Clear();
		s_Lof.Values.Clear();
		s_Movement.Values.Clear();
		s_Arrival.Values.Clear();
		s_Spatial.Values.Clear();
		s_CoverQuery.Values.Clear();
		s_Zone.Values.Clear();
		s_Threat.Values.Clear();
		s_Samples.Clear();
		s_SessionStart = -1f;
		UnitDiagnosticZoneUsability.Reset();
		CoverPathUseLog.Reset();
	}

	public static void NoteSessionStart(float _time)
	{
		if (s_SessionStart < 0f)
			s_SessionStart = _time;
		if (!s_Zone.Values.ContainsKey("ExpectedOpeningIntegration"))
			NoteOpeningIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWindowIntegration"))
			NoteWindowIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedFacingIntegration"))
			NoteFacingIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedExposureIntegration"))
			NoteExposureIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedSurfaceEndIntegration"))
			NoteSurfaceEndIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedSharedGeometryIntegration"))
			NoteSharedGeometryIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedEventDrivenIntegration"))
			NoteEventDrivenIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedExposureValidationIntegration"))
			NoteExposureValidationIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneTacticalIntegration"))
			NoteZoneTacticalIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneReservationIntegration"))
			NoteZoneReservationIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedSurfaceDistributionIntegration"))
			NoteSurfaceDistributionIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneLifecycleIntegration"))
			NoteZoneLifecycleIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneFailureIntegration"))
			NoteZoneFailureIntegration(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneFallbackPolicy"))
			NoteZoneFallbackPolicy(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedCoverPathInventory"))
			NoteCoverPathInventory(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedLegacyBoundary"))
			NoteLegacyBoundary(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedZoneProductionPath"))
			NoteZoneProductionPath(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWeaponTacticalProfileIntegration"))
			NoteWeaponTacticalProfile(0, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWeaponTacticalIntegration"))
			NoteWeaponTacticalIntegration(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedRankBehaviour"))
			NoteRankBehaviour(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedRankDecision"))
			NoteRankDecision(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedRankFallback"))
			NoteRankFallback(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWeaponRankPositionDecision"))
			NoteWeaponRankPositionDecision(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedGroupContract"))
			NoteGroupContract(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedFormationDistribution"))
			NoteFormationDistribution(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedFormationBias"))
			NoteFormationBias(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedGroupCohesion"))
			NoteGroupCohesion(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedCqbEntryContract"))
			NoteCqbEntryContract(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedCqbPositionDistribution"))
			NoteCqbPositionDistribution(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWoundIntegration"))
			NoteWoundIntegration(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedUnderFire"))
			NoteUnderFire(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedSuppression"))
			NoteSuppression(1, 0);
		if (!s_Zone.Values.ContainsKey("ExpectedWoundSafety"))
			NoteWoundSafety(1, 0);
	}

	public static void NoteOpeningZones(int _openingZones)
	{
		s_Zone.Values["OpeningZones"] = _openingZones < 0 ? 0 : _openingZones;
	}

	public static void NoteWindowZones(int _windowZones)
	{
		s_Zone.Values["WindowZones"] = _windowZones < 0 ? 0 : _windowZones;
	}

	public static void NoteWindowIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWindowIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWindowIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void AddTarget(string _key)
	{
		s_Target.Add(_key);
	}

	public static void AddIdentity(string _key)
	{
		s_Identity.Add(_key);
	}

	public static void AddRoe(string _key)
	{
		s_Roe.Add(_key);
	}

	public static void AddG6(string _key)
	{
		s_G6.Add(_key);
	}

	public static void AddGate(string _key)
	{
		s_Gate.Add(_key);
	}

	public static void AddShot(string _key)
	{
		s_Shot.Add(_key);
	}

	public static void AddSearch(string _key)
	{
		s_Search.Add(_key);
	}

	public static void AddNav(string _key)
	{
		s_Nav.Add(_key);
	}

	public static void AddPosition(string _key)
	{
		s_Position.Add(_key);
	}

	public static void AddLof(string _key)
	{
		s_Lof.Add(_key);
	}

	public static void AddMovement(string _key)
	{
		s_Movement.Add(_key);
	}

	public static void AddArrival(string _key)
	{
		s_Arrival.Add(_key);
	}

	public static void AddSpatial(string _key)
	{
		s_Spatial.Add(_key);
	}

	public static void AddCoverQuery(string _key)
	{
		s_CoverQuery.Add(_key);
	}

	public static void AddZone(string _key)
	{
		s_Zone.Add(_key);
	}

	/// <summary>
	/// #14C Threat Direction counters. resolves = knowledge commits, notifications = incoming
	/// stimulus attempts (resolves &lt;&lt; notifications under bursts = event-driven / coalesced).
	/// </summary>
	public static void AddThreat(string _key)
	{
		s_Threat.Add(_key);
	}

	public static int GetThreat(string _key)
	{
		return s_Threat.Get(_key);
	}

	/// <summary>
	/// #14C tripwire: a threat-direction change attempted outside the knowledge contract
	/// (Move / Facing / Fire / Aim / Zone geometry). Must stay 0.
	/// </summary>
	public static void AddThreatViolation(string _reason)
	{
		s_Threat.Add("Violation_" + _reason);
		s_Threat.Add("Violations");
	}

	public static int GetZone(string _key)
	{
		return s_Zone.Get(_key);
	}

	public static void NoteArenaZoneIntegrationExpected()
	{
		if (s_Zone.Get("ExpectedZoneTacticalIntegration") < 1)
			NoteZoneTacticalIntegration(1, s_Zone.Get("ActualZoneTacticalIntegration"));
		if (s_Zone.Get("ExpectedZoneReservationIntegration") < 1)
			NoteZoneReservationIntegration(1, s_Zone.Get("ActualZoneReservationIntegration"));
		if (s_Zone.Get("ExpectedZoneLifecycleIntegration") < 1)
			NoteZoneLifecycleIntegration(1, s_Zone.Get("ActualZoneLifecycleIntegration"));
		if (s_Zone.Get("ExpectedLegacyBoundary") < 1)
			NoteLegacyBoundary(1, s_Zone.Get("ActualLegacyBoundary"));
		NoteArenaCoverPathInventory();
	}

	public static void NoteArenaLegacyBoundaryActual()
	{
		int expected = s_Zone.Get("ExpectedLegacyBoundary");
		if (expected < 1)
			expected = 1;
		NoteLegacyBoundary(expected, 1);
	}

	public static void NoteArenaZoneTacticalActual()
	{
		int expected = s_Zone.Get("ExpectedZoneTacticalIntegration");
		if (expected < 1)
			expected = 1;
		NoteZoneTacticalIntegration(expected, 1);
	}

	public static void NoteArenaZoneReservationActual()
	{
		int expected = s_Zone.Get("ExpectedZoneReservationIntegration");
		if (expected < 1)
			expected = 1;
		NoteZoneReservationIntegration(expected, 1);
	}

	public static void NoteArenaZoneLifecycleActual()
	{
		int expected = s_Zone.Get("ExpectedZoneLifecycleIntegration");
		if (expected < 1)
			expected = 1;
		NoteZoneLifecycleIntegration(expected, 1);
	}

	public static void NoteFacingIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedFacingIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualFacingIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteExposureIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedExposureIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualExposureIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteSurfaceEndIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedSurfaceEndIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualSurfaceEndIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteSharedGeometryIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedSharedGeometryIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualSharedGeometryIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteEventDrivenIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedEventDrivenIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualEventDrivenIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteExposureValidationIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedExposureValidationIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualExposureValidationIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneTacticalIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneTacticalIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneTacticalIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneReservationIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneReservationIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneReservationIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteSurfaceDistributionIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedSurfaceDistributionIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualSurfaceDistributionIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneLifecycleIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneLifecycleIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneLifecycleIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneFailureIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneFailureIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneFailureIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneFallbackPolicy(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneFallbackPolicy"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneFallbackPolicy"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteCoverPathInventory(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedCoverPathInventory"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualCoverPathInventory"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteArenaCoverPathInventory()
	{
		if (s_Zone.Get("ExpectedCoverPathInventory") < 1)
			NoteCoverPathInventory(1, s_Zone.Get("ActualCoverPathInventory"));
	}

	public static void NoteArenaCoverPathActual()
	{
		int expected = s_Zone.Get("ExpectedCoverPathInventory");
		if (expected < 1)
			expected = 1;
		NoteCoverPathInventory(expected, 1);
	}

	public static void NoteLegacyBoundary(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedLegacyBoundary"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualLegacyBoundary"] = _actual < 0 ? 0 : _actual;
	}

	public static void AddCoverPath(CoverPathConsumerId _consumer, CoverPathKind _kind)
	{
		if (_kind == CoverPathKind.Zone)
		{
			s_Zone.Add("CoverPathZone");
			if (_consumer == CoverPathConsumerId.Attack)
				s_Zone.Add("CoverPathZoneAttack");
			else if (_consumer == CoverPathConsumerId.Defense)
				s_Zone.Add("CoverPathZoneDefense");
		}
		else if (_kind == CoverPathKind.Legacy)
		{
			s_Zone.Add("CoverPathLegacy");
			if (_consumer == CoverPathConsumerId.Search)
				s_Zone.Add("CoverPathLegacySearch");
			else if (_consumer == CoverPathConsumerId.Retreat)
				s_Zone.Add("CoverPathLegacyRetreat");
			else if (_consumer == CoverPathConsumerId.Flee)
				s_Zone.Add("CoverPathLegacyFlee");
			else if (_consumer == CoverPathConsumerId.RtsMove)
				s_Zone.Add("CoverPathLegacyRts");
		}

		NoteArenaCoverPathActual();
	}

	public static void NoteC0Kind(string _kind)
	{
		if (_kind == "LegacyMissionDestination")
			s_Position.Add("C0LegacyMissionDestination");
		else if (_kind == "ZoneFallback")
			s_Position.Add("C0ZoneFallback");
		else if (_kind == "ExplicitRequestedFallback")
			s_Position.Add("C0ExplicitRequestedFallback");
		else if (_kind == "ZoneIntegrated")
			s_Position.Add("C0ZoneIntegrated");
		else if (_kind == "Unknown")
			s_Position.Add("C0Unknown");
	}

	/// <summary>
	/// #13.2G.5 C0 producer classification. Zone = C0 produced on the zone path (forbidden, must be 0).
	/// Legacy = C0 on an allowed legacy consumer. ExplicitFallback = C0 via explicit fallback policy.
	/// Unknown = unclassified C0 producer (forbidden, must be 0).
	/// </summary>
	public static void NoteC0Producer(string _producer)
	{
		if (_producer == "Zone")
			s_Position.Add("C0ProduceZone");
		else if (_producer == "Legacy")
			s_Position.Add("C0ProduceLegacy");
		else if (_producer == "ExplicitFallback")
			s_Position.Add("C0ProduceExplicitFallback");
		else if (_producer == "Unknown")
			s_Position.Add("C0ProduceUnknown");
	}

	/// <summary>
	/// #13.2G.5 POSITION_PRODUCTION_PATHS. Counts issued MOVE_REQUEST destinations by path.
	/// Zone is the single canonical production path. Legacy is allowed only for
	/// Search/Retreat/Flee/RTS. Unknown is forbidden.
	/// </summary>
	public static void NoteProductionPath(PositionProductionPath _path)
	{
		if (_path == PositionProductionPath.Zone)
			s_Zone.Add("ProductionPathZone");
		else if (_path == PositionProductionPath.Legacy)
			s_Zone.Add("ProductionPathLegacy");
		else
			s_Zone.Add("ProductionPathUnknown");
		int expected = s_Zone.Values.ContainsKey("ExpectedZoneProductionPath")
			? s_Zone.Get("ExpectedZoneProductionPath")
			: 1;
		NoteZoneProductionPath(expected, s_Zone.Get("ProductionPathUnknown") == 0 ? 1 : 0);
	}

	/// <summary>
	/// #13.2G.6 Final Migration Freeze. Expected = 1 canonical production path.
	/// Actual = 1 while no unclassified MOVE_REQUEST destination was issued.
	/// </summary>
	public static void NoteZoneProductionPath(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedZoneProductionPath"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualZoneProductionPath"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteOpeningIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedOpeningIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualOpeningIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteZoneCensus(int _zones, int _usable)
	{
		s_Zone.Values["zones"] = _zones;
		s_Zone.Values["usable"] = _usable;
	}

	public static void AddZoneReason(bool _usable, DiagnosticZoneUnusableReason _reason)
	{
		if (_usable)
			return;
		switch (_reason)
		{
			case DiagnosticZoneUnusableReason.NoNavMesh:
				s_Zone.Add("NoNavMesh");
				break;
			case DiagnosticZoneUnusableReason.NoCapsuleFit:
				s_Zone.Add("NoCapsuleFit");
				break;
			case DiagnosticZoneUnusableReason.NoClearance:
				s_Zone.Add("NoClearance");
				break;
			default:
				s_Zone.Add("Other");
				break;
		}
	}

	public static void AddSample(string _name, float _value)
	{
		if (string.IsNullOrEmpty(_name) || float.IsNaN(_value) || float.IsInfinity(_value) || _value < 0f)
			return;
		if (!s_Samples.TryGetValue(_name, out List<float> list))
		{
			list = new List<float>(64);
			s_Samples[_name] = list;
		}

		list.Add(_value);
	}

	public static int GetTarget(string _key)
	{
		return s_Target.Get(_key);
	}

	public static int GetG6(string _key)
	{
		return s_G6.Get(_key);
	}

	public static int GetGate(string _key)
	{
		return s_Gate.Get(_key);
	}

	public static int GetMovement(string _key)
	{
		return s_Movement.Get(_key);
	}

	public static int GetRoe(string _key)
	{
		return s_Roe.Get(_key);
	}

	public static int GetShot(string _key)
	{
		return s_Shot.Get(_key);
	}

	public static int GetNav(string _key)
	{
		return s_Nav.Get(_key);
	}

	public static int GetPosition(string _key)
	{
		return s_Position.Get(_key);
	}

	public static string FormatIndexBlock()
	{
		var builder = new StringBuilder(2048);
		builder.AppendLine();
		builder.AppendLine("# diagnostic session summary");
		builder.AppendLine("sid=" + UnitDiagnosticIdFactory.SessionId);
		AppendGroup(builder, "TARGET", s_Target, "selections", "Keep", "Switch", "Clear", "switches", "AICombatMismatch");
		AppendDerivedPerMinute(builder, "switchesPerMinute", s_Target.Get("switches"));
		AppendGroup(
			builder,
			"TARGET_PERSISTENCE",
			s_Target,
			"Hold",
			"TargetPingPong",
			"LoFSuppressedHold",
			"LoFSuppressedClear",
			"InitialSelectInvisible",
			"InitialSelectInvisibleWhileCurrent");
		AppendGroup(builder, "IDENTITY", s_Identity, "UnknownObserved", "IdentityCommits");
		AppendGroup(builder, "ROE", s_Roe, "denied", "allowed", "UnknownNotAllowed", "NoContact");
		AppendGroup(builder, "G6", s_G6, "Ignore", "Track", "Aim", "Fire");
		AppendGroup(builder, "GATE", s_Gate, "NotAimed", "NoVisibleTarget", "ExpectedNoVisibleTarget", "InvalidNoVisibleTarget", "NoWeapon", "FriendlyBlock", "Success");
		AppendGroup(builder, "SHOT", s_Shot, "attempts", "targetHits", "worldHits", "otherHits");
		AppendGroup(builder, "SEARCH", s_Search, "starts", "exits", "pingPong");
		AppendDerivedPerMinute(builder, "SearchStartRate", s_Search.Get("starts"));
		AppendDerivedPerMinute(builder, "SearchAbortRate", s_Search.Get("exits"));
		AppendGroup(
			builder,
			"NAV",
			s_Nav,
			"PathStarted",
			"PathComplete",
			"PathCompleteInf",
			"ArrivalEligible",
			"Reached",
			"InvalidCompletion",
			"remainingInf",
			"invalidNavigationState",
			"NoPath");
		AppendPassage(builder);
		AppendNavIssue(builder);
		AppendGroup(
			builder,
			"MOVEMENT",
			s_Movement,
			"Commanded",
			"Destination",
			"PathStarted",
			"PathComplete",
			"Reached",
			"ArrivalCheck",
			"OutOfTolerance");
		AppendGroup(
			builder,
			"POSITION",
			s_Position,
			"NoZone",
			"NoUsablePosition",
			"DesiredPosition",
			"DesiredFacing",
			"CoverRequest",
			"Candidate",
			"Selected",
			"Acquired",
			"Occupied",
			"PositionAcquire",
			"DummyC0",
			"DestOnly",
			"RealCoverSlot",
			"Requested",
			"Reserved",
			"Approaching",
			"NavReached",
			"Reached",
			"Released",
			"Invalidated");
		AppendGroup(
			builder,
			"COVER",
			s_CoverQuery,
			"NoZone",
			"LegacyPoints_NoZoneBake",
			"ZoneExists_NoUsablePosition",
			"LegacyPointPath",
			"ZoneExists",
			"NoCandidateSource",
			"NoRuntimePosition");
		AppendGroup(
			builder,
			"ZONE",
			s_Zone,
			"zones",
			"usable",
			"NoNavMesh",
			"NoCapsuleFit",
			"NoClearance",
			"Other");
		AppendOpening(builder);
		AppendWindow(builder);
		AppendFacing(builder);
		AppendExposure(builder);
		AppendSurfaceEnd(builder);
		AppendSharedGeometry(builder);
		AppendEventDriven(builder);
		AppendExposureValidation(builder);
		AppendZoneTactical(builder);
		AppendZoneReservation(builder);
		AppendSurfaceDistribution(builder);
		AppendZoneLifecycle(builder);
		AppendZoneFailure(builder);
		AppendZoneRequest(builder);
		AppendCoverPath(builder);
		AppendLegacyBoundary(builder);
		AppendC0(builder);
		AppendProductionPath(builder);
		AppendThreatDirection(builder);
		AppendWeaponTacticalProfile(builder);
		AppendWeaponTacticalIntegration(builder);
		AppendRankBehaviour(builder);
		AppendRankDecision(builder);
		AppendRankFallback(builder);
		AppendWeaponRankPositionDecision(builder);
		AppendGroupContract(builder);
		AppendFormationDistribution(builder);
		AppendFormationBias(builder);
		AppendGroupCohesion(builder);
		AppendCqbEntryContract(builder);
		AppendCqbPositionDistribution(builder);
		AppendWoundIntegration(builder);
		AppendUnderFire(builder);
		AppendSuppression(builder);
		AppendWoundSafety(builder);
		AppendGroup(
			builder,
			"ARRIVAL",
			s_Arrival,
			"NoPath",
			"InvalidPath",
			"DestinationChanged",
			"TargetChanged",
			"CommandChanged",
			"DistanceTooLarge",
			"RemainingInf",
			"AgentStopped",
			"LifeGate",
			"CoverInvalid",
			"ReservationLost",
			"Unknown");
		AppendGroup(
			builder,
			"SPATIAL",
			s_Spatial,
			"SameDestination",
			"SameMissionPoint",
			"SameCover",
			"OnFireRay",
			"AlliesWithin1m",
			"AlliesWithin2m",
			"DestinationNearEnemy");
		AppendGroup(
			builder,
			"COMBAT",
			s_Shot,
			"attempts",
			"targetHits",
			"worldHits",
			"otherHits");
		AppendGroup(
			builder,
			"LOF",
			s_Lof,
			"checks",
			"Clear",
			"Suppressed",
			"RealBlocker",
			"TransientBlocker",
			"SelfCollider",
			"WorldGeometry",
			"SampleSceneGeometry",
			"MaskError",
			"BlockerInvalid",
			"Unknown");
		builder.AppendLine("PERCENTILE");
		AppendPercentile(builder, TimeToIdentity);
		AppendPercentile(builder, TimeToFirstFire);
		AppendPercentile(builder, TargetHoldTime);
		AppendPercentile(builder, PositionHoldTime);
		AppendPercentile(builder, SearchDuration);
		AppendPercentile(builder, NavigationCompletionLatency);
		AppendPercentile(builder, LofSuppressedDuration);
		AppendPercentile(builder, DistAtFirstFireCandidate);
		AppendPercentile(builder, DistAtFirstLos);
		AppendPercentile(builder, DistAtFirstAim);
		AppendPercentile(builder, DistAtFirstGate);
		AppendPercentile(builder, DistAtFirstShot);
		AppendPercentile(builder, NearestAllyDistance);
		return builder.ToString();
	}

	[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
	}
	#endregion

	#region Private Methods
	private static void AppendGroup(StringBuilder _builder, string _title, IntBag _bag, params string[] _keys)
	{
		_builder.Append(_title);
		for (int i = 0; i < _keys.Length; i++)
			_builder.Append(' ').Append(_keys[i]).Append('=').Append(_bag.Get(_keys[i]));
		_builder.AppendLine();
	}

	private static void AppendPassage(StringBuilder _builder)
	{
		_builder.Append("NAV_PASSAGE");
		_builder.Append(" enter=").Append(s_Nav.Get("PassageEnter"));
		_builder.Append(" stall=").Append(s_Nav.Get("PassageStall"));
		_builder.Append(" pendingSolve=").Append(s_Nav.Get("PassagePendingSolve"));
		_builder.Append(" corner=").Append(s_Nav.Get("PassageCorner"));
		_builder.Append(" exit=").Append(s_Nav.Get("PassageExit"));
		_builder.Append(" sample=").Append(s_Nav.Get("PassageSample"));
		_builder.AppendLine();
	}

	private static void AppendNavIssue(StringBuilder _builder)
	{
		_builder.Append("NAV_PATH_REISSUE");
		_builder.Append(" issue=").Append(s_Nav.Get("PathIssue"));
		_builder.Append(" issued=").Append(s_Nav.Get("PathIssued"));
		_builder.Append(" reset=").Append(s_Nav.Get("PathReset"));
		_builder.Append(" setDestination=").Append(s_Nav.Get("PathSetDestination"));
		_builder.Append(" coalesce=").Append(s_Nav.Get("PathCoalesce"));
		_builder.AppendLine();
		_builder.Append("NAV_PENDING pending=").Append(s_Nav.Get("PathPending"));
		_builder.AppendLine();
		_builder.Append("NAV_PENDING_REISSUE PendingReissue=").Append(s_Nav.Get("PendingReissue"));
		_builder.AppendLine();
		_builder.Append("NAV_STALL stall=").Append(s_Nav.Get("PassageStall"));
		_builder.Append(" pendingSolve=").Append(s_Nav.Get("PassagePendingSolve"));
		_builder.AppendLine();
		_builder.Append("NAV_REMAINING_UNKNOWN count=").Append(s_Nav.Get("RemainingUnknown"));
		_builder.AppendLine();
	}

	private static void AppendOpening(StringBuilder _builder)
	{
		_builder.Append("OPENING");
		_builder.Append(" zones=").Append(s_Zone.Get("OpeningZones"));
		_builder.Append(" solves=").Append(s_Zone.Get("OpeningSolve"));
		_builder.Append(" success=").Append(s_Zone.Get("OpeningSuccess"));
		_builder.Append(" noPosition=").Append(s_Zone.Get("OpeningNoPosition"));
		_builder.Append(" noNavMesh=").Append(s_Zone.Get("OpeningNoNavMesh"));
		_builder.Append(" noUnitFit=").Append(s_Zone.Get("OpeningNoUnitFit"));
		_builder.Append(" ExpectedOpeningIntegration=").Append(s_Zone.Get("ExpectedOpeningIntegration"));
		_builder.Append(" ActualOpeningIntegration=").Append(s_Zone.Get("ActualOpeningIntegration"));
		_builder.AppendLine();
	}

	private static void AppendWindow(StringBuilder _builder)
	{
		_builder.Append("WINDOW");
		_builder.Append(" zones=").Append(s_Zone.Get("WindowZones"));
		_builder.Append(" solves=").Append(s_Zone.Get("WindowSolve"));
		_builder.Append(" success=").Append(s_Zone.Get("WindowSuccess"));
		_builder.Append(" noPosition=").Append(s_Zone.Get("WindowNoPosition"));
		_builder.Append(" noNavMesh=").Append(s_Zone.Get("WindowNoNavMesh"));
		_builder.Append(" noUnitFit=").Append(s_Zone.Get("WindowNoUnitFit"));
		_builder.Append(" ExpectedWindowIntegration=").Append(s_Zone.Get("ExpectedWindowIntegration"));
		_builder.Append(" ActualWindowIntegration=").Append(s_Zone.Get("ActualWindowIntegration"));
		_builder.AppendLine();
	}

	private static void AppendFacing(StringBuilder _builder)
	{
		_builder.Append("FACING");
		_builder.Append(" solves=").Append(s_Zone.Get("FacingSolve"));
		_builder.Append(" ExpectedFacingIntegration=").Append(s_Zone.Get("ExpectedFacingIntegration"));
		_builder.Append(" ActualFacingIntegration=").Append(s_Zone.Get("ActualFacingIntegration"));
		_builder.AppendLine();
	}

	private static void AppendExposure(StringBuilder _builder)
	{
		_builder.Append("EXPOSURE");
		_builder.Append(" solves=").Append(s_Zone.Get("ExposureSolve"));
		_builder.Append(" ExpectedExposureIntegration=").Append(s_Zone.Get("ExpectedExposureIntegration"));
		_builder.Append(" ActualExposureIntegration=").Append(s_Zone.Get("ActualExposureIntegration"));
		_builder.AppendLine();
	}

	private static void AppendSurfaceEnd(StringBuilder _builder)
	{
		_builder.Append("SURFACE_END");
		_builder.Append(" solves=").Append(s_Zone.Get("SurfaceEndSolve"));
		_builder.Append(" ExpectedSurfaceEndIntegration=").Append(s_Zone.Get("ExpectedSurfaceEndIntegration"));
		_builder.Append(" ActualSurfaceEndIntegration=").Append(s_Zone.Get("ActualSurfaceEndIntegration"));
		_builder.AppendLine();
	}

	private static void AppendSharedGeometry(StringBuilder _builder)
	{
		_builder.Append("SHARED_GEOMETRY");
		_builder.Append(" solves=").Append(s_Zone.Get("SharedGeometrySolve"));
		_builder.Append(" ExpectedSharedGeometryIntegration=").Append(s_Zone.Get("ExpectedSharedGeometryIntegration"));
		_builder.Append(" ActualSharedGeometryIntegration=").Append(s_Zone.Get("ActualSharedGeometryIntegration"));
		_builder.AppendLine();
	}

	private static void AppendEventDriven(StringBuilder _builder)
	{
		_builder.Append("EVENT_DRIVEN");
		_builder.Append(" solves=").Append(s_Zone.Get("EventDrivenSolve"));
		_builder.Append(" requests=").Append(s_Zone.Get("EventDrivenRequest"));
		_builder.Append(" coalesced=").Append(s_Zone.Get("EventDrivenCoalesced"));
		_builder.Append(" skipped=").Append(s_Zone.Get("EventDrivenSkipped"));
		_builder.Append(" ExpectedEventDrivenIntegration=").Append(s_Zone.Get("ExpectedEventDrivenIntegration"));
		_builder.Append(" ActualEventDrivenIntegration=").Append(s_Zone.Get("ActualEventDrivenIntegration"));
		_builder.AppendLine();
	}

	private static void AppendExposureValidation(StringBuilder _builder)
	{
		_builder.Append("EXPOSURE_VALIDATION");
		_builder.Append(" matches=").Append(s_Zone.Get("ExposureValidationMatch"));
		_builder.Append(" mismatches=").Append(s_Zone.Get("ExposureValidationMismatch"));
		_builder.Append(" ExpectedExposureValidationIntegration=").Append(s_Zone.Get("ExpectedExposureValidationIntegration"));
		_builder.Append(" ActualExposureValidationIntegration=").Append(s_Zone.Get("ActualExposureValidationIntegration"));
		_builder.AppendLine();
	}

	private static void AppendZoneTactical(StringBuilder _builder)
	{
		_builder.Append("ZONE_TACTICAL");
		_builder.Append(" ready=").Append(s_Zone.Get("ZoneTacticalReady"));
		_builder.Append(" rejected=").Append(s_Zone.Get("ZoneTacticalRejected"));
		_builder.Append(" requests=").Append(s_Zone.Get("ZoneTacticalRequest"));
		_builder.Append(" success=").Append(s_Zone.Get("ZoneTacticalSuccess"));
		_builder.Append(" noPosition=").Append(s_Zone.Get("ZoneTacticalNoPosition"));
		_builder.Append(" destinations=").Append(s_Zone.Get("ZoneTacticalDestination"));
		_builder.Append(" moveRequests=").Append(s_Zone.Get("ZoneTacticalMoveRequest"));
		_builder.Append(" reached=").Append(s_Zone.Get("ZoneTacticalReached"));
		_builder.Append(" ExpectedZoneTacticalIntegration=").Append(s_Zone.Get("ExpectedZoneTacticalIntegration"));
		_builder.Append(" ActualZoneTacticalIntegration=").Append(s_Zone.Get("ActualZoneTacticalIntegration"));
		_builder.AppendLine();
	}

	private static void AppendZoneReservation(StringBuilder _builder)
	{
		_builder.Append("ZONE_RESERVATION");
		_builder.Append(" granted=").Append(s_Zone.Get("ZoneReservationGranted"));
		_builder.Append(" denied=").Append(s_Zone.Get("ZoneReservationDenied"));
		_builder.Append(" released=").Append(s_Zone.Get("ZoneReservationReleased"));
		_builder.Append(" invalidated=").Append(s_Zone.Get("ZoneReservationInvalidated"));
		_builder.Append(" ExpectedZoneReservationIntegration=").Append(s_Zone.Get("ExpectedZoneReservationIntegration"));
		_builder.Append(" ActualZoneReservationIntegration=").Append(s_Zone.Get("ActualZoneReservationIntegration"));
		_builder.AppendLine();
	}

	private static void AppendSurfaceDistribution(StringBuilder _builder)
	{
		_builder.Append("SURFACE_DISTRIBUTION");
		_builder.Append(" granted=").Append(s_Zone.Get("SurfaceDistributionGranted"));
		_builder.Append(" denied=").Append(s_Zone.Get("SurfaceDistributionDenied"));
		_builder.Append(" alternative=").Append(s_Zone.Get("SurfaceDistributionAlternative"));
		_builder.Append(" noSpace=").Append(s_Zone.Get("SurfaceDistributionNoSpace"));
		_builder.Append(" ExpectedSurfaceDistributionIntegration=").Append(s_Zone.Get("ExpectedSurfaceDistributionIntegration"));
		_builder.Append(" ActualSurfaceDistributionIntegration=").Append(s_Zone.Get("ActualSurfaceDistributionIntegration"));
		_builder.AppendLine();
	}

	private static void AppendZoneLifecycle(StringBuilder _builder)
	{
		_builder.Append("ZONE_LIFECYCLE");
		_builder.Append(" solves=").Append(s_Zone.Get("ZoneLifecycleSolve"));
		_builder.Append(" destinations=").Append(s_Zone.Get("ZoneTacticalDestination"));
		_builder.Append(" reservations=").Append(s_Zone.Get("ZoneReservationGranted"));
		_builder.Append(" moves=").Append(s_Zone.Get("ZoneLifecycleMove"));
		_builder.Append(" reached=").Append(s_Zone.Get("ZoneLifecycleReached"));
		_builder.Append(" acquired=").Append(s_Zone.Get("ZoneLifecycleAcquired"));
		_builder.Append(" occupied=").Append(s_Zone.Get("ZoneLifecycleOccupied"));
		_builder.Append(" failures=").Append(s_Zone.Get("ZoneLifecycleFailure"));
		_builder.Append(" fallbacks=").Append(s_Zone.Get("ZoneFallbackUsed"));
		_builder.Append(" ExpectedZoneLifecycleIntegration=").Append(s_Zone.Get("ExpectedZoneLifecycleIntegration"));
		_builder.Append(" ActualZoneLifecycleIntegration=").Append(s_Zone.Get("ActualZoneLifecycleIntegration"));
		_builder.AppendLine();
	}

	private static void AppendZoneFailure(StringBuilder _builder)
	{
		_builder.Append("ZONE_FAILURE");
		_builder.Append(" failures=").Append(s_Zone.Get("ZoneFailure"));
		_builder.Append(" unknown=0");
		_builder.Append(" noZone=").Append(s_Zone.Get("ZoneFailure_NoZone"));
		_builder.Append(" noDesired=").Append(s_Zone.Get("ZoneFailure_NoDesiredPosition"));
		_builder.Append(" reservationDenied=").Append(s_Zone.Get("ZoneFailure_ReservationDenied"));
		_builder.Append(" pathInvalid=").Append(s_Zone.Get("ZoneFailure_PathInvalid"));
		_builder.Append(" occupancyRejected=").Append(s_Zone.Get("ZoneFailure_OccupancyRejected"));
		_builder.Append(" fallbackRequested=").Append(s_Zone.Get("ZoneFallbackRequested"));
		_builder.Append(" fallbackAllowed=").Append(s_Zone.Get("ZoneFallbackAllowed"));
		_builder.Append(" fallbackUsed=").Append(s_Zone.Get("ZoneFallbackUsed"));
		_builder.Append(" fallbackDenied=").Append(s_Zone.Get("ZoneFallbackDenied"));
		_builder.Append(" ExpectedZoneFailureIntegration=").Append(s_Zone.Get("ExpectedZoneFailureIntegration"));
		_builder.Append(" ActualZoneFailureIntegration=").Append(s_Zone.Get("ActualZoneFailureIntegration"));
		_builder.Append(" ExpectedZoneFallbackPolicy=").Append(s_Zone.Get("ExpectedZoneFallbackPolicy"));
		_builder.Append(" ActualZoneFallbackPolicy=").Append(s_Zone.Get("ActualZoneFallbackPolicy"));
		_builder.AppendLine();
	}

	private static void AppendZoneRequest(StringBuilder _builder)
	{
		_builder.Append("ZONE_REQUEST");
		_builder.Append(" zone=").Append(s_Zone.Get("ZoneIntegratedRequest"));
		_builder.Append(" legacy=").Append(s_Position.Get("C0LegacyMissionDestination"));
		_builder.AppendLine();
	}

	private static void AppendCoverPath(StringBuilder _builder)
	{
		_builder.Append(CoverPathOwnership.FormatIndexMap());
		_builder.AppendLine();
		_builder.Append("COVER_PATH");
		_builder.Append(" zoneAttack=").Append(s_Zone.Get("CoverPathZoneAttack"));
		_builder.Append(" zoneDefense=").Append(s_Zone.Get("CoverPathZoneDefense"));
		_builder.Append(" legacySearch=").Append(s_Zone.Get("CoverPathLegacySearch"));
		_builder.Append(" legacyRetreat=").Append(s_Zone.Get("CoverPathLegacyRetreat"));
		_builder.Append(" legacyFlee=").Append(s_Zone.Get("CoverPathLegacyFlee"));
		_builder.Append(" legacyRts=").Append(s_Zone.Get("CoverPathLegacyRts"));
		_builder.Append(" zone=").Append(s_Zone.Get("CoverPathZone"));
		_builder.Append(" legacy=").Append(s_Zone.Get("CoverPathLegacy"));
		_builder.Append(" ExpectedCoverPathInventory=").Append(s_Zone.Get("ExpectedCoverPathInventory"));
		_builder.Append(" ActualCoverPathInventory=").Append(s_Zone.Get("ActualCoverPathInventory"));
		_builder.AppendLine();
	}

	private static void AppendLegacyBoundary(StringBuilder _builder)
	{
		_builder.Append("LEGACY_BOUNDARY");
		_builder.Append(" violations=").Append(s_Zone.Get("LegacyBoundaryViolation"));
		_builder.Append(" emergencySuppressed=").Append(s_Zone.Get("LegacyBoundaryEmergencySuppressed"));
		_builder.Append(" emergencyExplicitAllow=").Append(s_Zone.Get("LegacyBoundaryEmergencyExplicitAllow"));
		_builder.Append(" ownerNone=").Append(s_Zone.Get("LegacyBoundaryOwnerNone"));
		_builder.Append(" zoneDest=").Append(s_Zone.Get("LegacyBoundaryZoneDest"));
		_builder.Append(" ExpectedLegacyBoundary=").Append(s_Zone.Get("ExpectedLegacyBoundary"));
		_builder.Append(" ActualLegacyBoundary=").Append(s_Zone.Get("ActualLegacyBoundary"));
		_builder.AppendLine();
		_builder.Append("LEGACY_CONSUMER");
		_builder.Append(" Attack=").Append(s_Zone.Get("LegacyCoverConsumer_Attack"));
		_builder.Append(" Defense=").Append(s_Zone.Get("LegacyCoverConsumer_Defense"));
		_builder.Append(" Idle=").Append(s_Zone.Get("LegacyCoverConsumer_Idle"));
		_builder.Append(" Search=").Append(s_Zone.Get("LegacyCoverConsumer_Search"));
		_builder.Append(" Retreat=").Append(s_Zone.Get("LegacyCoverConsumer_Retreat"));
		_builder.Append(" Flee=").Append(s_Zone.Get("LegacyCoverConsumer_Flee"));
		_builder.AppendLine();
	}

	private static void AppendC0(StringBuilder _builder)
	{
		_builder.Append("C0");
		_builder.Append(" LegacyMissionDestination=").Append(s_Position.Get("C0LegacyMissionDestination"));
		_builder.Append(" ZoneFallback=").Append(s_Position.Get("C0ZoneFallback"));
		_builder.Append(" ExplicitRequestedFallback=").Append(s_Position.Get("C0ExplicitRequestedFallback"));
		_builder.Append(" Unknown=").Append(s_Position.Get("C0Unknown"));
		_builder.Append(" ZoneIntegrated=").Append(s_Position.Get("C0ZoneIntegrated"));
		_builder.AppendLine();
		_builder.Append("C0_PRODUCE");
		_builder.Append(" Zone=").Append(s_Position.Get("C0ProduceZone"));
		_builder.Append(" Legacy=").Append(s_Position.Get("C0ProduceLegacy"));
		_builder.Append(" ExplicitFallback=").Append(s_Position.Get("C0ProduceExplicitFallback"));
		_builder.Append(" Unknown=").Append(s_Position.Get("C0ProduceUnknown"));
		_builder.AppendLine();
	}

	private static void AppendProductionPath(StringBuilder _builder)
	{
		_builder.Append("POSITION_PRODUCTION_PATHS");
		_builder.Append(" zone=").Append(s_Zone.Get("ProductionPathZone"));
		_builder.Append(" legacy=").Append(s_Zone.Get("ProductionPathLegacy"));
		_builder.Append(" unknown=").Append(s_Zone.Get("ProductionPathUnknown"));
		_builder.Append(" ExpectedZoneProductionPath=").Append(s_Zone.Get("ExpectedZoneProductionPath"));
		_builder.Append(" ActualZoneProductionPath=").Append(s_Zone.Get("ActualZoneProductionPath"));
		_builder.Append(" marker=").Append(LegacyFinalVerification.CompileMarker);
		_builder.AppendLine();
	}

	/// <summary>
	/// #15A.0 acceptance telemetry. At contract stage the production path is NOT required to
	/// change tactics: Expected = 0, Actual = profiles loaded on units (0 in the arena).
	/// </summary>
	public static void NoteWeaponTacticalProfile(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWeaponTacticalProfileIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWeaponTacticalProfileIntegration"] = _actual < 0 ? 0 : _actual;
	}

	/// <summary>
	/// #15A.1 acceptance telemetry. Expected = 1 once the preference layer is wired into the
	/// production path; Actual = 1 when a profiled unit produced a position preference for its
	/// ready zone destination. Preference selection only — no weapon doctrine.
	/// </summary>
	public static void NoteWeaponTacticalIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWeaponTacticalIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWeaponTacticalIntegration"] = _actual < 0 ? 0 : _actual;
	}

	private static void AppendWeaponTacticalIntegration(StringBuilder _builder)
	{
		_builder.Append("WEAPON_TACTICAL_INTEGRATION");
		_builder.Append(" emitted=").Append(s_Position.Get("WeaponPositionPreferenceEmitted"));
		_builder.Append(" ExpectedWeaponTacticalIntegration=").Append(s_Zone.Get("ExpectedWeaponTacticalIntegration"));
		_builder.Append(" ActualWeaponTacticalIntegration=").Append(s_Zone.Get("ActualWeaponTacticalIntegration"));
		_builder.AppendLine();
		_builder.Append("WEAPON_POSITION_PREFERENCE");
		_builder.Append(" profilesApplied=").Append(s_Position.Get("WeaponProfileApplied"));
		_builder.Append(" neutralFallback=").Append(s_Position.Get("WeaponNeutralFallback"));
		_builder.Append(" weaponDistinctProfiles=").Append(CountWeaponDistinctProfiles());
		_builder.AppendLine();
		_builder.Append("WEAPON_POSITION_SELECTION");
		_builder.Append(" selectionCount=").Append(s_Position.Get("WeaponPositionSelectionMade"));
		_builder.Append(" reservationFallbackCount=").Append(s_Position.Get("WeaponReservationFallback"));
		_builder.Append(" selectionDeniedAll=").Append(s_Position.Get("WeaponSelectionDeniedAll"));
		_builder.AppendLine();
	}

	public static void NoteWeaponPositionSelection(bool _selected, int _deniedBeforeSelect)
	{
		if (_selected)
		{
			s_Position.Add("WeaponPositionSelectionMade");
			if (_deniedBeforeSelect > 0)
				s_Position.Add("WeaponReservationFallback");
			return;
		}

		s_Position.Add("WeaponSelectionDeniedAll");
	}

	/// <summary>
	/// #15A.2 runtime identity: armed + role with preference counts as applied;
	/// armed + Neutral is the fallback the 40-unit gate must keep at 0.
	/// </summary>
	public static void NoteWeaponPreferenceBinding(bool _armed, WeaponTacticalRole _role)
	{
		if (_armed && _role != WeaponTacticalRole.Neutral)
		{
			s_Position.Add("WeaponProfileApplied");
			s_Position.Values["WeaponRole_" + _role] = 1;
			return;
		}

		if (_armed)
			s_Position.Add("WeaponNeutralFallback");
	}

	private static int CountWeaponDistinctProfiles()
	{
		int count = 0;
		if (s_Position.Get("WeaponRole_" + WeaponTacticalRole.GenericRifle) > 0)
			count++;
		if (s_Position.Get("WeaponRole_" + WeaponTacticalRole.LmgSupport) > 0)
			count++;
		if (s_Position.Get("WeaponRole_" + WeaponTacticalRole.SniperDmr) > 0)
			count++;
		if (s_Position.Get("WeaponRole_" + WeaponTacticalRole.ShotgunCqb) > 0)
			count++;
		return count;
	}

	/// <summary>
	/// #15B.0 contract telemetry. Expected = 1 once the carrier is on the production path;
	/// Actual = 1 when a unit resolved RankBehaviourProfile. Rank does not change selection.
	/// </summary>
	public static void NoteRankBehaviour(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedRankBehaviour"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualRankBehaviour"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteRankDecision(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedRankDecision"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualRankDecision"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteRankDecisionApplied(RankBehaviourKind _kind, float _influence)
	{
		NoteRankDecision(1, 1);
		s_Position.Add("RankDecisionApplied");
		s_Position.Add("RankProfileApplied");
		s_Position.Add("RankKind_" + _kind);
		if (_influence > 0.0001f)
			s_Position.Add("RankInfluenceApplied");
	}

	public static void NoteRankFallback(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedRankFallback"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualRankFallback"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteRankFallbackApplied()
	{
		NoteRankFallback(1, 1);
	}

	public static void NoteWeaponRankPositionDecision(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWeaponRankPositionDecision"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWeaponRankPositionDecision"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteWeaponRankPositionDecisionApplied()
	{
		NoteWeaponRankPositionDecision(1, 1);
		s_Position.Add("WeaponRankPositionDecisionCount");
	}

	public static void NoteGroupContract(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedGroupContract"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualGroupContract"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteGroupContractApplied()
	{
		NoteGroupContract(1, 1);
	}

	public static void NoteFormationDistribution(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedFormationDistribution"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualFormationDistribution"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteFormationDistributionApplied()
	{
		NoteFormationDistribution(1, 1);
	}

	public static void NoteFormationBias(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedFormationBias"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualFormationBias"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteFormationBiasApplied()
	{
		NoteFormationBias(1, 1);
	}

	public static void NoteGroupCohesion(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedGroupCohesion"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualGroupCohesion"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteGroupCohesionApplied()
	{
		NoteGroupCohesion(1, 1);
	}

	public static void NoteCqbEntryContract(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedCqbEntryContract"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualCqbEntryContract"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteCqbEntryContractApplied()
	{
		NoteCqbEntryContract(1, 1);
	}

	public static void NoteCqbPositionDistribution(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedCqbPositionDistribution"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualCqbPositionDistribution"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteCqbPositionDistributionApplied()
	{
		NoteCqbPositionDistribution(1, 1);
	}

	public static void NoteWoundIntegration(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWoundIntegration"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWoundIntegration"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteWoundIntegrationApplied()
	{
		NoteWoundIntegration(1, 1);
	}

	public static void NoteUnderFire(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedUnderFire"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualUnderFire"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteUnderFireApplied()
	{
		NoteUnderFire(1, 1);
	}

	public static void NoteSuppression(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedSuppression"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualSuppression"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteSuppressionApplied()
	{
		NoteSuppression(1, 1);
	}

	public static void NoteWoundSafety(int _expected, int _actual)
	{
		s_Zone.Values["ExpectedWoundSafety"] = _expected < 0 ? 0 : _expected;
		s_Zone.Values["ActualWoundSafety"] = _actual < 0 ? 0 : _actual;
	}

	public static void NoteWoundSafetyApplied()
	{
		NoteWoundSafety(1, 1);
	}

	public static void NoteSuppressionPeak(float _value)
	{
		int scaled = (int)System.Math.Round(_value * 1000.0);
		if (scaled < 0)
			scaled = 0;
		if (scaled > 1000)
			scaled = 1000;
		int current = s_Position.Get("SuppressionPeakScaled");
		if (scaled > current)
			s_Position.Values["SuppressionPeakScaled"] = scaled;
	}

	private static void AppendGroupContract(StringBuilder _builder)
	{
		_builder.Append("GROUP_CONTRACT");
		_builder.Append(" created=").Append(s_Position.Get("GroupCreated"));
		_builder.Append(" formation=").Append(s_Position.Get("GroupFormationEmitted"));
		_builder.Append(" intent=").Append(s_Position.Get("GroupIntentEmitted"));
		_builder.Append(" membersAssigned=").Append(s_Position.Get("GroupMembershipAssigned"));
		_builder.Append(" membershipValid=").Append(s_Position.Get("GroupMembershipValid"));
		_builder.Append(" ExpectedGroupContract=").Append(s_Zone.Get("ExpectedGroupContract"));
		_builder.Append(" ActualGroupContract=").Append(s_Zone.Get("ActualGroupContract"));
		_builder.AppendLine();
	}

	private static void AppendFormationDistribution(StringBuilder _builder)
	{
		_builder.Append("FORMATION_DISTRIBUTION");
		_builder.Append(" emitted=").Append(s_Position.Get("FormationDistributionEmitted"));
		_builder.Append(" formationCandidatesGenerated=").Append(s_Position.Get("FormationCandidatesGenerated"));
		_builder.Append(" formationTransformWrites=").Append(s_Position.Get("FormationTransformWrites"));
		_builder.Append(" formationReservations=").Append(s_Position.Get("FormationReservations"));
		_builder.Append(" ExpectedFormationDistribution=").Append(s_Zone.Get("ExpectedFormationDistribution"));
		_builder.Append(" ActualFormationDistribution=").Append(s_Zone.Get("ActualFormationDistribution"));
		_builder.AppendLine();
	}

	private static void AppendFormationBias(StringBuilder _builder)
	{
		_builder.Append("FORMATION_BIAS");
		_builder.Append(" emitted=").Append(s_Position.Get("FormationBiasEmitted"));
		_builder.Append(" formationBiasApplied=").Append(s_Position.Get("FormationBiasApplied"));
		_builder.Append(" formationCandidatesGenerated=").Append(s_Position.Get("FormationCandidatesGenerated"));
		_builder.Append(" formationTransformWrites=").Append(s_Position.Get("FormationTransformWrites"));
		_builder.Append(" formationReservations=").Append(s_Position.Get("FormationReservations"));
		_builder.Append(" ExpectedFormationBias=").Append(s_Zone.Get("ExpectedFormationBias"));
		_builder.Append(" ActualFormationBias=").Append(s_Zone.Get("ActualFormationBias"));
		_builder.AppendLine();
	}

	private static void AppendGroupCohesion(StringBuilder _builder)
	{
		_builder.Append("GROUP_COHESION");
		_builder.Append(" emitted=").Append(s_Position.Get("GroupCohesionEmitted"));
		_builder.Append(" groupMovementIntentEmitted=").Append(s_Position.Get("GroupMovementIntentEmitted"));
		_builder.Append(" formationTransformWrites=").Append(s_Position.Get("FormationTransformWrites"));
		_builder.Append(" formationReservations=").Append(s_Position.Get("FormationReservations"));
		_builder.Append(" directGroupMoveCalls=").Append(s_Position.Get("DirectGroupMoveCalls"));
		_builder.Append(" directTransformWrites=").Append(s_Position.Get("DirectTransformWrites"));
		_builder.Append(" ExpectedGroupCohesion=").Append(s_Zone.Get("ExpectedGroupCohesion"));
		_builder.Append(" ActualGroupCohesion=").Append(s_Zone.Get("ActualGroupCohesion"));
		_builder.AppendLine();
	}

	private static void AppendCqbEntryContract(StringBuilder _builder)
	{
		_builder.Append("CQB_ENTRY_CONTRACT");
		_builder.Append(" emitted=").Append(s_Position.Get("CqbEntryContractEmitted"));
		_builder.Append(" entrySide=").Append(s_Position.Get("CqbEntrySide"));
		_builder.Append(" formationTransformWrites=").Append(s_Position.Get("FormationTransformWrites"));
		_builder.Append(" formationReservations=").Append(s_Position.Get("FormationReservations"));
		_builder.Append(" directGroupMoveCalls=").Append(s_Position.Get("DirectGroupMoveCalls"));
		_builder.Append(" directTransformWrites=").Append(s_Position.Get("DirectTransformWrites"));
		_builder.Append(" ExpectedCqbEntryContract=").Append(s_Zone.Get("ExpectedCqbEntryContract"));
		_builder.Append(" ActualCqbEntryContract=").Append(s_Zone.Get("ActualCqbEntryContract"));
		_builder.AppendLine();
	}

	private static void AppendCqbPositionDistribution(StringBuilder _builder)
	{
		_builder.Append("CQB_POSITION_DISTRIBUTION");
		_builder.Append(" emitted=").Append(s_Position.Get("CqbPositionDistributionEmitted"));
		_builder.Append(" positionCandidatesGenerated=").Append(s_Position.Get("CqbPositionCandidatesGenerated"));
		_builder.Append(" transformWrites=").Append(s_Position.Get("FormationTransformWrites"));
		_builder.Append(" cqbTransformWrites=").Append(s_Position.Get("CqbTransformWrites"));
		_builder.Append(" cqbMoveCalls=").Append(s_Position.Get("CqbMoveCalls"));
		_builder.Append(" cqbReservations=").Append(s_Position.Get("CqbReservations"));
		_builder.Append(" formationReservations=").Append(s_Position.Get("FormationReservations"));
		_builder.Append(" directGroupMoveCalls=").Append(s_Position.Get("DirectGroupMoveCalls"));
		_builder.Append(" ExpectedCqbPositionDistribution=").Append(s_Zone.Get("ExpectedCqbPositionDistribution"));
		_builder.Append(" ActualCqbPositionDistribution=").Append(s_Zone.Get("ActualCqbPositionDistribution"));
		_builder.AppendLine();
	}

	private static void AppendWoundIntegration(StringBuilder _builder)
	{
		_builder.Append("WOUND_INTEGRATION");
		_builder.Append(" woundEvents=").Append(s_Position.Get("WoundEvents"));
		_builder.Append(" validWoundTransitions=").Append(s_Position.Get("ValidWoundTransitions"));
		_builder.Append(" invalidWoundTransitions=").Append(s_Position.Get("InvalidWoundTransitions"));
		_builder.Append(" ExpectedWoundIntegration=").Append(s_Zone.Get("ExpectedWoundIntegration"));
		_builder.Append(" ActualWoundIntegration=").Append(s_Zone.Get("ActualWoundIntegration"));
		_builder.AppendLine();
	}

	private static void AppendUnderFire(StringBuilder _builder)
	{
		_builder.Append("UNDER_FIRE");
		_builder.Append(" underFireEnter=").Append(s_Position.Get("UnderFireEnter"));
		_builder.Append(" underFireExit=").Append(s_Position.Get("UnderFireExit"));
		_builder.Append(" underFireShot=").Append(s_Position.Get("UnderFireShot"));
		_builder.Append(" underFireSeen=").Append(s_Position.Get("UnderFireSeen"));
		_builder.Append(" underFireReject=").Append(s_Position.Get("UnderFireReject"));
		_builder.Append(" rejectTarget=").Append(s_Position.Get("UnderFireReject_invalid-target"));
		_builder.Append(" rejectIdentity=").Append(s_Position.Get("UnderFireReject_unknown-identity"));
		_builder.Append(" rejectSelf=").Append(s_Position.Get("UnderFireReject_self"));
		_builder.Append(" ExpectedUnderFire=").Append(s_Zone.Get("ExpectedUnderFire"));
		_builder.Append(" ActualUnderFire=").Append(s_Zone.Get("ActualUnderFire"));
		_builder.AppendLine();
	}

	private static void AppendSuppression(StringBuilder _builder)
	{
		_builder.Append("SUPPRESSION");
		_builder.Append(" stimulusCount=").Append(s_Position.Get("SuppressionStimulus"));
		_builder.Append(" suppressedUnits=").Append(s_Position.Get("SuppressedUnits"));
		_builder.Append(" peakSuppression=").Append(s_Position.Get("SuppressionPeakScaled"));
		_builder.Append(" decayCount=").Append(s_Position.Get("SuppressionDecay"));
		_builder.Append(" changeCount=").Append(s_Position.Get("SuppressionChange"));
		_builder.Append(" ExpectedSuppression=").Append(s_Zone.Get("ExpectedSuppression"));
		_builder.Append(" ActualSuppression=").Append(s_Zone.Get("ActualSuppression"));
		_builder.AppendLine();
	}

	private static void AppendWoundSafety(StringBuilder _builder)
	{
		_builder.Append("WOUND_SAFETY");
		_builder.Append(" injuredUnits=").Append(s_Position.Get("WoundSafetyInjuredUnits"));
		_builder.Append(" safetyResponses=").Append(s_Position.Get("WoundSafetyResponses"));
		_builder.Append(" safetyMovesStarted=").Append(s_Position.Get("WoundSafetyMoveRequest"));
		_builder.Append(" invalidSafetyPositions=").Append(s_Position.Get("WoundSafetyInvalid"));
		_builder.Append(" safetyOscillation=").Append(s_Position.Get("WoundSafetyOscillation"));
		_builder.Append(" eval=").Append(s_Position.Get("WoundSafetyEval"));
		_builder.Append(" replan=").Append(s_Position.Get("WoundSafetyReplan"));
		_builder.Append(" destChanged=").Append(s_Position.Get("WoundSafetyTargetChanged"));
		_builder.Append(" rejected=").Append(s_Position.Get("WoundSafetyRejected"));
		_builder.Append(" setDestination=").Append(s_Position.Get("WoundSafetySetDestination"));
		_builder.Append(" ExpectedWoundSafety=").Append(s_Zone.Get("ExpectedWoundSafety"));
		_builder.Append(" ActualWoundSafety=").Append(s_Zone.Get("ActualWoundSafety"));
		_builder.AppendLine();
	}

	private static void AppendRankBehaviour(StringBuilder _builder)
	{
		_builder.Append("RANK_BEHAVIOUR");
		_builder.Append(" profilesLoaded=").Append(s_Position.Get("RankBehaviourProfileLoaded"));
		_builder.Append(" ExpectedRankBehaviour=").Append(s_Zone.Get("ExpectedRankBehaviour"));
		_builder.Append(" ActualRankBehaviour=").Append(s_Zone.Get("ActualRankBehaviour"));
		_builder.AppendLine();
	}

	private static void AppendRankDecision(StringBuilder _builder)
	{
		_builder.Append("RANK_DECISION");
		_builder.Append(" emitted=").Append(s_Position.Get("RankDecisionApplied"));
		_builder.Append(" ExpectedRankDecision=").Append(s_Zone.Get("ExpectedRankDecision"));
		_builder.Append(" ActualRankDecision=").Append(s_Zone.Get("ActualRankDecision"));
		_builder.Append(" rankProfileApplied=").Append(s_Position.Get("RankProfileApplied"));
		_builder.Append(" rankInfluenceApplied=").Append(s_Position.Get("RankInfluenceApplied"));
		_builder.Append(" rankDistribution");
		_builder.Append(" Recruit=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Recruit));
		_builder.Append(" Soldier=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Soldier));
		_builder.Append(" Corporal=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Corporal));
		_builder.Append(" Veteran=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Veteran));
		_builder.Append(" Elite=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Elite));
		_builder.Append(" Neutral=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Neutral));
		_builder.AppendLine();
	}

	private static void AppendRankFallback(StringBuilder _builder)
	{
		_builder.Append("RANK_FALLBACK");
		_builder.Append(" emitted=").Append(s_Position.Get("RankFallbackCount"));
		_builder.Append(" ExpectedRankFallback=").Append(s_Zone.Get("ExpectedRankFallback"));
		_builder.Append(" ActualRankFallback=").Append(s_Zone.Get("ActualRankFallback"));
		_builder.Append(" fallbackCount=").Append(s_Position.Get("RankFallbackCount"));
		_builder.Append(" repositionCount=").Append(s_Position.Get("RankRepositionCount"));
		_builder.Append(" oscillationCount=").Append(s_Position.Get("RankOscillationCount"));
		_builder.Append(" reEvaluation=").Append(s_Position.Get("RankReevaluationCount"));
		_builder.AppendLine();
	}

	private static void AppendWeaponRankPositionDecision(StringBuilder _builder)
	{
		_builder.Append("WEAPON_RANK_POSITION_DECISION");
		_builder.Append(" emitted=").Append(s_Position.Get("WeaponRankPositionDecisionCount"));
		_builder.Append(" ExpectedWeaponRankPositionDecision=").Append(s_Zone.Get("ExpectedWeaponRankPositionDecision"));
		_builder.Append(" ActualWeaponRankPositionDecision=").Append(s_Zone.Get("ActualWeaponRankPositionDecision"));
		_builder.Append(" weaponProfilesApplied=").Append(s_Position.Get("WeaponProfileApplied"));
		_builder.Append(" rankProfilesApplied=").Append(s_Position.Get("RankProfileApplied"));
		_builder.Append(" neutralWeaponFallback=").Append(s_Position.Get("WeaponNeutralFallback"));
		_builder.Append(" neutralRankFallback=").Append(s_Position.Get("RankKind_" + RankBehaviourKind.Neutral));
		_builder.Append(" oscillationCount=").Append(s_Position.Get("RankOscillationCount"));
		_builder.AppendLine();
	}

	private static void AppendWeaponTacticalProfile(StringBuilder _builder)
	{
		_builder.Append("WEAPON_TACTICAL_PROFILE");
		_builder.Append(" profilesLoaded=").Append(s_Position.Get("WeaponTacticalProfileLoaded"));
		_builder.Append(" ExpectedWeaponTacticalProfileIntegration=")
			.Append(s_Zone.Get("ExpectedWeaponTacticalProfileIntegration"));
		_builder.Append(" ActualWeaponTacticalProfileIntegration=")
			.Append(s_Zone.Get("ActualWeaponTacticalProfileIntegration"));
		_builder.AppendLine();
	}

	private static void AppendThreatDirection(StringBuilder _builder)
	{
		_builder.Append("THREAT_DIRECTION");
		_builder.Append(" initialExpected=").Append(s_Threat.Get("initialExpected"));
		_builder.Append(" visualKnown=").Append(s_Threat.Get("visualKnown"));
		_builder.Append(" soundKnown=").Append(s_Threat.Get("soundKnown"));
		_builder.Append(" reportKnown=").Append(s_Threat.Get("reportKnown"));
		_builder.Append(" stale=").Append(s_Threat.Get("stale"));
		_builder.Append(" expiry=").Append(s_Threat.Get("expiry"));
		_builder.Append(" resolves=").Append(s_Threat.Get("resolves"));
		_builder.Append(" notifications=").Append(
			s_Threat.Get("notifyVisual") +
			s_Threat.Get("notifySound") +
			s_Threat.Get("notifyReport") +
			s_Threat.Get("notifyLost") +
			s_Threat.Get("notifyExpected"));
		_builder.Append(" coalesced=").Append(s_Threat.Get("coalesced"));
		_builder.Append(" violations=").Append(s_Threat.Get("Violations"));
		_builder.AppendLine();
	}

	private static void AppendDerivedPerMinute(StringBuilder _builder, string _key, int _count)
	{
		float elapsed = UnityEngine.Time.time;
		if (s_SessionStart >= 0f)
			elapsed = UnityEngine.Time.time - s_SessionStart;
		float perMinute = elapsed > 0.01f ? _count * 60f / elapsed : 0f;
		_builder.Append("  ").Append(_key).Append('=').Append(perMinute.ToString("0.00", CultureInfo.InvariantCulture));
		_builder.AppendLine();
	}

	private static void AppendPercentile(StringBuilder _builder, string _name)
	{
		if (!s_Samples.TryGetValue(_name, out List<float> list) || list.Count == 0)
		{
			_builder.Append("  ").Append(_name).Append(" n=0");
			_builder.AppendLine();
			return;
		}

		list.Sort();
		_builder.Append("  ").Append(_name);
		_builder.Append(" n=").Append(list.Count);
		_builder.Append(" p50=").Append(FormatSample(Percentile(list, 0.50f)));
		_builder.Append(" p90=").Append(FormatSample(Percentile(list, 0.90f)));
		_builder.Append(" p95=").Append(FormatSample(Percentile(list, 0.95f)));
		_builder.Append(" max=").Append(FormatSample(list[list.Count - 1]));
		_builder.AppendLine();
	}

	private static float Percentile(List<float> _sorted, float _p)
	{
		if (_sorted.Count == 1)
			return _sorted[0];
		float index = (_sorted.Count - 1) * _p;
		int lo = (int)index;
		int hi = lo + 1;
		if (hi >= _sorted.Count)
			return _sorted[lo];
		float t = index - lo;
		return _sorted[lo] + (_sorted[hi] - _sorted[lo]) * t;
	}

	private static string FormatSample(float _value)
	{
		return _value.ToString("0.000", CultureInfo.InvariantCulture);
	}
	#endregion
}
