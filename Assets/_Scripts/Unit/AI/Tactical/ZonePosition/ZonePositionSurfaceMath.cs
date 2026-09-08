using UnityEngine;

/// <summary>
/// #13.2D.1 Surface interval and stance math. Continuous segment, not CoverPoint list.
/// </summary>
public static class ZonePositionSurfaceMath
{
	#region Constants
	public const float MinAxisSqr = 0.0001f;
	public const float ProtectionSideDot = 0.1f;
	private const float c_OutsideEpsilon = 0.05f;
	#endregion

	#region Public Methods
	public static bool TryPlanarUnit(Vector3 _value, out Vector3 _planar)
	{
		_planar = _value;
		_planar.y = 0f;
		if (_planar.sqrMagnitude < MinAxisSqr)
			return false;
		_planar.Normalize();
		return true;
	}

	public static bool TryBuildInterval(
		float _width,
		float _capsuleRadius,
		float _extraClearance,
		float _endMargin,
		out float _tMin,
		out float _tMax)
	{
		float half = _width * 0.5f;
		float inset = Mathf.Max(0f, _capsuleRadius) + Mathf.Max(0f, _extraClearance) + Mathf.Max(0f, _endMargin);
		_tMin = -half + inset;
		_tMax = half - inset;
		return _tMin <= _tMax;
	}

	public static int ProtectionSideSign(Vector3 _threatDirection, Vector3 _planarNormal)
	{
		Vector3 threat = _threatDirection;
		threat.y = 0f;
		if (threat.sqrMagnitude < MinAxisSqr || _planarNormal.sqrMagnitude < MinAxisSqr)
			return 1;
		threat.Normalize();
		if (Vector3.Dot(threat, _planarNormal) > ProtectionSideDot)
			return -1;
		return 1;
	}

	public static float OutsideOffset(float _standoffMeters, float _depth)
	{
		float standoff = Mathf.Max(0.05f, _standoffMeters);
		float halfDepth = Mathf.Max(0f, _depth) * 0.5f;
		return Mathf.Max(standoff, halfDepth + c_OutsideEpsilon);
	}

	public static Vector3 SurfacePoint(Vector3 _center, Vector3 _planarAxis, float _t)
	{
		return _center + _planarAxis * _t;
	}

	public static Vector3 StandPosition(
		Vector3 _surfacePoint,
		Vector3 _planarNormal,
		int _sideSign,
		float _outsideOffset)
	{
		int sign = _sideSign >= 0 ? 1 : -1;
		return _surfacePoint + _planarNormal * (sign * _outsideOffset);
	}

	/// <summary>
	/// Face the wall from the stance. Geometry-derived. Not ThreatDirection.
	/// </summary>
	public static Vector3 DesiredFacing(Vector3 _planarNormal, int _sideSign)
	{
		int sign = _sideSign >= 0 ? 1 : -1;
		return -_planarNormal * sign;
	}

	public static float AlongAxis(Vector3 _world, Vector3 _center, Vector3 _planarAxis)
	{
		Vector3 delta = _world - _center;
		delta.y = 0f;
		return Vector3.Dot(delta, _planarAxis);
	}
	#endregion
}
