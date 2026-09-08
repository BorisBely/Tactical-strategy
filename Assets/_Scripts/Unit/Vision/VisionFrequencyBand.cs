/// <summary>
/// ARCH.2.10 scheduling band (§30). Compute cadence only — not detection semantics.
/// Maps onto G8 <see cref="VisionScanTier"/> work types without replacing them.
/// </summary>
public enum VisionFrequencyBand
{
	Far = 0,
	Normal = 1,
	Combat = 2,
	Critical = 3
}
