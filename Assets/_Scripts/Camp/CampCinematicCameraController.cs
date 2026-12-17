using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(350)]
[DisallowMultipleComponent]
public sealed class CampCinematicCameraController : MonoBehaviour
{
	#region Constants
	private const float c_MaxTransitionSeconds = 1f;
	private const float c_MinManualPitchDegrees = -25f;
	private const float c_MaxManualPitchDegrees = 65f;
	private static readonly float[] s_CandidateYawOffsets = { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f };
	#endregion

	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private float m_AnchorHeight = 1.45f;
	[SerializeField] private float m_Distance = 4.2f;
	[SerializeField] private float m_MinDistance = 0.75f;
	[SerializeField] private float m_HeightOffset = 0.25f;
	[SerializeField] private float m_ProbeRadius = 0.25f;
	[SerializeField] private float m_FirstTransitionDuration = 0.8f;
	[SerializeField] private float m_SwitchTransitionDuration = 0.8f;
	[SerializeField] private float m_OrbitDegrees = 10f;
	[SerializeField] private float m_OrbitDuration = 30f;
	[SerializeField] private float m_TransitionArcHeight = 1.5f;
	[SerializeField] private Vector2 m_TargetViewport = new Vector2(0.86f, 0.52f);
	[SerializeField] private int m_ObstacleMask = ~((1 << 7) | (1 << 5) | (1 << 10));
	[SerializeField] private float m_ManualOrbitKeySpeedDegrees = 80f;
	[SerializeField] private float m_ManualOrbitLookSensitivity = 0.16f;
	[SerializeField] private float m_ManualOrbitSmoothTime = 0.08f;
	#endregion

	#region Private Types
	private enum ShotPhase
	{
		Transition,
		Orbit,
		Settled
	}
	#endregion

	#region Private Fields
	private RtsSceneFlyCameraController m_RtsController;
	private VehicleTempSideCameraFollow m_DebugCamera;
	private bool m_RtsWasEnabled;
	private bool m_DebugWasEnabled;

	private GameObject m_Target;
	private UnitPresentationHub m_PresentationHub;
	private bool m_PrevForcePresentation;
	private bool m_PrevHasLodOverride;
	private PresentationLodBand m_PrevOverrideLodBand;
	private bool m_PrevIkActive;

	private bool m_Active;
	private ShotPhase m_Phase = ShotPhase.Settled;
	private float m_BaseYawOffset;
	private float m_TransitionStartTime;
	private float m_TransitionDuration;
	private Vector3 m_TransitionStartPosition;
	private Quaternion m_TransitionStartRotation;
	private bool m_RunOrbitAfterTransition;
	private GameObject m_LastTarget;
	private float m_OrbitStartTime;
	private float m_AutoYawOffset;
	private float m_ManualYawOffset;
	private float m_ManualPitchOffset;
	private float m_TargetManualYawOffset;
	private float m_TargetManualPitchOffset;
	#endregion

