/// <summary>ARCH.2.12.9: aggregates HUD counters into <see cref="PerfDiagWork"/>.</summary>
public static class HudPerfRollup
{
	public static void RecordLateUpdateCall() => PerfDiagWork.HudLateUpdateCalls++;
	public static void RecordDirtyEvent() => PerfDiagWork.HudDirtyEvents++;
	public static void RecordRefresh() => PerfDiagWork.HudRefreshes++;
	public static void RecordCoalesced() => PerfDiagWork.HudCoalesced++;
	public static void RecordSkippedUnchanged() => PerfDiagWork.HudSkippedUnchanged++;
	public static void RecordUiWrite() => PerfDiagWork.HudUiWrites++;
	public static void RecordWorldMarkerUpdate() => PerfDiagWork.HudWorldMarkerUpdates++;
	public static void RecordTextWrite() => PerfDiagWork.HudTextWrites++;
	public static void RecordIconWrite() => PerfDiagWork.HudIconWrites++;
	public static void RecordCanvasRebuild() => PerfDiagWork.HudCanvasRebuilds++;

	public static void RecordActiveElement(bool _active)
	{
		if (_active)
			PerfDiagWork.HudActiveElements++;
	}
}
