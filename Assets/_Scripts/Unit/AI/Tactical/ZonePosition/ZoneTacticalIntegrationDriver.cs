using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// #13.2F.6 per-unit production bind. Tick after cover overlay. Does not rewrite #14.
/// Failed zone request holds position — never falls through to mission C0.
/// </summary>
public sealed class ZoneTacticalIntegrationDriver
{
	#region Constants
	private const float c_RetrySeconds = 1.25f;
	#endregion

	#region Private Fields
	private readonly ZonePositionLifecycle m_Life = new ZonePositionLifecycle();
	private readonly ZonePositionSolveScheduler m_Scheduler = new ZonePositionSolveScheduler();
	private readonly ZonePositionNavMeshSampler m_Sampler = new ZonePositionNavMeshSampler(1.2f);
	private readonly List<ZonePositionResult> m_ZoneOptions = new List<ZonePositionResult>(4);
	private readonly List<ZoneReservationFootprint> m_OptionFootprints = new List<ZoneReservationFootprint>(8);
	private readonly List<WeaponPositionCandidate> m_PreferenceCandidates = new List<WeaponPositionCandidate>(4);
	private readonly List<int> m_PreferenceRank = new List<int>(4);
	private ZonePositionAcceptedContext m_Accepted;
	private ProtectionZone m_Zone;
	private float m_RetryAt;
	private bool m_ZoneRequest;
	#endregion

	#region Public Properties
	public bool IsZoneRequest => m_ZoneRequest;

	public ZonePositionLifecycle Life => m_Life;
	#endregion

