using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

[Category("Long")]
public sealed class RagdollPerfPlayModeTests
{
	private const string c_UnitPrefabPath = "Assets/Prefabs/Characters/Unit.prefab";
	private const float k_WarmupSeconds = 0.5f;
	private const float k_MeasureSeconds = 1.5f;
	private const float k_MatrixSpacing = 3.0f;
	private const float k_MassSpacing = 4.0f;
	private const int k_MaxFrameSamples = 8192;

	private struct WindowMetrics
	{
		public int Frames;
		public double Duration;
		public double GameSeconds;
		public double P50Ms;
		public double P95Ms;
		public double P99Ms;
		public double MaxMs;
		public double AvgMs;
		public long HeapDeltaBytes;
		public long ThreadAllocBytes;
		public int Gc0Delta;
		public int Gc1Delta;
		public int Gc2Delta;
		public double RagdollCpuMs;
		public int RagdollCalls;
		public double RagdollMsPerFrame;
		public double RagdollCaptureCpuMs;
		public int RagdollCaptureCalls;
		public double RagdollCaptureMsPerFrame;
	}

	private readonly List<GameObject> m_Spawned = new List<GameObject>(160);
	private readonly List<GameObject> m_Aux = new List<GameObject>(8);
	private readonly List<UnitRagdollController> m_Ragdolls = new List<UnitRagdollController>(160);
	private readonly List<UnitBodyHitZone[]> m_ZonesByUnit = new List<UnitBodyHitZone[]>(160);
	private readonly List<GameObject> m_DisabledRoots = new List<GameObject>(8);
	private readonly double[] m_FrameSamples = new double[k_MaxFrameSamples];
	private readonly double[] m_SortedFrameSamples = new double[k_MaxFrameSamples];
	private GameObject m_Template;
	private GameObject m_InactiveTemplate;
	private bool m_PreviousCpuSampler;
	private bool m_PreviousRagdollProfiling;
	private bool m_PreviousDisableDebugDraw;
	private bool m_PreviousDisableRuntimeImgui;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_PreviousCpuSampler = PerformanceIsolation.CpuSampler;
		m_PreviousRagdollProfiling = PerformanceIsolation.RagdollProfiling;
		PerformanceIsolation.RagdollProfiling = true;
		m_PreviousDisableDebugDraw = PerformanceIsolation.DisableDebugDraw;
		m_PreviousDisableRuntimeImgui = PerformanceIsolation.DisableRuntimeImgui;
		PerformanceIsolation.CpuSampler = true;
		PerformanceIsolation.DisableDebugDraw = true;
		PerformanceIsolation.DisableRuntimeImgui = true;

		m_Ragdolls.Clear();
		m_Spawned.Clear();
		m_Aux.Clear();
		m_DisabledRoots.Clear();
		yield return AIUnitPlayModeTestKit.LoadArena();
		DisableSceneRoots();
		m_Template = AssetDatabase.LoadAssetAtPath<GameObject>(c_UnitPrefabPath);
		Assert.That(m_Template, Is.Not.Null, "Unit.prefab is missing");
		GameObject template = UnityEngine.Object.Instantiate(m_Template);
		template.name = "RagdollPerfInactiveTemplate";
		template.SetActive(false);
		m_Aux.Add(template);
		m_InactiveTemplate = template;

		GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
		ground.name = "RagdollPerfGround";
		ground.transform.position = Vector3.zero;
		ground.transform.rotation = Quaternion.identity;
		ground.transform.localScale = new Vector3(20f, 1f, 20f);
		Renderer groundRenderer = ground.GetComponent<Renderer>();
		if (groundRenderer != null)
			groundRenderer.enabled = false;
		m_Aux.Add(ground);

