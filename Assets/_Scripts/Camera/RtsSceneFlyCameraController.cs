using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// RTS-камера: WASD перемещает по горизонтали, Q/E вращает вокруг вертикали,
/// колесо плавно приближает к точке под курсором. Зажатая СКМ включает свободный полёт:
/// мышь вращает взгляд, WASD летит вдоль взгляда. Скорость адаптивна по высоте.
/// </summary>
[DefaultExecutionOrder(300)]
[DisallowMultipleComponent]
public sealed class RtsSceneFlyCameraController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Camera m_Camera;

	[Header("Перемещение")]
	[SerializeField] private float m_MoveSpeed = 22f;
	[SerializeField] private float m_FastMoveMultiplier = 2.5f;
	[SerializeField] private float m_MinSpeedScale = 0.45f;
	[SerializeField] private float m_MaxSpeedScale = 1.8f;
	[SerializeField] private float m_SpeedScaleMaxAltitude = 100f;
	[SerializeField] private float m_KeyRotateSpeedDegrees = 80f;

	[Header("Вращение и приближение")]
	[SerializeField, Range(0.01f, 2f)] private float m_LookSensitivity = 0.16f;
	[Tooltip("Базовое расстояние одного щелчка колеса. Фактический шаг масштабируется по высоте.")]
	[SerializeField] private float m_ZoomStep = 8f;
	[Tooltip("Сохранять точку под курсором на экране во время приближения и отдаления.")]
	[SerializeField] private bool m_ZoomToCursor = true;

	[Header("Плавность, секунды")]
	[SerializeField] private float m_MoveSmoothTime = 0.09f;
	[SerializeField] private float m_RotationSmoothTime = 0.045f;
	[SerializeField] private float m_FocusSmoothTime = 0.14f;
	[SerializeField] private float m_ZoomSmoothTime = 0.12f;

	[Header("Границы")]
	[SerializeField] private bool m_ClampHorizontalBounds = true;
	[SerializeField] private Bounds m_WorldBounds =
		new Bounds(new Vector3(162.7f, 0f, 196.8f), new Vector3(385f, 10f, 404f));
	[SerializeField] private float m_BoundsPadding = 12f;
	[SerializeField] private float m_MinFlightY = 2f;
	[SerializeField] private float m_MaxFlightY = 120f;
	[Tooltip("Не начинать вращение и не приближать колесом, когда курсор над UI. Начатое вращение не обрывается; WASD не блокируется.")]
	[SerializeField] private bool m_BlockInputOverUi = true;
	#endregion

	#region Private Fields
	private readonly RtsCameraRig m_Rig = new RtsCameraRig();
	private bool m_Initialized;
	private bool m_WasRotateHeld;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		EnsureInitialized();
	}

	private void OnDisable()
	{
		m_WasRotateHeld = false;
	}

	private void Update()
	{
		if (PauseMenuController.IsPaused || GameInputGate.ShouldBlockGameplayInput())
		{
			m_WasRotateHeld = false;
			return;
		}

		EnsureInitialized();
		if (!m_Initialized)
			return;

		Keyboard keyboard = Keyboard.current;
		Mouse mouse = Mouse.current;
		bool overUi = mouse != null && m_BlockInputOverUi && UiPointerUtility.IsPointerOverUi();
		bool rotateHeld = mouse != null
			&& mouse.middleButton.isPressed
			&& (!overUi || m_WasRotateHeld);

		Vector2 move = keyboard != null ? ReadMove(keyboard) : Vector2.zero;
		bool fastForward = keyboard != null
			&& (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
		bool suppressCameraInput = false;
		Vector2 lookDegrees = Vector2.zero;
		float scroll = 0f;
		float rotateAxis = 0f;

		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		bool hasSelection = selection != null && selection.HasAnySelection;
		if (selection != null && selection.ShouldSuppressCameraInput)
		{
			suppressCameraInput = true;
			move = Vector2.zero;
			lookDegrees = Vector2.zero;
			rotateHeld = false;
			fastForward = false;
		}

		if (rotateHeld && mouse != null)
			lookDegrees = mouse.delta.ReadValue() * m_LookSensitivity;

		if (!suppressCameraInput
			&& !rotateHeld
			&& !overUi
			&& mouse != null)
		{
			float rawScroll = mouse.scroll.ReadValue().y;
			scroll = RtsCameraRig.NormalizeScroll(rawScroll);
		}

		if (!suppressCameraInput && !rotateHeld && !hasSelection && keyboard != null)
		{
			if (keyboard.qKey.isPressed)
				rotateAxis -= 1f;
			if (keyboard.eKey.isPressed)
				rotateAxis += 1f;
		}

		m_WasRotateHeld = rotateHeld;
		RtsCameraMode mode = rotateHeld ? RtsCameraMode.Fly : RtsCameraMode.Pan;
		Vector3 zoomAnchor = Vector3.zero;
		bool zoomToCursor = scroll != 0f
			&& m_ZoomToCursor
			&& TryGetZoomAnchor(mouse.position.ReadValue(), out zoomAnchor);

		RtsCameraInput input = new RtsCameraInput
		{
			Move = move,
			LookDegrees = lookDegrees,
			Scroll = scroll,
			ZoomAnchor = zoomAnchor,
			ZoomToCursor = zoomToCursor,
			RotateAxis = rotateAxis,
			Mode = mode,
			RotateHeld = rotateHeld,
			FastForward = fastForward
		};

		m_Rig.Apply(input, Time.unscaledDeltaTime);
		ApplyCameraTransform();
	}
	#endregion

	#region Public Methods
	/// <summary>Re-read the current camera pose after external camera control.</summary>
	public void SyncAnglesFromTransform()
	{
		EnsureInitialized();
		if (m_Camera == null)
			return;

		m_Rig.ResetFromTransform(m_Camera.transform.position, m_Camera.transform.rotation, _clampPosition: false);
		m_WasRotateHeld = false;
	}

	public void FocusOn(Vector3 _worldPoint)
	{
		if (!isActiveAndEnabled)
			return;

		EnsureInitialized();
		if (m_Camera == null)
			return;

		m_Rig.FocusOn(_worldPoint);
		ApplyCameraTransform();
	}
	#endregion

	#region Private Methods
	private void EnsureInitialized()
	{
		if (m_Initialized)
			return;

		if (m_Camera == null)
		{
			TryGetComponent(out m_Camera);
			if (m_Camera == null)
				return;
		}

		m_Rig.Configure(
			m_MoveSpeed,
			m_FastMoveMultiplier,
			m_MinSpeedScale,
			m_MaxSpeedScale,
			m_SpeedScaleMaxAltitude,
			m_BoundsPadding,
			m_MinFlightY,
			m_MaxFlightY,
			m_ZoomStep,
			m_KeyRotateSpeedDegrees);
		m_Rig.ConfigureSmoothing(m_MoveSmoothTime, m_RotationSmoothTime, m_FocusSmoothTime, m_ZoomSmoothTime);
		m_Rig.ClampHorizontalBounds = m_ClampHorizontalBounds;
		m_Rig.WorldBounds = m_WorldBounds;
		m_Rig.ResetFromTransform(m_Camera.transform.position, m_Camera.transform.rotation);

		m_Initialized = true;
	}

	private void ApplyCameraTransform()
	{
		if (m_Camera == null)
			return;

		m_Camera.transform.SetPositionAndRotation(
			m_Rig.GetCameraPosition(),
			m_Rig.GetCameraRotation());
	}

	private bool TryGetZoomAnchor(Vector2 _screenPosition, out Vector3 _worldPoint)
	{
		_worldPoint = Vector3.zero;
		if (m_Camera == null)
			return false;

		Ray ray = m_Camera.ScreenPointToRay(_screenPosition);
		if (Physics.Raycast(ray, out RaycastHit hit, m_Camera.farClipPlane, ~0, QueryTriggerInteraction.Ignore))
		{
			_worldPoint = hit.point;
			return true;
		}

		Plane groundPlane = new Plane(Vector3.up, Vector3.zero);
		if (!groundPlane.Raycast(ray, out float distance))
			return false;

		_worldPoint = ray.GetPoint(distance);
		return IsFinite(_worldPoint);
	}

	private static bool IsFinite(Vector3 _value)
	{
		return !float.IsNaN(_value.x) && !float.IsInfinity(_value.x)
			&& !float.IsNaN(_value.y) && !float.IsInfinity(_value.y)
			&& !float.IsNaN(_value.z) && !float.IsInfinity(_value.z);
	}

	private static Vector2 ReadMove(Keyboard _keyboard)
	{
		float horizontal = 0f;
		float vertical = 0f;

		if (_keyboard.aKey.isPressed)
			horizontal -= 1f;
		if (_keyboard.dKey.isPressed)
			horizontal += 1f;
		if (_keyboard.sKey.isPressed)
			vertical -= 1f;
		if (_keyboard.wKey.isPressed)
			vertical += 1f;

		return new Vector2(horizontal, vertical);
	}
	#endregion
}