	#region Public Methods
	public void Tick(UnitAIController _controller, TacticalWorld _world, bool _useCover)
	{
		if (_controller == null)
			return;

		bool enabled = _world != null && _world.EnableZoneTacticalIntegration;
		if (enabled)
			_world.NoteArenaIntegrationExpected();

		bool zoneRequest = ZoneTacticalIntegration.IsZoneRequest(
			_controller.CurrentState, enabled, _useCover);
		if (!zoneRequest)
		{
			if (m_ZoneRequest)
				Release(_controller, _world, ZoneReservationReason.CommandChanged);
			m_ZoneRequest = false;
			return;
		}

		bool wasZoneRequest = m_ZoneRequest;
		m_ZoneRequest = true;
		if (!wasZoneRequest)
			LegacyBoundaryGuard.BeginZone(_controller, _controller.CurrentState);
		ZoneReservationBoard board = _world.ZoneReservations;
		if (!TryBuildThreat(_controller, out ThreatDirectionKnowledge threat))
			return;

		int unitId = _controller.CoverOccupancyUnitId;
		ZonePositionUnitContext unit = BuildUnit(_controller, unitId);
		var nav = new ZonePositionNavContext(true, NavMesh.SamplePosition(
			_controller.transform.position, out _, 2f, NavMesh.AllAreas), m_Sampler);

		if (!ZoneTacticalIntegration.TrySelectZone(
			    _world.Zones, _controller.transform.position, m_Zone, out ProtectionZone zone))
		{
			FailHold(_controller, ZoneTacticalFailureReason.NoZone, 0, Vector3.zero, 0);
			return;
		}

		m_Zone = zone;
		var runtime = new ZonePositionRuntimeContext(
			unitId,
			EngageTargetId(_controller),
			0f,
			ZoneTacticalIntegration.CommandKind(_controller.CurrentState),
			in threat,
			in unit,
			zone,
			in nav);

		TacticalWoundSafetyContract.ObserveRuntime(_controller, m_Life.Reached);
		bool woundReplan = TacticalWoundSafetyContract.ConsumePendingReplan(_controller) ||
		                   TacticalWoundSafetyContract.ShouldForceSolve(_controller);
		bool needSolve = !m_Accepted.HasResult || Time.time >= m_RetryAt || woundReplan;
		if (!needSolve)
		{
			m_Scheduler.Observe(in m_Accepted, in runtime);
			needSolve = m_Scheduler.HasPending(unitId);
		}

		if (needSolve)
		{
			ZonePositionResolveRequest request;
			if (!m_Scheduler.TryDequeue(unitId, out request))
			{
				request = new ZonePositionResolveRequest(
					unitId,
					zone.ZoneId,
					zone.GeometryVersion,
					ZonePositionResolveReason.InitialSolve,
					1,
					m_Accepted.SolveId);
			}

			PositionExclusion exclusion = board != null
				? board.CreateExclusion(zone.ZoneId, unitId, ZoneReservationBoard.DefaultFootprintRadius)
				: PositionExclusion.None;
			WeaponTacticalZoneOptions.Collect(
				zone, in threat, in unit, in nav, in exclusion, m_OptionFootprints, m_ZoneOptions);
			TacticalWoundState wound = TacticalWoundContract.StateFrom(
				_controller.GetComponent<UnitHealth>(),
				UnitLifeStateMath.Resolve(
					_controller.GetComponent<UnitHealth>(),
					_controller.GetComponent<UnitConsciousness>()));
			ZoneExposureMode currentExposure = _controller.HasReadyZoneTacticalDestination
				? _controller.ZoneTacticalDestination.ExposureMode
				: ZoneExposureMode.Exposed;
			WoundSafetyZoneDecision safetyDecision = TacticalWoundSafetyContract.DecideZoneSolve(
				_controller,
				wound,
				_controller.transform.position,
				currentExposure,
				m_ZoneOptions,
				Time.time,
				woundReplan,
				out ZonePositionResult safetyPick);
			if (safetyDecision == WoundSafetyZoneDecision.HoldCurrent)
			{
				if (m_Life.Destination.IsReady)
					m_RetryAt = float.MaxValue;
				else
					m_RetryAt = Time.time + c_RetrySeconds;
			}
			else
			{
				ZonePositionResult solved = safetyDecision == WoundSafetyZoneDecision.CommitSafetyTarget
					? safetyPick
					: m_ZoneOptions.Count > 0
						? m_ZoneOptions[0]
						: ZonePositionResult.NoPosition(ZonePositionFailureReason.NoCandidatePosition);
				int solveId = request.PreviousSolveId + 1;
				m_Accepted = ZonePositionAcceptedContext.Capture(in runtime, in solved, solveId);
				UnitDiagnosticCounters.AddZone("EventDrivenSolve");
				ZonePositionSolveLog.Emit(_controller, zone, in threat, in solved);

				if (m_Life.Reserved && m_Life.Destination.IsReady)
				{
					Vector3 previous = m_Life.Destination.DesiredPosition;
					if (solved.HasDesiredPosition &&
					    (previous - solved.DesiredPosition).sqrMagnitude > 0.25f)
					{
						m_Life.NotifyDestinationChanged(
							board,
							_controller.DestinationToken.Version,
							Time.time,
							null,
							_controller);
					}
				}

				WeaponTacticalProfile profile = _controller.GetTacticalProfile();
				WeaponDefinition weapon = WeaponTacticalRuntimeBinding.ResolveDefinition(_controller);
				ZoneTacticalExecutionResult commit = safetyDecision == WoundSafetyZoneDecision.CommitSafetyTarget
					? ZoneTacticalIntegration.CommitSolve(
						m_Life,
						in safetyPick,
						zone,
						_controller.DestinationToken,
						unitId,
						board,
						Time.time,
						null,
						_controller,
						false)
					: ZoneTacticalIntegration.CommitRankedSolve(
						m_Life,
						m_ZoneOptions,
						in profile,
						WeaponTacticalRuntimeBinding.WeaponName(weapon),
						in threat,
						_controller.transform.position,
						weapon,
						zone,
						_controller.DestinationToken,
						unitId,
						board,
						Time.time,
						null,
						_controller,
						false,
						m_PreferenceCandidates,
						m_PreferenceRank);
				if (!commit.IsFailed)
				{
					for (int i = 0; i < m_ZoneOptions.Count; i++)
					{
						if (!m_ZoneOptions[i].HasDesiredPosition)
							continue;
						if ((m_ZoneOptions[i].DesiredPosition - commit.DesiredPosition).sqrMagnitude > 0.01f)
							continue;
						m_Accepted = ZonePositionAcceptedContext.Capture(in runtime, m_ZoneOptions[i], solveId);
						break;
					}
				}
				if (commit.IsFailed)
				{
					m_RetryAt = Time.time + c_RetrySeconds;
					m_Accepted = ZonePositionAcceptedContext.Empty;
					return;
				}

				m_RetryAt = float.MaxValue;
			}
		}

		AdvanceArrival(_controller, board);
	}

