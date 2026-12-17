using UnityEngine;

public sealed class RtsCameraRig
{
	#region Constants
	private const float c_FlightPitchLimit = 89f;
	#endregion

	#region Public Properties
	public float MoveSpeed { get; set; } = 25f;
	public float FastMoveMultiplier { get; set; } = 3f;
	public float MinSpeedScale { get; set; } = 0.35f;
	public float MaxSpeedScale { get; set; } = 2f;
	public float SpeedScaleMaxAltitude { get; set; } = 60f;
	public float BoundsPadding { get; set; }
	public float MoveSmoothTime { get; set; } = 0.08f;
	public float RotationSmoothTime { get; set; } = 0.03f;
	public float FocusSmoothTime { get; set; } = 0.1f;
	public float ZoomSmoothTime { get; set; } = 0.08f;
	public float MinFlightY { get; set; } = 0.2f;
	public float MaxFlightY { get; set; } = 150f;
	public float ZoomStep { get; set; } = 6f;
	public float KeyRotateSpeedDegrees { get; set; } = 90f;
	public bool ClampHorizontalBounds { get; set; }
	public Bounds WorldBounds { get; set; }

	public RtsCameraMode Mode { get; private set; } = RtsCameraMode.Pan;
	public Vector3 Position { get; private set; }
	public Vector3 TargetPosition { get; private set; }
	public float YawDegrees { get; private set; }
	public float TargetYawDegrees { get; private set; }
	public float PitchDegrees { get; private set; }
	public float TargetPitchDegrees { get; private set; }
	#endregion

	#region Private Fields
	private Vector3 m_CurrentVelocity;
	private float m_PendingZoom;
	private Vector3 m_ZoomAnchor;
	private bool m_HasZoomAnchor;
	private bool m_FocusTransitionActive;
	#endregion

	#region Public Methods
	public void Configure(
		float _moveSpeed,
		float _fastMoveMultiplier,
		float _minSpeedScale,
		float _maxSpeedScale,
		float _speedScaleMaxAltitude,
		float _boundsPadding,
		float _minFlightY,
		float _maxFlightY,
		float _zoomStep = 6f,
		float _keyRotateSpeedDegrees = 90f)
	{
		MoveSpeed = IsFinite(_moveSpeed) ? Mathf.Max(0f, _moveSpeed) : 25f;
		FastMoveMultiplier = IsFinite(_fastMoveMultiplier) ? Mathf.Max(1f, _fastMoveMultiplier) : 1f;

		float minFlightY = IsFinite(_minFlightY) ? _minFlightY : 0.2f;
		float maxFlightY = IsFinite(_maxFlightY) ? _maxFlightY : 150f;
		MinFlightY = Mathf.Min(minFlightY, maxFlightY);
		MaxFlightY = Mathf.Max(minFlightY, maxFlightY);

		MinSpeedScale = IsFinite(_minSpeedScale) ? Mathf.Max(0f, _minSpeedScale) : 0f;
		MaxSpeedScale = IsFinite(_maxSpeedScale) ? Mathf.Max(MinSpeedScale, _maxSpeedScale) : MinSpeedScale;

		float maxAltitude = IsFinite(_speedScaleMaxAltitude) ? _speedScaleMaxAltitude : MaxFlightY;
		SpeedScaleMaxAltitude = Mathf.Max(MinFlightY + 0.01f, maxAltitude);
		BoundsPadding = IsFinite(_boundsPadding) ? Mathf.Max(0f, _boundsPadding) : 0f;
		ZoomStep = IsFinite(_zoomStep) ? Mathf.Max(0f, _zoomStep) : 6f;
		KeyRotateSpeedDegrees = IsFinite(_keyRotateSpeedDegrees) ? Mathf.Max(0f, _keyRotateSpeedDegrees) : 90f;

		Position = ClampPosition(Position);
		TargetPosition = ClampPosition(TargetPosition);
	}

