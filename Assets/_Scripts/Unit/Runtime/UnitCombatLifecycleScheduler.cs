using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// PERF-ARCH.1: 4 Hz safety refresh for combat decisions (Engagement) when not event-driven.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(95)]
public sealed class UnitCombatLifecycleScheduler : MonoBehaviour
{
	#region Constants
	public const float RefreshIntervalSeconds = 0.25f;
	#endregion

	#region Private Fields
	private static UnitCombatLifecycleScheduler s_Instance;
	private static readonly List<EngagementDecisionController> s_Engagement = new List<EngagementDecisionController>(64);
	private static readonly List<CombatReadinessController> s_ReadinessFallback = new List<CombatReadinessController>(16);
	private float m_NextRefreshTime;
	#endregion

	#region Public Methods
	public static void RegisterEngagement(EngagementDecisionController _controller)
	{
		if (_controller == null || s_Engagement.Contains(_controller))
			return;
		s_Engagement.Add(_controller);
		Ensure();
	}

	public static void UnregisterEngagement(EngagementDecisionController _controller)
	{
		if (_controller == null)
			return;
		s_Engagement.Remove(_controller);
		TryRelease();
	}

	public static void RegisterReadinessFallback(CombatReadinessController _controller)
	{
		if (_controller == null || s_ReadinessFallback.Contains(_controller))
			return;
		s_ReadinessFallback.Add(_controller);
		Ensure();
	}

	public static void UnregisterReadinessFallback(CombatReadinessController _controller)
	{
		if (_controller == null)
			return;
		s_ReadinessFallback.Remove(_controller);
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Engagement.Clear();
		s_ReadinessFallback.Clear();
		Release();
	}
	#endregion

	#region Unity Lifecycle
	private void LateUpdate()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.CombatLifecycleScheduler);
		try
		{
			LateUpdateUnguarded();
		}
		finally
		{
			PerfDiagCpu.End();
		}
	}

	private void LateUpdateUnguarded()
	{
		// Stage 1.2: scaled time — combat decisions must freeze on tactical/menu
		// pause (timeScale=0). Unscaled time kept ticking them while paused.
		float now = Time.time;
		if (now < m_NextRefreshTime)
			return;
		m_NextRefreshTime = now + RefreshIntervalSeconds;

		for (int i = s_Engagement.Count - 1; i >= 0; i--)
		{
			EngagementDecisionController controller = s_Engagement[i];
			if (controller == null)
			{
				s_Engagement.RemoveAt(i);
				continue;
			}

			if (!controller.isActiveAndEnabled)
				continue;
			controller.RefreshDecisionPeriodic();
		}

		for (int i = s_ReadinessFallback.Count - 1; i >= 0; i--)
		{
			CombatReadinessController controller = s_ReadinessFallback[i];
			if (controller == null)
			{
				s_ReadinessFallback.RemoveAt(i);
				continue;
			}

			if (!controller.isActiveAndEnabled)
				continue;
			controller.ApplyPeriodicFallback();
		}
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Private Methods
	private static void Ensure()
	{
		if (!Application.isPlaying)
			return;
		if (s_Instance != null)
			return;
		var go = new GameObject("UnitCombatLifecycleScheduler");
		go.hideFlags = HideFlags.HideAndDontSave;
		s_Instance = go.AddComponent<UnitCombatLifecycleScheduler>();
	}

	private static void TryRelease()
	{
		if (s_Engagement.Count > 0 || s_ReadinessFallback.Count > 0)
			return;
		Release();
	}

	private static void Release()
	{
		if (s_Instance == null)
			return;
		if (Application.isPlaying)
			Object.Destroy(s_Instance.gameObject);
		else
			Object.DestroyImmediate(s_Instance.gameObject);
		s_Instance = null;
	}
	#endregion
}
