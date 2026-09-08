using UnityEngine;

/// <summary>PERF-ARCH.2.7.2: mark facing dirty only when movement direction changes enough.</summary>
public static class NavMovementDirectionDirtyPolicy
{
	public static bool ShouldMarkFacingDirty(
		bool _isMoving,
		Vector3 _currentDirectionPlanar,
		ref Vector3 _lastDirectionPlanar,
		ref bool _hasLastDirection,
		float _thresholdDegrees)
	{
		if (!_isMoving)
		{
			_hasLastDirection = false;
			return false;
		}

		_currentDirectionPlanar.y = 0f;
		if (_currentDirectionPlanar.sqrMagnitude < 1e-6f)
			return false;

		_currentDirectionPlanar.Normalize();
		if (!_hasLastDirection)
		{
			_lastDirectionPlanar = _currentDirectionPlanar;
			_hasLastDirection = true;
			return true;
		}

		float threshold = _thresholdDegrees > 0f ? _thresholdDegrees : 2f;
		float angle = Vector3.Angle(_lastDirectionPlanar, _currentDirectionPlanar);
		if (angle < threshold)
			return false;

		_lastDirectionPlanar = _currentDirectionPlanar;
		return true;
	}
}