	public void ConfigureSmoothing(
		float _moveSmoothTime,
		float _rotationSmoothTime,
		float _focusSmoothTime,
		float _zoomSmoothTime = -1f)
	{
		MoveSmoothTime = IsFinite(_moveSmoothTime) ? Mathf.Max(0f, _moveSmoothTime) : 0f;
		RotationSmoothTime = IsFinite(_rotationSmoothTime) ? Mathf.Max(0f, _rotationSmoothTime) : 0f;
		FocusSmoothTime = IsFinite(_focusSmoothTime) ? Mathf.Max(0f, _focusSmoothTime) : 0f;
		ZoomSmoothTime = IsFinite(_zoomSmoothTime) && _zoomSmoothTime >= 0f
			? _zoomSmoothTime
			: MoveSmoothTime;
	}

	public void ResetFromView(Vector3 _position, float _yawDegrees, float _pitchDegrees, bool _clampPosition = true)
	{
		if (!IsFinite(_position))
			return;

		float yawDegrees = IsFinite(_yawDegrees) ? Mathf.Repeat(_yawDegrees, 360f) : 0f;
		float pitchDegrees = IsFinite(_pitchDegrees)
			? Mathf.Clamp(_pitchDegrees, -c_FlightPitchLimit, c_FlightPitchLimit)
			: 0f;
		Vector3 position = _clampPosition ? ClampPosition(_position) : _position;

		Position = position;
		TargetPosition = position;
		YawDegrees = yawDegrees;
		TargetYawDegrees = yawDegrees;
		PitchDegrees = pitchDegrees;
		TargetPitchDegrees = pitchDegrees;
		Mode = RtsCameraMode.Pan;
		m_CurrentVelocity = Vector3.zero;
		m_PendingZoom = 0f;
		m_ZoomAnchor = Vector3.zero;
		m_HasZoomAnchor = false;
		m_FocusTransitionActive = false;
	}

	public void ResetFromTransform(Vector3 _position, Quaternion _rotation, bool _clampPosition = true)
	{
		if (!IsFinite(_position) || !IsFinite(_rotation))
			return;

		Vector3 forward = _rotation * Vector3.forward;
		if (!IsFinite(forward))
			return;

		float yawDegrees = Mathf.Atan2(-forward.x, forward.z) * Mathf.Rad2Deg;
		float pitchDegrees = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
		ResetFromView(_position, yawDegrees, pitchDegrees, _clampPosition);
	}

	public void FocusOn(Vector3 _worldPoint)
	{
		if (!IsFinite(_worldPoint))
			return;

		Vector3 forward = GetForward(TargetYawDegrees, TargetPitchDegrees);
		Vector3 targetPosition;

		if (forward.y < -0.01f)
		{
			float t = (Position.y - _worldPoint.y) / (-forward.y);

			if (IsFinite(t) && t > 0f)
			{
				Vector3 currentGroundCenter = Position + forward * t;
				Vector3 cameraOffset = Position - currentGroundCenter;
				targetPosition = _worldPoint + cameraOffset;
				targetPosition.y = Position.y;
			}
			else
			{
				targetPosition = new Vector3(_worldPoint.x, Position.y, _worldPoint.z);
			}
		}
		else
		{
			targetPosition = new Vector3(_worldPoint.x, Position.y, _worldPoint.z);
		}

		TargetPosition = ClampPosition(targetPosition);
		m_PendingZoom = 0f;
		m_HasZoomAnchor = false;
		m_FocusTransitionActive = true;
	}

