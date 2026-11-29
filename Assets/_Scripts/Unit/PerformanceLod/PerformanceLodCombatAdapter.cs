/// <summary>
/// ARCH combat LOD: tick interval for weapon combat processors by unit importance.
/// Near combat ticks at 20 Hz, normal at ~12 Hz, far/low at 8 Hz.
/// Mirrors <see cref="PerformanceLodAiAdapter"/> (that one only scales AI decisions).
/// </summary>
public static class PerformanceLodCombatAdapter
{
	public static float TickIntervalSeconds(UnitPerformanceImportance _importance)
	{
		switch (_importance)
		{
			case UnitPerformanceImportance.Critical:
			case UnitPerformanceImportance.High:
				return 0.05f;
			case UnitPerformanceImportance.Normal:
				return 0.083f;
			default:
				return 0.125f;
		}
	}
}
