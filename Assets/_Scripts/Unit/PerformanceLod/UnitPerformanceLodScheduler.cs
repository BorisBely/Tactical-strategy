using System.Collections.Generic;
using UnityEngine;

/// <summary>ARCH.2.13.6–2.13.9: budgeted unified LOD evaluation (not per-unit Update).</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1)]
public sealed class UnitPerformanceLodScheduler : MonoBehaviour
{
	public const float DistanceEvalIntervalSeconds = 0.2f;

	private static UnitPerformanceLodScheduler s_Instance;
	private static readonly List<UnitPerformanceLOD> s_Lods = new List<UnitPerformanceLOD>(128);
	private float m_LastDistancePassTime;

	public static int RegisteredCount => s_Lods.Count;

	public static void Register(UnitPerformanceLOD _lod)
	{
		if (_lod == null || s_Lods.Contains(_lod))
			return;
		s_Lods.Add(_lod);
		Ensure();
	}

	public static void Unregister(UnitPerformanceLOD _lod)
	{
		if (_lod == null)
			return;
		s_Lods.Remove(_lod);
		TryRelease();
	}

	public static void ResetForTests()
	{
		s_Lods.Clear();
		Release();
	}

	public static void EvaluateAllForTests()
	{
		for (int i = 0; i < s_Lods.Count; i++)
		{
			if (s_Lods[i] != null)
				s_Lods[i].EvaluateNow();
		}
	}

	private void Update()
	{
		PerfDiagCpu.Begin(PerfDiagBucket.LodScheduler);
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
		bool distancePass = Time.time - m_LastDistancePassTime >= DistanceEvalIntervalSeconds;
		if (distancePass)
			m_LastDistancePassTime = Time.time;

		for (int i = s_Lods.Count - 1; i >= 0; i--)
		{
			UnitPerformanceLOD lod = s_Lods[i];
			if (lod == null)
			{
				s_Lods.RemoveAt(i);
				continue;
			}

			lod.EvaluateIfDue(distancePass);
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
		var go = new GameObject("UnitPerformanceLodScheduler");
		go.hideFlags = HideFlags.HideAndDontSave;
		s_Instance = go.AddComponent<UnitPerformanceLodScheduler>();
	}

	private static void TryRelease()
	{
		if (s_Lods.Count > 0 || s_Instance == null)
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
