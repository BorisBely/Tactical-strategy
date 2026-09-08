/// <summary>ARCH.2.13.5: AI scheduler budget adapter — defers non-emergency work for far units.</summary>
public static class PerformanceLodAiAdapter
{
	public static bool ShouldDeferScheduledDecision(
		UnitPerformanceImportance _importance,
		bool _decisionEmergency)
	{
		if (_decisionEmergency)
			return false;
		return _importance <= UnitPerformanceImportance.Low;
	}

	public static float IntervalMultiplier(UnitPerformanceImportance _importance) =>
		PerformanceLodDomainMapping.AiIntervalMultiplier(_importance);
}
