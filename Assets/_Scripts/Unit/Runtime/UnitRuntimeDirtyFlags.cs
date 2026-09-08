using System;

/// <summary>
/// PERF-ARCH.1 coalescing flags — event marks dirty, consumer clears after one process pass.
/// </summary>
[Flags]
public enum UnitRuntimeDirtyFlags
{
	None = 0,
	Perception = 1 << 0,
	Target = 1 << 1,
	CombatDecision = 1 << 2,
	Readiness = 1 << 3,
	Weapon = 1 << 4,
	Movement = 1 << 5,
	Presentation = 1 << 6
}

/// <summary>Per-unit dirty state for ARCH.1 lifecycle cleanup.</summary>
public sealed class UnitRuntimeDirtyState
{
	public UnitRuntimeDirtyFlags Flags;

	public void Mark(UnitRuntimeDirtyFlags _flag)
	{
		Flags |= _flag;
	}

	public bool Consume(UnitRuntimeDirtyFlags _flag)
	{
		if ((Flags & _flag) == 0)
			return false;
		Flags &= ~_flag;
		return true;
	}

	public bool IsDirty(UnitRuntimeDirtyFlags _flag)
	{
		return (Flags & _flag) != 0;
	}

	public void Clear()
	{
		Flags = UnitRuntimeDirtyFlags.None;
	}
}
