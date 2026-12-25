using UnityEngine;

/// <summary>
/// One selected cover face/object for a hover/order: single zone and the active side facing the unit/cursor.
/// </summary>
public struct CoverSlotTarget
{
	public int ZoneId;
	public ProtectionZoneType ZoneType;
	public Vector3 ActiveNormal;
	public Vector3 FaceCenter;
	public float Width;
	public bool IsValid;
}
