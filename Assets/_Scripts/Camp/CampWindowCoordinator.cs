using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class CampWindowCoordinator : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampPresetScreenController m_PresetScreen;
	[SerializeField] private CampInventoryPanelController m_InventoryPanel;
	[SerializeField] private CampCinematicCameraController m_CinematicCamera;
	#endregion

	#region Private Fields
	private bool m_ReturnToU;
	#endregion

	#region Public Properties
	public CampPresetScreenController PresetScreen => m_PresetScreen;
	public CampInventoryPanelController InventoryPanel => m_InventoryPanel;
	public CampCinematicCameraController CinematicCamera => m_CinematicCamera;
	public bool IsInventoryOpen => m_InventoryPanel != null && m_InventoryPanel.IsOpen;
	public bool IsAnyWindowOpen => (m_PresetScreen != null && m_PresetScreen.IsOpen) || IsInventoryOpen;
	#endregion

	#region Public Methods
	public void Configure(
		CampPresetScreenController _presetScreen,
		CampInventoryPanelController _inventoryPanel = null,
		CampCinematicCameraController _cinematicCamera = null)
	{
		m_PresetScreen = _presetScreen;
		m_InventoryPanel = _inventoryPanel;
		m_CinematicCamera = _cinematicCamera;
	}

	public void SyncCinematicCamera()
	{
		if (m_CinematicCamera == null)
			return;

		bool windowOpen = (m_PresetScreen != null && m_PresetScreen.IsOpen) || IsInventoryOpen;
		if (!windowOpen)
		{
			m_CinematicCamera.Deactivate();
			return;
		}

		CampSelectionService selection = m_PresetScreen != null
			? m_PresetScreen.Selection
			: CampSelectionService.Instance;
		GameObject unit = selection != null ? selection.SelectedUnit : null;
		if (unit != null)
			m_CinematicCamera.SetTarget(unit);
		else
			m_CinematicCamera.Deactivate();
	}

	public bool OpenInventory()
	{
		if (m_InventoryPanel == null)
			return false;

		CampSelectionService selection = m_PresetScreen != null
			? m_PresetScreen.Selection
			: CampSelectionService.Instance;
		GameObject unit = selection != null ? selection.SelectedUnit : null;
		if (unit == null)
			return false;

		m_ReturnToU = m_PresetScreen != null && m_PresetScreen.IsOpen;
		if (m_ReturnToU)
			m_PresetScreen.Hide();

		if (!m_InventoryPanel.Show(unit))
		{
			if (m_ReturnToU && m_PresetScreen != null)
				m_PresetScreen.Show();
			m_ReturnToU = false;
			return false;
		}

		EscapeInputRouter.Push(this, HandleInventoryEscape);
		SyncCinematicCamera();
		return true;
	}

	public void CloseInventory()
	{
		if (m_InventoryPanel == null || !m_InventoryPanel.IsOpen)
			return;

		m_InventoryPanel.Hide();
		EscapeInputRouter.Remove(this);

		bool returnToU = m_ReturnToU;
		m_ReturnToU = false;
		if (returnToU && m_PresetScreen != null)
			m_PresetScreen.Show();

		SyncCinematicCamera();
	}
	#endregion

	#region Unity Lifecycle
	private void Update()
	{
		if (!PauseMenuController.IsPaused)
			HandleInput();

		SyncCinematicCamera();
	}

	private void OnDisable()
	{
		EscapeInputRouter.Remove(this);
		if (m_CinematicCamera != null)
			m_CinematicCamera.Deactivate();
	}

	private void OnDestroy()
	{
		EscapeInputRouter.Remove(this);
	}
	#endregion

	#region Private Methods
	private void HandleInput()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return;

		if (keyboard.uKey.wasPressedThisFrame)
		{
			if (IsInventoryOpen)
			{
				CloseInventory();
				if (m_PresetScreen != null)
					m_PresetScreen.Show();
			}
			else if (m_PresetScreen != null)
			{
				m_PresetScreen.Toggle();
			}

			return;
		}

		if (keyboard.iKey.wasPressedThisFrame)
		{
			if (IsInventoryOpen)
				CloseInventory();
			else
				OpenInventory();
		}
	}

	private bool HandleInventoryEscape()
	{
		if (!IsInventoryOpen)
			return false;

		CloseInventory();
		return true;
	}
	#endregion
}
