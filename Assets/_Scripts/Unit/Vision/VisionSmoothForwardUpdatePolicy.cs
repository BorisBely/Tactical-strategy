using UnityEngine;

/// <summary>
/// PERF-FIX.0: decides when <see cref="UnitVision"/> should run vision-forward smoothing.
/// Pure logic for EditMode tests and runtime throttle (no per-frame work without input change).
/// </summary>
public static class VisionSmoothForwardUpdatePolicy
{
	#region Nested Types
	public struct State
	{
		public Vector3 SmoothedForwardXZ;
		public Vector3 LastRawForwardXZ;
		public float LastUpdateTime;
		public float LastRootYaw;
		public bool WasLocomoting;
	}

	public struct Config
	{
		public float MinAngleDegrees;
		public float MaxStaleSeconds;
		public float RootYawThresholdDegrees;

		public static Config Default => new Config
		{
			MinAngleDegrees = 0.25f,
			MaxStaleSeconds = 0.35f,
			RootYawThresholdDegrees = 0.25f
		};
	}
	#endregion

	#region Public Methods
	public static bool ShouldUpdate(
		in State _state,
		in Config _config,
		float _now,
		Vector3 _rawForwardXZ,
		bool _isLocomoting,
		float _rootYaw,
		bool _forceUpdate)
	{
		if (_forceUpdate)
			return true;

		if (_state.SmoothedForwardXZ.sqrMagnitude < 1e-6f)
			return true;

		if (_config.MaxStaleSeconds > 0f && _now - _state.LastUpdateTime >= _config.MaxStaleSeconds)
			return true;

		if (_isLocomoting != _state.WasLocomoting)
			return true;

		float minAngle = _config.MinAngleDegrees > 0f ? _config.MinAngleDegrees : 0.25f;

		if (_state.LastRawForwardXZ.sqrMagnitude > 1e-6f &&
		    Vector3.Angle(_state.LastRawForwardXZ, _rawForwardXZ) >= minAngle)
			return true;

		if (Vector3.Angle(_state.SmoothedForwardXZ, _rawForwardXZ) >= minAngle)
			return true;

		float yawThreshold = _config.RootYawThresholdDegrees > 0f
			? _config.RootYawThresholdDegrees
			: minAngle;
		if (Mathf.Abs(Mathf.DeltaAngle(_state.LastRootYaw, _rootYaw)) >= yawThreshold)
			return true;

		return false;
	}

	public static State RecordUpdate(
		in State _state,
		float _now,
		Vector3 _rawForwardXZ,
		Vector3 _smoothedForwardXZ,
		bool _isLocomoting,
		float _rootYaw)
	{
		State next = _state;
		next.LastUpdateTime = _now;
		next.LastRawForwardXZ = _rawForwardXZ;
		next.SmoothedForwardXZ = _smoothedForwardXZ;
		next.WasLocomoting = _isLocomoting;
		next.LastRootYaw = _rootYaw;
		return next;
	}
	#endregion
}
