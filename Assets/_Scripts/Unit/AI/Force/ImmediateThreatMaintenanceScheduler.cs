using UnityEngine;

/// <summary>
/// PERF-ARCH.2.9.3 / 2.14: TTL maintenance for active <see cref="ImmediateThreatSource"/> windows only.
/// Idle units are not registered. Does not evaluate AI or RoE.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(95)]
public sealed class ImmediateThreatMaintenanceScheduler : MonoBehaviour
{
	#region Constants
	public const float SweepIntervalSeconds = 0.25f;
	#endregion

	#region Private Fields
	private static ImmediateThreatMaintenanceScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<ImmediateThreatSource> s_Registry =
		new RuntimeSchedulerRegistry<ImmediateThreatSource>();
	private static readonly RuntimeSchedulerCadence s_Cadence = new RuntimeSchedulerCadence();
	#endregion

	#region Public Properties
	public static int RegisteredCount => s_Registry.Count;
	#endregion

	#region Public Methods
	public static void Register(ImmediateThreatSource _source)
	{
		if (!s_Registry.TryRegister(_source, () => PerfDiagWork.ThreatSchedulerRegistered++))
			return;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "ImmediateThreatMaintenanceScheduler");
	}

	public static void Unregister(ImmediateThreatSource _source)
	{
		if (!s_Registry.TryUnregister(_source, () => PerfDiagWork.ThreatSchedulerUnregistered++))
			return;
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Registry.Clear();
		RuntimeSchedulerHost.Release(ref s_Instance);
		s_Cadence.Reset();
	}

	public static void RunSweepNow(float _nowTime)
	{
		PerfDiagWork.ThreatSchedulerTicks++;
		RuntimeSweepExecutor.ExecuteReverse(
			s_Registry.Clients,
			_source => !RuntimeSchedulerGates.IsComponentActive(_source),
			_source => _source.TryExpireAt(_nowTime),
			() => PerfDiagWork.ThreatSchedulerExecuted++,
			() => PerfDiagWork.ThreatSchedulerSkipped++);
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		float now = Time.time;
		if (!s_Cadence.TryAdvance(now, SweepIntervalSeconds))
			return;
		RunSweepNow(now);
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Private Methods
	private static void TryRelease()
	{
		if (s_Registry.Count > 0)
			return;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}
	#endregion
}
