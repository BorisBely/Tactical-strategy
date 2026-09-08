using UnityEngine;

/// <summary>ARCH.2.12.3: selection-driven HUD dirty without polling all units.</summary>
public static class UnitHudSelectionBridge
{
	public static void NotifySelectionChanged(GameObject _unit, bool _selected)
	{
		if (_unit == null)
			return;
		UnitHudPresentationHub hub = UnitHudPresentationHub.Ensure(_unit);
		hub.SetSelected(_selected);
		UnitPerformanceLodSelectionBridge.NotifySelectionChanged(_unit, _selected);
	}
}
