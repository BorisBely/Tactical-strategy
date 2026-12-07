using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepSquadBoardController : MonoBehaviour
{
	private const float c_SubgroupWidth = 122f;
	private const float c_UnitWidth = 56f;
	private const float c_UnitHeight = 22f;
	private const float c_UnitSpacing = 2f;

	private MissionPrepScreenController m_Screen;
	private MissionPrepSquadSpawner m_Spawner;
	private SquadSystem m_System;
	private ScrollRect m_MissionScroll;
	private RectTransform m_MissionContent;
	private RectTransform m_BaseContent;
	private RectTransform m_CardList;
	private RectTransform m_FreeSection;
	private RectTransform m_FreeGrid;
	private TMP_Text m_FreeCountText;
	private TMP_Text m_AddSelectedLabel;
	private GameObject m_InspectorPanel;
	private bool m_InspectorSuppressed;
	private TMP_InputField m_ReserveSearch;
	private Button m_UnitsFilterButton;
	private Button m_VehiclesFilterButton;
	private Button m_SortFilterButton;
	private bool m_ShowUnitsInReserve = true;
	private bool m_ShowVehiclesInReserve = true;
	private int m_ReserveSortMode;
	private readonly HashSet<UnitId> m_ReserveSelection = new HashSet<UnitId>();
	private readonly List<MissionPrepUnitCellView> m_SubscribedCells = new List<MissionPrepUnitCellView>(24);
	private UnitId m_ReserveAnchor;
	private TMP_Text m_StatusText;
	private TMP_Text m_InspectorText;
	private Button m_ActionButton;
	private Button m_DeploymentButton;
	private Button m_UndoButton;
	private Button m_RedoButton;
	private readonly Dictionary<SquadId, RectTransform> m_CardById = new Dictionary<SquadId, RectTransform>(8);
	private int m_BuiltCardCount;
	private bool m_LastScreenOpen;
	private bool m_Subscribed;
	private string m_LastMessage;
	private bool m_LastMessageIsError;

	private EditorSelectionKind m_EditorKind;
	private SquadId m_EditorSquad;
	private SubgroupId m_EditorSubgroup;
	private UnitId m_EditorUnit;
	private UnitId m_LastClickedUnit;
	private float m_LastClickTime = -1f;

	public bool IsInitialized { get; private set; }
	public int BuiltCardCount => m_BuiltCardCount;
	public int ReserveSelectionCount => m_ReserveSelection.Count;

	public bool TryGetCardRoot(SquadId _squadId, out RectTransform _root)
	{
		_root = null;
		return m_CardById.TryGetValue(_squadId, out _root) && _root != null;
	}

	public void SetReserveSearch(string _text)
	{
		if (m_ReserveSearch == null)
			return;

		m_ReserveSearch.SetTextWithoutNotify(_text ?? string.Empty);
		SyncReserveCells();
	}

	private void Start()
	{
		Initialize();
	}

	private void OnEnable()
	{
		if (IsInitialized)
			Subscribe();
	}

	private void OnDisable()
	{
		Unsubscribe();
	}

	private void OnDestroy()
	{
		Unsubscribe();
		if (m_Screen != null)
			m_Screen.UnitEquipmentOpened -= HandleEquipmentOpened;
	}

	private void Update()
	{
		if (!IsInitialized || m_System == null)
			return;

		bool open = MissionPrepScreenBindings.Instance != null
		            && MissionPrepScreenBindings.Instance.IsMissionPrepOpen;

		if (open && !m_LastScreenOpen)
		{
			m_LastMessage = null;
			RefreshBoard();
		}

		m_LastScreenOpen = open;
		if (!open || GameInputGate.ShouldBlockGameplayInput())
			return;

		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return;

		if (keyboard.ctrlKey.isPressed && keyboard.zKey.wasPressedThisFrame
		    && !keyboard.shiftKey.isPressed)
		{
			HandleUndo();
			return;
		}

		if (keyboard.ctrlKey.isPressed
		    && (keyboard.yKey.wasPressedThisFrame || keyboard.shiftKey.isPressed && keyboard.zKey.wasPressedThisFrame))
		{
			HandleRedo();
		}
	}

	public void CreateSquadDraft()
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.CreateSquad(Array.Empty<UnitId>()));

		if (result.IsSuccess && result.AffectedSquads.Count > 0)
			SelectSquad(result.AffectedSquads[0]);

		ApplyResult(result);
	}

	public void RefreshBoard()
	{
		if (!IsInitialized || m_System == null || m_CardList == null)
			return;

		ClearChildren(m_CardList);
		m_CardById.Clear();
		m_BuiltCardCount = 0;

		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null)
				continue;

			BuildSquadCard(squad);
			m_BuiltCardCount++;
		}

		RefreshBoardAuxiliary();
	}

	private void SyncCards(IReadOnlyList<SquadId> _affectedSquads)
	{
		if (!IsInitialized || m_System == null || m_CardList == null)
			return;

		if (_affectedSquads == null || _affectedSquads.Count == 0)
		{
			RefreshBoard();
			return;
		}

		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < _affectedSquads.Count; i++)
		{
			SquadId squadId = _affectedSquads[i];
			RemoveCard(squadId);

			SquadDefinition squad = repository.GetSquad(squadId);
			if (squad != null)
				BuildSquadCard(squad);
		}

		List<SquadId> stale = null;
		foreach (KeyValuePair<SquadId, RectTransform> pair in m_CardById)
		{
			if (repository.GetSquad(pair.Key) != null)
				continue;

			if (stale == null)
				stale = new List<SquadId>(2);
			stale.Add(pair.Key);
		}

		if (stale != null)
		{
			for (int i = 0; i < stale.Count; i++)
				RemoveCard(stale[i]);
		}

		ApplyCardOrder();
		m_BuiltCardCount = m_CardById.Count;
		RefreshBoardAuxiliary();
	}

	private void RefreshBoardAuxiliary()
	{
		SyncReserveCellSubscriptions();
		UpdateReserveHighlights();
		RefreshFreeMissionSection();
		RefreshInspector();
		RefreshStatus();

		if (m_UndoButton != null)
			m_UndoButton.interactable = m_System.Commands.CanUndo;
		if (m_RedoButton != null)
			m_RedoButton.interactable = m_System.Commands.CanRedo;

		SyncReserveCells();

		if (m_CardList != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_CardList);
		if (m_MissionContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_MissionContent);
	}

	private void ApplyCardOrder()
	{
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadId squadId = repository.Order[i];
			if (m_CardById.TryGetValue(squadId, out RectTransform card) && card != null)
				card.SetSiblingIndex(i);
		}
	}

	private void RemoveCard(SquadId _squadId)
	{
		if (!m_CardById.TryGetValue(_squadId, out RectTransform card))
			return;

		m_CardById.Remove(_squadId);
		if (card == null)
			return;

		card.gameObject.SetActive(false);
		card.SetParent(null, false);
		Destroy(card.gameObject);
	}

	private void Initialize()
	{
		if (IsInitialized)
			return;

		m_Screen = GetComponent<MissionPrepScreenController>();
		m_Spawner = FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		m_System = SquadSystem.EnsureExists();

		if (m_Screen == null || m_Spawner == null || m_System == null)
		{
			Debug.LogWarning($"{nameof(MissionPrepSquadBoardController)} on {name}: missing screen, spawner or SquadSystem.", this);
			return;
		}

		m_MissionScroll = FindDeepComponent<ScrollRect>(transform, "PrepUnitListScroll");
		m_MissionContent = m_MissionScroll != null ? m_MissionScroll.content as RectTransform : null;
		m_BaseContent = FindScrollContent("PrepVehicleListScroll");

		if (m_MissionScroll == null || m_MissionContent == null)
		{
			Debug.LogWarning($"{nameof(MissionPrepSquadBoardController)} on {name}: mission column scroll not found.", this);
			return;
		}

		DisableLegacyDropZones();
		ReparentMissionCellsToBase();
		BuildBoardUi();
		Subscribe();

		if (m_Screen != null)
			m_Screen.UnitEquipmentOpened += HandleEquipmentOpened;

		IsInitialized = true;
		RefreshBoard();
	}

	private void DisableLegacyDropZones()
	{
		MissionPrepRosterColumnDropZone[] zones =
			m_MissionScroll.GetComponentsInParent<MissionPrepRosterColumnDropZone>(true);
		for (int i = 0; i < zones.Length; i++)
			zones[i].enabled = false;

		MissionPrepRosterColumnDropZone contentZone =
			m_MissionContent.GetComponent<MissionPrepRosterColumnDropZone>();
		if (contentZone != null)
			contentZone.enabled = false;
	}

	private void ReparentMissionCellsToBase()
	{
		for (int i = m_MissionContent.childCount - 1; i >= 0; i--)
		{
			Transform child = m_MissionContent.GetChild(i);
			MissionPrepUnitCellView cell = child.GetComponent<MissionPrepUnitCellView>();
			if (cell != null && m_BaseContent != null)
			{
				cell.transform.SetParent(m_BaseContent, false);
				continue;
			}

			child.gameObject.SetActive(false);
			Destroy(child.gameObject);
		}
	}

	private void BuildBoardUi()
	{
		VerticalLayoutGroup contentLayout = m_MissionContent.GetComponent<VerticalLayoutGroup>();
		if (contentLayout == null)
			contentLayout = m_MissionContent.gameObject.AddComponent<VerticalLayoutGroup>();
		contentLayout.spacing = 6f;
		contentLayout.padding = new RectOffset(4, 4, 4, 4);
		contentLayout.childAlignment = TextAnchor.UpperCenter;
		contentLayout.childControlWidth = true;
		contentLayout.childControlHeight = false;
		contentLayout.childForceExpandWidth = true;
		contentLayout.childForceExpandHeight = false;

		ContentSizeFitter contentFitter = m_MissionContent.GetComponent<ContentSizeFitter>();
		if (contentFitter == null)
			contentFitter = m_MissionContent.gameObject.AddComponent<ContentSizeFitter>();
		contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		GameObject header = CreateBackground("SquadBoardHeader", m_MissionContent, InventoryUiTheme.TitleBar);
		VerticalLayoutGroup headerLayout = header.AddComponent<VerticalLayoutGroup>();
		headerLayout.spacing = 4f;
		headerLayout.padding = new RectOffset(6, 6, 6, 6);
		headerLayout.childControlWidth = true;
		headerLayout.childControlHeight = false;
		headerLayout.childForceExpandWidth = true;
		headerLayout.childForceExpandHeight = false;
		SetLayout(header, -1f, 88f, true, false);

		RectTransform topRow = CreateRow("TopRow", header.transform, 28f);
		CreateButton(topRow, "＋ Отряд", CreateSquadDraft, 78f, 24f);
		CreateButton(topRow, "Начать", HandleStartMission, 58f, 24f);
		CreateButton(topRow, "Сохранить", SaveMissionToDefaultPath, 70f, 24f);
		CreateButton(topRow, "Загрузить", LoadMissionFromDefaultPath, 70f, 24f);
		m_UndoButton = CreateButton(topRow, "Отменить", HandleUndo, 74f, 24f);
		m_RedoButton = CreateButton(topRow, "Повторить", HandleRedo, 74f, 24f);
		m_StatusText = CreateText(topRow, string.Empty, 12f, TextAlignmentOptions.MidlineLeft, InventoryUiTheme.PrimaryText, true);
		m_StatusText.enableWordWrapping = false;
		m_StatusText.overflowMode = TextOverflowModes.Ellipsis;

		BuildInspectorPanelOrFallback(header.transform);

		RectTransform filterRow = CreateRow("ReserveTools", header.transform, 24f);
		m_ReserveSearch = CreateInputField(filterRow, "Поиск резерва", 132f);
		m_ReserveSearch.onValueChanged.AddListener(_value => SyncReserveCells());
		m_UnitsFilterButton = CreateButton(filterRow, "Бойцы", ToggleUnitsFilter, 54f, 22f);
		m_VehiclesFilterButton = CreateButton(filterRow, "Техника", ToggleVehiclesFilter, 58f, 22f);
		m_SortFilterButton = CreateButton(filterRow, "Имя", ToggleReserveSort, 46f, 22f);
		CreateButton(filterRow, "×", ResetReserveFilters, 20f, 22f);
		RefreshReserveFilterButtons();

		BuildFreeMissionSection();

		GameObject list = new GameObject("SquadCards", typeof(RectTransform));
		list.transform.SetParent(m_MissionContent, false);
		m_CardList = list.transform as RectTransform;
		VerticalLayoutGroup listLayout = list.AddComponent<VerticalLayoutGroup>();
		listLayout.spacing = 6f;
		listLayout.padding = new RectOffset(0, 0, 0, 0);
		listLayout.childAlignment = TextAnchor.UpperCenter;
		listLayout.childControlWidth = true;
		listLayout.childControlHeight = false;
		listLayout.childForceExpandWidth = true;
		listLayout.childForceExpandHeight = false;
		SetLayout(list, -1f, -1f, true, false);
		ContentSizeFitter listFitter = list.AddComponent<ContentSizeFitter>();
		listFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		listFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		GameObject reserve = CreateBackground("SquadReserveDrop", m_MissionContent, new Color(0.16f, 0.16f, 0.16f, 0.65f));
		SetLayout(reserve, -1f, 30f, true, false);
		CreateTextStretch(reserve.transform, "Перетащите сюда, чтобы исключить из миссии", 11f, TextAlignmentOptions.Midline, InventoryUiTheme.SectionHeaderText);
		MissionPrepSquadBoardDropZone reserveZone = reserve.AddComponent<MissionPrepSquadBoardDropZone>();
		reserveZone.Configure(
			_cell => TryDropCellToReserve(_cell),
			HandleDropUnitToReserve,
			null,
			PreviewCellToReserve,
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId })));
	}

	private void BuildInspectorPanelOrFallback(Transform _header)
	{
		Transform equipmentPanel = FindDeepChild(transform, "PrepPresetEquipmentPanel");
		Transform content = equipmentPanel != null
			? FindDeepChild(equipmentPanel, "ColumnContent")
			: null;

		if (content != null)
		{
			GameObject panel = CreateBackground(
				"SquadInspectorPanel",
				content,
				InventoryUiTheme.TitleBar);
			m_InspectorPanel = panel;
			RectTransform rect = panel.transform as RectTransform;
			rect.anchorMin = new Vector2(0f, 1f);
			rect.anchorMax = new Vector2(1f, 1f);
			rect.pivot = new Vector2(0.5f, 1f);
			rect.anchoredPosition = Vector2.zero;
			rect.sizeDelta = new Vector2(0f, 96f);

			LayoutElement layoutElement = panel.AddComponent<LayoutElement>();
			layoutElement.ignoreLayout = true;
			layoutElement.preferredHeight = 96f;

			VerticalLayoutGroup layout = panel.AddComponent<VerticalLayoutGroup>();
			layout.spacing = 4f;
			layout.padding = new RectOffset(6, 6, 6, 6);
			layout.childControlWidth = true;
			layout.childControlHeight = false;
			layout.childForceExpandWidth = true;
			layout.childForceExpandHeight = false;

			m_InspectorText = CreateText(
				panel.transform,
				string.Empty,
				11f,
				TextAlignmentOptions.MidlineLeft,
				InventoryUiTheme.PrimaryText,
				true);
			m_InspectorText.enableWordWrapping = true;
			m_InspectorText.overflowMode = TextOverflowModes.Ellipsis;
			LayoutElement textLayout = m_InspectorText.GetComponent<LayoutElement>();
			if (textLayout != null)
				textLayout.preferredHeight = 38f;

			RectTransform actions = CreateRow("InspectorActions", panel.transform, 24f);
			actions.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
			m_DeploymentButton = CreateButton(actions, "Старт", HandleDeploymentClicked, 118f, 22f);
			m_DeploymentButton.gameObject.SetActive(false);
			m_ActionButton = CreateButton(actions, "Расформировать", HandleActionClicked, 126f, 22f);
			m_ActionButton.gameObject.SetActive(false);

			panel.transform.SetAsLastSibling();
			return;
		}

		RectTransform inspectorRow = CreateRow("InspectorRow", _header, 32f);
		m_InspectorText = CreateText(inspectorRow, string.Empty, 11f, TextAlignmentOptions.MidlineLeft, InventoryUiTheme.PrimaryText, true);
		m_InspectorText.enableWordWrapping = false;
		m_InspectorText.overflowMode = TextOverflowModes.Ellipsis;
		m_DeploymentButton = CreateButton(inspectorRow, "Старт", HandleDeploymentClicked, 100f, 22f);
		m_DeploymentButton.gameObject.SetActive(false);
		m_ActionButton = CreateButton(inspectorRow, "Расформировать", HandleActionClicked, 108f, 22f);
		m_ActionButton.gameObject.SetActive(false);
	}
	private void BuildFreeMissionSection()
	{
		GameObject section = CreateBackground(
			"MissionFreeSection",
			m_MissionContent,
			new Color(0.11f, 0.11f, 0.11f, 0.9f));
		SetLayout(section, -1f, -1f, true, false);

		VerticalLayoutGroup layout = section.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(5, 5, 4, 4);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;

		RectTransform header = CreateRow("FreeHeader", section.transform, 22f);
		header.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
		CreateText(header, "Свободные на миссии", 11f, TextAlignmentOptions.MidlineLeft, InventoryUiTheme.PrimaryText, true);
		Button addSelected = CreateButton(header, "+", HandleAddSelectedToMission, 20f, 20f);
		m_AddSelectedLabel = addSelected.GetComponentInChildren<TMP_Text>(true);
		m_FreeCountText = CreateText(header, "0", 11f, TextAlignmentOptions.MidlineRight, InventoryUiTheme.SectionHeaderText, false, 34f);

		GameObject grid = new GameObject("FreeGrid", typeof(RectTransform));
		grid.transform.SetParent(section.transform, false);
		m_FreeGrid = grid.transform as RectTransform;
		GridLayoutGroup gridLayout = grid.AddComponent<GridLayoutGroup>();
		gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		gridLayout.constraintCount = 4;
		gridLayout.cellSize = new Vector2(86f, 22f);
		gridLayout.spacing = new Vector2(3f, 3f);
		gridLayout.padding = new RectOffset(0, 0, 0, 0);
		gridLayout.childAlignment = TextAnchor.UpperLeft;
		SetLayout(grid, -1f, 22f, true, false);

		MissionPrepSquadBoardDropZone zone = section.AddComponent<MissionPrepSquadBoardDropZone>();
		zone.Configure(
			TryAddCellToMission,
			TryRemoveUnitToMissionFree,
			null,
			PreviewCellToMission,
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.RemoveUnits(new[] { _unitId })));
	}

	private void RefreshFreeMissionSection()
	{
		if (m_FreeGrid == null || m_System == null)
			return;

		for (int i = m_FreeGrid.childCount - 1; i >= 0; i--)
		{
			GameObject child = m_FreeGrid.GetChild(i).gameObject;
			child.SetActive(false);
			Destroy(child);
		}

		List<UnitId> freeUnits = new List<UnitId>(8);
		m_System.MissionRoster.GetFreeMissionUnits(m_System.Repository, freeUnits);

		if (m_FreeCountText != null)
			m_FreeCountText.text = freeUnits.Count.ToString();

		for (int i = 0; i < freeUnits.Count; i++)
			CreateFreeUnitButton(freeUnits[i]);

		int rows = Mathf.Max(1, (freeUnits.Count + 3) / 4);
		SetLayout(m_FreeGrid.gameObject, -1f, rows * 22f + Mathf.Max(0, rows - 1) * 3f, true, false);

		LayoutRebuilder.ForceRebuildLayoutImmediate(m_FreeGrid);
	}

	private void CreateFreeUnitButton(UnitId _unitId)
	{
		GameObject buttonGo = CreateBackground("FreeUnit", m_FreeGrid, InventoryUiTheme.CellBackground);
		Button button = buttonGo.AddComponent<Button>();
		button.targetGraphic = buttonGo.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		CreateTextStretch(
			buttonGo.transform,
			ResolveUnitShortName(_unitId),
			10f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.PrimaryText);

		UnitId unitId = _unitId;
		button.onClick.AddListener(() =>
		{
			SquadBoardUnitDrag drag = buttonGo.GetComponent<SquadBoardUnitDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = unitId == m_LastClickedUnit
			                   && Time.unscaledTime - m_LastClickTime <= 0.3f;
			m_LastClickedUnit = unitId;
			m_LastClickTime = doubleClick ? -1f : Time.unscaledTime;
			HandleFreeUnitClicked(unitId, doubleClick);
		});

		SquadBoardUnitDrag unitDrag = buttonGo.AddComponent<SquadBoardUnitDrag>();
		unitDrag.Configure(this, unitId);

		SquadContextMenuTrigger unitMenu = buttonGo.AddComponent<SquadContextMenuTrigger>();
		unitMenu.Configure(position => ShowFreeUnitMenu(unitId, position));
	}

	private void HandleFreeUnitClicked(UnitId _unitId, bool _openEquipment)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.FreeUnit;
		m_EditorSquad = default;
		m_EditorSubgroup = default;
		m_EditorUnit = _unitId;
		RefreshInspector();

		if (_openEquipment
		    && UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot)
		    && unitRoot != null)
		{
			m_Screen?.SelectUnitForEditing(unitRoot);
		}
	}

	private void SyncReserveCellSubscriptions()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		bool same = m_SubscribedCells.Count == cells.Count;
		if (same)
		{
			for (int i = 0; i < cells.Count; i++)
			{
				if (m_SubscribedCells[i] != cells[i])
				{
					same = false;
					break;
				}
			}
		}

		if (same)
			return;

		for (int i = 0; i < m_SubscribedCells.Count; i++)
		{
			if (m_SubscribedCells[i] != null)
				m_SubscribedCells[i].Clicked -= HandleReserveCellClicked;
		}

		m_SubscribedCells.Clear();
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null)
				continue;

			cell.Clicked += HandleReserveCellClicked;
			m_SubscribedCells.Add(cell);
		}
	}

	private void HandleReserveCellClicked(MissionPrepUnitCellView _cell)
	{
		if (_cell == null || _cell.IsVehicleCell || _cell.IsInsideSeatSlot || _cell.BoundUnitRoot == null)
			return;

		UnitId unitId = UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
		if (unitId.IsEmpty || m_System == null || m_System.MissionRoster.ContainsUnit(unitId))
			return;

		Keyboard keyboard = Keyboard.current;
		bool ctrl = keyboard != null && keyboard.ctrlKey.isPressed;
		bool shift = keyboard != null && keyboard.shiftKey.isPressed;

		if (shift && !m_ReserveAnchor.IsEmpty)
		{
			SelectReserveRange(m_ReserveAnchor, unitId);
		}
		else if (ctrl)
		{
			if (!m_ReserveSelection.Add(unitId))
				m_ReserveSelection.Remove(unitId);
			m_ReserveAnchor = unitId;
		}
		else
		{
			m_ReserveSelection.Clear();
			m_ReserveSelection.Add(unitId);
			m_ReserveAnchor = unitId;
		}

		UpdateReserveHighlights();
	}

	private void SelectReserveRange(UnitId _anchor, UnitId _target)
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		int start = -1;
		int end = -1;

		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (unitId == _anchor)
				start = i;
			if (unitId == _target)
				end = i;
		}

		if (start < 0 || end < 0)
			return;

		int from = Mathf.Min(start, end);
		int to = Mathf.Max(start, end);
		for (int i = from; i <= to; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (!unitId.IsEmpty && !m_System.MissionRoster.ContainsUnit(unitId))
				m_ReserveSelection.Add(unitId);
		}
	}

	private void UpdateReserveHighlights()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		List<UnitId> selectionSnapshot = new List<UnitId>(m_ReserveSelection);
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsVehicleCell || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			if (unitId.IsEmpty || m_System.MissionRoster.ContainsUnit(unitId))
				m_ReserveSelection.Remove(unitId);

			MissionPrepSquadReserveDragPayload payload = cell.GetComponent<MissionPrepSquadReserveDragPayload>();
			if (payload == null)
				payload = cell.gameObject.AddComponent<MissionPrepSquadReserveDragPayload>();
			payload.SetSelection(selectionSnapshot);

			SetReserveHighlight(cell, m_ReserveSelection.Contains(unitId));
		}

		if (m_AddSelectedLabel != null)
		{
			m_AddSelectedLabel.text = m_ReserveSelection.Count > 0
				? "+" + m_ReserveSelection.Count
				: "+";
		}
	}

	private void SetReserveHighlight(MissionPrepUnitCellView _cell, bool _active)
	{
		Transform existing = _cell.transform.Find("SquadReserveSelected");
		if (!_active)
		{
			if (existing != null)
				Destroy(existing.gameObject);
			return;
		}

		if (existing != null)
			return;

		GameObject overlay = new GameObject("SquadReserveSelected", typeof(RectTransform), typeof(Image));
		overlay.transform.SetParent(_cell.transform, false);
		RectTransform rect = overlay.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		rect.SetAsFirstSibling();
		LayoutElement layout = overlay.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;

		Image image = overlay.GetComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = new Color(0.32f, 0.55f, 0.38f, 0.24f);
		image.raycastTarget = false;
	}

	public void AddSelectedReserveToMission()
	{
		HandleAddSelectedToMission();
	}

	private void HandleAddSelectedToMission()
	{
		if (m_Screen == null || m_System == null)
			return;

		List<UnitId> units = new List<UnitId>(m_ReserveSelection.Count);
		units.AddRange(m_ReserveSelection);

		if (units.Count == 0)
		{
			GameObject root = m_Screen.CurrentUnitRoot;
			if (root != null)
			{
				UnitId unitId = UnitPersistentId.EnsureFor(root);
				if (!unitId.IsEmpty)
					units.Add(unitId);
			}
		}

		if (units.Count == 0)
		{
			m_LastMessage = "Выберите бойца в резерве";
			m_LastMessageIsError = true;
			RefreshStatus();
			return;
		}

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AddUnitsToMission(units));

		if (result.IsSuccess || result.Status == SquadOperationStatus.NoOp)
		{
			m_ReserveSelection.Clear();
			m_ReserveAnchor = default;
		}

		ApplyResult(result);
	}

	private bool TryAddCellToMission(MissionPrepUnitCellView _cell)
	{
		if (m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AddUnitsToMission(units));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryRemoveUnitToMissionFree(UnitId _unitId)
	{
		if (_unitId.IsEmpty || m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnits(new[] { _unitId }));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void BuildSquadCard(SquadDefinition _squad)
	{
		GameObject card = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepCard, m_CardList);
		if (card == null)
			card = CreateBackground("SquadCard_" + _squad.DisplayNumber, m_CardList, InventoryUiTheme.PanelBackground);
		card.name = "SquadCard_" + _squad.DisplayNumber;

		Image cardImage = card.GetComponent<Image>();
		if (cardImage == null)
			cardImage = card.AddComponent<Image>();
		cardImage.color = InventoryUiTheme.PanelBackground;

		VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
		if (layout == null)
			layout = card.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 3f;
		layout.padding = new RectOffset(4, 4, 4, 4);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		SetLayout(card, -1f, -1f, true, false);

		ContentSizeFitter fitter = card.GetComponent<ContentSizeFitter>();
		if (fitter == null)
			fitter = card.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		GameObject header = CreateBackground("Header", card.transform, InventoryUiTheme.CellBackground);
		SetLayout(header, -1f, 26f, true, false);
		HorizontalLayoutGroup headerLayout = header.AddComponent<HorizontalLayoutGroup>();
		headerLayout.spacing = 4f;
		headerLayout.padding = new RectOffset(4, 4, 2, 2);
		headerLayout.childControlWidth = true;
		headerLayout.childControlHeight = true;
		headerLayout.childForceExpandWidth = false;
		headerLayout.childForceExpandHeight = false;
		headerLayout.childAlignment = TextAnchor.MiddleLeft;

		SquadId squadId = _squad.Id;
		SquadContextMenuTrigger cardMenu = card.AddComponent<SquadContextMenuTrigger>();
		cardMenu.Configure(position => ShowSquadMenu(squadId, position));
		CreateButton(header.transform, _squad.DisplayNumber.ToString(), () => SelectSquad(squadId), 34f, 22f);

		TMP_Text title = CreateText(
			header.transform,
			string.IsNullOrWhiteSpace(_squad.DisplayName) ? "Отряд" : _squad.DisplayName,
			12f,
			TextAlignmentOptions.MidlineLeft,
			InventoryUiTheme.PrimaryText,
			true);
		title.fontStyle = FontStyles.Bold;

		CreateText(
			header.transform,
			_squad.UnitCount + "/" + m_System.Rules.MaxUnitsPerSquad,
			11f,
			TextAlignmentOptions.MidlineRight,
			InventoryUiTheme.SectionHeaderText,
			false,
			62f);

		BuildVehicleBadge(header.transform, _squad);
		CreateButton(header.transform, "×", () => HandleDisbandSquad(squadId), 22f, 22f);

		MissionPrepSquadBoardDropZone headerZone = header.AddComponent<MissionPrepSquadBoardDropZone>();
		headerZone.Configure(
			_cell => TryDropCellToSquad(_cell, squadId),
			_unitId => TryDropUnitToSquad(_unitId, squadId),
			null,
			_cell => PreviewCellToSquad(_cell, squadId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId)),
			_subgroupId => TryDropSubgroupToSquad(_subgroupId, squadId),
			_subgroupId => PreviewSubgroupToSquad(_subgroupId, squadId));

		SquadCardProjection projection = SquadLayoutProjector.Project(_squad, m_System.Rules);
		if (projection.Rows.Count == 0)
		{
			GameObject empty = CreateDropArea(
				"EmptyCardDrop",
				card.transform,
				"Перетащите бойца, чтобы создать подгруппу",
				38f);
			MissionPrepSquadBoardDropZone emptyZone = empty.AddComponent<MissionPrepSquadBoardDropZone>();
			emptyZone.Configure(
				_cell => TryDropCellToSquad(_cell, squadId),
				_unitId => TryDropUnitToSquad(_unitId, squadId),
				null,
				_cell => PreviewCellToSquad(_cell, squadId),
				_unitId => PreviewUnitRequest(
					_unitId,
					SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId)));
		}

		for (int i = 0; i < projection.Rows.Count; i++)
		{
			SquadRowProjection row = projection.Rows[i];
			RectTransform rowRect = CreateRow("Row_" + row.RowIndex, card.transform, -1f);
			rowRect.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;

			if (row.HasLabel)
			{
				CreateButton(
					rowRect,
					row.Label,
					() => SelectSquad(squadId),
					18f,
					22f);
			}

			for (int j = 0; j < row.Subgroups.Count; j++)
				BuildSubgroupBlock(rowRect, _squad, row.Subgroups[j]);
		}

		GameObject add = CreateDropArea(
			"NewSubgroupDrop",
			card.transform,
			"＋ подгруппа: перетащите бойца",
			22f);
		MissionPrepSquadBoardDropZone addZone = add.AddComponent<MissionPrepSquadBoardDropZone>();
		addZone.Configure(
			_cell => TryDropCellToNewSubgroup(_cell, squadId),
			_unitId => TryDropUnitToNewSubgroup(_unitId, squadId),
			null,
			_cell => PreviewCellToNewSubgroup(_cell, squadId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnitsToNewSubgroup(new[] { _unitId }, squadId)));

		m_CardById[_squad.Id] = card.transform as RectTransform;
	}

	private void BuildSubgroupBlock(Transform _parent, SquadDefinition _squad, SquadSubgroupProjection _subgroup)
	{
		GameObject block = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepSubgroup, _parent);
		if (block == null)
			block = CreateBackground("Subgroup_" + _subgroup.DisplayNumber, _parent, InventoryUiTheme.UnitCellNormal);
		block.name = "Subgroup_" + _subgroup.DisplayNumber;

		Image blockImage = block.GetComponent<Image>();
		if (blockImage == null)
			blockImage = block.AddComponent<Image>();
		blockImage.color = InventoryUiTheme.UnitCellNormal;

		SetLayout(block, c_SubgroupWidth, -1f, false, false);
		VerticalLayoutGroup layout = block.GetComponent<VerticalLayoutGroup>();
		if (layout == null)
			layout = block.AddComponent<VerticalLayoutGroup>();
		layout.spacing = 2f;
		layout.padding = new RectOffset(3, 3, 2, 2);
		layout.childControlWidth = true;
		layout.childControlHeight = false;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		ContentSizeFitter fitter = block.GetComponent<ContentSizeFitter>();
		if (fitter == null)
			fitter = block.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		SquadContextMenuTrigger subgroupMenu = block.AddComponent<SquadContextMenuTrigger>();
		subgroupMenu.Configure(position => ShowSubgroupMenu(squadId, subgroupId, position));
		SquadSubgroupDrag subgroupDrag = block.AddComponent<SquadSubgroupDrag>();
		subgroupDrag.Configure(squadId, subgroupId);
		MissionPrepSquadBoardDropZone blockZone = block.AddComponent<MissionPrepSquadBoardDropZone>();
		blockZone.Configure(
			_cell => TryDropCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => TryDropUnitToSubgroup(_unitId, squadId, subgroupId),
			null,
			_cell => PreviewCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId, subgroupId)));

		RectTransform header = CreateRow("SubgroupHeader", block.transform, 18f);
		header.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
		CreateButton(header, _subgroup.DisplayNumber.ToString(), () => SelectSubgroup(squadId, subgroupId), 22f, 18f);

		GameObject spacer = new GameObject("Spacer", typeof(RectTransform));
		spacer.transform.SetParent(header, false);
		SetLayout(spacer, -1f, 1f, true, false);

		CreateButton(header, "–", () => HandleClearSubgroup(squadId, subgroupId), 18f, 18f);

		Transform gridTransform = block.transform.Find("Grid");
		GameObject gridGo = gridTransform != null
			? gridTransform.gameObject
			: new GameObject("Grid", typeof(RectTransform));
		if (gridTransform == null)
			gridGo.transform.SetParent(block.transform, false);

		GridLayoutGroup grid = gridGo.GetComponent<GridLayoutGroup>();
		if (grid == null)
			grid = gridGo.AddComponent<GridLayoutGroup>();
		grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
		grid.constraintCount = Mathf.Max(1, _subgroup.GridColumns);
		grid.cellSize = new Vector2(c_UnitWidth, c_UnitHeight);
		grid.spacing = new Vector2(c_UnitSpacing, c_UnitSpacing);
		grid.padding = new RectOffset(0, 0, 0, 0);
		grid.childAlignment = TextAnchor.UpperCenter;

		int rows = Mathf.Max(1, _subgroup.GridRows);
		SetLayout(
			gridGo,
			-1f,
			rows * c_UnitHeight + Mathf.Max(0, rows - 1) * c_UnitSpacing,
			true,
			false);

		int slotCount = rows * grid.constraintCount;
		for (int slot = 0; slot < slotCount; slot++)
		{
			if (slot < _subgroup.UnitIds.Count)
				CreateUnitButton(gridGo.transform, _squad, _subgroup, _subgroup.UnitIds[slot]);
			else
				CreateEmptySlot(gridGo.transform, _squad, _subgroup);
		}
	}

	private void CreateUnitButton(
		Transform _parent,
		SquadDefinition _squad,
		SquadSubgroupProjection _subgroup,
		UnitId _unitId)
	{
		bool selected = m_EditorKind == EditorSelectionKind.Unit && m_EditorUnit == _unitId;
		GameObject buttonGo = SquadUiPrefabs.Instantiate(SquadUiPrefabs.MissionPrepUnit, _parent);
		if (buttonGo == null)
		{
			buttonGo = CreateBackground(
				"UnitButton",
				_parent,
				selected ? InventoryUiTheme.UnitCellSelected : InventoryUiTheme.CellBackground);
		}
		buttonGo.name = "UnitButton";

		Image buttonImage = buttonGo.GetComponent<Image>();
		if (buttonImage == null)
			buttonImage = buttonGo.AddComponent<Image>();
		buttonImage.color = selected
			? InventoryUiTheme.UnitCellSelected
			: InventoryUiTheme.CellBackground;

		Button button = buttonGo.GetComponent<Button>();
		if (button == null)
			button = buttonGo.AddComponent<Button>();
		button.targetGraphic = buttonImage;
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		TMP_Text label = buttonGo.GetComponentInChildren<TMP_Text>(true);
		if (label == null)
		{
			CreateTextStretch(
				buttonGo.transform,
				ResolveUnitShortName(_unitId),
				10f,
				TextAlignmentOptions.Midline,
				InventoryUiTheme.PrimaryText);
		}
		else
		{
			label.text = ResolveUnitShortName(_unitId);
			label.fontSize = 10f;
		}

		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		UnitId unitId = _unitId;

		button.onClick.AddListener(() =>
		{
			SquadBoardUnitDrag drag = buttonGo.GetComponent<SquadBoardUnitDrag>();
			if (drag != null && drag.ConsumeSuppressedClick())
				return;

			bool doubleClick = unitId == m_LastClickedUnit
			                   && Time.unscaledTime - m_LastClickTime <= 0.3f;
			m_LastClickedUnit = unitId;
			m_LastClickTime = doubleClick ? -1f : Time.unscaledTime;
			HandleUnitClicked(unitId, squadId, subgroupId, doubleClick);
		});

		SquadBoardUnitDrag unitDrag = buttonGo.AddComponent<SquadBoardUnitDrag>();
		unitDrag.Configure(this, unitId);

		SquadContextMenuTrigger unitMenu = buttonGo.AddComponent<SquadContextMenuTrigger>();
		unitMenu.Configure(position => ShowUnitMenu(unitId, squadId, subgroupId, position));
	}

	private void CreateEmptySlot(Transform _parent, SquadDefinition _squad, SquadSubgroupProjection _subgroup)
	{
		GameObject slot = CreateBackground("EmptySlot", _parent, new Color(1f, 1f, 1f, 0.04f));
		SquadId squadId = _squad.Id;
		SubgroupId subgroupId = _subgroup.Id;
		MissionPrepSquadBoardDropZone zone = slot.AddComponent<MissionPrepSquadBoardDropZone>();
		zone.Configure(
			_cell => TryDropCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => TryDropUnitToSubgroup(_unitId, squadId, subgroupId),
			null,
			_cell => PreviewCellToSubgroup(_cell, squadId, subgroupId),
			_unitId => PreviewUnitRequest(
				_unitId,
				SquadOperationRequest.MoveUnits(new[] { _unitId }, squadId, subgroupId)));
	}

	private void HandleUnitClicked(
		UnitId _unitId,
		SquadId _squadId,
		SubgroupId _subgroupId,
		bool _openEquipment)
	{
		m_EditorKind = EditorSelectionKind.Unit;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = _subgroupId;
		m_EditorUnit = _unitId;
		RefreshInspector();

		if (_openEquipment
		    && UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot)
		    && unitRoot != null)
		{
			m_InspectorSuppressed = true;
			SetInspectorPanelVisible(false);
			m_Screen?.SelectUnitForEditing(unitRoot);
		}
		else
		{
			m_InspectorSuppressed = false;
		}
	}

	private void ShowUnitMenu(
		UnitId _unitId,
		SquadId _squadId,
		SubgroupId _subgroupId,
		Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		SquadOperationRequest remove = SquadOperationRequest.RemoveUnits(new[] { _unitId });
		SquadOperationRequest removeFromMission =
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId });
		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(4)
		{
			BuildMenuAction("Убрать в свободные", remove, () => ExecuteMenuRequest(remove)),
			BuildMenuAction("В резерв", removeFromMission, () => ExecuteMenuRequest(removeFromMission)),
			BuildMenuAction("Расформировать отряд", disband, () => ExecuteMenuRequest(disband)),
			BuildEquipmentItem(_unitId)
		};

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private void ShowFreeUnitMenu(UnitId _unitId, Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		SquadOperationRequest removeFromMission =
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId });
		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(2)
		{
			BuildMenuAction("В резерв", removeFromMission, () => ExecuteMenuRequest(removeFromMission)),
			BuildEquipmentItem(_unitId)
		};

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private void ShowSubgroupMenu(
		SquadId _squadId,
		SubgroupId _subgroupId,
		Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null || subgroup.UnitCount == 0)
			return;

		List<UnitId> units = new List<UnitId>(subgroup.UnitIds);
		SquadOperationRequest remove = SquadOperationRequest.RemoveUnits(units);
		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(4)
		{
			BuildMenuAction(
				"Убрать подгруппу в свободные",
				remove,
				() => ExecuteMenuRequest(remove))
		};

		int index = -1;
		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			if (squad.Subgroups[i].Id == _subgroupId)
			{
				index = i;
				break;
			}
		}

		if (index > 0)
		{
			SquadOperationRequest raise =
				SquadOperationRequest.ReorderSubgroup(_squadId, _subgroupId, index - 1);
			items.Add(BuildMenuAction(
				"Поднять подгруппу",
				raise,
				() => ExecuteMenuRequest(raise)));
		}

		if (index >= 0 && index < squad.Subgroups.Count - 1)
		{
			SquadOperationRequest lower =
				SquadOperationRequest.ReorderSubgroup(_squadId, _subgroupId, index + 1);
			items.Add(BuildMenuAction(
				"Опустить подгруппу",
				lower,
				() => ExecuteMenuRequest(lower)));
		}

		items.Add(BuildMenuAction(
			"Расформировать отряд",
			disband,
			() => ExecuteMenuRequest(disband)));

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private void ShowSquadMenu(SquadId _squadId, Vector2 _screenPosition)
	{
		if (m_System == null)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		if (squad == null)
			return;

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(6);
		SquadOperationRequest numberUp = SquadOperationRequest.SetIdentity(
			_squadId,
			squad.DisplayNumber + 1,
			squad.DisplayName);
		items.Add(BuildMenuAction(
			"Номер +1",
			numberUp,
			() => ExecuteMenuRequest(numberUp)));

		if (squad.DisplayNumber > 1)
		{
			SquadOperationRequest numberDown = SquadOperationRequest.SetIdentity(
				_squadId,
				squad.DisplayNumber - 1,
				squad.DisplayName);
			items.Add(BuildMenuAction(
				"Номер −1",
				numberDown,
				() => ExecuteMenuRequest(numberDown)));
		}

		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);
		items.Add(BuildMenuAction(
			"Расформировать в свободные",
			disband,
			() => ExecuteMenuRequest(disband)));

		List<UnitId> units = CollectSquadUnits(squad);
		if (units.Count > 0)
		{
			SquadOperationRequest removeFromMission =
				SquadOperationRequest.RemoveUnitsFromMission(units);
			items.Add(BuildMenuAction(
				"Исключить отряд из миссии",
				removeFromMission,
				() => ExecuteMenuRequest(removeFromMission)));
		}

		if (squad.AssignedVehicle.HasValue)
		{
			SquadOperationRequest unassign = SquadOperationRequest.UnassignVehicle(_squadId);
			items.Add(BuildMenuAction(
				"Открепить машину",
				unassign,
				() => ExecuteMenuRequest(unassign)));
		}

		SquadContextMenuController.Show(_screenPosition, items);
	}

	private SquadContextMenuItem BuildMenuAction(
		string _label,
		SquadOperationRequest _request,
		Action _action)
	{
		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		return new SquadContextMenuItem
		{
			Label = _label,
			Enabled = preview.CanApply,
			Reason = preview.CanApply ? null : SquadValidationText.First(preview.Validation),
			Action = _action
		};
	}

	private SquadContextMenuItem BuildEquipmentItem(UnitId _unitId)
	{
		return new SquadContextMenuItem
		{
			Label = "Открыть снаряжение",
			Enabled = m_Screen != null,
			Reason = m_Screen != null ? null : "недоступно",
			Action = () => OpenUnitEquipment(_unitId)
		};
	}

	private void OpenUnitEquipment(UnitId _unitId)
	{
		if (m_Screen == null
		    || !UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot)
		    || unitRoot == null)
		{
			return;
		}

		m_InspectorSuppressed = true;
		m_Screen.SelectUnitForEditing(unitRoot);
	}

	private void ExecuteMenuRequest(SquadOperationRequest _request)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(_request);
		ApplyResult(result);
	}

	private static List<UnitId> CollectSquadUnits(SquadDefinition _squad)
	{
		List<UnitId> units = new List<UnitId>(_squad.UnitCount);
		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
				units.Add(subgroup.UnitIds[j]);
		}

		return units;
	}

	private void SelectSquad(SquadId _squadId)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.Squad;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = default;
		m_EditorUnit = default;
		RefreshInspector();
	}

	private void SelectSubgroup(SquadId _squadId, SubgroupId _subgroupId)
	{
		m_InspectorSuppressed = false;
		m_EditorKind = EditorSelectionKind.Subgroup;
		m_EditorSquad = _squadId;
		m_EditorSubgroup = _subgroupId;
		m_EditorUnit = default;
		RefreshInspector();
	}

	private bool TryDropCellToSquad(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell != null && _cell.BoundVehicle != null)
			return TryDropCellToSquadVehicle(_cell, _squadId);

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0 || m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(units, _squadId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToSubgroup(MissionPrepUnitCellView _cell, SquadId _squadId, SubgroupId _subgroupId)
	{
		if (_cell == null || _cell.BoundVehicle != null || m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(units, _squadId, _subgroupId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToNewSubgroup(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell == null || _cell.BoundVehicle != null || m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			units.Count == 1
				? SquadOperationRequest.MoveUnitsToNewSubgroup(units, _squadId)
				: SquadOperationRequest.MoveUnits(units, _squadId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropCellToReserve(MissionPrepUnitCellView _cell)
	{
		if (m_System == null)
			return false;

		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(units));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void BuildVehicleBadge(Transform _parent, SquadDefinition _squad)
	{
		if (_squad.AssignedVehicle.HasValue)
		{
			VehicleId vehicleId = _squad.AssignedVehicle.Value;
			GameObject badge = CreateBackground("VehicleBadge", _parent, InventoryUiTheme.UnitCellAssigned);
			SetLayout(badge, 54f, 22f, false, false);
			CreateTextStretch(
				badge.transform,
				ResolveVehicleShortName(vehicleId),
				10f,
				TextAlignmentOptions.Midline,
				InventoryUiTheme.PrimaryText);

			CreateButton(
				_parent,
				"×",
				() => HandleUnassignVehicle(_squad.Id),
				16f,
				22f);
			return;
		}

		GameObject drop = CreateDropArea("VehicleDrop", _parent, "машина", 22f);
		LayoutElement layout = drop.GetComponent<LayoutElement>();
		if (layout != null)
		{
			layout.preferredWidth = 58f;
			layout.minWidth = 58f;
			layout.flexibleWidth = 0f;
		}

		MissionPrepSquadBoardDropZone zone = drop.AddComponent<MissionPrepSquadBoardDropZone>();
		zone.Configure(
			_cell => TryDropCellToSquadVehicle(_cell, _squad.Id),
			null,
			null,
			_cell => PreviewCellVehicle(_cell, _squad.Id));
	}

	private bool TryDropCellToSquadVehicle(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (_cell == null || _cell.BoundVehicle == null || m_System == null)
			return false;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
		if (vehicleId.IsEmpty)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.AssignVehicle(_squadId, vehicleId));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void HandleUnassignVehicle(SquadId _squadId)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.UnassignVehicle(_squadId));

		ApplyResult(result);
	}

	private void HandleDeploymentClicked()
	{
		if (m_System == null || m_EditorKind != EditorSelectionKind.Squad)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
		if (squad == null)
			return;

		DeploymentMode next = NextDeploymentMode(squad.Deployment);
		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.SetDeployment(squad.Id, next));

		ApplyResult(result);
	}

	private static DeploymentMode NextDeploymentMode(DeploymentMode _mode)
	{
		switch (_mode)
		{
			case DeploymentMode.MissionDefault:
				return DeploymentMode.NearVehicle;

			case DeploymentMode.NearVehicle:
				return DeploymentMode.Embarked;

			case DeploymentMode.Embarked:
				return DeploymentMode.DeploymentPoint;

			default:
				return DeploymentMode.MissionDefault;
		}
	}

	private static string ResolveDeploymentLabel(DeploymentMode _mode)
	{
		switch (_mode)
		{
			case DeploymentMode.NearVehicle:
				return "Старт: у машины";

			case DeploymentMode.Embarked:
				return "Старт: в машине";

			case DeploymentMode.DeploymentPoint:
				return "Старт: точка";

			default:
				return "Старт: по миссии";
		}
	}

	private string ResolveVehicleShortName(VehicleId _vehicleId)
	{
		if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
			return "машина";

		string name = VehicleCellDisplayBinder.ResolveVehicleName(vehicle);
		if (string.IsNullOrWhiteSpace(name))
			name = vehicle.name;
		if (string.IsNullOrWhiteSpace(name))
			return "машина";

		return name.Length > 7 ? name.Substring(0, 7) : name;
	}

	private bool PreviewUnitRequest(UnitId _unitId, SquadOperationRequest _request)
	{
		if (m_System == null || _unitId.IsEmpty)
			return false;

		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		ShowPreviewHint(_request, preview);
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private bool PreviewCellToReserve(MissionPrepUnitCellView _cell)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		return units.Count > 0
		       && PreviewRequest(units, SquadOperationRequest.RemoveUnitsFromMission(units));
	}

	private bool PreviewCellToMission(MissionPrepUnitCellView _cell)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		return units.Count > 0
		       && PreviewRequest(units, SquadOperationRequest.AddUnitsToMission(units));
	}
	private bool PreviewCellRequest(MissionPrepUnitCellView _cell, SquadOperationRequest _request)
	{
		UnitId unitId = ResolveCellUnitId(_cell);
		return !unitId.IsEmpty && PreviewUnitRequest(unitId, _request);
	}

	private bool PreviewCellToSquad(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		return units.Count > 0
		       && PreviewRequest(units, SquadOperationRequest.MoveUnits(units, _squadId));
	}

	private bool PreviewCellToSubgroup(MissionPrepUnitCellView _cell, SquadId _squadId, SubgroupId _subgroupId)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		return units.Count > 0
		       && PreviewRequest(
			       units,
			       SquadOperationRequest.MoveUnits(units, _squadId, _subgroupId));
	}

	private bool PreviewCellToNewSubgroup(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		List<UnitId> units = new List<UnitId>(24);
		ResolveCellUnits(_cell, units);
		if (units.Count == 0)
			return false;

		return PreviewRequest(
			units,
			units.Count == 1
				? SquadOperationRequest.MoveUnitsToNewSubgroup(units, _squadId)
				: SquadOperationRequest.MoveUnits(units, _squadId));
	}

	private bool PreviewRequest(IReadOnlyList<UnitId> _units, SquadOperationRequest _request)
	{
		if (m_System == null || _units == null || _units.Count == 0)
			return false;

		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		ShowPreviewHint(_request, preview);
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private bool PreviewCellVehicle(MissionPrepUnitCellView _cell, SquadId _squadId)
	{
		if (m_System == null || _cell == null || _cell.BoundVehicle == null)
			return false;

		VehicleId vehicleId = VehiclePersistentId.EnsureFor(_cell.BoundVehicle.gameObject);
		if (vehicleId.IsEmpty)
			return false;

		SquadOperationRequest request = SquadOperationRequest.AssignVehicle(_squadId, vehicleId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private void ShowPreviewHint(
		SquadOperationRequest _request,
		SquadOperationPreview _preview)
	{
		if (m_System == null)
			return;

		SquadDragHintController.ShowAtMouse(
			SquadDragHintController.DescribeRequest(
				m_System.Repository,
				m_System.Rules,
				_request,
				_preview));
	}

	private bool TryDropUnitToSquad(UnitId _unitId, SquadId _squadId)
	{
		return ExecuteUnitMove(_unitId, SquadOperationRequest.MoveUnits(new[] { _unitId }, _squadId));
	}

	private bool TryDropUnitToSubgroup(UnitId _unitId, SquadId _squadId, SubgroupId _subgroupId)
	{
		return ExecuteUnitMove(
			_unitId,
			SquadOperationRequest.MoveUnits(new[] { _unitId }, _squadId, _subgroupId));
	}

	private bool TryDropUnitToNewSubgroup(UnitId _unitId, SquadId _squadId)
	{
		return ExecuteUnitMove(
			_unitId,
			SquadOperationRequest.MoveUnitsToNewSubgroup(new[] { _unitId }, _squadId));
	}

	private bool TryDropSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId));
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool PreviewSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null)
			return false;

		SquadOperationRequest request =
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		ShowPreviewHint(request, preview);
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private bool HandleDropUnitToReserve(UnitId _unitId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId }));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool ExecuteUnitMove(UnitId _unitId, SquadOperationRequest _request)
	{
		if (m_System == null || _unitId.IsEmpty)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(_request);
		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private void HandleDisbandSquad(SquadId _squadId)
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.DisbandSquad(_squadId));

		if (m_EditorKind == EditorSelectionKind.Squad && m_EditorSquad == _squadId)
			ClearEditorSelection();

		ApplyResult(result);
	}

	private void HandleClearSubgroup(SquadId _squadId, SubgroupId _subgroupId)
	{
		if (m_System == null)
			return;

		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(_subgroupId) : null;
		if (subgroup == null || subgroup.UnitCount == 0)
			return;

		List<UnitId> units = new List<UnitId>(subgroup.UnitIds);
		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnits(units));

		if (result.IsSuccess && m_EditorKind == EditorSelectionKind.Subgroup && m_EditorSubgroup == _subgroupId)
			SelectSquad(_squadId);

		ApplyResult(result);
	}

	private void HandleActionClicked()
	{
		switch (m_EditorKind)
		{
			case EditorSelectionKind.Squad:
				HandleDisbandSquad(m_EditorSquad);
				break;

			case EditorSelectionKind.Subgroup:
				HandleClearSubgroup(m_EditorSquad, m_EditorSubgroup);
				break;

			case EditorSelectionKind.Unit:
				if (!m_EditorUnit.IsEmpty && HandleRemoveUnitFromSquad(m_EditorUnit))
					SelectSquad(m_EditorSquad);
				break;

			case EditorSelectionKind.FreeUnit:
				if (!m_EditorUnit.IsEmpty && HandleDropUnitToReserve(m_EditorUnit))
					ClearEditorSelection();
				break;
		}
	}

	private bool HandleRemoveUnitFromSquad(UnitId _unitId)
	{
		if (m_System == null)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.RemoveUnits(new[] { _unitId }));

		ApplyResult(result);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	public void SaveMissionToDefaultPath()
	{
		if (m_System == null)
			return;

		if (m_System.SaveMission(SquadSystem.DefaultMissionPath, out string error))
		{
			m_LastMessage = "Миссия сохранена";
			m_LastMessageIsError = false;
		}
		else
		{
			m_LastMessage = error;
			m_LastMessageIsError = true;
		}

		RefreshStatus();
	}

	public void LoadMissionFromDefaultPath()
	{
		if (m_System == null)
			return;

		if (m_System.LoadMission(SquadSystem.DefaultMissionPath, out string error))
		{
			m_ReserveSelection.Clear();
			m_ReserveAnchor = default;
			ValidateEditorSelection();
			m_LastMessage = "Миссия загружена";
			m_LastMessageIsError = false;
			RefreshBoard();
		}
		else
		{
			m_LastMessage = error;
			m_LastMessageIsError = true;
			RefreshStatus();
		}
	}

	private void HandleStartMission()
	{
		if (m_System == null)
			return;

		if (m_System.MissionRoster.UnitCount == 0)
		{
			m_LastMessage = "В миссии нет бойцов";
			m_LastMessageIsError = true;
			RefreshStatus();
			return;
		}

		m_System.SetMissionEditorOpen(false);
		MissionPrepScreenBindings.Instance?.SetMissionPrepWindowOpen(false);
	}

	private void HandleUndo()
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Undo();
		if (result.IsSuccess)
			ValidateEditorSelection();

		ApplyResult(result);
	}

	private void HandleRedo()
	{
		if (m_System == null)
			return;

		SquadOperationResult result = m_System.Commands.Redo();
		if (result.IsSuccess)
			ValidateEditorSelection();

		ApplyResult(result);
	}

	private void HandleSquadChanged(SquadChangedEvent _event)
	{
		m_LastMessage = null;
		SyncCards(_event.AffectedSquads);
	}

	private void HandleUnitAvailabilityChanged(UnitId _unitId, bool _available)
	{
		RefreshInspector();
		RefreshStatus();
	}

	private void ApplyResult(SquadOperationResult _result)
	{
		if (_result == null)
			return;

		if (_result.IsSuccess)
		{
			m_ReserveSelection.Clear();
			m_ReserveAnchor = default;
		}

		if (_result.Status == SquadOperationStatus.Rejected || _result.Validation.HasErrors)
		{
			m_LastMessage = SquadValidationText.First(_result.Validation, SquadValidationSeverity.Error);
			m_LastMessageIsError = true;
		}
		else if (_result.Status == SquadOperationStatus.NoOp)
		{
			m_LastMessage = "Без изменений";
			m_LastMessageIsError = false;
		}
		else if (_result.Validation.HasWarnings)
		{
			m_LastMessage = SquadValidationText.First(_result.Validation, SquadValidationSeverity.Warning);
			m_LastMessageIsError = false;
		}
		else
		{
			m_LastMessage = "Готово";
			m_LastMessageIsError = false;
		}

		RefreshBoardAuxiliary();
	}

	private void RefreshStatus()
	{
		if (m_StatusText == null)
			return;

		string message = m_LastMessage;
		bool isError = m_LastMessageIsError;

		if (string.IsNullOrEmpty(message) && m_System != null)
		{
			SquadValidationResult validation = m_System.Validation.Validate(m_System.Repository);
			for (int i = 0; i < validation.Issues.Count; i++)
			{
				SquadValidationIssue issue = validation.Issues[i];
				if (issue.Severity == SquadValidationSeverity.Error)
				{
					message = SquadValidationText.Describe(issue);
					isError = true;
					break;
				}

				if (string.IsNullOrEmpty(message))
					message = SquadValidationText.Describe(issue);
			}
		}

		m_StatusText.text = message ?? string.Empty;
		m_StatusText.color = isError
			? new Color(1f, 0.47f, 0.4f, 1f)
			: InventoryUiTheme.SectionHeaderText;
	}

	private void RefreshInspector()
	{
		if (m_InspectorText == null)
			return;

		ValidateEditorSelection();

		if (m_InspectorPanel != null)
			m_InspectorPanel.SetActive(m_EditorKind != EditorSelectionKind.None && !m_InspectorSuppressed);

		if (m_DeploymentButton != null)
			m_DeploymentButton.gameObject.SetActive(false);

		switch (m_EditorKind)
		{
			case EditorSelectionKind.None:
				m_InspectorText.text = "Выберите отряд, подгруппу или бойца";
				if (m_ActionButton != null)
					m_ActionButton.gameObject.SetActive(false);
				break;

			case EditorSelectionKind.Squad:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				m_InspectorText.text = squad != null
					? $"Отряд {squad.DisplayNumber}: {squad.UnitCount} бойцов, {squad.SubgroupCount} подгрупп"
					: string.Empty;
				SetActionButton("Расформировать", true);
				SetDeploymentButton(squad);
				break;
			}

			case EditorSelectionKind.Subgroup:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(m_EditorSubgroup) : null;
				if (squad != null && subgroup != null)
				{
					int index = squad.IndexOfSubgroup(m_EditorSubgroup) + 1;
					m_InspectorText.text =
						$"Отряд {squad.DisplayNumber} · подгруппа {index}: {subgroup.UnitCount} бойцов";
					SetActionButton("В свободные", true);
				}
				else
				{
					m_InspectorText.text = string.Empty;
					SetActionButton(string.Empty, false);
				}

				break;
			}

			case EditorSelectionKind.Unit:
			{
				SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
				SubgroupDefinition subgroup = squad != null ? squad.FindSubgroup(m_EditorSubgroup) : null;
				if (squad != null && subgroup != null && subgroup.Contains(m_EditorUnit))
				{
					m_InspectorText.text =
						$"Отряд {squad.DisplayNumber} · {ResolveUnitName(m_EditorUnit)}";
					SetActionButton("В свободные", true);
				}
				else
				{
					m_InspectorText.text = string.Empty;
					SetActionButton(string.Empty, false);
				}

				break;
			}

			case EditorSelectionKind.FreeUnit:
			{
				if (m_System.MissionRoster.ContainsUnit(m_EditorUnit))
				{
					m_InspectorText.text =
						$"Свободный на миссии · {ResolveUnitName(m_EditorUnit)}";
					SetActionButton("Исключить из миссии", true);
				}
				else
				{
					m_InspectorText.text = string.Empty;
					SetActionButton(string.Empty, false);
				}

				break;
			}
		}
	}

	private void SetDeploymentButton(SquadDefinition _squad)
	{
		if (m_DeploymentButton == null || _squad == null)
			return;

		m_DeploymentButton.gameObject.SetActive(true);
		TMP_Text label = m_DeploymentButton.GetComponentInChildren<TMP_Text>(true);
		if (label != null)
			label.text = ResolveDeploymentLabel(_squad.Deployment);
	}

	private void SetActionButton(string _label, bool _visible)
	{
		if (m_ActionButton == null)
			return;

		m_ActionButton.gameObject.SetActive(_visible);
		if (!_visible)
			return;

		TMP_Text label = m_ActionButton.GetComponentInChildren<TMP_Text>(true);
		if (label != null)
			label.text = _label;
	}

	private void ValidateEditorSelection()
	{
		if (m_System == null)
			return;

		if (m_EditorKind == EditorSelectionKind.None)
			return;

		if (m_EditorKind == EditorSelectionKind.FreeUnit)
		{
			if (!m_System.MissionRoster.ContainsUnit(m_EditorUnit)
			    || m_System.Repository.TryGetMembership(m_EditorUnit, out _))
			{
				ClearEditorSelection();
			}

			return;
		}

		SquadDefinition squad = m_System.Repository.GetSquad(m_EditorSquad);
		if (squad == null)
		{
			ClearEditorSelection();
			return;
		}

		if (m_EditorKind == EditorSelectionKind.Squad)
			return;

		SubgroupDefinition subgroup = squad.FindSubgroup(m_EditorSubgroup);
		if (subgroup == null)
		{
			SelectSquad(m_EditorSquad);
			return;
		}

		if (m_EditorKind == EditorSelectionKind.Unit && !subgroup.Contains(m_EditorUnit))
			SelectSubgroup(m_EditorSquad, m_EditorSubgroup);
	}

	private void HandleEquipmentOpened()
	{
		m_InspectorSuppressed = true;
		SetInspectorPanelVisible(false);
	}

	private void SetInspectorPanelVisible(bool _visible)
	{
		if (m_InspectorPanel != null)
			m_InspectorPanel.SetActive(_visible);
	}
	private void ClearEditorSelection()
	{
		m_EditorKind = EditorSelectionKind.None;
		m_EditorSquad = default;
		m_EditorSubgroup = default;
		m_EditorUnit = default;
	}

	private void SyncReserveCells()
	{
		if (m_Spawner == null || m_System == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(cell.BoundUnitRoot);
			bool inMission = m_System.MissionRoster.ContainsUnit(unitId);
			bool assigned = m_Spawner.VehicleAssignments.TryGetUnitAssignment(
				cell.BoundUnitRoot,
				out _,
				out _);
			bool dead = IsUnitDead(cell.BoundUnitRoot);

			bool matchesFilter = MatchesReserveFilter(cell);
			MissionPrepSquadReserveState state = cell.GetComponent<MissionPrepSquadReserveState>();
			if (state == null)
				state = cell.gameObject.AddComponent<MissionPrepSquadReserveState>();
			state.Hidden = inMission || dead || !matchesFilter;

			bool shouldShow = !inMission && !assigned && !dead && matchesFilter;
			if (cell.gameObject.activeSelf != shouldShow)
				cell.gameObject.SetActive(shouldShow);
		}

		ApplyVehicleReserveFilter();
		ApplyReserveSort();

		if (m_BaseContent != null)
			LayoutRebuilder.ForceRebuildLayoutImmediate(m_BaseContent);
	}

	private bool MatchesReserveFilter(MissionPrepUnitCellView _cell)
	{
		if (_cell == null)
			return false;

		if (_cell.IsVehicleCell && !m_ShowVehiclesInReserve)
			return false;
		if (!_cell.IsVehicleCell && !m_ShowUnitsInReserve)
			return false;

		string search = m_ReserveSearch != null ? m_ReserveSearch.text : null;
		if (string.IsNullOrWhiteSpace(search))
			return true;

		string name = _cell.UnitNameText != null ? _cell.UnitNameText.text : string.Empty;
		if (string.IsNullOrWhiteSpace(name))
			name = _cell.name;

		return name.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private void ApplyVehicleReserveFilter()
	{
		if (m_Spawner == null)
			return;

		IReadOnlyList<MissionPrepUnitCellView> vehicles = m_Spawner.VehicleCells;
		for (int i = 0; i < vehicles.Count; i++)
		{
			MissionPrepUnitCellView cell = vehicles[i];
			if (cell == null)
				continue;

			bool inMission = false;
			if (cell.BoundVehicle != null && m_System != null)
			{
				VehicleId vehicleId = VehiclePersistentId.EnsureFor(cell.BoundVehicle.gameObject);
				inMission = m_System.MissionRoster.ContainsVehicle(vehicleId);
			}

			bool show = !inMission && MatchesReserveFilter(cell);
			MissionPrepVehicleRosterBlock block = cell.GetComponent<MissionPrepVehicleRosterBlock>();
			if (block == null)
				block = cell.GetComponentInParent<MissionPrepVehicleRosterBlock>();

			GameObject target = block != null ? block.gameObject : cell.gameObject;
			if (target.activeSelf != show)
				target.SetActive(show);
		}
	}

	private void ApplyReserveSort()
	{
		if (m_BaseContent == null || m_ReserveSortMode == 0)
			return;

		List<Transform> cells = new List<Transform>(24);
		List<int> indices = new List<int>(24);

		for (int i = 0; i < m_BaseContent.childCount; i++)
		{
			Transform child = m_BaseContent.GetChild(i);
			if (child == null)
				continue;

			MissionPrepUnitCellView cell = child.GetComponent<MissionPrepUnitCellView>();
			if (cell == null || cell.IsVehicleCell || cell.IsInsideSeatSlot)
				continue;

			cells.Add(child);
			indices.Add(i);
		}

		cells.Sort((_a, _b) =>
		{
			MissionPrepUnitCellView a = _a.GetComponent<MissionPrepUnitCellView>();
			MissionPrepUnitCellView b = _b.GetComponent<MissionPrepUnitCellView>();
			string aName = a != null && a.UnitNameText != null ? a.UnitNameText.text : string.Empty;
			string bName = b != null && b.UnitNameText != null ? b.UnitNameText.text : string.Empty;
			return string.Compare(aName, bName, StringComparison.OrdinalIgnoreCase);
		});

		for (int i = 0; i < cells.Count; i++)
			cells[i].SetSiblingIndex(indices[i]);
	}

	private void ToggleUnitsFilter()
	{
		m_ShowUnitsInReserve = !m_ShowUnitsInReserve;
		RefreshReserveFilterButtons();
		SyncReserveCells();
	}

	private void ToggleVehiclesFilter()
	{
		m_ShowVehiclesInReserve = !m_ShowVehiclesInReserve;
		RefreshReserveFilterButtons();
		SyncReserveCells();
	}

	private void ToggleReserveSort()
	{
		m_ReserveSortMode = m_ReserveSortMode == 0 ? 1 : 0;
		RefreshReserveFilterButtons();
		SyncReserveCells();
	}

	private void ResetReserveFilters()
	{
		if (m_ReserveSearch != null)
			m_ReserveSearch.SetTextWithoutNotify(string.Empty);

		m_ShowUnitsInReserve = true;
		m_ShowVehiclesInReserve = true;
		m_ReserveSortMode = 0;
		RefreshReserveFilterButtons();
		SyncReserveCells();
	}

	private void RefreshReserveFilterButtons()
	{
		ApplyFilterButtonState(m_UnitsFilterButton, m_ShowUnitsInReserve);
		ApplyFilterButtonState(m_VehiclesFilterButton, m_ShowVehiclesInReserve);
		ApplyFilterButtonState(m_SortFilterButton, m_ReserveSortMode != 0);

		if (m_SortFilterButton != null)
		{
			TMP_Text label = m_SortFilterButton.GetComponentInChildren<TMP_Text>(true);
			if (label != null)
				label.text = m_ReserveSortMode == 0 ? "Имя" : "Имя ↓";
		}
	}

	private static void ApplyFilterButtonState(Button _button, bool _active)
	{
		if (_button == null)
			return;

		Image image = _button.GetComponent<Image>();
		if (image != null)
			image.color = _active ? InventoryUiTheme.UnitCellSelected : InventoryUiTheme.CellBackground;
	}

	private static bool IsUnitDead(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return false;

		UnitHealth health = _unitRoot.GetComponentInChildren<UnitHealth>(true);
		return health != null && health.IsDead;
	}

	private static void ResolveCellUnits(MissionPrepUnitCellView _cell, List<UnitId> _buffer)
	{
		if (_buffer == null)
			return;

		_buffer.Clear();
		UnitId cellUnitId = ResolveCellUnitId(_cell);
		if (cellUnitId.IsEmpty)
			return;

		IMissionPrepUnitDragPayload payload = _cell != null
			? _cell.GetComponent<IMissionPrepUnitDragPayload>()
			: null;

		if (payload != null)
		{
			payload.CopyUnits(cellUnitId, _buffer);
			return;
		}

		_buffer.Add(cellUnitId);
	}
	private static UnitId ResolveCellUnitId(MissionPrepUnitCellView _cell)
	{
		if (_cell == null || _cell.BoundUnitRoot == null)
			return UnitId.Empty;

		return UnitPersistentId.EnsureFor(_cell.BoundUnitRoot);
	}

	private string ResolveUnitName(UnitId _unitId)
	{
		MissionPrepUnitCellView cell = FindCell(_unitId);
		if (cell != null && cell.UnitNameText != null && !string.IsNullOrWhiteSpace(cell.UnitNameText.text))
			return cell.UnitNameText.text;

		if (UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) && unitRoot != null)
		{
			UnitRosterDisplayState state = unitRoot.GetComponent<UnitRosterDisplayState>();
			if (state == null)
				state = unitRoot.GetComponentInChildren<UnitRosterDisplayState>(true);
			if (state != null && !string.IsNullOrWhiteSpace(state.DisplayName))
				return state.DisplayName;
		}

		return "Боец";
	}

	private string ResolveUnitShortName(UnitId _unitId)
	{
		string name = ResolveUnitName(_unitId);
		if (name.Length <= 9)
			return name;

		return name.Substring(0, 9);
	}

	private MissionPrepUnitCellView FindCell(UnitId _unitId)
	{
		if (m_Spawner == null)
			return null;

		IReadOnlyList<MissionPrepUnitCellView> cells = m_Spawner.UnitCells;
		for (int i = 0; i < cells.Count; i++)
		{
			MissionPrepUnitCellView cell = cells[i];
			if (cell == null || cell.IsInsideSeatSlot || cell.BoundUnitRoot == null)
				continue;

			if (UnitPersistentId.EnsureFor(cell.BoundUnitRoot) == _unitId)
				return cell;
		}

		return null;
	}

	private static string DescribeFirstIssue(SquadValidationResult _validation, SquadValidationSeverity _severity)
	{
		for (int i = 0; i < _validation.Issues.Count; i++)
		{
			if (_validation.Issues[i].Severity == _severity)
				return DescribeIssue(_validation.Issues[i]);
		}

		return "Операция отклонена";
	}

	private static string DescribeIssue(SquadValidationIssue _issue)
	{
		switch (_issue.Code)
		{
			case SquadValidationCode.EmptyDraft:
				return "Пустой черновик отряда";

			case SquadValidationCode.EmptySubgroup:
				return "Пустая подгруппа";

			case SquadValidationCode.DuplicateDisplayNumber:
				return "Номер отряда уже занят";

			case SquadValidationCode.SubgroupUnitCapacityExceeded:
				return $"В подгруппе будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SubgroupLimitExceeded:
				return $"Лимит подгрупп/бойцов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadUnitLimitExceeded:
				return $"В отряде будет {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.SquadLimitExceeded:
				return $"Лимит отрядов: {_issue.ActualValue} из {_issue.LimitValue}";

			case SquadValidationCode.UnitInMultiplePlaces:
				return "Боец уже находится в другом отряде";

			case SquadValidationCode.VehicleAssignedToMultipleSquads:
				return "Машина уже закреплена за другим отрядом";

			case SquadValidationCode.DeploymentRequiresVehicle:
				return "Для этого развёртывания нужна машина";

			case SquadValidationCode.MissingDeploymentPoint:
				return "Не назначена точка развёртывания";

			case SquadValidationCode.NotEnoughVehicleSeats:
				return $"Мест {_issue.LimitValue}, бойцов {_issue.ActualValue}";

			case SquadValidationCode.EmbarkedCapacityExceeded:
				return $"В машине {_issue.LimitValue} мест на {_issue.ActualValue} бойцов";

			case SquadValidationCode.InvalidRequest:
				return "Некорректная операция";

			case SquadValidationCode.UnitIsInVehicle:
				return "Сначала высадите бойца";

			case SquadValidationCode.UnitUnavailable:
				return "Боец недоступен";

			case SquadValidationCode.TargetSquadMissing:
				return "Целевой отряд не найден";

			case SquadValidationCode.TargetSubgroupMissing:
				return "Целевая подгруппа не найдена";

			case SquadValidationCode.SourceSquadMissing:
				return "Исходный отряд не найден";

			case SquadValidationCode.BattleSquadCreationDisabled:
				return "Создание отрядов в бою запрещено";

			case SquadValidationCode.BattleReorganizationDisabled:
				return "Реорганизация в бою запрещена";

			case SquadValidationCode.VehicleReassignmentBlocked:
				return "Сначала освободите машину";

			case SquadValidationCode.VehicleAssignedToSquad:
				return "Сначала открепите машину от отряда";

			case SquadValidationCode.MissionInvariantViolation:
				return "Нарушен состав миссии";

			case SquadValidationCode.UndoUnavailable:
				return "Нечего отменять";

			case SquadValidationCode.RedoUnavailable:
				return "Нечего повторять";

			default:
				return _issue.Code.ToString();
		}
	}

	private void Subscribe()
	{
		if (m_Subscribed || m_System == null)
			return;

		m_System.Commands.SquadChanged += HandleSquadChanged;
		m_System.UnitAvailabilityChanged += HandleUnitAvailabilityChanged;
		m_Subscribed = true;
	}

	private void Unsubscribe()
	{
		if (!m_Subscribed || m_System == null)
			return;

		m_System.Commands.SquadChanged -= HandleSquadChanged;
		m_System.UnitAvailabilityChanged -= HandleUnitAvailabilityChanged;
		m_Subscribed = false;
	}

	private static RectTransform CreateRow(string _name, Transform _parent, float _height)
	{
		GameObject row = new GameObject(_name, typeof(RectTransform));
		row.transform.SetParent(_parent, false);
		HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
		layout.spacing = 4f;
		layout.padding = new RectOffset(0, 0, 0, 0);
		layout.childAlignment = TextAnchor.MiddleLeft;
		layout.childControlWidth = true;
		layout.childControlHeight = true;
		layout.childForceExpandWidth = true;
		layout.childForceExpandHeight = false;
		SetLayout(row, -1f, _height, true, false);
		return row.transform as RectTransform;
	}

	private static GameObject CreateBackground(string _name, Transform _parent, Color _color)
	{
		GameObject gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		Image image = gameObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = _color;
		image.raycastTarget = true;
		return gameObject;
	}

	private static GameObject CreateDropArea(string _name, Transform _parent, string _label, float _height)
	{
		GameObject area = CreateBackground(_name, _parent, new Color(1f, 1f, 1f, 0.05f));
		SetLayout(area, -1f, _height, true, false);
		CreateTextStretch(area.transform, _label, 11f, TextAlignmentOptions.Midline, InventoryUiTheme.SectionHeaderText);
		return area;
	}

	private static Button CreateButton(
		Transform _parent,
		string _label,
		Action _onClick,
		float _width,
		float _height)
	{
		GameObject gameObject = CreateBackground(_label + "Button", _parent, InventoryUiTheme.CellBackground);
		SetLayout(gameObject, _width, _height, false, false);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = gameObject.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;

		if (_onClick != null)
			button.onClick.AddListener(() => _onClick());

		CreateTextStretch(gameObject.transform, _label, 11f, TextAlignmentOptions.Midline, InventoryUiTheme.PrimaryText);
		return button;
	}

	private static TMP_InputField CreateInputField(
		Transform _parent,
		string _placeholder,
		float _width)
	{
		GameObject root = CreateBackground("ReserveSearch", _parent, InventoryUiTheme.ScrollInset);
		SetLayout(root, _width, 22f, false, false);

		TMP_InputField input = root.AddComponent<TMP_InputField>();
		input.targetGraphic = root.GetComponent<Image>();
		input.lineType = TMP_InputField.LineType.SingleLine;
		input.characterLimit = 32;

		GameObject textGo = new GameObject("Text", typeof(RectTransform));
		textGo.transform.SetParent(root.transform, false);
		RectTransform textRect = textGo.transform as RectTransform;
		textRect.anchorMin = Vector2.zero;
		textRect.anchorMax = Vector2.one;
		textRect.offsetMin = new Vector2(4f, 1f);
		textRect.offsetMax = new Vector2(-4f, -1f);

		TextMeshProUGUI text = textGo.AddComponent<TextMeshProUGUI>();
		text.fontSize = 10f;
		text.color = InventoryUiTheme.PrimaryText;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		GameObject placeholderGo = new GameObject("Placeholder", typeof(RectTransform));
		placeholderGo.transform.SetParent(root.transform, false);
		RectTransform placeholderRect = placeholderGo.transform as RectTransform;
		placeholderRect.anchorMin = Vector2.zero;
		placeholderRect.anchorMax = Vector2.one;
		placeholderRect.offsetMin = new Vector2(4f, 1f);
		placeholderRect.offsetMax = new Vector2(-4f, -1f);

		TextMeshProUGUI placeholder = placeholderGo.AddComponent<TextMeshProUGUI>();
		placeholder.text = _placeholder;
		placeholder.fontSize = 10f;
		placeholder.color = InventoryUiTheme.SectionHeaderText;
		placeholder.raycastTarget = false;
		placeholder.enableWordWrapping = false;

		input.textViewport = root.transform as RectTransform;
		input.textComponent = text;
		input.placeholder = placeholder;
		return input;
	}
	private static TMP_Text CreateText(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color,
		bool _flexibleWidth,
		float _width = -1f)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		LayoutElement layout = gameObject.AddComponent<LayoutElement>();
		if (_width > 0f)
		{
			layout.preferredWidth = _width;
			layout.minWidth = _width;
		}

		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.preferredHeight = _size + 4f;
		return text;
	}

	private static void CreateTextStretch(
		Transform _parent,
		string _text,
		float _size,
		TextAlignmentOptions _alignment,
		Color _color)
	{
		GameObject gameObject = new GameObject("Text", typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		TextMeshProUGUI text = gameObject.AddComponent<TextMeshProUGUI>();
		text.text = _text;
		text.fontSize = _size;
		text.alignment = _alignment;
		text.color = _color;
		text.raycastTarget = false;
		text.enableWordWrapping = false;
		text.overflowMode = TextOverflowModes.Ellipsis;

		RectTransform rect = gameObject.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = new Vector2(3f, 0f);
		rect.offsetMax = new Vector2(-3f, 0f);
	}

	private static void SetLayout(
		GameObject _gameObject,
		float _width,
		float _height,
		bool _flexibleWidth,
		bool _flexibleHeight)
	{
		LayoutElement layout = _gameObject.GetComponent<LayoutElement>();
		if (layout == null)
			layout = _gameObject.AddComponent<LayoutElement>();

		if (_width > 0f)
		{
			layout.preferredWidth = _width;
			layout.minWidth = _width;
		}

		if (_height > 0f)
		{
			layout.preferredHeight = _height;
			layout.minHeight = _height;
		}

		layout.flexibleWidth = _flexibleWidth ? 1f : 0f;
		layout.flexibleHeight = _flexibleHeight ? 1f : 0f;
	}

	private void ClearChildren(Transform _parent)
	{
		for (int i = _parent.childCount - 1; i >= 0; i--)
		{
			GameObject child = _parent.GetChild(i).gameObject;
			child.SetActive(false);
			Destroy(child);
		}
	}

	private static ScrollRect FindScroll(string _rootName, Transform _root)
	{
		Transform found = FindDeepChild(_root, _rootName);
		if (found == null)
			return null;

		ScrollRect scroll = found.GetComponent<ScrollRect>();
		return scroll != null ? scroll : found.GetComponentInChildren<ScrollRect>(true);
	}

	private RectTransform FindScrollContent(string _rootName)
	{
		ScrollRect scroll = FindScroll(_rootName, transform);
		return scroll != null ? scroll.content as RectTransform : null;
	}

	private static T FindDeepComponent<T>(Transform _root, string _name) where T : Component
	{
		Transform found = FindDeepChild(_root, _name);
		return found != null ? found.GetComponent<T>() : null;
	}

	private static Transform FindDeepChild(Transform _parent, string _name)
	{
		if (_parent == null)
			return null;

		if (_parent.name == _name)
			return _parent;

		for (int i = 0; i < _parent.childCount; i++)
		{
			Transform found = FindDeepChild(_parent.GetChild(i), _name);
			if (found != null)
				return found;
		}

		return null;
	}

	private enum EditorSelectionKind
	{
		None,
		Squad,
		Subgroup,
		Unit,
		FreeUnit
	}
}
