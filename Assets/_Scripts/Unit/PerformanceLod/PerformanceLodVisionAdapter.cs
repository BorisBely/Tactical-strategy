/// <summary>ARCH.2.13.5: Vision frequency floor from unified importance.</summary>
public static class PerformanceLodVisionAdapter
{
	public static VisionFrequencyBand MergeBandFloor(
		VisionFrequencyBand _domainBand,
		UnitPerformanceImportance _importance,
		bool _immediateThreat)
	{
		VisionFrequencyBand floor = PerformanceLodDomainMapping.ToVisionBandFloor(_importance, _immediateThreat);
		return (VisionFrequencyBand)System.Math.Max((int)_domainBand, (int)floor);
	}
}
