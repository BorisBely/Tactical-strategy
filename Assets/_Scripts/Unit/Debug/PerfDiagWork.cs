using System.Text;
using UnityEngine;

/// <summary>
/// PERF-DIAG work counters. Cheap increments only. Reset at capture window start.
/// </summary>
public static class PerfDiagWork
{
	#region Public Fields
	public static int VisionScans;
	public static int DetectionTicks;
	public static int ContactsProcessed;
	public static int ContactTickSkipped;
	public static int TargetSelects;
	public static int TargetSelectSkipped;
	public static int TargetSelectionSwitches;
	public static int LineOfFireChecks;
	public static int AiTicks;
	public static int AiPerceptionReads;
	public static int AiPerceptionRefreshes;
	public static int DetectionTicksFromAI;
	public static int PerceptionMutationsFromAI;
	public static int AiImmediateThreatTicks;
	public static int AiImmediateThreatEvents;
	public static int AiEmergencyDirty;
	public static int AiEmergencyEvaluations;
	public static int AiSchedulerTicks;
	public static int AiSchedulerRegistered;
	public static int AiSchedulerDue;
	public static int AiSchedulerEmergency;
	public static int AiScheduledEvaluations;
	public static int AiResolveActionCalls;
	public static int AiDirtyEvents;
	public static int AiCoalescedEvaluations;
	public static int AiCoalescedDirtyEvents;
	public static int AiImmediateEventEvaluations;
	public static int AiDuplicateEvaluationSuppressed;
	public static int AiHandlerTicks;
	public static int AiHandlerScheduled;
	public static int AiHandlerEventDriven;
	public static int AiHandlerSkippedIdle;
	public static int AiHandlerDuplicateSuppressed;
	public static int AiCommandIssued;
	public static int AiCombatIntentIssued;
	public static int AiDirectNavExecutions;
	public static int AiDirectWeaponExecutions;
	public static int AiPerceptionMutations;
	public static int AiSchedulerUnregistered;
	public static int AiSchedulerSkippedInactive;
	public static int AiSchedulerLodDeferred;
	public static int AiSchedulerDuplicateRegistrationsSuppressed;
	public static int DetectionSchedulerRegistered;
	public static int DetectionSchedulerUnregistered;
	public static int DetectionSchedulerTicks;
	public static int DetectionSchedulerExecuted;
	public static int DetectionSchedulerSkipped;
	public static int WeaponSchedulerRegistered;
	public static int WeaponSchedulerUnregistered;
	public static int WeaponSchedulerTicks;
	public static int WeaponSchedulerExecuted;
	public static int WeaponSchedulerSkipped;
	public static int RtsSchedulerRegistered;
	public static int RtsSchedulerUnregistered;
	public static int RtsSchedulerTicks;
	public static int RtsSchedulerExecuted;
	public static int RtsSchedulerSkipped;
	public static int RtsSchedulerPresentationExecuted;
	public static int ThreatSchedulerRegistered;
	public static int ThreatSchedulerUnregistered;
	public static int ThreatSchedulerTicks;
	public static int ThreatSchedulerExecuted;
	public static int ThreatSchedulerSkipped;
	public static int RouteEvals;
	public static int ExposureEvals;
	public static int CoverQueries;
	public static int IkLateUpdates;
	public static int RtsMemberUpdates;
	public static int RtsRouteEvaluations;
	public static int RtsWaypointTicks;
	public static int RtsRouteChanges;
	public static int RtsWaypointChanges;
	public static int RtsPresentationUpdates;
	public static int OnGuiCalls;
	public static int CombatHudLateUpdates;
	public static int VisionFramesApplied;
	public static int PerceptionChanged;
	public static int ContactsChanged;
	public static int AllyReports;
	public static int AllyReportDeliveries;
	public static int AllyReportSkippedRedundant;
	public static int AllyReportBudgetSkipped;
	public static int EngageDecideSkipped;
	public static int VisionSmoothForwardCalls;
	public static int VisionRefreshProfileCalls;
	public static int VisionFrameApplyCalls;
	public static int VisionFrameApplySkipped;
	public static int VisionFrameApplyForced;
	public static int VisionScansCheap;
	public static int VisionScansRangeFov;
	public static int VisionScansDetail;
	public static int VisionScansFar;
	public static int VisionScansNormal;
	public static int VisionScansCombat;
	public static int VisionScansCritical;
	public static int VisionImmediateScans;
	public static int VisionDeferredByBudget;
	public static int VisionCandidatesBefore;
	public static int VisionCandidatesAfter;
	public static int VisionLosChecks;
	public static int VisionLosCacheHits;
	public static int VisionWakeEvents;
	public static int VisionWakeEventsSuppressed;
	public static int VisionSchedulerRegistered;
	public static int VisionSchedulerExecuted;
	public static int VisionSchedulerSkipped;
	public static int VisionSchedulerSkippedNormal;
	public static int VisionSchedulerSkippedCombat;
	public static int VisionSchedulerEmergency;
	public static int NavClickToMoveUpdates;
	public static int NavClickToMoveEarlyReturns;
	public static int NavDriverUpdates;
	public static int NavPathQueries;
	public static int NavSetDestination;
	public static int NavResetPath;
	public static int NavFacingUpdates;
	public static int NavAnimatorPushes;
	public static int NavEarlyArrival;
	public static int NavFacingEvaluations;
	public static int NavFacingSkips;
	public static int NavFacingApplies;
	public static int NavFacingForced;
	public static int NavAnimatorPushEvaluations;
	public static int NavAnimatorPushSkips;
	public static int NavAnimatorPushForced;
	public static int NavFacingEarlySkips;
	public static int FacingCandidateChecks;
	public static int FacingArbitrations;
	public static int FacingErrorEstimates;
	public static int FacingFingerprints;
	public static int FacingGatePassed;
	public static int FacingApplyCalls;
	public static int FacingRotationWrites;
	public static int FacingWriteSkips;
	public static int FacingSkippedNoDirection;
	public static int FacingSkippedDeadzone;
	public static int FacingComponentSearches;
	public static int FacingCompositionRefreshes;
	public static int FacingContextBuilds;
	public static int FacingTargetAimReads;
	public static int NavAgentSnapshots;
	public static int FacingCombatTargetFrames;
	public static int FacingModeTransitions;
	public static int NavAnimatorEarlySkips;
	public static int AnimEvaluations;
	public static int AnimEarlyOuts;
	public static int AnimStateChanges;
	public static int AnimApplies;
	public static int IkEvaluations;
	public static int IkSkipped;
	public static int IkByLodNear;
	public static int IkByLodNormal;
	public static int IkByLodFar;
	public static int IkByLodVeryFar;
	public static int PresentationDirtyEvents;
	public static int PresentationCoalesced;
	public static int PresentationSchedulerRegistered;
	public static int PresentationSchedulerUnregistered;
	public static int PresentationSchedulerTicks;
	public static int PresentationSchedulerExecuted;
	public static int HudLateUpdateCalls;
	public static int HudDirtyEvents;
	public static int HudRefreshes;
	public static int HudCoalesced;
	public static int HudSkippedUnchanged;
	public static int HudUiWrites;
	public static int HudWorldMarkerUpdates;
	public static int HudCanvasRebuilds;
	public static int HudTextWrites;
	public static int HudIconWrites;
	public static int HudActiveElements;
	public static int UnitLodEvaluations;
	public static int UnitLodChanges;
	public static int UnitLodCoalesced;
	public static int UnitLodByCritical;
	public static int UnitLodByHigh;
	public static int UnitLodByNormal;
	public static int UnitLodByLowFar;
	public static int UnitLodOverrides;
	public static int UnitLodThrashSuppressed;
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
	}
	#endregion

	#region Public Methods
	public static void Reset()
	{
		VisionScans = 0;
		DetectionTicks = 0;
		ContactsProcessed = 0;
		ContactTickSkipped = 0;
		TargetSelects = 0;
		TargetSelectSkipped = 0;
		TargetSelectionSwitches = 0;
		LineOfFireChecks = 0;
		AiTicks = 0;
		AiPerceptionReads = 0;
		AiPerceptionRefreshes = 0;
		DetectionTicksFromAI = 0;
		PerceptionMutationsFromAI = 0;
		AiImmediateThreatTicks = 0;
		AiImmediateThreatEvents = 0;
		AiEmergencyDirty = 0;
		AiEmergencyEvaluations = 0;
		AiSchedulerTicks = 0;
		AiSchedulerRegistered = 0;
		AiSchedulerDue = 0;
		AiSchedulerEmergency = 0;
		AiScheduledEvaluations = 0;
		AiResolveActionCalls = 0;
		AiDirtyEvents = 0;
		AiCoalescedEvaluations = 0;
		AiCoalescedDirtyEvents = 0;
		AiImmediateEventEvaluations = 0;
		AiDuplicateEvaluationSuppressed = 0;
		AiHandlerTicks = 0;
		AiHandlerScheduled = 0;
		AiHandlerEventDriven = 0;
		AiHandlerSkippedIdle = 0;
		AiHandlerDuplicateSuppressed = 0;
		AiCommandIssued = 0;
		AiCombatIntentIssued = 0;
		AiDirectNavExecutions = 0;
		AiDirectWeaponExecutions = 0;
		AiPerceptionMutations = 0;
		AiSchedulerUnregistered = 0;
		AiSchedulerSkippedInactive = 0;
		AiSchedulerLodDeferred = 0;
		AiSchedulerDuplicateRegistrationsSuppressed = 0;
		DetectionSchedulerRegistered = 0;
		DetectionSchedulerUnregistered = 0;
		DetectionSchedulerTicks = 0;
		DetectionSchedulerExecuted = 0;
		DetectionSchedulerSkipped = 0;
		WeaponSchedulerRegistered = 0;
		WeaponSchedulerUnregistered = 0;
		WeaponSchedulerTicks = 0;
		WeaponSchedulerExecuted = 0;
		WeaponSchedulerSkipped = 0;
		RtsSchedulerRegistered = 0;
		RtsSchedulerUnregistered = 0;
		RtsSchedulerTicks = 0;
		RtsSchedulerExecuted = 0;
		RtsSchedulerSkipped = 0;
		RtsSchedulerPresentationExecuted = 0;
		ThreatSchedulerRegistered = 0;
		ThreatSchedulerUnregistered = 0;
		ThreatSchedulerTicks = 0;
		ThreatSchedulerExecuted = 0;
		ThreatSchedulerSkipped = 0;
		RouteEvals = 0;
		ExposureEvals = 0;
		CoverQueries = 0;
		IkLateUpdates = 0;
		RtsMemberUpdates = 0;
		RtsRouteEvaluations = 0;
		RtsWaypointTicks = 0;
		RtsRouteChanges = 0;
		RtsWaypointChanges = 0;
		RtsPresentationUpdates = 0;
		OnGuiCalls = 0;
		CombatHudLateUpdates = 0;
		VisionFramesApplied = 0;
		PerceptionChanged = 0;
		ContactsChanged = 0;
		AllyReports = 0;
		AllyReportDeliveries = 0;
		AllyReportSkippedRedundant = 0;
		AllyReportBudgetSkipped = 0;
		EngageDecideSkipped = 0;
		VisionSmoothForwardCalls = 0;
		VisionRefreshProfileCalls = 0;
		VisionFrameApplyCalls = 0;
		VisionFrameApplySkipped = 0;
		VisionFrameApplyForced = 0;
		VisionScansCheap = 0;
		VisionScansRangeFov = 0;
		VisionScansDetail = 0;
		VisionScansFar = 0;
		VisionScansNormal = 0;
		VisionScansCombat = 0;
		VisionScansCritical = 0;
		VisionImmediateScans = 0;
		VisionDeferredByBudget = 0;
		VisionCandidatesBefore = 0;
		VisionCandidatesAfter = 0;
		VisionLosChecks = 0;
		VisionLosCacheHits = 0;
		VisionWakeEvents = 0;
		VisionWakeEventsSuppressed = 0;
		VisionSchedulerRegistered = 0;
		VisionSchedulerExecuted = 0;
		VisionSchedulerSkipped = 0;
		VisionSchedulerSkippedNormal = 0;
		VisionSchedulerSkippedCombat = 0;
		VisionSchedulerEmergency = 0;
		NavClickToMoveUpdates = 0;
		NavClickToMoveEarlyReturns = 0;
		NavDriverUpdates = 0;
		NavPathQueries = 0;
		NavSetDestination = 0;
		NavResetPath = 0;
		NavFacingUpdates = 0;
		NavAnimatorPushes = 0;
		NavEarlyArrival = 0;
		NavFacingEvaluations = 0;
		NavFacingSkips = 0;
		NavFacingApplies = 0;
		NavFacingForced = 0;
		NavAnimatorPushEvaluations = 0;
		NavAnimatorPushSkips = 0;
		NavAnimatorPushForced = 0;
		NavFacingEarlySkips = 0;
		FacingCandidateChecks = 0;
		FacingArbitrations = 0;
		FacingErrorEstimates = 0;
		FacingFingerprints = 0;
		FacingGatePassed = 0;
		FacingApplyCalls = 0;
		FacingRotationWrites = 0;
		FacingWriteSkips = 0;
		FacingSkippedNoDirection = 0;
		FacingSkippedDeadzone = 0;
		FacingComponentSearches = 0;
		FacingCompositionRefreshes = 0;
		FacingContextBuilds = 0;
		FacingTargetAimReads = 0;
		NavAgentSnapshots = 0;
		FacingCombatTargetFrames = 0;
		FacingModeTransitions = 0;
		NavAnimatorEarlySkips = 0;
		AnimEvaluations = 0;
		AnimEarlyOuts = 0;
		AnimStateChanges = 0;
		AnimApplies = 0;
		IkEvaluations = 0;
		IkSkipped = 0;
		IkByLodNear = 0;
		IkByLodNormal = 0;
		IkByLodFar = 0;
		IkByLodVeryFar = 0;
		PresentationDirtyEvents = 0;
		PresentationCoalesced = 0;
		PresentationSchedulerRegistered = 0;
		PresentationSchedulerUnregistered = 0;
		PresentationSchedulerTicks = 0;
		PresentationSchedulerExecuted = 0;
		HudLateUpdateCalls = 0;
		HudDirtyEvents = 0;
		HudRefreshes = 0;
		HudCoalesced = 0;
		HudSkippedUnchanged = 0;
		HudUiWrites = 0;
		HudWorldMarkerUpdates = 0;
		HudCanvasRebuilds = 0;
		HudTextWrites = 0;
		HudIconWrites = 0;
		HudActiveElements = 0;
		UnitLodEvaluations = 0;
		UnitLodChanges = 0;
		UnitLodCoalesced = 0;
		UnitLodByCritical = 0;
		UnitLodByHigh = 0;
		UnitLodByNormal = 0;
		UnitLodByLowFar = 0;
		UnitLodOverrides = 0;
		UnitLodThrashSuppressed = 0;
	}

	public static void AppendRates(StringBuilder _sb, float _windowSec)
	{
		if (_sb == null)
			return;
		float s = _windowSec > 0.001f ? _windowSec : 1f;
		_sb.AppendLine("visionScans=" + VisionScans);
		_sb.AppendLine("visionScansPerSec=" + (VisionScans / s).ToString("F1"));
		_sb.AppendLine("detectionTicks=" + DetectionTicks);
		_sb.AppendLine("detectionTicksPerSec=" + (DetectionTicks / s).ToString("F1"));
		_sb.AppendLine("contactsProcessed=" + ContactsProcessed);
		_sb.AppendLine("contactsPerSec=" + (ContactsProcessed / s).ToString("F1"));
		_sb.AppendLine("targetSelects=" + TargetSelects);
		_sb.AppendLine("targetSelectsPerSec=" + (TargetSelects / s).ToString("F1"));
		_sb.AppendLine("lofChecks=" + LineOfFireChecks);
		_sb.AppendLine("lofPerSec=" + (LineOfFireChecks / s).ToString("F1"));
		_sb.AppendLine("aiTicks=" + AiTicks);
		_sb.AppendLine("aiTicksPerSec=" + (AiTicks / s).ToString("F1"));
		_sb.AppendLine("aiPerceptionReads=" + AiPerceptionReads);
		_sb.AppendLine("aiPerceptionReadsPerSec=" + (AiPerceptionReads / s).ToString("F1"));
		_sb.AppendLine("aiPerceptionRefreshes=" + AiPerceptionRefreshes);
		_sb.AppendLine("detectionTicksFromAI=" + DetectionTicksFromAI);
		_sb.AppendLine("perceptionMutationsFromAI=" + PerceptionMutationsFromAI);
		_sb.AppendLine("aiImmediateThreatTicks=" + AiImmediateThreatTicks);
		_sb.AppendLine("aiImmediateThreatEvents=" + AiImmediateThreatEvents);
		_sb.AppendLine("aiEmergencyDirty=" + AiEmergencyDirty);
		_sb.AppendLine("aiEmergencyEvaluations=" + AiEmergencyEvaluations);
		_sb.AppendLine("aiSchedulerTicks=" + AiSchedulerTicks);
		_sb.AppendLine("aiSchedulerRegistered=" + AiSchedulerRegistered);
		_sb.AppendLine("aiSchedulerDue=" + AiSchedulerDue);
		_sb.AppendLine("aiSchedulerEmergency=" + AiSchedulerEmergency);
		_sb.AppendLine("aiScheduledEvaluations=" + AiScheduledEvaluations);
		_sb.AppendLine("aiResolveActionCalls=" + AiResolveActionCalls);
		_sb.AppendLine("aiDirtyEvents=" + AiDirtyEvents);
		_sb.AppendLine("aiCoalescedEvaluations=" + AiCoalescedEvaluations);
		_sb.AppendLine("aiCoalescedDirtyEvents=" + AiCoalescedDirtyEvents);
		_sb.AppendLine("aiImmediateEventEvaluations=" + AiImmediateEventEvaluations);
		_sb.AppendLine("aiDuplicateEvaluationSuppressed=" + AiDuplicateEvaluationSuppressed);
		_sb.AppendLine("aiHandlerTicks=" + AiHandlerTicks);
		_sb.AppendLine("aiHandlerScheduled=" + AiHandlerScheduled);
		_sb.AppendLine("aiHandlerEventDriven=" + AiHandlerEventDriven);
		_sb.AppendLine("aiHandlerSkippedIdle=" + AiHandlerSkippedIdle);
		_sb.AppendLine("aiHandlerDuplicateSuppressed=" + AiHandlerDuplicateSuppressed);
		_sb.AppendLine("aiCommandIssued=" + AiCommandIssued);
		_sb.AppendLine("aiCombatIntentIssued=" + AiCombatIntentIssued);
		_sb.AppendLine("aiDirectNavExecutions=" + AiDirectNavExecutions);
		_sb.AppendLine("aiDirectWeaponExecutions=" + AiDirectWeaponExecutions);
		_sb.AppendLine("aiPerceptionMutations=" + AiPerceptionMutations);
		_sb.AppendLine("aiSchedulerUnregistered=" + AiSchedulerUnregistered);
		_sb.AppendLine("aiSchedulerSkippedInactive=" + AiSchedulerSkippedInactive);
		_sb.AppendLine("aiSchedulerLodDeferred=" + AiSchedulerLodDeferred);
		_sb.AppendLine("aiSchedulerDuplicateRegistrationsSuppressed=" + AiSchedulerDuplicateRegistrationsSuppressed);
		_sb.AppendLine("detectionSchedulerRegistered=" + DetectionSchedulerRegistered);
		_sb.AppendLine("detectionSchedulerUnregistered=" + DetectionSchedulerUnregistered);
		_sb.AppendLine("detectionSchedulerTicks=" + DetectionSchedulerTicks);
		_sb.AppendLine("detectionSchedulerExecuted=" + DetectionSchedulerExecuted);
		_sb.AppendLine("detectionSchedulerSkipped=" + DetectionSchedulerSkipped);
		_sb.AppendLine("weaponSchedulerRegistered=" + WeaponSchedulerRegistered);
		_sb.AppendLine("weaponSchedulerUnregistered=" + WeaponSchedulerUnregistered);
		_sb.AppendLine("weaponSchedulerTicks=" + WeaponSchedulerTicks);
		_sb.AppendLine("weaponSchedulerExecuted=" + WeaponSchedulerExecuted);
		_sb.AppendLine("weaponSchedulerSkipped=" + WeaponSchedulerSkipped);
		_sb.AppendLine("rtsSchedulerRegistered=" + RtsSchedulerRegistered);
		_sb.AppendLine("rtsSchedulerUnregistered=" + RtsSchedulerUnregistered);
		_sb.AppendLine("rtsSchedulerTicks=" + RtsSchedulerTicks);
		_sb.AppendLine("rtsSchedulerExecuted=" + RtsSchedulerExecuted);
		_sb.AppendLine("rtsSchedulerSkipped=" + RtsSchedulerSkipped);
		_sb.AppendLine("rtsSchedulerPresentationExecuted=" + RtsSchedulerPresentationExecuted);
		_sb.AppendLine("threatSchedulerRegistered=" + ThreatSchedulerRegistered);
		_sb.AppendLine("threatSchedulerUnregistered=" + ThreatSchedulerUnregistered);
		_sb.AppendLine("threatSchedulerTicks=" + ThreatSchedulerTicks);
		_sb.AppendLine("threatSchedulerExecuted=" + ThreatSchedulerExecuted);
		_sb.AppendLine("threatSchedulerSkipped=" + ThreatSchedulerSkipped);
		_sb.AppendLine("routeEvals=" + RouteEvals);
		_sb.AppendLine("routeEvalsPerSec=" + (RouteEvals / s).ToString("F1"));
		_sb.AppendLine("exposureEvals=" + ExposureEvals);
		_sb.AppendLine("coverQueries=" + CoverQueries);
		_sb.AppendLine("ikLateUpdates=" + IkLateUpdates);
		_sb.AppendLine("ikLatePerSec=" + (IkLateUpdates / s).ToString("F1"));
		_sb.AppendLine("rtsMemberUpdates=" + RtsMemberUpdates);
		_sb.AppendLine("rtsMemberPerSec=" + (RtsMemberUpdates / s).ToString("F1"));
		_sb.AppendLine("rtsRouteEvaluations=" + RtsRouteEvaluations);
		_sb.AppendLine("rtsRouteEvaluationsPerSec=" + (RtsRouteEvaluations / s).ToString("F1"));
		_sb.AppendLine("rtsWaypointTicks=" + RtsWaypointTicks);
		_sb.AppendLine("rtsWaypointTicksPerSec=" + (RtsWaypointTicks / s).ToString("F1"));
		_sb.AppendLine("rtsRouteChanges=" + RtsRouteChanges);
		_sb.AppendLine("rtsWaypointChanges=" + RtsWaypointChanges);
		_sb.AppendLine("rtsPresentationUpdates=" + RtsPresentationUpdates);
		_sb.AppendLine("rtsPresentationUpdatesPerSec=" + (RtsPresentationUpdates / s).ToString("F1"));
		_sb.AppendLine("onGuiCalls=" + OnGuiCalls);
		_sb.AppendLine("combatHudLate=" + CombatHudLateUpdates);
		_sb.AppendLine("visionFramesApplied=" + VisionFramesApplied);
		_sb.AppendLine("visionFramesAppliedPerSec=" + (VisionFramesApplied / s).ToString("F1"));
		_sb.AppendLine("perceptionChanged=" + PerceptionChanged);
		_sb.AppendLine("perceptionChangedPerSec=" + (PerceptionChanged / s).ToString("F1"));
		_sb.AppendLine("contactsChanged=" + ContactsChanged);
		_sb.AppendLine("contactsChangedPerSec=" + (ContactsChanged / s).ToString("F1"));
		_sb.AppendLine("allyReports=" + AllyReports);
		_sb.AppendLine("allyReportsPerSec=" + (AllyReports / s).ToString("F1"));
		_sb.AppendLine("allyReportDeliveries=" + AllyReportDeliveries);
		_sb.AppendLine("allyReportDeliveriesPerSec=" + (AllyReportDeliveries / s).ToString("F1"));
		_sb.AppendLine("allyReportSkippedRedundant=" + AllyReportSkippedRedundant);
		_sb.AppendLine("allyReportBudgetSkipped=" + AllyReportBudgetSkipped);
		_sb.AppendLine("visionSmoothForwardCalls=" + VisionSmoothForwardCalls);
		_sb.AppendLine("visionSmoothForwardCallsPerSec=" + (VisionSmoothForwardCalls / s).ToString("F1"));
		_sb.AppendLine("visionRefreshProfileCalls=" + VisionRefreshProfileCalls);
		_sb.AppendLine("visionRefreshProfileCallsPerSec=" + (VisionRefreshProfileCalls / s).ToString("F1"));
		_sb.AppendLine("visionFrameApplyCalls=" + VisionFrameApplyCalls);
		_sb.AppendLine("visionFrameApplyCallsPerSec=" + (VisionFrameApplyCalls / s).ToString("F1"));
		_sb.AppendLine("visionFrameApplySkipped=" + VisionFrameApplySkipped);
		_sb.AppendLine("visionFrameApplySkippedPerSec=" + (VisionFrameApplySkipped / s).ToString("F1"));
		_sb.AppendLine("visionFrameApplyForced=" + VisionFrameApplyForced);
		_sb.AppendLine("visionFrameApplyForcedPerSec=" + (VisionFrameApplyForced / s).ToString("F1"));
		_sb.AppendLine("visionScansCheap=" + VisionScansCheap);
		_sb.AppendLine("visionScansRangeFov=" + VisionScansRangeFov);
		_sb.AppendLine("visionScansDetail=" + VisionScansDetail);
		_sb.AppendLine("visionScansFar=" + VisionScansFar);
		_sb.AppendLine("visionScansNormal=" + VisionScansNormal);
		_sb.AppendLine("visionScansCombat=" + VisionScansCombat);
		_sb.AppendLine("visionScansCritical=" + VisionScansCritical);
		_sb.AppendLine("visionImmediateScans=" + VisionImmediateScans);
		_sb.AppendLine("visionDeferredByBudget=" + VisionDeferredByBudget);
		_sb.AppendLine("visionCandidatesBefore=" + VisionCandidatesBefore);
		_sb.AppendLine("visionCandidatesAfter=" + VisionCandidatesAfter);
		_sb.AppendLine("visionLosChecks=" + VisionLosChecks);
		_sb.AppendLine("visionLosCacheHits=" + VisionLosCacheHits);
		_sb.AppendLine("visionWakeEvents=" + VisionWakeEvents);
		_sb.AppendLine("visionWakeEventsSuppressed=" + VisionWakeEventsSuppressed);
		_sb.AppendLine("visionSchedulerRegistered=" + VisionSchedulerRegistered);
		_sb.AppendLine("visionSchedulerExecuted=" + VisionSchedulerExecuted);
		_sb.AppendLine("visionSchedulerSkipped=" + VisionSchedulerSkipped);
		_sb.AppendLine("visionSchedulerSkippedNormal=" + VisionSchedulerSkippedNormal);
		_sb.AppendLine("visionSchedulerSkippedCombat=" + VisionSchedulerSkippedCombat);
		_sb.AppendLine("visionSchedulerEmergency=" + VisionSchedulerEmergency);
		_sb.AppendLine("navClickToMoveUpdates=" + NavClickToMoveUpdates);
		_sb.AppendLine("navClickToMoveUpdatesPerSec=" + (NavClickToMoveUpdates / s).ToString("F1"));
		_sb.AppendLine("navClickToMoveEarlyReturns=" + NavClickToMoveEarlyReturns);
		_sb.AppendLine("navClickToMoveEarlyReturnsPerSec=" + (NavClickToMoveEarlyReturns / s).ToString("F1"));
		_sb.AppendLine("navDriverUpdates=" + NavDriverUpdates);
		_sb.AppendLine("navDriverUpdatesPerSec=" + (NavDriverUpdates / s).ToString("F1"));
		_sb.AppendLine("navPathQueries=" + NavPathQueries);
		_sb.AppendLine("navPathQueriesPerSec=" + (NavPathQueries / s).ToString("F1"));
		_sb.AppendLine("navSetDestination=" + NavSetDestination);
		_sb.AppendLine("navSetDestinationPerSec=" + (NavSetDestination / s).ToString("F1"));
		_sb.AppendLine("navResetPath=" + NavResetPath);
		_sb.AppendLine("navResetPathPerSec=" + (NavResetPath / s).ToString("F1"));
		_sb.AppendLine("navFacingUpdates=" + NavFacingUpdates);
		_sb.AppendLine("navFacingUpdatesPerSec=" + (NavFacingUpdates / s).ToString("F1"));
		_sb.AppendLine("navAnimatorPushes=" + NavAnimatorPushes);
		_sb.AppendLine("navAnimatorPushesPerSec=" + (NavAnimatorPushes / s).ToString("F1"));
		_sb.AppendLine("navEarlyArrival=" + NavEarlyArrival);
		_sb.AppendLine("navEarlyArrivalPerSec=" + (NavEarlyArrival / s).ToString("F1"));
		_sb.AppendLine("navFacingEvaluations=" + NavFacingEvaluations);
		_sb.AppendLine("navFacingEvaluationsPerSec=" + (NavFacingEvaluations / s).ToString("F1"));
		_sb.AppendLine("navFacingSkips=" + NavFacingSkips);
		_sb.AppendLine("navFacingSkipsPerSec=" + (NavFacingSkips / s).ToString("F1"));
		_sb.AppendLine("navFacingApplies=" + NavFacingApplies);
		_sb.AppendLine("navFacingAppliesPerSec=" + (NavFacingApplies / s).ToString("F1"));
		_sb.AppendLine("navFacingForced=" + NavFacingForced);
		_sb.AppendLine("navFacingForcedPerSec=" + (NavFacingForced / s).ToString("F1"));
		_sb.AppendLine("navFacingEarlySkips=" + NavFacingEarlySkips);
		_sb.AppendLine("facingCandidateChecks=" + FacingCandidateChecks);
		_sb.AppendLine("facingArbitrations=" + FacingArbitrations);
		_sb.AppendLine("facingErrorEstimates=" + FacingErrorEstimates);
		_sb.AppendLine("facingFingerprints=" + FacingFingerprints);
		_sb.AppendLine("facingGatePassed=" + FacingGatePassed);
		_sb.AppendLine("facingApplyCalls=" + FacingApplyCalls);
		_sb.AppendLine("facingRotationWrites=" + FacingRotationWrites);
		_sb.AppendLine("facingWriteSkips=" + FacingWriteSkips);
		_sb.AppendLine("facingSkippedNoDirection=" + FacingSkippedNoDirection);
		_sb.AppendLine("facingSkippedDeadzone=" + FacingSkippedDeadzone);
		_sb.AppendLine("facingComponentSearches=" + FacingComponentSearches);
		_sb.AppendLine("facingCompositionRefreshes=" + FacingCompositionRefreshes);
		_sb.AppendLine("facingContextBuilds=" + FacingContextBuilds);
		_sb.AppendLine("facingTargetAimReads=" + FacingTargetAimReads);
		_sb.AppendLine("navAgentSnapshots=" + NavAgentSnapshots);
		_sb.AppendLine("facingCombatTargetFrames=" + FacingCombatTargetFrames);
		_sb.AppendLine("facingModeTransitions=" + FacingModeTransitions);
		_sb.AppendLine("navAnimatorPushEvaluations=" + NavAnimatorPushEvaluations);
		_sb.AppendLine("navAnimatorPushEvaluationsPerSec=" + (NavAnimatorPushEvaluations / s).ToString("F1"));
		_sb.AppendLine("navAnimatorPushSkips=" + NavAnimatorPushSkips);
		_sb.AppendLine("navAnimatorPushSkipsPerSec=" + (NavAnimatorPushSkips / s).ToString("F1"));
		_sb.AppendLine("navAnimatorPushes=" + NavAnimatorPushes);
		_sb.AppendLine("navAnimatorPushesPerSec=" + (NavAnimatorPushes / s).ToString("F1"));
		_sb.AppendLine("navAnimatorPushForced=" + NavAnimatorPushForced);
		_sb.AppendLine("navAnimatorPushForcedPerSec=" + (NavAnimatorPushForced / s).ToString("F1"));
		_sb.AppendLine("animEvaluations=" + AnimEvaluations);
		_sb.AppendLine("animEarlyOuts=" + AnimEarlyOuts);
		_sb.AppendLine("animStateChanges=" + AnimStateChanges);
		_sb.AppendLine("animApplies=" + AnimApplies);
		_sb.AppendLine("ikEvaluations=" + IkEvaluations);
		_sb.AppendLine("ikSkipped=" + IkSkipped);
		_sb.AppendLine("ikByLodNear=" + IkByLodNear);
		_sb.AppendLine("ikByLodNormal=" + IkByLodNormal);
		_sb.AppendLine("ikByLodFar=" + IkByLodFar);
		_sb.AppendLine("ikByLodVeryFar=" + IkByLodVeryFar);
		_sb.AppendLine("presentationDirtyEvents=" + PresentationDirtyEvents);
		_sb.AppendLine("presentationCoalesced=" + PresentationCoalesced);
		_sb.AppendLine("presentationSchedulerTicks=" + PresentationSchedulerTicks);
		_sb.AppendLine("presentationSchedulerExecuted=" + PresentationSchedulerExecuted);
		_sb.AppendLine("hudLateUpdateCalls=" + HudLateUpdateCalls);
		_sb.AppendLine("hudDirtyEvents=" + HudDirtyEvents);
		_sb.AppendLine("hudRefreshes=" + HudRefreshes);
		_sb.AppendLine("hudCoalesced=" + HudCoalesced);
		_sb.AppendLine("hudSkippedUnchanged=" + HudSkippedUnchanged);
		_sb.AppendLine("hudUiWrites=" + HudUiWrites);
		_sb.AppendLine("hudWorldMarkerUpdates=" + HudWorldMarkerUpdates);
		_sb.AppendLine("hudCanvasRebuilds=" + HudCanvasRebuilds);
		_sb.AppendLine("hudTextWrites=" + HudTextWrites);
		_sb.AppendLine("hudIconWrites=" + HudIconWrites);
		_sb.AppendLine("hudActiveElements=" + HudActiveElements);
		_sb.AppendLine("unitLodEvaluations=" + UnitLodEvaluations);
		_sb.AppendLine("unitLodChanges=" + UnitLodChanges);
		_sb.AppendLine("unitLodCoalesced=" + UnitLodCoalesced);
		_sb.AppendLine("unitLodByCritical=" + UnitLodByCritical);
		_sb.AppendLine("unitLodByHigh=" + UnitLodByHigh);
		_sb.AppendLine("unitLodByNormal=" + UnitLodByNormal);
		_sb.AppendLine("unitLodByLowFar=" + UnitLodByLowFar);
		_sb.AppendLine("unitLodOverrides=" + UnitLodOverrides);
		_sb.AppendLine("unitLodThrashSuppressed=" + UnitLodThrashSuppressed);
		_sb.AppendLine("perceptionThrottleMul=" + PerformanceIsolation.PerceptionThrottleMul);
	}

	public static void NoteAiCommandIssued() => AiCommandIssued++;

	public static void NoteAiCombatIntentIssued() => AiCombatIntentIssued++;

	public static void NoteAiDirectNavExecution() => AiDirectNavExecutions++;

	public static void NoteAiDirectWeaponExecution() => AiDirectWeaponExecutions++;

	public static void NoteAiPerceptionMutation()
	{
		AiPerceptionMutations++;
		PerceptionMutationsFromAI++;
	}

	public static void NoteAiPerceptionRefresh() => AiPerceptionRefreshes++;

	public static void NoteNavSetDestination()
	{
		NavSetDestination++;
	}

	public static void NoteNavResetPath()
	{
		NavResetPath++;
	}

	public static void NoteNavPathQuery()
	{
		NavPathQueries++;
	}

	public static void NoteNavFacingUpdate()
	{
		NavFacingUpdates++;
	}

	public static void NoteNavFacingGateResult(bool _applied, bool _forced)
	{
		NavFacingEvaluations++;
		if (_forced)
			NavFacingForced++;
		if (_applied)
		{
			NavFacingApplies++;
			NoteNavFacingUpdate();
		}
		else
			NavFacingSkips++;
	}

	public static void NoteNavAnimatorPush()
	{
		NavAnimatorPushes++;
	}

	public static void NoteNavAnimatorPushGateResult(bool _pushed, bool _forced)
	{
		NavAnimatorPushEvaluations++;
		if (_forced)
			NavAnimatorPushForced++;
		if (_pushed)
			NoteNavAnimatorPush();
		else
			NavAnimatorPushSkips++;
	}

	public static void NoteNavFacingEarlySkip() => NavFacingEarlySkips++;

	public static void NoteFacingCandidateCheck() => FacingCandidateChecks++;

	public static void NoteFacingArbitration() => FacingArbitrations++;

	public static void NoteFacingErrorEstimate() => FacingErrorEstimates++;

	public static void NoteFacingFingerprint() => FacingFingerprints++;

	public static void NoteFacingGatePassed() => FacingGatePassed++;

	public static void NoteFacingApplyCall() => FacingApplyCalls++;

	public static void NoteFacingRotationWrite() => FacingRotationWrites++;

	public static void NoteFacingWriteSkipped() => FacingWriteSkips++;

	public static void NoteFacingSkippedNoDirection() => FacingSkippedNoDirection++;

	public static void NoteFacingSkippedDeadzone() => FacingSkippedDeadzone++;

	public static void NoteFacingComponentSearch() => FacingComponentSearches++;

	public static void NoteFacingCompositionRefresh() => FacingCompositionRefreshes++;

	public static void NoteFacingContextBuild() => FacingContextBuilds++;

	public static void NoteFacingTargetAimRead() => FacingTargetAimReads++;

	public static void NoteNavAgentSnapshot() => NavAgentSnapshots++;

	public static void NoteFacingCombatTargetFrame() => FacingCombatTargetFrames++;

	public static void NoteFacingModeTransition() => FacingModeTransitions++;

	public static void NoteNavAnimatorEarlySkip() => NavAnimatorEarlySkips++;

	public static void NoteNavEarlyArrival()
	{
		NavEarlyArrival++;
	}
	#endregion
}

