#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class PerfBenchBootstrap
{
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void Initialize()
	{
		if (!HasArg("-perfBench"))
			return;

		GameObject host = new GameObject("PerfBenchRunner");
		UnityEngine.Object.DontDestroyOnLoad(host);
		host.AddComponent<PerfBenchRunner>();
	}

	private static bool HasArg(string _name)
	{
		string[] args = Environment.GetCommandLineArgs();
		for (int i = 0; i < args.Length; i++)
		{
			if (string.Equals(args[i], _name, StringComparison.OrdinalIgnoreCase))
				return true;
		}

		return false;
	}
}

public sealed class PerfBenchRunner : MonoBehaviour
{
	private enum BenchMode
	{
		Idle,
		Move,
		Combat,
		AiCombat,
		FullFrameCombat
	}

	private sealed class RunConfig
	{
		public BenchMode Mode = BenchMode.Idle;
		public int Units = 24;
		public float WarmupSeconds = 3f;
		public float MeasureSeconds = 20f;
		public string OutputPath;
		public bool CpuSampler;
		public bool AllocSampler;
		public string Commit;
		public string BuildId;
		public int Hud = -1;
	}

	private sealed class FrameMetrics
	{
		public readonly List<float> FrameMs = new List<float>(4096);
		public readonly List<float> CpuMs = new List<float>(4096);
		public readonly List<float> GpuMs = new List<float>(4096);
		public readonly List<float> MainThreadMs = new List<float>(4096);
		public readonly List<float> RenderThreadMs = new List<float>(4096);
		public readonly List<float> PresentWaitMs = new List<float>(4096);
	}

	private readonly FrameTiming[] m_FrameTimings = new FrameTiming[1];
	private readonly List<GameObject> m_Spawned = new List<GameObject>(128);
	private readonly List<ShooterPair> m_Shooters = new List<ShooterPair>(64);
	private readonly List<GameObject> m_Targets = new List<GameObject>(64);
	private readonly StringBuilder m_Json = new StringBuilder(16384);
	private bool m_LoadoutHasWeapon;
	private int m_ArmedUnitsBefore;
	private int m_ArmedUnitsAfter;
	private int m_AliveUnitsBefore;
	private int m_AliveUnitsAfter;
	private int m_InvulnerableUnitsBefore;
	private int m_InvulnerableUnitsAfter;
	private bool m_HudEnabled;
	private int m_SpawnMs;
	private int m_SquadCount;
	private int m_OverlayCards;
	private bool m_OverlayInitialized;

	private RunConfig m_Config;
	private FrameMetrics m_Metrics;
	private long m_GcBefore;
	private long m_GcAfter;
	private long m_MemBefore;
	private long m_MemAfter;
	private int m_ActiveSmrBefore;
	private int m_ActiveSmrAfter;
	private int m_ActiveMaterialsBefore;
	private int m_ActiveMaterialsAfter;
	private int m_ActiveVerticesBefore;
	private int m_ActiveVerticesAfter;
	private int m_ShadowCastersBefore;
	private int m_ShadowCastersAfter;
	private float m_NextMoveOrderTime;
	private float m_NextCombatReapplyTime;
	private int m_MovePhase;
	private int m_ShotsBefore;
	private int m_ShotsAfter;
	private int m_ActiveShootersAfter;
	private readonly int[] m_ShotAttemptCounts =
		new int[Enum.GetValues(typeof(WeaponShotAttemptResult)).Length];

	private struct ShooterPair
	{
		public Transform Target;
		public TargetSelector Selector;
		public UnitWeaponFireController Fire;
		public UnitWeaponRuntime Runtime;
	}

	private void Awake()
	{
		DontDestroyOnLoad(gameObject);
		m_Config = ParseConfig();
	}

	private void Start()
	{
		StartCoroutine(Run());
	}

	private System.Collections.IEnumerator Run()
	{
		Application.targetFrameRate = 0;
		QualitySettings.vSyncCount = 0;
		QualitySettings.SetQualityLevel(1, true);
		Application.runInBackground = true;

		PerformanceIsolation.DisableActionLog = true;
		PerformanceIsolation.DisableDebugDraw = true;
		PerformanceIsolation.DisableRuntimeImgui = true;
		PerformanceIsolation.CpuSampler = m_Config.CpuSampler;
		PerformanceIsolation.AllocSampler = m_Config.AllocSampler;
		m_HudEnabled = m_Config.Hud >= 0
			? m_Config.Hud != 0
			: m_Config.Mode == BenchMode.FullFrameCombat;
		SetupSquadHud(m_HudEnabled);

		yield return null;
		yield return null;

		float spawnStart = Time.realtimeSinceStartup;
		bool spawned = SpawnUnits();
		m_SpawnMs = Mathf.RoundToInt((Time.realtimeSinceStartup - spawnStart) * 1000f);
		if (!spawned)
		{
			Debug.LogError("[PerfBench] spawn failed; see previous errors");
			Application.Quit(1);
			yield break;
		}

		FrameCamera();

		if (m_Config.WarmupSeconds > 0f)
			yield return new WaitForSecondsRealtime(m_Config.WarmupSeconds);

		BeginMeasurement();

		float measureStart = Time.realtimeSinceStartup;
		while (Time.realtimeSinceStartup - measureStart < m_Config.MeasureSeconds)
		{
			SampleFrame();
			if (m_Config.Mode == BenchMode.Combat)
				DriveCombatShots();

			float elapsed = Time.realtimeSinceStartup - measureStart;
			if (m_Config.Mode == BenchMode.Move && Time.realtimeSinceStartup >= m_NextMoveOrderTime)
			{
				IssueMoveOrders(elapsed);
				m_NextMoveOrderTime = Time.realtimeSinceStartup + 5f;
			}
			else if (m_Config.Mode == BenchMode.Combat && Time.realtimeSinceStartup >= m_NextCombatReapplyTime)
			{
				ReapplyCombatTargets();
				m_NextCombatReapplyTime = Time.realtimeSinceStartup + 2f;
			}
			else if (IsAiCombatMode() && Time.realtimeSinceStartup >= m_NextCombatReapplyTime)
			{
				ReapplyAiTargets();
				m_NextCombatReapplyTime = Time.realtimeSinceStartup + 2f;
			}

			yield return null;
		}

		EndMeasurement();
		WriteResult();
		Debug.Log("[PerfBench] done: " + m_Config.OutputPath);

		yield return new WaitForSecondsRealtime(0.5f);
		Application.Quit();
	}

