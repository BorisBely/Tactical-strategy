using UnityEngine;

[DefaultExecutionOrder(25)]
public sealed class AISchedulerRunner : MonoBehaviour
{
	private const int c_MaxAiClientsPerFrame = 16;
	private static AISchedulerRunner s_Instance;

	public static void Ensure()
	{
		RuntimeSchedulerHost.Ensure(ref s_Instance, "AISchedulerRunner");
	}

	public static void ReleaseForTests()
	{
		if (s_Instance == null)
			return;
		RuntimeSchedulerHost.Release(ref s_Instance);
	}

	private void Update()
	{
		if (PerformanceIsolation.DisableAi)
			return;

		PerfDiagCpu.Begin(PerfDiagBucket.AiTick);
		try
		{
			TacticalUpdateScheduler.Shared.BeginTick(Time.frameCount, Time.time);
			AIScheduler.Shared.TickSliced(Time.deltaTime, c_MaxAiClientsPerFrame);
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
}
