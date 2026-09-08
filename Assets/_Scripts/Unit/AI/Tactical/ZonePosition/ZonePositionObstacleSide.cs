using UnityEngine;

/// <summary>
/// OBB-local faces of one Obstacle. Runtime candidates, not baked zones.
/// North = +Axis. East = +Side (Cross(up, Axis)). Canonical order is enum order.
/// </summary>
public enum ObstacleSideKind
{
	North = 0,
	East = 1,
	South = 2,
	West = 3
}

/// <summary>
/// One runtime face of a baked Obstacle OBB. Interval is along Tangent after unit inset.
/// </summary>
public readonly struct ObstacleSide
{
	#region Public Fields
	public readonly ObstacleSideKind Kind;
	public readonly Vector3 Normal;
	public readonly Vector3 Tangent;
	public readonly Vector3 FaceCenter;
	public readonly float HalfLength;
	public readonly float HalfOut;
	public readonly float TMin;
	public readonly float TMax;
	#endregion

	#region Constructors
	public ObstacleSide(
		ObstacleSideKind _kind,
		Vector3 _normal,
		Vector3 _tangent,
		Vector3 _faceCenter,
		float _halfLength,
		float _halfOut,
		float _tMin,
		float _tMax)
	{
		Kind = _kind;
		Normal = _normal;
		Tangent = _tangent;
		FaceCenter = _faceCenter;
		HalfLength = _halfLength;
		HalfOut = _halfOut;
		TMin = _tMin;
		TMax = _tMax;
	}
	#endregion

	#region Public Properties
	public bool HasInterval => TMin <= TMax;

	public const int Count = 4;
	#endregion
}

/// <summary>
/// Runtime OBB of one Obstacle. Corners and sides are derived, not extra ProtectionZone records.
/// Extents convention matches bake: X = full thickness, Z = full length along Axis.
/// </summary>
public readonly struct ObstaclePositionDomain
{
	#region Public Fields
	public readonly Vector3 Center;
	public readonly Vector3 Axis;
	public readonly Vector3 Side;
	public readonly float HalfAlong;
	public readonly float HalfAcross;
	public readonly float Height;
	#endregion

	#region Constructors
	public ObstaclePositionDomain(
		Vector3 _center,
		Vector3 _axis,
		Vector3 _side,
		float _halfAlong,
		float _halfAcross,
		float _height)
	{
		Center = _center;
		Axis = _axis;
		Side = _side;
		HalfAlong = _halfAlong;
		HalfAcross = _halfAcross;
		Height = _height;
	}
	#endregion

	#region Public Methods
	public Vector3 Corner(int _index)
	{
		float along = (_index == 0 || _index == 1) ? HalfAlong : -HalfAlong;
		float across = (_index == 0 || _index == 2) ? HalfAcross : -HalfAcross;
		Vector3 point = Center + Axis * along + Side * across;
		point.y = Center.y;
		return point;
	}

	public void GetCorners(Vector3[] _corners)
	{
		if (_corners == null || _corners.Length < ObstacleSide.Count)
			return;
		for (int i = 0; i < ObstacleSide.Count; i++)
			_corners[i] = Corner(i);
	}
	#endregion
}

/// <summary>
/// Stance on one Obstacle face. Solver internal. Not a CoverPoint.
/// </summary>
public readonly struct ObstacleStanceCandidate
{
	#region Public Fields
	public readonly ObstacleSideKind Kind;
	public readonly Vector3 StancePosition;
	public readonly Vector3 DesiredFacing;
	public readonly bool Suitable;
	public readonly ZonePositionFailureReason Reason;
	#endregion

	#region Constructors
	public ObstacleStanceCandidate(
		ObstacleSideKind _kind,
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
