using UnityEngine;

/// <summary>
/// Корень экрана предмиссии: выбор юнита, пресет снаряжения, инвентарь активного пресета.
/// </summary>
[DisallowMultipleComponent]
public sealed class MissionPrepScreenController : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private MissionPrepUnitListView m_UnitList;
	[SerializeField] private MissionPrepUnitListView m_VehicleList;
	[SerializeField] private MissionPrepEquipmentPanelView m_EquipmentPanel;
	[SerializeField] private MissionPrepEquipmentPresetCatalog m_PresetCatalog;
	[SerializeField] private MissionPrepLoadoutCoordinator m_LoadoutCoordinator;
	[SerializeField] private MissionPrepSquadSpawner m_SquadSpawner;
	[SerializeField] private bool m_HideEquipmentUntilSelection = false;
	[SerializeField] private GameObject m_ScreenRoot;

	[Header("Инвентарь пресета (встроен в окно пресетов)")]
	[Tooltip("Объект с Inventory Panel View. Slots Container и Slot Prefab задаются на нём.")]
	[SerializeField] private InventoryPanelView m_PresetInventoryPanel;

	[Header("Доступное снаряжение")]
	[SerializeField] private InventoryPanelView m_AvailableEquipmentPanel;
	[SerializeField] private MissionPrepAvailableEquipmentCatalog m_AvailableEquipmentCatalog;

	[Header("Префаб ячейки (предмиссия)")]
	[SerializeField] private InventorySlotView m_MissionPrepSlotPrefab;

	[SerializeField] private bool m_HideInventoryUntilUnitSelected = false;
	[SerializeField] private bool m_InventoryStartHidden = false;
	#endregion

	#region Private Fields
	private MissionPrepUnitCellView m_CurrentUnitCell;
	private MissionPrepUnitCellView m_LastEquipmentCell;
	private float m_LastEquipmentClickTime = -1f;
	private bool m_WindowOpenedOnce;
	#endregion

	#region Public Properties
	public InventoryPanelView PresetInventoryPanel => m_PresetInventoryPanel;
	public InventoryPanelView AvailableEquipmentPanel => m_AvailableEquipmentPanel;
	public GameObject CurrentUnitRoot => m_CurrentUnitCell != null ? m_CurrentUnitCell.BoundUnitRoot : null;
	public event System.Action UnitEquipmentOpened;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		EnsureLoadoutCoordinator();
		WireLoadoutCoordinator();
		EnsureSquadBoard();
	}

	private void OnEnable()
	{
		EnsureSquadBindingsReady();

		if (m_UnitList != null)
			m_UnitList.UnitCellSelected += HandleUnitSelected;
		if (m_VehicleList != null)
			m_VehicleList.UnitCellSelected += HandleUnitSelected;

		if (m_EquipmentPanel != null)
		{
			m_EquipmentPanel.PresetSelected += HandlePresetSelected;
			m_EquipmentPanel.ArmorVisualSelected += HandleArmorVisualSelected;
			m_EquipmentPanel.CamouflageVisualSelected += HandleCamouflageVisualSelected;
			m_EquipmentPanel.CreateNewPresetRequested += HandleCreateNewPresetRequested;
			m_EquipmentPanel.PresetListChanged += HandlePresetListChanged;
		}

		if (m_HideEquipmentUntilSelection && m_EquipmentPanel != null)
			m_EquipmentPanel.SetVisible(false);
		else if (m_EquipmentPanel != null)
			m_EquipmentPanel.SetVisible(true);

		if (m_InventoryStartHidden)
			SetInventoryVisible(false);
		else
			SetInventoryVisible(true);
	}

	private void OnDisable()
	{
		if (m_UnitList != null)
			m_UnitList.UnitCellSelected -= HandleUnitSelected;
		if (m_VehicleList != null)
			m_VehicleList.UnitCellSelected -= HandleUnitSelected;

		if (m_EquipmentPanel != null)
		{
			m_EquipmentPanel.PresetSelected -= HandlePresetSelected;
			m_EquipmentPanel.ArmorVisualSelected -= HandleArmorVisualSelected;
			m_EquipmentPanel.CamouflageVisualSelected -= HandleCamouflageVisualSelected;
			m_EquipmentPanel.CreateNewPresetRequested -= HandleCreateNewPresetRequested;
			m_EquipmentPanel.PresetListChanged -= HandlePresetListChanged;
		}

		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.ClearUnitBinding(_repaint: false);
	}

