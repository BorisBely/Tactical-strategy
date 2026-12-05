using System.Diagnostics;
using System.Text;
using UnityEngine;

/// <summary>
/// Scoped wall-time sampler for PERF-DIAG.3. Inclusive ms per named bucket.
/// </summary>
public static class PerfDiagCpu
{
	#region Private Fields
	private static readonly double[] s_Ms = new double[PerfDiagBucket.Count];
	private static readonly int[] s_Calls = new int[PerfDiagBucket.Count];
	private static readonly int[] s_StackBucket = new int[24];
	private static readonly long[] s_StackTicks = new long[24];
	private static int s_Depth;
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
		s_Depth = 0;
	}
	#endregion

	#region Public Methods
	public static void Reset()
	{
		for (int i = 0; i < PerfDiagBucket.Count; i++)
		{
			s_Ms[i] = 0;
			s_Calls[i] = 0;
		}

		s_Depth = 0;
	}

	public static void Begin(int _bucket)
	{
		if (!PerformanceIsolation.CpuSampler)
			return;
		if (_bucket < 0 || _bucket >= PerfDiagBucket.Count || s_Depth >= s_StackBucket.Length)
			return;

		s_StackBucket[s_Depth] = _bucket;
		s_StackTicks[s_Depth] = Stopwatch.GetTimestamp();
		s_Depth++;
		s_Calls[_bucket]++;
	}

	public static void End()
	{
		if (!PerformanceIsolation.CpuSampler || s_Depth <= 0)
			return;

		s_Depth--;
		int bucket = s_StackBucket[s_Depth];
		long elapsed = Stopwatch.GetTimestamp() - s_StackTicks[s_Depth];
		s_Ms[bucket] += elapsed * 1000.0 / Stopwatch.Frequency;
	}

	public static void Append(StringBuilder _sb, int _frames, float _windowSec)
	{
		if (_sb == null)
			return;
		_sb.AppendLine("cpuSampler=" + (PerformanceIsolation.CpuSampler ? "1" : "0"));
		if (!PerformanceIsolation.CpuSampler)
			return;

		float frames = _frames > 0 ? _frames : 1f;
		float sec = _windowSec > 0.001f ? _windowSec : 1f;
		for (int i = 0; i < PerfDiagBucket.Count; i++)
		{
			_sb.Append(PerfDiagBucket.Names[i]).Append("CpuCalls=").Append(s_Calls[i]).AppendLine();
			_sb.Append(PerfDiagBucket.Names[i]).Append("CpuMs=").Append(s_Ms[i].ToString("F3")).AppendLine();
			_sb.Append(PerfDiagBucket.Names[i]).Append("CpuMsPerFrame=").Append((s_Ms[i] / frames).ToString("F3")).AppendLine();
			_sb.Append(PerfDiagBucket.Names[i]).Append("CpuMsPerSec=").Append((s_Ms[i] / sec).ToString("F3")).AppendLine();
		}
	}

	public static double GetMs(int _bucket)
	{
		return _bucket >= 0 && _bucket < PerfDiagBucket.Count ? s_Ms[_bucket] : 0d;
	}

	public static int GetCalls(int _bucket)
	{
		return _bucket >= 0 && _bucket < PerfDiagBucket.Count ? s_Calls[_bucket] : 0;
	}
	#endregion
}
