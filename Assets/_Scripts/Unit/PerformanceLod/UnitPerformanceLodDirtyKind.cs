using System;

/// <summary>ARCH.2.13.6: event-driven LOD invalidation kinds.</summary>
[Flags]
public enum UnitPerformanceLodDirtyKind
{
	None = 0,
	Selection = 1 << 0,
	Combat = 1 << 1,
	Threat = 1 << 2,
	Movement = 1 << 3,
	Visibility = 1 << 4,
	Weapon = 1 << 5,
	Distance = 1 << 6,
	Force = 1 << 7
}
