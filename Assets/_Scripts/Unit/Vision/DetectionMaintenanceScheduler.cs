using UnityEngine;

/// <summary>
/// PERF-ARCH.2.2 / 2.14: global detection maintenance at 4 Hz (memory decay, contact tick, ally reports).
/// Immediate contact updates from vision/sound/shared remain event-driven on <see cref="DetectionProcessor"/>.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(96)]
public sealed class DetectionMaintenanceScheduler : MonoBehaviour
{
	#region Constants
	public const float SweepIntervalSeconds = 0.25f;
	#endregion

	#region Private Fields
	private static DetectionMaintenanceScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<DetectionProcessor> s_Registry =
		new RuntimeSchedulerRegistry<DetectionProcessor>();
	private static readonly RuntimeSchedulerCadence s_Cadence = new RuntimeSchedulerCadence();
	#endregion

	#region Public Properties
	public static int RegisteredCount => s_Registry.Count;
	#endregion

	#region Public Methods
	public static void Register(DetectionProcessor _processor)
	{
		if (!s_Registry.TryRegister(_processor, () => PerfDiagWork.DetectionSchedulerRegistered++))
			return;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "DetectionMaintenanceScheduler");
	}

	public static void Unregister(DetectionProcessor _processor)
	{
		if (!s_Registry.TryUnregister(_processor, () => PerfDiagWork.DetectionSchedulerUnregistered++))
			return;
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Registry.Clear();
		RuntimeSchedulerHost.Release(ref s_Instance);
		s_Cadence.Reset();
	}

	/// <summary>Runs one maintenance sweep immediately (EditMode / tests).</summary>
	public static void RunSweepNow(float _dt, float _nowTime)
	{
		PerfDiagWork.DetectionSchedulerTicks++;
		RuntimeSweepExecutor.ExecuteReverse(
			s_Registry.Clients,
			_processor => !RuntimeSchedulerGates.IsComponentActive(_processor),
			_processor => _processor.RunMaintenanceTick(_dt, _nowTime),
			() => PerfDiagWork.DetectionSchedulerExecuted++,
			() => PerfDiagWork.DetectionSchedulerSkipped++);
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		float now = Time.time;
		if (!s_Cadence.TryAdvance(now, SweepIntervalSeconds))
			return;
		RunSweepNow(SweepIntervalSeconds, now);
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
