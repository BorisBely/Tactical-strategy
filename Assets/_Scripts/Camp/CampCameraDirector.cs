using System;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(360)]
[DisallowMultipleComponent]
public sealed class CampCameraDirector : MonoBehaviour
{
	#region Enums
	public enum FocusKind
	{
		None,
		SquadPad,
		Unit,
		ParkingSlot
	}

	private enum Phase
	{
		Idle,
		Transition,
		Settled,
		FollowUnit
	}
	#endregion

	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private RtsSceneFlyCameraController m_RtsController;
	[SerializeField, Min(0.01f)] private float m_TransitionDuration = 0.55f;
	[SerializeField, Min(1f)] private float m_MaxAngularSpeedDegrees = 180f;
	[SerializeField, Min(0f)] private float m_RequestCoalesceSeconds = 0.15f;
	[SerializeField, Min(0.01f)] private float m_UnitFollowSmoothTime = 0.18f;
	[SerializeField, Min(0f)] private float m_UnitVelocityLeadSeconds = 0.22f;
	#endregion

	#region Private Types
	private struct FocusRequest
	{
		public FocusKind Kind;
		public int Index;
		public GameObject Unit;
	}

	private struct TargetKey : IEquatable<TargetKey>
	{
		public FocusKind Kind;
		public int Index;
		public EntityId InstanceId;

		public bool Equals(TargetKey _other)
		{
			return Kind == _other.Kind
			       && Index == _other.Index
			       && InstanceId.Equals(_other.InstanceId);
		}

		public override bool Equals(object _obj)
		{
			return _obj is TargetKey other && Equals(other);
		}

		public override int GetHashCode()
		{
			unchecked
			{
				int hash = (int)Kind;
				hash = hash * 397 ^ Index;
				hash = hash * 397 ^ InstanceId.GetHashCode();
				return hash;
			}
		}
	}
	#endregion

	#region Private Fields
	private bool m_Active;
	private Phase m_Phase = Phase.Idle;
	private FocusKind m_Kind = FocusKind.None;
	private int m_PadIndex = -1;
	private int m_ParkingSlot = -1;
	private GameObject m_UnitRoot;
	private EntityId m_UnitInstanceId;

	private CampCameraFrame m_TargetFrame;
	private Vector3 m_CurrentPivot;
	private float m_CurrentYaw;
	private float m_CurrentPitch;
	private float m_CurrentDistance;

	private Vector3 m_TransitionStartPivot;
	private float m_TransitionStartYaw;
	private float m_TransitionStartPitch;
	private float m_TransitionStartDistance;
	private float m_TransitionStartTime;
	private float m_TransitionDurationActual;

	private bool m_RtsWasEnabled;
	private VehicleTempSideCameraFollow m_DebugCamera;
	private bool m_DebugWasEnabled;

	private bool m_HasPending;
	private FocusRequest m_PendingRequest;
	private TargetKey m_PendingKey;
	private float m_LastRequestTime = -1f;

	private Vector3 m_LastUnitPosition;
	private bool m_HasLastUnitPosition;
	private Vector3 m_UnitPivotVelocity;
	#endregion

