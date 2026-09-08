/// <summary>ARCH.2.13.5: presentation LOD adapter.</summary>
public static class PerformanceLodPresentationAdapter
{
	public static PresentationLodBand ResolveBand(UnitPerformanceLOD _lod)
	{
		if (_lod == null)
			return PresentationLodBand.Near;
		return PerformanceLodDomainMapping.ToPresentationBand(_lod.EffectiveImportance);
	}
}
