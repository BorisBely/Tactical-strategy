using UnityEngine;

/// <summary>
/// Pure decisions for the ally-blocked fire sidestep: a small lateral step (0.5–1 m)
/// that opens the firing line. No physics or NavMesh queries here.
/// </summary>
public static class UnitAllyFireStepPolicy
{
	#region Constants
	public const float MinStepMeters = 0.5f;
	public const float MiddleStepMeters = 0.75f;
	public const float MaxStepMeters = 1.0f;
	public const float MaxBlockerDistanceMeters = 2.0f;
	public const float NavSampleRadiusMeters = 0.30f;
	public const float UnitClearanceRadiusMeters = 0.35f;
	public const float LoFClearanceMarginMeters = 0.15f;
	public const float PathExtraSlackMeters = 0.55f;
	public const float AnchorToleranceMeters = 0.03f;
	public const float RetryCooldownSeconds = 0.5f;
	public const float FailureCooldownSeconds = 1.0f;

	public static readonly float[] StepDistances =
	{
		MinStepMeters,
		MiddleStepMeters,
		MaxStepMeters
	};
	#endregion

	#region Public Methods
	public static bool IsBlockerClose(float _blockerDistance)
	{
		return _blockerDistance >= 0f && _blockerDistance <= MaxBlockerDistanceMeters;
	}

	public static bool TryResolveFireDirection(
		Vector3 _fireOrigin,
		Vector3 _aimPoint,
		Vector3 _fallbackForward,
		out Vector3 _direction)
	{
		Vector3 delta = _aimPoint - _fireOrigin;
		delta.y = 0f;
		if (delta.sqrMagnitude < 0.0001f)
		{
			delta = _fallbackForward;
			delta.y = 0f;
		}

		float magnitude = delta.magnitude;
		if (magnitude < 0.0001f)
		{
			_direction = Vector3.forward;
			return false;
		}

		_direction = delta / magnitude;
		return true;
	}

	public static Vector3 ResolveLateral(Vector3 _fireDirection)
	{
		Vector3 lateral = Vector3.Cross(Vector3.up, _fireDirection);
		lateral.y = 0f;
		float magnitude = lateral.magnitude;
		return magnitude > 0.0001f ? lateral / magnitude : Vector3.right;
	}

	public static Vector3 BuildCandidate(Vector3 _current, Vector3 _lateral, float _signedDistance)
	{
		return _current + _lateral * _signedDistance;
	}

	/// <summary>Side away from the blocker relative to the fire line; tie goes right.</summary>
	public static int ResolvePreferredSideSign(Vector3 _current, Vector3 _lateral, Vector3 _blockerPosition)
	{
		Vector3 toBlocker = _blockerPosition - _current;
		toBlocker.y = 0f;
		float side = Vector3.Dot(toBlocker, _lateral);
		if (side > 0.001f)
			return -1;
		if (side < -0.001f)
			return 1;
		return 1;
	}

	public static bool IsWithinAnchorBudget(Vector3 _anchor, Vector3 _candidate)
	{
		return PlanarDistance(_anchor, _candidate) <= MaxStepMeters + AnchorToleranceMeters;
	}

	public static bool IsShortPath(float _pathLength, float _planarDistance)
	{
		if (_planarDistance < 0.05f || _pathLength < 0f)
			return false;

		return _planarDistance <= MaxStepMeters + NavSampleRadiusMeters + AnchorToleranceMeters &&
		       _pathLength <= _planarDistance * 1.5f + PathExtraSlackMeters;
	}

	public static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		float dx = _a.x - _b.x;
		float dz = _a.z - _b.z;
		return Mathf.Sqrt(dx * dx + dz * dz);
	}
	#endregion
}
