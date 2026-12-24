/// <summary>
/// Implementation constants of the new cover slot system (stage 2). Deterministic geometry,
/// pinned by EditMode tests; not a balance freeze.
/// </summary>
public static class CoverSlotSpec
{
	public const float CapsuleRadius = 0.30f;
	public const float ClearanceMeters = 0.05f;
	public const float SlotWidth = 2f * CapsuleRadius + ClearanceMeters;
	public const float SlotStep = 0.70f;
	public const float EndMargin = 0.20f;
	public const float Standoff = 0.45f;
	public const float SidePeekOffset = 0.30f;
	public const float SidePeekYawDegrees = 25.0f;
	public const float PrimaryZoneBand = 0.90f;
	public const float DuplicateSlotRadius = 0.55f;
	public const float CornerPeekYawDegrees = 25.0f;
	public const float CornerAnchorExtra = 0.15f;
	public const float TallWallEndInset = 0.15f;
	public const float TallWallEndPeekOffset = 0.45f;
	public const float TallWallEndMinWidth = 2.0f;
	public const float TallWallSingleSlotMinWidth = 0.9f;
	public const float FallbackStep = 0.70f;
	public const float FallbackMaxRadius = 10.0f;
	public const float HoverRadius = 3.0f;
	public const float BucketSize = 12.0f;
	public const float StandingEyeHeight = 1.60f;
	public const float CrouchEyeHeight = 0.95f;
	public const float MuzzleForwardOffset = 0.30f;
	public const float MaxSnapDistance = 0.50f;
	public const float PreviewTtlSeconds = 2.0f;
	public const int FallbackBatch = 24;
}
