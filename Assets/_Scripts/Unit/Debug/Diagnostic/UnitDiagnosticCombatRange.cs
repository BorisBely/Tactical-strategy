using UnityEngine;

/// <summary>First-contact combat distances. Telemetry only — no new standoff.</summary>
public enum DiagnosticCombatRangeKind
{
	FireCandidate = 0,
	Los = 1,
	Aim = 2,
	GateValid = 3,
	Shot = 4
}

public struct DiagnosticCombatRangeSnapshot
{
	public DiagnosticCombatRangeKind Kind;
	public float DistanceToEnemy;
	public float DistanceToMissionDestination;
	public float DistanceToActualDestination;
	public bool HasEnemy;
	public bool HasMission;
	public bool HasActual;
}

/// <summary>D-01 measured fire range of the current system. Does not invent a combat band.</summary>
public static class UnitDiagnosticCombatRange
{
	#region Public Methods
	public static string SampleName(DiagnosticCombatRangeKind _kind)
	{
		switch (_kind)
		{
			case DiagnosticCombatRangeKind.FireCandidate:
				return UnitDiagnosticCounters.DistAtFirstFireCandidate;
			case DiagnosticCombatRangeKind.Los:
				return UnitDiagnosticCounters.DistAtFirstLos;
			case DiagnosticCombatRangeKind.Aim:
				return UnitDiagnosticCounters.DistAtFirstAim;
			case DiagnosticCombatRangeKind.GateValid:
				return UnitDiagnosticCounters.DistAtFirstGate;
			default:
				return UnitDiagnosticCounters.DistAtFirstShot;
		}
	}

	public static string Format(in DiagnosticCombatRangeSnapshot _snap)
	{
		return "kind=" + _snap.Kind +
		       " distanceToEnemy=" + FormatOptional(_snap.HasEnemy, _snap.DistanceToEnemy) +
		       " distanceToMissionDestination=" + FormatOptional(_snap.HasMission, _snap.DistanceToMissionDestination) +
		       " distanceToActualDestination=" + FormatOptional(_snap.HasActual, _snap.DistanceToActualDestination);
	}

	public static void EmitFirst(Component _actor, in DiagnosticCombatRangeSnapshot _snap)
	{
		UnitDiagnosticTrace trace = UnitDiagnosticTrace.Get(_actor);
		if (trace == null || !trace.NoteCombatRangeFirst(_snap.Kind))
			return;

		UnitDiagnosticLog.Write(_actor, UnitActionLog.CombatRange, Format(in _snap));
		if (_snap.HasEnemy)
			UnitDiagnosticCounters.AddSample(SampleName(_snap.Kind), _snap.DistanceToEnemy);
	}

	public static void NoteFromActor(Component _actor, DiagnosticCombatRangeKind _kind, Transform _enemy)
	{
		if (_actor == null)
			return;
		Transform root = _actor.transform;
		bool hasEnemy = _enemy != null;
		float distEnemy = hasEnemy
			? UnitDiagnosticCoverIdentity.PlanarDistance(root.position, _enemy.position)
			: -1f;
		bool hasMission = false;
		float distMission = -1f;
		bool hasActual = false;
		float distActual = -1f;
		if (_actor.TryGetComponent(out UnitAIController ai) && ai != null)
		{
			if (ai.CurrentContext.HasDestination)
			{
				hasMission = true;
				distMission = UnitDiagnosticCoverIdentity.PlanarDistance(
					root.position,
					ai.CurrentContext.Destination);
			}
			else if (ai.CurrentState == UnitAIState.Search)
			{
				hasMission = true;
				distMission = UnitDiagnosticCoverIdentity.PlanarDistance(
					root.position,
					ai.CurrentContext.SearchPosition);
			}
		}

		if (_actor.TryGetComponent(out UnityEngine.AI.NavMeshAgent agent) &&
		    agent != null &&
		    agent.enabled &&
		    agent.isOnNavMesh &&
		    (agent.hasPath || agent.pathPending))
		{
			hasActual = true;
			distActual = UnitDiagnosticCoverIdentity.PlanarDistance(root.position, agent.destination);
		}

		DiagnosticCombatRangeSnapshot snap = Build(
			_kind,
			distEnemy,
			hasEnemy,
			distMission,
			hasMission,
			distActual,
			hasActual);
		EmitFirst(_actor, in snap);
	}

	public static DiagnosticCombatRangeSnapshot Build(
		DiagnosticCombatRangeKind _kind,
		float _distanceToEnemy,
		bool _hasEnemy,
		float _distanceToMission,
		bool _hasMission,
		float _distanceToActual,
		bool _hasActual)
	{
		return new DiagnosticCombatRangeSnapshot
		{
			Kind = _kind,
			DistanceToEnemy = _distanceToEnemy,
			HasEnemy = _hasEnemy,
			DistanceToMissionDestination = _distanceToMission,
			HasMission = _hasMission,
			DistanceToActualDestination = _distanceToActual,
			HasActual = _hasActual
		};
	}
	#endregion

	#region Private Methods
	private static string FormatOptional(bool _has, float _value)
	{
		return _has ? UnitActionLog.F2(_value) : "none";
	}
	#endregion
}
