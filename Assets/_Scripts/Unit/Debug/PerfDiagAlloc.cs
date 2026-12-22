using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>
/// Scoped GC.Alloc sampler for PERF-DIAG. Inclusive bytes per named bucket.
/// </summary>
public static class PerfDiagAlloc
{
	#region Constants
	public const int VisionUpdate = PerfDiagBucket.VisionUpdate;
	public const int ScheduledScan = PerfDiagBucket.ScheduledScan;
	public const int CheapPass = PerfDiagBucket.CheapPass;
	public const int RangeFovPass = PerfDiagBucket.RangeFovPass;
	public const int DetectionTick = PerfDiagBucket.DetectionTick;
	public const int PromotePending = PerfDiagBucket.PromotePending;
	public const int TickContacts = PerfDiagBucket.TickContacts;
	public const int RaiseContacts = PerfDiagBucket.RaiseContacts;
	public const int TargetSelect = PerfDiagBucket.TargetSelect;
	public const int VisionSmoothForward = PerfDiagBucket.VisionSmoothForward;
	public const int VisionRefreshProfile = PerfDiagBucket.VisionRefreshProfile;
	public const int VisionScopeScanTick = PerfDiagBucket.VisionScopeScanTick;
	public const int VisionScheduleDecision = PerfDiagBucket.VisionScheduleDecision;
	public const int VisionLateDetail = PerfDiagBucket.VisionLateDetail;
	public const int VisionApplyFrame = PerfDiagBucket.VisionApplyFrame;
	public const int DetectionAllyReports = PerfDiagBucket.DetectionAllyReports;
	public const int DetectionRecentlyLost = PerfDiagBucket.DetectionRecentlyLost;
	public const int BucketCount = PerfDiagBucket.Count;
	#endregion

