using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

[Category("Long")]
public sealed class VisionServicePerfPlayModeTests
{
	private const float k_UnitSpacing = 1.8f;
	private const float k_RowDistance = 40f;
	private const float k_WarmupSeconds = 1.5f;
	private const float k_WindowSeconds = 2f;
	private const int k_MaxCpuSamples = 4096;

	private enum Scenario
	{
		Idle = 0,
		Move = 1,
		CombatCover = 2,
		AimSweep = 3,
		Scope = 4
	}

	private struct StatsTotals
	{
		public long Scans;
		public long LosChecks;
		public long HitZoneChecks;
		public long CachedLos;
		public long RangePasses;
		public long FovPasses;
		public long Candidates;
		public long ScopeSweeps;
		public long ScopeLiveLos;
		public long QualityEvals;
		public long Duplicates;
		public int MaxLosPerObserver;
		public float NormalDetailMaxWaitSeconds;
	}

	private readonly List<GameObject> m_Spawned = new List<GameObject>(128);
	private readonly List<GameObject> m_Aux = new List<GameObject>(16);
	private readonly List<UnitVision> m_Visions = new List<UnitVision>(128);
	private readonly List<Vector3> m_BasePositions = new List<Vector3>(128);
	private readonly List<float> m_BaseYaws = new List<float>(128);

	private GameObject m_Template;
	private GameObject m_RegistryObject;
	private WeaponAttachmentDefinition m_Optic;
	private float m_ScenarioStartTime;
	private bool m_PreviousCpuSampler;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_PreviousCpuSampler = PerformanceIsolation.CpuSampler;
		PerformanceIsolation.CpuSampler = true;
		PerformanceIsolation.SkipVisionScans = false;
		PerformanceIsolation.DisableVision = false;
		PerformanceIsolation.DisablePerception = false;
		PerformanceIsolation.DisableDetection = false;
		PerformanceIsolation.AllocSampler = false;

		ClearScenario();
		yield return VisionPlayModeTestKit.LoadArena();
		m_Template = VisionPlayModeTestKit.FindUnitTemplate();
		Assert.That(m_Template, Is.Not.Null, "TestArena needs inactive UnitTemplate");
		VisionPlayModeTestKit.DisableShootingRangeTargets();
		DisableSceneRoots();
		m_RegistryObject = new GameObject("VisionServicePerfRegistry");
		m_RegistryObject.AddComponent<UnitVisionRegistry>();
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		ClearScenario();
		if (m_RegistryObject != null)
		{
			UnityEngine.Object.Destroy(m_RegistryObject);
			m_RegistryObject = null;
		}

