using Unity.Profiling;

/// <summary>
/// Shared Profiler markers for infantry hot paths. Filter by <c>Infantry.</c> in the Profiler.
/// </summary>
public static class InfantryProfilerMarkers
{
	#region Public Fields
	public static readonly ProfilerMarker VisionScan = new ProfilerMarker("Infantry.Vision.Scan");
	public static readonly ProfilerMarker VisionSmoothForward = new ProfilerMarker("Infantry.Vision.SmoothForward");
	public static readonly ProfilerMarker VisionRefreshProfile = new ProfilerMarker("Infantry.Vision.RefreshProfile");
	public static readonly ProfilerMarker VisionScopeScanTick = new ProfilerMarker("Infantry.Vision.ScopeScanTick");
	public static readonly ProfilerMarker VisionScheduleDecision = new ProfilerMarker("Infantry.Vision.ScheduleDecision");
	public static readonly ProfilerMarker VisionLateDetail = new ProfilerMarker("Infantry.Vision.LateDetail");
	public static readonly ProfilerMarker VisionApplyFrame = new ProfilerMarker("Infantry.Vision.ApplyFrame");

	public static readonly ProfilerMarker DetectionTick = new ProfilerMarker("Infantry.Detection.Tick");
	public static readonly ProfilerMarker DetectionPromotePending = new ProfilerMarker("Infantry.Detection.PromotePending");
	public static readonly ProfilerMarker DetectionTickContacts = new ProfilerMarker("Infantry.Detection.TickContacts");
	public static readonly ProfilerMarker DetectionAllyReports = new ProfilerMarker("Infantry.Detection.AllyReports");
	public static readonly ProfilerMarker DetectionRecentlyLost = new ProfilerMarker("Infantry.Detection.RecentlyLost");
	public static readonly ProfilerMarker DetectionRaiseChanged = new ProfilerMarker("Infantry.Detection.RaiseChanged");

	public static readonly ProfilerMarker TargetSelect = new ProfilerMarker("Infantry.Combat.TargetSelect");
	public static readonly ProfilerMarker AiTick = new ProfilerMarker("Infantry.AI.Tick");
	public static readonly ProfilerMarker Hitscan = new ProfilerMarker("Infantry.Combat.Hitscan");
	public static readonly ProfilerMarker LineOfFire = new ProfilerMarker("Infantry.Combat.LineOfFire");
	public static readonly ProfilerMarker InjuryCatalogRoll = new ProfilerMarker("Infantry.Health.InjuryCatalog.Roll");
	public static readonly ProfilerMarker ShotgunCommit = new ProfilerMarker("Infantry.Health.Shotgun.Commit");
	public static readonly ProfilerMarker ExplosionDamage = new ProfilerMarker("Infantry.Health.ExplosionDamage");
	public static readonly ProfilerMarker InjuryEffectsRebuild = new ProfilerMarker("Infantry.Health.InjuryEffects.Rebuild");

	public static readonly ProfilerMarker NavDriver = new ProfilerMarker("Infantry.Nav.Driver");
	public static readonly ProfilerMarker NavRtsMember = new ProfilerMarker("Infantry.Nav.RtsMember");
	public static readonly ProfilerMarker NavPathQuery = new ProfilerMarker("Infantry.Nav.PathQuery");
	public static readonly ProfilerMarker NavFacing = new ProfilerMarker("Infantry.Nav.Facing");
	public static readonly ProfilerMarker NavFacingTotal = new ProfilerMarker("Infantry.Nav.Facing.Total");
	public static readonly ProfilerMarker NavFacingCandidate = new ProfilerMarker("Infantry.Nav.Facing.Candidate");
	public static readonly ProfilerMarker NavFacingArbitrate = new ProfilerMarker("Infantry.Nav.Facing.Arbitrate");
	public static readonly ProfilerMarker NavFacingError = new ProfilerMarker("Infantry.Nav.Facing.Error");
	public static readonly ProfilerMarker NavFacingFingerprint = new ProfilerMarker("Infantry.Nav.Facing.Fingerprint");
	public static readonly ProfilerMarker NavFacingApply = new ProfilerMarker("Infantry.Nav.Facing.Apply");
	public static readonly ProfilerMarker NavFacingRotationWrite = new ProfilerMarker("Infantry.Nav.Facing.RotationWrite");
	public static readonly ProfilerMarker NavFacingTargetAim = new ProfilerMarker("Infantry.Nav.Facing.TargetAim");
	public static readonly ProfilerMarker NavAnimatorPush = new ProfilerMarker("Infantry.Nav.AnimatorPush");
	#endregion
}
