using UnityEngine;

/// <summary>
/// Geometric end of a Surface. Runtime derivative, not a baked ProtectionZone.
/// </summary>
public enum SurfaceEndSide
{
	Left = 0,
	Right = 1
}

/// <summary>
/// Left/Right of one Surface. Position = Center ± Axis * Width/2. Not Edge_Left / PeekPoint.
/// </summary>
public readonly struct SurfaceEnd
{
	#region Public Fields
	public readonly SurfaceEndSide Side;
	public readonly Vector3 Position;
	public readonly Vector3 Axis;
	public readonly Vector3 Normal;
	public readonly Vector3 Tangent;
	public readonly float GeometricT;
	#endregion

	#region Constructors
	public SurfaceEnd(
		SurfaceEndSide _side,
		Vector3 _position,
		Vector3 _axis,
		Vector3 _normal,
		Vector3 _tangent,
		float _geometricT)
	{
		Side = _side;
		Position = _position;
		Axis = _axis;
		Normal = _normal;
		Tangent = _tangent;
		GeometricT = _geometricT;
	}
	#endregion
}

/// <summary>
/// Stance candidate on one Surface. Interior vs end are solver internals, not two bake zones.
/// </summary>
public readonly struct SurfaceStanceCandidate
{
	#region Public Fields
	public readonly bool IsEnd;
	public readonly SurfaceEndSide Side;
	public readonly float IntervalT;
	public readonly Vector3 StancePosition;
	public readonly bool Suitable;
	public readonly ZonePositionFailureReason Reason;
	#endregion

	#region Constructors
	public SurfaceStanceCandidate(
		bool _isEnd,
		SurfaceEndSide _side,
		float _intervalT,
		Vector3 _stancePosition,
		bool _suitable,
		ZonePositionFailureReason _reason)
	{
		IsEnd = _isEnd;
		Side = _side;
		IntervalT = _intervalT;
		StancePosition = _stancePosition;
		Suitable = _suitable;
		Reason = _reason;
	}
	#endregion

	#region Public Properties
	public static SurfaceStanceCandidate Interior(
		float _intervalT,
		Vector3 _stance,
		bool _suitable,
		ZonePositionFailureReason _reason)
	{
		return new SurfaceStanceCandidate(false, SurfaceEndSide.Left, _intervalT, _stance, _suitable, _reason);
	}

	public static SurfaceStanceCandidate End(
		SurfaceEndSide _side,
		float _intervalT,
		Vector3 _stance,
		bool _suitable,
		ZonePositionFailureReason _reason)
	{
		return new SurfaceStanceCandidate(true, _side, _intervalT, _stance, _suitable, _reason);
	}
	#endregion
}

/// <summary>
/// #13.2D.10 end-selection result. BothValidUseInterior is not an end stance.
/// </summary>
public enum SurfaceEndSelection
{
	None = 0,
	Left = 1,
	Right = 2,
	BothValidUseInterior = 3
}

/// <summary>
/// Runtime suitability of one Surface end. Not a baked Edge / WallEnd / PeekPoint.
/// </summary>
public readonly struct SurfaceEndSuitability
{
	#region Public Fields
	public readonly SurfaceEndSide Side;
	public readonly Vector3 Position;
	public readonly Vector3 StancePosition;
	public readonly Vector3 Normal;
	public readonly float IntervalT;
	public readonly int SideSign;
	public readonly bool GeometricValid;
	public readonly bool NavValid;
	public readonly bool UnitFit;
	public readonly bool ClearanceValid;
	public readonly bool ThreatFit;
	public readonly bool Valid;
	public readonly ZonePositionFailureReason Reason;
	#endregion

	#region Constructors
	public SurfaceEndSuitability(
		SurfaceEndSide _side,
		Vector3 _position,
		Vector3 _stancePosition,
		Vector3 _normal,
		float _intervalT,
		int _sideSign,
		bool _geometricValid,
		bool _navValid,
		bool _unitFit,
		bool _clearanceValid,
		bool _threatFit,
		bool _valid,
		ZonePositionFailureReason _reason)
	{
		Side = _side;
		Position = _position;
		StancePosition = _stancePosition;
		Normal = _normal;
		IntervalT = _intervalT;
		SideSign = _sideSign;
		GeometricValid = _geometricValid;
		NavValid = _navValid;
		UnitFit = _unitFit;
		ClearanceValid = _clearanceValid;
		ThreatFit = _threatFit;
		Valid = _valid;
		Reason = _reason;
	}
	#endregion

	#region Public Methods
	public SurfaceStanceCandidate ToCandidate()
	{
		return SurfaceStanceCandidate.End(Side, IntervalT, StancePosition, Valid, Reason);
	}
	#endregion
}
