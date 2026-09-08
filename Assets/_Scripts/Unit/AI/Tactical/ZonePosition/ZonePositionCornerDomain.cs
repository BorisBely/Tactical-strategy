using UnityEngine;

/// <summary>
/// Runtime polar sector of one baked CornerPocket. Not a new ProtectionZone. Not a point O.
/// </summary>
public readonly struct CornerPositionDomain
{
	#region Public Fields
	public readonly Vector3 Vertex;
	public readonly Vector3 Facing;
	public readonly Vector3 ShoulderA;
	public readonly Vector3 ShoulderB;
	public readonly Vector3 NormalA;
	public readonly Vector3 NormalB;
	public readonly float RadiusMin;
	public readonly float RadiusMax;
	public readonly float HalfAngleDegrees;
	#endregion

	#region Constructors
	public CornerPositionDomain(
		Vector3 _vertex,
		Vector3 _facing,
		Vector3 _shoulderA,
		Vector3 _shoulderB,
		Vector3 _normalA,
		Vector3 _normalB,
		float _radiusMin,
		float _radiusMax,
		float _halfAngleDegrees)
	{
		Vertex = _vertex;
		Facing = _facing;
		ShoulderA = _shoulderA;
		ShoulderB = _shoulderB;
		NormalA = _normalA;
		NormalB = _normalB;
		RadiusMin = _radiusMin;
		RadiusMax = _radiusMax;
		HalfAngleDegrees = _halfAngleDegrees;
	}
	#endregion

	#region Public Properties
	public bool HasBothShoulders =>
		ShoulderA.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr &&
		ShoulderB.sqrMagnitude >= ZonePositionSurfaceMath.MinAxisSqr &&
		Mathf.Abs(Vector3.Dot(ShoulderA, ShoulderB)) < 0.98f;
	#endregion

	#region Public Methods
	public Vector3 Point(float _radius, float _signedAngleDegrees)
	{
		float angle = Mathf.Clamp(_signedAngleDegrees, -HalfAngleDegrees, HalfAngleDegrees);
		float radius = Mathf.Clamp(_radius, RadiusMin, RadiusMax);
		Vector3 dir = Quaternion.AngleAxis(angle, Vector3.up) * Facing;
		Vector3 point = Vertex + dir * radius;
		point.y = Vertex.y;
		return point;
	}

	public bool Contains(Vector3 _world)
	{
		Vector3 delta = _world - Vertex;
		delta.y = 0f;
		float radius = delta.magnitude;
		if (radius < RadiusMin - 0.001f || radius > RadiusMax + 0.001f)
			return false;
		if (delta.sqrMagnitude < ZonePositionSurfaceMath.MinAxisSqr)
			return false;
		return Vector3.Angle(Facing, delta) <= HalfAngleDegrees + 0.05f;
	}
	#endregion
}
