using UnityEngine;

/// <summary>
/// Result of a single vision detection for one candidate in the current scan frame.
/// Physical facts only — not knowledge / DetectionProgress / PerceivedContact.
/// </summary>
public struct VisionObservation
{
	public Transform Target;
	public Vector3 Position;
	public Vector3 AimPoint;
	public bool HasAimPoint;
	public float DistanceSq;
	public bool IsVisible;

	/// <summary>Body sample that produced the aim point. Legs/pelvis never appear here.</summary>
	public VisionVisiblePart VisiblePart;

	/// <summary>Silhouette exposure: Open chest, Partial head/flank, Hidden.</summary>
	public VisionCoverState CoverState;

	/// <summary>Horizontal angle (degrees) from observer forward XZ to aim/target point. 0 = center of gaze.</summary>
	public float FovOffsetDegrees;

	/// <summary>
	/// Stepped sensor exposure (0..1): 1 chest, 0.5 crown, 0.3 flank, 0 hidden.
	/// Hit zones are damage-only; the sensor reads one collider ladder.
	/// </summary>
	public float Exposure01;

	/// <summary>Which filter produced this observation. Knowledge does not branch on this.</summary>
	public VisionObservationSource Source;

	/// <summary>Focused / peripheral eye zone. Optic observations are focused.</summary>
	public VisionObservationZone Zone;
}

public enum VisionObservationSource
{
	Eye = 0,
	Optic = 1
}

public enum VisionObservationZone
{
	Focused = 0,
	Peripheral = 1
}
