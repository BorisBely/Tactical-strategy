using UnityEngine;

/// <summary>
/// Global cover occupation settings (ADR-0019 / occupancy vision revision 4).
/// Simple RMB click radius is dynamic: 2 m per started pair of selected units.
/// </summary>
public static class CoverSystemSettings
{
	public const float MetersPerPair = 2.0f;
	public const int UnitsPerPair = 2;
	public const float UnitDistanceRadiusFactor = 2.0f;
	public const float LocalPriorityBandMeters = 2.0f;
	public const float HoverFootprintSnapRadius = 3.0f;
	public const float OpeningClickZoneRadius = 0.35f;

	public static float ClickSearchRadius(int _selectedUnitCount)
	{
		if (_selectedUnitCount <= 0)
			return 0f;
		int pairs = (_selectedUnitCount + UnitsPerPair - 1) / UnitsPerPair;
		return MetersPerPair * pairs;
	}

	public static float DragSearchRadius(Vector3 _clickPoint, Vector3 _cursorPoint)
	{
		float dx = _cursorPoint.x - _clickPoint.x;
		float dz = _cursorPoint.z - _clickPoint.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
}
