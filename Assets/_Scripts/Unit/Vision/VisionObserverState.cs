using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime state for one observer, owned by <see cref="VisionService"/>.
/// Holds scheduling, wake state, probe queue and the per-target <see cref="VisionLink"/> table.
/// </summary>
public sealed class VisionObserverState
{
	#region Constants
	private const int c_RaycastHitBuffer = 16;
	#endregion

	#region Public State
	public readonly UnitVision Facade;
	public readonly VisionLinkTable Links = new VisionLinkTable();
	public readonly VisionProbeQueue ProbeQueue = new VisionProbeQueue();
	public readonly VisibilityChecker VisibilityChecker;
	public readonly List<(Vector3 from, Vector3 to, bool hitTarget)> DebugRays =
		new List<(Vector3, Vector3, bool)>(256);
	public VisionScanTier CurrentScanTierInternal => m_CurrentScanTier;
	public VisionFrequencyBand CurrentFrequencyBandInternal => m_CurrentFrequencyBand;
	#endregion

	#region Private Fields
	private readonly RaycastHit[] m_Hits = new RaycastHit[c_RaycastHitBuffer];
	private readonly List<VisionCandidate> m_CandidateScratch =
		new List<VisionCandidate>(128);
	private readonly List<VisionObservation> m_ObservationScratch = new List<VisionObservation>(32);
	private readonly List<VisionObservation> m_LastEyeObservations = new List<VisionObservation>(32);
	private readonly HashSet<Transform> m_EyeObservedScratch = new HashSet<Transform>();
	private readonly HashSet<Transform> m_ObservedTargetsScratch = new HashSet<Transform>();
	private readonly List<Transform> m_DeltaLostScratch = new List<Transform>(8);
	private readonly List<int> m_ScopeIndexScratch = new List<int>(32);
	private readonly List<UnitVision> m_OpponentScratch = new List<UnitVision>(128);
	private readonly List<ShootingRangeTarget> m_RangeTargetScratch = new List<ShootingRangeTarget>(32);
	private readonly Dictionary<Transform, float> m_DetailDue = new Dictionary<Transform, float>(32);
	private Comparison<int> m_ScopeIndexComparison;
	private Vector3 m_ScopeSortOrigin;
	private Vector3 m_ScopeSortForward;
	private Transform m_ScopeSortSelected;

	private int m_ObserverIdHash;
	private int m_ScanSerial;
	private float m_NextScanTime;
	private float m_NextImmediateRescanAllowedTime;
	private Vector3 m_LastScanForwardXZ;
	private bool m_HasWatchOpponentInCoarseFov;
	private VisionScanTier m_CurrentScanTier = VisionScanTier.RangeFov;
	private VisionScanTier m_LastLoggedScanTier = (VisionScanTier)(-1);
	private VisionFrequencyBand m_CurrentFrequencyBand = VisionFrequencyBand.Normal;
	private bool m_ForceDetailThisScan;
	private bool m_AwaitingDetailGrant;
	private int m_DetailStarveFrames;
	private float m_PendingDetailRequestTime = -1f;
	private VisionFrequencyBand m_PendingDetailBand = VisionFrequencyBand.Normal;
	private bool m_BypassLosCacheThisScan;
	private float m_LastDetailScanTime = -999f;
	private float m_LastMembershipScanTime = -999f;
	private float m_LastEyeScanTime = -999f;
	private bool m_LastHasOpponent;
	private float m_LastNearestOpponentSq = float.MaxValue;
	private Vector3 m_LastMovementWakePosition;
	private float m_LastMovementWakeTime = -999f;
	private float m_CombatWakeUntil;
	private int m_LastHostileContactCount;
	private bool m_HadImmediateThreatWindow;
	#endregion

	#region Facade Accessors
	private VisibilityChecker m_VisibilityChecker => VisibilityChecker;
	private VisionScanStats m_ScanStats => Facade.ScanStats;
	private ResolvedVisionProfile m_CachedProfile => Facade.CachedProfileInternal;
	private ScopeScanController m_ScopeScan => Facade.ScopeScanInternal;
	private UnitTeam m_Team => Facade.TeamComponent;
	private UnitVisionRegistry m_Registry => Facade.RegistryInternal;
	private UnitPerception m_Perception => Facade.PerceptionInternal;
	private float ResolvedMaxRange => Facade.ResolvedMaxRange;
	private Transform SelectedCombatTarget => Facade.SelectedCombatTargetInternal;
	private float FocusedHalfFovDegrees => Facade.FocusedHalfFovDegrees;
	private float PeripheralHalfFovDegrees => Facade.PeripheralHalfFovDegrees;
	private float PeripheralRangeMeters => Facade.PeripheralRangeMeters;
	private float m_CoarseFovPadDegrees => Facade.CoarseFovPadDegreesInternal;
	private float m_CoarseRangePadMeters => Facade.CoarseRangePadMetersInternal;
	private float m_AcquisitionWatchIntervalSeconds => Facade.AcquisitionWatchIntervalSecondsInternal;
	private float m_DiscoverIntervalSeconds => Facade.DiscoverIntervalSecondsInternal;
	private float m_MembershipIntervalSeconds => Facade.MembershipIntervalSecondsInternal;
	private float m_LosCacheTtlSeconds => Facade.LosCacheTtlSecondsInternal;
	private float m_LosCacheMoveEpsilonMeters => Facade.LosCacheMoveEpsilonMetersInternal;
	private float m_ImmediateRescanAngleDegrees => Facade.ImmediateRescanAngleDegreesInternal;

	private DetectionProcessor m_DetectionProcessor
	{
		get => Facade.DetectionProcessorInternal;
		set { }
	}

	private ImmediateThreatSource m_ThreatSource
	{
		get => Facade.ThreatSourceInternal;
		set { }
	}
	#endregion

	#region Construction
	public VisionObserverState(UnitVision _facade)
	{
		Facade = _facade;
		VisibilityChecker = new VisibilityChecker(_facade.transform, m_Hits, DebugRays);
		VisibilityChecker.BindStats(_facade.ScanStats);
		m_ObserverIdHash = _facade.GetEntityId().GetHashCode();
		m_LastMovementWakePosition = _facade.transform.position;
		ScheduleInitialScan();
	}
	#endregion

