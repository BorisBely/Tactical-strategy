using System.Collections.Generic;
using UnityEngine;

/// <summary>ARCH.2.12.5: one LateUpdate pass — prepare + apply per registered HUD hub.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(79)]
public sealed class UnitHudScheduler : MonoBehaviour
{
	private static UnitHudScheduler s_Instance;
	private static readonly List<UnitHudPresentationHub> s_Hubs = new List<UnitHudPresentationHub>(128);

	public static int RegisteredCount => s_Hubs.Count;

	public static void Register(UnitHudPresentationHub _hub)
	{
		if (_hub == null || s_Hubs.Contains(_hub))
			return;
		s_Hubs.Add(_hub);
		Ensure();
	}

	public static void Unregister(UnitHudPresentationHub _hub)
	{
		if (_hub == null)
			return;
		s_Hubs.Remove(_hub);
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Hubs.Clear();
		Release();
	}

	public static void PrepareAndApplyAllForTests()
	{
		for (int i = 0; i < s_Hubs.Count; i++)
		{
			if (s_Hubs[i] == null)
				continue;
			s_Hubs[i].PrepareFrame();
			s_Hubs[i].TryApply();
		}
	}

	private void LateUpdate()
	{
		if (PerformanceIsolation.DisableCombatHud)
			return;

		HudPerfRollup.RecordLateUpdateCall();
		for (int i = s_Hubs.Count - 1; i >= 0; i--)
		{
			UnitHudPresentationHub hub = s_Hubs[i];
			if (hub == null)
			{
				s_Hubs.RemoveAt(i);
				continue;
			}

			hub.PrepareFrame();
			hub.TryApply();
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
		var go = new GameObject("UnitHudScheduler");
		go.hideFlags = HideFlags.HideAndDontSave;
		s_Instance = go.AddComponent<UnitHudScheduler>();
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
