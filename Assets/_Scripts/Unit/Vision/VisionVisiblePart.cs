/// <summary>
/// Which body sample produced the current visibility result. Aim point belongs to this part.
/// Legs/pelvis are damage-only zones and never produce a target sample.
/// </summary>
public enum VisionVisiblePart
{
	None = 0,
	Chest = 1,
	Head = 2,
	LeftFlank = 3,
	RightFlank = 4
}

/// <summary>
/// How much of the target silhouette is physically exposed to the observer.
/// Open = chest sample, Partial = head/flank sample, Hidden = no sample.
/// </summary>
public enum VisionCoverState
{
	Hidden = 0,
	Partial = 1,
	Open = 2
}
