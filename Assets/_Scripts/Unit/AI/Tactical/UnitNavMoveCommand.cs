using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Search / Attack / Defense / Retreat / Flee → existing <see cref="UnitNavLocomotionDriver"/>. Not RTS ClickToMove.
/// Reason is diagnostic only. Walk only. Do not use vehicle NavigationRequest.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(26)]
public sealed class UnitNavMoveCommand : MonoBehaviour, IUnitMoveCommand
{
	#region Private Fields
	private UnitNavLocomotionDriver m_Driver;
	private UnitNavigationReason m_Reason;
	#endregion

	#region Public Properties
	public bool CanIssue
	{
		get
		{
			Bind();
			return m_Driver != null && m_Driver.enabled && m_Driver.gameObject.activeInHierarchy;
		}
	}

	public bool HasMoveIntent
	{
		get
		{
			Bind();
			return m_Driver != null && m_Driver.HasMoveIntent;
		}
	}

	public UnitNavigationReason Reason => m_Reason;
	#endregion

	#region Public Methods
	public bool TryMoveTo(Vector3 _destination, UnitNavigationReason _reason)
	{
		Bind();
		if (!CanIssue)
			return false;

		NavIssueResult result = m_Driver.IssueNavOrder(
			_destination,
			UnitNavLocomotionDriver.MoveTier.Walk,
			_reason);
		bool ok = result != NavIssueResult.Failed;
		if (ok)
			m_Reason = _reason;
		if (result == NavIssueResult.Issued && TryGetComponent(out UnitAIController ai))
			ai.DestinationToken.Bump();
		if (result == NavIssueResult.Issued && (UnitActionLog.Enabled || UnitDiagnosticLog.IsCapturing))
			EmitMoveRequest(_destination, _reason);
		if (UnitActionLog.Enabled)
		{
			string path = "none";
			if (TryGetComponent(out NavMeshAgent agent) && agent != null)
				path = UnitActionLog.AgentPath(agent);
			string payload =
				"issue dest=" + UnitActionLog.Vec(_destination) +
				" reason=" + _reason +
				" ok=" + (ok ? "1" : "0") +
				" result=" + result +
				" path=" + path +
				" source=Tactical";
			UnitActionLog.Write(this, UnitActionLog.Move, payload);
			if (result != NavIssueResult.Coalesced)
				UnitActionLog.Timeline(UnitActionLog.Move, "actor=" + UnitActionLog.Slot(this) + " " + payload);
		}
		return ok;
	}

	public void Stop()
	{
		Bind();
		if (m_Driver != null && m_Driver.enabled)
			m_Driver.HardStop();
		if (UnitActionLog.Enabled && m_Reason != UnitNavigationReason.None)
			UnitActionLog.Write(this, UnitActionLog.Move, "stop reasonWas=" + m_Reason + " source=Tactical");
		m_Reason = UnitNavigationReason.None;
	}
	#endregion

	#region Private Methods
	private void Bind()
	{
		if (m_Driver == null)
			TryGetComponent(out m_Driver);
	}

	private void EmitMoveRequest(Vector3 _destination, UnitNavigationReason _reason)
	{
		TryGetComponent(out UnitAIController ai);
		DiagnosticDestinationSource source = DiagnosticDestinationSource.MissionPoint;
		Vector3 mission = _destination;
		bool hasMission = true;
		Vector3 enemy = default;
		bool hasEnemy = false;
		string command = _reason.ToString();
		if (ai != null)
		{
			UnitAIStateContext ctx = ai.CurrentContext;
			command = ai.CurrentState.ToString();
			hasMission = ctx.HasDestination;
			if (hasMission)
				mission = ctx.Destination;
			if (ai.HasReadyZoneTacticalDestination)
			{
				source = DiagnosticDestinationSource.ZoneDesiredPosition;
			}
			else if (ai.CurrentState == UnitAIState.Search)
			{
				source = DiagnosticDestinationSource.SearchEvidence;
				mission = ctx.SearchPosition;
				hasMission = true;
			}
			else
			{
				source = UnitDiagnosticCoverIdentity.ClassifyDestinationSource(
					ai.CurrentState,
					ai.TacticalProfile != null && ai.TacticalProfile.UseCover,
					ai.HasEmergencyCoverDestination,
					ai.TacticalMovement.ReservedCoverCandidateId != 0,
					ai.HasTacticalRepositionRequest,
					ai.TacticalMovement.CurrentTacticalPosition.Valid);
			}

			if (ai.CurrentEngageTarget != null)
			{
				enemy = ai.CurrentEngageTarget.position;
				hasEnemy = true;
			}
			else if (ctx.TargetEntity != null)
			{
				enemy = ctx.TargetEntity.position;
				hasEnemy = true;
			}

			if (ai.IsZoneTacticalRequest &&
			    source != DiagnosticDestinationSource.ZoneDesiredPosition &&
			    !LegacyBoundaryGuard.IsEmergencyExplicitlyAllowed(ai))
				LegacyBoundaryGuard.NoteMoveRequestViolation(this, source, command);
		}

		float distEnemy = hasEnemy
			? UnitDiagnosticCoverIdentity.PlanarDistance(_destination, enemy)
			: -1f;
		var snap = new DiagnosticMoveRequestSnapshot
		{
			Unit = UnitActionLog.Slot(this),
			Command = command,
			DestinationSource = source,
			Destination = _destination,
			CurrentPosition = transform.position,
			DistanceToDestination = UnitDiagnosticCoverIdentity.PlanarDistance(transform.position, _destination),
			DistanceToEnemy = distEnemy,
			HasEnemy = hasEnemy,
			DistanceToMissionPoint = hasMission
				? UnitDiagnosticCoverIdentity.PlanarDistance(_destination, mission)
				: -1f,
			HasMission = hasMission,
			DestinationIsNearEnemy = UnitDiagnosticSpatial.DestinationIsNearEnemy(distEnemy, hasEnemy),
			DestinationVersion = ai != null ? ai.DestinationToken.Version : 0,
			ZoneId = ai != null && ai.HasReadyZoneTacticalDestination ? ai.ZoneTacticalDestination.ZoneId : 0,
			GeometryVersion = ai != null && ai.HasReadyZoneTacticalDestination
				? ai.ZoneTacticalDestination.GeometryVersion
				: 0,
			DesiredPosition = ai != null && ai.HasReadyZoneTacticalDestination
				? ai.ZoneTacticalDestination.DesiredPosition
				: default,
			HasDesiredPosition = ai != null && ai.HasReadyZoneTacticalDestination
		};
		UnitDiagnosticPositionConvergence.EmitMoveRequest(this, in snap);
	}
	#endregion
}