		PerfDiagCpu.Reset();
		yield return null;
	}

	[TearDown]
	public void TearDown()
	{
		DestroySpawned();
		for (int i = 0; i < m_DisabledRoots.Count; i++)
		{
			if (m_DisabledRoots[i] != null)
				m_DisabledRoots[i].SetActive(true);
		}
		m_DisabledRoots.Clear();
		for (int i = 0; i < m_Aux.Count; i++)
		{
			if (m_Aux[i] != null)
				UnityEngine.Object.Destroy(m_Aux[i]);
		}

		m_Aux.Clear();
		PerfDiagCpu.Reset();
		UnitPresentationHub.ResetForTests();
		UnitPerformanceLOD.ResetForTests();
		VisionService.ResetForTests();
		DetectionMaintenanceScheduler.ResetForTests();
		AIScheduler.ResetForTests();
		WorldSoundHub.ResetForTests();
		WorldAllyReportHub.ResetForTests();
		UnitWeaponCombatTickScheduler.ResetForTests();
		PerformanceIsolation.CpuSampler = m_PreviousCpuSampler;
		PerformanceIsolation.RagdollProfiling = m_PreviousRagdollProfiling;
		PerformanceIsolation.DisableDebugDraw = m_PreviousDisableDebugDraw;
		PerformanceIsolation.DisableRuntimeImgui = m_PreviousDisableRuntimeImgui;
	}

	[UnityTest]
	public IEnumerator Perf_UnitsAndRagdollMatrix()
	{
		int[] unitCounts = { 24, 48, 100, 144 };
		int[] ragdollCounts = { 0, 10, 25, 50, 100 };
		for (int u = 0; u < unitCounts.Length; u++)
		{
			int unitCount = unitCounts[u];
			for (int r = 0; r < ragdollCounts.Length; r++)
			{
				int ragdollCount = ragdollCounts[r];
				if (ragdollCount > unitCount)
					continue;

				SpawnUnits(unitCount, k_MatrixSpacing);
				yield return null;
				yield return null;
				int activated = ActivateRagdolls(ragdollCount);
				yield return WaitGameSeconds(k_WarmupSeconds);
				yield return MeasureWindow(k_MeasureSeconds);
				WindowMetrics metrics = CaptureWindowMetrics();
				int activeAtEnd = 0;
				int settledAtEnd = 0;
				for (int i = 0; i < m_Ragdolls.Count; i++)
				{
					UnitRagdollController ragdoll = m_Ragdolls[i];
					if (ragdoll == null || !ragdoll.IsRagdollActive)
						continue;
					activeAtEnd++;
					if (ragdoll.IsRagdollSettled)
						settledAtEnd++;
				}

				LogWindow("RagdollPerfBench", "units=" + unitCount + " ragdolls=" + ragdollCount +
					" activated=" + activated + " activeAtEnd=" + activeAtEnd +
					" settledAtEnd=" + settledAtEnd, metrics);
				Assert.That(metrics.Frames, Is.GreaterThan(0), "matrix produced no frames");
				if (ragdollCount > 0)
					Assert.That(metrics.RagdollCalls, Is.GreaterThan(0), "ragdoll bucket sampler was not called");
				if (ragdollCount < unitCount)
					Assert.That(metrics.RagdollCaptureCalls, Is.GreaterThan(0), "ragdoll capture sampler was not called");
				DestroySpawned();
				yield return null;
				yield return null;
			}
		}
	}

	[UnityTest]
	public IEnumerator MassAB_CompareMassProfilesAndConnectedMassScale()
	{
		const int unitCount = 24;
		string[] variants = { "baseline", "lightLimbs", "connectedMassScale0.5" };
		SpawnUnits(2, k_MassSpacing);
		yield return null;
		ActivateRagdolls(1);
		yield return null;
		DestroySpawned();
		yield return null;
		yield return null;
		for (int v = 0; v < variants.Length; v++)
		{
			string variant = variants[v];
			SpawnUnits(unitCount, k_MassSpacing);
			if (variant == "lightLimbs")
				ApplyLightLimbMassProfile();
			else if (variant == "connectedMassScale0.5")
				ApplyConnectedMassScale(0.5f);
			yield return null;
			yield return null;

			PerfDiagCpu.Reset();
			var settleWatch = Stopwatch.StartNew();
			int frames = 0;
			int activated = ActivateRagdolls(unitCount);
			bool sampledAngular = false;
			float maxAngularAtSample = 0f;
			float waitDeadline = Time.realtimeSinceStartup + 10f;
			while (Time.realtimeSinceStartup < waitDeadline && !AllRagdollsSettled())
			{
				yield return null;
				frames++;
				float elapsed = (float)settleWatch.Elapsed.TotalSeconds;
				if (!sampledAngular && elapsed >= 1.5f)
				{
					maxAngularAtSample = MaxAngularSpeed();
					sampledAngular = true;
				}
			}

			float settleSeconds = (float)settleWatch.Elapsed.TotalSeconds;
			if (!sampledAngular)
				maxAngularAtSample = MaxAngularSpeed();
			float maxAngularEnd = MaxAngularSpeed();
			int settledCount = CountSettledRagdolls();
			double ragdollCpuMs = PerfDiagCpu.GetMs(PerfDiagBucket.Ragdoll);
			Debug.Log(string.Format(
				CultureInfo.InvariantCulture,
				"[RagdollMassAB] variant={0} units={1} activated={2} settled={3} settleSec={4:F3} " +
				"frames={5} maxAngularAt1p5={6:F3} maxAngularEnd={7:F3} " +
				"ragdollCpuMs={8:F3} ragdollCpuMsPerFrame={9:F4} cpuCalls={10}",
				variant,
				unitCount,
				activated,
				settledCount,
				settleSeconds,
				frames,
				maxAngularAtSample,
				maxAngularEnd,
				ragdollCpuMs,
				ragdollCpuMs / Mathf.Max(1, frames),
				PerfDiagCpu.GetCalls(PerfDiagBucket.Ragdoll)));
			Assert.That(activated, Is.EqualTo(unitCount), "mass A/B activated count");
			Assert.That(frames, Is.GreaterThan(0), "mass A/B produced no frames");
			Assert.That(settledCount, Is.EqualTo(unitCount), variant + " did not settle all units");
			DestroySpawned();
			yield return null;
			yield return null;
		}
	}

	[UnityTest]
	public IEnumerator Perf_PostSettleIdle()
	{
		const int unitCount = 48;
		const int ragdollCount = 10;
		SpawnUnits(unitCount, k_MatrixSpacing);
		yield return null;
		yield return null;
		int activated = ActivateRagdolls(ragdollCount);
		float deadline = Time.realtimeSinceStartup + 10f;
		while (Time.realtimeSinceStartup < deadline && !AllRagdollsSettled())
			yield return null;
		int settled = CountSettledRagdolls();
		Assert.That(activated, Is.EqualTo(ragdollCount), "idle scenario activated count");
		Assert.That(settled, Is.EqualTo(ragdollCount), "idle scenario ragdolls did not settle");

		yield return MeasureWindow(2f);
		WindowMetrics metrics = CaptureWindowMetrics();
		LogWindow("RagdollPerfIdle", "units=" + unitCount + " ragdolls=" + ragdollCount +
			" settled=" + settled, metrics);
		Assert.That(metrics.Frames, Is.GreaterThan(0), "idle scenario produced no frames");
		Assert.That(metrics.RagdollCalls, Is.GreaterThan(0), "idle ragdoll bucket sampler was not called");
		Assert.That(metrics.RagdollCaptureCalls, Is.GreaterThan(0), "idle capture bucket sampler was not called");
		Assert.That(metrics.ThreadAllocBytes, Is.EqualTo(0L), "post-settle idle window must not allocate on main thread");
	}

	private static IEnumerator WaitGameSeconds(float _seconds)
	{
		float startedAt = Time.time;
		while (Time.time - startedAt < _seconds)
			yield return null;
	}

	private WindowMetrics CaptureWindowMetrics()
	{
		return m_Window;
	}

	private WindowMetrics m_Window;

	private IEnumerator MeasureWindow(float _seconds)
	{
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
		yield return null;

		PerfDiagCpu.Reset();
		long memStart = GC.GetTotalMemory(false);
		long threadAllocStart = GC.GetAllocatedBytesForCurrentThread();
		int gc0 = GC.CollectionCount(0);
		int gc1 = GC.CollectionCount(1);
		int gc2 = GC.CollectionCount(2);
		int frames = 0;
		double startRealtime = Time.realtimeSinceStartup;
		double startGame = Time.time;
		var watch = Stopwatch.StartNew();
		double previousSeconds = 0d;
		while (Time.time - startGame < _seconds && frames < k_MaxFrameSamples)
		{
			yield return null;
			double now = watch.Elapsed.TotalSeconds;
			double frameMs = (now - previousSeconds) * 1000.0;
			previousSeconds = now;
			m_FrameSamples[frames++] = frameMs;
		}

		double duration = Time.realtimeSinceStartup - startRealtime;
		double gameSeconds = Time.time - startGame;
		long threadAlloc = GC.GetAllocatedBytesForCurrentThread() - threadAllocStart;
		long heapDelta = GC.GetTotalMemory(false) - memStart;
		double ragdollCpuMs = PerfDiagCpu.GetMs(PerfDiagBucket.Ragdoll);
		int ragdollCalls = PerfDiagCpu.GetCalls(PerfDiagBucket.Ragdoll);
		double ragdollCaptureCpuMs = PerfDiagCpu.GetMs(PerfDiagBucket.RagdollCapture);
		int ragdollCaptureCalls = PerfDiagCpu.GetCalls(PerfDiagBucket.RagdollCapture);
		Array.Copy(m_FrameSamples, m_SortedFrameSamples, frames);
		Array.Sort(m_SortedFrameSamples, 0, frames);
		int safeFrames = Mathf.Max(1, frames);
		m_Window = new WindowMetrics
		{
			Frames = frames,
			Duration = duration,
			GameSeconds = gameSeconds,
			P50Ms = Percentile(frames, 0.50),
			P95Ms = Percentile(frames, 0.95),
			P99Ms = Percentile(frames, 0.99),
			MaxMs = frames > 0 ? m_SortedFrameSamples[frames - 1] : 0d,
			AvgMs = Average(frames),
			HeapDeltaBytes = heapDelta,
			ThreadAllocBytes = threadAlloc,
			Gc0Delta = GC.CollectionCount(0) - gc0,
			Gc1Delta = GC.CollectionCount(1) - gc1,
			Gc2Delta = GC.CollectionCount(2) - gc2,
			RagdollCpuMs = ragdollCpuMs,
			RagdollCalls = ragdollCalls,
			RagdollMsPerFrame = ragdollCpuMs / safeFrames,
			RagdollCaptureCpuMs = ragdollCaptureCpuMs,
			RagdollCaptureCalls = ragdollCaptureCalls,
			RagdollCaptureMsPerFrame = ragdollCaptureCpuMs / safeFrames
		};
	}

	private static void LogWindow(string _tag, string _context, WindowMetrics _metrics)
	{
		Debug.Log(string.Format(
			CultureInfo.InvariantCulture,
			"[{0}] {1} frames={2} durationSec={3:F3} gameSec={4:F3} frameAvgMs={5:F3} frameP50Ms={6:F3} " +
			"frameP95Ms={7:F3} frameP99Ms={8:F3} frameMaxMs={9:F3} " +
			"ragdollCpuMsPerFrame={10:F4} ragdollCalls={11} ragdollCallsPerFrame={12:F1} " +
			"ragdollCaptureMsPerFrame={13:F4} ragdollCaptureCalls={14} " +
			"heapDeltaBytes={15} threadAllocBytes={16} gc0={17} gc1={18} gc2={19}",
			_tag,
			_context,
			_metrics.Frames,
			_metrics.Duration,
			_metrics.GameSeconds,
			_metrics.AvgMs,
			_metrics.P50Ms,
			_metrics.P95Ms,
			_metrics.P99Ms,
			_metrics.MaxMs,
			_metrics.RagdollMsPerFrame,
			_metrics.RagdollCalls,
			_metrics.RagdollCalls / Mathf.Max(1, _metrics.Frames),
			_metrics.RagdollCaptureMsPerFrame,
			_metrics.RagdollCaptureCalls,
			_metrics.HeapDeltaBytes,
			_metrics.ThreadAllocBytes,
			_metrics.Gc0Delta,
			_metrics.Gc1Delta,
			_metrics.Gc2Delta));
	}

	private double Percentile(int _count, double _percentile)
	{
		if (_count <= 0)
			return 0d;
		int index = Mathf.Clamp(Mathf.CeilToInt((float)(_percentile * _count)) - 1, 0, _count - 1);
		return m_SortedFrameSamples[index];
	}

	private double Average(int _count)
	{
		if (_count <= 0)
			return 0d;
		double sum = 0d;
		for (int i = 0; i < _count; i++)
			sum += m_SortedFrameSamples[i];
		return sum / _count;
	}

	private void SpawnUnits(int _count, float _spacing)
	{
		DestroySpawned();
		int columns = Mathf.CeilToInt(Mathf.Sqrt(_count));
		int rows = Mathf.CeilToInt(_count / (float)columns);
		float originX = -0.5f * (_spacing * (columns - 1));
		float originZ = -0.5f * (_spacing * (rows - 1));
		for (int i = 0; i < _count; i++)
		{
			int column = i % columns;
			int row = i / columns;
			Vector3 position = new Vector3(originX + column * _spacing, 0f, originZ + row * _spacing);
			Quaternion rotation = Quaternion.Euler(0f, (i % 4) * 90f, 0f);
			GameObject unit = UnityEngine.Object.Instantiate(m_InactiveTemplate, position, rotation);
			unit.name = "RagdollPerfUnit_" + i;
			m_Spawned.Add(unit);
			DisablePreActivationComponents(unit);
			unit.SetActive(true);
			DisableNonRagdollComponents(unit);
			m_ZonesByUnit.Add(unit.GetComponentsInChildren<UnitBodyHitZone>(true));
			UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
			Assert.That(ragdoll, Is.Not.Null, "spawned unit has no UnitRagdollController");
			m_Ragdolls.Add(ragdoll);
		}
	}

	private static void DisablePreActivationComponents(GameObject _unit)
	{
		Animator[] animators = _unit.GetComponentsInChildren<Animator>(true);
		for (int i = 0; i < animators.Length; i++)
			animators[i].enabled = false;
		UnityEngine.AI.NavMeshAgent[] agents = _unit.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true);
		for (int i = 0; i < agents.Length; i++)
			agents[i].enabled = false;
		Renderer[] renderers = _unit.GetComponentsInChildren<Renderer>(true);
		for (int i = 0; i < renderers.Length; i++)
			renderers[i].enabled = false;
	}

	private void DisableNonRagdollComponents(GameObject _unit)
	{
		MonoBehaviour[] behaviours = _unit.GetComponentsInChildren<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			MonoBehaviour behaviour = behaviours[i];
			if (behaviour == null)
				continue;
			if (behaviour is UnitRagdollController ||
			    behaviour is UnitHealth ||
			    behaviour is UnitConsciousness ||
			    behaviour is UnitConsciousnessRules)
				continue;
			behaviour.enabled = false;
		}
	}

	private int ActivateRagdolls(int _count)
	{
		if (_count <= 0)
			return 0;
		int total = m_Spawned.Count;
		int activated = 0;
		for (int k = 0; k < _count; k++)
		{
			int index = Mathf.Min(total - 1, (k * total) / _count);
			GameObject unit = m_Spawned[index];
			UnitConsciousness consciousness = unit.GetComponentInChildren<UnitConsciousness>(true);
			UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
			UnitRagdollController ragdoll = unit.GetComponentInChildren<UnitRagdollController>(true);
			Assert.That(consciousness, Is.Not.Null, "unit has no UnitConsciousness");
			Assert.That(ragdoll, Is.Not.Null, "unit has no UnitRagdollController");
			DamageHitInfo hit = new DamageHitInfo
			{
				IncomingDirection = new Vector3(0.2f, 0f, 1f).normalized,
				BodyPart = BodyPartType.Chest,
				HitCollider = null
			};
			UnitRagdollController.RagdollFallProfile profile =
				(UnitRagdollController.RagdollFallProfile)(k % 5);
			if ((k & 1) == 0 && health != null)
				health.EnterDead();
			consciousness.EnterUnconscious(hit, profile);
			Assert.That(ragdoll.IsRagdollActive, Is.True, "knockout did not activate ragdoll");
			m_Ragdolls[index] = ragdoll;
			activated++;
		}

		return activated;
	}

	private void ApplyLightLimbMassProfile()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			Transform root = m_Spawned[i].transform;
			ApplyMassFactor(root, "Shoulder_L", 0.65f);
			ApplyMassFactor(root, "Shoulder_R", 0.65f);
			ApplyMassFactor(root, "Elbow_L", 0.65f);
			ApplyMassFactor(root, "Elbow_R", 0.65f);
			ApplyMassFactor(root, "Hand_L", 0.65f);
			ApplyMassFactor(root, "Hand_R", 0.65f);
			ApplyMassFactor(root, "UpperLeg_L", 0.85f);
			ApplyMassFactor(root, "UpperLeg_R", 0.85f);
			ApplyMassFactor(root, "LowerLeg_L", 0.85f);
			ApplyMassFactor(root, "LowerLeg_R", 0.85f);
		}
	}

	private void ApplyMassFactor(Transform _root, string _boneName, float _factor)
	{
		Transform bone = FindDeepChild(_root, _boneName);
		if (bone == null)
			return;
		Rigidbody body = bone.GetComponent<Rigidbody>();
		if (body == null)
			return;
		body.mass *= _factor;
		if (_boneName == "Hand_L" || _boneName == "Hand_R")
			body.inertiaTensor *= _factor;
	}

	private void ApplyConnectedMassScale(float _scale)
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			CharacterJoint[] joints = m_Spawned[i].GetComponentsInChildren<CharacterJoint>(true);
			for (int j = 0; j < joints.Length; j++)
				joints[j].connectedMassScale = _scale;
		}
	}

	private bool AllRagdollsSettled()
	{
		for (int i = 0; i < m_Ragdolls.Count; i++)
		{
			UnitRagdollController ragdoll = m_Ragdolls[i];
			if (ragdoll != null && ragdoll.IsRagdollActive && !ragdoll.IsRagdollSettled)
				return false;
		}

		return true;
	}

	private int CountSettledRagdolls()
	{
		int settled = 0;
		for (int i = 0; i < m_Ragdolls.Count; i++)
		{
			UnitRagdollController ragdoll = m_Ragdolls[i];
			if (ragdoll != null && ragdoll.IsRagdollActive && ragdoll.IsRagdollSettled)
				settled++;
		}

		return settled;
	}

	private float MaxAngularSpeed()
	{
		float max = 0f;
		for (int i = 0; i < m_ZonesByUnit.Count; i++)
		{
			UnitBodyHitZone[] zones = m_ZonesByUnit[i];
			for (int z = 0; z < zones.Length; z++)
			{
				Rigidbody body = zones[z].GetComponent<Rigidbody>();
				if (body == null || body.isKinematic)
					continue;
				float angular = body.angularVelocity.magnitude;
				if (angular > max)
					max = angular;
			}
		}

		return max;
	}

	private void DestroySpawned()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			if (m_Spawned[i] != null)
				UnityEngine.Object.Destroy(m_Spawned[i]);
		}

		m_Spawned.Clear();
		m_Ragdolls.Clear();
		m_ZonesByUnit.Clear();
	}

	private void DisableSceneRoots()
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			if (roots[i] != null)
			{
				m_DisabledRoots.Add(roots[i]);
				roots[i].SetActive(false);
			}
		}
	}

	private static Transform FindDeepChild(Transform _root, string _name)
	{
		if (_root.name == _name)
			return _root;
		for (int i = 0; i < _root.childCount; i++)
		{
			Transform found = FindDeepChild(_root.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}
}
