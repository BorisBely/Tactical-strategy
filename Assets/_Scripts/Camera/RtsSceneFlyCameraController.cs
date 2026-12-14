using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// RTS-камера: по умолчанию горизонтальное перемещение WASD с колесом-приближением и без вращения.
/// Зажатая СКМ включает свободный полёт: мышь вращает взгляд, WASD летит вдоль взгляда.
/// Скорость адаптивна по высоте.
/// </summary>
[DisallowMultipleComponent]
public sealed class RtsSceneFlyCameraController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private float m_MoveSpeed = 25f;
	[SerializeField] private float m_FastMoveMultiplier = 3f;
	[SerializeField, Range(0.01f, 2f)] private float m_LookSensitivity = 0.2f;
	[SerializeField] private float m_ZoomStep = 6f;
	[SerializeField] private float m_ScrollUnitsPerNotch = 120f;
	[SerializeField] private float m_MinSpeedScale = 0.35f;
	[SerializeField] private float m_MaxSpeedScale = 2f;
	[SerializeField] private float m_SpeedScaleMaxAltitude = 60f;
	[SerializeField] private float m_MoveSmoothTime = 0.08f;
	[SerializeField] private float m_RotationSmoothTime = 0.03f;
	[SerializeField] private float m_FocusSmoothTime = 0.1f;
	[SerializeField] private bool m_ClampHorizontalBounds = true;
	[SerializeField] private Bounds m_WorldBounds =
		new Bounds(new Vector3(162.7f, 0f, 196.8f), new Vector3(385f, 10f, 404f));
	[SerializeField] private float m_BoundsPadding = 8f;
	[SerializeField] private float m_MinFlightY = 0.2f;
	[SerializeField] private float m_MaxFlightY = 150f;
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

		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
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
			&& mouse != null
			&& m_ScrollUnitsPerNotch > 0f)
		{
			float rawScroll = mouse.scroll.ReadValue().y;
			if (!float.IsNaN(rawScroll) && !float.IsInfinity(rawScroll))
				scroll = rawScroll / m_ScrollUnitsPerNotch;
		}

		m_WasRotateHeld = rotateHeld;
		RtsCameraMode mode = rotateHeld ? RtsCameraMode.Fly : RtsCameraMode.Pan;

		RtsCameraInput input = new RtsCameraInput
		{
			Move = move,
			LookDegrees = lookDegrees,
			Scroll = scroll,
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

		m_Rig.ResetFromTransform(m_Camera.transform.position, m_Camera.transform.rotation);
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
			m_ZoomStep);
		m_Rig.ConfigureSmoothing(m_MoveSmoothTime, m_RotationSmoothTime, m_FocusSmoothTime);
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