		VisionRayBudget.ResetForTests();
		VisionScanScheduler.ResetForTests();
		PerfDiagWork.Reset();
		PerfDiagCpu.Reset();
		UnitPerformanceLOD.ResetForTests();
		PerformanceIsolation.CpuSampler = m_PreviousCpuSampler;
	}

	private static void DisableSceneRoots()
	{
		GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i] != null)
				roots[i].SetActive(false);
		}
	}

	[UnityTest]
	public IEnumerator Perf_100Units_AllScenarios()
	{
		yield return RunAllScenarios(50);
	}

	[UnityTest]
	public IEnumerator Regression_48Units_AllScenarios()
	{
		yield return RunAllScenarios(24);
	}

	[UnityTest]
	public IEnumerator Regression_24Units_AllScenarios()
	{
		yield return RunAllScenarios(12);
	}

	private IEnumerator RunAllScenarios(int _perSide)
	{
		for (int s = 0; s < 5; s++)
			yield return RunScenario(_perSide, (Scenario)s);
	}

	private IEnumerator RunScenario(int _perSide, Scenario _scenario)
	{
		ClearScenario();
		yield return null;
		yield return null;

		VisionRayBudget.ResetForTests();
		VisionScanScheduler.ResetForTests();
		PerfDiagWork.Reset();
		PerfDiagCpu.Reset();
		UnitPerformanceLOD.ResetForTests();

		SpawnFormation(_perSide);

		if (_scenario == Scenario.CombatCover)
			SpawnCover(_perSide);

		yield return null;

		for (int i = 0; i < m_Visions.Count; i++)
		{
			UnitVision vision = m_Visions[i];
			if (vision == null)
				continue;

			UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(vision.gameObject);
			lod.SetCombatRelevant(true);
			lod.NotifySelectionChanged(true);
			lod.EvaluateNow();
			vision.SetVisionRange(150f);
		}

		if (_scenario == Scenario.Scope)
			ApplyScopeOverrides();

		yield return null;

		m_ScenarioStartTime = Time.realtimeSinceStartup;
		float warmupEnd = m_ScenarioStartTime + k_WarmupSeconds;
		while (Time.realtimeSinceStartup < warmupEnd)
		{
			ApplyScenarioMotion(_scenario);
			yield return null;
		}

		StatsTotals before = CaptureStats();

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		yield return null;

		PerfDiagWork.Reset();
		PerfDiagCpu.Reset();
		VisionRayBudget.ResetForTests();
		VisionScanScheduler.ResetForTests();
		VisionServiceTelemetry.Reset();

		double[] cpuSamples = new double[k_MaxCpuSamples];
		double previousCpuMs = 0d;
		long memStart = GC.GetTotalMemory(false);
		long previousMem = memStart;
		long allocPositive = 0;
		long allocMaxFrame = 0;
		int frames = 0;

		double windowStart = Time.realtimeSinceStartup;
		while (Time.realtimeSinceStartup - windowStart < k_WindowSeconds)
		{
			ApplyScenarioMotion(_scenario);
			yield return null;

			double cpuMs = PerfDiagCpu.GetMs(PerfDiagBucket.VisionUpdate) +
			               PerfDiagCpu.GetMs(PerfDiagBucket.VisionLateDetail) +
			               PerfDiagCpu.GetMs(PerfDiagBucket.VisionOccluderTrack);
			double cpuDelta = cpuMs - previousCpuMs;
			previousCpuMs = cpuMs;
			if (frames < cpuSamples.Length)
				cpuSamples[frames] = cpuDelta;

			long mem = GC.GetTotalMemory(false);
			long memDelta = mem - previousMem;
			previousMem = mem;
			if (memDelta > 0)
			{
				allocPositive += memDelta;
				if (memDelta > allocMaxFrame)
					allocMaxFrame = memDelta;
			}

			frames++;
		}

		double duration = Time.realtimeSinceStartup - windowStart;
		long allocWindow = previousMem - memStart;
		StatsTotals after = CaptureStats();
		StatsTotals window = Delta(before, after);
		int tDirtyNew = VisionServiceTelemetry.DirtyNew;
		int tDirtyEyeMoved = VisionServiceTelemetry.DirtyEyeMoved;
		int tDirtyTargetMoved = VisionServiceTelemetry.DirtyTargetMoved;
		int tDirtyTtl = VisionServiceTelemetry.DirtyTtl;
		int tDirtyObserverVersion = VisionServiceTelemetry.DirtyObserverVersion;
		int tDirtyTargetBodyVersion = VisionServiceTelemetry.DirtyTargetBodyVersion;
		int tDirtyCorridor = VisionServiceTelemetry.DirtyCorridor;
		int tDirtyPending = VisionServiceTelemetry.DirtyPending;
		int tDirtyExplicit = VisionServiceTelemetry.DirtyExplicit;
		int tLinksCreated = VisionServiceTelemetry.LinksCreated;
		int tLinkCacheHits = VisionServiceTelemetry.LinkCacheHits;
		int tProbesQueued = VisionServiceTelemetry.ProbesQueued;
		int tProbesDenied = VisionServiceTelemetry.ProbesBudgetDenied;
		int tPendingPreserved = VisionServiceTelemetry.PendingPreserved;
		int tActiveLinks = VisionServiceTelemetry.ActiveLinks;
		int tLinksRemoved = VisionServiceTelemetry.LinksRemoved;
		int tOccluderGridChanges = VisionServiceTelemetry.OccluderGridChanges;
		int tCorridorPairs = VisionServiceTelemetry.CorridorPairs;
		int tCorridorStepsTotal = VisionServiceTelemetry.CorridorStepsTotal;
		int tCorridorStepsMax = VisionServiceTelemetry.CorridorStepsMax;
		float tPendingMaxWait = VisionServiceTelemetry.PendingMaxWaitSeconds;
		int tPendingStarved = VisionServiceTelemetry.PendingStarved;
		long allocSyncScan = m_Visions.Count > 0 ? MeasureSyncScanAlloc(m_Visions[0], 3) : 0L;

		int sampleCount = Mathf.Min(frames, cpuSamples.Length);
		double[] sorted = new double[Mathf.Max(0, sampleCount)];
		if (sampleCount > 0)
			Array.Copy(cpuSamples, sorted, sampleCount);
		Array.Sort(sorted);

		double visionUpdateMs = PerfDiagCpu.GetMs(PerfDiagBucket.VisionUpdate);
		double visionLateMs = PerfDiagCpu.GetMs(PerfDiagBucket.VisionLateDetail);
		double occluderTrackMs = PerfDiagCpu.GetMs(PerfDiagBucket.VisionOccluderTrack);
		double totalVisionMs = visionUpdateMs + visionLateMs + occluderTrackMs;
		int safeFrames = Mathf.Max(1, frames);
		double cpuP50 = Percentile(sorted, 0.5);
		double cpuP95 = Percentile(sorted, 0.95);
		double cpuP99 = Percentile(sorted, 0.99);
		double cpuMax = sorted.Length > 0 ? sorted[sorted.Length - 1] : 0d;

		string tag = string.Format(
			CultureInfo.InvariantCulture,
			"scenario={0} units={1} frames={2} durationSec={3:F3}",
			_scenario,
			m_Visions.Count,
			frames,
			duration);

		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[VisionServicePerf] {0}; scans={1}; scansCheap={2}; scansRangeFov={3}; scansDetail={4}; immediate={5}; deferred={6}; schedulerReg={7}; schedulerExec={8}; schedulerSkip={9}; schedulerSkipNormal={10}; schedulerSkipCombat={11}; schedulerEmergency={12}; wake={13}; detectionTicks={14}; frameApply={15}; frameApplySkipped={16}",
			tag,
			PerfDiagWork.VisionScans,
			PerfDiagWork.VisionScansCheap,
			PerfDiagWork.VisionScansRangeFov,
			PerfDiagWork.VisionScansDetail,
			PerfDiagWork.VisionImmediateScans,
			PerfDiagWork.VisionDeferredByBudget,
			PerfDiagWork.VisionSchedulerRegistered,
			PerfDiagWork.VisionSchedulerExecuted,
			PerfDiagWork.VisionSchedulerSkipped,
			PerfDiagWork.VisionSchedulerSkippedNormal,
			PerfDiagWork.VisionSchedulerSkippedCombat,
			PerfDiagWork.VisionSchedulerEmergency,
			PerfDiagWork.VisionWakeEvents,
			PerfDiagWork.DetectionTicks,
			PerfDiagWork.VisionFrameApplyCalls,
			PerfDiagWork.VisionFrameApplySkipped));

		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[VisionServicePerf] {0}; raysUsed={1}; raysDenied={2}; workLosChecks={3}; workCacheHits={4}; statsScans={5}; statsLosChecks={6}; statsHitZoneChecks={7}; statsCacheHits={8}; statsCandidates={9}; statsRangePass={10}; statsFovPass={11}; statsScopeSweeps={12}; statsScopeLiveLos={13}; statsQualityEvals={14}; statsDuplicates={15}; maxLosPerObserver={16}; normalDetailMaxWaitSec={17:F3}; dirtyNew={18}; dirtyEyeMoved={19}; dirtyTargetMoved={20}; dirtyTtl={21}; dirtyObserverVersion={22}; dirtyTargetBodyVersion={23}; dirtyCorridor={24}; dirtyPending={25}; dirtyExplicit={26}; telemetryLinksCreated={27}; telemetryLinkCacheHits={28}; telemetryProbesQueued={29}; telemetryProbesDenied={30}; telemetryPendingPreserved={31}; activeLinks={32}; linksRemoved={33}; occluderGridChanges={34}; corridorPairs={35}; corridorStepsTotal={36}; corridorStepsMax={37}; pendingMaxWaitSec={38:F3}; pendingStarved={39}",
			tag,
			window.HitZoneChecks,
			VisionRayBudget.DeniedTotal,
			PerfDiagWork.VisionLosChecks,
			PerfDiagWork.VisionLosCacheHits,
			window.Scans,
			window.LosChecks,
			window.HitZoneChecks,
			window.CachedLos,
			window.Candidates,
			window.RangePasses,
			window.FovPasses,
			window.ScopeSweeps,
			window.ScopeLiveLos,
			window.QualityEvals,
			window.Duplicates,
			after.MaxLosPerObserver,
			after.NormalDetailMaxWaitSeconds,
			tDirtyNew,
			tDirtyEyeMoved,
			tDirtyTargetMoved,
			tDirtyTtl,
			tDirtyObserverVersion,
			tDirtyTargetBodyVersion,
			tDirtyCorridor,
			tDirtyPending,
			tDirtyExplicit,
			tLinksCreated,
			tLinkCacheHits,
			tProbesQueued,
			tProbesDenied,
			tPendingPreserved,
			tActiveLinks,
			tLinksRemoved,
			tOccluderGridChanges,
			tCorridorPairs,
			tCorridorStepsTotal,
			tCorridorStepsMax,
			tPendingMaxWait,
			tPendingStarved));

		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[VisionServicePerf] {0}; visionCpuMsPerFrame={1:F4}; visionUpdateMsPerFrame={2:F4}; visionLateMsPerFrame={3:F4}; scheduledScanMsPerFrame={4:F4}; rangeFovMsPerFrame={5:F4}; cheapMsPerFrame={6:F4}; detectionTickMsPerFrame={7:F4}; applyFrameMsPerFrame={8:F4}; scheduleDecisionMsPerFrame={9:F4}; smoothForwardMsPerFrame={10:F4}; refreshProfileMsPerFrame={11:F4}; scopeTickMsPerFrame={12:F4}; cpuP50Ms={13:F4}; cpuP95Ms={14:F4}; cpuP99Ms={15:F4}; cpuMaxMs={16:F4}; allocHeapDeltaWindowBytes={17}; allocPositiveBytes={18}; allocMaxFrameBytes={19}; allocSyncScanBytes={20}; occluderTrackMsPerFrame={21:F4}; linkValidateMsPerFrame={22:F4}; probeMsPerFrame={23:F4}; deltaApplyMsPerFrame={24:F4}",
			tag,
			totalVisionMs / safeFrames,
			visionUpdateMs / safeFrames,
			visionLateMs / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.ScheduledScan) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.RangeFovPass) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.CheapPass) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.DetectionTick) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionApplyFrame) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionScheduleDecision) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionSmoothForward) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionRefreshProfile) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionScopeScanTick) / safeFrames,
			cpuP50,
			cpuP95,
			cpuP99,
			cpuMax,
			allocWindow,
			allocPositive,
			allocMaxFrame,
			allocSyncScan,
			occluderTrackMs / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionLinkValidate) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionProbe) / safeFrames,
			PerfDiagCpu.GetMs(PerfDiagBucket.VisionDeltaApply) / safeFrames));

		Assert.That(m_Spawned.Count, Is.EqualTo(_perSide * 2), "units spawned");
		Assert.That(frames, Is.GreaterThan(0), _scenario + " produced no frames");
		float cpuGuardMs = ResolveCpuGuard(_scenario, m_Visions.Count);
		Assert.That(totalVisionMs / safeFrames, Is.LessThan(cpuGuardMs),
			_scenario + " vision CPU regression guard exceeded");
		Assert.That(allocSyncScan, Is.LessThanOrEqualTo(4096L),
			_scenario + " synchronous scan allocation guard exceeded");
	}

	private static float ResolveCpuGuard(Scenario _scenario, int _units)
	{
		if (_units >= 100)
		{
			switch (_scenario)
			{
				case Scenario.Idle: return 40f;
				case Scenario.Move: return 40f;
				case Scenario.CombatCover: return 30f;
				case Scenario.AimSweep: return 55f;
				default: return 70f;
			}
		}

		if (_units >= 48)
		{
			switch (_scenario)
			{
				case Scenario.Idle: return 6f;
				case Scenario.Move: return 6f;
				case Scenario.CombatCover: return 6f;
				case Scenario.AimSweep: return 8f;
				default: return 8f;
			}
		}

		return 3f;
	}

	private void SpawnFormation(int _perSide)
	{
		float halfWidth = (_perSide - 1) * k_UnitSpacing * 0.5f;
		for (int i = 0; i < _perSide; i++)
		{
			float x = -halfWidth + i * k_UnitSpacing;
			Vector3 playerPosition = new Vector3(x, 0f, -k_RowDistance * 0.5f);
			Vector3 enemyPosition = new Vector3(x, 0f, k_RowDistance * 0.5f);

			AddUnit(VisionPlayModeTestKit.SpawnUnarmed(
				m_Template, playerPosition, Quaternion.identity, UnitTeamId.Player, "PerfPlayer_" + i));
			AddUnit(VisionPlayModeTestKit.SpawnUnarmed(
				m_Template, enemyPosition, Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy, "PerfEnemy_" + i));
		}
	}

	private void AddUnit(GameObject _unit)
	{
		m_Spawned.Add(_unit);
		m_Visions.Add(_unit.GetComponent<UnitVision>());
		m_BasePositions.Add(_unit.transform.position);
		m_BaseYaws.Add(_unit.transform.eulerAngles.y);
	}

	private void SpawnCover(int _perSide)
	{
		float halfWidth = (_perSide - 1) * k_UnitSpacing * 0.5f;
		float fullWidth = halfWidth * 2f;
		int count = Mathf.Max(1, Mathf.RoundToInt(fullWidth / 10f));
		float spacing = fullWidth / count;
		float width = spacing * 0.8f;
		for (int i = 0; i < count; i++)
		{
			float x = -halfWidth + (i + 0.5f) * spacing;
			GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
			wall.name = "VisionPerfCover_" + i;
			wall.transform.position = new Vector3(x, 1.1f, 0f);
			wall.transform.localScale = new Vector3(width, 2.2f, 0.6f);
			Renderer renderer = wall.GetComponent<Renderer>();
			if (renderer != null)
				renderer.enabled = false;
			m_Aux.Add(wall);
		}
	}

	private void ApplyScopeOverrides()
	{
		if (m_Optic == null)
		{
			m_Optic = ScriptableObject.CreateInstance<WeaponAttachmentDefinition>();
			m_Optic.SetScopeVisionRangeMeters(300f);
		}

		for (int i = 0; i < m_Visions.Count; i++)
		{
			UnitVision vision = m_Visions[i];
			if (vision == null)
				continue;
			vision.DebugSetVisionPoseOverride(WeaponPoseState.Aiming, true);
			vision.DebugSetVisionOpticOverride(m_Optic);
		}
	}

	private void ApplyScenarioMotion(Scenario _scenario)
	{
		if (_scenario == Scenario.Move)
		{
			float t = Time.realtimeSinceStartup - m_ScenarioStartTime;
			for (int i = 0; i < m_Spawned.Count; i++)
			{
				if (m_Spawned[i] == null)
					continue;
				Vector3 position = m_BasePositions[i];
				position.x += Mathf.Sin(t * 1.2f + i * 0.37f) * 3f;
				m_Spawned[i].transform.position = position;
			}
		}
		else if (_scenario == Scenario.AimSweep)
		{
			float t = Time.realtimeSinceStartup - m_ScenarioStartTime;
			float sweep = Mathf.Sin(t * 2.5f) * 8f;
			for (int i = 0; i < m_Spawned.Count; i++)
			{
				if (m_Spawned[i] == null)
					continue;
				m_Spawned[i].transform.rotation = Quaternion.Euler(0f, m_BaseYaws[i] + sweep, 0f);
			}
		}
	}

	private StatsTotals CaptureStats()
	{
		var totals = default(StatsTotals);
		for (int i = 0; i < m_Visions.Count; i++)
		{
			UnitVision vision = m_Visions[i];
			if (vision == null)
				continue;
			VisionScanStats stats = vision.ScanStats;
			if (stats == null)
				continue;
			totals.Scans += stats.VisionScanCount;
			totals.LosChecks += stats.LosCheckCount;
			totals.HitZoneChecks += stats.HitZoneCheckCount;
			totals.CachedLos += stats.CachedLosCount;
			totals.RangePasses += stats.RangePassCount;
			totals.FovPasses += stats.FovPassCount;
			totals.Candidates += stats.CandidateCount;
			totals.ScopeSweeps += stats.ScopeSweepScanCount;
			totals.ScopeLiveLos += stats.ScopeLiveLosCount;
			totals.QualityEvals += stats.QualityEvalCount;
			totals.Duplicates += stats.SkippedDuplicateCount;
			if (stats.MaxLosCheckCount > totals.MaxLosPerObserver)
				totals.MaxLosPerObserver = stats.MaxLosCheckCount;
			if (stats.NormalDetailMaxWaitSeconds > totals.NormalDetailMaxWaitSeconds)
				totals.NormalDetailMaxWaitSeconds = stats.NormalDetailMaxWaitSeconds;
		}

		return totals;
	}

	private static StatsTotals Delta(StatsTotals _before, StatsTotals _after)
	{
		return new StatsTotals
		{
			Scans = _after.Scans - _before.Scans,
			LosChecks = _after.LosChecks - _before.LosChecks,
			HitZoneChecks = _after.HitZoneChecks - _before.HitZoneChecks,
			CachedLos = _after.CachedLos - _before.CachedLos,
			RangePasses = _after.RangePasses - _before.RangePasses,
			FovPasses = _after.FovPasses - _before.FovPasses,
			Candidates = _after.Candidates - _before.Candidates,
			ScopeSweeps = _after.ScopeSweeps - _before.ScopeSweeps,
			ScopeLiveLos = _after.ScopeLiveLos - _before.ScopeLiveLos,
			QualityEvals = _after.QualityEvals - _before.QualityEvals,
			Duplicates = _after.Duplicates - _before.Duplicates,
			MaxLosPerObserver = _after.MaxLosPerObserver,
			NormalDetailMaxWaitSeconds = _after.NormalDetailMaxWaitSeconds
		};
	}

	private void ClearScenario()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				UnityEngine.Object.Destroy(m_Spawned[i]);
		}

		for (int i = 0; i < m_Aux.Count; i++)
		{
			if (m_Aux[i] != null)
				UnityEngine.Object.Destroy(m_Aux[i]);
		}

		if (m_Optic != null)
		{
			UnityEngine.Object.Destroy(m_Optic);
			m_Optic = null;
		}

		m_Spawned.Clear();
		m_Aux.Clear();
		m_Visions.Clear();
		m_BasePositions.Clear();
		m_BaseYaws.Clear();
	}

	private static long MeasureSyncScanAlloc(UnitVision _vision, int _runs)
	{
		if (_vision == null)
			return 0L;

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		_vision.RequestImmediateScan();

		long total = 0;
		int runs = Mathf.Max(1, _runs);
		for (int i = 0; i < runs; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			long before = GC.GetTotalMemory(false);
			_vision.RequestImmediateScan();
			long after = GC.GetTotalMemory(false);
			total += after - before;
		}

		return total / runs;
	}

	private static double Percentile(double[] _sorted, double _percentile)
	{
		if (_sorted == null || _sorted.Length == 0)
			return 0d;
		int index = Mathf.Clamp(
			Mathf.CeilToInt(_sorted.Length * (float)_percentile) - 1,
			0,
			_sorted.Length - 1);
		return _sorted[index];
	}
}
