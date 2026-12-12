using UnityEngine;

/// <summary>ARCH.2.11.7: distance-based local presentation LOD bands.</summary>
public static class PresentationLodPolicy
{
	public const float DefaultNearMeters = 25f;
	public const float DefaultNormalMeters = 60f;
	public const float DefaultFarMeters = 120f;
	/// <summary>Hand IK stays alive past the VeryFar presentation band while the unit is on screen-scale.</summary>
	public const float DefaultHandIkMaxMeters = 200f;

	public static PresentationLodBand ResolveBand(float _distanceMeters)
	{
		float d = Mathf.Max(0f, _distanceMeters);
		if (d <= DefaultNearMeters)
			return PresentationLodBand.Near;
		if (d <= DefaultNormalMeters)
			return PresentationLodBand.Normal;
		if (d <= DefaultFarMeters)
			return PresentationLodBand.Far;
		return PresentationLodBand.VeryFar;
	}

	public static float IkIntervalSeconds(PresentationLodBand _band)
	{
		switch (_band)
		{
			case PresentationLodBand.Near:
				return 0f;
			case PresentationLodBand.Normal:
				return 0.1f;
			case PresentationLodBand.Far:
				return 0.35f;
			default:
				return 999f;
		}
	}

	public static float AimIntervalSeconds(PresentationLodBand _band)
	{
		switch (_band)
		{
			case PresentationLodBand.Near:
				return 0f;
			case PresentationLodBand.Normal:
				return 0.08f;
			case PresentationLodBand.Far:
				return 0.25f;
			default:
				return 999f;
		}
	}

	public static bool AllowsIk(PresentationLodBand _band, float _distanceMeters)
	{
		if (_band != PresentationLodBand.VeryFar)
			return true;

		// Performance-LOD maps >80 m to VeryFar; hand IK must still hold on RTS views.
		return _distanceMeters > 0f && _distanceMeters <= DefaultHandIkMaxMeters;
	}

	public static bool AllowsAim(PresentationLodBand _band) => _band != PresentationLodBand.VeryFar;
}
