/// <summary>ARCH.2.13.5: maps unified importance → frozen domain policy inputs.</summary>
public static class PerformanceLodDomainMapping
{
	public static PresentationLodBand ToPresentationBand(UnitPerformanceImportance _importance)
	{
		switch (_importance)
		{
			case UnitPerformanceImportance.Critical:
			case UnitPerformanceImportance.High:
				return PresentationLodBand.Near;
			case UnitPerformanceImportance.Normal:
				return PresentationLodBand.Normal;
			case UnitPerformanceImportance.Low:
				return PresentationLodBand.Far;
			default:
				return PresentationLodBand.VeryFar;
		}
	}

	public static HudLodBand ToHudBand(
		UnitPerformanceImportance _importance,
		bool _selected,
		bool _visible)
	{
		if (_selected)
			return HudLodBand.Full;
		if (!_visible)
			return HudLodBand.Off;
		switch (_importance)
		{
			case UnitPerformanceImportance.Critical:
			case UnitPerformanceImportance.High:
				return HudLodBand.Reduced;
			case UnitPerformanceImportance.Normal:
				return HudLodBand.Reduced;
			case UnitPerformanceImportance.Low:
				return HudLodBand.Minimal;
			default:
				return HudLodBand.Off;
		}
	}

	public static VisionFrequencyBand ToVisionBandFloor(
		UnitPerformanceImportance _importance,
		bool _immediateThreat)
	{
		if (_immediateThreat)
			return VisionFrequencyBand.Critical;
		switch (_importance)
		{
			case UnitPerformanceImportance.Critical:
				return VisionFrequencyBand.Critical;
			case UnitPerformanceImportance.High:
				return VisionFrequencyBand.Combat;
			case UnitPerformanceImportance.Normal:
				return VisionFrequencyBand.Normal;
			default:
				return VisionFrequencyBand.Far;
		}
	}

	public static float AiIntervalMultiplier(UnitPerformanceImportance _importance)
	{
		switch (_importance)
		{
			case UnitPerformanceImportance.Far:
				return 2.5f;
			case UnitPerformanceImportance.Low:
				return 1.75f;
			case UnitPerformanceImportance.Normal:
				return 1f;
			default:
				return 1f;
		}
	}
}