	public void Apply(RtsCameraInput _input, float _deltaSeconds)
	{
		if (!IsFinite(_deltaSeconds) || _deltaSeconds <= 0f)
			return;

		RtsCameraMode mode = _input.Mode;
		if (mode != Mode)
		{
			Mode = mode;
			m_CurrentVelocity = Vector3.zero;
			m_PendingZoom = 0f;
			m_HasZoomAnchor = false;
		}

		if (Mode == RtsCameraMode.Fly && _input.RotateHeld)
		{
			Vector2 look = IsFinite(_input.LookDegrees) ? _input.LookDegrees : Vector2.zero;
			TargetYawDegrees = Mathf.Repeat(TargetYawDegrees - look.x, 360f);
			TargetPitchDegrees = Mathf.Clamp(
				TargetPitchDegrees - look.y,
				-c_FlightPitchLimit,
				c_FlightPitchLimit);
		}

		if (Mode == RtsCameraMode.Pan && IsFinite(_input.RotateAxis))
		{
			float rotateAxis = Mathf.Clamp(_input.RotateAxis, -1f, 1f);
			if (rotateAxis != 0f)
			{
				TargetYawDegrees = Mathf.Repeat(
					TargetYawDegrees - rotateAxis * KeyRotateSpeedDegrees * _deltaSeconds,
					360f);
			}
		}

		Vector2 move = IsFinite(_input.Move) ? _input.Move : Vector2.zero;
		if (move.sqrMagnitude > 1f)
			move.Normalize();

		float scroll = Mode == RtsCameraMode.Pan && IsFinite(_input.Scroll) ? _input.Scroll : 0f;
		if (scroll != 0f)
		{
			m_HasZoomAnchor = _input.ZoomToCursor && IsFinite(_input.ZoomAnchor);
			if (m_HasZoomAnchor)
				m_ZoomAnchor = _input.ZoomAnchor;
		}

		bool hasManualMove = move.sqrMagnitude > 0f;
		if (hasManualMove || scroll != 0f)
			m_FocusTransitionActive = false;

		if (m_FocusTransitionActive)
		{
			m_CurrentVelocity = Vector3.zero;
			m_PendingZoom = 0f;
			float focusWeight = SmoothWeight(_deltaSeconds, FocusSmoothTime);
			Position = ClampPosition(Vector3.Lerp(Position, TargetPosition, focusWeight));

			if ((TargetPosition - Position).sqrMagnitude < 0.0001f)
			{
				Position = TargetPosition;
				m_FocusTransitionActive = false;
			}
		}
		else
		{
			float speedScale = GetSpeedScale(Position.y);
			if (scroll != 0f)
			{
				m_PendingZoom += scroll * ZoomStep * speedScale;
				if (!IsFinite(m_PendingZoom))
					m_PendingZoom = 0f;
			}

			Vector3 desiredVelocity = Vector3.zero;

			if (hasManualMove)
			{
				float yawRadians = YawDegrees * Mathf.Deg2Rad;
				Vector3 horizontalForward = new Vector3(-Mathf.Sin(yawRadians), 0f, Mathf.Cos(yawRadians));
				Vector3 forward = GetForward(YawDegrees, PitchDegrees);
				Vector3 right = Vector3.Cross(Vector3.up, horizontalForward).normalized;
				Vector3 moveForward = Mode == RtsCameraMode.Pan ? horizontalForward : forward;
				Vector3 direction = right * move.x + moveForward * move.y;

				if (direction.sqrMagnitude > 0f)
				{
					direction.Normalize();
					float speed = MoveSpeed * speedScale;
					if (_input.FastForward)
						speed *= FastMoveMultiplier;

					desiredVelocity = direction * speed;
				}
			}

			if (!IsFinite(desiredVelocity))
				desiredVelocity = Vector3.zero;

			float moveWeight = SmoothWeight(_deltaSeconds, MoveSmoothTime);
			m_CurrentVelocity = Vector3.Lerp(m_CurrentVelocity, desiredVelocity, moveWeight);
			if (!IsFinite(m_CurrentVelocity))
				m_CurrentVelocity = Vector3.zero;

			Vector3 nextPosition = Position;
			if (Mode == RtsCameraMode.Pan && m_PendingZoom != 0f)
			{
				float zoomWeight = SmoothWeight(_deltaSeconds, ZoomSmoothTime);
				float zoomStep = m_PendingZoom * zoomWeight;
				m_PendingZoom -= zoomStep;
				if (Mathf.Abs(m_PendingZoom) < 0.0001f)
					m_PendingZoom = 0f;

				Vector3 forward = GetForward(YawDegrees, PitchDegrees);
				Vector3 zoomedPosition = nextPosition + forward * zoomStep;
				if (IsFinite(zoomedPosition))
				{
					if (m_HasZoomAnchor && forward.y < -0.01f)
					{
						float startHeight = nextPosition.y - m_ZoomAnchor.y;
						float targetHeight = Mathf.Clamp(zoomedPosition.y, MinFlightY, MaxFlightY) - m_ZoomAnchor.y;
						if (startHeight > 0.01f && targetHeight > 0f)
						{
							float anchorScale = targetHeight / startHeight;
							zoomedPosition.x = m_ZoomAnchor.x + (nextPosition.x - m_ZoomAnchor.x) * anchorScale;
							zoomedPosition.y = targetHeight + m_ZoomAnchor.y;
							zoomedPosition.z = m_ZoomAnchor.z + (nextPosition.z - m_ZoomAnchor.z) * anchorScale;
						}
					}

					Vector3 clampedZoom = ClampPosition(zoomedPosition);
					if (clampedZoom.x != zoomedPosition.x
						|| clampedZoom.y != zoomedPosition.y
						|| clampedZoom.z != zoomedPosition.z)
					{
						m_PendingZoom = 0f;
						m_HasZoomAnchor = false;
					}

					nextPosition = clampedZoom;
					if (m_PendingZoom == 0f)
						m_HasZoomAnchor = false;
				}
				else
				{
					m_PendingZoom = 0f;
					m_HasZoomAnchor = false;
				}
			}

			Vector3 nextStep = nextPosition + m_CurrentVelocity * _deltaSeconds;
			if (!hasManualMove && scroll == 0f && m_CurrentVelocity.sqrMagnitude <= 0.000001f)
			{
				Position = nextPosition;
			}
			else if (IsFinite(nextStep))
			{
				Vector3 clampedPosition = ClampPosition(nextStep);

				if (clampedPosition.x != nextStep.x)
					m_CurrentVelocity.x = 0f;
				if (clampedPosition.y != nextStep.y)
					m_CurrentVelocity.y = 0f;
				if (clampedPosition.z != nextStep.z)
					m_CurrentVelocity.z = 0f;

				Position = clampedPosition;
			}
			else
			{
				m_CurrentVelocity = Vector3.zero;
			}

			TargetPosition = Position;
		}

		float rotationWeight = SmoothWeight(_deltaSeconds, RotationSmoothTime);
		YawDegrees = Mathf.Repeat(Mathf.LerpAngle(YawDegrees, TargetYawDegrees, rotationWeight), 360f);
		PitchDegrees = Mathf.Clamp(
			Mathf.Lerp(PitchDegrees, TargetPitchDegrees, rotationWeight),
			-c_FlightPitchLimit,
			c_FlightPitchLimit);
	}