#if UNITY_EDITOR
	private void OnValidate()
	{
		TryResolvePresetInventoryPanelReference();

		if (m_PresetInventoryPanel != null &&
		    !m_PresetInventoryPanel.IsConfiguredForDynamicRepaint &&
		    m_PresetInventoryPanel.GetComponentInChildren<InventorySlotView>(true) == null)
			Debug.LogWarning($"{nameof(MissionPrepScreenController)} on {name}: назначьте Slot Prefab на Preset Inventory Panel.", this);
	}
#endif
	#endregion

	#region Public Methods
	public void ShowScreen(bool _visible)
	{
		if (m_ScreenRoot != null)
			m_ScreenRoot.SetActive(_visible);

		if (!_visible && m_HideEquipmentUntilSelection && m_EquipmentPanel != null)
			m_EquipmentPanel.SetVisible(false);
	}

	/// <summary>Подпись пресета для ячейки списка (по состоянию на юните).</summary>
	public string GetPresetLabelForUnit(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return string.Empty;

		if (!_unitRoot.TryGetComponent(out MissionPrepUnitPresetState state))
			return m_PresetCatalog != null ? m_PresetCatalog.GetPresetLabel(0) : string.Empty;

		if (m_LoadoutCoordinator != null &&
		    m_LoadoutCoordinator.TryGetPresetLabelForUnit(state, out string label))
			return label;

		if (m_PresetCatalog == null)
			return string.Empty;

		return m_PresetCatalog.GetPresetLabel(
			m_LoadoutCoordinator != null
				? m_LoadoutCoordinator.ClampPresetCatalogIndex(state.PresetCatalogIndex)
				: m_PresetCatalog.ClampPresetIndex(state.PresetCatalogIndex));
	}

	public void SetInventoryVisible(bool _visible)
	{
		if (m_PresetInventoryPanel != null)
			m_PresetInventoryPanel.gameObject.SetActive(_visible);
	}

	public void RefreshInventoryPanel()
	{
		if (m_LoadoutCoordinator != null)
		{
			m_LoadoutCoordinator.RepaintInventoryPanel();
			m_LoadoutCoordinator.RepaintAvailableEquipmentPanel();
		}
		else
		{
			if (m_PresetInventoryPanel != null)
				m_PresetInventoryPanel.ClearAllSlots();

			if (m_AvailableEquipmentPanel != null)
				m_AvailableEquipmentPanel.ClearAllSlots();
		}

		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	/// <summary>
	/// Окно открывается повторно: полный репейнт нужен только при первом открытии
	/// или если закрытие оставило панель в состоянии, не совпадающем с пресетом.
	/// </summary>
	public void PrepareWindowForOpen()
	{
		bool needsRepaint = !m_WindowOpenedOnce;
		m_WindowOpenedOnce = true;

		if (!needsRepaint
		    && m_LoadoutCoordinator != null
		    && m_LoadoutCoordinator.ConsumePanelRepaintOnOpen())
		{
			needsRepaint = true;
		}

		if (needsRepaint)
			RefreshInventoryPanel();
		else
			MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	private void RefreshPresetInventoryPanel()
	{
		if (m_LoadoutCoordinator != null)
			m_LoadoutCoordinator.RepaintInventoryPanel();
		else if (m_PresetInventoryPanel != null)
			m_PresetInventoryPanel.ClearAllSlots();

		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	public MissionPrepPresetSnapshot GetCurrentPresetSnapshot()
	{
		return m_LoadoutCoordinator != null ? m_LoadoutCoordinator.GetEditingPresetSnapshot() : null;
	}

	public void SelectUnitForEditing(GameObject _unitRoot)
	{
		MissionPrepUnitCellView cell = m_SquadSpawner != null
			? m_SquadSpawner.FindRosterUnitCell(_unitRoot)
			: null;

		if (cell != null)
		{
			m_CurrentUnitCell = cell;
			if (m_UnitList != null)
				m_UnitList.SetSelectedCell(cell);
			if (m_VehicleList != null)
				m_VehicleList.SetSelectedCell(cell);

			BindEquipmentToCell(cell);
			return;
		}

		if (_unitRoot == null || m_EquipmentPanel == null)
			return;

		m_EquipmentPanel.SetVisible(true);
		m_EquipmentPanel.BindToUnit(_unitRoot);
		OnInventoryUnitBindingChanged(true);
	}
	#endregion

	#region Private Methods
	private void EnsureSquadBindingsReady()
	{
		if (m_SquadSpawner == null)
			m_SquadSpawner = GetComponentInChildren<MissionPrepSquadSpawner>(true);

		if (m_SquadSpawner == null || m_SquadSpawner.IsPresentationReady)
			return;

		m_SquadSpawner.SpawnAndBind();
		m_WindowOpenedOnce = false;
	}

	private void EnsureSquadBoard()
	{
		if (GetComponent<MissionPrepSquadBoardController>() == null)
			gameObject.AddComponent<MissionPrepSquadBoardController>();
	}

	private void EnsureLoadoutCoordinator()
	{
		if (m_LoadoutCoordinator == null)
			TryGetComponent(out m_LoadoutCoordinator);

		if (m_LoadoutCoordinator == null)
			m_LoadoutCoordinator = gameObject.AddComponent<MissionPrepLoadoutCoordinator>();

		MissionPrepSharedPresetStore.GetOrCreate(this);
		MissionPrepRuntimePresetRegistry.GetOrCreate(this);
	}

	private void WireLoadoutCoordinator()
	{
		if (m_LoadoutCoordinator == null)
			return;

		TryResolvePresetInventoryPanelReference();
		TryResolveAvailableEquipmentPanelReference();
		TryResolveAvailableEquipmentCatalogReference();

		m_LoadoutCoordinator.Configure(
			m_PresetCatalog,
			m_PresetInventoryPanel,
			m_AvailableEquipmentPanel,
			m_AvailableEquipmentCatalog);

		ApplyMissionPrepSlotPrefab();

		if (m_EquipmentPanel != null)
			m_EquipmentPanel.SetLoadoutCoordinator(m_LoadoutCoordinator);
	}

	private void ApplyMissionPrepSlotPrefab()
	{
		if (m_MissionPrepSlotPrefab == null)
			return;

		if (m_PresetInventoryPanel != null)
			m_PresetInventoryPanel.SetRuntimeSlotPrefab(m_MissionPrepSlotPrefab);

		if (m_AvailableEquipmentPanel != null)
			m_AvailableEquipmentPanel.SetRuntimeSlotPrefab(m_MissionPrepSlotPrefab);
	}

	private void HandleUnitSelected(MissionPrepUnitCellView _cell)
	{
		if (_cell != null && _cell.IsVehicleCell)
			return;

		bool doubleClick = _cell == m_LastEquipmentCell
		                   && Time.unscaledTime - m_LastEquipmentClickTime <= 0.3f;
		m_LastEquipmentCell = _cell;
		m_LastEquipmentClickTime = doubleClick ? -1f : Time.unscaledTime;

		m_CurrentUnitCell = _cell;

		if (m_UnitList != null)
			m_UnitList.SetSelectedCell(_cell);
		if (m_VehicleList != null)
			m_VehicleList.SetSelectedCell(_cell);

		if (!doubleClick)
			return;

		BindEquipmentToCell(_cell);
	}

	private void BindEquipmentToCell(MissionPrepUnitCellView _cell)
	{
		m_CurrentUnitCell = _cell;

		if (m_EquipmentPanel == null)
			return;

		m_EquipmentPanel.SetVisible(true);
		m_EquipmentPanel.BindToUnit(_cell != null ? _cell.BoundUnitRoot : null);
		RefreshUnitCellPresetLabel(_cell);

		OnInventoryUnitBindingChanged(_cell != null && _cell.BoundUnitRoot != null);
	}

	private void HandlePresetSelected(MissionPrepUnitPresetState _state, int _presetIndex)
	{
		if (_state != null)
		{
			MissionPrepUnitCellView cell = m_SquadSpawner != null
				? m_SquadSpawner.FindRosterUnitCell(_state.gameObject)
				: null;
			if (cell != null)
				RefreshUnitCellPresetLabel(cell);

			GetComponent<MissionPrepSquadBoardController>()?.RefreshFreeUnitPresetLabel(_state.gameObject);
		}

		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	private void HandleArmorVisualSelected(MissionPrepUnitPresetState _state, int _armorIndex)
	{
		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	private void HandleCamouflageVisualSelected(MissionPrepUnitPresetState _state, int _camouflageIndex)
	{
		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	private void OnInventoryUnitBindingChanged(bool _hasBoundUnit)
	{
		if (m_HideInventoryUntilUnitSelected)
			SetInventoryVisible(_hasBoundUnit);
		else
			SetInventoryVisible(true);

		m_LoadoutCoordinator?.RefreshModificationCompatibilityHighlights();
		MissionPrepScreenBindings.Instance?.RefreshEquipmentTitle();
	}

	private void RefreshUnitCellPresetLabel(MissionPrepUnitCellView _cell)
	{
		if (_cell == null)
			return;

		if (_cell.IsVehicleCell)
		{
			VehicleCellDisplayBinder.Apply(_cell, _cell.BoundVehicle);
			_cell.SetInteractionEnabled(true);
			return;
		}

		UnitCellDisplayBinder.Apply(_cell, _cell.BoundUnitRoot);
		_cell.SetInteractionEnabled(true);
		// Re-apply boarding caption after binder refresh (own line under armor).
		if (!string.IsNullOrWhiteSpace(_cell.VehicleAssignmentCaption))
			_cell.SetVehicleAssignmentCaption(_cell.VehicleAssignmentCaption);
	}

	private void RefreshAllUnitCellPresetLabels()
	{
		if (m_UnitList != null)
		{
			for (int i = 0; i < m_UnitList.UnitCellCount; i++)
				RefreshUnitCellPresetLabel(m_UnitList.GetUnitCell(i));
		}

		if (m_VehicleList != null)
		{
			for (int i = 0; i < m_VehicleList.UnitCellCount; i++)
				RefreshUnitCellPresetLabel(m_VehicleList.GetUnitCell(i));
			m_VehicleList.RefreshSeatSlots();
		}

		m_SquadSpawner?.RefreshVehicleAssignmentUi();
	}

	private void HandlePresetListChanged()
	{
		RefreshAllUnitCellPresetLabels();
		RefreshPresetInventoryPanel();
	}

	private void HandleCreateNewPresetRequested()
	{
		if (m_EquipmentPanel == null || m_LoadoutCoordinator == null)
			return;

		if (m_LoadoutCoordinator.TryCreateUserPreset(string.Empty, out _))
			m_EquipmentPanel.NotifyPresetCreated();
	}

	private void TryResolvePresetInventoryPanelReference()
	{
		// Явное поле в инспекторе не перезаписываем: эвристика «Units (2)» только для автоподбора без ссылки.
		if (m_PresetInventoryPanel != null && m_PresetInventoryPanel.IsConfiguredForDynamicRepaint)
			return;

		InventoryPanelView[] panels = GetComponentsInChildren<InventoryPanelView>(true);
		for (int i = 0; i < panels.Length; i++)
		{
			if (panels[i] != null && IsMissionPrepInventoryPanel(panels[i]))
			{
				m_PresetInventoryPanel = panels[i];
				return;
			}
		}

		if (m_PresetInventoryPanel == null && panels.Length > 0)
			m_PresetInventoryPanel = panels[0];
	}

	private void TryResolveAvailableEquipmentPanelReference()
	{
		if (m_AvailableEquipmentPanel != null && m_AvailableEquipmentPanel.IsConfiguredForDynamicRepaint)
			return;

		InventoryPanelView[] panels = GetComponentsInChildren<InventoryPanelView>(true);
		for (int i = 0; i < panels.Length; i++)
		{
			if (panels[i] != null && IsMissionPrepAvailableEquipmentPanel(panels[i]))
			{
				m_AvailableEquipmentPanel = panels[i];
				return;
			}
		}
	}

	private void TryResolveAvailableEquipmentCatalogReference()
	{
		if (m_AvailableEquipmentCatalog != null)
			return;

		m_AvailableEquipmentCatalog = GetComponentInChildren<MissionPrepAvailableEquipmentCatalog>(true);
		if (m_AvailableEquipmentCatalog == null && m_PresetCatalog != null)
			m_AvailableEquipmentCatalog = m_PresetCatalog.gameObject.AddComponent<MissionPrepAvailableEquipmentCatalog>();
	}

	private static bool IsMissionPrepInventoryPanel(InventoryPanelView _panel)
	{
		return IsMissionPrepPanelNamed(_panel, "PresetEquipmentPanel", "Units (1)");
	}

	private static bool IsMissionPrepAvailableEquipmentPanel(InventoryPanelView _panel)
	{
		return IsMissionPrepPanelNamed(_panel, "AvailableEquipmentPanel", "Units (3)");
	}

	private static bool IsMissionPrepPanelNamed(InventoryPanelView _panel, string _primaryName, string _fallbackParentName)
	{
		if (_panel == null || !_panel.IsConfiguredForDynamicRepaint)
			return false;

		Transform t = _panel.transform;
		while (t != null)
		{
			if (t.name == "UnitInventory" || t.name == "InventoryRoot" || t.name == "Ground")
				return false;

			if (t.name == _primaryName || t.name == _fallbackParentName)
				return true;

			t = t.parent;
		}

		return false;
	}
	#endregion
}