	private RunConfig ParseConfig()
	{
		RunConfig config = new RunConfig();
		string mode = GetArgValue("-perfBenchMode");
		if (!string.IsNullOrEmpty(mode) &&
		    Enum.TryParse(mode, true, out BenchMode parsedMode))
		{
			config.Mode = parsedMode;
		}

		config.Units = Mathf.Max(1, GetIntArg("-perfBenchUnits", config.Units));
		config.WarmupSeconds = Mathf.Max(0f, GetFloatArg("-perfBenchWarmup", config.WarmupSeconds));
		config.MeasureSeconds = Mathf.Max(1f, GetFloatArg("-perfBenchMeasure", config.MeasureSeconds));
		config.OutputPath = GetArgValue("-perfBenchOutput");
		if (string.IsNullOrEmpty(config.OutputPath))
			config.OutputPath = Path.Combine(Directory.GetCurrentDirectory(), "perf_bench_result.json");
		config.OutputPath = config.OutputPath.Trim('"');
		int legacySamplers = GetIntArg("-perfBenchSamplers", 0);
		config.CpuSampler = GetIntArg("-perfBenchCpuSampler", legacySamplers) != 0;
		config.AllocSampler = GetIntArg("-perfBenchAllocSampler", legacySamplers) != 0;
		config.Hud = GetIntArg("-perfBenchHud", -1);
		string commit = GetArgValue("-perfBenchCommit");
		config.Commit = commit != null ? commit.Trim().Trim('"') : string.Empty;
		string buildId = GetArgValue("-perfBenchBuildId");
		config.BuildId = buildId != null ? buildId.Trim().Trim('"') : string.Empty;
		return config;
	}

	private bool SpawnUnits()
	{
		GameObject template = FindUnitTemplate();
		if (template == null)
		{
			Debug.LogError("[PerfBench] no inactive UnitFactionConfigurator template in scene");
			return false;
		}

		UnitSpawnLoadout loadout = BuildStarterLoadout(template);
		m_LoadoutHasWeapon = loadout.MainHandWeapon != null;
		if (!m_LoadoutHasWeapon)
			Debug.LogWarning("[PerfBench] template starter loadout has no weapon; units will be unarmed");

		bool aiCombat = IsAiCombatMode();
		bool combat = m_Config.Mode == BenchMode.Combat;
		int shooters = combat
			? Mathf.Max(1, m_Config.Units / 2)
			: aiCombat ? Mathf.Max(1, (m_Config.Units + 1) / 2) : m_Config.Units;
		int targets = combat
			? Mathf.Max(1, m_Config.Units - shooters)
			: aiCombat ? Mathf.Max(0, m_Config.Units - shooters) : 0;
		int units = combat || aiCombat ? shooters + targets : m_Config.Units;

		float spacing = 2.5f;

		for (int i = 0; i < units; i++)
		{
			bool isTarget = combat && i < targets;
			bool isAiEnemy = aiCombat && i >= shooters;
			int sideIndex = isTarget
				? i
				: combat ? i - targets : isAiEnemy ? i - shooters : i;
			int sideCount = isTarget ? targets : isAiEnemy ? targets : shooters;

			Vector3 position;
			Quaternion rotation;
			if (combat || aiCombat)
			{
				// One clear row per side: no friendly shooter blocks the next
				// shooter's line of fire, and every shooter sees its own target.
				float rowSpacing = Mathf.Min(spacing, 48f / Mathf.Max(1, sideCount - 1));
				float sideX = (sideIndex - (sideCount - 1) * 0.5f) * rowSpacing;
				bool enemyRow = isTarget || isAiEnemy;
				position = new Vector3(sideX, 0f, enemyRow ? 12f : -12f);
				rotation = enemyRow
					? Quaternion.LookRotation(new Vector3(0f, 0f, -1f))
					: Quaternion.LookRotation(new Vector3(0f, 0f, 1f));
			}
			else
			{
				int sideColumns = Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max(1, sideCount) * 1.5f));
				int row = sideIndex / sideColumns;
				int col = sideIndex % sideColumns;
				int rows = Mathf.CeilToInt((float)sideCount / sideColumns);
				float halfWidth = (sideColumns - 1) * spacing * 0.5f;
				float halfDepth = (rows - 1) * spacing * 0.5f;
				position = new Vector3(
					col * spacing - halfWidth,
					0f,
					row * spacing - halfDepth);
				rotation = Quaternion.LookRotation(new Vector3(0f, 0f, 1f));
			}

