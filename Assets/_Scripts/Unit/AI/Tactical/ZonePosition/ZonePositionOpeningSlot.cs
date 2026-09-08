using UnityEngine;

/// <summary>
/// Runtime stance slots of one Opening. Not baked zones. Not CoverPoint.
/// Canonical tie-break order is enum order: Left, Right, Inside, Outside.
/// </summary>
public enum OpeningSlotKind
{
	Left = 0,
	Right = 1,
	Inside = 2,
	Outside = 3
}

/// <summary>
/// Geometric jamb of one Opening. Runtime derivative of OpeningCenter ± Axis * offset.
/// Not a ProtectionZone and not a CoverPoint.
/// </summary>
public readonly struct OpeningJamb
{
	#region Public Fields
	public readonly OpeningSlotKind Side;
	public readonly Vector3 Position;
	public readonly Vector3 Axis;
	public readonly Vector3 Normal;
	public readonly Vector3 Tangent;
	#endregion

	#region Constructors
	public OpeningJamb(
		OpeningSlotKind _side,
		Vector3 _position,
		Vector3 _axis,
		Vector3 _normal,
		Vector3 _tangent)
	{
		Side = _side;
		Position = _position;
		Axis = _axis;
		Normal = _normal;
		Tangent = _tangent;
	}
	#endregion
}

/// <summary>
/// Runtime domain of one baked Opening. Jambs and inside/outside are derived, not extra zones.
/// </summary>
public readonly struct OpeningPositionDomain
{
	#region Public Fields
	public readonly Vector3 Center;
	public readonly Vector3 Axis;
	public readonly Vector3 Normal;
	public readonly float Width;
	public readonly float Depth;
	public readonly float LeftOffset;
	public readonly float RightOffset;
	public readonly OpeningJamb LeftJamb;
	public readonly OpeningJamb RightJamb;
	public readonly ProtectionCapabilities Capabilities;
	#endregion

	#region Constructors
	public OpeningPositionDomain(
		Vector3 _center,
		Vector3 _axis,
		Vector3 _normal,
		float _width,
		float _depth,
		float _leftOffset,
		float _rightOffset,
		in OpeningJamb _leftJamb,
		in OpeningJamb _rightJamb,
		ProtectionCapabilities _capabilities)
	{
		Center = _center;
		Axis = _axis;
		Normal = _normal;
		Width = _width;
		Depth = _depth;
		LeftOffset = _leftOffset;
		RightOffset = _rightOffset;
		LeftJamb = _leftJamb;
		RightJamb = _rightJamb;
		Capabilities = _capabilities;
	}
	#endregion

	#region Public Properties
	public bool HasBothJambs =>
		LeftJamb.Position != RightJamb.Position &&
		LeftJamb.Tangent.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr &&
		RightJamb.Tangent.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr;
	#endregion
}

/// <summary>
/// Stance on one Opening slot. Solver internal. Not a CoverPoint.
/// </summary>
public readonly struct OpeningStanceCandidate
{
	#region Public Fields
	public readonly OpeningSlotKind Kind;
	public readonly Vector3 StancePosition;
	public readonly Vector3 DesiredFacing;
	public readonly bool Suitable;
	public readonly ZonePositionFailureReason Reason;
	#endregion

	#region Constructors
	public OpeningStanceCandidate(
		OpeningSlotKind _kind,
		Vector3 _stancePosition,
		Vector3 _desiredFacing,
		bool _suitable,
		ZonePositionFailureReason _reason)
	{
		Kind = _kind;
		StancePosition = _stancePosition;
		DesiredFacing = _desiredFacing;
		Suitable = _suitable;
		Reason = _reason;
	}
	#endregion
}
