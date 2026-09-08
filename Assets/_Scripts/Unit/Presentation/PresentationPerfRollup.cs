using UnityEngine;

/// <summary>ARCH.2.11.10: aggregates presentation counters into <see cref="PerfDiagWork"/>.</summary>
public static class PresentationPerfRollup
{
	public static void RecordAnimEvaluation() => PerfDiagWork.AnimEvaluations++;
	public static void RecordAnimEarlyOut() => PerfDiagWork.AnimEarlyOuts++;
	public static void RecordAnimStateChange() => PerfDiagWork.AnimStateChanges++;
	public static void RecordAnimApply() => PerfDiagWork.AnimApplies++;

	public static void RecordIkEvaluation() => PerfDiagWork.IkEvaluations++;
	public static void RecordIkSkipped() => PerfDiagWork.IkSkipped++;
	public static void RecordIkByLod(PresentationLodBand _band)
	{
		switch (_band)
		{
			case PresentationLodBand.Near:
				PerfDiagWork.IkByLodNear++;
				break;
			case PresentationLodBand.Normal:
				PerfDiagWork.IkByLodNormal++;
				break;
			case PresentationLodBand.Far:
				PerfDiagWork.IkByLodFar++;
				break;
			case PresentationLodBand.VeryFar:
				PerfDiagWork.IkByLodVeryFar++;
				break;
		}
	}

	public static void RecordDirtyEvent() => PerfDiagWork.PresentationDirtyEvents++;
	public static void RecordCoalescedApply() => PerfDiagWork.PresentationCoalesced++;
}
