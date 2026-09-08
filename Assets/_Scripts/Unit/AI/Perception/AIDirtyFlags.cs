using System;

/// <summary>
/// ARCH.2.9.2: coalescing prep for scheduled AI. Set by perception/command events, cleared by scheduler (2.9.4+).
/// </summary>
[Flags]
public enum AIDirtyFlag
{
	None = 0,
	Perception = 1 << 0,
	Command = 1 << 1,
	ImmediateThreat = 1 << 2,
	Target = 1 << 3,
	Movement = 1 << 4,
	State = 1 << 5,
	Timeout = 1 << 6,
}

public sealed class AIDirtyFlags
{
	#region Public Properties
	public AIDirtyFlag Flags { get; private set; }
	#endregion

	#region Public Methods
	public bool IsDirty(AIDirtyFlag _flag) => (Flags & _flag) != 0;

	public bool AnyDirty => Flags != AIDirtyFlag.None;

	public void Mark(AIDirtyFlag _flag) => Flags |= _flag;

	public void Clear(AIDirtyFlag _flag) => Flags &= ~_flag;

	public void ClearAll() => Flags = AIDirtyFlag.None;
	#endregion
}
