using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Per-unit heartbeat and SPAWN header. Added at spawn / vision register. Does not change combat or AI.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public sealed class UnitActionLogBinder : MonoBehaviour
{
	#region Constants
	private const float c_SnapIntervalSeconds = 0.5f;
	#endregion

	#region Private Fields
	private float m_NextSnapTime;
	private bool m_SpawnWritten;
	private bool m_AiAttachedLogged;
	private NavMeshAgent m_Agent;
	private UnitTeam m_Team;
	private DetectionProcessor m_Detection;
	private TargetSelector m_Selector;
	private EngagementDecisionController m_G6;
	private UnitWeaponFireController m_Fire;
	private UnitWeaponReadyHandsLayer m_ReadyHands;
	private UnitAnimatorStance m_Stance;
	private UnitAIController m_Ai;
	private IUnitMoveCommand m_Move;
	private UnitEquipment m_Equipment;
	private UnitWeaponRuntime m_WeaponRuntime;
	private UnitClickToMove m_ClickToMove;
	private readonly StringBuilder m_Scratch = new StringBuilder(512);
	private readonly List<string> m_ContactScratch = new List<string>(16);
	private static readonly List<UnitTeam> s_TeamScratch = new List<UnitTeam>(64);
	private static readonly List<UnitDiagnosticSpatial.AllySample> s_AllyScratch =
		new List<UnitDiagnosticSpatial.AllySample>(40);
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		Cache();
	}

	private void Start()
	{
		if (!UnitActionLog.Enabled)
			return;
		UnitActionLogSession.RegisterUnit(this);
		if (!m_SpawnWritten)
			WriteSpawnFromLiveState(null);
		m_NextSnapTime = Time.time + c_SnapIntervalSeconds;
	}

	private void Update()
	{
		if (!UnitActionLog.Enabled)
			return;
		if (!m_AiAttachedLogged && TryGetComponent(out UnitAIController ai) && ai != null)
		{
			m_Ai = ai;
			m_AiAttachedLogged = true;
			UnitActionLog.Write(
				this,
				UnitActionLog.Ai,
				"attached=1 state=" + ai.CurrentState +
				" action=" + ai.CurrentAction +
				" intent=" + ai.CurrentCombatIntent +
				" roe=" + ai.CurrentUseOfForceLevel);
			UnitActionLog.Timeline(
				UnitActionLog.Ai,
				"actor=" + UnitActionLog.Slot(this) + " attached=1 state=" + ai.CurrentState);
		}

		if (m_Agent == null)
			Cache();
		UnitDiagnosticPassage.Tick(this, m_Agent, m_Fire);

		if (Time.time < m_NextSnapTime)
			return;
		m_NextSnapTime = Time.time + c_SnapIntervalSeconds;
		WriteSnap();
	}

	#endregion

	#region Public Methods
	public void NotifyConfigured(UnitSpawnConfig _config)
	{
		if (!UnitActionLog.Enabled)
			return;
		Cache();
		UnitActionLogSession.RegisterUnit(this);
		if (!m_SpawnWritten)
			WriteSpawnFromLiveState(_config);
	}
	#endregion

	#region Private Methods
	private void Cache()
	{
		if (m_Team == null)
			TryGetComponent(out m_Team);
		if (m_Detection == null)
			TryGetComponent(out m_Detection);
		if (m_Selector == null)
			TryGetComponent(out m_Selector);
		if (m_G6 == null)
			TryGetComponent(out m_G6);
		if (m_Fire == null)
			TryGetComponent(out m_Fire);
		if (m_ReadyHands == null)
			TryGetComponent(out m_ReadyHands);
		if (m_Stance == null)
			TryGetComponent(out m_Stance);
		if (m_Ai == null)
			TryGetComponent(out m_Ai);
		if (m_Move == null)
			TryGetComponent(out m_Move);
		if (m_Equipment == null)
			TryGetComponent(out m_Equipment);
		if (m_WeaponRuntime == null)
			TryGetComponent(out m_WeaponRuntime);
		if (m_ClickToMove == null)
			TryGetComponent(out m_ClickToMove);
		if (m_Agent == null)
			TryGetComponent(out m_Agent);
		UnitDiagnosticTrace.Get(this);
		if (!TryGetComponent(out UnitLifeGate _))
			gameObject.AddComponent<UnitLifeGate>();
	}

	private void WriteSpawnFromLiveState(UnitSpawnConfig _config)
	{
		m_SpawnWritten = true;
		UnitTeamId team = m_Team != null ? m_Team.Team : UnitTeamId.Neutral;
		string look = "?";
		string identityEvidence = "none";
		if (TryGetComponent(out VisualIdentityEvidence evidence) && evidence != null)
		{
			look = evidence.PrimaryAffiliation.ToString();
			identityEvidence = evidence.PrimaryAffiliation.ToString();
		}

		string body = "?";
		if (TryGetComponent(out UnitBodyMeshSelector mesh) && mesh != null)
			body = mesh.CurrentArchetype.ToString();
		else if (_config != null)
			body = _config.BodyMeshArchetype.ToString();

		string weapon = ResolveWeaponLabel(_config);
		string visionSource = "InfantryEye";
		string resolvedRange = "150";
		if (TryGetComponent(out UnitVision vision) && vision != null)
		{
			visionSource = vision.CurrentVisionSource.ToString();
			resolvedRange = vision.ResolvedMaxRange.ToString("0");
		}
		bool hasAi = m_Ai != null || TryGetComponent(out m_Ai);
		m_AiAttachedLogged = hasAi;
		bool isNeutral = team == UnitTeamId.Neutral;
		string scan = isNeutral
			? "none (Neutral never scans / never a vision candidate)"
			: "opponents";
		string roe = hasAi && m_Ai != null ? m_Ai.CurrentUseOfForceLevel.ToString() : "none";
		string rank = "none";
		if (TryGetComponent(out UnitCombatStats stats) && stats != null && stats.RankPreset != null)
			rank = stats.RankPreset.name;
		string spawnMarker = _config != null && !string.IsNullOrEmpty(_config.DisplayName)
			? _config.DisplayName
			: "none";
		string slot = UnitActionLog.Slot(this);

		var telemetry = new SpawnTelemetry
		{
			Unit = slot,
			Side = team.ToString(),
			Team = team,
			Look = look,
			IdentityEvidence = identityEvidence,
			Weapon = weapon,
			AiEnabled = hasAi,
			Roe = roe,
			Rank = rank,
			SpawnMarker = spawnMarker
		};

		string payload =
			SpawnTelemetryContract.FormatSpawn(in telemetry) +
			" slot=" + slot +
			" body=" + body +
			" source=" + visionSource +
			" resolvedRange=" + resolvedRange +
			" ai=" + (hasAi ? "UnitAIController" : "none") +
			" scanCandidates=" + scan +
			" pos=" + UnitActionLog.Vec(transform.position) +
			" go=" + name;
		UnitActionLogSession.NoteSpawn(transform, in telemetry);
		UnitActionLog.Write(this, UnitActionLog.Spawn, payload);
		UnitActionLog.Timeline(UnitActionLog.Spawn, "actor=" + slot + " " + payload);
	}

	private string ResolveWeaponLabel(UnitSpawnConfig _config)
	{
		if (_config?.Loadout?.MainHandWeapon != null)
			return _config.Loadout.MainHandWeapon.name;
		if (m_WeaponRuntime != null && m_WeaponRuntime.CurrentWeaponDefinition != null)
			return m_WeaponRuntime.CurrentWeaponDefinition.name;
		if (m_Equipment != null && m_Equipment.EquippedWeapon != null)
			return m_Equipment.EquippedWeapon.name;
		return "none";
	}

	private void WriteSnap()
	{
		Cache();
		UnitLifeState life = UnitLifeStateMath.Resolve(this);
		Vector3 vel = Vector3.zero;
		string dest = "none";
		string remaining = "-";
		string path = "none";
		if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh)
		{
			vel = m_Agent.velocity;
			path = UnitActionLog.AgentPath(m_Agent);
			remaining = UnitActionLog.AgentRemaining(m_Agent);
			if (m_Agent.hasPath || m_Agent.pathPending)
				dest = UnitActionLog.Vec(m_Agent.destination);
		}

		string selected = m_Selector != null && m_Selector.SelectedTarget != null
			? UnitActionLog.Slot(m_Selector.SelectedTarget)
			: "none";
		string engageable = m_Selector != null && m_Selector.GetEngageableSelectedTarget() != null ? "1" : "0";
		string g6 = m_G6 != null ? m_G6.CurrentDecision.ToString() : "n/a";
		string pose = m_ReadyHands != null ? m_ReadyHands.EffectivePoseState.ToString() : "?";
		string stance = m_Stance != null ? m_Stance.CurrentStance.ToString() : "?";
		string reason = m_Move != null ? m_Move.Reason.ToString() : "None";
		if (m_ClickToMove != null && m_ClickToMove.enabled && (m_Move == null || m_Move.Reason == UnitNavigationReason.None))
		{
			if (m_ClickToMove.HasMoveIntent)
				reason = "Rts";
		}

		string aiPart = "ai=none";
		if (!UnitLifeStateMath.AllowsTactical(life))
			aiPart = "ai=off";
		else if (m_Ai != null)
		{
			string engage = m_Ai.CurrentEngageTarget != null ? UnitActionLog.Slot(m_Ai.CurrentEngageTarget) : "none";
			aiPart = "ai=" + m_Ai.CurrentState +
			         " aiAction=" + m_Ai.CurrentAction +
			         " intent=" + m_Ai.CurrentCombatIntent +
			         " roe=" + m_Ai.CurrentUseOfForceLevel +
			         " immediateThreat=" + (m_Ai.ImmediateThreat ? "1" : "0") +
			         " engage=" + engage;
			if (m_Ai.TryGetComponent(out ImmediateThreatSource threat) && threat.WindowActive)
			{
				aiPart += " threatSource=" + (threat.LastAttacker != null
					          ? UnitActionLog.Slot(threat.LastAttacker)
					          : "none") +
				          " threatAge=" + UnitActionLog.F1(threat.AgeSeconds);
			}
		}

		int vis = 0;
		int mem = 0;
		m_ContactScratch.Clear();
		if (m_Detection != null)
		{
			foreach (KeyValuePair<Transform, PerceivedContact> pair in m_Detection.Contacts)
			{
				PerceivedContact contact = pair.Value;
				if (contact == null || contact.Target == null)
					continue;
				if (contact.ObservationState == ObservationState.Observed)
					vis++;
				else if (contact.LastSeenConfidence > 0.25f)
					mem++;
				if (m_ContactScratch.Count < 12)
					m_ContactScratch.Add(UnitActionLog.CompactContact(contact));
			}
		}

		string coverId = "none";
		string coverState = "None";
		string coverDistance = "n/a";
		string coverReserved = "0";
		string moveKind = reason;
		string moveGoal = dest;
		if (UnitLifeStateMath.RequiresCoverRelease(life))
		{
			coverId = "none";
			coverState = "None";
		}
		else if (m_Ai != null)
		{
			LegacyCoverCandidate reserved = m_Ai.TacticalMovement.ReservedCoverCandidate;
			int reservedId = m_Ai.TacticalMovement.ReservedCoverCandidateId;
			CurrentTacticalPosition pos = m_Ai.TacticalMovement.CurrentTacticalPosition;
			if (pos.Occupied)
			{
				coverId = "C" + pos.CandidateId;
				coverState = "Occupied";
				coverReserved = "1";
				coverDistance = UnitActionLog.F2(
					TacticalArrivalMath.DistanceMeters(transform.position, pos.Position));
			}
			else if (reservedId != 0)
			{
				coverId = "C" + reservedId;
				coverState = "Approaching";
				coverReserved = "1";
				Vector3 coverPos = reserved != null ? reserved.Position : pos.Position;
				coverDistance = UnitActionLog.F2(
					TacticalArrivalMath.DistanceMeters(transform.position, coverPos));
				moveKind = "Cover";
				if (reserved != null)
					moveGoal = UnitActionLog.Vec(reserved.Position);
			}
		}

		string obs = "none";
		if (!UnitLifeStateMath.AllowsPerception(life))
			obs = "off";
		else if (vis > 0)
			obs = "Observed";
		else if (mem > 0)
			obs = "RecentlyLost";

		m_Scratch.Length = 0;
		m_Scratch.Append("life=").Append(life);
		m_Scratch.Append(" vision=").Append(UnitLifeStateMath.AllowsPerception(life) ? "on" : "off");
		m_Scratch.Append(" obs=").Append(obs);
		m_Scratch.Append(" combat=").Append(UnitLifeStateMath.AllowsCombatDecision(life) ? "on" : "off");
		m_Scratch.Append(" move=").Append(UnitLifeStateMath.AllowsMovement(life) ? "on" : "off");
		m_Scratch.Append(" cover=").Append(coverId);
		m_Scratch.Append(" coverState=").Append(coverState);
		m_Scratch.Append(" coverDistance=").Append(coverDistance);
		m_Scratch.Append(" coverTolerance=").Append(
			UnitActionLog.F2(TacticalArrivalMath.DefaultAcquireToleranceMeters));
		m_Scratch.Append(" coverReserved=").Append(coverReserved);
		m_Scratch.Append(" pos=").Append(UnitActionLog.Vec(transform.position));
		m_Scratch.Append(" vel=").Append(UnitActionLog.F1(vel.magnitude));
		m_Scratch.Append(" stance=").Append(stance);
		m_Scratch.Append(" pose=").Append(pose);
		m_Scratch.Append(" g6=").Append(g6);
		m_Scratch.Append(" selected=").Append(selected);
		m_Scratch.Append(" engageable=").Append(engageable);
		m_Scratch.Append(" dest=").Append(dest);
		m_Scratch.Append(" moveGoal=").Append(moveGoal);
		m_Scratch.Append(" moveKind=").Append(moveKind);
		m_Scratch.Append(" remaining=").Append(remaining);
		m_Scratch.Append(" path=").Append(path);
		m_Scratch.Append(" reason=").Append(reason);
		AppendWeaponSnap(m_Scratch);
		m_Scratch.Append(' ').Append(aiPart);
		if (UnitLifeStateMath.AllowsTactical(life) && m_Ai != null && m_Ai.CurrentState == UnitAIState.Search)
		{
			UnitAISearchSession session = m_Ai.SearchSession;
			m_Scratch.Append(" searchState=").Append(m_Ai.CurrentState);
			m_Scratch.Append(" searchSource=").Append(m_Ai.CurrentContext.SearchCue);
			m_Scratch.Append(" searchCandidate=").Append(UnitActionLog.Vec(m_Ai.CurrentContext.SearchPosition));
			m_Scratch.Append(" searchRemaining=").Append(session != null ? session.Remaining.ToString() : "0");
			m_Scratch.Append(" searchArea=").Append(UnitActionLog.Vec(m_Ai.CurrentContext.AreaCenter));
			m_Scratch.Append("/").Append(UnitActionLog.F1(m_Ai.CurrentContext.AreaRadius));
		}

		m_Scratch.Append(" contacts=").Append(m_Detection != null ? m_Detection.Contacts.Count : 0);
		m_Scratch.Append(" vis=").Append(vis);
		m_Scratch.Append(" mem=").Append(mem);
		if (m_ContactScratch.Count > 0)
		{
			m_Scratch.Append(" |");
			for (int i = 0; i < m_ContactScratch.Count; i++)
				m_Scratch.Append(' ').Append(m_ContactScratch[i]);
		}

		if (UnitLifeStateMath.AllowsTactical(life) && m_Ai != null)
		{
			TacticalMovementDecision movement = m_Ai.LastTacticalMovement;
			if (movement.HasRoute)
			{
				m_Scratch.Append(" routeMode=").Append(movement.Mode);
				m_Scratch.Append(" routeCandidate=R").Append(movement.SelectedCandidateId);
				m_Scratch.Append(" routeScore=").Append(UnitActionLog.F1(movement.SelectedScore));
				m_Scratch.Append(" routeReason=").Append(movement.SelectReason);
			}
		}

		UnitActionLog.Write(this, UnitActionLog.Snap, m_Scratch.ToString());
		EmitNavAndPosition(dest, remaining, path, vel, coverId, coverState, reason);
		EmitPositionConvergence(dest, remaining, path, vel, coverId, coverState);
	}

	private void AppendWeaponSnap(StringBuilder _builder)
	{
		bool present = m_WeaponRuntime != null && m_WeaponRuntime.CurrentWeaponDefinition != null;
		bool reload = m_Fire != null && m_Fire.IsReloadBusy;
		bool misfire = m_WeaponRuntime != null &&
		               m_WeaponRuntime.TransientState != null &&
		               m_WeaponRuntime.TransientState.HasActiveMalfunction;
		int ammo = 0;
		bool hasAmmo = false;
		if (m_WeaponRuntime != null && m_WeaponRuntime.RuntimeState != null)
		{
			ammo = m_WeaponRuntime.RuntimeState.CurrentAmmoCount;
			hasAmmo = m_WeaponRuntime.RuntimeState.HasAmmoInMagazine ||
			          m_WeaponRuntime.RuntimeState.HasRoundInChamber;
		}

		UnitDiagnosticSnap.ClassifyWeapon(present, reload, misfire, hasAmmo, out bool ready, out string readyReason);
		_builder.Append(' ').Append(UnitDiagnosticSnap.FormatWeapon(present, ready, ammo, reload, misfire, readyReason));
		bool attempted = m_Fire != null && m_Fire.HasAttemptedShot;
		string lastGate = attempted && m_Fire != null ? m_Fire.LastShotAttemptResult.ToString() : "none";
		float lastTime = m_Fire != null ? m_Fire.LastShotAttemptTime : -1f;
		_builder.Append(' ').Append(UnitDiagnosticSnap.FormatLastShot(attempted, lastGate, lastTime));
	}

	private void EmitNavAndPosition(
		string _dest,
		string _remaining,
		string _path,
		Vector3 _vel,
		string _coverId,
		string _coverState,
		string _reason)
	{
		bool hasAgent = m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh;
		bool pathPending = hasAgent && m_Agent.pathPending;
		bool hasPath = hasAgent && (m_Agent.hasPath || pathPending);
		bool pathComplete = hasAgent && m_Agent.hasPath && !pathPending &&
		                    m_Agent.pathStatus == NavMeshPathStatus.PathComplete;
		float remainingValue = 0f;
		bool remainingFinite = false;
		if (hasAgent && hasPath)
		{
			remainingValue = m_Agent.remainingDistance;
			remainingFinite = !float.IsPositiveInfinity(remainingValue) && !float.IsNaN(remainingValue);
		}
		else if (_remaining == "inf")
		{
			remainingFinite = false;
		}

		Vector3 agentDest = hasAgent ? m_Agent.destination : default;
		bool destChanged = false;
		UnitDiagnosticTrace navTrace = UnitDiagnosticTrace.Get(this);
		if (navTrace != null && hasAgent)
			destChanged = navTrace.NoteDestinationChanged(agentDest);
		float distToDest = hasAgent
			? UnitDiagnosticCoverIdentity.PlanarDistance(transform.position, agentDest)
			: -1f;
		bool pathReset = hasAgent && !hasPath && !pathPending;
		bool agentStopped = hasAgent && (m_Agent.isStopped || _vel.sqrMagnitude < 0.0025f);
		float acquireDisk = TacticalArrivalMath.DefaultAcquireToleranceMeters;
		bool agentStoppedOutsideDisk = agentStopped &&
		                               distToDest > acquireDisk;
		bool destinationReached = TacticalNavCompletionMath.IsExplicitReach(
			distToDest >= 0f ? distToDest : float.PositiveInfinity,
			acquireDisk,
			remainingFinite,
			destChanged,
			pathReset,
			agentStoppedOutsideDisk);
		DiagnosticNavArrivalState arrival = UnitDiagnosticNav.Classify(
			hasPath,
			pathComplete,
			remainingFinite,
			destinationReached);
		if (pathComplete && remainingFinite && !destinationReached)
			arrival = DiagnosticNavArrivalState.Moving;
		var nav = new DiagnosticNavSnapshot
		{
			Unit = UnitActionLog.Slot(this),
			Destination = _dest,
			DestinationSource = string.IsNullOrEmpty(_reason) ? _path : _reason,
			HasPath = hasPath,
			PathStatus = hasAgent ? m_Agent.pathStatus : NavMeshPathStatus.PathInvalid,
			PathComplete = pathComplete,
			Remaining = remainingValue,
			RemainingFinite = remainingFinite,
			Velocity = _vel.magnitude,
			ArrivalState = arrival,
			FailureReason = arrival == DiagnosticNavArrivalState.InvalidNavigationState
				? "PathCompleteRemainingInf"
				: "none",
			PathPending = pathPending,
			AgentStopped = agentStopped,
			IsOnNavMesh = hasAgent,
			DestinationChanged = destChanged,
			DistanceToDestination = distToDest,
			HasDistanceToDestination = hasAgent && distToDest >= 0f,
			AgentPosition = transform.position,
			HasAgentPosition = true
		};
		UnitDiagnosticNav.EmitIfChanged(this, in nav);

		TacticalCoverDecision cover = default;
		bool hasCoverDecision = false;
		CurrentTacticalPosition pos = CurrentTacticalPosition.Invalid;
		TacticalArrivalResult arrivalResult = TacticalArrivalResult.None;
		if (m_Ai != null)
		{
			cover = m_Ai.LastTacticalCoverDecision;
			hasCoverDecision = true;
			pos = m_Ai.TacticalMovement.CurrentTacticalPosition;
			arrivalResult = m_Ai.LastTacticalArrival.Result;
		}

		bool zoneExists = hasCoverDecision &&
		                  (cover.Evaluations != null && cover.Evaluations.Count > 0 ||
		                   cover.Reason != TacticalCoverReason.None);
		bool usable = cover.Selected != null || (pos.Valid && pos.CandidateId != 0);
		bool desired = cover.HasDestination || (cover.SelectedCandidateId != 0);
		var position = new DiagnosticPositionSnapshot
		{
			ZoneExists = zoneExists || usable || _coverId != "none",
			HasUsablePosition = usable,
			HasDesiredPosition = desired,
			HasDestination = _dest != "none",
			NavReached = destinationReached,
			Acquired = arrivalResult == TacticalArrivalResult.Acquired || _coverState == "Occupied",
			Occupied = _coverState == "Occupied" || pos.Occupied,
			CandidateId = pos.CandidateId,
			CoverLabel = _coverId
		};
		if (!zoneExists && _coverId == "none" && cover.Reason == TacticalCoverReason.NoCandidate)
		{
			position.ZoneExists = true;
			position.HasUsablePosition = false;
		}

		UnitDiagnosticPosition.EmitIfChanged(this, in position);
	}

	private void EmitPositionConvergence(
		string _dest,
		string _remaining,
		string _path,
		Vector3 _vel,
		string _coverId,
		string _coverState)
	{
		Vector3 current = transform.position;
		Vector3 mission = default;
		bool hasMission = false;
		Vector3 actual = default;
		bool hasActual = _dest != "none";
		if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh &&
		    (m_Agent.hasPath || m_Agent.pathPending))
		{
			actual = m_Agent.destination;
			hasActual = true;
		}

		UnitAIState command = UnitAIState.Idle;
		int coverId = 0;
		bool reserved = false;
		bool occupied = _coverState == "Occupied";
		bool acquired = occupied;
		LegacyCoverCandidate reservedCandidate = null;
		TacticalCoverReason coverReason = TacticalCoverReason.None;
		DiagnosticDestinationSource source = DiagnosticDestinationSource.None;
		Transform enemy = m_Selector != null ? m_Selector.SelectedTarget : null;
		if (m_Ai != null)
		{
			command = m_Ai.CurrentState;
			UnitAIStateContext ctx = m_Ai.CurrentContext;
			hasMission = ctx.HasDestination;
			if (hasMission)
				mission = ctx.Destination;
			else if (command == UnitAIState.Search)
			{
				hasMission = true;
				mission = ctx.SearchPosition;
			}

			CurrentTacticalPosition pos = m_Ai.TacticalMovement.CurrentTacticalPosition;
			coverId = pos.CandidateId != 0 ? pos.CandidateId : m_Ai.TacticalMovement.ReservedCoverCandidateId;
			reserved = m_Ai.TacticalMovement.ReservedCoverCandidateId != 0;
			reservedCandidate = m_Ai.TacticalMovement.ReservedCoverCandidate;
			occupied = occupied || pos.Occupied;
			TacticalArrivalDecision arrival = m_Ai.LastTacticalArrival;
			acquired = acquired || arrival.Result == TacticalArrivalResult.Acquired;
			coverReason = m_Ai.LastTacticalCoverDecision.Reason;
			source = UnitDiagnosticCoverIdentity.ClassifyDestinationSource(
				command,
				m_Ai.TacticalProfile != null && m_Ai.TacticalProfile.UseCover,
				m_Ai.HasEmergencyCoverDestination,
				reserved,
				m_Ai.HasTacticalRepositionRequest,
				pos.Valid);
			if (m_Ai.HasReadyZoneTacticalDestination)
			{
				source = DiagnosticDestinationSource.ZoneDesiredPosition;
				hasActual = true;
				actual = m_Ai.ZoneTacticalDestination.Destination;
			}
			if (enemy == null)
				enemy = m_Ai.CurrentEngageTarget;
		}

		bool hasCoverObject = reservedCandidate != null || coverId > 0;
		var identitySnap = new DiagnosticCoverIdentitySnapshot
		{
			CandidateId = coverId,
			HasCoverCandidate = hasCoverObject && coverId > 0,
			CoverOverlayHasDestination = m_Ai != null && m_Ai.LastTacticalCoverDecision.HasDestination,
			HasMissionDestination = hasMission,
			HasNavigationDestination = hasActual,
			MissionDestination = mission,
			NavigationDestination = actual,
			CoverReason = coverReason,
			DestinationSource = source
		};
		DiagnosticCoverIdentity identity = UnitDiagnosticCoverIdentity.Classify(in identitySnap);
		string coverLabel = UnitDiagnosticCoverIdentity.CoverLabel(coverId, identity);

		bool hasDest = hasActual || hasMission;
		Vector3 dest = hasActual ? actual : mission;
		float dist = hasDest ? UnitDiagnosticCoverIdentity.PlanarDistance(current, dest) : -1f;
		bool navReached = hasDest &&
		                  dist >= 0f &&
		                  dist <= TacticalArrivalMath.DefaultAcquireToleranceMeters;
		UnitLifeState life = UnitLifeStateMath.Resolve(this);
		bool released = !UnitLifeStateMath.AllowsMovement(life);
		DiagnosticPositionState previous = DiagnosticPositionState.None;
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(this);
		if (trace != null)
			previous = trace.LastPositionState;
		DiagnosticPositionState state = UnitDiagnosticPositionConvergence.ClassifyState(
			hasDest,
			reserved,
			navReached,
			acquired,
			occupied,
			released && previous != DiagnosticPositionState.None && previous != DiagnosticPositionState.Released,
			false);
		var stateSnap = new DiagnosticPositionStateSnapshot
		{
			Unit = UnitActionLog.Slot(this),
			State = state,
			Previous = previous,
			Source = source,
			Destination = dest,
			HasDestination = hasDest,
			Distance = dist,
			Cover = coverLabel
		};
		UnitDiagnosticPositionConvergence.EmitPositionState(this, in stateSnap);

		if (identity != DiagnosticCoverIdentity.RealCoverSlot &&
		    identity != DiagnosticCoverIdentity.ZoneDesiredPosition &&
		    hasDest &&
		    (m_Ai == null || !m_Ai.IsZoneTacticalRequest || m_Ai.HasReadyZoneTacticalDestination))
		{
			var coverDest = new DiagnosticCoverDestinationSnapshot
			{
				Unit = UnitActionLog.Slot(this),
				CoverRequest = command.ToString(),
				CoverSource = source,
				CoverId = coverId,
				CoverValid = false,
				Identity = identity,
				DesiredPosition = dest,
				HasDesired = true,
				Destination = dest,
				HasDestination = true,
				Fallback = "C0",
				FallbackReason = UnitDiagnosticCoverIdentity.FallbackReason(in identitySnap, identity),
				LegacyCoverCandidateId = coverId,
				Region = "none",
				CandidateSource = "DestOnly"
			};
			UnitDiagnosticPositionConvergence.EmitCoverDestination(this, in coverDest);
		}

		EmitSpatialConvergence(current, dest, hasDest, mission, hasMission, coverId, enemy);
		_ = _remaining;
		_ = _path;
		_ = _vel;
		_ = _coverId;
	}

	private void EmitSpatialConvergence(
		Vector3 _current,
		Vector3 _destination,
		bool _hasDestination,
		Vector3 _mission,
		bool _hasMission,
		int _coverId,
		Transform _enemy)
	{
		if (m_Team == null)
			return;
		s_AllyScratch.Clear();
		UnitTeam.CopyActive(s_TeamScratch);
		for (int i = 0; i < s_TeamScratch.Count; i++)
		{
			UnitTeam other = s_TeamScratch[i];
			if (other == null || other == m_Team || other.Team != m_Team.Team)
				continue;
			Vector3 otherDest = other.transform.position;
			bool otherHasDest = false;
			Vector3 otherMission = default;
			bool otherHasMission = false;
			int otherCover = 0;
			if (other.TryGetComponent(out UnitAIController otherAi) && otherAi != null)
			{
				if (otherAi.CurrentContext.HasDestination)
				{
					otherHasMission = true;
					otherMission = otherAi.CurrentContext.Destination;
				}

				otherCover = otherAi.TacticalMovement.ReservedCoverCandidateId;
				if (otherCover == 0)
					otherCover = otherAi.TacticalMovement.CurrentTacticalPosition.CandidateId;
			}

			if (other.TryGetComponent(out NavMeshAgent otherAgent) &&
			    otherAgent != null &&
			    otherAgent.enabled &&
			    otherAgent.isOnNavMesh &&
			    (otherAgent.hasPath || otherAgent.pathPending))
			{
				otherDest = otherAgent.destination;
				otherHasDest = true;
			}
			else if (otherHasMission)
			{
				otherDest = otherMission;
				otherHasDest = true;
			}

			s_AllyScratch.Add(new UnitDiagnosticSpatial.AllySample
			{
				Slot = UnitActionLog.Slot(other),
				Position = other.transform.position,
				Destination = otherDest,
				MissionPoint = otherMission,
				CoverId = otherCover,
				HasDestination = otherHasDest,
				HasMission = otherHasMission
			});
		}

		Vector3 fireOrigin = _current + Vector3.up * 0.9f;
		Vector3 fireTarget = fireOrigin + transform.forward * 30f;
		bool hasRay = false;
		if (_enemy != null)
		{
			fireTarget = _enemy.position + Vector3.up * 1.2f;
			hasRay = true;
		}

		DiagnosticSpatialSnapshot spatial = UnitDiagnosticSpatial.Classify(
			_current,
			_destination,
			_hasDestination,
			_mission,
			_hasMission,
			_coverId,
			fireOrigin,
			fireTarget,
			hasRay,
			s_AllyScratch);
		UnitDiagnosticSpatial.EmitIfChanged(this, in spatial);
	}
	#endregion
}
