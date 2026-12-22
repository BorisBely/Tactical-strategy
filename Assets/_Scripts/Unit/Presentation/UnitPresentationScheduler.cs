using System.Collections.Generic;
using UnityEngine;

/// <summary>ARCH.2.11.6: domain-level presentation frame prep (one pass per unit per frame).</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(5)]
public sealed class UnitPresentationScheduler : MonoBehaviour
{
	private static UnitPresentationScheduler s_Instance;
	private static readonly List<UnitPresentationHub> s_Hubs = new List<UnitPresentationHub>(128);

	public static int RegisteredCount => s_Hubs.Count;

	public static void Register(UnitPresentationHub _hub)
	{
		if (_hub == null || s_Hubs.Contains(_hub))
			return;
		s_Hubs.Add(_hub);
		PerfDiagWork.PresentationSchedulerRegistered++;
		Ensure();
	}

	public static void Unregister(UnitPresentationHub _hub)
	{
		if (_hub == null)
			return;
		if (s_Hubs.Remove(_hub))
			PerfDiagWork.PresentationSchedulerUnregistered++;
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Hubs.Clear();
		Release();
	}

	public static void PrepareAllFramesForTests()
	{
		for (int i = 0; i < s_Hubs.Count; i++)
		{
			if (s_Hubs[i] != null)
				s_Hubs[i].PrepareFrame();
		}
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.PresentationScheduler);
		try
		{
			UpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void UpdateUnguarded()
	{
		if (PerformanceIsolation.DisableAnimationIk && PerformanceIsolation.DisableNavAnimatorPush)
			return;

		PerfDiagWork.PresentationSchedulerTicks++;
		for (int i = s_Hubs.Count - 1; i >= 0; i--)
		{
			UnitPresentationHub hub = s_Hubs[i];
			if (hub == null)
			{
				s_Hubs.RemoveAt(i);
				continue;
			}

			hub.PrepareFrame();
			PerfDiagWork.PresentationSchedulerExecuted++;
		}
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}

	private static void Ensure()
	{
		if (!Application.isPlaying || s_Instance != null)
			return;
		var go = new GameObject("UnitPresentationScheduler");
		go.hideFlags = HideFlags.HideAndDontSave;
		s_Instance = go.AddComponent<UnitPresentationScheduler>();
	}

	private static void TryRelease()
	{
		if (s_Hubs.Count > 0 || s_Instance == null)
			return;
		Object.Destroy(s_Instance.gameObject);
		s_Instance = null;
	}

	private static void Release()
	{
		if (s_Instance == null)
			return;
		Object.DestroyImmediate(s_Instance.gameObject);
		s_Instance = null;
	}
}
