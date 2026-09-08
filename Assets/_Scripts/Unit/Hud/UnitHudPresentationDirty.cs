/// <summary>ARCH.2.12.5: per-unit HUD dirty flags with coalescing.</summary>
public sealed class UnitHudPresentationDirty
{
	public HudDirtyKind Pending { get; private set; }
	public int DirtyEventCount { get; private set; }
	public int CoalescedRefreshCount { get; private set; }

	public void Mark(HudDirtyKind _kind)
	{
		if (_kind == HudDirtyKind.None)
			return;
		Pending |= _kind;
		DirtyEventCount++;
	}

	public bool Has(HudDirtyKind _kind) => (Pending & _kind) != 0;
	public bool HasAny => Pending != HudDirtyKind.None;

	public HudDirtyKind ConsumeAll()
	{
		HudDirtyKind consumed = Pending;
		if (consumed != HudDirtyKind.None)
			CoalescedRefreshCount++;
		Pending = HudDirtyKind.None;
		return consumed;
	}

	public void Clear() => Pending = HudDirtyKind.None;

	public void ResetTelemetry()
	{
		DirtyEventCount = 0;
		CoalescedRefreshCount = 0;
	}
}
