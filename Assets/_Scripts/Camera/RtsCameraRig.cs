using UnityEngine;

public sealed class RtsCameraRig
{
	#region Constants
	private const float c_FlightPitchLimit = 89f;
	#endregion

	#region Public Properties
	public float MoveSpeed { get; set; } = 10f;
	public float FastMoveMultiplier { get; set; } = 2.5f;
	public float MinDistance { get; set; } = 12f;
	public float MaxDistance { get; set; } = 100f;
	public float ZoomStep { get; set; } = 10f;
	public float MinPitch { get; set; } = 10f;
	public float MaxPitch { get; set; } = 85f;
	public float BoundsPadding { get; set; }
	public float MoveSmoothTime { get; set; } = 0.12f;
	public float RotationSmoothTime { get; set; } = 0.08f;
	public float ZoomSmoothTime { get; set; } = 0.1f;
	public float OrbitSpeedDegrees { get; set; } = 90f;
	public float MinFlightY { get; set; } = -10f;
	public float MaxFlightY { get; set; } = 150f;
	public bool ClampHorizontalBounds { get; set; }
	public Bounds WorldBounds { get; set; }

	public bool FreeFlyEnabled { get; private set; }
	public Vector3 Focus { get; private set; }
	public Vector3 TargetFocus { get; private set; }
	public float YawDegrees { get; private set; }
	public float TargetYawDegrees { get; private set; }
	public float PitchDegrees { get; private set; }
	public float TargetPitchDegrees { get; private set; }
	public float Distance { get; private set; } = 30f;
	public float TargetDistance { get; private set; } = 30f;
	#endregion

	#region Private Fields
	private bool m_RecoveringPitch;
	#endregion