			if (NavMesh.SamplePosition(position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
				position = hit.position;

			GameObject unit = Instantiate(template, position, rotation);
			unit.name = (isTarget ? "PerfTarget_" : isAiEnemy ? "PerfEnemy_" : "PerfUnit_") + i;
			unit.SetActive(true);
			m_Spawned.Add(unit);

			UnitFactionConfigurator configurator = unit.GetComponentInChildren<UnitFactionConfigurator>(true);
			if (configurator == null)
			{
				Debug.LogError("[PerfBench] clone has no UnitFactionConfigurator");
				return false;
			}

			UnitTeamId team = isTarget || isAiEnemy ? UnitTeamId.Enemy : UnitTeamId.Player;
			configurator.Configure(new UnitSpawnConfig(team, loadout, true));
			configurator.ApplyConfiguration();

			if (isTarget)
			{
				MakeTargetInvulnerable(unit);
				m_Targets.Add(unit);
			}
			else if (combat)
			{
				UnitWeaponReadyHandsLayer readyHands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
				readyHands?.ApplyDefaultEquippedPose();

				int shooterIndex = i - targets;
				Transform target = m_Targets.Count > 0
					? m_Targets[shooterIndex % m_Targets.Count].transform
					: null;
				if (target == null)
				{
					Debug.LogError("[PerfBench] combat shooter has no target");
					return false;
				}

				TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
				UnitWeaponFireController fire = unit.GetComponentInChildren<UnitWeaponFireController>(true);
				if (selector != null && fire != null)
				{
					UnitWeaponRuntime weaponRuntime = unit.GetComponentInChildren<UnitWeaponRuntime>(true);
					weaponRuntime?.SetSelectedFireMode(WeaponFireMode.FullAuto);
					// Harness seam: measure sustained fire, not visual barrel convergence or weapon ready pose.
					fire.RequireBarrelAlignedToFire = false;
					fire.RequireVisibleTarget = false;
					fire.RequireReady = false;
					selector.SetSelectedTargetForDiagnostics(target, target.position + Vector3.up * 1.2f);
					m_Shooters.Add(new ShooterPair
					{
						Target = target,
						Selector = selector,
						Fire = fire,
						Runtime = weaponRuntime
					});
				}
			}
			else if (aiCombat)
			{
				UnitWeaponReadyHandsLayer readyHands = unit.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
				readyHands?.ApplyDefaultEquippedPose();

				UnitWeaponFireController fire = unit.GetComponentInChildren<UnitWeaponFireController>(true);
				TargetSelector selector = unit.GetComponentInChildren<TargetSelector>(true);
				UnitWeaponRuntime weaponRuntime = unit.GetComponentInChildren<UnitWeaponRuntime>(true);
				weaponRuntime?.SetSelectedFireMode(WeaponFireMode.FullAuto);
				if (selector != null && fire != null)
				{
					m_Shooters.Add(new ShooterPair
					{
						Selector = selector,
						Fire = fire,
						Runtime = weaponRuntime
					});
				}
			}
		}

		if (aiCombat)
			PrepareAiCombat();
		if (m_HudEnabled)
			CreateHudSquads();

		Debug.Log($"[PerfBench] spawned={m_Spawned.Count} mode={m_Config.Mode} units={m_Config.Units} shooters={m_Shooters.Count} targets={m_Targets.Count}");
		return true;
	}

	private bool IsAiCombatMode()
	{
		return m_Config.Mode == BenchMode.AiCombat || m_Config.Mode == BenchMode.FullFrameCombat;
	}

	private void SetupSquadHud(bool _enabled)
	{
		SquadSystem system = SquadSystem.Instance;
		if (system == null && _enabled)
			system = SquadSystem.EnsureExists();
		if (system == null)
			return;

		if (_enabled)
		{
			SquadCombatOverlayController.EnsureExists();
			return;
		}

		SquadCombatOverlayController overlay =
			system.GetComponentInChildren<SquadCombatOverlayController>(true);
		if (overlay != null)
			Destroy(overlay.gameObject);
		SquadAvailabilityWatcher watcher = system.GetComponent<SquadAvailabilityWatcher>();
		if (watcher != null)
			watcher.enabled = false;
	}

