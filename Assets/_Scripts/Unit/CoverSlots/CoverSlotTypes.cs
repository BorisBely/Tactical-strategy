using UnityEngine;

/// <summary>
/// Peek posture of a cover slot. Geometry-derived, deterministic, no Prone.
/// </summary>
public enum CoverPeekKind : byte
{
	None = 0,
	SideLeft = 1,
	SideRight = 2,
	OverTop = 3,
	DirectStanding = 4,
	Window = 6
}

/// <summary>
/// Selectable peek mode of a cover unit. Aiming is the default aimed peek; Blind is the second
/// peek mode: hide behind the cover and fire overhead with the full-body Crouch_WeaponHold_Overhead pose.
/// </summary>
public enum CoverPeekMode : byte
{
	Aiming = 0,
	Blind = 1
}

/// <summary>
/// Full-body Blind cover pose kind selected per cover slot: crouch Overhead over a low second
/// cover, or standing right-edge BlindRight around a tall wall/corner.
/// </summary>
public enum CoverBlindPoseKind : byte
{
	None = 0,
	Overhead = 1,
	SideRight = 2,
	SideLeft = 3
}

/// <summary>
/// Exposure of a Hide state. Hide is always fully hidden; Peek exposes.
/// </summary>
public enum CoverExposure : byte
{
	Exposed = 0,
	Hidden = 1
}

/// <summary>
/// Stable pose identifiers shared by the slot contract, ghost pose and animator mapping.
/// </summary>
public static class CoverPoseIds
{
	public const string OverTop = "OverTop";
	public const string SideLeft = "SideLeft";
	public const string SideRight = "SideRight";
	public const string DirectStanding = "DirectStanding";
	public const string Window = "Window";
	public const string HideCrouch = "Crouch";
	public const string Overhead = "Overhead";
}

/// <summary>
/// Exposed pose of a slot: what the player sees and occupies by default.
/// </summary>
public struct CoverPeekState
{
	public Vector3 Position;
	public CoverStance Stance;
	public string PoseId;
	public CoverPeekKind Kind;
	public Vector3 Direction;
	public Vector3 ObservationPoint;
	public Vector3 MuzzlePoint;
}

/// <summary>
/// Full concealment state of the same slot. No PeekKind and no exposure point.
/// </summary>
public struct CoverHideState
{
	public Vector3 Position;
	public CoverStance Stance;
	public string PoseId;
	public string HidePoseId;
	public Vector3 Direction;
	public CoverExposure Exposure;
}

/// <summary>
/// Player order intent. ExplicitZoneId/ExplicitApproachDirection lock the clicked side of a
/// door/window (Opening/Window) for simple click and hover; drag overrides this intent.
/// </summary>
public struct CoverPlanIntent
{
	public int ExplicitZoneId;
	public Vector3 ExplicitApproachDirection;

	public bool HasExplicitOpeningSide
	{
		get
		{
			if (ExplicitZoneId <= 0)
				return false;
			Vector3 direction = ExplicitApproachDirection;
			direction.y = 0f;
			return direction.sqrMagnitude > 0.0001f;
		}
	}
}

/// <summary>
/// One deterministic position on a cover zone with Peek and Hide states.
/// </summary>
public struct CoverSlot
{
	public int SlotId;
	public int ZoneId;
	public int ClusterId;
	public ProtectionZoneType ZoneType;
	public int GeometryVersion;
	public Vector3 Anchor;
	public Vector3 Facing;
	public float ProtectionHeight;
	public int SlotOrdinal;
	public int Capacity;
	public CoverPeekState Peek;
	public CoverHideState Hide;
}