	#region Service Entry Points
	public void Tick(float _deltaTime)
	{
		Vector3 rawForward = Facade.GetVisionForwardXZRawForUpdateInternal();
		if (Facade.ShouldUpdateSmoothedVisionForwardInternal(rawForward))
		{
			PerfDiagWork.VisionSmoothForwardCalls++;
			using (InfantryProfilerMarkers.VisionSmoothForward.Auto())
			{
				PerfDiagCpu.Begin(PerfDiagBucket.VisionSmoothForward);
				PerfDiagAlloc.Begin(PerfDiagBucket.VisionSmoothForward);
				try
				{
					Facade.UpdateSmoothedVisionForwardInternal(rawForward);
				}
				finally
				{
					PerfDiagAlloc.End();
					PerfDiagCpu.End();
				}
			}
		}

		bool sweepDue;
		using (InfantryProfilerMarkers.VisionScopeScanTick.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionScopeScanTick);
			PerfDiagAlloc.Begin(PerfDiagBucket.VisionScopeScanTick);
			try
			{
				sweepDue = m_ScopeScan != null &&
					m_ScopeScan.Tick(_deltaTime, m_CachedProfile.IsScopeActive, false);
				UpdateScopeTrackGeometry();
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}

		if (PerformanceIsolation.SkipVisionScans)
			return;

		TickVisionWakeEvents();

		using (InfantryProfilerMarkers.VisionScheduleDecision.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionScheduleDecision);
			PerfDiagAlloc.Begin(PerfDiagBucket.VisionScheduleDecision);
			try
			{
				bool due = Time.time >= m_NextScanTime;
				bool aimMotion = false;
				if (!due)
					aimMotion = ShouldImmediateRescanForAimMotion();
				bool forced = m_ForceDetailThisScan;
				bool fullScan = due || aimMotion || forced;
				if (fullScan)
				{
					if (forced)
						m_BypassLosCacheThisScan = true;
					RunScheduledScan(forced || aimMotion);
					return;
				}

				if (sweepDue && m_CachedProfile.IsScopeActive)
					RunScopeSweepScan();
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	public void TickLate()
	{
		CompleteGrantedDetailIfNeeded();
	}

	public void RequestImmediateScan()
	{
		if (!Facade.isActiveAndEnabled)
			return;
		if (m_Team == null)
			return;
		if (m_Registry == null)
			return;

		m_ForceSmoothForwardUpdateRequest();
		m_ForceDetailThisScan = true;
		m_BypassLosCacheThisScan = true;
		if (m_Perception != null)
			m_Perception.ForceNextVisionFrameApply();
		RunScheduledScan(true);
	}

	public void DeferNextScan()
	{
		if (!Facade.isActiveAndEnabled)
			return;
		ScheduleNextScan(0f);
	}

	public void NotifyProfileChanged()
	{
		m_ForceDetailThisScan = true;
		SyncVisibilityChecker();
	}

	public void ClearLinks()
	{
		int count = Links.Count;
		Links.Clear();
		if (count > 0)
		{
			VisionServiceTelemetry.LinksRemoved += count;
			VisionServiceTelemetry.ActiveLinks = Mathf.Max(0, VisionServiceTelemetry.ActiveLinks - count);
		}
	}

	public void InvalidateAllLinks(VisionLinkDirtyReason _reason)
	{
		if (Links.InvalidateAll() > 0)
			VisionServiceTelemetry.RecordDirty(_reason);
	}

	public void InvalidateLinksTo(Transform _target, VisionLinkDirtyReason _reason)
	{
		if (Links.InvalidateTarget(_target) > 0)
			VisionServiceTelemetry.RecordDirty(_reason);
	}

	private void m_ForceSmoothForwardUpdateRequest()
	{
		Facade.ForceSmoothForwardUpdateForService();
	}

	public void SyncChecker()
	{
		SyncVisibilityChecker();
	}

	private void SyncVisibilityChecker()
	{
		Facade.ConfigureCheckerForService(VisibilityChecker);
	}

	private bool ShouldImmediateRescanForAimMotion()
	{
		if (m_ImmediateRescanAngleDegrees <= 0f)
			return false;
		if (Time.time < m_NextImmediateRescanAllowedTime)
			return false;

		Vector3 forward = GetVisionForwardXZForGameplay();
		if (forward.sqrMagnitude < 1e-6f || m_LastScanForwardXZ.sqrMagnitude < 1e-6f)
			return false;

		if (Vector3.Angle(m_LastScanForwardXZ, forward) < m_ImmediateRescanAngleDegrees)
			return false;

		m_NextImmediateRescanAllowedTime = Time.time + ResolveScanIntervalMinSeconds();
		return true;
	}

	private Vector3 GetVisionForwardXZForGameplay()
	{
		return Facade.GetVisionForwardXZForGameplayInternal();
	}

	private Vector3 GetVisionConeOriginWorld()
	{
		return Facade.GetVisionConeOriginWorldInternal();
	}

	private float ResolveHalfFovDegreesForScan()
	{
		return Facade.ResolveHalfFovDegreesForScan();
	}

	private void RefreshResolvedProfile()
	{
		Facade.RefreshResolvedProfileInternal();
	}
	#endregion

	#region Vision Pipeline
	private void ScheduleNextScan(float _delayOffset)
	{
		ScheduleNextScan(_delayOffset, m_CurrentScanTier);
	}

	private void ScheduleNextScan(float _delayOffset, VisionScanTier _tier)
	{
		float min = ResolveScanIntervalMinSeconds();
		float max = ResolveScanIntervalMaxSeconds();
		float scale = VisionLodMath.IntervalScale(_tier);
		if (m_CurrentFrequencyBand == VisionFrequencyBand.Normal)
			scale *= VisionFrequencyPolicy.DefaultNormalDetailIntervalScale;
		int idHash = m_ObserverIdHash;
		m_NextScanTime = Time.time + _delayOffset
			+ UnityEngine.Random.Range(min, max) * scale * PerformanceIsolation.PerceptionThrottleMul
			+ PerceptionWorkStagger.FrameJitterSeconds(idHash);
	}

	/// <summary>
	/// П1: desync the spawn / domain-reload herd — the first scan is spread
	/// over a full interval by stable per-unit phase instead of firing at
	/// once for all 40 observers.
	/// </summary>
	private void ScheduleInitialScan()
	{
		float max = ResolveScanIntervalMaxSeconds();
		m_NextScanTime = Time.time
			+ PerceptionWorkStagger.Phase01(m_ObserverIdHash) * Mathf.Max(0.05f, max);
		m_ForceDetailThisScan = false;
	}

	private void ScheduleDeniedDetailRetry()
	{
		m_NextScanTime = Time.time + PerceptionWorkStagger.NextIntervalSeconds(m_ObserverIdHash);
		m_ForceDetailThisScan = false;
	}

	private float ResolveScanIntervalMinSeconds()
	{
		return Facade.ResolveScanIntervalMinSecondsInternal();
	}

	private float ResolveScanIntervalMaxSeconds()
	{
		return Facade.ResolveScanIntervalMaxSecondsInternal();
	}

	#region Detection Pipeline (candidates → geometry → LOS → observation → perception)
	private void RunScheduledScan(bool _immediate)
	{
		using (InfantryProfilerMarkers.VisionScan.Auto())
		{
			PerfDiagCpu.Begin(PerfDiagBucket.ScheduledScan);
			PerfDiagAlloc.Begin(PerfDiagBucket.ScheduledScan);
			try
			{
				RunScheduledScanUnguarded(_immediate);
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	private void RunScheduledScanUnguarded(bool _immediate)
	{
		m_ScanStats.BeginFrame(Time.frameCount);
		float started = Time.realtimeSinceStartup;
		m_CurrentScanTier = ResolveObserverTier(_immediate);

		if (UnitActionLog.Enabled && m_CurrentScanTier != m_LastLoggedScanTier)
		{
			m_LastLoggedScanTier = m_CurrentScanTier;
			UnitActionLog.Write(Facade, UnitActionLog.Scan, "tier=" + m_CurrentScanTier + " immediate=" + (_immediate ? "1" : "0"));
		}

		if (m_CurrentScanTier == VisionScanTier.Idle && !_immediate)
		{
			ScheduleNextScan(0f, VisionScanTier.Idle);
			m_ForceDetailThisScan = false;
			return;
		}

		if (m_CurrentScanTier == VisionScanTier.Cheap && !_immediate)
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		// П1: Far band never earns detail slots (cap 0) — coarse passes and
		// slot requests are pure overhead. Membership only: identical
		// observations (denied detail applies no frame), far less work.
		// Queued m_DetailDue entries are kept for catch-up on re-relevance.
		if (m_CurrentFrequencyBand == VisionFrequencyBand.Far && !_immediate)
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_AwaitingDetailGrant = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		if (m_CurrentScanTier == VisionScanTier.RangeFov && !_immediate)
		{
			bool addedNewCoarseCandidate = RunRangeFovPass();
			ScheduleRangeFovFollowUp(addedNewCoarseCandidate);
			m_ForceDetailThisScan = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		// Perf §9.2/№1: neutrals run Cheap even when an immediate scan is
		// requested (turn/aim kick) — no detail slot, no emergency bypass.
		if (IsNeutralObserver())
		{
			RunCheapMembershipPass();
			ScheduleNextScan(0f, VisionScanTier.Cheap);
			m_ForceDetailThisScan = false;
			m_AwaitingDetailGrant = false;
			m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - started) * 1000f);
			RecordScanTelemetry(_immediate, false);
			return;
		}

		if (_immediate)
		{
			m_AwaitingDetailGrant = false;
			if (!VisionScanScheduler.TryAcquireDetailSlot(true))
			{
				ScheduleDeniedDetailRetry();
				RecordScanTelemetry(true, true);
				if (UnitActionLog.Enabled)
					UnitActionLog.Write(Facade, UnitActionLog.Scan, "skip=DetailSlot notALoss=1");
				return;
			}

			ExecuteDetailScan(started, true);
			return;
		}

		if (m_PendingDetailRequestTime < 0f)
		{
			m_PendingDetailRequestTime = Time.time;
			m_PendingDetailBand = m_CurrentFrequencyBand;
		}
		else if (m_CurrentFrequencyBand > m_PendingDetailBand)
		{
			m_PendingDetailBand = m_CurrentFrequencyBand;
		}

		VisionScanScheduler.RequestDetailSlot(
			m_ObserverIdHash,
			ComputeDetailPriorityScore(),
			m_CurrentFrequencyBand);
		m_AwaitingDetailGrant = true;
		m_ForceDetailThisScan = false;
	}

	private void CompleteGrantedDetailIfNeeded()
	{
		VisionScanScheduler.FlushPendingDetailIfNeeded();
		if (!m_AwaitingDetailGrant)
			return;

		m_AwaitingDetailGrant = false;
		if (!VisionScanScheduler.WasGranted(m_ObserverIdHash))
		{
			m_DetailStarveFrames++;
			NoteDetailWait(false);
			ScheduleDeniedDetailRetry();
			RecordScanTelemetry(false, true);
			if (UnitActionLog.Enabled)
				UnitActionLog.Write(Facade, UnitActionLog.Scan, "skip=DetailSlot notALoss=1");
			return;
		}

		NoteDetailWait(true);
		m_DetailStarveFrames = 0;
		m_ScanStats.BeginFrame(Time.frameCount);
		ExecuteDetailScan(Time.realtimeSinceStartup, false);
	}

	private void NoteDetailWait(bool _granted)
	{
		if (m_PendingDetailRequestTime < 0f)
			return;

		float wait = Mathf.Max(0f, Time.time - m_PendingDetailRequestTime);
		if (m_PendingDetailBand == VisionFrequencyBand.Normal)
		{
			m_ScanStats.NormalDetailWaitSeconds = wait;
			if (wait > m_ScanStats.NormalDetailMaxWaitSeconds)
				m_ScanStats.NormalDetailMaxWaitSeconds = wait;
		}

		if (_granted)
			m_PendingDetailRequestTime = -1f;
	}

	private void ExecuteDetailScan(float _started, bool _immediate)
	{
		m_ForceDetailThisScan = false;
		RunVisionScan();
		m_LastDetailScanTime = Time.time;
		m_BypassLosCacheThisScan = false;
		ScheduleNextScan(0f, VisionScanTier.Detail);
		m_ScanStats.AddFrameMilliseconds((Time.realtimeSinceStartup - _started) * 1000f);
		RecordScanTelemetry(_immediate, false);
	}

	private float ComputeDetailPriorityScore()
	{
		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 forward = GetVisionForwardXZForGameplay();
		Transform selected = SelectedCombatTarget;
		float bestMul = AttentionMath.MultiplierMin;

		if (selected != null)
		{
			bestMul = AttentionMath.EvaluateMultiplier(
				Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, selected.position - origin)));
		}

		foreach (KeyValuePair<Transform, float> pair in m_DetailDue)
		{
			if (pair.Key == null)
				continue;
			float mul = AttentionMath.EvaluateMultiplier(
				Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, pair.Key.position - origin)));
			if (mul > bestMul)
				bestMul = mul;
		}

		bool recentlyLostForward = false;
		if (m_DetectionProcessor != null)
		{
			foreach (KeyValuePair<Transform, PerceivedContact> pair in m_DetectionProcessor.Contacts)
			{
				PerceivedContact contact = pair.Value;
				if (contact == null || contact.ObservationState != ObservationState.RecentlyLost)
					continue;
				Vector3 point = contact.LastObservation.HasAimPoint
					? contact.LastObservation.AimPoint
					: contact.LastObservation.Position;
				float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(forward, point - origin));
				if (ang > 20f)
					continue;
				recentlyLostForward = true;
				float mul = AttentionMath.EvaluateMultiplier(ang);
				if (mul > bestMul)
					bestMul = mul;
			}
		}

