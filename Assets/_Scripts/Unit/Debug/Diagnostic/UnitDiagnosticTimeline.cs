/// <summary>
/// Timeline keeps decision changes, not cache churn or per-tick heartbeats.
/// </summary>
public static class UnitDiagnosticTimeline
{
	#region Public Methods
	public static bool ShouldWrite(string _channel)
	{
		if (string.IsNullOrEmpty(_channel))
			return false;

		switch (_channel)
		{
			case UnitActionLog.Spawn:
			case UnitActionLog.Death:
			case UnitActionLog.Life:
			case UnitActionLog.Threat:
			case UnitActionLog.PositionChange:
			case UnitActionLog.TargetSwitch:
			case UnitActionLog.TargetClear:
			case UnitActionLog.TargetHold:
			case UnitActionLog.TargetRelation:
			case UnitActionLog.LofState:
			case UnitActionLog.SearchTransition:
			case UnitActionLog.SearchExit:
			case UnitActionLog.ReadinessTransition:
			case UnitActionLog.ReadinessDecision:
			case UnitActionLog.NavStateChange:
			case UnitActionLog.NavTransition:
			case UnitActionLog.NavPassage:
			case UnitActionLog.NavIssue:
			case UnitActionLog.NavInvalidCompletion:
			case UnitActionLog.ShotAttempt:
			case UnitActionLog.ShotResult:
			case UnitActionLog.RoeChange:
			case UnitActionLog.IdentityCommit:
			case UnitActionLog.CoverCacheSummary:
			case UnitActionLog.CoverDestination:
			case UnitActionLog.CoverQuery:
			case UnitActionLog.ZoneUsabilityCheck:
			case UnitActionLog.ZoneUsabilitySummary:
			case UnitActionLog.ZonePositionSolve:
			case UnitActionLog.ExposureEvaluation:
			case UnitActionLog.ExposureValidation:
			case UnitActionLog.ExposureValidationMismatch:
			case UnitActionLog.ZoneTacticalDestination:
			case UnitActionLog.SurfaceEndEvaluation:
			case UnitActionLog.SharedGeometry:
			case UnitActionLog.ZonePositionResolveRequest:
			case UnitActionLog.ZonePositionSolveSummary:
			case UnitActionLog.MoveRequest:
			case UnitActionLog.PositionAcquire:
			case UnitActionLog.NavReset:
			case UnitActionLog.PositionState:
			case UnitActionLog.ArrivalFailure:
			case UnitActionLog.SpatialConvergence:
			case UnitActionLog.CombatRange:
			case UnitActionLog.PositionDecision:
			case UnitActionLog.LegacyCoverUse:
			case UnitActionLog.ZoneCoverUse:
			case UnitActionLog.WeaponTacticalProfile:
			case UnitActionLog.WeaponPositionPreference:
			case UnitActionLog.WeaponPositionSelection:
			case UnitActionLog.RankBehaviour:
			case UnitActionLog.RankDecision:
			case UnitActionLog.RankFallback:
			case UnitActionLog.RankReevaluation:
			case UnitActionLog.WeaponRankPositionDecision:
			case UnitActionLog.GroupCreated:
			case UnitActionLog.GroupFormation:
			case UnitActionLog.GroupIntent:
			case UnitActionLog.GroupCohesion:
			case UnitActionLog.GroupMovementIntent:
			case UnitActionLog.CqbEntryContract:
			case UnitActionLog.CqbPositionDistribution:
			case UnitActionLog.WoundStateChange:
			case UnitActionLog.UnderFire:
			case UnitActionLog.UnderFireShot:
			case UnitActionLog.ZoneTacticalFailure:
			case UnitActionLog.ZonePositionLifecycle:
				return true;
			default:
				return false;
		}
	}
	#endregion
}
