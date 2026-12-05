using UnityEngine;

/// <summary>
/// FPS-independent root turn step. Exponential smoothing keeps the old feel,
/// RotateTowards caps the maximum angular speed.
/// </summary>
public static class NavFacingRotationMath
{
	public static float ExponentialFactor(float _smoothingRate, float _deltaTime)
	{
		if (_smoothingRate <= 0f || _deltaTime <= 0f)
			return 1f;
		return 1f - Mathf.Exp(-_smoothingRate * _deltaTime);
	}

	public static Quaternion Step(
		Quaternion _current,
		Quaternion _target,
		float _smoothingRate,
		float _maxDegreesPerSecond,
		float _deltaTime)
	{
		if (_deltaTime <= 0f)
			return _current;

		float factor = ExponentialFactor(_smoothingRate, _deltaTime);
		Quaternion smoothed = Quaternion.Slerp(_current, _target, factor);
		float maxStep = Mathf.Max(0f, _maxDegreesPerSecond) * _deltaTime;
		return maxStep > 0f
			? Quaternion.RotateTowards(_current, smoothed, maxStep)
			: smoothed;
	}
}
