using UnityEngine;

[DefaultExecutionOrder(350)]
[DisallowMultipleComponent]
public sealed class CampCinematicCameraController : MonoBehaviour
{
	#region Constants
	private static readonly float[] s_CandidateYawOffsets = { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f };
	#endregion

	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private float m_AnchorHeight = 1.45f;
	[SerializeField] private float m_Distance = 4.2f;
	[SerializeField] private float m_MinDistance = 0.75f;
	[SerializeField] private float m_HeightOffset = 0.25f;
	[SerializeField] private float m_ProbeRadius = 0.25f;
	[SerializeField] private float m_FirstTransitionDuration = 2f;
	[SerializeField] private float m_SwitchTransitionDuration = 1.2f;
	[SerializeField] private float m_OrbitDegrees = 10f;
	[SerializeField] private float m_OrbitDuration = 30f;
	[SerializeField] private float m_TransitionArcHeight = 1.5f;
	[SerializeField] private Vector2 m_TargetViewport = new Vector2(0.86f, 0.52f);
	[SerializeField] private int m_ObstacleMask = ~((1 << 7) | (1 << 5) | (1 << 10));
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
	private Vector3 m_RtsPosePosition;
	private Quaternion m_RtsPoseRotation;
	private bool m_HasRtsPose;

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
	private float m_OrbitStartTime;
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
		AcquirePresentation(_unit);
		ChooseBaseYawOffset(_unit);
		StartTransition(m_SwitchTransitionDuration);
	}

	public void Deactivate()
	{
		if (!m_Active)
			return;

		ReleasePresentation();
		m_Active = false;
		m_Target = null;
		m_Phase = ShotPhase.Settled;

		if (m_Camera != null && m_HasRtsPose)
			m_Camera.transform.SetPositionAndRotation(m_RtsPosePosition, m_RtsPoseRotation);

		if (m_RtsController != null)
		{
			m_RtsController.SyncAnglesFromTransform();
			m_RtsController.enabled = m_RtsWasEnabled;
		}

		if (m_DebugCamera != null)
			m_DebugCamera.enabled = m_DebugWasEnabled;

		m_HasRtsPose = false;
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

		m_RtsPosePosition = m_Camera.transform.position;
		m_RtsPoseRotation = m_Camera.transform.rotation;
		m_HasRtsPose = true;

		if (m_RtsController == null)
			m_RtsController = m_Camera.GetComponent<RtsSceneFlyCameraController>();
		m_RtsWasEnabled = m_RtsController != null && m_RtsController.enabled;
		if (m_RtsController != null)
			m_RtsController.enabled = false;

		m_Active = true;
		m_Target = _unit;
		AcquirePresentation(_unit);
		ChooseBaseYawOffset(_unit);
		StartTransition(m_FirstTransitionDuration);
	}

	private void StartTransition(float _duration)
	{
		if (m_Camera == null || m_Target == null)
			return;

		m_Phase = ShotPhase.Transition;
		m_TransitionDuration = Mathf.Max(0.05f, _duration);
		m_TransitionStartTime = Time.unscaledTime;
		m_TransitionStartPosition = m_Camera.transform.position;
		m_TransitionStartRotation = m_Camera.transform.rotation;
	}

	private void UpdateTransition()
	{
		float elapsed = Time.unscaledTime - m_TransitionStartTime;
		float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, m_TransitionDuration));
		float eased = Mathf.SmoothStep(0f, 1f, t);

		if (!TryEvaluatePose(m_BaseYawOffset, out Pose goal))
		{
			m_Phase = ShotPhase.Settled;
			return;
		}

		Vector3 midpoint = (m_TransitionStartPosition + goal.position) * 0.5f
		                   + Vector3.up * m_TransitionArcHeight;
		float inverse = 1f - eased;
		Vector3 position = inverse * inverse * m_TransitionStartPosition
		                   + 2f * inverse * eased * midpoint
		                   + eased * eased * goal.position;
		Quaternion rotation = Quaternion.Slerp(m_TransitionStartRotation, goal.rotation, eased);
		ApplyPose(position, rotation);

		if (t >= 1f)
		{
			m_Phase = ShotPhase.Orbit;
			m_OrbitStartTime = Time.unscaledTime;
		}
	}

	private void UpdateOrbit()
	{
		float elapsed = Time.unscaledTime - m_OrbitStartTime;
		float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, m_OrbitDuration));
		float eased = Mathf.SmoothStep(0f, 1f, t);
		float orbitOffset = Mathf.Lerp(0f, m_OrbitDegrees, eased);

		if (TryEvaluatePose(m_BaseYawOffset + orbitOffset, out Pose pose))
			ApplyPose(pose.position, pose.rotation);

		if (t >= 1f)
			m_Phase = ShotPhase.Settled;
	}

	private void UpdateSettled()
	{
		if (TryEvaluatePose(m_BaseYawOffset + m_OrbitDegrees, out Pose pose))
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
		return TryEvaluatePose(_yawOffset, out _pose, out _, out _);
	}

	private bool TryEvaluatePose(
		float _yawOffset,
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

		Vector3 direction = Quaternion.AngleAxis(_yawOffset, Vector3.up) * front;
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
