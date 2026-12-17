using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(350)]
[DisallowMultipleComponent]
public sealed class CampCinematicCameraController : MonoBehaviour
{
	#region Constants
	private const float c_MaxTransitionSeconds = 1f;
	private const float c_MinManualPitchDegrees = -25f;
	private const float c_MaxManualPitchDegrees = 15f;
	private const int c_GroundLayer = 6;
	private const float c_FreeViewportLeftEdge = 0.74f;
	private const float c_ObstacleClearance = 0.35f;
	private const float c_OccluderProbeRadius = 0.12f;
	private const float c_CameraOverlapPadding = 0.05f;
	private const float c_TargetRendererRefreshSeconds = 0.5f;
	private const int c_ObstacleHitCapacity = 128;
	private const int c_OverlapCapacity = 64;
	private static readonly float[] s_CandidateYawOffsets = { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f };
	private static readonly float[] s_CandidateElevationDegrees = { 0f, 12f, 24f, 36f, 48f };
	#endregion

	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private float m_AnchorHeight = 1.45f;
	[SerializeField] private float m_Distance = 4.2f;
	[SerializeField] private float m_MinDistance = 2.5f;
	[SerializeField] private float m_HeightOffset = 0.25f;
	[SerializeField] private float m_ProbeRadius = 0.25f;
	[SerializeField] private float m_FirstTransitionDuration = 0.8f;
	[SerializeField] private float m_SwitchTransitionDuration = 0.8f;
	[SerializeField] private float m_OrbitDegrees = 10f;
	[SerializeField] private float m_OrbitDuration = 30f;
	[SerializeField] private float m_TransitionArcHeight = 1.5f;
	[SerializeField] private Vector2 m_TargetViewport = new Vector2(0.86f, 0.52f);
	[SerializeField] private int m_ObstacleMask = ~((1 << 5) | (1 << 10));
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

	private readonly RaycastHit[] m_HitBuffer = new RaycastHit[c_ObstacleHitCapacity];
	private readonly Collider[] m_ColliderBuffer = new Collider[c_OverlapCapacity];
	private readonly List<Renderer> m_DesiredHiddenRenderers = new List<Renderer>(16);
	private readonly List<Renderer> m_RestoreHiddenBuffer = new List<Renderer>(16);
	private readonly HashSet<Renderer> m_DesiredHiddenSet = new HashSet<Renderer>();
	private readonly HashSet<Renderer> m_HiddenRenderers = new HashSet<Renderer>();
	private readonly HashSet<GameObject> m_BlockingOwners = new HashSet<GameObject>();
	private readonly Dictionary<GameObject, Renderer[]> m_OwnerRenderers = new Dictionary<GameObject, Renderer[]>();
	private readonly Dictionary<Collider, GameObject> m_ColliderOwners = new Dictionary<Collider, GameObject>();
	private Renderer[] m_TargetRenderers;
	private float m_NextRendererRefreshTime;