/// <summary>
/// ARCH.2.9.6: runtime audit hooks for AI → subsystem ownership violations.
/// </summary>
public static class AICommandOwnershipGuard
{
	// Stage 1.1.#2: StackTrace walk on every nav/fire/perception call is stripped
	// from release players; diagnostics stay in Editor and Development builds.
	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	[System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
	public static void NoteNavIssueFromCallStack()
	{
		if (IsDirectNavBypassFromAiController())
			PerfDiagWork.NoteAiDirectNavExecution();
	}

	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	[System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
	public static void NoteWeaponFireFromCallStack()
	{
		if (StackContains(typeof(UnitAIController)))
			PerfDiagWork.NoteAiDirectWeaponExecution();
	}

	[System.Diagnostics.Conditional("UNITY_EDITOR")]
	[System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
	public static void NotePerceptionRebuildFromCallStack()
	{
		if (StackContains(typeof(UnitAIController)) && !StackContains(typeof(AISituationReader)))
		{
			PerfDiagWork.NoteAiPerceptionMutation();
			PerfDiagWork.NoteAiPerceptionRefresh();
		}
	}

	private static bool IsDirectNavBypassFromAiController()
	{
		if (!StackContains(typeof(UnitAIController)))
			return false;
		if (StackContains(typeof(TacticalNavigationExecutor)))
			return false;
		if (StackContains(typeof(UnitNavMoveCommand)))
			return false;
		if (StackContains(typeof(UnitMoveCommandRecorder)))
			return false;
		return true;
	}

	private static bool StackContains(System.Type _type)
	{
		var trace = new System.Diagnostics.StackTrace(2, false);
		for (int i = 0; i < trace.FrameCount; i++)
		{
			System.Type declaring = trace.GetFrame(i)?.GetMethod()?.DeclaringType;
			if (declaring == _type || (declaring != null && _type.IsAssignableFrom(declaring)))
				return true;
		}

		return false;
	}
}