	#region Private Fields
	private static readonly long[] s_Bytes = new long[BucketCount];
	private static readonly int[] s_Events = new int[BucketCount];
	private static readonly int[] s_Calls = new int[BucketCount];
	private static readonly int[] s_StackBucket = new int[24];
	private static readonly long[] s_StackCounter = new long[24];
	private static readonly long[] s_StackHeap = new long[24];
	private static readonly int[] s_StackEvents = new int[24];
	private static ProfilerRecorder s_GcAlloc;
	private static ProfilerRecorder s_GcFrame;
	private static Recorder s_LegacyGc;
	private static int s_Depth;
	private static bool s_RecorderReady;
	private static bool s_EventCountersEnabled;
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
		DisposeRecorders();
		s_EventCountersEnabled = false;
		s_Depth = 0;
	}
	#endregion

	#region Public Methods
	public static void Reset()
	{
		for (int i = 0; i < BucketCount; i++)
		{
			s_Bytes[i] = 0;
			s_Events[i] = 0;
			s_Calls[i] = 0;
		}

		s_Depth = 0;
	}

	public static void Begin(int _bucket)
	{
		if (!PerformanceIsolation.AllocSampler)
			return;
		if (_bucket < 0 || _bucket >= BucketCount || s_Depth >= s_StackBucket.Length)
			return;

		// Managed allocation sampling does not depend on the profiler recorder.
		// Event counters are opt-in because enabling the recorder can change
		// global Profiler state for the rest of the Editor session.
		if (s_EventCountersEnabled)
			EnsureRecorders();

		s_StackBucket[s_Depth] = _bucket;
		s_StackCounter[s_Depth] = s_EventCountersEnabled && s_RecorderReady ? ReadCounterBytes() : 0;
		// GC.GetAllocatedBytesForCurrentThread is stubbed to zero in this
		// runtime; GC.GetTotalMemory is the working managed-heap counter.
		s_StackHeap[s_Depth] = System.GC.GetTotalMemory(false);
		s_StackEvents[s_Depth] = s_EventCountersEnabled && s_RecorderReady ? ReadCounterEvents() : 0;
		s_Depth++;
		s_Calls[_bucket]++;
	}

	public static void End()
	{
		if (!PerformanceIsolation.AllocSampler || s_Depth <= 0)
			return;

		s_Depth--;
		int bucket = s_StackBucket[s_Depth];
		bool useRecorder = s_EventCountersEnabled && s_RecorderReady;
		long counterDelta = useRecorder ? ReadCounterBytes() - s_StackCounter[s_Depth] : 0;
		long managedDelta = System.GC.GetTotalMemory(false) - s_StackHeap[s_Depth];
		int eventDelta = useRecorder ? ReadCounterEvents() - s_StackEvents[s_Depth] : 0;
		// Heap delta is process-wide but synchronous within the scope. The
		// profiler counter remains a fallback for event counts.
		long deltaBytes = managedDelta > 0 ? managedDelta : (counterDelta > 0 ? counterDelta : 0);
		if (deltaBytes > 0)
			s_Bytes[bucket] += deltaBytes;
		if (eventDelta > 0)
			s_Events[bucket] += eventDelta;
	}

	public static void SetEventCountersEnabled(bool _enabled)
	{
		s_EventCountersEnabled = _enabled;
		if (_enabled)
			EnsureRecorders();
		else
			DisposeRecorders();
	}

	public static void Append(StringBuilder _sb, int _frames, float _windowSec)
	{
		if (_sb == null)
			return;
		_sb.AppendLine("allocSampler=" + (PerformanceIsolation.AllocSampler ? "1" : "0"));
		if (!PerformanceIsolation.AllocSampler)
			return;

		_sb.AppendLine("allocRecorderValid=" + (s_GcAlloc.Valid ? "1" : "0"));
		_sb.AppendLine("allocLegacyValid=" + ((s_LegacyGc != null && s_LegacyGc.isValid) ? "1" : "0"));
		if (s_GcFrame.Valid)
			_sb.AppendLine("gcFrameRecorderLast=" + s_GcFrame.LastValue);

		float frames = _frames > 0 ? _frames : 1f;
		float sec = _windowSec > 0.001f ? _windowSec : 1f;
		for (int i = 0; i < BucketCount; i++)
		{
			string name = PerfDiagBucket.Names[i];
			_sb.Append(name).Append("Calls=").Append(s_Calls[i]).AppendLine();
			_sb.Append(name).Append("Bytes=").Append(s_Bytes[i]).AppendLine();
			_sb.Append(name).Append("Events=").Append(s_Events[i]).AppendLine();
			_sb.Append(name).Append("BytesPerFrame=").Append((s_Bytes[i] / frames).ToString("F0")).AppendLine();
			_sb.Append(name).Append("EventsPerFrame=").Append((s_Events[i] / frames).ToString("F1")).AppendLine();
			_sb.Append(name).Append("BytesPerSec=").Append((s_Bytes[i] / sec).ToString("F0")).AppendLine();
		}
	}

	public static long GetBytes(int _bucket)
	{
		return _bucket >= 0 && _bucket < BucketCount ? s_Bytes[_bucket] : 0L;
	}

	public static int GetEvents(int _bucket)
	{
		return _bucket >= 0 && _bucket < BucketCount ? s_Events[_bucket] : 0;
	}

	public static int GetCalls(int _bucket)
	{
		return _bucket >= 0 && _bucket < BucketCount ? s_Calls[_bucket] : 0;
	}
	#endregion

	#region Private Methods
	private static bool EnsureRecorders()
	{
		if (s_RecorderReady)
			return true;

		if (!Profiler.enabled)
			Profiler.enabled = true;

		if (!s_GcAlloc.Valid)
		{
			s_GcAlloc = ProfilerRecorder.StartNew(
				ProfilerCategory.Memory,
				"GC.Alloc",
				8,
				ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
		}

		if (!s_GcFrame.Valid)
			s_GcFrame = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

		if (s_LegacyGc == null || !s_LegacyGc.isValid)
		{
			s_LegacyGc = Recorder.Get("GC.Alloc");
			if (s_LegacyGc != null && s_LegacyGc.isValid)
				s_LegacyGc.enabled = true;
		}

		s_RecorderReady = s_GcAlloc.Valid || (s_LegacyGc != null && s_LegacyGc.isValid);
		return s_RecorderReady;
	}

	private static long ReadCounterBytes()
	{
		if (s_GcAlloc.Valid)
			return s_GcAlloc.LastValue;

		if (s_LegacyGc != null && s_LegacyGc.isValid && s_LegacyGc.enabled)
		{
			s_LegacyGc.FilterToCurrentThread();
			return s_LegacyGc.elapsedNanoseconds;
		}

		return 0;
	}

	private static int ReadCounterEvents()
	{
		if (s_GcAlloc.Valid)
			return (int)s_GcAlloc.Count;

		if (s_LegacyGc != null && s_LegacyGc.isValid && s_LegacyGc.enabled)
		{
			s_LegacyGc.FilterToCurrentThread();
			return s_LegacyGc.sampleBlockCount;
		}

		return 0;
	}

	private static void DisposeRecorders()
	{
		if (s_GcAlloc.Valid)
			s_GcAlloc.Dispose();
		if (s_GcFrame.Valid)
			s_GcFrame.Dispose();
		s_GcAlloc = default;
		s_GcFrame = default;
		s_LegacyGc = null;
		s_RecorderReady = false;
	}
	#endregion
}
