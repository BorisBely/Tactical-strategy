using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// RTS-камера: обычный вид — орбита Q/E, зум колесом, панорама WASD.
/// Удержание СКМ включает временный свободный полёт: мышь вращает, WASD летит по взгляду,
/// колесо двигает вперёд/назад, Shift ускоряет. После отпускания pitch плавно возвращается в игровой диапазон.
/// </summary>
[DisallowMultipleComponent]
public sealed class RtsSceneFlyCameraController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private Camera m_Camera;
	[SerializeField] private float m_MoveSpeed = 10f;
	[SerializeField] private float m_FastMoveMultiplier = 2.5f;
	[SerializeField, Range(0.01f, 2f)] private float m_LookSensitivity = 0.2f;
	[SerializeField] private float m_MinDistance = 12f;
	[SerializeField] private float m_MaxDistance = 100f;
	[SerializeField] private float m_ZoomStep = 10f;
	[SerializeField] private float m_MinGamePitch = 10f;
	[SerializeField] private float m_MaxGamePitch = 85f;
	[SerializeField] private float m_OrbitSpeedDegrees = 90f;
	[SerializeField] private float m_MoveSmoothTime = 0.12f;
	[SerializeField] private float m_RotationSmoothTime = 0.08f;
	[SerializeField] private float m_ZoomSmoothTime = 0.1f;
	[SerializeField] private bool m_ClampHorizontalBounds = true;
	[SerializeField] private Bounds m_WorldBounds =
		new Bounds(new Vector3(162.7f, 0f, 196.8f), new Vector3(385f, 10f, 404f));
	[SerializeField] private float m_BoundsPadding = 8f;
	[SerializeField] private float m_MinFlightY = 1f;
	[SerializeField] private float m_MaxFlightY = 150f;
	[Tooltip("Не начинать вращение/полёт и не менять зум, когда курсор над UI. Начатое вращение не обрывается.")]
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

	private void Update()
	{
		if (PauseMenuController.IsPaused || GameInputGate.ShouldBlockGameplayInput())
		{
			EndTemporaryFreeFly();
			return;
		}

		EnsureInitialized();

		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return;

		Mouse mouse = Mouse.current;
		bool overUi = mouse != null && m_BlockInputOverUi && UiPointerUtility.IsPointerOverUi();
		bool rotateHeld = mouse != null
			&& mouse.middleButton.isPressed
			&& (!overUi || m_WasRotateHeld);

		if (rotateHeld && !m_WasRotateHeld)
			m_Rig.SetFreeFly(true);
		else if (!rotateHeld && m_WasRotateHeld)
			m_Rig.SetFreeFly(false);

		m_WasRotateHeld = rotateHeld;

		Vector2 move = ReadMove(keyboard);
		float orbit = (keyboard.qKey.isPressed ? 1f : 0f) - (keyboard.eKey.isPressed ? 1f : 0f);
		if (rotateHeld)
			orbit = 0f;

		RtsUnitSelectionManager selection = RtsUnitSelectionManager.Instance;
		if (selection != null && selection.ShouldSuppressCameraInput)
		{
			move = Vector2.zero;
			orbit = 0f;
		}

		Vector2 lookDegrees = Vector2.zero;
		float zoom = 0f;
		bool rightHeld = mouse != null && mouse.rightButton.isPressed;

		if (mouse != null && (!overUi || rotateHeld))
		{
			if (rotateHeld)
				lookDegrees = mouse.delta.ReadValue() * m_LookSensitivity;

			if (!rightHeld)
			{
				float scroll = mouse.scroll.ReadValue().y;
				zoom = Mathf.Abs(scroll) >= 10f ? scroll / 120f : scroll;
			}
		}

		RtsCameraInput input = new RtsCameraInput
		{
			Move = move,
			LookDegrees = lookDegrees,
			Orbit = orbit,
			Zoom = zoom,
			RotateHeld = rotateHeld,
			FastForward = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed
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
		float distance = Mathf.Clamp(m_Rig.Distance, m_Rig.MinDistance, m_Rig.MaxDistance);
		Vector3 target = transform.position + transform.forward * distance;
		m_Rig.ResetFromViewPreservingPitch(transform.position, target);
		m_WasRotateHeld = false;
	}

	public void FocusOn(Vector3 _worldPoint)
	{
		EnsureInitialized();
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
			TryGetComponent(out m_Camera);

		float minPitch = Mathf.Clamp(m_MinGamePitch, -89f, 89f);
		float maxPitch = Mathf.Clamp(m_MaxGamePitch, -89f, 89f);
		if (maxPitch < minPitch)
		{
			float swap = minPitch;
			minPitch = maxPitch;
			maxPitch = swap;
		}

		m_Rig.Configure(m_MoveSpeed, m_MinDistance, m_MaxDistance, m_ZoomStep, m_BoundsPadding);
		m_Rig.ConfigureSmoothing(m_MoveSmoothTime, m_RotationSmoothTime, m_ZoomSmoothTime);
		m_Rig.FastMoveMultiplier = Mathf.Max(1f, m_FastMoveMultiplier);
		m_Rig.MinPitch = minPitch;
		m_Rig.MaxPitch = maxPitch;
		m_Rig.OrbitSpeedDegrees = Mathf.Max(0f, m_OrbitSpeedDegrees);
		m_Rig.ClampHorizontalBounds = m_ClampHorizontalBounds;
		m_Rig.WorldBounds = m_WorldBounds;
		m_Rig.MinFlightY = Mathf.Min(m_MinFlightY, m_MaxFlightY);
		m_Rig.MaxFlightY = Mathf.Max(m_MinFlightY, m_MaxFlightY);

		float distance = Mathf.Clamp(30f, m_Rig.MinDistance, m_Rig.MaxDistance);
		m_Rig.ResetFromViewPreservingPitch(transform.position, transform.position + transform.forward * distance);

		m_Initialized = true;
	}

	private void EndTemporaryFreeFly()
	{
		if (!m_WasRotateHeld)
			return;

		m_WasRotateHeld = false;
		m_Rig.SetFreeFly(false);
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
