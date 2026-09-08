/// <summary>ARCH.2.13.5: HUD LOD adapter.</summary>
public static class PerformanceLodHudAdapter
{
	public static HudLodBand ResolveBand(UnitPerformanceLOD _lod, bool _selected, bool _visible)
	{
		if (_lod == null)
			return HudLodPolicy.Resolve(_selected, false, 0f, _visible);
		return PerformanceLodDomainMapping.ToHudBand(_lod.EffectiveImportance, _selected, _visible);
	}
}
