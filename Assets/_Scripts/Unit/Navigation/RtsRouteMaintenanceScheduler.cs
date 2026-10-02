using UnityEngine;

/// <summary>
/// PERF-ARCH.2.8 / 2.14: shared RTS route maintenance (~5 Hz) and selected-unit presentation.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(95)]
public sealed class RtsRouteMaintenanceScheduler : MonoBehaviour
{
	#region Constants
	public const float SweepIntervalSeconds = 0.2f;
	#endregion

	#region Private Fields
	private static RtsRouteMaintenanceScheduler s_Instance;
	private static readonly RuntimeSchedulerRegistry<RtsUnitMember> s_RouteRegistry =
		new RuntimeSchedulerRegistry<RtsUnitMember>();
	private static readonly RuntimeSchedulerRegistry<RtsUnitMember> s_SelectedRegistry =
		new RuntimeSchedulerRegistry<RtsUnitMember>();
	private static readonly RuntimeSchedulerCadence s_Cadence = new RuntimeSchedulerCadence();
	#endregion

	#region Public Properties
	public static int RouteRegisteredCount => s_RouteRegistry.Count;
	public static int SelectedRegisteredCount => s_SelectedRegistry.Count;
	#endregion

	#region Public Methods
	public static void RegisterRoute(RtsUnitMember _member)
	{
		if (!s_RouteRegistry.TryRegister(_member, () => PerfDiagWork.RtsSchedulerRegistered++))
			return;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "RtsRouteMaintenanceScheduler");
	}

	public static void UnregisterRoute(RtsUnitMember _member)
	{
		if (!s_RouteRegistry.TryUnregister(_member, () => PerfDiagWork.RtsSchedulerUnregistered++))
			return;
		TryRelease();
	}

	public static void RegisterSelected(RtsUnitMember _member)
	{
		if (!s_SelectedRegistry.TryRegister(_member, () => PerfDiagWork.RtsSchedulerRegistered++))
			return;
		RuntimeSchedulerHost.Ensure(ref s_Instance, "RtsRouteMaintenanceScheduler");
	}

	public static void UnregisterSelected(RtsUnitMember _member)
	{
		if (!s_SelectedRegistry.TryUnregister(_member, () => PerfDiagWork.RtsSchedulerUnregistered++))
			return;
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_RouteRegistry.Clear();
		s_SelectedRegistry.Clear();
		RuntimeSchedulerHost.Release(ref s_Instance);
		s_Cadence.Reset();
	}

	public static void RunRouteSweepNow(float _dt)
	{
		PerfDiagWork.RtsSchedulerTicks++;
		PerfDiagCpu.Begin(PerfDiagBucket.RouteMaintain);
		try
		{
			RuntimeSweepExecutor.ExecuteReverse(
				s_RouteRegistry.Clients,
				_member => !RuntimeSchedulerGates.IsComponentActive(_member),
				_member => _member.RunRouteMaintenanceTick(_dt),
				() => PerfDiagWork.RtsSchedulerExecuted++,
				() => PerfDiagWork.RtsSchedulerSkipped++);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	public static void RunSelectedPresentationNow()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.RouteMaintain);
		try
		{
			RuntimeSweepExecutor.ExecuteReverse(
				s_SelectedRegistry.Clients,
				_member => !RuntimeSchedulerGates.IsComponentActive(_member),
				_member => _member.RunSelectionPresentationTick(),
				() => PerfDiagWork.RtsSchedulerPresentationExecuted++,
				() => PerfDiagWork.RtsSchedulerSkipped++);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		if (PerformanceIsolation.DisableNavigation || PerformanceIsolation.DisableRtsUnitMember)
			return;

		RunSelectedPresentationNow();

		float now = Time.time;
		if (!s_Cadence.TryAdvance(now, SweepIntervalSeconds))
			return;
		RunRouteSweepNow(SweepIntervalSeconds);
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
		if (s_RouteRegistry.Count > 0 || s_SelectedRegistry.Count > 0)
			return;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}
	#endregion
}
