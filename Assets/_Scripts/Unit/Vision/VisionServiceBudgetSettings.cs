using UnityEngine;

/// <summary>
/// Configurable vision budgets with the contract defaults kept unchanged.
/// Decision to revise defaults is deferred (D-10); tests may override and reset.
/// </summary>
public static class VisionServiceBudgetSettings
{
	#region Constants
	public const int DefaultDetailSlotsPerFrame = 8;
	public const int DefaultCombatDetailSlots = 6;
	public const int DefaultNormalDetailSlots = 2;
	public const int DefaultFarDetailSlots = 0;
	public const int DefaultRaysPerFrame = 160;
	public const int DefaultScopeLosPerScan = 6;
	public const int DefaultMaxOccluderChecksPerFrame = 16;
	#endregion

	#region Private Fields
	private static int s_ScopeLosPerScan = DefaultScopeLosPerScan;
	private static int s_MaxOccluderChecksPerFrame = DefaultMaxOccluderChecksPerFrame;
	#endregion

	#region Public Properties
	public static int DetailSlotsPerFrame
	{
		get => VisionScanScheduler.DetailSlotsPerFrame;
		set => VisionScanScheduler.DetailSlotsPerFrame = value;
	}

	public static int CombatDetailSlots
	{
		get => VisionScanScheduler.CombatDetailSlotsPerFrame;
		set => VisionScanScheduler.CombatDetailSlotsPerFrame = value;
	}

	public static int NormalDetailSlots
	{
		get => VisionScanScheduler.NormalDetailSlotsPerFrame;
		set => VisionScanScheduler.NormalDetailSlotsPerFrame = value;
	}

	public static int FarDetailSlots
	{
		get => VisionScanScheduler.FarDetailSlotsPerFrame;
		set => VisionScanScheduler.FarDetailSlotsPerFrame = value;
	}

	public static int RaysPerFrame
	{
		get => VisionRayBudget.RaysPerFrame;
		set => VisionRayBudget.RaysPerFrame = value;
	}

	public static int ScopeLosPerScan
	{
		get => s_ScopeLosPerScan;
		set => s_ScopeLosPerScan = Mathf.Max(0, value);
	}

	public static int MaxOccluderChecksPerFrame
	{
		get => s_MaxOccluderChecksPerFrame;
		set => s_MaxOccluderChecksPerFrame = Mathf.Max(1, value);
	}
	#endregion

	#region Unity Hooks
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_ScopeLosPerScan = DefaultScopeLosPerScan;
		s_MaxOccluderChecksPerFrame = DefaultMaxOccluderChecksPerFrame;
	}
	#endregion

	#region Public Methods
	public static void ResetToDefaults()
	{
		DetailSlotsPerFrame = DefaultDetailSlotsPerFrame;
		CombatDetailSlots = DefaultCombatDetailSlots;
		NormalDetailSlots = DefaultNormalDetailSlots;
		FarDetailSlots = DefaultFarDetailSlots;
		RaysPerFrame = DefaultRaysPerFrame;
		ScopeLosPerScan = DefaultScopeLosPerScan;
		MaxOccluderChecksPerFrame = DefaultMaxOccluderChecksPerFrame;
	}

	public static void ResetForTests()
	{
		VisionScanScheduler.ResetForTests();
		VisionRayBudget.ResetForTests();
		ResetToDefaults();
	}
	#endregion
}

/// <summary>
/// Service telemetry counters for link/cache decisions and probe budget.
/// </summary>
public static class VisionServiceTelemetry
{
	public static int LinksCreated;
	public static int LinksRemoved;
	public static int ActiveLinks;
	public static int LinkCacheHits;
	public static int ProbesQueued;
	public static int ProbesBudgetDenied;
	public static int PendingPreserved;
	public static float PendingMaxWaitSeconds;
	public static int PendingStarved;
	public static int OccluderGridChanges;
	public static int CorridorPairs;
	public static int CorridorStepsTotal;
	public static int CorridorStepsMax;
	public static int DirtyNew;
	public static int DirtyEyeMoved;
	public static int DirtyTargetMoved;
	public static int DirtyTtl;
	public static int DirtyObserverVersion;
	public static int DirtyTargetBodyVersion;
	public static int DirtyCorridor;
	public static int DirtyPending;
	public static int DirtyExplicit;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		Reset();
	}

	public static void Reset()
	{
		LinksCreated = 0;
		LinksRemoved = 0;
		ActiveLinks = 0;
		LinkCacheHits = 0;
		ProbesQueued = 0;
		ProbesBudgetDenied = 0;
		PendingPreserved = 0;
		PendingMaxWaitSeconds = 0f;
		PendingStarved = 0;
		OccluderGridChanges = 0;
		CorridorPairs = 0;
		CorridorStepsTotal = 0;
		CorridorStepsMax = 0;
		DirtyNew = 0;
		DirtyEyeMoved = 0;
		DirtyTargetMoved = 0;
		DirtyTtl = 0;
		DirtyObserverVersion = 0;
		DirtyTargetBodyVersion = 0;
		DirtyCorridor = 0;
		DirtyPending = 0;
		DirtyExplicit = 0;
	}

	public static void RecordPendingWait(float _waitSeconds)
	{
		if (_waitSeconds < 0f)
			_waitSeconds = 0f;
		if (_waitSeconds > PendingMaxWaitSeconds)
			PendingMaxWaitSeconds = _waitSeconds;
		if (_waitSeconds > 0.5f)
			PendingStarved++;
	}

	public static void RecordDirty(VisionLinkDirtyReason _reason)
	{
		switch (_reason)
		{
			case VisionLinkDirtyReason.New:
				DirtyNew++;
				break;
			case VisionLinkDirtyReason.EyeMoved:
				DirtyEyeMoved++;
				break;
			case VisionLinkDirtyReason.TargetMoved:
				DirtyTargetMoved++;
				break;
			case VisionLinkDirtyReason.Ttl:
				DirtyTtl++;
				break;
			case VisionLinkDirtyReason.ObserverVersion:
				DirtyObserverVersion++;
				break;
			case VisionLinkDirtyReason.TargetBodyVersion:
				DirtyTargetBodyVersion++;
				break;
			case VisionLinkDirtyReason.Corridor:
				DirtyCorridor++;
				break;
			case VisionLinkDirtyReason.Pending:
				DirtyPending++;
				break;
			case VisionLinkDirtyReason.Explicit:
				DirtyExplicit++;
				break;
		}
	}
}
