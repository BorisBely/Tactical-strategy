using System.Collections.Generic;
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
	private const int c_MaxClientsPerFrame = 12;
	#endregion

	#region Private Fields
	private static DetectionMaintenanceScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<DetectionProcessor> s_Registry =
		new RuntimeSchedulerRegistry<DetectionProcessor>();
	private static readonly Dictionary<DetectionProcessor, float> s_LastMaintenanceTime =
		new Dictionary<DetectionProcessor, float>();
	private static int s_Cursor;
	#endregion

	#region Public Properties
	public static int RegisteredCount => s_Registry.Count;
	#endregion

	#region Public Methods
	public static void Register(DetectionProcessor _processor)
	{
		if (!s_Registry.TryRegister(_processor, () => PerfDiagWork.DetectionSchedulerRegistered++))
			return;
		s_LastMaintenanceTime[_processor] = Time.time - SweepIntervalSeconds;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "DetectionMaintenanceScheduler");
	}

	public static void Unregister(DetectionProcessor _processor)
	{
		if (!s_Registry.TryUnregister(_processor, () => PerfDiagWork.DetectionSchedulerUnregistered++))
			return;
		s_LastMaintenanceTime.Remove(_processor);
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Registry.Clear();
		s_LastMaintenanceTime.Clear();
		s_Cursor = 0;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}

	/// <summary>Runs one maintenance sweep immediately (EditMode / tests).</summary>
	public static void RunSweepNow(float _dt, float _nowTime)
	{
		PerfDiagWork.DetectionSchedulerTicks++;
		RuntimeSweepExecutor.ExecuteReverse(
			s_Registry.Clients,
			_processor => !RuntimeSchedulerGates.IsComponentActive(_processor),
			_processor =>
			{
				_processor.RunMaintenanceTick(_dt, _nowTime);
				s_LastMaintenanceTime[_processor] = _nowTime;
			},
			() => PerfDiagWork.DetectionSchedulerExecuted++,
			() => PerfDiagWork.DetectionSchedulerSkipped++);
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		RunSlicedSweep(Time.time);
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Private Methods
	private static void RunSlicedSweep(float _nowTime)
	{
		PerfDiagWork.DetectionSchedulerTicks++;
		List<DetectionProcessor> clients = s_Registry.Clients;
		int count = clients.Count;
		if (count == 0)
			return;

		int start = s_Cursor % count;
		int processed = 0;
		int scanned = 0;
		while (scanned < count && processed < c_MaxClientsPerFrame)
		{
			if (clients.Count == 0)
				break;
			int index = (start + scanned) % clients.Count;
			DetectionProcessor processor = clients[index];
			scanned++;
			if (!RuntimeSchedulerGates.IsComponentActive(processor))
			{
				PerfDiagWork.DetectionSchedulerSkipped++;
				continue;
			}

			if (!s_LastMaintenanceTime.TryGetValue(processor, out float last))
				last = _nowTime - SweepIntervalSeconds;
			float elapsed = _nowTime - last;
			if (elapsed < SweepIntervalSeconds)
				continue;

			s_LastMaintenanceTime[processor] = _nowTime;
			processor.RunMaintenanceTick(Mathf.Min(elapsed, 1f), _nowTime);
			PerfDiagWork.DetectionSchedulerExecuted++;
			processed++;
		}

		s_Cursor = (start + scanned) % Mathf.Max(1, clients.Count);
	}

	private static void TryRelease()
	{
		if (s_Registry.Count > 0)
			return;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}
	#endregion
}