	#region Public Methods
	public void Configure(
		float _moveSpeed,
		float _minDistance,
		float _maxDistance,
		float _zoomStep,
		float _boundsPadding)
	{
		MoveSpeed = Mathf.Max(0.01f, _moveSpeed);
		MinDistance = Mathf.Max(0.01f, _minDistance);
		MaxDistance = Mathf.Max(MinDistance, _maxDistance);
		ZoomStep = Mathf.Max(0.01f, _zoomStep);
		BoundsPadding = Mathf.Max(0f, _boundsPadding);
		TargetDistance = Mathf.Clamp(TargetDistance, MinDistance, MaxDistance);
		Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);
	}

	public void ConfigureSmoothing(float _moveSmoothTime, float _rotationSmoothTime, float _zoomSmoothTime)
	{
		MoveSmoothTime = Mathf.Max(0f, _moveSmoothTime);
		RotationSmoothTime = Mathf.Max(0f, _rotationSmoothTime);
		ZoomSmoothTime = Mathf.Max(0f, _zoomSmoothTime);
	}

	public void Reset(Vector3 _focus, float _yawDegrees, float _pitchDegrees, float _distance)
	{
		ResetInternal(_focus, _yawDegrees, _pitchDegrees, _distance, true);
	}

	public void ResetFromView(Vector3 _cameraPosition, Vector3 _target)
	{
		ResetFromViewInternal(_cameraPosition, _target, true);
	}

	public void ResetFromViewPreservingPitch(Vector3 _cameraPosition, Vector3 _target)
	{
		ResetFromViewInternal(_cameraPosition, _target, false);
	}

	public void SetFreeFly(bool _enabled)
	{
		if (FreeFlyEnabled == _enabled)
			return;

		Vector3 position = GetCameraPosition();

		if (_enabled)
		{
			FreeFlyEnabled = true;
			m_RecoveringPitch = false;
			Focus = position;
			TargetFocus = position;
			return;
		}

		Vector3 forward = GetForward(YawDegrees, PitchDegrees);
		FreeFlyEnabled = false;
		m_RecoveringPitch = PitchDegrees < MinPitch || PitchDegrees > MaxPitch;
		TargetPitchDegrees = Mathf.Clamp(TargetPitchDegrees, MinPitch, MaxPitch);
		Focus = position + forward * Distance;
		TargetFocus = Focus;
	}

	public void FocusOn(Vector3 _worldPoint)
	{
		Vector3 focus = Focus;
		focus.x = _worldPoint.x;
		focus.z = _worldPoint.z;
		focus = ClampPosition(focus);
		Focus = focus;
		TargetFocus = focus;
	}

	public void Apply(RtsCameraInput _input, float _deltaSeconds)
	{
		if (float.IsNaN(_deltaSeconds) || float.IsInfinity(_deltaSeconds) || _deltaSeconds <= 0f)
			return;

		if (_input.RotateHeld)
		{
			TargetYawDegrees = Mathf.Repeat(TargetYawDegrees - _input.LookDegrees.x, 360f);
			float minPitch = FreeFlyEnabled ? -c_FlightPitchLimit : MinPitch;
			float maxPitch = FreeFlyEnabled ? c_FlightPitchLimit : MaxPitch;
			TargetPitchDegrees = Mathf.Clamp(TargetPitchDegrees - _input.LookDegrees.y, minPitch, maxPitch);
		}

		if (IsFinite(_input.Orbit) && _input.Orbit != 0f)
		{
			TargetYawDegrees = Mathf.Repeat(
				TargetYawDegrees
					+ Mathf.Clamp(_input.Orbit, -1f, 1f) * OrbitSpeedDegrees * _deltaSeconds,
				360f);
		}

		if (IsFinite(_input.Zoom) && _input.Zoom != 0f)
		{
			if (FreeFlyEnabled)
			{
				TargetFocus += GetForward(TargetYawDegrees, TargetPitchDegrees)
					* (_input.Zoom * ZoomStep);
			}
			else
			{
				TargetDistance = Mathf.Clamp(
					TargetDistance - _input.Zoom * ZoomStep,
					MinDistance,
					MaxDistance);
			}
		}

		Vector2 move = _input.Move;
		if (move.sqrMagnitude > 1f)
			move.Normalize();

		if (move.sqrMagnitude > 0f)
		{
			float yawRadians = YawDegrees * Mathf.Deg2Rad;
			Vector3 horizontalForward = new Vector3(-Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
			Vector3 forward = FreeFlyEnabled
				? GetForward(YawDegrees, PitchDegrees)
				: horizontalForward;
			Vector3 right = Vector3.Cross(Vector3.up, horizontalForward).normalized;
			Vector3 direction = right * move.x + forward * move.y;

			if (direction.sqrMagnitude > 1f)
				direction.Normalize();

			float speed = MoveSpeed * Mathf.Clamp(Distance / 30f, 0.35f, 4f);
			if (_input.FastForward)
				speed *= FastMoveMultiplier;

			TargetFocus += direction * (speed * _deltaSeconds);
		}

		TargetFocus = ClampPosition(TargetFocus);

		float moveWeight = SmoothWeight(_deltaSeconds, MoveSmoothTime);
		float rotationWeight = SmoothWeight(_deltaSeconds, RotationSmoothTime);
		float zoomWeight = SmoothWeight(_deltaSeconds, ZoomSmoothTime);

		Focus = Vector3.Lerp(Focus, TargetFocus, moveWeight);
		YawDegrees = Mathf.LerpAngle(YawDegrees, TargetYawDegrees, rotationWeight);
		PitchDegrees = Mathf.Lerp(PitchDegrees, TargetPitchDegrees, rotationWeight);
		Distance = Mathf.Lerp(Distance, TargetDistance, zoomWeight);

		Focus = ClampPosition(Focus);
		Distance = Mathf.Clamp(Distance, MinDistance, MaxDistance);

		if (FreeFlyEnabled)
		{
			PitchDegrees = Mathf.Clamp(PitchDegrees, -c_FlightPitchLimit, c_FlightPitchLimit);
			m_RecoveringPitch = false;
		}
		else if (m_RecoveringPitch && !_input.RotateHeld && Mathf.Abs(_input.Orbit) < 0.0001f)
		{
			TargetPitchDegrees = Mathf.Clamp(TargetPitchDegrees, MinPitch, MaxPitch);

			if (PitchDegrees >= MinPitch && PitchDegrees <= MaxPitch)
			{
				PitchDegrees = Mathf.Clamp(PitchDegrees, MinPitch, MaxPitch);
				m_RecoveringPitch = false;
			}
		}
		else
		{
			PitchDegrees = Mathf.Clamp(PitchDegrees, MinPitch, MaxPitch);
			m_RecoveringPitch = false;
		}
	}

	public Vector3 GetCameraPosition()
	{
		if (FreeFlyEnabled)
			return Focus;

		float yawRadians = YawDegrees * Mathf.Deg2Rad;
		float pitchRadians = PitchDegrees * Mathf.Deg2Rad;
		float horizontal = Mathf.Cos(pitchRadians) * Distance;
		Vector3 offset = new Vector3(
			Mathf.Sin(yawRadians) * horizontal,
			Mathf.Sin(pitchRadians) * Distance,
			-Mathf.Cos(yawRadians) * horizontal);

		return Focus + offset;
	}

	public Quaternion GetCameraRotation()
	{
		if (FreeFlyEnabled)
			return Quaternion.LookRotation(GetForward(YawDegrees, PitchDegrees), Vector3.up);

		Vector3 position = GetCameraPosition();
		Vector3 direction = Focus - position;

		if (direction.sqrMagnitude < 0.0001f)
			return Quaternion.identity;

		return Quaternion.LookRotation(direction, Vector3.up);
	}
	#endregion

	#region Private Methods
	private void ResetFromViewInternal(Vector3 _cameraPosition, Vector3 _target, bool _clampPitch)
	{
		Vector3 offset = _cameraPosition - _target;
		float distance = offset.magnitude;

		if (distance < 0.01f)
		{
			ResetInternal(_target, 0f, 30f, MinDistance, _clampPitch);
			return;
		}

		float pitchDegrees = Mathf.Asin(Mathf.Clamp(offset.y / distance, -1f, 1f)) * Mathf.Rad2Deg;
		float yawDegrees = Mathf.Atan2(offset.x, -offset.z) * Mathf.Rad2Deg;
		ResetInternal(_target, yawDegrees, pitchDegrees, distance, _clampPitch);
	}

	private void ResetInternal(Vector3 _focus, float _yawDegrees, float _pitchDegrees, float _distance, bool _clampPitch)
	{
		FreeFlyEnabled = false;
		TargetFocus = _focus;
		Focus = _focus;
		TargetYawDegrees = Mathf.Repeat(_yawDegrees, 360f);
		YawDegrees = TargetYawDegrees;
		TargetPitchDegrees = _clampPitch
			? Mathf.Clamp(_pitchDegrees, MinPitch, MaxPitch)
			: _pitchDegrees;
		PitchDegrees = TargetPitchDegrees;
		TargetDistance = Mathf.Clamp(_distance, MinDistance, MaxDistance);
		Distance = TargetDistance;
		m_RecoveringPitch = !_clampPitch && (_pitchDegrees < MinPitch || _pitchDegrees > MaxPitch);
	}

	private Vector3 ClampPosition(Vector3 _position)
	{
		if (ClampHorizontalBounds && WorldBounds.size.sqrMagnitude > 0f)
		{
			Vector3 min = WorldBounds.min;
			Vector3 max = WorldBounds.max;
			_position.x = Mathf.Clamp(_position.x, min.x - BoundsPadding, max.x + BoundsPadding);
			_position.z = Mathf.Clamp(_position.z, min.z - BoundsPadding, max.z + BoundsPadding);
		}

		_position.y = Mathf.Clamp(_position.y, MinFlightY, MaxFlightY);
		return _position;
	}

	private static Vector3 GetForward(float _yawDegrees, float _pitchDegrees)
	{
		float yaw = _yawDegrees * Mathf.Deg2Rad;
		float pitch = _pitchDegrees * Mathf.Deg2Rad;
		float horizontal = Mathf.Cos(pitch);
		return new Vector3(
			-Mathf.Sin(yaw) * horizontal,
			-Mathf.Sin(pitch),
			Mathf.Cos(yaw) * horizontal);
	}

	private static float SmoothWeight(float _deltaSeconds, float _smoothTime)
	{
		if (_smoothTime <= 0f)
			return 1f;

		return 1f - Mathf.Exp(-_deltaSeconds / _smoothTime);
	}

	private static bool IsFinite(float _value)
	{
		return !float.IsNaN(_value) && !float.IsInfinity(_value);
	}
	#endregion
}
