using System;

/// <summary>ARCH.2.12.5: coalesced HUD invalidation kinds.</summary>
[Flags]
public enum HudDirtyKind
{
	None = 0,
	Selection = 1 << 0,
	Health = 1 << 1,
	Combat = 1 << 2,
	Target = 1 << 3,
	Status = 1 << 4,
	Transform = 1 << 5,
	Visibility = 1 << 6,
	Force = 1 << 7
}