	#region Public Properties
	public bool IsActive => m_Active;
	public FocusKind Kind => m_Kind;
	public int FocusedPadIndex => m_PadIndex;
	public int FocusedParkingSlot => m_ParkingSlot;
	public GameObject FocusedUnit => m_UnitRoot;
	public CampCameraFrame CurrentFrame => m_TargetFrame;
	public bool IsTransitioning => m_Phase == Phase.Transition;
	public bool IsFollowingUnit => m_Phase == Phase.FollowUnit;
	public bool HasPendingRequest => m_HasPending;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveCamera();
	}

	private void OnDisable()
	{
		ReleaseFocus();
	}
	#endregion

	#region Configuration
	public void Configure(Camera _camera, RtsSceneFlyCameraController _rtsController)
	{
		m_Camera = _camera;
		m_RtsController = _rtsController;
	}

	public void SetTransitionDurationForTests(float _seconds)
	{
		m_TransitionDuration = Mathf.Max(0.01f, _seconds);
	}

	public void SetCoalesceSecondsForTests(float _seconds)
	{
		m_RequestCoalesceSeconds = Mathf.Max(0f, _seconds);
	}
	#endregion

	#region Public Methods
	public bool FocusSquadPad(int _padIndex)
	{
		if (_padIndex < 0 || _padIndex >= CampSquadLayoutSolver.PadCount)
			return false;

		return RequestFocus(new FocusRequest
		{
			Kind = FocusKind.SquadPad,
			Index = _padIndex,
			Unit = null
		});
	}

	public bool FocusUnit(GameObject _unit)
	{
		if (_unit == null)
			return false;

		return RequestFocus(new FocusRequest
		{
			Kind = FocusKind.Unit,
			Index = 0,
			Unit = _unit
		});
	}

	public bool FocusParkingSlot(int _slotIndex)
	{
		if (_slotIndex < 0 || _slotIndex >= CampSquadLayoutSolver.MaxParkingSlots)
			return false;

		return RequestFocus(new FocusRequest
		{
			Kind = FocusKind.ParkingSlot,
			Index = _slotIndex,
			Unit = null
		});
	}

	public void NotifyManualCameraInput()
	{
		ReleaseFocus();
	}

	public void ReleaseFocus()
	{
		if (!m_Active)
			return;

		m_Active = false;
		m_Phase = Phase.Idle;
		m_Kind = FocusKind.None;
		m_PadIndex = -1;
		m_ParkingSlot = -1;
		m_UnitRoot = null;
		m_UnitInstanceId = default;
		m_HasPending = false;
		m_LastRequestTime = -1f;
		m_HasLastUnitPosition = false;
		m_UnitPivotVelocity = Vector3.zero;

		if (m_DebugCamera != null)
			m_DebugCamera.enabled = m_DebugWasEnabled;
		m_DebugCamera = null;

		if (m_RtsController != null)
		{
			m_RtsController.SyncAnglesFromTransform();
			m_RtsController.enabled = m_RtsWasEnabled;
		}
	}
	#endregion

	#region Focus Requests
	private bool RequestFocus(FocusRequest _request)
	{
		if (!TryBuildKey(_request, out TargetKey key))
			return false;

		if (m_Active && MatchesCurrent(key))
		{
			m_HasPending = false;
			return false;
		}

		float now = Time.unscaledTime;
		if (!m_Active)
		{
			m_LastRequestTime = now;
			m_HasPending = false;
			ApplyRequest(_request, key);
			return true;
		}

		if (m_HasPending)
		{
			if (m_PendingKey.Equals(key))
				return false;
			m_PendingRequest = _request;
			m_PendingKey = key;
			return true;
		}

		if (now - m_LastRequestTime < m_RequestCoalesceSeconds)
		{
			m_HasPending = true;
			m_PendingRequest = _request;
			m_PendingKey = key;
			return true;
		}

		m_LastRequestTime = now;
		ApplyRequest(_request, key);
		return true;
	}

	private bool TryBuildKey(FocusRequest _request, out TargetKey _key)
	{
		_key = default;
		switch (_request.Kind)
		{
			case FocusKind.SquadPad:
				if (_request.Index < 0 || _request.Index >= CampSquadLayoutSolver.PadCount)
					return false;
				_key.Kind = FocusKind.SquadPad;
				_key.Index = _request.Index;
				return true;

			case FocusKind.ParkingSlot:
				if (_request.Index < 0 || _request.Index >= CampSquadLayoutSolver.MaxParkingSlots)
					return false;
				_key.Kind = FocusKind.ParkingSlot;
				_key.Index = _request.Index;
				return true;

			case FocusKind.Unit:
				if (_request.Unit == null)
					return false;
				_key.Kind = FocusKind.Unit;
				_key.InstanceId = _request.Unit.GetEntityId();
				return true;

			default:
				return false;
		}
	}

	private bool MatchesCurrent(TargetKey _key)
	{
		if (!m_Active)
			return false;
		if (m_Kind != _key.Kind)
			return false;

		switch (m_Kind)
		{
			case FocusKind.SquadPad:
				return m_PadIndex == _key.Index;
			case FocusKind.ParkingSlot:
				return m_ParkingSlot == _key.Index;
			case FocusKind.Unit:
				return m_UnitRoot != null && m_UnitInstanceId.Equals(_key.InstanceId);
			default:
				return false;
		}
	}

	private void ApplyRequest(FocusRequest _request, TargetKey _key)
	{
		Camera camera = ResolveCamera();
		if (camera == null)
			return;

		CampCameraFrame frame = ResolveTargetFrame(_request, out _);
		if (!m_Active)
			BeginFocus(camera);

		Vector3 startPivot = m_Active && m_Phase != Phase.Idle
			? m_CurrentPivot
			: frame.Pivot;
		float startYaw;
		float startPitch;
		float startDistance;
		CampCameraFrameSolver.DecomposeCameraRelativeToPivot(
			camera.transform.position,
			startPivot,
			out startYaw,
			out startPitch,
			out startDistance);

		m_Kind = _key.Kind;
		m_PadIndex = _key.Kind == FocusKind.SquadPad ? _key.Index : -1;
		m_ParkingSlot = _key.Kind == FocusKind.ParkingSlot ? _key.Index : -1;
		m_UnitRoot = _key.Kind == FocusKind.Unit ? _request.Unit : null;
		m_UnitInstanceId = _key.Kind == FocusKind.Unit ? _key.InstanceId : default;
		m_TargetFrame = frame;
		m_CurrentPivot = startPivot;
		m_CurrentYaw = startYaw;
		m_CurrentPitch = startPitch;
		m_CurrentDistance = startDistance;
		m_TransitionStartPivot = startPivot;
		m_TransitionStartYaw = startYaw;
		m_TransitionStartPitch = startPitch;
		m_TransitionStartDistance = startDistance;
		m_TransitionStartTime = Time.unscaledTime;

		float yawDelta = Mathf.Abs(Mathf.DeltaAngle(startYaw, frame.Yaw));
		float pitchDelta = Mathf.Abs(frame.Pitch - startPitch);
		float speed = Mathf.Max(1f, m_MaxAngularSpeedDegrees);
		m_TransitionDurationActual = Mathf.Max(
			Mathf.Max(0.05f, m_TransitionDuration),
			Mathf.Max(yawDelta, pitchDelta) * 1.5f / speed);

		m_HasLastUnitPosition = false;
		m_UnitPivotVelocity = Vector3.zero;
		if (m_Kind == FocusKind.Unit && m_UnitRoot != null)
		{
			m_LastUnitPosition = m_UnitRoot.transform.position;
			m_HasLastUnitPosition = true;
		}

		if (Vector3.Distance(startPivot, frame.Pivot) < 0.01f
		    && yawDelta < 0.05f
		    && pitchDelta < 0.05f
		    && Mathf.Abs(startDistance - frame.Distance) < 0.05f)
		{
			ApplyTargetImmediate(camera);
			return;
		}

		m_Phase = Phase.Transition;
	}

	private void BeginFocus(Camera _camera)
	{
		m_DebugCamera = _camera.GetComponent<VehicleTempSideCameraFollow>();
		m_DebugWasEnabled = m_DebugCamera != null && m_DebugCamera.enabled;
		if (m_DebugCamera != null && m_DebugCamera.enabled)
			m_DebugCamera.enabled = false;

		if (m_RtsController == null)
			m_RtsController = _camera.GetComponent<RtsSceneFlyCameraController>();
		m_RtsWasEnabled = m_RtsController != null && m_RtsController.enabled;
		if (m_RtsController != null)
			m_RtsController.enabled = false;

		m_Active = true;
	}

	private void ApplyTargetImmediate(Camera _camera)
	{
		Vector3 pivot = m_Kind == FocusKind.Unit && m_UnitRoot != null
			? m_UnitRoot.transform.position + Vector3.up * CampCameraFrameSolver.UnitAnchorHeight
			: m_TargetFrame.Pivot;
		m_TargetFrame.Pivot = pivot;
		m_CurrentPivot = pivot;
		m_CurrentYaw = m_TargetFrame.Yaw;
		m_CurrentPitch = m_TargetFrame.Pitch;
		m_CurrentDistance = m_TargetFrame.Distance;
		m_UnitPivotVelocity = Vector3.zero;
		ApplyPose(_camera, pivot, m_TargetFrame.Yaw, m_TargetFrame.Pitch, m_TargetFrame.Distance);
		m_Phase = m_Kind == FocusKind.Unit ? Phase.FollowUnit : Phase.Settled;
	}
	#endregion

	#region Frame Resolution
	private CampCameraFrame ResolveTargetFrame(FocusRequest _request, out Bounds _bounds)
	{
		switch (_request.Kind)
		{
			case FocusKind.SquadPad:
				return ResolveSquadFrame(_request.Index, out _bounds);

			case FocusKind.ParkingSlot:
				return ResolveParkingFrame(_request.Index, out _bounds);

			case FocusKind.Unit:
				return ResolveUnitFrame(_request.Unit, out _bounds);

			default:
				_bounds = default;
				return default;
		}
	}

	private CampCameraFrame ResolveSquadFrame(int _padIndex, out Bounds _bounds)
	{
		CampSquadPadMarker pad = FindPadMarker(_padIndex);
		Vector3 padCenter = pad != null
			? pad.transform.position
			: CampSquadLayoutSolver.ResolvePadCenter(_padIndex);
		_bounds = CampCameraFrameSolver.ResolvePadReservedBounds(pad);
		if (pad == null)
		{
			_bounds = new Bounds(
				padCenter + new Vector3(0f, 1.1f, -1f),
				new Vector3(9f, 2.4f, 10f));
		}

		Vector3 pivot = padCenter + Vector3.up * CampCameraFrameSolver.PadAnchorHeight;
		float yaw = CampCameraFrameSolver.DefaultYawDegrees;
		float pitch = CampCameraFrameSolver.DefaultPitchDegrees;
		float distance = ComputeFitDistance(pivot, yaw, pitch, _bounds);
		return new CampCameraFrame
		{
			Pivot = pivot,
			Yaw = yaw,
			Pitch = pitch,
			Distance = distance
		};
	}

	private CampCameraFrame ResolveParkingFrame(int _parkingSlot, out Bounds _bounds)
	{
		Transform marker = FindParkingMarker(_parkingSlot);
		Vector3 position = marker != null
			? marker.position
			: CampSquadLayoutSolver.ResolveParkingPosition(_parkingSlot);
		_bounds = CampCameraFrameSolver.ResolveParkingBounds(position);
		Vector3 pivot = position + Vector3.up * CampCameraFrameSolver.PadAnchorHeight;
		float yaw = CampCameraFrameSolver.DefaultYawDegrees;
		float pitch = CampCameraFrameSolver.DefaultPitchDegrees;
		float distance = ComputeFitDistance(pivot, yaw, pitch, _bounds);
		return new CampCameraFrame
		{
			Pivot = pivot,
			Yaw = yaw,
			Pitch = pitch,
			Distance = distance
		};
	}

	private CampCameraFrame ResolveUnitFrame(GameObject _unit, out Bounds _bounds)
	{
		Vector3 unitPosition = _unit != null ? _unit.transform.position : Vector3.zero;
		Vector3 pivot = unitPosition + Vector3.up * CampCameraFrameSolver.UnitAnchorHeight;
		float yaw = m_Active ? m_TargetFrame.Yaw : CampCameraFrameSolver.DefaultYawDegrees;
		float pitch = m_Active ? m_TargetFrame.Pitch : CampCameraFrameSolver.DefaultPitchDegrees;
		_bounds = CampCameraFrameSolver.ResolveUnitBounds(_unit, unitPosition);
		float distance = ComputeFitDistance(pivot, yaw, pitch, _bounds);
		return new CampCameraFrame
		{
			Pivot = pivot,
			Yaw = yaw,
			Pitch = pitch,
			Distance = distance
		};
	}

	private float ComputeFitDistance(Vector3 _pivot, float _yaw, float _pitch, Bounds _bounds)
	{
		Camera camera = ResolveCamera();
		float fov = camera != null ? camera.fieldOfView : 60f;
		float aspect = camera != null ? camera.aspect : 16f / 9f;
		return CampCameraFrameSolver.ComputeFitDistance(fov, aspect, _pivot, _yaw, _pitch, _bounds);
	}

	private CampSquadPadMarker FindPadMarker(int _padIndex)
	{
		CampSquadPadMarker[] markers = FindObjectsByType<CampSquadPadMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < markers.Length; i++)
		{
			if (markers[i] != null && markers[i].PadIndex == _padIndex)
				return markers[i];
		}

		return null;
	}

	private Transform FindParkingMarker(int _parkingSlot)
	{
		CampVehicleSpawnMarker[] markers = FindObjectsByType<CampVehicleSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < markers.Length; i++)
		{
			if (markers[i] != null && markers[i].Index == _parkingSlot)
				return markers[i].transform;
		}

		return null;
	}
	#endregion

	#region Update
	private void LateUpdate()
	{
		if (!m_Active)
			return;

		Camera camera = ResolveCamera();
		if (camera == null)
			return;

		UpdatePendingRequest(camera);

		if (!IsPreviewAllowed())
		{
			ReleaseFocus();
			return;
		}

		if (DetectManualCameraInput())
		{
			ReleaseFocus();
			return;
		}

		switch (m_Phase)
		{
			case Phase.Transition:
				UpdateTransition(camera);
				break;
			case Phase.FollowUnit:
				UpdateFollowUnit(camera);
				break;
		}
	}

	private void UpdatePendingRequest(Camera _camera)
	{
		if (!m_HasPending)
			return;
		if (Time.unscaledTime - m_LastRequestTime < m_RequestCoalesceSeconds)
			return;

		m_HasPending = false;
		m_LastRequestTime = Time.unscaledTime;
		FocusRequest request = m_PendingRequest;
		TargetKey key = m_PendingKey;
		if (MatchesCurrent(key))
			return;
		if (!TryBuildKey(request, out _))
			return;

		ApplyRequest(request, key);
	}

	private void UpdateTransition(Camera _camera)
	{
		float elapsed = Time.unscaledTime - m_TransitionStartTime;
		float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, m_TransitionDurationActual));
		float eased = Mathf.SmoothStep(0f, 1f, t);
		Vector3 targetPivot = m_Kind == FocusKind.Unit && m_UnitRoot != null
			? ComputeUnitTargetPivot()
			: m_TargetFrame.Pivot;
		Vector3 pivot = Vector3.Lerp(m_TransitionStartPivot, targetPivot, eased);
		float yaw = Mathf.LerpAngle(m_TransitionStartYaw, m_TargetFrame.Yaw, eased);
		float pitch = Mathf.Lerp(m_TransitionStartPitch, m_TargetFrame.Pitch, eased);
		float distance = Mathf.Lerp(m_TransitionStartDistance, m_TargetFrame.Distance, eased);
		ApplyPose(_camera, pivot, yaw, pitch, distance);
		m_CurrentPivot = pivot;
		m_CurrentYaw = yaw;
		m_CurrentPitch = pitch;
		m_CurrentDistance = distance;

		if (t < 1f)
			return;

		if (m_Kind == FocusKind.Unit && m_UnitRoot != null)
		{
			m_TargetFrame.Pivot = targetPivot;
			m_Phase = Phase.FollowUnit;
			m_UnitPivotVelocity = Vector3.zero;
		}
		else
		{
			m_TargetFrame.Pivot = targetPivot;
			m_Phase = Phase.Settled;
		}
	}

	private void UpdateFollowUnit(Camera _camera)
	{
		if (m_UnitRoot == null)
		{
			ReleaseFocus();
			return;
		}

		float dt = Time.unscaledDeltaTime;
		if (dt <= 0f)
			return;

		Vector3 targetPivot = ComputeUnitTargetPivot();
		Vector3 pivot = Vector3.SmoothDamp(
			m_CurrentPivot,
			targetPivot,
			ref m_UnitPivotVelocity,
			Mathf.Max(0.01f, m_UnitFollowSmoothTime),
			Mathf.Infinity,
			dt);
		ApplyPose(_camera, pivot, m_TargetFrame.Yaw, m_TargetFrame.Pitch, m_TargetFrame.Distance);
		m_CurrentPivot = pivot;
		m_CurrentYaw = m_TargetFrame.Yaw;
		m_CurrentPitch = m_TargetFrame.Pitch;
		m_CurrentDistance = m_TargetFrame.Distance;
		m_TargetFrame.Pivot = targetPivot;
	}

	private Vector3 ComputeUnitTargetPivot()
	{
		if (m_UnitRoot == null)
			return m_CurrentPivot;

		Vector3 position = m_UnitRoot.transform.position;
		Vector3 pivot = position + Vector3.up * CampCameraFrameSolver.UnitAnchorHeight;
		if (m_HasLastUnitPosition)
		{
			float dt = Time.unscaledDeltaTime;
			if (dt > 0.0001f)
			{
				Vector3 delta = position - m_LastUnitPosition;
				Vector3 planarVelocity = new Vector3(delta.x, 0f, delta.z) / dt;
				if (planarVelocity.magnitude > 12f)
					planarVelocity = Vector3.zero;
				pivot += planarVelocity * m_UnitVelocityLeadSeconds;
			}
		}

		m_LastUnitPosition = position;
		m_HasLastUnitPosition = true;
		return pivot;
	}

	private bool IsPreviewAllowed()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		return bindings == null || bindings.IsMissionPrepOpen;
	}

	private bool DetectManualCameraInput()
	{
		if (PauseMenuController.IsPaused || GameInputGate.ShouldBlockGameplayInput())
			return false;

		Keyboard keyboard = Keyboard.current;
		if (keyboard != null)
		{
			if (keyboard.wKey.isPressed
			    || keyboard.aKey.isPressed
			    || keyboard.sKey.isPressed
			    || keyboard.dKey.isPressed
			    || keyboard.qKey.isPressed
			    || keyboard.eKey.isPressed)
			{
				return true;
			}
		}

		Mouse mouse = Mouse.current;
		if (mouse != null)
		{
			if (mouse.middleButton.isPressed)
				return true;
			if (Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f && !UiPointerUtility.IsPointerOverUi())
				return true;
		}

		return false;
	}

	private void ApplyPose(Camera _camera, Vector3 _pivot, float _yaw, float _pitch, float _distance)
	{
		if (_camera == null)
			return;

		CampCameraFrameSolver.ComposePose(
			_pivot,
			_yaw,
			_pitch,
			_distance,
			_camera.fieldOfView,
			_camera.aspect,
			out Vector3 position,
			out Quaternion rotation);
		_camera.transform.SetPositionAndRotation(position, rotation);
	}

	private Camera ResolveCamera()
	{
		if (m_Camera == null)
			m_Camera = GetComponent<Camera>();
		if (m_Camera == null)
			m_Camera = Camera.main;
		return m_Camera;
	}
	#endregion
}
