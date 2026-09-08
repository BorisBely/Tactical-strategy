using UnityEngine;

/// <summary>ARCH.2.12.7: selection/combat/distance HUD LOD bands.</summary>
public static class HudLodPolicy
{
	public const float DefaultNearMeters = 30f;
	public const float DefaultFarMeters = 80f;

	public static HudLodBand Resolve(bool _selected, bool _combatRelevant, float _distanceMeters, bool _visible)
	{
		if (_selected)
			return HudLodBand.Full;
		if (!_visible)
			return HudLodBand.Off;
		if (_combatRelevant && _distanceMeters <= DefaultNearMeters)
			return HudLodBand.Reduced;
		if (_distanceMeters <= DefaultNearMeters)
			return HudLodBand.Reduced;
		if (_distanceMeters <= DefaultFarMeters)
			return HudLodBand.Minimal;
		return HudLodBand.Off;
	}

	public static float ContentRefreshIntervalSeconds(HudLodBand _band)
	{
		switch (_band)
		{
			case HudLodBand.Full:
				return 0f;
			case HudLodBand.Reduced:
				return 0.15f;
			case HudLodBand.Minimal:
				return 0.5f;
			default:
				return 999f;
		}
	}

	public static float WorldMarkerIntervalSeconds(HudLodBand _band)
	{
		switch (_band)
		{
			case HudLodBand.Full:
				return 0f;
			case HudLodBand.Reduced:
				return 0.05f;
			case HudLodBand.Minimal:
				return 0.2f;
			default:
				return 999f;
		}
	}

	public static bool AllowsHud(HudLodBand _band) => _band != HudLodBand.Off;
}