	private bool m_Active;
	private ShotPhase m_Phase = ShotPhase.Settled;
	private float m_BaseYawOffset;
	private float m_BasePitchOffset;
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
		RestoreHiddenRenderers();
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
		ClearOccluderCaches();
		m_Target = _unit;
		m_LastTarget = _unit;
		AcquirePresentation(_unit);
		ResetManualOrbit();
		ChooseBaseFrame(_unit);
		StartTransition(m_SwitchTransitionDuration, allowOrbit: true);
	}

	public void Deactivate()
	{
		if (!m_Active)
			return;

		RestoreHiddenRenderers();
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

		RefreshTargetRenderersIfNeeded();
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

		UpdateOccluders();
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
		ClearOccluderCaches();
		AcquirePresentation(_unit);
		if (!resumeSameTarget)
		{
			ResetManualOrbit();
			ChooseBaseFrame(_unit);
		}
		else
		{
			RefreshTargetRenderers();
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
			    m_BasePitchOffset + m_ManualPitchOffset,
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
			    m_BasePitchOffset + m_ManualPitchOffset,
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
			    m_BasePitchOffset + m_ManualPitchOffset,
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
			    m_BasePitchOffset + m_ManualPitchOffset,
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
	private void ChooseBaseFrame(GameObject _unit)
	{
		RefreshTargetRenderers();
		float minFramingDistance = ComputeMinFramingDistance();
		bool hasValidCandidate = false;
		float validYawOffset = 0f;
		float validPitchOffset = 0f;

		for (int yawIndex = 0; yawIndex < s_CandidateYawOffsets.Length; yawIndex++)
		{
			float yawOffset = s_CandidateYawOffsets[yawIndex];
			for (int elevationIndex = 0; elevationIndex < s_CandidateElevationDegrees.Length; elevationIndex++)
			{
				float pitchOffset = -s_CandidateElevationDegrees[elevationIndex];
				if (!TryEvaluatePose(yawOffset, pitchOffset, out _, out bool clearFull, out float availableDistance))
					continue;

				if (clearFull)
				{
					m_BaseYawOffset = yawOffset;
					m_BasePitchOffset = pitchOffset;
					return;
				}

				if (!hasValidCandidate && availableDistance >= minFramingDistance)
				{
					hasValidCandidate = true;
					validYawOffset = yawOffset;
					validPitchOffset = pitchOffset;
				}
			}
		}

		if (hasValidCandidate)
		{
			m_BaseYawOffset = validYawOffset;
			m_BasePitchOffset = validPitchOffset;
			return;
		}

		m_BaseYawOffset = 0f;
		m_BasePitchOffset = 0f;
	}

	private bool TryEvaluatePose(float _yawOffset, float _pitchOffset, out Pose _pose)
	{
		return TryEvaluatePose(_yawOffset, _pitchOffset, out _pose, out _, out _);
	}

	private bool TryEvaluatePose(
		float _yawOffset,
		float _pitchOffset,
		out Pose _pose,
		out bool _clearFull,
		out float _availableDistance)
	{
		_pose = default;
		_clearFull = false;
		_availableDistance = 0f;

		if (m_Target == null || m_Camera == null)
			return false;

		Vector3 anchor = GetAnchor();
		Vector3 direction = ComputeViewDirection(_yawOffset, _pitchOffset);
		float minFramingDistance = ComputeMinFramingDistance();

		if (TryFindNearestObstacle(anchor, direction, m_Distance, out float obstacleDistance))
		{
			_clearFull = false;
			_availableDistance = obstacleDistance - c_ObstacleClearance;
		}
		else
		{
			_clearFull = true;
			_availableDistance = m_Distance;
		}

		float distance = _availableDistance >= minFramingDistance
			? Mathf.Clamp(_availableDistance, minFramingDistance, m_Distance)
			: m_Distance;
		Vector3 position = anchor + direction * distance + Vector3.up * m_HeightOffset;
		Quaternion rotation = ComputeCompositionRotation(position, anchor);
		_pose = new Pose(position, rotation);
		return true;
	}

	private Vector3 GetAnchor()
	{
		return m_Target.transform.position + Vector3.up * m_AnchorHeight;
	}

	private Vector3 ComputeViewDirection(float _yawOffset, float _pitchOffset)
	{
		Vector3 front = m_Target.transform.forward;
		front.y = 0f;
		if (front.sqrMagnitude < 0.0001f)
			front = Vector3.forward;
		front.Normalize();

		Vector3 horizontal = Quaternion.AngleAxis(_yawOffset, Vector3.up) * front;
		if (Mathf.Abs(_pitchOffset) <= 0.001f)
			return horizontal;

		Vector3 right = Vector3.Cross(Vector3.up, horizontal);
		if (right.sqrMagnitude < 0.0001f)
			right = Vector3.right;
		return Quaternion.AngleAxis(_pitchOffset, right.normalized) * horizontal;
	}

	private bool TryFindNearestObstacle(
		Vector3 _origin,
		Vector3 _direction,
		float _maxDistance,
		out float _nearestDistance)
	{
		_nearestDistance = _maxDistance;
		bool found = false;
		int hitCount = Physics.SphereCastNonAlloc(
			_origin,
			m_ProbeRadius,
			_direction,
			m_HitBuffer,
			_maxDistance,
			m_ObstacleMask,
			QueryTriggerInteraction.Ignore);
		for (int i = 0; i < hitCount; i++)
		{
			RaycastHit hit = m_HitBuffer[i];
			if (hit.collider == null || IsIgnoredCollider(hit.collider))
				continue;

			if (!found || hit.distance < _nearestDistance)
			{
				found = true;
				_nearestDistance = hit.distance;
			}
		}

		return found;
	}

	private float ComputeMinFramingDistance()
	{
		float configuredFloor = Mathf.Max(0.1f, m_MinDistance);
		float upperBound = Mathf.Max(configuredFloor, m_Distance);
		float clampedFloor = Mathf.Min(configuredFloor, upperBound);
		if (m_Target == null || m_Camera == null || m_TargetRenderers == null || m_TargetRenderers.Length == 0)
			return clampedFloor;

		Vector3 anchor = GetAnchor();
		bool hasBounds = false;
		Bounds targetBounds = default;
		for (int i = 0; i < m_TargetRenderers.Length; i++)
		{
			Renderer renderer = m_TargetRenderers[i];
			if (renderer == null)
				continue;
			if (!hasBounds)
			{
				targetBounds = renderer.bounds;
				hasBounds = true;
			}
			else
			{
				targetBounds.Encapsulate(renderer.bounds);
			}
		}

		if (!hasBounds)
			return clampedFloor;

		Vector3 min = targetBounds.min;
		Vector3 max = targetBounds.max;
		float maxHorizontal = 0f;
		float maxAbove = 0f;
		float maxBelow = 0f;
		for (int cornerIndex = 0; cornerIndex < 8; cornerIndex++)
		{
			Vector3 corner = new Vector3(
				(cornerIndex & 1) == 0 ? min.x : max.x,
				(cornerIndex & 2) == 0 ? min.y : max.y,
				(cornerIndex & 4) == 0 ? min.z : max.z);
			Vector3 offset = corner - anchor;
			float horizontal = Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
			if (horizontal > maxHorizontal)
				maxHorizontal = horizontal;
			if (offset.y > maxAbove)
				maxAbove = offset.y;
			if (-offset.y > maxBelow)
				maxBelow = -offset.y;
		}

		float tanHalfVertical = Mathf.Tan(m_Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
		float tanHalfHorizontal = tanHalfVertical * Mathf.Max(0.1f, m_Camera.aspect);
		float horizontalMargin = Mathf.Max(0.02f, Mathf.Min(
			m_TargetViewport.x - c_FreeViewportLeftEdge,
			1f - m_TargetViewport.x) * 0.85f);
		float verticalUpMargin = Mathf.Max(0.02f, (1f - m_TargetViewport.y) * 0.85f);
		float verticalDownMargin = Mathf.Max(0.02f, m_TargetViewport.y * 0.85f);

		float requiredHorizontal = maxHorizontal / (2f * Mathf.Max(0.0001f, tanHalfHorizontal) * horizontalMargin);
		float requiredUp = maxAbove / (2f * Mathf.Max(0.0001f, tanHalfVertical) * verticalUpMargin);
		float requiredDown = maxBelow / (2f * Mathf.Max(0.0001f, tanHalfVertical) * verticalDownMargin);
		float required = Mathf.Max(requiredHorizontal, Mathf.Max(requiredUp, requiredDown));
		return Mathf.Clamp(required, clampedFloor, upperBound);
	}

	private void RefreshTargetRenderers()
	{
		m_TargetRenderers = m_Target != null
			? m_Target.GetComponentsInChildren<Renderer>(true)
			: null;
		m_NextRendererRefreshTime = Time.unscaledTime + c_TargetRendererRefreshSeconds;
	}

	private void RefreshTargetRenderersIfNeeded()
	{
		if (m_Target == null || Time.unscaledTime < m_NextRendererRefreshTime)
			return;
		RefreshTargetRenderers();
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

	#region Occluders
	private void UpdateOccluders()
	{
		if (m_Camera == null || m_Target == null)
		{
			RestoreHiddenRenderers();
			return;
		}

		m_BlockingOwners.Clear();
		Vector3 anchor = GetAnchor();
		Vector3 cameraPosition = m_Camera.transform.position;
		Vector3 toCamera = cameraPosition - anchor;
		float distance = toCamera.magnitude;
		if (distance > 0.001f)
		{
			Vector3 direction = toCamera / distance;
			int hitCount = Physics.SphereCastNonAlloc(
				anchor,
				c_OccluderProbeRadius,
				direction,
				m_HitBuffer,
				distance,
				m_ObstacleMask,
				QueryTriggerInteraction.Ignore);
			for (int i = 0; i < hitCount; i++)
			{
				Collider collider = m_HitBuffer[i].collider;
				if (collider == null || IsIgnoredCollider(collider))
					continue;
				AddBlockingOwner(collider);
			}
		}

		float overlapRadius = c_OccluderProbeRadius
			+ Mathf.Max(0.05f, m_Camera.nearClipPlane + c_CameraOverlapPadding);
		int overlapCount = Physics.OverlapSphereNonAlloc(
			cameraPosition,
			overlapRadius,
			m_ColliderBuffer,
			m_ObstacleMask,
			QueryTriggerInteraction.Ignore);
		for (int i = 0; i < overlapCount; i++)
		{
			Collider collider = m_ColliderBuffer[i];
			if (collider == null || IsIgnoredCollider(collider))
				continue;
			AddBlockingOwner(collider);
		}

		m_DesiredHiddenRenderers.Clear();
		m_DesiredHiddenSet.Clear();
		foreach (GameObject owner in m_BlockingOwners)
		{
			if (owner == null)
				continue;
			Renderer[] renderers = GetOwnerRenderers(owner);
			if (renderers == null)
				continue;
			for (int i = 0; i < renderers.Length; i++)
			{
				Renderer renderer = renderers[i];
				if (renderer == null || IsRendererUnderTarget(renderer))
					continue;
				if (m_DesiredHiddenSet.Add(renderer))
					m_DesiredHiddenRenderers.Add(renderer);
			}
		}

		m_RestoreHiddenBuffer.Clear();
		foreach (Renderer renderer in m_HiddenRenderers)
		{
			if (renderer == null || !m_DesiredHiddenSet.Contains(renderer))
				m_RestoreHiddenBuffer.Add(renderer);
		}
		for (int i = 0; i < m_RestoreHiddenBuffer.Count; i++)
		{
			Renderer renderer = m_RestoreHiddenBuffer[i];
			if (renderer != null)
				renderer.forceRenderingOff = false;
			m_HiddenRenderers.Remove(renderer);
		}

		for (int i = 0; i < m_DesiredHiddenRenderers.Count; i++)
		{
			Renderer renderer = m_DesiredHiddenRenderers[i];
			if (renderer == null || renderer.forceRenderingOff)
				continue;
			renderer.forceRenderingOff = true;
			m_HiddenRenderers.Add(renderer);
		}
	}

	private void AddBlockingOwner(Collider _collider)
	{
		GameObject owner = ResolveOccluderOwner(_collider);
		if (owner != null)
			m_BlockingOwners.Add(owner);
	}

	private void RestoreHiddenRenderers()
	{
		foreach (Renderer renderer in m_HiddenRenderers)
		{
			if (renderer != null)
				renderer.forceRenderingOff = false;
		}
		m_HiddenRenderers.Clear();
		m_DesiredHiddenRenderers.Clear();
		m_DesiredHiddenSet.Clear();
		m_RestoreHiddenBuffer.Clear();
		m_BlockingOwners.Clear();
	}

	private void ClearOccluderCaches()
	{
		RestoreHiddenRenderers();
		m_OwnerRenderers.Clear();
		m_ColliderOwners.Clear();
	}

	private Renderer[] GetOwnerRenderers(GameObject _owner)
	{
		if (_owner == null)
			return null;
		if (!m_OwnerRenderers.TryGetValue(_owner, out Renderer[] renderers) || renderers == null)
		{
			renderers = _owner.GetComponentsInChildren<Renderer>(true);
			m_OwnerRenderers[_owner] = renderers;
		}
		return renderers;
	}

	private GameObject ResolveOccluderOwner(Collider _collider)
	{
		if (_collider == null || IsIgnoredCollider(_collider))
			return null;
		if (m_ColliderOwners.TryGetValue(_collider, out GameObject cachedOwner) && cachedOwner != null)
			return cachedOwner;

		GameObject owner = FindOccluderOwner(_collider);
		if (owner != null && m_Target != null
		    && (owner.transform.IsChildOf(m_Target.transform) || m_Target.transform.IsChildOf(owner.transform)))
			owner = null;
		if (owner != null)
			m_ColliderOwners[_collider] = owner;
		return owner;
	}

	private GameObject FindOccluderOwner(Collider _collider)
	{
		RtsUnitMember member = _collider.GetComponentInParent<RtsUnitMember>();
		if (member != null)
			return member.gameObject;
		UnitPresentationHub hub = _collider.GetComponentInParent<UnitPresentationHub>();
		if (hub != null)
			return hub.gameObject;
		CharacterInventory inventory = _collider.GetComponentInParent<CharacterInventory>();
		if (inventory != null)
			return inventory.gameObject;
		VehiclePersistentId vehicle = _collider.GetComponentInParent<VehiclePersistentId>();
		if (vehicle != null)
			return vehicle.gameObject;
		VehicleController vehicleController = _collider.GetComponentInParent<VehicleController>();
		if (vehicleController != null)
			return vehicleController.gameObject;

		Renderer renderer = _collider.GetComponent<Renderer>();
		if (renderer != null)
			return renderer.gameObject;

		Transform current = _collider.transform;
		for (int depth = 0; depth < 6 && current.parent != null; depth++)
		{
			current = current.parent;
			if (current.name == "CampEnvironment" ||
			    current.name == "CampSpawnedUnits" ||
			    current.name == "CampSpawnedVehicles")
				break;
			if (current.GetComponentInChildren<Renderer>(true) != null)
				return current.gameObject;
		}

		return _collider.gameObject;
	}

	private bool IsIgnoredCollider(Collider _collider)
	{
		if (_collider == null || _collider.isTrigger)
			return true;
		if (m_Target != null && _collider.transform.IsChildOf(m_Target.transform))
			return true;
		return _collider is MeshCollider && _collider.gameObject.layer == c_GroundLayer;
	}

	private bool IsRendererUnderTarget(Renderer _renderer)
	{
		return _renderer != null && m_Target != null && _renderer.transform.IsChildOf(m_Target.transform);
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
