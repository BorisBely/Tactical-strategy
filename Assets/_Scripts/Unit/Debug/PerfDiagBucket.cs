/// <summary>
/// Shared PERF-DIAG bucket indices for CPU and alloc samplers.
/// </summary>
public static class PerfDiagBucket
{
	public const int VisionUpdate = 0;
	public const int ScheduledScan = 1;
	public const int CheapPass = 2;
	public const int RangeFovPass = 3;
	public const int DetectionTick = 4;
	public const int PromotePending = 5;
	public const int TickContacts = 6;
	public const int RaiseContacts = 7;
	public const int TargetSelect = 8;
	public const int VisionSmoothForward = 9;
	public const int VisionRefreshProfile = 10;
	public const int VisionScopeScanTick = 11;
	public const int VisionScheduleDecision = 12;
	public const int VisionLateDetail = 13;
	public const int VisionApplyFrame = 14;
	public const int DetectionAllyReports = 15;
	public const int DetectionRecentlyLost = 16;
	public const int NavDriver = 17;
	public const int NavRtsMember = 18;
	public const int NavPathQuery = 19;
	public const int NavFacing = 20;
	public const int NavAnimatorPush = 21;
	public const int AiTick = 22;
	public const int WeaponAim = 23;
	public const int HandIk = 24;
	public const int FireControl = 25;
	public const int EngageDecide = 26;
	public const int VfxSpawn = 27;
	public const int AudioEmit = 28;
	public const int HealthTick = 29;
	public const int RouteMaintain = 30;
	public const int ProjectileTick = 31;
	public const int NavFacingTotal = 32;
	public const int NavFacingCandidate = 33;
	public const int NavFacingArbitrate = 34;
	public const int NavFacingError = 35;
	public const int NavFacingFingerprint = 36;
	public const int NavFacingApply = 37;
	public const int NavFacingRotationWrite = 38;
	public const int NavFacingTargetAim = 39;
	public const int VisionLinkValidate = 40;
	public const int VisionProbe = 41;
	public const int VisionOccluderTrack = 42;
	public const int VisionDeltaApply = 43;
	public const int SquadHud = 44;
	public const int PresentationScheduler = 45;
	public const int LodScheduler = 46;
	public const int CombatLifecycleScheduler = 47;
	public const int RtsSelection = 48;
	public const int AnimatorWeaponMode = 49;
	public const int AnimatorStance = 50;
	public const int EquippedWeaponPose = 51;
	public const int WeaponReadyHands = 52;
	public const int VisualLod = 53;
	public const int Ragdoll = 54;
	public const int RagdollCapture = 55;
	public const int Count = 56;

	public static readonly string[] Names =
	{
		"visionUpdate",
		"scheduledScan",
		"cheapPass",
		"rangeFovPass",
		"detectionTick",
		"promotePending",
		"tickContacts",
		"raiseContacts",
		"targetSelect",
		"visionSmoothForward",
		"visionRefreshProfile",
		"visionScopeScanTick",
		"visionScheduleDecision",
		"visionLateDetail",
		"visionApplyFrame",
		"detectionAllyReports",
		"detectionRecentlyLost",
		"navDriver",
		"navRtsMember",
		"navPathQuery",
		"navFacing",
		"navAnimatorPush",
		"aiTick",
		"weaponAim",
		"handIk",
		"fireControl",
		"engageDecide",
		"vfxSpawn",
		"audioEmit",
		"healthTick",
		"routeMaintain",
		"projectileTick",
		"navFacingTotal",
		"navFacingCandidate",
		"navFacingArbitrate",
		"navFacingError",
		"navFacingFingerprint",
		"navFacingApply",
		"navFacingRotationWrite",
		"navFacingTargetAim",
		"visionLinkValidate",
		"visionProbe",
		"visionOccluderTrack",
		"visionDeltaApply",
		"squadHud",
		"presentationScheduler",
		"lodScheduler",
		"combatLifecycleScheduler",
		"rtsSelection",
		"animatorWeaponMode",
		"animatorStance",
		"equippedWeaponPose",
		"weaponReadyHands",
		"visualLod",
		"ragdoll",
		"ragdollCapture"
	};
}
