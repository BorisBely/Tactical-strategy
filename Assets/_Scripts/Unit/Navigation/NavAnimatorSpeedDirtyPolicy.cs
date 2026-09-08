using UnityEngine;

/// <summary>PERF-ARCH.2.7.3: mark animator dirty when smoothed speed tier changes enough.</summary>
public static class NavAnimatorSpeedDirtyPolicy
{
	public static bool ShouldMarkAnimatorDirty(
		float _speed01,
		ref float _lastSpeed01,
		float _quantizeStep,
		bool _hasLastSpeed)
	{
		float step = _quantizeStep > 0.0001f ? _quantizeStep : 0.002f;
		if (!_hasLastSpeed)
		{
			_lastSpeed01 = _speed01;
			return true;
		}

		if (Mathf.Abs(_speed01 - _lastSpeed01) < step)
			return false;

		_lastSpeed01 = _speed01;
		return true;
	}
}
