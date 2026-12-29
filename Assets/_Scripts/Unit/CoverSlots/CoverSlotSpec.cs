/// <summary>
/// Implementation constants of the new cover slot system (stage 2). Deterministic geometry,
/// pinned by EditMode tests; not a balance freeze.
/// </summary>
public static class CoverSlotSpec
{
	public const float CapsuleRadius = 0.30f;
	public const float ClearanceMeters = 0.05f;
	public const float SlotWidth = 2f * CapsuleRadius + ClearanceMeters;
	public const float SlotStep = 0.80f;
	public const float EndCenterMargin = 0.45f;
	public const float Standoff = 0.45f;
	/// <summary>
	/// Minimum free space from a slot-bearing cover face to the nearest blocker along the
	/// outward side normal (standoff + capsule + passable approach depth).
	/// </summary>
	public const float OpenApproachDepth = 1.8f;
	public const float SidePeekOffset = 0.30f;
	public const float SidePeekYawDegrees = 25.0f;
	/// <summary>Side-slot root offset from the anchor toward the edge peek point (fixed-peek style).</summary>
	public const float SideRootOffsetMeters = 0.20f;
	public const float CornerPeekYawDegrees = 25.0f;
	public const float CornerAnchorExtra = 0.15f;
	public const float TallWallEndInset = 0.15f;
	public const float TallWallEndPeekOffset = 0.45f;
	public const float TallWallEndMinWidth = 2.0f;
	public const float TallWallSingleSlotMinWidth = 0.9f;
	public const float PathExtraDetourAllowance = 5.0f;
	public const float PathClickAllowance = 4.0f;
	public const float StandingEyeHeight = 1.60f;
	public const float MuzzleForwardOffset = 0.30f;
	public const float MaxSnapDistance = 0.50f;
	public const float PreviewTtlSeconds = 2.0f;
	public const int DefaultBatch = 24;
}