	public void NotifyArrival(UnitAIController _controller, TacticalWorld _world)
	{
		if (!m_ZoneRequest || _controller == null)
			return;
		AdvanceArrival(_controller, _world != null ? _world.ZoneReservations : null);
	}

	public void Release(
		UnitAIController _controller,
		TacticalWorld _world,
		ZoneReservationReason _reason)
	{
		ZoneReservationBoard board = _world != null ? _world.ZoneReservations : null;
		if (m_Life.State != ZonePositionLifecycleState.None &&
		    m_Life.State != ZonePositionLifecycleState.Released)
			m_Life.Release(board, _reason, Time.time, _controller);
		if (_controller != null)
		{
			_controller.ClearZoneTacticalDestination();
			LegacyBoundaryGuard.Rebind(_controller, _controller.CurrentState);
		}
		m_Accepted = ZonePositionAcceptedContext.Empty;
		m_Zone = null;
		m_RetryAt = 0f;
		m_ZoneRequest = false;
	}
	#endregion

	#region Private Methods
	private void AdvanceArrival(UnitAIController _controller, ZoneReservationBoard _board)
	{
		if (!_controller.HasReadyZoneTacticalDestination || !m_Life.Reserved)
			return;

		if (_controller.DestinationToken.Version != m_Life.CommittedDestinationVersion &&
		    m_Life.CommittedDestinationVersion > 0)
			m_Life.NotifyIssued(_controller);

		if (!m_Life.Reached && _controller.TacticalDestinationReached)
			m_Life.NoteReached(_controller);

		if (m_Life.Reached && !m_Life.Acquired)
			m_Life.TryAcquire(_board, _controller, Time.time);

		if (m_Life.Acquired && !m_Life.Occupied)
		{
			m_Life.TryOccupy(_board, _controller.transform.position, Time.time, _controller);
			if (m_Life.Occupied)
				UnitDiagnosticCounters.NoteArenaZoneLifecycleActual();
		}
	}

	private void FailHold(
		UnitAIController _controller,
		ZoneTacticalFailureReason _reason,
		int _zoneId,
		Vector3 _desired,
		int _reservationId)
	{
		ZoneTacticalExecutionResult result = ZoneTacticalFailure.Resolve(
			ZoneTacticalRequestKind.Zone,
			_reason,
			ZoneTacticalIntegration.c_ZoneFallbackPolicy,
			_zoneId,
			_desired,
			Vector3.zero,
			_reservationId,
			Vector3.zero);
		ZoneTacticalFailureLog.Emit(_controller, in result);
		if (_controller != null)
			_controller.ClearZoneTacticalDestination();
		m_RetryAt = Time.time + c_RetrySeconds;
	}

	private static bool TryBuildThreat(UnitAIController _controller, out ThreatDirectionKnowledge _threat)
	{
		if (_controller.ThreatDirection != null &&
		    _controller.ThreatDirection.TryGetThreatDirection(out _threat) &&
		    _threat.HasValue)
			return true;

		Vector3 dir = _controller.CurrentContext.AttackDirection;
		if (dir.sqrMagnitude < 0.0001f && _controller.CurrentContext.HasDestination)
			dir = _controller.CurrentContext.Destination - _controller.transform.position;
		if (dir.sqrMagnitude < 0.0001f)
		{
			_threat = default;
			return false;
		}

		_threat = ZoneTacticalIntegration.ThreatFromDirection(dir);
		return true;
	}

	private static ZonePositionUnitContext BuildUnit(UnitAIController _controller, int _unitId)
	{
		float radius = 0.3f;
		float height = 1.8f;
		if (_controller.TryGetComponent(out CapsuleCollider capsule) && capsule != null)
		{
			radius = Mathf.Max(0.15f, capsule.radius);
			height = Mathf.Max(1f, capsule.height);
		}

		return new ZonePositionUnitContext(
			_unitId,
			radius,
			height,
			_controller.transform.position,
			0.05f,
			0.45f);
	}

	private static int EngageTargetId(UnitAIController _controller)
	{
		Transform target = _controller.CurrentEngageTarget;
		if (target == null)
			return 0;
		return target.GetEntityId().GetHashCode();
	}
	#endregion
}
