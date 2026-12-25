using UnityEngine;

/// <summary>
/// One selected cover face/object for a hover/order: zone id and the active side facing the unit/cursor.
/// </summary>
public struct CoverSlotTarget
{
	public int ZoneId;
	public Vector3 ActiveNormal;
	public bool IsValid;
}
