using UnityEngine;

/// <summary>
/// Stepped single-sensor exposure ladder for the 1-collider vision sensor
/// (chest → crown → flanks, early exit, max 4 rays per pair).
/// Pure math, no physics — fully covered by EditMode tests.
/// Hit zones stay damage-only; the sensor reads only these steps.
/// </summary>
public static class VisionSteppedExposure
{
	#region Constants
	/// <summary>Chest center visible: full exposure, aim at the chest.</summary>
	public const float ChestExposure = 1f;

	/// <summary>Chest hidden, crown visible (parapet / trench / window): half exposure.</summary>
	public const float CrownExposure = 0.5f;

	/// <summary>
	/// Chest and crown hidden, a flank sticks out from behind narrow cover
	/// (pillar / tree / corner): deliberately below the detection acquire
	/// threshold (0.25) with a small margin, so limb-only visibility creeps
	/// instead of snapping to detected. Aim at the visible flank, never chest.
	/// </summary>
	public const float FlankExposure = 0.3f;

	public const float HiddenExposure = 0f;

	/// <summary>Standing target: no stance discount.</summary>
	public const float StandingFactor = 1f;

	/// <summary>Crouched target: detected noticeably slower at the same geometry.</summary>
	public const float CrouchFactor = 0.6f;

	/// <summary>Prone target: detected much slower at the same geometry.</summary>
	public const float ProneFactor = 0.35f;

	/// <summary>
	/// Inward inset from the chest side surface for flank probes: the probe
	/// point must sit ON the body (not in the air beside it), otherwise the
	/// ray can never terminate on the target.
	/// </summary>
	public const float FlankEdgeInsetMeters = 0.02f;

	/// <summary>Lowest crown probe height above the chest center, used when no head collider exists.</summary>
	public const float CrownFallbackHeightMeters = 0.35f;
	#endregion

	#region Public Methods
	/// <summary>Exposure for a ladder step. Unknown steps map to hidden.</summary>
	public static float ExposureForStep(VisionSteppedStep _step)
	{
		switch (_step)
		{
			case VisionSteppedStep.Chest:
				return ChestExposure;
			case VisionSteppedStep.Crown:
				return CrownExposure;
			case VisionSteppedStep.Flank:
				return FlankExposure;
			default:
				return HiddenExposure;
		}
	}

	/// <summary>Visibility discount for the target's stance. Unknown stance = standing.</summary>
	public static float StanceFactor(LocomotionStance _stance)
	{
		switch (_stance)
		{
			case LocomotionStance.Crouch:
				return CrouchFactor;
			case LocomotionStance.Prone:
				return ProneFactor;
			default:
				return StandingFactor;
		}
	}

	/// <summary>Stepped exposure × stance, clamped to 0..1. This is the E fed into Q.</summary>
	public static float Combine(float _stepExposure, LocomotionStance _stance)
	{
		return Mathf.Clamp01(_stepExposure * StanceFactor(_stance));
	}

	/// <summary>
	/// Flank probe half-offset from the chest center along the target's
	/// shoulder axis. Positive, strictly inside the chest half-width so the
	/// probe point stays on the body surface.
	/// </summary>
	public static float FlankHalfOffset(float _chestHalfWidthMeters)
	{
		return Mathf.Max(_chestHalfWidthMeters - FlankEdgeInsetMeters, 0.01f);
	}
	#endregion
}

/// <summary>Which rung of the stepped sensor ladder produced the observation.</summary>
public enum VisionSteppedStep
{
	Hidden = 0,
	Chest = 1,
	Crown = 2,
	Flank = 3
}