	#region Public Properties
	public bool IsActive => m_Active;
	public GameObject Target => m_Target;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Camera == null)
			m_Camera = GetComponent<Camera>();
		if (m_Camera == null)
			m_Camera = Camera.main;
	}

	private void OnDisable()
	{
		Deactivate();
	}
	#endregion

	#region Public Methods
	public void SetTarget(GameObject _unit)
	{
		if (_unit == null)
		{
			Deactivate();
			return;
		}

		if (!m_Active)
		{
			BeginCinematic(_unit);
			return;
		}

		if (m_Target == _unit)
			return;

		ReleasePresentation();
		m_Target = _unit;
		m_LastTarget = _unit;
		AcquirePresentation(_unit);
		ResetManualOrbit();
		ChooseBaseYawOffset(_unit);
		StartTransition(m_SwitchTransitionDuration, allowOrbit: true);
	}

	public void Deactivate()
	{
		if (!m_Active)
			return;

		ReleasePresentation();
		m_Active = false;
		m_Target = null;
		m_Phase = ShotPhase.Settled;

		if (m_RtsController != null)
		{
			m_RtsController.SyncAnglesFromTransform();
			m_RtsController.enabled = m_RtsWasEnabled;
		}

		if (m_DebugCamera != null)
			m_DebugCamera.enabled = m_DebugWasEnabled;
	}
	#endregion

	#region Unity Update
	private void LateUpdate()
	{
		if (!m_Active || m_Camera == null)
			return;

		if (m_Target == null)
		{
			Deactivate();
			return;
		}

		UpdateManualOrbitInput();

		switch (m_Phase)
		{
			case ShotPhase.Transition:
				UpdateTransition();
				break;
			case ShotPhase.Orbit:
				UpdateOrbit();
				break;
			case ShotPhase.Settled:
				UpdateSettled();
				break;
		}
	}

	private void UpdateManualOrbitInput()
	{
		if (m_Camera == null || PauseMenuController.IsPaused || GameInputGate.ShouldBlockGameplayInput())
			return;

		Keyboard keyboard = Keyboard.current;
		Mouse mouse = Mouse.current;
		float rotateAxis = 0f;
		if (keyboard != null)
		{
			if (keyboard.qKey.isPressed)
				rotateAxis -= 1f;
			if (keyboard.eKey.isPressed)
				rotateAxis += 1f;
		}

		if (rotateAxis != 0f)
		{
			m_TargetManualYawOffset -= rotateAxis * m_ManualOrbitKeySpeedDegrees * Time.unscaledDeltaTime;
		}

		if (mouse != null && mouse.middleButton.isPressed)
		{
			Vector2 delta = mouse.delta.ReadValue() * m_ManualOrbitLookSensitivity;
			m_TargetManualYawOffset -= delta.x;
			m_TargetManualPitchOffset = Mathf.Clamp(
				m_TargetManualPitchOffset - delta.y,
				c_MinManualPitchDegrees,
				c_MaxManualPitchDegrees);
		}

		float smooth = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.001f, m_ManualOrbitSmoothTime));
		m_ManualYawOffset = Mathf.Lerp(m_ManualYawOffset, m_TargetManualYawOffset, smooth);
		m_ManualPitchOffset = Mathf.Lerp(m_ManualPitchOffset, m_TargetManualPitchOffset, smooth);
	}

	private void ResetManualOrbit()
	{
		m_AutoYawOffset = 0f;
		m_ManualYawOffset = 0f;
		m_ManualPitchOffset = 0f;
		m_TargetManualYawOffset = 0f;
		m_TargetManualPitchOffset = 0f;
	}
	#endregion

	#region Cinematic Flow
	private void BeginCinematic(GameObject _unit)
	{
		if (m_Camera == null)
			return;

		m_DebugCamera = m_Camera.GetComponent<VehicleTempSideCameraFollow>();
		m_DebugWasEnabled = m_DebugCamera != null && m_DebugCamera.enabled;
		if (m_DebugCamera != null && m_DebugCamera.enabled)
			m_DebugCamera.enabled = false;

		if (m_RtsController == null)
			m_RtsController = m_Camera.GetComponent<RtsSceneFlyCameraController>();
		m_RtsWasEnabled = m_RtsController != null && m_RtsController.enabled;
		if (m_RtsController != null)
			m_RtsController.enabled = false;

		bool resumeSameTarget = m_LastTarget == _unit;
		m_Active = true;
		m_Target = _unit;
		m_LastTarget = _unit;
		AcquirePresentation(_unit);
		if (!resumeSameTarget)
		{
			ResetManualOrbit();
			ChooseBaseYawOffset(_unit);
		}
		StartTransition(m_FirstTransitionDuration, allowOrbit: !resumeSameTarget);
	}

	private void StartTransition(float _duration, bool allowOrbit)
	{
		if (m_Camera == null || m_Target == null)
			return;

		m_TransitionDuration = Mathf.Clamp(_duration, 0.05f, c_MaxTransitionSeconds);
		m_TransitionStartTime = Time.unscaledTime;
		m_TransitionStartPosition = m_Camera.transform.position;
		m_TransitionStartRotation = m_Camera.transform.rotation;
		m_RunOrbitAfterTransition = allowOrbit;

		if (TryEvaluatePose(
			    m_BaseYawOffset + m_AutoYawOffset + m_ManualYawOffset,
			    m_ManualPitchOffset,
			    out Pose goal)
		    && Vector3.Distance(m_TransitionStartPosition, goal.position) < 0.03f
		    && Quaternion.Angle(m_TransitionStartRotation, goal.rotation) < 0.5f)
		{
			ApplyPose(goal.position, goal.rotation);
			m_Phase = ShotPhase.Settled;
			return;
		}

		m_Phase = ShotPhase.Transition;
	}

	private void UpdateTransition()
	{
		float elapsed = Time.unscaledTime - m_TransitionStartTime;
		float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, m_TransitionDuration));
		float eased = Mathf.SmoothStep(0f, 1f, t);

		if (!TryEvaluatePose(
			    m_BaseYawOffset + m_AutoYawOffset + m_ManualYawOffset,
			    m_ManualPitchOffset,
			    out Pose goal))
		{
			m_Phase = ShotPhase.Settled;
			return;
		}

		float travel = Vector3.Distance(m_TransitionStartPosition, goal.position);
		float arcHeight = travel > 0.25f
			? m_TransitionArcHeight * Mathf.Clamp01(travel / Mathf.Max(0.1f, m_Distance))
			: 0f;
		Vector3 midpoint = (m_TransitionStartPosition + goal.position) * 0.5f
		                   + Vector3.up * arcHeight;
		float inverse = 1f - eased;
		Vector3 position = inverse * inverse * m_TransitionStartPosition
		                   + 2f * inverse * eased * midpoint
		                   + eased * eased * goal.position;
		Quaternion rotation = Quaternion.Slerp(m_TransitionStartRotation, goal.rotation, eased);
		ApplyPose(position, rotation);

		if (t >= 1f)
		{
			if (m_RunOrbitAfterTransition)
			{
				m_AutoYawOffset = 0f;
				m_Phase = ShotPhase.Orbit;
				m_OrbitStartTime = Time.unscaledTime;
			}
			else
			{
				m_Phase = ShotPhase.Settled;
			}
		}
	}

	private void UpdateOrbit()
	{
		float elapsed = Time.unscaledTime - m_OrbitStartTime;
		float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, m_OrbitDuration));
		float eased = Mathf.SmoothStep(0f, 1f, t);
		m_AutoYawOffset = Mathf.Lerp(0f, m_OrbitDegrees, eased);

		if (TryEvaluatePose(
			    m_BaseYawOffset + m_AutoYawOffset + m_ManualYawOffset,
			    m_ManualPitchOffset,
			    out Pose pose))
			ApplyPose(pose.position, pose.rotation);

		if (t >= 1f)
		{
			m_AutoYawOffset = m_OrbitDegrees;
			m_Phase = ShotPhase.Settled;
		}
	}

	private void UpdateSettled()
	{
		if (TryEvaluatePose(
			    m_BaseYawOffset + m_AutoYawOffset + m_ManualYawOffset,
			    m_ManualPitchOffset,
			    out Pose pose))
			ApplyPose(pose.position, pose.rotation);
	}

	private void ApplyPose(Vector3 _position, Quaternion _rotation)
	{
		if (m_Camera == null)
			return;

		m_Camera.transform.SetPositionAndRotation(_position, _rotation);
	}
	#endregion

	#region Framing Solver
	private void ChooseBaseYawOffset(GameObject _unit)
	{
		float bestFallbackOffset = 0f;
		float bestFallbackDistance = -1f;

		for (int i = 0; i < s_CandidateYawOffsets.Length; i++)
		{
			float offset = s_CandidateYawOffsets[i];
			if (TryEvaluatePose(offset, out Pose pose, out bool clear, out float usedDistance))
			{
				if (clear)
				{
					m_BaseYawOffset = offset;
					return;
				}

				if (usedDistance > bestFallbackDistance)
				{
					bestFallbackDistance = usedDistance;
					bestFallbackOffset = offset;
				}
			}
		}

		m_BaseYawOffset = bestFallbackOffset;
	}

	private bool TryEvaluatePose(float _yawOffset, out Pose _pose)
	{
		return TryEvaluatePose(_yawOffset, 0f, out _pose, out _, out _);
	}

	private bool TryEvaluatePose(float _yawOffset, float _pitchOffset, out Pose _pose)
	{
		return TryEvaluatePose(_yawOffset, _pitchOffset, out _pose, out _, out _);
	}

	private bool TryEvaluatePose(
		float _yawOffset,
		out Pose _pose,
		out bool _clear,
		out float _usedDistance)
	{
		return TryEvaluatePose(_yawOffset, 0f, out _pose, out _clear, out _usedDistance);
	}

	private bool TryEvaluatePose(
		float _yawOffset,
		float _pitchOffset,
		out Pose _pose,
		out bool _clear,
		out float _usedDistance)
	{
		_pose = default;
		_clear = false;
		_usedDistance = 0f;

		if (m_Target == null || m_Camera == null)
			return false;

		Vector3 anchor = m_Target.transform.position + Vector3.up * m_AnchorHeight;
		Vector3 front = m_Target.transform.forward;
		front.y = 0f;
		if (front.sqrMagnitude < 0.0001f)
			front = Vector3.forward;
		front.Normalize();

		Vector3 horizontal = Quaternion.AngleAxis(_yawOffset, Vector3.up) * front;
		Vector3 direction = horizontal;
		if (Mathf.Abs(_pitchOffset) > 0.001f)
		{
			Vector3 right = Vector3.Cross(Vector3.up, horizontal);
			if (right.sqrMagnitude < 0.0001f)
				right = Vector3.right;
			direction = Quaternion.AngleAxis(_pitchOffset, right.normalized) * horizontal;
		}
		float distance = m_Distance;
		_clear = true;

		if (Physics.SphereCast(
			    anchor,
			    m_ProbeRadius,
			    direction,
			    out RaycastHit hit,
			    m_Distance,
			    m_ObstacleMask,
			    QueryTriggerInteraction.Ignore))
		{
			_clear = false;
			distance = Mathf.Max(m_MinDistance, hit.distance - m_ProbeRadius * 0.5f);
		}

		_usedDistance = distance;
		Vector3 position = anchor + direction * distance + Vector3.up * m_HeightOffset;
		Quaternion rotation = ComputeCompositionRotation(position, anchor);
		_pose = new Pose(position, rotation);
		return true;
	}

	private Quaternion ComputeCompositionRotation(Vector3 _cameraPosition, Vector3 _anchor)
	{
		Vector3 toAnchor = _anchor - _cameraPosition;
		float depth = Mathf.Max(0.5f, toAnchor.magnitude);
		Vector3 forward = toAnchor / depth;
		Vector3 right = Vector3.Cross(Vector3.up, forward);
		if (right.sqrMagnitude < 0.0001f)
			right = Vector3.right;
		right.Normalize();
		Vector3 up = Vector3.Cross(forward, right).normalized;

		float verticalHalfFov = m_Camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
		float tanHalfVertical = Mathf.Tan(verticalHalfFov);
		float tanHalfHorizontal = tanHalfVertical * Mathf.Max(0.1f, m_Camera.aspect);

		float horizontalOffset = (m_TargetViewport.x - 0.5f) * 2f * tanHalfHorizontal * depth;
		float verticalOffset = (m_TargetViewport.y - 0.5f) * 2f * tanHalfVertical * depth;
		Vector3 lookPoint = _anchor - right * horizontalOffset - up * verticalOffset;

		return Quaternion.LookRotation((lookPoint - _cameraPosition).normalized, Vector3.up);
	}
	#endregion

	#region Presentation
	private void AcquirePresentation(GameObject _unit)
	{
		m_PresentationHub = UnitPresentationHub.Ensure(_unit);
		if (m_PresentationHub == null)
			return;

		m_PrevForcePresentation = m_PresentationHub.ForcePresentation;
		m_PrevHasLodOverride = m_PresentationHub.HasLodOverride;
		m_PrevOverrideLodBand = m_PresentationHub.OverrideLodBand;
		m_PrevIkActive = m_PresentationHub.IkActive;

		m_PresentationHub.SetForcePresentation(true);
		m_PresentationHub.SetLodOverride(PresentationLodBand.Near, true);
		m_PresentationHub.SetIkActive(true);
	}

	private void ReleasePresentation()
	{
		if (m_PresentationHub == null)
			return;

		m_PresentationHub.SetForcePresentation(m_PrevForcePresentation);
		m_PresentationHub.SetLodOverride(m_PrevOverrideLodBand, m_PrevHasLodOverride);
		m_PresentationHub.SetIkActive(m_PrevIkActive);
		m_PresentationHub = null;
	}
	#endregion
}