		float score = VisionDetailPriorityMath.Score(
			bestMul,
			selected != null,
			recentlyLostForward,
			false,
			m_DetailStarveFrames);

		if (m_LastHasOpponent)
		{
			float range = Mathf.Max(1f, ResolvedMaxRange);
			float rangeSq = range * range;
			float closeness01 = 1f - Mathf.Clamp01(
				m_LastNearestOpponentSq / rangeSq);
			score += 2f * closeness01;
		}

		return score;
	}

	private bool IsNeutralObserver()
	{
		return m_Team != null && m_Team.Team == UnitTeamId.Neutral;
	}

	private VisionScanTier ResolveObserverTier(bool _immediate)
	{
		// Perf §9.2/№1: neutrals never fight and their AI is off — no combat
		// consumers of their perception. Membership only, never detail LOS.
		// Live team read: a unit switching away from Neutral restores full scans.
		if (IsNeutralObserver())
			return VisionScanTier.Cheap;

		float now = Time.time;
		bool queuedDue = false;
		foreach (KeyValuePair<Transform, float> pair in m_DetailDue)
		{
			if (pair.Key != null && pair.Value <= now)
			{
				queuedDue = true;
				break;
			}
		}

		bool acquiring = m_DetectionProcessor != null && m_DetectionProcessor.HasAcquiringObservedContact;
		bool detailRequired = queuedDue || acquiring;

		m_CurrentFrequencyBand = ResolveFrequencyBand(_immediate, detailRequired);

		VisionLodObserverContext ctx = new VisionLodObserverContext
		{
			ImmediateScan = _immediate,
			HasSelectedTarget = SelectedCombatTarget != null,
			HasRecentlyLostContact = m_DetectionProcessor != null && m_DetectionProcessor.HasRecentlyLostContact,
			HasQueuedDetailDue = detailRequired,
			HasOpponentInPerceptionRange = ShouldUseWatchSchedule(),
			SecondsSinceLastDetailScan = now - m_LastDetailScanTime,
			SecondsSinceLastMembershipScan = now - m_LastMembershipScanTime,
			DiscoverIntervalSeconds = m_DiscoverIntervalSeconds,
			MembershipIntervalSeconds = m_MembershipIntervalSeconds
		};
		VisionFrequencyPolicy.ApplyBandToLodContext(m_CurrentFrequencyBand, ref ctx);
		return VisionLodMath.ResolveObserverTier(ctx);
	}

	private VisionFrequencyBand ResolveFrequencyBand(bool _immediate, bool _queuedDue)
	{
		VisionFrequencyBand domain = VisionFrequencyPolicy.ResolveBand(BuildFrequencyContext(_immediate, _queuedDue));
		UnitPerformanceLOD perfLod = UnitPerformanceLOD.Ensure(Facade.gameObject);
		if (perfLod == null)
			return domain;
		bool immediate = _immediate ||
		                 (m_ThreatSource != null && m_ThreatSource.WindowActive);
		return PerformanceLodVisionAdapter.MergeBandFloor(domain, perfLod.EffectiveImportance, immediate);
	}

	private VisionFrequencyContext BuildFrequencyContext(bool _immediate, bool _queuedDue)
	{
		// Phase 3: nearest opponent comes from the last candidate pass
		// (stale by at most one scan — harmless for band decisions).
		bool hasOpponent = m_LastHasOpponent;
		float nearestSq = m_LastNearestOpponentSq;
		float relevanceSq = VisionFrequencyPolicy.CombatRelevanceRangeSq(
			Mathf.Min(ResolvedMaxRange, VisionFrequencyPolicy.DefaultCombatRelevanceMeters));
		float farSq = VisionFrequencyPolicy.FarThreatRangeSq(
			Mathf.Max(VisionFrequencyPolicy.DefaultFarThreatMeters, ResolvedMaxRange * 0.5f));
		float perceptionRange = Mathf.Max(
			0.5f,
			ResolvedMaxRange + UnitVisionProfile.ObservationEpsilonMeters);
		float perceptionRangeSq = perceptionRange * perceptionRange;

		var ctx = new VisionFrequencyContext
		{
			ImmediateScan = _immediate,
			HasImmediateThreatWindow = m_ThreatSource != null && m_ThreatSource.WindowActive,
			HasSelectedTarget = SelectedCombatTarget != null,
			HasRecentlyLostContact = m_DetectionProcessor != null && m_DetectionProcessor.HasRecentlyLostContact,
			HasQueuedDetailDue = _queuedDue,
			HasObservedHostileContact = HasObservedHostileContact(),
			CombatWakeActive = Time.time < m_CombatWakeUntil,
			HasAnyOpponent = hasOpponent,
			NearestOpponentDistanceSq = hasOpponent ? nearestSq : float.MaxValue,
			CombatRelevanceRangeSq = relevanceSq,
			FarThreatRangeSq = farSq,
			PerceptionRangeSq = perceptionRangeSq
		};
		return ctx;
	}

	private bool HasObservedHostileContact()
	{
		return m_DetectionProcessor != null && m_DetectionProcessor.HasObservedHostileContact;
	}

	private int CountHostileContacts()
	{
		return m_DetectionProcessor != null ? m_DetectionProcessor.HostileContactCount : 0;
	}

	private void TickVisionWakeEvents()
	{
		float now = Time.time;

		if (m_ThreatSource != null &&
		    VisionWakeFilter.ShouldWakeForImmediateThreat(
			    m_ThreatSource.WindowActive,
			    ref m_HadImmediateThreatWindow))
		{
			VisionPerfRollup.RecordWake(true);
			RequestImmediateScan();
			return;
		}

		int hostileCount = CountHostileContacts();
		if (VisionWakeFilter.ShouldWakeForCombatStarted(hostileCount, ref m_LastHostileContactCount))
		{
			VisionPerfRollup.RecordWake(true);
			m_CombatWakeUntil = now + VisionWakeFilter.DefaultCombatWakeSeconds;
			m_NextScanTime = Mathf.Min(m_NextScanTime, now);
			return;
		}

		if (VisionWakeFilter.ShouldWakeForMovement(
			    Facade.transform.position,
			    ref m_LastMovementWakePosition,
			    VisionWakeFilter.DefaultMovementThresholdMeters,
			    VisionWakeFilter.DefaultMovementMinIntervalSeconds,
			    ref m_LastMovementWakeTime,
			    now))
		{
			VisionPerfRollup.RecordWake(true);
			if (m_CurrentFrequencyBand == VisionFrequencyBand.Far)
				m_NextScanTime = Mathf.Min(m_NextScanTime, now);
			return;
		}

	}

	private void RecordScanTelemetry(bool _immediate, bool _deferredByBudget)
	{
		VisionPerfRollup.RecordScanComplete(
			m_CurrentScanTier,
			m_CurrentFrequencyBand,
			_immediate,
			_deferredByBudget,
			m_ScanStats);
	}

	private float CoarseCullDistanceSq()
	{
		float range = ResolvedMaxRange + m_CoarseRangePadMeters;
		return range * range;
	}

	private void EnsureScanHelpers()
	{
		SyncVisibilityChecker();
	}

	private void CollectCulledCandidates(Vector3 _origin)
	{
		EnsureScanHelpers();
		m_CandidateScratch.Clear();
		m_LastHasOpponent = false;
		m_LastNearestOpponentSq = float.MaxValue;

		UnitTeam team = m_Team;
		UnitVisionRegistry registry = m_Registry;
		if (registry == null || team == null)
			return;

		VisionService.QueryAllOpponents(registry, team.Team, m_OpponentScratch);
		for (int i = 0; i < m_OpponentScratch.Count; i++)
		{
			UnitVision other = m_OpponentScratch[i];
			if (other == null || other == Facade || !other.isActiveAndEnabled)
				continue;
			if (!IsEligibleOpponent(other))
				continue;
			float distSq = VisionGeometry.HorizontalDistanceSq(_origin, other.transform.position);
			if (distSq < m_LastNearestOpponentSq)
			{
				m_LastNearestOpponentSq = distSq;
				m_LastHasOpponent = true;
			}
		}

		float maxDistanceSq = CoarseCullDistanceSq();
		float radius = Mathf.Sqrt(Mathf.Max(0f, maxDistanceSq));
		VisionService.QueryOpponentsWithin(registry, team.Team, _origin, radius, m_OpponentScratch);
		for (int i = 0; i < m_OpponentScratch.Count; i++)
		{
			UnitVision other = m_OpponentScratch[i];
			if (other == null || other == Facade || !other.isActiveAndEnabled)
				continue;
			if (!IsEligibleOpponent(other))
				continue;
			float distSq = VisionGeometry.HorizontalDistanceSq(_origin, other.transform.position);
			if (distSq > maxDistanceSq)
				continue;

			UnitBodyHitZone[] zones = other.GetBodyHitZonesArray();
			Collider legacy = null;
			if (zones.Length == 0)
			{
				legacy = other.BodyCollider != null
					? other.BodyCollider
					: other.GetComponentInChildren<Collider>();
				if (legacy == null)
					continue;
			}

			m_CandidateScratch.Add(new VisionCandidate(
				other.transform,
				zones,
				legacy,
				other.BodyVersionInternal));
		}

		ShootingRangeTargetRegistry rangeTargets = Facade.RangeTargetRegistryInternal;
		if (team.Team == UnitTeamId.Player && rangeTargets != null)
		{
			rangeTargets.GetActiveTargets(m_RangeTargetScratch);
			for (int i = 0; i < m_RangeTargetScratch.Count; i++)
			{
				ShootingRangeTarget rangeTarget = m_RangeTargetScratch[i];
				if (rangeTarget == null || !rangeTarget.IsAvailableForTargeting)
					continue;
				if (VisionGeometry.HorizontalDistanceSq(_origin, rangeTarget.transform.position) > maxDistanceSq)
					continue;

				Collider targetCol = rangeTarget.TargetCollider;
				if (targetCol == null)
					continue;

				m_CandidateScratch.Add(new VisionCandidate(
					rangeTarget.transform,
					System.Array.Empty<UnitBodyHitZone>(),
					targetCol));
			}
		}
	}

	private bool IsEligibleOpponent(UnitVision _other)
	{
		UnitConsciousness consciousness = null;
		DamageableTarget damageable = null;
		if (m_Registry != null &&
		    m_Registry.TryGetRefs(_other, out UnitVisionRegistry.VisionUnitRefs cached) &&
		    cached != null)
		{
			consciousness = cached.Consciousness;
			damageable = cached.Damageable;
		}
		else
		{
			_other.TryGetComponent(out consciousness);
			_other.TryGetComponent(out damageable);
		}

		if (consciousness != null && !consciousness.IsTargetable)
			return false;
		if (damageable != null && !damageable.IsAlive)
			return false;
		return true;
	}

	private void RunCheapMembershipPass()
	{
		PerfDiagAlloc.Begin(PerfDiagAlloc.CheapPass);
		try
		{
			m_ScanStats.BeginScan();
		Vector3 origin = GetVisionConeOriginWorld();
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			Transform root = m_CandidateScratch[i].Root;
			if (root == null)
				continue;
			m_ScanStats.AddCandidateDistanceSq(VisionGeometry.HorizontalDistanceSq(origin, root.position));
		}

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
		}
		finally
		{
			PerfDiagAlloc.End();
		}
	}

	private bool ShouldUseWatchSchedule()
	{
		if (!m_LastHasOpponent)
			return false;

		float range = Mathf.Max(0.5f, ResolvedMaxRange + UnitVisionProfile.ObservationEpsilonMeters);
		float rangeSq = range * range;
		return VisionAcquisitionSchedulingPolicy.ShouldUseWatch(
			true,
			m_LastNearestOpponentSq,
			rangeSq,
			m_CurrentFrequencyBand);
	}

	private bool ShouldUseFastWatchSchedule()
	{
		return m_HasWatchOpponentInCoarseFov && ShouldUseWatchSchedule();
	}

	private void ScheduleRangeFovFollowUp(bool _addedNewCoarseCandidate)
	{
		if (VisionAcquisitionSchedulingPolicy.ShouldScheduleImmediateFollowUp(_addedNewCoarseCandidate))
		{
			m_NextScanTime = Time.time;
			return;
		}

		if (ShouldUseFastWatchSchedule())
		{
			m_NextScanTime = Time.time +
				VisionAcquisitionSchedulingPolicy.ResolveWatchDelaySeconds(
					m_AcquisitionWatchIntervalSeconds);
			return;
		}

		ScheduleNextScan(0f, VisionScanTier.RangeFov);
	}

	private bool RunRangeFovPass()
	{
		PerfDiagAlloc.Begin(PerfDiagAlloc.RangeFovPass);
		try
		{
			RefreshResolvedProfile();
			m_ScanStats.BeginScan();
		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 eyeForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(eyeForward, origin)
			: eyeForward;
		float focusedRange = m_CachedProfile.EyeRangeMeters + m_CoarseRangePadMeters;
		float focusedRangeSq = focusedRange * focusedRange;
		float focusedHalf = FocusedHalfFovDegrees + m_CoarseFovPadDegrees;
		float peripheralRange = PeripheralRangeMeters + m_CoarseRangePadMeters;
		float peripheralRangeSq = peripheralRange * peripheralRange;
		float peripheralHalf = PeripheralHalfFovDegrees + m_CoarseFovPadDegrees;
		float scopeRangeSq = (m_CachedProfile.MaxRangeMeters + m_CoarseRangePadMeters) *
			(m_CachedProfile.MaxRangeMeters + m_CoarseRangePadMeters);
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees + 1f;
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);

		float due = Time.time + VisionAcquisitionSchedulingPolicy.NewCandidateDetailDelaySeconds;
		bool addedNewCoarseCandidate = false;
		m_HasWatchOpponentInCoarseFov = false;
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidate candidate = m_CandidateScratch[i];
			if (candidate.Root == null)
				continue;

			m_ScanStats.AddCandidateDistanceSq(
				VisionGeometry.HorizontalDistanceSq(origin, candidate.Root.position));
			TryGetCandidateBounds(candidate, out bool hasBounds, out Bounds bounds);
			bool insideFocused = VisionGeometry.IsWithinCoarseRangeAndFov(
				origin,
				eyeForward,
				candidate.Root.position,
				hasBounds,
				bounds,
				focusedRangeSq,
				focusedHalf,
				out _,
				out bool focusedRangePass,
				out bool focusedFovPass);
			bool insidePeripheral = VisionGeometry.IsWithinCoarseRangeAndFov(
				origin,
				eyeForward,
				candidate.Root.position,
				hasBounds,
				bounds,
				peripheralRangeSq,
				peripheralHalf,
				out _,
				out bool peripheralRangePass,
				out bool peripheralFovPass);
			bool insideEye = insideFocused || insidePeripheral;
			bool rangePass = focusedRangePass || peripheralRangePass;
			bool fovPass = focusedFovPass || peripheralFovPass;
			bool insideScope = false;
			if (m_CachedProfile.IsScopeActive)
			{
				insideScope = VisionGeometry.IsWithinCoarseRangeAndFov(
					origin,
					scopeForward,
					candidate.Root.position,
					hasBounds,
					bounds,
					scopeRangeSq,
					scopeHalf,
					out _,
					out bool scopeRangePass,
					out bool scopeFovPass);
				rangePass = rangePass || scopeRangePass;
				fovPass = fovPass || scopeFovPass;
			}

			if (rangePass)
				m_ScanStats.AddRangePass();
			if (fovPass)
				m_ScanStats.AddFovPass();
			if (!insideEye && !insideScope)
				continue;

			m_HasWatchOpponentInCoarseFov = true;

			if (!m_DetailDue.ContainsKey(candidate.Root))
			{
				m_DetailDue[candidate.Root] = due;
				addedNewCoarseCandidate = true;
			}
		}

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
		return addedNewCoarseCandidate;
		}
		finally
		{
			PerfDiagAlloc.End();
		}
	}

	private void RunVisionScan()
	{
		m_ScanSerial++;
		int pruned = Links.PruneNull();
		if (pruned > 0)
		{
			VisionServiceTelemetry.LinksRemoved += pruned;
			VisionServiceTelemetry.ActiveLinks = Mathf.Max(0, VisionServiceTelemetry.ActiveLinks - pruned);
		}

		EnsureScanHelpers();
		RefreshResolvedProfile();

		m_LastScanForwardXZ = GetVisionForwardXZForGameplay();
		m_VisibilityChecker.ClearDebugRays();

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 eyeForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(eyeForward, origin)
			: eyeForward;
		float eyeRange = m_CachedProfile.EyeRangeMeters;
		float eyeHalf = ResolveHalfFovDegreesForScan();
		float eyeRangeSq = eyeRange * eyeRange;
		float scopeRange = m_CachedProfile.ScopeRangeMeters;
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees;
		float scopeRangeSq = scopeRange * scopeRange;

		m_ScanStats.BeginScan();
		m_ObservationScratch.Clear();
		m_EyeObservedScratch.Clear();
		m_ObservedTargetsScratch.Clear();
		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);

		ProbeQueue.Clear();
		Transform selected = SelectedCombatTarget;
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidate candidate = m_CandidateScratch[i];
			if (candidate.Root == null)
				continue;
			Vector3 toTarget = candidate.Root.position - origin;
			float distanceSq = VisionGeometry.HorizontalDistanceSq(origin, candidate.Root.position);
			float angle = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(eyeForward, toTarget));
			bool isSelected = selected != null && candidate.Root == selected;
			bool isLost = IsRecentlyLost(candidate.Root);
			float nearRange = VisionFrequencyPolicy.DefaultCombatRelevanceMeters;
			bool isNearThreat = !isSelected && !isLost && distanceSq <= nearRange * nearRange;
			VisionProbePriority priority = isSelected
				? VisionProbePriority.SelectedTarget
				: isLost
					? VisionProbePriority.RecentlyLost
					: isNearThreat
						? VisionProbePriority.NearThreat
						: VisionProbePriority.Normal;
			float score = AttentionMath.EvaluateMultiplier(angle);
			int rootId = candidate.Root.GetEntityId().GetHashCode();
			bool added = ProbeQueue.Enqueue(
				m_ObserverIdHash,
				rootId,
				priority,
				score,
				distanceSq,
				angle,
				candidate.Root,
				i);
			if (added)
				VisionServiceTelemetry.ProbesQueued++;
		}

		while (ProbeQueue.TryDequeue(out VisionProbe probe))
		{
			if (probe.Payload < 0 || probe.Payload >= m_CandidateScratch.Count)
				continue;
			VisionCandidate candidate = m_CandidateScratch[probe.Payload];
			if (candidate.Root != null)
			{
				m_ScanStats.AddCandidateDistanceSq(
					VisionGeometry.HorizontalDistanceSq(origin, candidate.Root.position));
				m_DetailDue.Remove(candidate.Root);
			}

			if (!TryBuildObservation(
				    origin,
				    eyeForward,
				    eyeRangeSq,
				    eyeHalf,
				    candidate,
				    VisionObservationSource.Eye,
				    false,
				    out VisionObservation observation))
				continue;

			observation.Source = VisionObservationSource.Eye;
			m_ObservationScratch.Add(observation);
			if (candidate.Root != null)
			{
				m_EyeObservedScratch.Add(candidate.Root);
				m_ObservedTargetsScratch.Add(candidate.Root);
			}
		}

		StoreLastEyeObservations();
		AppendScopeObservations(origin, eyeForward, scopeForward, eyeRange, scopeRangeSq, scopeHalf);

		ApplyScanDelta(true);

		m_LastMembershipScanTime = Time.time;
		m_ScanStats.EndScan();
	}

	private void RunScopeSweepScan()
	{
		if (!m_CachedProfile.IsScopeActive)
			return;

		EnsureScanHelpers();
		RefreshResolvedProfile();
		m_ScanStats.BeginFrame(Time.frameCount);
		m_ScanStats.BeginScan();
		m_ScanStats.AddScopeSweepScan();

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 bodyForward = GetVisionForwardXZForGameplay();
		Vector3 scopeForward = m_ScopeScan != null
			? m_ScopeScan.GetQueryForwardXZ(bodyForward, origin)
			: bodyForward;
		float eyeRange = m_CachedProfile.EyeRangeMeters;
		float scopeHalf = m_CachedProfile.ScopeHalfFovDegrees;
		float scopeRangeSq = m_CachedProfile.ScopeRangeMeters * m_CachedProfile.ScopeRangeMeters;

		CollectCulledCandidates(origin);
		m_ScanStats.AddCandidates(m_CandidateScratch.Count);

		m_ObservationScratch.Clear();
		m_EyeObservedScratch.Clear();
		m_ObservedTargetsScratch.Clear();
		CopyFreshEyeObservations();
		AppendScopeObservations(origin, bodyForward, scopeForward, eyeRange, scopeRangeSq, scopeHalf);

		ApplyScanDelta(false);

		m_ScanStats.EndScan();
		RecordScanTelemetry(false, false);
	}

	private void StoreLastEyeObservations()
	{
		m_LastEyeObservations.Clear();
		m_LastEyeScanTime = Time.time;
		for (int i = 0; i < m_ObservationScratch.Count; i++)
		{
			VisionObservation obs = m_ObservationScratch[i];
			if (obs.Source == VisionObservationSource.Eye && obs.IsVisible && obs.Target != null)
				m_LastEyeObservations.Add(obs);
		}
	}

	private void CopyFreshEyeObservations()
	{
		float now = Time.time;
		bool fresh = now - m_LastEyeScanTime < ScopeScanController.DefaultCoverageFreshSeconds;
		if (!fresh)
			return;

		for (int i = 0; i < m_LastEyeObservations.Count; i++)
		{
			VisionObservation obs = m_LastEyeObservations[i];
			if (obs.Target == null || !obs.IsVisible)
				continue;
			m_ObservationScratch.Add(obs);
			m_EyeObservedScratch.Add(obs.Target);
			m_ObservedTargetsScratch.Add(obs.Target);
		}
	}

	private void AppendScopeObservations(
		Vector3 _origin,
		Vector3 _eyeForward,
		Vector3 _scopeForward,
		float _eyeRange,
		float _scopeRangeSq,
		float _scopeHalf)
	{
		bool scopeContact = false;
		Transform contactTarget = null;
		Vector3 contactWorld = Vector3.zero;
		if (!m_CachedProfile.IsScopeActive)
			return;

		m_ScopeIndexScratch.Clear();
		for (int i = 0; i < m_CandidateScratch.Count; i++)
		{
			VisionCandidate candidate = m_CandidateScratch[i];
			if (candidate.Root == null)
				continue;
			if (m_EyeObservedScratch.Contains(candidate.Root) ||
			    IsInsideEyeEnvelope(_origin, _eyeForward, _eyeRange, candidate.Root))
			{
				m_ScanStats.AddSkippedDuplicate();
				continue;
			}

			m_ScopeIndexScratch.Add(i);
		}

		SortScopeIndices(_origin, _scopeForward);
		int losLeft = VisionServiceBudgetSettings.ScopeLosPerScan;
		for (int s = 0; s < m_ScopeIndexScratch.Count; s++)
		{
			VisionCandidate candidate = m_CandidateScratch[m_ScopeIndexScratch[s]];
			float dist = Mathf.Sqrt(VisionGeometry.HorizontalDistanceSq(_origin, candidate.Root.position));
			bool far = dist > _eyeRange + 0.01f;
			if (losLeft <= 0)
				continue;

			m_ScanStats.AddScopeDetailedQuery();
			int losBefore = m_ScanStats.LastScanLosCheckCount;
			if (!TryBuildObservation(
				    _origin,
				    _scopeForward,
				    _scopeRangeSq,
				    _scopeHalf,
				    candidate,
				    VisionObservationSource.Optic,
				    far,
				    out VisionObservation observation))
			{
				if (m_ScanStats.LastScanLosCheckCount > losBefore)
				{
					m_ScanStats.AddScopeLiveLos();
					losLeft--;
				}

				continue;
			}

			if (m_ScanStats.LastScanLosCheckCount > losBefore)
			{
				m_ScanStats.AddScopeLiveLos();
				losLeft--;
			}
			observation.Source = VisionObservationSource.Optic;
			m_ObservationScratch.Add(observation);
			m_ObservedTargetsScratch.Add(candidate.Root);
			scopeContact = true;
			contactTarget = candidate.Root;
			contactWorld = observation.HasAimPoint ? observation.AimPoint : candidate.Root.position;
		}

		NotifyScopeScanResult(scopeContact, contactTarget, contactWorld);
	}

	private void ApplyScanDelta(bool _resolvePending)
	{
		m_DeltaLostScratch.Clear();
		foreach (KeyValuePair<Transform, VisionLink> pair in Links.Entries)
		{
			VisionLink link = pair.Value;
			Transform target = pair.Key;
			if (link == null)
				continue;

			if (link.Waiting)
			{
				bool stillPending = !_resolvePending ||
				                    (link.LastProbeSerial == m_ScanSerial &&
				                     target != null &&
				                     target.gameObject.activeInHierarchy);
				if (stillPending)
				{
					VisionServiceTelemetry.PendingPreserved++;
					VisionServiceTelemetry.RecordPendingWait(Time.time - link.WaitingSince);
					continue;
				}

				if (target != null && link.HasSentVisible)
					m_DeltaLostScratch.Add(target);
				link.Invalidate();
				link.ClearSentVisible();
				continue;
			}

			if (!link.HasSentVisible)
				continue;

			if (target == null)
			{
				if (link.HasSentVisible)
					m_DeltaLostScratch.Add(null);
				link.ClearSentVisible();
				continue;
			}

			if (m_ObservedTargetsScratch.Contains(target))
				continue;

			m_DeltaLostScratch.Add(target);
			link.ClearSentVisible();
		}

		if (m_Perception != null &&
		    (m_ObservationScratch.Count > 0 || m_DeltaLostScratch.Count > 0))
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionDeltaApply);
			PerfDiagAlloc.Begin(PerfDiagBucket.VisionDeltaApply);
			try
			{
				m_Perception.ApplyVisionDelta(m_ObservationScratch, m_DeltaLostScratch);
			}
			finally
			{
				PerfDiagAlloc.End();
				PerfDiagCpu.End();
			}
		}
	}

	private void NotifyScopeScanResult(bool _hasContact, Transform _target, Vector3 _world)
	{
		if (m_ScopeScan == null)
			return;
		m_ScopeScan.NotifyScopeContact(_hasContact, _target, _world, Time.time);
		m_ScopeScan.MarkScanEmitted();
	}

	private void UpdateScopeTrackGeometry()
	{
		if (m_ScopeScan == null || !m_CachedProfile.IsScopeActive)
			return;
		if (m_ScopeScan.Mode != ScopeScanMode.TrackTarget)
			return;

		Transform locked = m_ScopeScan.LastContactTarget;
		if (locked == null)
		{
			m_ScopeScan.NotifyScopeContact(false, null, Vector3.zero, Time.time);
			return;
		}

		Vector3 origin = GetVisionConeOriginWorld();
		Vector3 query = m_ScopeScan.GetQueryForwardXZ(GetVisionForwardXZForGameplay(), origin);
		Vector3 to = locked.position - origin;
		to.y = 0f;
		float dist = to.magnitude;
		float ang = dist > 0.05f ? Vector3.Angle(query, to) : 999f;
		if (dist > m_CachedProfile.ScopeRangeMeters + 2f ||
		    ang > m_CachedProfile.ScopeHalfFovDegrees + 1f)
		{
			m_ScopeScan.NotifyScopeContact(false, null, Vector3.zero, Time.time);
		}
	}

	/// <summary>
	/// Phase 3: sort keys (angle/selected/lost) are computed once per candidate,
	/// then insertion-sorted with the same comparator — identical order, no delegate
	/// allocation, no repeated Angle/dictionary lookups per comparison.
	/// </summary>
	private bool IsRecentlyLost(Transform _root)
	{
		if (_root == null)
			return false;
		return m_DetectionProcessor != null &&
		       m_DetectionProcessor.TryGetContact(_root, out PerceivedContact contact) &&
		       contact != null &&
		       contact.ObservationState == ObservationState.RecentlyLost;
	}

	private bool IsInsideEyeEnvelope(Vector3 _origin, Vector3 _eyeForward, float _eyeRange, Transform _root)
	{
		if (_root == null)
			return false;
		float dist = Mathf.Sqrt(VisionGeometry.HorizontalDistanceSq(_origin, _root.position));
		if (dist > PeripheralRangeMeters + 0.01f)
			return false;
		float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_eyeForward, _root.position - _origin));
		return ang <= PeripheralHalfFovDegrees + 0.05f;
	}

	private bool TryClassifyEyeAimPoint(
		Vector3 _origin,
		Vector3 _forwardXZ,
		Vector3 _aimPoint,
		out VisionObservationZone _zone,
		out float _distanceSq)
	{
		_distanceSq = VisionGeometry.HorizontalDistanceSq(_origin, _aimPoint);
		float angle = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_forwardXZ, _aimPoint - _origin));

		return VisionZoneMath.TryClassify(
			Mathf.Sqrt(_distanceSq),
			angle,
			m_CachedProfile.EyeRangeMeters,
			FocusedHalfFovDegrees,
			PeripheralRangeMeters,
			PeripheralHalfFovDegrees,
			out _zone);
	}

	private void SortScopeIndices(Vector3 _origin, Vector3 _scopeForward)
	{
		m_ScopeSortOrigin = _origin;
		m_ScopeSortForward = _scopeForward;
		m_ScopeSortSelected = SelectedCombatTarget;
		if (m_ScopeIndexComparison == null)
			m_ScopeIndexComparison = CompareScopeIndexEntries;
		m_ScopeIndexScratch.Sort(m_ScopeIndexComparison);
	}

	private int CompareScopeIndexEntries(int _a, int _b)
	{
		return CompareScopeCandidates(
			m_CandidateScratch[_a],
			m_CandidateScratch[_b],
			m_ScopeSortOrigin,
			m_ScopeSortForward,
			m_ScopeSortSelected);
	}

	private int CompareScopeCandidates(
		VisionCandidate _a,
		VisionCandidate _b,
		Vector3 _origin,
		Vector3 _scopeForward,
		Transform _selected)
	{
		int pa = ScopeCenterPriority(_a, _origin, _scopeForward, _selected);
		int pb = ScopeCenterPriority(_b, _origin, _scopeForward, _selected);
		if (pa != pb)
			return pa.CompareTo(pb);

		float da = _a.Root != null
			? VisionGeometry.HorizontalDistanceSq(_origin, _a.Root.position)
			: float.MaxValue;
		float db = _b.Root != null
			? VisionGeometry.HorizontalDistanceSq(_origin, _b.Root.position)
			: float.MaxValue;
		int distCmp = da.CompareTo(db);
		if (distCmp != 0)
			return distCmp;

		float ea = CachedOrDefaultExposure(_a.Root);
		float eb = CachedOrDefaultExposure(_b.Root);
		int expCmp = eb.CompareTo(ea);
		if (expCmp != 0)
			return expCmp;

		return AffiliationRank(_a.Root).CompareTo(AffiliationRank(_b.Root));
	}

	private int ScopeCenterPriority(
		VisionCandidate _candidate,
		Vector3 _origin,
		Vector3 _scopeForward,
		Transform _selected)
	{
		if (_candidate.Root == null)
			return 1000;

		float ang = Mathf.Abs(VisionGeometry.HorizontalAngleDegrees(
			_scopeForward, _candidate.Root.position - _origin));
		float score = VisionDetailPriorityMath.Score(
			AttentionMath.EvaluateMultiplier(ang),
			_selected != null && _candidate.Root == _selected,
			IsRecentlyLost(_candidate.Root),
			false,
			0);
		return -Mathf.RoundToInt(score * 100f);
	}

	private float CachedOrDefaultExposure(Transform _root)
	{
		if (_root == null)
			return 0.5f;
		return Links.TryPeekExposure(_root, out float exposure01) ? exposure01 : 0.5f;
	}

	private int ObserverVersionForLinks => Facade.ObserverVersionInternal;

	private int AffiliationRank(Transform _root)
	{
		if (_root == null || m_Team == null)
			return 1;
		if (!_root.TryGetComponent(out VisualIdentityEvidence evidence) || evidence == null)
			return 1;

		ObservableAffiliation cue = VisualAffiliationMapping.ToCue(evidence.PrimaryAffiliation, m_Team.Team);
		switch (cue)
		{
			case ObservableAffiliation.Hostile:
				return 0;
			case ObservableAffiliation.Unknown:
				return 1;
			case ObservableAffiliation.Neutral:
				return 2;
			default:
				return 3;
		}
	}

	private bool TryBuildObservation(
		Vector3 _origin,
		Vector3 _forwardXZ,
		float _rangeSq,
		float _halfFov,
		VisionCandidate _candidate,
		VisionObservationSource _source,
		bool _cheapLos,
		out VisionObservation _observation)
	{
		_observation = default;
		if (m_VisibilityChecker == null || _candidate.Root == null)
			return false;

		if (_source == VisionObservationSource.Optic)
		{
			float rootAng = VisionGeometry.HorizontalAngleDegrees(
				_forwardXZ, _candidate.Root.position - _origin);
			if (rootAng > _halfFov + 0.05f)
				return false;
		}

		TryGetCandidateBounds(_candidate, out bool hasBounds, out Bounds bounds);
		bool coarseInside;
		bool rangePass;
		bool fovPass;

		if (_source == VisionObservationSource.Eye)
		{
			float focusedRange = m_CachedProfile.EyeRangeMeters + m_CoarseRangePadMeters;
			float focusedHalf = FocusedHalfFovDegrees + m_CoarseFovPadDegrees;
			bool focusedInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				focusedRange * focusedRange,
				focusedHalf,
				out _,
				out bool focusedRangePass,
				out bool focusedFovPass);

			float peripheralRange = PeripheralRangeMeters + m_CoarseRangePadMeters;
			float peripheralHalf = PeripheralHalfFovDegrees + m_CoarseFovPadDegrees;
			bool peripheralInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				peripheralRange * peripheralRange,
				peripheralHalf,
				out _,
				out bool peripheralRangePass,
				out bool peripheralFovPass);

			coarseInside = focusedInside || peripheralInside;
			rangePass = focusedRangePass || peripheralRangePass;
			fovPass = focusedFovPass || peripheralFovPass;
		}
		else
		{
			float coarseRange = Mathf.Sqrt(Mathf.Max(0.01f, _rangeSq)) + m_CoarseRangePadMeters;
			float coarseHalfFov = _halfFov + 0.05f;
			coarseInside = VisionGeometry.IsWithinCoarseRangeAndFov(
				_origin,
				_forwardXZ,
				_candidate.Root.position,
				hasBounds,
				bounds,
				coarseRange * coarseRange,
				coarseHalfFov,
				out _,
				out rangePass,
				out fovPass);
		}

		if (rangePass)
			m_ScanStats.AddRangePass();
		if (fovPass)
			m_ScanStats.AddFovPass();
		if (!coarseInside)
			return false;

		float now = Time.time;
		Vector3 targetPos = _candidate.Root.position;
		int observerVersion = ObserverVersionForLinks;
		int targetBodyVersion = _candidate.BodyVersion;
		int corridorSteps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(_origin, targetPos) / 4f) + 1);
		VisionServiceTelemetry.CorridorPairs++;
		VisionServiceTelemetry.CorridorStepsTotal += corridorSteps;
		if (corridorSteps > VisionServiceTelemetry.CorridorStepsMax)
			VisionServiceTelemetry.CorridorStepsMax = corridorSteps;
		long corridorStamp = VisionService.ComputeCorridorStamp(_origin, targetPos, Facade.OccluderIdInternal);
		Links.TryGet(_candidate.Root, out VisionLink link);
		VisionLinkDirtyReason dirtyReason = VisionLinkDirtyReason.None;
		VisionLink cached = null;
		bool cacheHit = false;
		if (!m_BypassLosCacheThisScan)
		{
			PerfDiagCpu.Begin(PerfDiagBucket.VisionLinkValidate);
			try
			{
				cacheHit = Links.TryGetValid(
					_candidate.Root,
					now,
					_origin,
					targetPos,
					observerVersion,
					targetBodyVersion,
					corridorStamp,
					m_LosCacheTtlSeconds,
					m_LosCacheMoveEpsilonMeters,
					out cached,
					out dirtyReason);
			}
			finally
			{
				PerfDiagCpu.End();
			}
		}
		if (!m_BypassLosCacheThisScan)
		{
			if (dirtyReason != VisionLinkDirtyReason.None)
				VisionServiceTelemetry.RecordDirty(dirtyReason);
		}
		else if (link != null && link.HasGeometry)
		{
			VisionServiceTelemetry.RecordDirty(VisionLinkDirtyReason.Explicit);
		}

		if (cacheHit)
		{
			if (!cached.HasLos)
				return false;

			VisionObservationZone cachedZone = VisionObservationZone.Focused;
			float cachedDistSq;
			if (_source == VisionObservationSource.Eye)
			{
				if (!TryClassifyEyeAimPoint(
					    _origin, _forwardXZ, cached.AimPoint, out cachedZone, out cachedDistSq))
					return false;
			}
			else if (!VisionGeometry.IsWithinRangeAndFov(
				         _origin, _forwardXZ, cached.AimPoint, _rangeSq, _halfFov, out cachedDistSq))
			{
				return false;
			}

			VisionObservation cachedObservation = BuildVisibleObservation(
				_candidate.Root, cached.AimPoint, cachedDistSq, _forwardXZ, _origin,
				cached.Exposure01, _source, cached.VisiblePart, cached.CoverState, cachedZone);
			cached.TouchValid(now, _origin, targetPos, observerVersion, targetBodyVersion, corridorStamp);
			cached.RecordSent(cachedObservation);
			VisionServiceTelemetry.LinkCacheHits++;
			m_ScanStats.AddCachedLos();
			_observation = cachedObservation;
			return true;
		}

		// Stepped single-sensor ladder: chest → crown → flanks (max 4 rays,
		// early exit). Hit zones are damage-only; the sensor reads only the
		// chest/head colliders resolved below. The eye/optic (_cheapLos) paths
		// share this ladder — optic differs by range/FOV only, not by rays.
		Collider chest = ResolveVisionCollider(_candidate, BodyPartType.Chest);
		Collider head = ResolveVisionCollider(_candidate, BodyPartType.Head);
		if (chest == null)
			chest = ResolvePrimaryCollider(_candidate);
		if (chest == null && head == null)
			return false;

		PerfDiagCpu.Begin(PerfDiagBucket.VisionProbe);
		VisibilityChecker.VisionProbeResult probe;
		bool probeVisible;
		try
		{
			probeVisible = m_VisibilityChecker.TryResolveSteppedAimPointEx(
				_origin,
				_candidate.Root,
				chest,
				head,
				out probe);
		}
		finally
		{
			PerfDiagCpu.End();
		}

		if (!probeVisible)
		{
			if (link == null)
			{
				link = Links.GetOrCreate(_candidate.Root);
				if (link != null)
				{
					VisionServiceTelemetry.LinksCreated++;
					VisionServiceTelemetry.ActiveLinks++;
				}
			}

			// Budget exhaustion is NOT a visibility verdict: leave geometry
			// untouched so the next scan retries the pair; last sent state stays.
			if (probe.BudgetExhausted)
			{
				link?.MarkWaiting(m_ScanSerial);
				VisionServiceTelemetry.ProbesBudgetDenied++;
			}
			else if (link != null)
			{
				link.StoreBlocked(now, _origin, targetPos, observerVersion, targetBodyVersion, corridorStamp);
			}

			return false;
		}

		float distSq;
		VisionObservationZone zone = VisionObservationZone.Focused;
		if (_source == VisionObservationSource.Eye)
		{
			if (!TryClassifyEyeAimPoint(
				    _origin, _forwardXZ, probe.AimPoint, out zone, out distSq))
				return false;
		}
		else if (!VisionGeometry.IsWithinRangeAndFov(
			         _origin, _forwardXZ, probe.AimPoint, _rangeSq, _halfFov, out distSq))
		{
			return false;
		}

		VisionObservation observation = BuildVisibleObservation(
			_candidate.Root, probe.AimPoint, distSq, _forwardXZ, _origin,
			probe.Exposure01, _source, probe.VisiblePart, probe.CoverState, zone);
		if (link == null)
		{
			link = Links.GetOrCreate(_candidate.Root);
			if (link != null)
			{
				VisionServiceTelemetry.LinksCreated++;
				VisionServiceTelemetry.ActiveLinks++;
			}
		}

		if (link != null)
		{
			link.StoreVisible(
				now,
				_origin,
				targetPos,
				probe.AimPoint,
				probe.Exposure01,
				probe.VisiblePart,
				probe.CoverState,
				observerVersion,
				targetBodyVersion,
				corridorStamp);
			link.RecordSent(observation);
		}

		_observation = observation;
		return true;
	}

	private static VisionObservation BuildVisibleObservation(
		Transform _root,
		Vector3 _aimPoint,
		float _distanceSq,
		Vector3 _forwardXZ,
		Vector3 _origin,
		float _exposure01,
		VisionObservationSource _source,
		VisionVisiblePart _visiblePart,
		VisionCoverState _coverState,
		VisionObservationZone _zone)
	{
		return new VisionObservation
		{
			Target = _root,
			Position = _root.position,
			AimPoint = _aimPoint,
			HasAimPoint = true,
			DistanceSq = _distanceSq,
			IsVisible = true,
			VisiblePart = _visiblePart,
			CoverState = _coverState,
			FovOffsetDegrees = VisionGeometry.HorizontalAngleDegrees(_forwardXZ, _aimPoint - _origin),
			Exposure01 = _exposure01,
			Source = _source,
			Zone = _zone
		};
	}

	/// <summary>
	/// Sensor collider for one ladder rung: the preferred hit-zone collider
	/// of the given body part (vision reads geometry only; damage owns zones).
	/// </summary>
	private static Collider ResolveVisionCollider(
		VisionCandidate _candidate,
		BodyPartType _part)
	{
		if (!_candidate.HasHitZones)
			return null;
		return UnitBodyHitZoneVisionUtility.TryGetPreferredCollider(_candidate.HitZones, _part);
	}

	private static void TryGetCandidateBounds(
		VisionCandidate _candidate,
		out bool _hasBounds,
		out Bounds _bounds)
	{
		_bounds = default;
		_hasBounds = false;
		if (_candidate.HasHitZones &&
		    UnitBodyHitZoneVisionUtility.TryGetCombinedBounds(_candidate.HitZones, out _bounds))
		{
			_hasBounds = true;
			return;
		}

		if (_candidate.LegacyCollider != null)
		{
			_bounds = _candidate.LegacyCollider.bounds;
			_hasBounds = true;
		}
	}

	private static Collider ResolvePrimaryCollider(VisionCandidate _candidate)
	{
		if (_candidate.LegacyCollider != null)
			return _candidate.LegacyCollider;
		if (!_candidate.HasHitZones)
			return null;
		for (int i = 0; i < _candidate.HitZones.Length; i++)
		{
			if (!UnitBodyHitZoneVisionUtility.IsUsableVisionZone(_candidate.HitZones[i], out Collider col))
				continue;
			return col;
		}

		return null;
	}
	#endregion
	#endregion
}