	/// <summary>Converts native Input System wheel ticks (usually 120) to wheel steps.</summary>
	public static float NormalizeScroll(float _rawScroll)
	{
		if (!IsFinite(_rawScroll))
			return 0f;

		float normalized = Mathf.Abs(_rawScroll) > 1f ? _rawScroll / 120f : _rawScroll;
		return Mathf.Clamp(normalized, -4f, 4f);
	}

	public Vector3 GetCameraPosition()
	{
		return Position;
	}

	public Quaternion GetCameraRotation()
	{
		return Quaternion.LookRotation(GetForward(YawDegrees, PitchDegrees), Vector3.up);
	}
	#endregion

	#region Private Methods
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

	private float GetSpeedScale(float _altitude)
	{
		float altitudeScale = Mathf.InverseLerp(MinFlightY, SpeedScaleMaxAltitude, _altitude);
		return Mathf.Lerp(MinSpeedScale, MaxSpeedScale, altitudeScale);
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

	private static bool IsFinite(Vector2 _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y);
	}

	private static bool IsFinite(Vector3 _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y) && IsFinite(_value.z);
	}

	private static bool IsFinite(Quaternion _value)
	{
		return IsFinite(_value.x) && IsFinite(_value.y) && IsFinite(_value.z) && IsFinite(_value.w);
	}
	#endregion
}
