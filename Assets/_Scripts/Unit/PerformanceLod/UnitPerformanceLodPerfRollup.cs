/// <summary>ARCH.2.13.10: unified LOD telemetry.</summary>
public static class UnitPerformanceLodPerfRollup
{
	public static void RecordEvaluation() => PerfDiagWork.UnitLodEvaluations++;
	public static void RecordChange(UnitPerformanceImportance _importance)
	{
		PerfDiagWork.UnitLodChanges++;
		switch (_importance)
		{
			case UnitPerformanceImportance.Critical:
				PerfDiagWork.UnitLodByCritical++;
				break;
			case UnitPerformanceImportance.High:
				PerfDiagWork.UnitLodByHigh++;
				break;
			case UnitPerformanceImportance.Normal:
				PerfDiagWork.UnitLodByNormal++;
				break;
			default:
				PerfDiagWork.UnitLodByLowFar++;
				break;
		}
	}

	public static void RecordCoalesced() => PerfDiagWork.UnitLodCoalesced++;
	public static void RecordOverride() => PerfDiagWork.UnitLodOverrides++;
	public static void RecordThrashSuppressed() => PerfDiagWork.UnitLodThrashSuppressed++;
}
