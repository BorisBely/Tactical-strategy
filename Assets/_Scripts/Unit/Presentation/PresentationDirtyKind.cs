using System;

/// <summary>ARCH.2.11.5: coalesced presentation invalidation kinds.</summary>
[Flags]
public enum PresentationDirtyKind
{
	None = 0,
	Facing = 1 << 0,
	Stance = 1 << 1,
	Movement = 1 << 2,
	Weapon = 1 << 3,
	CombatPose = 1 << 4,
	Lean = 1 << 5,
	Aim = 1 << 6,
	Ik = 1 << 7,
	LocomotionAnimator = 1 << 8
}
