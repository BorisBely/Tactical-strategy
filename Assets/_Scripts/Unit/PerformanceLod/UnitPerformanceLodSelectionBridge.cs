using UnityEngine;

/// <summary>ARCH.2.13.6: selection → unified LOD dirty.</summary>
public static class UnitPerformanceLodSelectionBridge
{
	public static void NotifySelectionChanged(GameObject _unit, bool _selected)
	{
		if (_unit == null)
			return;
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(_unit);
		lod.NotifySelectionChanged(_selected);
	}
}