	private void CreateHudSquads()
	{
		SquadSystem system = SquadSystem.Instance;
		if (system == null || system.Commands == null)
			return;
		int maxUnits = system.Rules != null ? Mathf.Max(1, system.Rules.MaxUnitsPerSquad) : 9;
		List<UnitId> ids = new List<UnitId>(maxUnits);
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			UnitTeam team = unit.GetComponentInChildren<UnitTeam>(true);
			if (team == null || team.Team != UnitTeamId.Player)
				continue;
			RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
			if (member == null)
				continue;
			ids.Add(system.EnsureUnitId(member));
			if (ids.Count >= maxUnits)
			{
				ExecuteCreateSquad(system, ids);
				ids.Clear();
			}
		}
		if (ids.Count > 0)
			ExecuteCreateSquad(system, ids);
	}

	private void ExecuteCreateSquad(SquadSystem _system, List<UnitId> _ids)
	{
		SquadOperationResult result = _system.Commands.Execute(SquadOperationRequest.CreateSquad(_ids));
		if (result.IsSuccess)
		{
			m_SquadCount++;
			return;
		}
		Debug.LogWarning("[PerfBench] CreateSquad failed: status=" + result.Status +
			" issues=" + (result.Validation != null ? result.Validation.IssueCount : 0));
	}

	private void PrepareAiCombat()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
			if (ai == null)
				continue;
			// Measurement-only: keep the autonomous firefight alive for the whole
			// measurement window (no deaths) while perception/AI/fire stay real.
			MakeUnitInvulnerable(unit);
			// Бенчмарк намеренно нагружает полный автономный AI обеими сторонами.
			ai.ConfigureControlMode(UnitAIControlMode.Enemy);
			ai.enabled = true;
			ai.EnsureStarted();
			ai.EnsureImmediateThreatSource();
		}

		UseOfForceSideCommands.Apply(UnitTeamId.Player, UseOfForceLevel.FullEngagement);
		UseOfForceSideCommands.Apply(UnitTeamId.Enemy, UseOfForceLevel.FullEngagement);
		ReapplyAiTargets();
	}

	private void ReapplyAiTargets()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
			if (health != null && health.IsDead)
				continue;
			UnitAIController ai = unit.GetComponentInChildren<UnitAIController>(true);
			if (ai == null || !ai.isActiveAndEnabled)
				continue;
			if (ai.CurrentState == UnitAIState.Attack || ai.CurrentState == UnitAIState.Defense)
				continue;
			if (!TryFindAiTarget(unit, out Transform target))
				continue;
			ai.SetAttack(target.position, target);
		}
	}

	private bool TryFindAiTarget(GameObject _unit, out Transform _target)
	{
		_target = null;
		UnitTeam team = _unit.GetComponentInChildren<UnitTeam>(true);
		if (team == null)
			return false;

		float best = float.MaxValue;
		Vector3 position = _unit.transform.position;
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject candidate = m_Spawned[i];
			if (candidate == null || candidate == _unit)
				continue;
			UnitTeam candidateTeam = candidate.GetComponentInChildren<UnitTeam>(true);
			if (candidateTeam == null || !UnitTeam.AreHostile(team, candidateTeam))
				continue;
			UnitHealth health = candidate.GetComponentInChildren<UnitHealth>(true);
			if (health != null && health.IsDead)
				continue;
			float sqr = (candidate.transform.position - position).sqrMagnitude;
			if (sqr >= best)
				continue;
			best = sqr;
			_target = candidate.transform;
		}

		return _target != null;
	}

	private static GameObject FindUnitTemplate()
	{
		UnitFactionConfigurator[] configs = UnityEngine.Object.FindObjectsByType<UnitFactionConfigurator>(
			FindObjectsInactive.Include,
			FindObjectsSortMode.None);

		GameObject fallback = null;
		for (int i = 0; i < configs.Length; i++)
		{
			UnitFactionConfigurator config = configs[i];
			if (config == null)
				continue;

			GameObject root = config.transform.root.gameObject;
			if (root.activeInHierarchy)
				continue;

			fallback ??= root;
			CharacterInventoryStarterLoadout starter =
				root.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
			if (starter != null)
			{
				if (StarterHasWeapon(starter))
					return root;
			}
		}

		return fallback;
	}

	private static bool StarterHasWeapon(CharacterInventoryStarterLoadout _starter)
	{
		FieldInfo field = typeof(CharacterInventoryStarterLoadout).GetField(
			"m_WeaponItem",
			BindingFlags.NonPublic | BindingFlags.Instance);
		return field != null && field.GetValue(_starter) as ItemDefinition != null;
	}

	private static UnitSpawnLoadout BuildStarterLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		if (starter == null)
			return new UnitSpawnLoadout();

		Type type = starter.GetType();
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		ItemDefinition weapon = type.GetField("m_WeaponItem", flags)?.GetValue(starter) as ItemDefinition;
		ItemDefinition mag = type.GetField("m_MagazineItem", flags)?.GetValue(starter) as ItemDefinition;
		AmmoDefinition ammo = type.GetField("m_AmmoForMagazines", flags)?.GetValue(starter) as AmmoDefinition;
		int spares = 2;
		object spareObj = type.GetField("m_SpareLoadedMagazinesInBag", flags)?.GetValue(starter);
		if (spareObj is int spareCount)
			spares = spareCount;

		ItemDefinition[] bagMags = new ItemDefinition[Mathf.Max(0, spares)];
		for (int i = 0; i < bagMags.Length; i++)
			bagMags[i] = mag;

		return new UnitSpawnLoadout(
			weapon,
			null,
			null,
			bagMags,
			Array.Empty<ItemDefinition>(),
			ammo,
			-1,
			true);
	}

	private static void MakeTargetInvulnerable(GameObject _target)
	{
		DamageableTarget[] damageables = _target.GetComponentsInChildren<DamageableTarget>(true);
		for (int i = 0; i < damageables.Length; i++)
			damageables[i].SetInvulnerable(true);

		InjuryResolver[] resolvers = _target.GetComponentsInChildren<InjuryResolver>(true);
		for (int i = 0; i < resolvers.Length; i++)
			resolvers[i].enabled = false;

		DetectionProcessor[] processors = _target.GetComponentsInChildren<DetectionProcessor>(true);
		for (int i = 0; i < processors.Length; i++)
			processors[i].enabled = false;
	}

	private static void MakeUnitInvulnerable(GameObject _unit)
	{
		DamageableTarget[] damageables = _unit.GetComponentsInChildren<DamageableTarget>(true);
		for (int i = 0; i < damageables.Length; i++)
			damageables[i].SetInvulnerable(true);
	}

	private void FrameCamera()
	{
		Camera camera = Camera.main;
		if (camera == null)
			return;

		int units = Mathf.Max(1, m_Config.Units);
		float span = Mathf.Max(20f, Mathf.Sqrt(units) * 5f);
		float height = Mathf.Max(22f, span * 1.1f);
		camera.transform.position = new Vector3(0f, height, -height * 1.15f);
		camera.transform.LookAt(new Vector3(0f, 0f, 0f));
	}

	private void BeginMeasurement()
	{
		PerfDiagWork.Reset();
		if (m_Config.CpuSampler)
			PerfDiagCpu.Reset();
		if (m_Config.AllocSampler)
			PerfDiagAlloc.Reset();

		m_Metrics = new FrameMetrics();
		m_ArmedUnitsBefore = CountArmedUnits();
		m_AliveUnitsBefore = CountAliveUnits();
		m_InvulnerableUnitsBefore = CountInvulnerableUnits();
		Array.Clear(m_ShotAttemptCounts, 0, m_ShotAttemptCounts.Length);
		m_ShotsBefore = SumShots();
		m_GcBefore = GC.GetTotalMemory(false);
		m_MemBefore = Profiler.GetTotalAllocatedMemoryLong();
		CollectRendererStats(
			out m_ActiveSmrBefore,
			out m_ActiveMaterialsBefore,
			out m_ActiveVerticesBefore,
			out m_ShadowCastersBefore);

		if (m_Config.Mode == BenchMode.Move)
		{
			IssueMoveOrders(0f);
			m_NextMoveOrderTime = Time.realtimeSinceStartup + 5f;
		}
		else if (m_Config.Mode == BenchMode.Combat)
		{
			ReapplyCombatTargets();
			m_NextCombatReapplyTime = Time.realtimeSinceStartup + 2f;
		}
		else if (IsAiCombatMode())
		{
			ReapplyAiTargets();
			m_NextCombatReapplyTime = Time.realtimeSinceStartup + 2f;
		}
	}

	private void EndMeasurement()
	{
		m_ShotsAfter = SumShots();
		m_ActiveShootersAfter = CountActiveShooters();
		m_ArmedUnitsAfter = CountArmedUnits();
		m_AliveUnitsAfter = CountAliveUnits();
		m_InvulnerableUnitsAfter = CountInvulnerableUnits();
		CaptureHudStats();
		m_GcAfter = GC.GetTotalMemory(false);
		m_MemAfter = Profiler.GetTotalAllocatedMemoryLong();
		CollectRendererStats(
			out m_ActiveSmrAfter,
			out m_ActiveMaterialsAfter,
			out m_ActiveVerticesAfter,
			out m_ShadowCastersAfter);
	}

	private void SampleFrame()
	{
		m_Metrics.FrameMs.Add(Time.unscaledDeltaTime * 1000f);

		FrameTimingManager.CaptureFrameTimings();
		uint count = FrameTimingManager.GetLatestTimings(1, m_FrameTimings);
		if (count > 0)
		{
			FrameTiming timing = m_FrameTimings[0];
			if (timing.cpuFrameTime > 0d)
				m_Metrics.CpuMs.Add((float)timing.cpuFrameTime);
			if (timing.gpuFrameTime > 0d)
				m_Metrics.GpuMs.Add((float)timing.gpuFrameTime);
			if (timing.cpuMainThreadFrameTime > 0d)
				m_Metrics.MainThreadMs.Add((float)timing.cpuMainThreadFrameTime);
			if (timing.cpuRenderThreadFrameTime > 0d)
				m_Metrics.RenderThreadMs.Add((float)timing.cpuRenderThreadFrameTime);
			if (timing.cpuMainThreadPresentWaitTime > 0d)
				m_Metrics.PresentWaitMs.Add((float)timing.cpuMainThreadPresentWaitTime);
		}
	}

	private void IssueMoveOrders(float _elapsed)
	{
		m_MovePhase++;
		float targetZ = m_MovePhase % 2 == 0 ? -18f : 18f;
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;

			RtsUnitMember member = unit.GetComponentInChildren<RtsUnitMember>(true);
			if (member == null || !member.isActiveAndEnabled)
				continue;

			Vector3 position = unit.transform.position;
			Vector3 destination = new Vector3(
				Mathf.Clamp(-position.x + Mathf.Sin(i * 1.7f) * 4f, -24f, 24f),
				0f,
				targetZ + (i % 4) * 1.5f);
			if (NavMesh.SamplePosition(destination, out NavMeshHit hit, 8f, NavMesh.AllAreas))
				destination = hit.position;

			member.IssueMoveOrder(destination, UnitClickToMove.MoveTier.Run);
		}
	}

	private void ReapplyCombatTargets()
	{
		for (int i = 0; i < m_Shooters.Count; i++)
		{
			ShooterPair pair = m_Shooters[i];
			if (pair.Target == null || pair.Selector == null || pair.Fire == null)
				continue;

			pair.Selector.SetSelectedTargetForDiagnostics(
				pair.Target,
				pair.Target.position + Vector3.up * 1.2f);
		}
	}

	private void DriveCombatShots()
	{
		for (int i = 0; i < m_Shooters.Count; i++)
		{
			ShooterPair pair = m_Shooters[i];
			if (pair.Target == null || pair.Fire == null)
				continue;

			pair.Selector?.SetSelectedTargetForDiagnostics(
				pair.Target,
				pair.Target.position + Vector3.up * 1.2f);
			pair.Runtime?.SetAimProgress(1f);
			WeaponShotAttemptResult result = pair.Fire.TryFireSingleShot();
			int resultIndex = (int)result;
			if (resultIndex >= 0 && resultIndex < m_ShotAttemptCounts.Length)
				m_ShotAttemptCounts[resultIndex]++;
		}
	}

	private int SumShots()
	{
		int shots = 0;
		for (int i = 0; i < m_Shooters.Count; i++)
		{
			UnitWeaponFireController fire = m_Shooters[i].Fire;
			if (fire != null)
				shots += fire.DebugSuccessfulShotCountForDiagnostics;
		}

		return shots;
	}

	private int CountActiveShooters()
	{
		int active = 0;
		for (int i = 0; i < m_Shooters.Count; i++)
		{
			UnitWeaponFireController fire = m_Shooters[i].Fire;
			if (fire != null && fire.IsFiringCommandActive)
				active++;
		}

		return active;
	}

	private void CaptureHudStats()
	{
		m_OverlayInitialized = false;
		m_OverlayCards = 0;
		SquadSystem system = SquadSystem.Instance;
		if (system == null)
			return;
		SquadCombatOverlayController overlay =
			system.GetComponentInChildren<SquadCombatOverlayController>(true);
		if (overlay == null)
			return;
		m_OverlayInitialized = overlay.IsInitialized;
		m_OverlayCards = overlay.BuiltCardCount;
	}

	private int CountAliveUnits()
	{
		int alive = 0;
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			UnitHealth health = unit.GetComponentInChildren<UnitHealth>(true);
			if (health != null && !health.IsDead)
				alive++;
		}

		return alive;
	}

	private int CountInvulnerableUnits()
	{
		int invulnerable = 0;
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			DamageableTarget[] targets = unit.GetComponentsInChildren<DamageableTarget>(true);
			for (int t = 0; t < targets.Length; t++)
			{
				if (targets[t] != null && targets[t].IsInvulnerable)
				{
					invulnerable++;
					break;
				}
			}
		}

		return invulnerable;
	}

	private int CountArmedUnits()
	{
		int armed = 0;
		for (int i = 0; i < m_Spawned.Count; i++)
		{
			GameObject unit = m_Spawned[i];
			if (unit == null)
				continue;
			UnitEquipment equipment = unit.GetComponentInChildren<UnitEquipment>(true);
			if (equipment != null && equipment.EquippedDefinition != null)
				armed++;
		}

		return armed;
	}

	private static void CollectRendererStats(
		out int _skinnedRenderers,
		out int _materials,
		out int _vertices,
		out int _shadowCasters)
	{
		SkinnedMeshRenderer[] renderers = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(
			FindObjectsInactive.Exclude,
			FindObjectsSortMode.None);

		_skinnedRenderers = 0;
		_materials = 0;
		_vertices = 0;
		_shadowCasters = 0;

		for (int i = 0; i < renderers.Length; i++)
		{
			SkinnedMeshRenderer renderer = renderers[i];
			if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
				continue;

			_skinnedRenderers++;
			_materials += renderer.sharedMaterials != null ? renderer.sharedMaterials.Length : 0;
			_vertices += renderer.sharedMesh != null ? renderer.sharedMesh.vertexCount : 0;
			if (renderer.shadowCastingMode != ShadowCastingMode.Off)
				_shadowCasters++;
		}
	}

	private void WriteResult()
	{
		if (m_Metrics == null)
			return;

		m_Json.Clear();
		m_Json.Append("{\n");
		AppendString("date", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
		AppendString("unityVersion", Application.unityVersion);
		AppendString("deviceName", SystemInfo.graphicsDeviceName);
		AppendString("deviceType", SystemInfo.graphicsDeviceType.ToString());
		AppendString("processor", SystemInfo.processorType);
		AppendNumber("processorCount", SystemInfo.processorCount);
		AppendNumber("systemMemoryMB", SystemInfo.systemMemorySize);
		AppendNumber("graphicsMemoryMB", SystemInfo.graphicsMemorySize);
		AppendString("operatingSystem", SystemInfo.operatingSystem);
		AppendString("applicationVersion", Application.version);
		AppendString("buildGuid", Application.buildGUID);
		AppendNumber("isEditor", Application.isEditor ? 1 : 0);
		AppendString("commit", m_Config.Commit);
		AppendString("buildId", m_Config.BuildId);
		AppendString("scene", SceneManager.GetActiveScene().path);
		AppendString("mode", m_Config.Mode.ToString());
		AppendNumber("unitsRequested", m_Config.Units);
		AppendNumber("unitsSpawned", m_Spawned.Count);
		AppendNumber("shooters", m_Shooters.Count);
		AppendNumber("targets", m_Targets.Count);
		AppendNumber("loadoutHasWeapon", m_LoadoutHasWeapon ? 1 : 0);
		AppendNumber("armedUnitsBefore", m_ArmedUnitsBefore);
		AppendNumber("armedUnitsAfter", m_ArmedUnitsAfter);
		AppendNumber("aliveUnitsBefore", m_AliveUnitsBefore);
		AppendNumber("aliveUnitsAfter", m_AliveUnitsAfter);
		AppendNumber("invulnerableUnitsBefore", m_InvulnerableUnitsBefore);
		AppendNumber("invulnerableUnitsAfter", m_InvulnerableUnitsAfter);
		AppendNumber("hudEnabled", m_HudEnabled ? 1 : 0);
		AppendNumber("squadCount", m_SquadCount);
		AppendNumber("squadOverlayInitialized", m_OverlayInitialized ? 1 : 0);
		AppendNumber("overlayCards", m_OverlayCards);
		AppendNumber("spawnMs", m_SpawnMs);
		AppendNumber("shotsBefore", m_ShotsBefore);
		AppendNumber("shotsAfter", m_ShotsAfter);
		AppendNumber("shotsFired", m_ShotsAfter - m_ShotsBefore);
		AppendNumber("activeShootersAfter", m_ActiveShootersAfter);
		for (int i = 0; i < m_ShotAttemptCounts.Length; i++)
			AppendNumber("attempt_" + (WeaponShotAttemptResult)i, m_ShotAttemptCounts[i]);
		AppendNumber("warmupSec", m_Config.WarmupSeconds);
		AppendNumber("measureSec", m_Config.MeasureSeconds);
		AppendNumber("samplers", (m_Config.CpuSampler || m_Config.AllocSampler) ? 1 : 0);
		AppendNumber("cpuSampler", m_Config.CpuSampler ? 1 : 0);
		AppendNumber("allocSampler", m_Config.AllocSampler ? 1 : 0);
		AppendNumber("screenWidth", Screen.width);
		AppendNumber("screenHeight", Screen.height);
		int qualityLevel = QualitySettings.GetQualityLevel();
		string[] qualityNames = QualitySettings.names;
		AppendNumber("qualityLevel", qualityLevel);
		AppendString("qualityName", qualityNames != null && qualityLevel >= 0 && qualityLevel < qualityNames.Length
			? qualityNames[qualityLevel]
			: "unknown");
		AppendNumber("targetFrameRate", Application.targetFrameRate);
		AppendNumber("vSyncCount", QualitySettings.vSyncCount);
		AppendNumber("frames", m_Metrics.FrameMs.Count);

		AppendStats("frameMs", m_Metrics.FrameMs);
		AppendStats("cpuMs", m_Metrics.CpuMs);
		AppendStats("gpuMs", m_Metrics.GpuMs);
		AppendStats("mainThreadMs", m_Metrics.MainThreadMs);
		AppendStats("renderThreadMs", m_Metrics.RenderThreadMs);
		AppendStats("presentWaitMs", m_Metrics.PresentWaitMs);

		AppendNumber("gcBefore", m_GcBefore);
		AppendNumber("gcAfter", m_GcAfter);
		AppendNumber("gcDeltaPerFrame", m_Metrics.FrameMs.Count > 0
			? (float)(m_GcAfter - m_GcBefore) / m_Metrics.FrameMs.Count
			: 0f);
		AppendNumber("memoryBefore", m_MemBefore);
		AppendNumber("memoryAfter", m_MemAfter);
		AppendNumber("activeSkinnedRenderersBefore", m_ActiveSmrBefore);
		AppendNumber("activeSkinnedRenderersAfter", m_ActiveSmrAfter);
		AppendNumber("activeMaterialsBefore", m_ActiveMaterialsBefore);
		AppendNumber("activeMaterialsAfter", m_ActiveMaterialsAfter);
		AppendNumber("activeVerticesBefore", m_ActiveVerticesBefore);
		AppendNumber("activeVerticesAfter", m_ActiveVerticesAfter);
		AppendNumber("activeShadowCastersBefore", m_ShadowCastersBefore);
		AppendNumber("activeShadowCastersAfter", m_ShadowCastersAfter);

		AppendBucketObjects();
		AppendWorkObject();
		m_Json.Append("  \"schemaVersion\": 2\n");
		m_Json.Append("}\n");

		try
		{
			string directory = Path.GetDirectoryName(m_Config.OutputPath);
			if (!string.IsNullOrEmpty(directory))
				Directory.CreateDirectory(directory);
			File.WriteAllText(m_Config.OutputPath, m_Json.ToString());
		}
		catch (Exception exception)
		{
			Debug.LogError("[PerfBench] failed to write " + m_Config.OutputPath + ": " + exception);
		}
	}

	private void AppendBucketObjects()
	{
		int frames = m_Metrics.FrameMs.Count > 0 ? m_Metrics.FrameMs.Count : 1;
		m_Json.Append("  \"cpuBuckets\": {");
		if (m_Config.CpuSampler)
		{
			bool first = true;
			for (int i = 0; i < PerfDiagBucket.Count; i++)
			{
				int calls = PerfDiagCpu.GetCalls(i);
				double ms = PerfDiagCpu.GetMs(i);
				if (calls <= 0 && ms <= 0d)
					continue;
				if (!first)
					m_Json.Append(",");
				first = false;
				m_Json.Append("\"").Append(PerfDiagBucket.Names[i]).Append("\":{");
				m_Json.Append("\"calls\":").Append(calls);
				m_Json.Append(",\"msTotal\":").Append(FormatDouble(ms));
				m_Json.Append(",\"msPerFrame\":").Append(FormatDouble(ms / frames));
				m_Json.Append(",\"msPerCall\":").Append(FormatDouble(calls > 0 ? ms / calls : 0d));
				m_Json.Append("}");
			}
		}
		m_Json.Append("},\n");

		m_Json.Append("  \"allocBuckets\": {");
		if (m_Config.AllocSampler)
		{
			bool first = true;
			for (int i = 0; i < PerfDiagBucket.Count; i++)
			{
				int calls = PerfDiagAlloc.GetCalls(i);
				long bytes = PerfDiagAlloc.GetBytes(i);
				int events = PerfDiagAlloc.GetEvents(i);
				if (calls <= 0 && bytes <= 0 && events <= 0)
					continue;
				if (!first)
					m_Json.Append(",");
				first = false;
				m_Json.Append("\"").Append(PerfDiagBucket.Names[i]).Append("\":{");
				m_Json.Append("\"calls\":").Append(calls);
				m_Json.Append(",\"bytesTotal\":").Append(bytes);
				m_Json.Append(",\"bytesPerFrame\":").Append(FormatDouble((double)bytes / frames));
				m_Json.Append(",\"events\":").Append(events);
				m_Json.Append(",\"eventsPerFrame\":").Append(FormatDouble((double)events / frames));
				m_Json.Append("}");
			}
		}
		m_Json.Append("},\n");
	}

	private void AppendWorkObject()
	{
		m_Json.Append("  \"work\": ");
		PerfDiagWork.AppendJson(m_Json, m_Metrics.FrameMs.Count, m_Config.MeasureSeconds);
		m_Json.Append(",\n");
	}

	private static string FormatDouble(double _value)
	{
		return _value.ToString("F3", CultureInfo.InvariantCulture);
	}

	private void AppendStats(string _name, List<float> _values)
	{
		m_Json.Append("  \"").Append(_name).Append("\": {");
		if (_values == null || _values.Count == 0)
		{
			m_Json.Append("\"samples\": 0},\n");
			return;
		}

		var sorted = new List<float>(_values);
		sorted.Sort();
		float sum = 0f;
		for (int i = 0; i < sorted.Count; i++)
			sum += sorted[i];

		m_Json.Append("\"samples\": ").Append(sorted.Count);
		m_Json.Append(", \"avg\": ").Append(Format(sorted.Count > 0 ? sum / sorted.Count : 0f));
		m_Json.Append(", \"p50\": ").Append(Format(Percentile(sorted, 0.50f)));
		m_Json.Append(", \"p95\": ").Append(Format(Percentile(sorted, 0.95f)));
		m_Json.Append(", \"p99\": ").Append(Format(Percentile(sorted, 0.99f)));
		m_Json.Append(", \"max\": ").Append(Format(sorted[sorted.Count - 1]));
		m_Json.Append("},\n");
	}

	private static float Percentile(List<float> _sorted, float _percentile)
	{
		if (_sorted.Count == 0)
			return 0f;
		int index = Mathf.Clamp(Mathf.CeilToInt(_sorted.Count * _percentile) - 1, 0, _sorted.Count - 1);
		return _sorted[index];
	}

	private void AppendString(string _name, string _value)
	{
		m_Json.Append("  \"").Append(_name).Append("\": \"").Append(JsonEscape(_value)).Append("\",\n");
	}

	private void AppendNumber(string _name, float _value)
	{
		m_Json.Append("  \"").Append(_name).Append("\": ").Append(Format(_value)).Append(",\n");
	}

	private void AppendNumber(string _name, int _value)
	{
		m_Json.Append("  \"").Append(_name).Append("\": ").Append(_value).Append(",\n");
	}

	private void AppendNumber(string _name, long _value)
	{
		m_Json.Append("  \"").Append(_name).Append("\": ").Append(_value).Append(",\n");
	}

	private static string Format(float _value)
	{
		return _value.ToString("F3", CultureInfo.InvariantCulture);
	}

	private static string JsonEscape(string _value)
	{
		if (string.IsNullOrEmpty(_value))
			return string.Empty;
		return _value
			.Replace("\\", "\\\\")
			.Replace("\"", "\\\"")
			.Replace("\r", "")
			.Replace("\n", "\\n");
	}

	private static string GetArgValue(string _name)
	{
		string[] args = Environment.GetCommandLineArgs();
		for (int i = 0; i < args.Length - 1; i++)
		{
			if (string.Equals(args[i], _name, StringComparison.OrdinalIgnoreCase))
				return args[i + 1];
		}

		return null;
	}

	private static int GetIntArg(string _name, int _default)
	{
		string value = GetArgValue(_name);
		return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
			? parsed
			: _default;
	}

	private static float GetFloatArg(string _name, float _default)
	{
		string value = GetArgValue(_name);
		return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
			? parsed
			: _default;
	}
}
#endif










