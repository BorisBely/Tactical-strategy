using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(450)]
[DisallowMultipleComponent]
public sealed class CampLegacyUiAdapter : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampCinematicCameraController m_CinematicCamera;
	[SerializeField] private CampRecoveryPanelController m_RecoveryPanel;
	[SerializeField] private RtsUnitSelectionManager m_RtsSelection;
	[SerializeField] private MissionPrepScreenController m_ScreenController;
	[SerializeField] private MissionPrepSquadSpawner m_SquadSpawner;
	#endregion

	#region Private Fields
	private readonly List<RtsUnitMember> m_SelectedBuffer = new List<RtsUnitMember>(16);
	private GameObject m_CurrentTarget;
	private bool m_AppliedBlocked;
	private bool m_AppliedBlockedState;
	#endregion

	#region Public Properties
	public bool IsMissionPrepOpen =>
		MissionPrepScreenBindings.Instance != null && MissionPrepScreenBindings.Instance.IsMissionPrepOpen;

	public bool IsInventoryOpen =>
		InventoryScreenBindings.Instance != null && InventoryScreenBindings.Instance.IsInventoryOpen;

	public bool IsRecoveryOpen => m_RecoveryPanel != null && m_RecoveryPanel.IsPanelVisible;
	public bool IsLegacyWindowOpen => IsMissionPrepOpen || IsInventoryOpen || IsRecoveryOpen;
	public GameObject CurrentCameraTarget => m_CurrentTarget;
	public bool InputBlockedApplied => m_AppliedBlocked && m_AppliedBlockedState;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		ResolveReferences();
	}

	private void OnDisable()
	{
		ApplyInputBlocked(false);
		ReleaseCamera();
	}

	private void OnDestroy()
	{
		ApplyInputBlocked(false);
		ReleaseCamera();
	}

	private void Update()
	{
		ResolveReferences();

		bool anyOpen = IsLegacyWindowOpen;
		ApplyInputBlocked(anyOpen);

		GameObject target = ResolveWindowTarget();
		if (anyOpen && target != null)
		{
			if (m_CurrentTarget != target)
			{
				m_CurrentTarget = target;
				m_CinematicCamera?.SetTarget(target);
			}
		}
		else
		{
			ReleaseCamera();
		}
	}
	#endregion

	#region Public Methods
	public void Configure(
		CampCinematicCameraController _cinematicCamera,
		CampRecoveryPanelController _recoveryPanel,
		RtsUnitSelectionManager _rtsSelection,
		MissionPrepScreenController _screenController,
		MissionPrepSquadSpawner _squadSpawner)
	{
		m_CinematicCamera = _cinematicCamera;
		m_RecoveryPanel = _recoveryPanel;
		m_RtsSelection = _rtsSelection;
		m_ScreenController = _screenController;
		m_SquadSpawner = _squadSpawner;
	}

	public void RefreshState()
	{
		Update();
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_CinematicCamera == null)
			m_CinematicCamera = FindAnyObjectByType<CampCinematicCameraController>(FindObjectsInactive.Include);
		if (m_RecoveryPanel == null)
			m_RecoveryPanel = FindAnyObjectByType<CampRecoveryPanelController>(FindObjectsInactive.Include);
		if (m_RtsSelection == null)
			m_RtsSelection = RtsUnitSelectionManager.Instance;
		if (m_RtsSelection == null)
			m_RtsSelection = FindAnyObjectByType<RtsUnitSelectionManager>(FindObjectsInactive.Include);
		if (m_ScreenController == null)
			m_ScreenController = FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		if (m_SquadSpawner == null)
			m_SquadSpawner = FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
	}

	private GameObject ResolveWindowTarget()
	{
		if (!IsLegacyWindowOpen)
			return null;

		GameObject target = null;
		if (IsMissionPrepOpen && m_ScreenController != null)
			target = m_ScreenController.CurrentUnitRoot;

		if (target == null)
			target = ResolveRtsSelectionTarget();

		if (target == null && IsInventoryOpen)
			target = ResolveVehicleInventoryTarget();

		if (target == null && IsRecoveryOpen && m_RtsSelection != null)
		{
			m_RtsSelection.EnsurePlayerUnitSelected();
			target = ResolveRtsSelectionTarget();
		}

		if (target == null && m_SquadSpawner != null && m_SquadSpawner.UnitCells != null)
		{
			for (int i = 0; i < m_SquadSpawner.UnitCells.Count; i++)
			{
				MissionPrepUnitCellView cell = m_SquadSpawner.UnitCells[i];
				if (cell != null && cell.BoundUnitRoot != null)
				{
					target = cell.BoundUnitRoot;
					break;
				}
			}
		}

		return target;
	}

	private GameObject ResolveRtsSelectionTarget()
	{
		if (m_RtsSelection == null)
			return null;

		m_SelectedBuffer.Clear();
		m_RtsSelection.CopyValidSelectedUnits(m_SelectedBuffer);
		for (int i = 0; i < m_SelectedBuffer.Count; i++)
		{
			RtsUnitMember member = m_SelectedBuffer[i];
			if (member != null)
				return member.gameObject;
		}

		return null;
	}

	private static GameObject ResolveVehicleInventoryTarget()
	{
		VehicleInventory vehicleInventory = InventoryScreenBindings.Instance != null
			? InventoryScreenBindings.Instance.GetActiveVehicleInventoryForUi()
			: null;
		if (vehicleInventory == null)
			return null;

		VehicleController controller = vehicleInventory.GetComponentInParent<VehicleController>();
		if (controller != null)
			return controller.gameObject;

		return vehicleInventory.gameObject;
	}

	private void ApplyInputBlocked(bool _blocked)
	{
		if (m_AppliedBlocked && m_AppliedBlockedState == _blocked)
			return;

		m_AppliedBlocked = true;
		m_AppliedBlockedState = _blocked;

		if (m_RtsSelection != null && m_RtsSelection.InputBlocked != _blocked)
			m_RtsSelection.SetInputBlocked(_blocked);

		GameCommandInput input = GameCommandInput.Instance;
		if (input != null && input.InputBlocked != _blocked)
			input.SetInputBlocked(_blocked);
	}

	private void ReleaseCamera()
	{
		if (m_CurrentTarget == null)
			return;

		m_CurrentTarget = null;
		m_CinematicCamera?.Deactivate();
	}
	#endregion
}
