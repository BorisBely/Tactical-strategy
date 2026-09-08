/// <summary>ARCH.2.11.5: per-unit presentation dirty flags with coalescing.</summary>
public sealed class UnitPresentationDirty
{
	public PresentationDirtyKind Pending { get; private set; }
	public int DirtyEventCount { get; private set; }
	public int CoalescedApplyCount { get; private set; }

	public void Mark(PresentationDirtyKind _kind)
	{
		if (_kind == PresentationDirtyKind.None)
			return;
		Pending |= _kind;
		DirtyEventCount++;
	}

	public void MarkAll() => Mark((PresentationDirtyKind)~0);

	public bool Has(PresentationDirtyKind _kind) =>
		(Pending & _kind) != 0;

	public bool HasAny => Pending != PresentationDirtyKind.None;

	public PresentationDirtyKind ConsumeAll()
	{
		PresentationDirtyKind consumed = Pending;
		if (consumed != PresentationDirtyKind.None)
			CoalescedApplyCount++;
		Pending = PresentationDirtyKind.None;
		return consumed;
	}

	public void Clear() => Pending = PresentationDirtyKind.None;

	public void ResetTelemetry()
	{
		DirtyEventCount = 0;
		CoalescedApplyCount = 0;
	}
}
