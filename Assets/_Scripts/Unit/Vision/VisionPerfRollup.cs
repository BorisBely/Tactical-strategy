/// <summary>
/// ARCH.2.10.10: aggregates per-scan <see cref="VisionScanStats"/> into <see cref="PerfDiagWork"/>.
/// </summary>
public static class VisionPerfRollup
{
	public static void RecordScanComplete(
		VisionScanTier _tier,
		VisionFrequencyBand _band,
		bool _immediate,
		bool _deferredByBudget,
		in VisionScanStats _stats)
	{
		PerfDiagWork.VisionScans++;
		switch (_tier)
		{
			case VisionScanTier.Cheap:
				PerfDiagWork.VisionScansCheap++;
				break;
			case VisionScanTier.RangeFov:
				PerfDiagWork.VisionScansRangeFov++;
				break;
			case VisionScanTier.Detail:
				PerfDiagWork.VisionScansDetail++;
				break;
		}

		if (_immediate)
			PerfDiagWork.VisionImmediateScans++;

		switch (_band)
		{
			case VisionFrequencyBand.Far:
				PerfDiagWork.VisionScansFar++;
				break;
			case VisionFrequencyBand.Normal:
				PerfDiagWork.VisionScansNormal++;
				break;
			case VisionFrequencyBand.Combat:
				PerfDiagWork.VisionScansCombat++;
				break;
			case VisionFrequencyBand.Critical:
				PerfDiagWork.VisionScansCritical++;
				break;
		}

		if (_deferredByBudget)
			PerfDiagWork.VisionDeferredByBudget++;

		PerfDiagWork.VisionCandidatesBefore += _stats.LastScanCandidateCount;
		PerfDiagWork.VisionCandidatesAfter += _stats.LastScanFovPassCount;
		PerfDiagWork.VisionLosChecks += _stats.LastScanLosCheckCount;
		PerfDiagWork.VisionLosCacheHits += _stats.LastScanCachedLosCount;
	}

	public static void RecordWake(bool _accepted)
	{
		if (_accepted)
			PerfDiagWork.VisionWakeEvents++;
		else
			PerfDiagWork.VisionWakeEventsSuppressed++;
	}
}
