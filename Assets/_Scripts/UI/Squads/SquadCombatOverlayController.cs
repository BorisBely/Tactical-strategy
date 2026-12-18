using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadCombatOverlayController : MonoBehaviour
{
	private const float c_ToolbarHeight = 18f;
	private const float c_ToolbarGap = 2f;
	private const float c_ToolbarButtonHeight = 18f;
	private const float c_ToolbarCreateWidth = 18f;
	private const float c_ToolbarFilterWidth = 42f;
	private const float c_ToolbarMinWidth = c_ToolbarCreateWidth + 3f + c_ToolbarFilterWidth;
	private const float c_PanelMargin = 12f;
	private const float c_ContentPaddingVertical = 2f;
	private const float c_MarkerSizeSquad = 26f;
	private const float c_MarkerSizeUnit = 14f;

	private static readonly Color c_FrameFullColor = new Color(0.46f, 0.78f, 0.52f, 0.95f);
	private static readonly Color c_FramePartialColor = new Color(0.92f, 0.76f, 0.32f, 0.95f);

	private SquadSystem m_System;
	private GameObject m_CanvasRoot;
	private RectTransform m_CanvasRect;
	private RectTransform m_PanelRoot;
	private RectTransform m_ToolbarRect;
	private RectTransform m_ViewportRect;
	private ScrollRect m_Scroll;
	private RectTransform m_ScrollContent;
	private RectTransform m_MarkerRoot;
	private int m_BuiltCardCount;
	private bool m_Initialized;
	private bool m_HideDestroyed;
	private bool m_DragTargetsEnabled;
	private SquadId m_HoveredSquad;
	private Vector2 m_LastScreenSize;
	private Vector2 m_LastCanvasSize;
	private Button m_DestroyedFilterButton;
	private int m_LastDigit;
	private float m_LastDigitTime = -1f;

	private readonly List<CardView> m_Cards = new List<CardView>(8);
	private readonly Dictionary<SquadId, CardView> m_CardById = new Dictionary<SquadId, CardView>(8);
	private readonly List<UnitId> m_DragUnitsBuffer = new List<UnitId>(24);
	private readonly List<SquadMarkerView> m_SquadMarkers = new List<SquadMarkerView>(8);
	private readonly List<UnitMarkerView> m_UnitMarkers = new List<UnitMarkerView>(32);
	private readonly Dictionary<SquadId, bool> m_Collapsed = new Dictionary<SquadId, bool>();

	public bool IsInitialized => m_Initialized;
	public int BuiltCardCount => m_BuiltCardCount;
	public int SquadMarkerCount => m_SquadMarkers.Count;

	public bool TryGetCardRoot(SquadId _squadId, out RectTransform _root)
	{
		_root = null;
		if (!m_CardById.TryGetValue(_squadId, out CardView card) || card == null)
			return false;

		_root = card.Rect;
		return _root != null;
	}

	public static SquadCombatOverlayController EnsureExists()
	{
		if (SquadSystem.Instance == null)
			return null;

		SquadCombatOverlayController existing =
			SquadSystem.Instance.GetComponentInChildren<SquadCombatOverlayController>(true);
		if (existing != null)
			return existing;

		GameObject gameObject = new GameObject("SquadCombatOverlay", typeof(RectTransform));
		gameObject.transform.SetParent(SquadSystem.Instance.transform, false);
		return gameObject.AddComponent<SquadCombatOverlayController>();
	}

	private void Start()
	{
		Initialize();
	}

	private void OnEnable()
	{
		if (m_Initialized)
			Subscribe();
	}

	private void OnDisable()
	{
		Unsubscribe();
		if (m_DragTargetsEnabled || m_Cards.Count > 0)
			SetHudDragTargetsEnabled(false);
	}

	private void OnDestroy()
	{
		Unsubscribe();
	}

	private void Update()
	{
		if (!m_Initialized || m_CanvasRoot == null)
			return;

		UpdatePanelSize();

		bool visible = !PauseMenuController.IsPaused
		               && (MissionPrepScreenBindings.Instance == null
		                   || !MissionPrepScreenBindings.Instance.IsMissionPrepOpen);

		if (m_CanvasRoot.activeSelf != visible)
			m_CanvasRoot.SetActive(visible);

		if (!visible || GameInputGate.ShouldBlockGameplayInput())
			return;

		HandleHotkeys();
	}

	private void LateUpdate()
	{
		if (!m_Initialized || m_CanvasRoot == null || !m_CanvasRoot.activeSelf)
			return;

		UpdateMarkerPositions();
	}

	private void Initialize()
	{
		m_System = SquadSystem.Instance;
		if (m_System == null)
			return;

		BuildCanvas();
		Subscribe();
		m_Initialized = true;
		RefreshAll();
	}

	private void BuildCanvas()
	{
		m_CanvasRoot = new GameObject("Canvas", typeof(RectTransform));
		m_CanvasRoot.transform.SetParent(transform, false);
		Canvas canvas = m_CanvasRoot.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = 31500;

		CanvasScaler scaler = m_CanvasRoot.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 0.5f;

		m_CanvasRoot.AddComponent<GraphicRaycaster>();
		m_CanvasRect = m_CanvasRoot.transform as RectTransform;

		GameObject markerRoot = new GameObject("Markers", typeof(RectTransform));
		markerRoot.transform.SetParent(m_CanvasRoot.transform, false);
		m_MarkerRoot = markerRoot.transform as RectTransform;
		m_MarkerRoot.anchorMin = Vector2.zero;
		m_MarkerRoot.anchorMax = Vector2.one;
		m_MarkerRoot.offsetMin = Vector2.zero;
		m_MarkerRoot.offsetMax = Vector2.zero;

		GameObject panel = new GameObject("SquadPanel", typeof(RectTransform));
		panel.transform.SetParent(m_CanvasRoot.transform, false);
		m_PanelRoot = panel.transform as RectTransform;
		m_PanelRoot.anchorMin = new Vector2(1f, 1f);
		m_PanelRoot.anchorMax = new Vector2(1f, 1f);
		m_PanelRoot.pivot = new Vector2(1f, 1f);
		m_PanelRoot.anchoredPosition = new Vector2(-c_PanelMargin, -c_PanelMargin);
		m_PanelRoot.sizeDelta = Vector2.zero;

		GameObject toolbar = new GameObject("Toolbar", typeof(RectTransform));
		toolbar.transform.SetParent(panel.transform, false);
		m_ToolbarRect = toolbar.transform as RectTransform;
		m_ToolbarRect.anchorMin = new Vector2(0f, 1f);
		m_ToolbarRect.anchorMax = new Vector2(1f, 1f);
		m_ToolbarRect.pivot = new Vector2(0.5f, 1f);
		m_ToolbarRect.anchoredPosition = Vector2.zero;
		m_ToolbarRect.sizeDelta = new Vector2(0f, c_ToolbarHeight);
		HorizontalLayoutGroup toolbarLayout = toolbar.AddComponent<HorizontalLayoutGroup>();
		toolbarLayout.spacing = 3f;
		toolbarLayout.padding = new RectOffset(0, 0, 0, 0);
		toolbarLayout.childControlWidth = true;
		toolbarLayout.childControlHeight = true;
		toolbarLayout.childForceExpandWidth = false;
		toolbarLayout.childForceExpandHeight = false;
		toolbarLayout.childAlignment = TextAnchor.MiddleLeft;

		CreateGhostButton(
			toolbar.transform,
			"+",
			"CreateSquadButton",
			c_ToolbarCreateWidth,
			c_ToolbarButtonHeight,
			CreateSquadFromSelection);
		m_DestroyedFilterButton = CreateGhostButton(
			toolbar.transform,
			"Все",
			"FilterButton",
			c_ToolbarFilterWidth,
			c_ToolbarButtonHeight,
			ToggleDestroyedFilter);

		GameObject viewport = new GameObject("Viewport", typeof(RectTransform));
		viewport.transform.SetParent(panel.transform, false);
		m_ViewportRect = viewport.transform as RectTransform;
		m_ViewportRect.anchorMin = Vector2.zero;
		m_ViewportRect.anchorMax = Vector2.one;
		m_ViewportRect.offsetMin = new Vector2(0f, 0f);
		m_ViewportRect.offsetMax = new Vector2(0f, -(c_ToolbarHeight + c_ToolbarGap));
		viewport.AddComponent<RectMask2D>();

		GameObject content = new GameObject("Content", typeof(RectTransform));
		content.transform.SetParent(viewport.transform, false);
		m_ScrollContent = content.transform as RectTransform;
		m_ScrollContent.anchorMin = new Vector2(0f, 1f);
		m_ScrollContent.anchorMax = new Vector2(1f, 1f);
		m_ScrollContent.pivot = new Vector2(0.5f, 1f);
		m_ScrollContent.offsetMin = new Vector2(0f, 0f);
		m_ScrollContent.offsetMax = new Vector2(0f, 0f);

		VerticalLayoutGroup contentLayout = content.AddComponent<VerticalLayoutGroup>();
		contentLayout.spacing = SquadHudCardBuilder.c_CardGap;
		contentLayout.padding = new RectOffset(
			0,
			0,
			Mathf.RoundToInt(c_ContentPaddingVertical),
			Mathf.RoundToInt(c_ContentPaddingVertical));
		contentLayout.childAlignment = TextAnchor.UpperLeft;
		contentLayout.childControlWidth = true;
		contentLayout.childControlHeight = true;
		contentLayout.childForceExpandWidth = false;
		contentLayout.childForceExpandHeight = false;

		ContentSizeFitter fitter = content.AddComponent<ContentSizeFitter>();
		fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
		fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

		m_Scroll = panel.AddComponent<ScrollRect>();
		m_Scroll.viewport = m_ViewportRect;
		m_Scroll.content = m_ScrollContent;
		m_Scroll.horizontal = false;
		m_Scroll.vertical = false;
		m_Scroll.movementType = ScrollRect.MovementType.Clamped;
		m_Scroll.scrollSensitivity = 30f;
	}

	private void CreateSquadFromSelection()
	{
		if (m_System == null)
			return;

		IReadOnlyList<UnitId> selected = m_System.Selection.GetSelectedUnitIds();
		if (selected.Count == 0)
			return;

		List<UnitId> units = new List<UnitId>(selected.Count);
		for (int i = 0; i < selected.Count; i++)
			units.Add(selected[i]);

		m_System.Commands.Execute(SquadOperationRequest.CreateSquad(units));
	}

	private IReadOnlyList<UnitId> ResolveOverlayDragUnits(UnitId _sourceUnitId)
	{
		m_DragUnitsBuffer.Clear();
		if (m_System == null)
		{
			if (!_sourceUnitId.IsEmpty)
				m_DragUnitsBuffer.Add(_sourceUnitId);
			return m_DragUnitsBuffer;
		}

		IReadOnlyList<UnitId> selected = m_System.Selection.GetSelectedUnitIds();
		bool containsSource = false;
		for (int i = 0; i < selected.Count; i++)
		{
			if (selected[i] == _sourceUnitId)
			{
				containsSource = true;
				break;
			}
		}

		if (!containsSource || selected.Count <= 1)
		{
			if (!_sourceUnitId.IsEmpty)
				m_DragUnitsBuffer.Add(_sourceUnitId);
			return m_DragUnitsBuffer;
		}

		for (int i = 0; i < selected.Count; i++)
		{
			if (!selected[i].IsEmpty)
				m_DragUnitsBuffer.Add(selected[i]);
		}

		return m_DragUnitsBuffer;
	}

	private bool TryDropUnitsToSquad(IReadOnlyList<UnitId> _units, SquadId _squadId)
	{
		if (m_System == null || _units == null || _units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(_units, _squadId));
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropUnitsToSubgroup(
		IReadOnlyList<UnitId> _units,
		SquadId _squadId,
		SubgroupId _subgroupId)
	{
		if (m_System == null || _units == null || _units.Count == 0)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveUnits(_units, _squadId, _subgroupId));
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null || _subgroupId.IsEmpty)
			return false;

		SquadOperationResult result = m_System.Commands.Execute(
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId));
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool PreviewSubgroupToSquad(SubgroupId _subgroupId, SquadId _squadId)
	{
		if (m_System == null || _subgroupId.IsEmpty)
			return false;

		SquadOperationRequest request =
			SquadOperationRequest.MoveSubgroup(_subgroupId, _squadId);
		SquadOperationPreview preview = m_System.Commands.Preview(request);
		SquadDragHintController.ShowAtMouse(
			SquadDragHintController.DescribeRequest(
				m_System.Repository,
				m_System.Rules,
				request,
				preview));
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private bool TryDropUnitsToNewSubgroup(IReadOnlyList<UnitId> _units, SquadId _squadId)
	{
		if (m_System == null || _units == null || _units.Count == 0)
			return false;

		SquadOperationRequest request = _units.Count == 1
			? SquadOperationRequest.MoveUnitsToNewSubgroup(_units, _squadId)
			: SquadOperationRequest.MoveUnits(_units, _squadId);
		SquadOperationResult result = m_System.Commands.Execute(request);
		return result.IsSuccess || result.Status == SquadOperationStatus.NoOp;
	}

	private bool PreviewUnits(IReadOnlyList<UnitId> _units, SquadOperationRequest _request)
	{
		if (m_System == null || _units == null || _units.Count == 0 || _request == null)
			return false;

		SquadOperationPreview preview = m_System.Commands.Preview(_request);
		SquadDragHintController.ShowAtMouse(
			SquadDragHintController.DescribeRequest(
				m_System.Repository,
				m_System.Rules,
				_request,
				preview));
		return preview.CanApply || preview.Status == SquadOperationStatus.NoOp;
	}

	private void ShowUnitMenu(UnitId _unitId, Vector2 _screenPosition)
	{
		if (m_System == null
		    || !m_System.Repository.TryGetMembership(_unitId, out SquadMembership membership))
		{
			return;
		}

		SquadOperationRequest removeFromMission =
			SquadOperationRequest.RemoveUnitsFromMission(new[] { _unitId });
		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(membership.SquadId);

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(3)
		{
			BuildMenuAction(
				"В резерв",
				removeFromMission,
				() => ExecuteMenuRequest(removeFromMission)),
			BuildMenuAction(
				"Расформировать отряд",
				disband,
				() => ExecuteMenuRequest(disband)),
			BuildOpenEditorItem()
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
		SquadOperationRequest remove = SquadOperationRequest.RemoveUnitsFromMission(units);
		SquadOperationRequest disband = SquadOperationRequest.DisbandSquad(_squadId);

		List<SquadContextMenuItem> items = new List<SquadContextMenuItem>(5)
		{
			BuildMenuAction(
				"Убрать подгруппу в резерв",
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
		items.Add(BuildOpenEditorItem());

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
			"Расформировать",
			disband,
			() => ExecuteMenuRequest(disband)));

		if (squad.AssignedVehicle.HasValue)
		{
			SquadOperationRequest unassign = SquadOperationRequest.UnassignVehicle(_squadId);
			items.Add(BuildMenuAction(
				"Открепить машину",
				unassign,
				() => ExecuteMenuRequest(unassign)));
		}

		items.Add(BuildOpenEditorItem());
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

	private SquadContextMenuItem BuildOpenEditorItem()
	{
		bool hasBindings = MissionPrepScreenBindings.Instance != null;
		return new SquadContextMenuItem
		{
			Label = "Открыть в U-редакторе",
			Enabled = hasBindings,
			Reason = hasBindings ? null : "редактор недоступен",
			Action = OpenMissionPrep
		};
	}

	private void OpenMissionPrep()
	{
		m_System?.SetMissionEditorOpen(true);
		MissionPrepScreenBindings.Instance?.SetMissionPrepWindowOpen(true);
	}

	private void ExecuteMenuRequest(SquadOperationRequest _request)
	{
		m_System?.Commands.Execute(_request);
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

	private void ToggleDestroyedFilter()
	{
		m_HideDestroyed = !m_HideDestroyed;
		if (m_DestroyedFilterButton != null)
		{
			TMP_Text label = m_DestroyedFilterButton.GetComponentInChildren<TMP_Text>(true);
			if (label != null)
				label.text = m_HideDestroyed ? "Живые" : "Все";
		}

		SyncCards(null);
		UpdateCardVisuals();
		RefreshMarkers();
		UpdateMarkerVisuals();
		EnsureSelectionVisible();
	}

	private void UpdatePanelSize()
	{
		if (m_PanelRoot == null || m_CanvasRect == null)
			return;

		Vector2 screen = new Vector2(Screen.width, Screen.height);
		Vector2 canvasSize = m_CanvasRect.rect.size;
		if (screen == m_LastScreenSize && canvasSize == m_LastCanvasSize)
			return;

		RecalculatePanelLayout();
	}

	private void RecalculatePanelLayout()
	{
		if (m_PanelRoot == null || m_CanvasRect == null || m_ScrollContent == null)
			return;

		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_ScrollContent);

		float maxCardWidth = 0f;
		for (int i = 0; i < m_Cards.Count; i++)
		{
			CardView card = m_Cards[i];
			if (card == null || card.Rect == null)
				continue;

			LayoutElement element = card.Rect.GetComponent<LayoutElement>();
			float width = element != null
				? Mathf.Max(element.preferredWidth, element.minWidth)
				: card.Rect.rect.width;
			if (width > maxCardWidth)
				maxCardWidth = width;
		}

		float panelWidth = Mathf.Max(c_ToolbarMinWidth, maxCardWidth);
		float contentHeight = m_ScrollContent.rect.height;
		if (contentHeight <= 0f)
			contentHeight = LayoutUtility.GetPreferredHeight(m_ScrollContent);

		float availableHeight = Mathf.Max(
			c_ToolbarHeight + c_ToolbarGap,
			m_CanvasRect.rect.height - c_PanelMargin * 2f);
		float desiredHeight = c_ToolbarHeight + c_ToolbarGap + contentHeight;
		float panelHeight = Mathf.Min(desiredHeight, availableHeight);

		m_PanelRoot.sizeDelta = new Vector2(panelWidth, panelHeight);
		if (m_ToolbarRect != null)
			m_ToolbarRect.sizeDelta = new Vector2(0f, c_ToolbarHeight);
		if (m_ViewportRect != null)
		{
			m_ViewportRect.offsetMin = new Vector2(0f, 0f);
			m_ViewportRect.offsetMax = new Vector2(0f, -(c_ToolbarHeight + c_ToolbarGap));
		}

		float viewportHeight = Mathf.Max(0f, panelHeight - c_ToolbarHeight - c_ToolbarGap);
		bool overflow = contentHeight > viewportHeight + 0.5f;
		if (m_Scroll != null)
			m_Scroll.vertical = overflow;

		if (!overflow && m_ScrollContent != null)
			m_ScrollContent.anchoredPosition = new Vector2(m_ScrollContent.anchoredPosition.x, 0f);

		m_LastScreenSize = new Vector2(Screen.width, Screen.height);
		m_LastCanvasSize = m_CanvasRect.rect.size;
	}

	private void RefreshAll()
	{
		SyncCards(null);
		RefreshMarkers();
		UpdateCardVisuals();
		UpdateMarkerVisuals();
		EnsureSelectionVisible();
	}

	private void SyncCards(IReadOnlyList<SquadId> _affectedSquads)
	{
		if (m_ScrollContent == null || m_System == null)
			return;

		bool full = _affectedSquads == null || _affectedSquads.Count == 0;
		float scrollPosition = m_Scroll != null ? m_Scroll.verticalNormalizedPosition : 0f;

		if (full)
		{
			for (int i = m_Cards.Count - 1; i >= 0; i--)
				RemoveCard(m_Cards[i]);
		}
		else
		{
			for (int i = 0; i < _affectedSquads.Count; i++)
			{
				SquadId squadId = _affectedSquads[i];
				SquadDefinition squad = m_System.Repository.GetSquad(squadId);
				bool visible = IsCardVisible(squad);

				if (m_CardById.TryGetValue(squadId, out CardView existing) && existing != null)
					RemoveCard(existing);

				if (visible)
					BuildCard(squad);
			}

			for (int i = m_Cards.Count - 1; i >= 0; i--)
			{
				CardView card = m_Cards[i];
				if (card == null || !IsCardVisible(m_System.Repository.GetSquad(card.SquadId)))
					RemoveCard(card);
			}
		}

		if (full)
		{
			SquadRepository repository = m_System.Repository;
			for (int i = 0; i < repository.Order.Count; i++)
			{
				SquadDefinition squad = repository.GetSquad(repository.Order[i]);
				if (IsCardVisible(squad))
					BuildCard(squad);
			}
		}

		ApplyCardOrder();
		m_BuiltCardCount = m_Cards.Count;
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_ScrollContent);
		RecalculatePanelLayout();

		if (m_Scroll != null && m_Scroll.vertical)
			m_Scroll.verticalNormalizedPosition = scrollPosition;
	}

	private bool IsCardVisible(SquadDefinition _squad)
	{
		if (_squad == null)
			return false;

		if (_squad.TransportHostSquadId.HasValue)
			return false;

		if (_squad.Lifecycle == SquadLifecycleState.Draft && _squad.UnitCount == 0)
			return false;

		if (m_HideDestroyed && _squad.Lifecycle == SquadLifecycleState.Wiped)
			return false;

		return true;
	}

	private void ApplyCardOrder()
	{
		if (m_System == null)
			return;

		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadId squadId = repository.Order[i];
			SquadDefinition squad = repository.GetSquad(squadId);
			if (squad != null && squad.TransportHostSquadId.HasValue)
				continue;

			if (m_CardById.TryGetValue(squadId, out CardView card) && card != null && card.Rect != null)
				card.Rect.SetSiblingIndex(i);
		}
	}

	private void RemoveCard(CardView _card)
	{
		if (_card == null)
			return;

		m_Cards.Remove(_card);
		if (_card.SquadId != default)
			m_CardById.Remove(_card.SquadId);

		if (_card.Rect != null)
		{
			_card.Rect.gameObject.SetActive(false);
			_card.Rect.SetParent(null, false);
			Destroy(_card.Rect.gameObject);
		}
	}

	private void BuildCard(SquadDefinition _squad)
	{
		CardView view = new CardView();
		view.SquadId = _squad.Id;
		view.HasVehicle = _squad.AssignedVehicle.HasValue;

		bool collapsed = m_Collapsed.TryGetValue(_squad.Id, out bool state) && state;
		SquadCardProjection projection = SquadLayoutProjector.Project(_squad, m_System.Rules);
		string title = !string.IsNullOrWhiteSpace(_squad.DisplayName)
			? _squad.DisplayName
			: $"Отряд {_squad.DisplayNumber}";
		string vehicleLabel = _squad.AssignedVehicle.HasValue
			? ResolveVehicleShortName(_squad.AssignedVehicle.Value)
			: null;

		SquadHudCardBuildRequest request = new SquadHudCardBuildRequest
		{
			Parent = m_ScrollContent,
			Projection = projection,
			MaxUnitsPerSubgroup = m_System.Rules.MaxUnitsPerSubgroup,
			UnitGridColumns = m_System.Rules.UnitGridColumns,
			DisplayNumber = _squad.DisplayNumber,
			Title = title,
			Collapsed = collapsed,
			HasVehicle = _squad.AssignedVehicle.HasValue,
			VehicleLabel = vehicleLabel,
			ResolveCallsign = ResolveUnitCallsign,
			ResolveHoverDescription = BuildUnitHoverDescription
		};

		SquadHudCardParts parts = SquadHudCardBuilder.Build(request);
		if (parts == null)
			return;

		SquadId squadId = _squad.Id;
		view.Rect = parts.Root;
		view.Body = parts.Body;
		view.SelectionFrame = parts.SelectionFrame;
		view.SelectionFrameImages = parts.SelectionFrameImages;
		view.SquadButton = parts.SquadButton;
		view.SquadImage = parts.SquadImage;
		view.SquadBaseColor = parts.SquadBaseColor;
		view.SquadOutline = parts.SquadOutline;
		view.NewSubgroupDrop = parts.NewSubgroupDrop;
		view.NewSubgroupGroup = parts.NewSubgroupGroup;

		SquadContextMenuTrigger cardMenu = parts.Root.gameObject.AddComponent<SquadContextMenuTrigger>();
		cardMenu.Configure(position => ShowSquadMenu(squadId, position));

		SquadCombatOverlayDropZone squadZone = parts.Root.gameObject.AddComponent<SquadCombatOverlayDropZone>();
		squadZone.Configure(
			units => TryDropUnitsToSquad(units, squadId),
			units => PreviewUnits(units, SquadOperationRequest.MoveUnits(units, squadId)),
			subgroupId => TryDropSubgroupToSquad(subgroupId, squadId),
			subgroupId => PreviewSubgroupToSquad(subgroupId, squadId));
		RegisterZone(view, squadZone);

		parts.SquadButton.onClick.AddListener(() => SelectSquadFromUi(squadId));
		SquadContextMenuTrigger iconMenu = parts.SquadButton.gameObject.AddComponent<SquadContextMenuTrigger>();
		iconMenu.Configure(position => ShowSquadMenu(squadId, position));

		if (parts.VehicleButton != null && _squad.AssignedVehicle.HasValue)
		{
			VehicleId vehicleId = _squad.AssignedVehicle.Value;
			parts.VehicleButton.onClick.AddListener(() => m_System.Selection.SelectVehicle(vehicleId));
		}

		parts.CollapseButton.onClick.AddListener(() => ToggleCollapse(squadId));

		for (int i = 0; i < parts.Rows.Count; i++)
		{
			SquadHudRowParts rowParts = parts.Rows[i];
			RowView rowView = new RowView();
			if (rowParts.LabelButton != null)
			{
				int rowIndex = rowParts.RowIndex;
				rowParts.LabelButton.onClick.AddListener(() => SelectRowFromUi(squadId, rowIndex));
				rowView.Button = rowParts.LabelButton;
				rowView.Image = rowParts.LabelImage;
				rowView.BaseColor = rowParts.LabelBaseColor;
				rowView.Outline = rowParts.LabelOutline;
			}

			view.Rows.Add(rowView);
		}

		for (int i = 0; i < parts.Subgroups.Count; i++)
		{
			SquadHudSubgroupParts subgroupParts = parts.Subgroups[i];
			SubgroupId subgroupId = subgroupParts.Id;

			SquadCombatOverlayDropZone subgroupZone =
				subgroupParts.Rect.gameObject.AddComponent<SquadCombatOverlayDropZone>();
			subgroupZone.Configure(
				units => TryDropUnitsToSubgroup(units, squadId, subgroupId),
				units => PreviewUnits(units, SquadOperationRequest.MoveUnits(units, squadId, subgroupId)));
			RegisterZone(view, subgroupZone);

			SquadContextMenuTrigger blockMenu =
				subgroupParts.Rect.gameObject.AddComponent<SquadContextMenuTrigger>();
			blockMenu.Configure(position => ShowSubgroupMenu(squadId, subgroupId, position));

			subgroupParts.PlateButton.onClick.AddListener(() => SelectSubgroupFromUi(subgroupId));
			SquadContextMenuTrigger plateMenu =
				subgroupParts.PlateButton.gameObject.AddComponent<SquadContextMenuTrigger>();
			plateMenu.Configure(position => ShowSubgroupMenu(squadId, subgroupId, position));

			SquadSubgroupDrag subgroupDrag =
				subgroupParts.PlateButton.gameObject.AddComponent<SquadSubgroupDrag>();
			subgroupDrag.Configure(squadId, subgroupId, subgroupParts.Rect);
			subgroupDrag.DragActiveChanged = SetHudDragTargetsEnabled;

			SubgroupView subgroupView = new SubgroupView();
			subgroupView.Id = subgroupId;
			subgroupView.Button = subgroupParts.PlateButton;
			subgroupView.Image = subgroupParts.PlateImage;
			subgroupView.BaseColor = subgroupParts.PlateBaseColor;
			subgroupView.Outline = subgroupParts.PlateOutline;
			view.Subgroups.Add(subgroupView);

			for (int j = 0; j < subgroupParts.Units.Count; j++)
			{
				SquadHudUnitParts unitParts = subgroupParts.Units[j];
				UnitId unitId = unitParts.Id;

				unitParts.Button.onClick.AddListener(() => SelectUnitFromUi(unitId));
				SquadContextMenuTrigger unitMenu =
					unitParts.Button.gameObject.AddComponent<SquadContextMenuTrigger>();
				unitMenu.Configure(position => ShowUnitMenu(unitId, position));

				SquadBoardUnitDrag unitDrag =
					unitParts.Button.gameObject.AddComponent<SquadBoardUnitDrag>();
				unitDrag.Configure(unitId, ResolveOverlayDragUnits);
				unitDrag.DragActiveChanged = SetHudDragTargetsEnabled;

				UnitView unitView = new UnitView();
				unitView.Id = unitId;
				unitView.Button = unitParts.Button;
				unitView.Image = unitParts.Image;
				unitView.BaseColor = unitParts.BaseColor;
				unitView.Outline = unitParts.Outline;
				view.Units.Add(unitView);
			}
		}

		SquadCombatOverlayDropZone newSubgroupZone =
			parts.NewSubgroupDrop.AddComponent<SquadCombatOverlayDropZone>();
		newSubgroupZone.Configure(
			units => TryDropUnitsToNewSubgroup(units, squadId),
			units => PreviewUnits(
				units,
				units.Count == 1
					? SquadOperationRequest.MoveUnitsToNewSubgroup(units, squadId)
					: SquadOperationRequest.MoveUnits(units, squadId)));
		RegisterZone(view, newSubgroupZone);

		ApplyDragStateToCard(view, m_DragTargetsEnabled);

		m_Cards.Add(view);
		m_CardById[view.SquadId] = view;
	}

	private void RegisterZone(CardView _view, SquadCombatOverlayDropZone _zone)
	{
		if (_view == null || _zone == null)
			return;

		_view.Zones.Add(_zone);
		_zone.SetRaycastEnabled(m_DragTargetsEnabled);
	}

	private void SetHudDragTargetsEnabled(bool _enabled)
	{
		if (m_DragTargetsEnabled == _enabled)
			return;

		m_DragTargetsEnabled = _enabled;
		for (int i = 0; i < m_Cards.Count; i++)
			ApplyDragStateToCard(m_Cards[i], _enabled);
	}

	private static void ApplyDragStateToCard(CardView _view, bool _enabled)
	{
		if (_view == null)
			return;

		for (int i = 0; i < _view.Zones.Count; i++)
		{
			SquadCombatOverlayDropZone zone = _view.Zones[i];
			if (zone == null)
				continue;

			zone.SetRaycastEnabled(_enabled);
			if (!_enabled)
				zone.SetDragHighlight(false, true);
		}

		if (_view.NewSubgroupGroup != null)
			_view.NewSubgroupGroup.alpha = _enabled ? 1f : 0f;
	}

	private void UpdateCardVisuals()
	{
		if (m_System == null)
			return;

		SquadSelectionService selection = m_System.Selection;
		for (int i = 0; i < m_Cards.Count; i++)
		{
			CardView card = m_Cards[i];
			SquadSelectionState squadState = selection.GetSquadState(card.SquadId);
			bool vehicleSelectable = squadState == SquadSelectionState.Unavailable && card.HasVehicle;
			ApplyState(
				card.SquadImage,
				card.SquadOutline,
				card.SquadBaseColor,
				vehicleSelectable ? SquadSelectionState.None : squadState,
				card.SquadButton);
			ApplyCardFrame(card, squadState);

			for (int j = 0; j < card.Rows.Count; j++)
			{
				RowView row = card.Rows[j];
				if (row.Button == null)
					continue;

				ApplyState(
					row.Image,
					row.Outline,
					row.BaseColor,
					selection.GetRowState(card.SquadId, j),
					row.Button);
			}

			for (int j = 0; j < card.Subgroups.Count; j++)
			{
				SubgroupView subgroup = card.Subgroups[j];
				ApplyState(
					subgroup.Image,
					subgroup.Outline,
					subgroup.BaseColor,
					selection.GetSubgroupState(subgroup.Id),
					subgroup.Button);
			}

			for (int j = 0; j < card.Units.Count; j++)
			{
				UnitView unit = card.Units[j];
				ApplyState(
					unit.Image,
					unit.Outline,
					unit.BaseColor,
					selection.GetUnitState(unit.Id),
					unit.Button);
			}
		}
	}

	private static void ApplyCardFrame(CardView _card, SquadSelectionState _state)
	{
		bool active = _state == SquadSelectionState.Full || _state == SquadSelectionState.Partial;
		if (_card.SelectionFrame != null && _card.SelectionFrame.activeSelf != active)
			_card.SelectionFrame.SetActive(active);

		if (!active || _card.SelectionFrameImages == null)
			return;

		Color color = _state == SquadSelectionState.Full ? c_FrameFullColor : c_FramePartialColor;
		for (int i = 0; i < _card.SelectionFrameImages.Length; i++)
		{
			Image bar = _card.SelectionFrameImages[i];
			if (bar != null)
				bar.color = color;
		}
	}

	private void ApplyState(
		Image _image,
		Outline _outline,
		Color _baseColor,
		SquadSelectionState _state,
		Button _button)
	{
		if (_image == null)
			return;

		switch (_state)
		{
			case SquadSelectionState.Full:
				_image.color = InventoryUiTheme.UnitCellSelected;
				if (_outline != null)
					_outline.effectColor = new Color(0.46f, 0.78f, 0.52f, 0.95f);
				if (_button != null)
					_button.interactable = true;
				break;

			case SquadSelectionState.Partial:
				_image.color = new Color(0.22f, 0.29f, 0.25f, 1f);
				if (_outline != null)
					_outline.effectColor = new Color(0.92f, 0.76f, 0.32f, 0.95f);
				if (_button != null)
					_button.interactable = true;
				break;

			case SquadSelectionState.Unavailable:
				_image.color = new Color(0.11f, 0.11f, 0.11f, 0.9f);
				if (_outline != null)
					_outline.effectColor = new Color(0f, 0f, 0f, 0f);
				if (_button != null)
					_button.interactable = false;
				break;

			default:
				_image.color = _baseColor;
				if (_outline != null)
					_outline.effectColor = new Color(0f, 0f, 0f, 0f);
				if (_button != null)
					_button.interactable = true;
				break;
		}
	}

	private void SelectSquadFromUi(SquadId _squadId)
	{
		m_System.Selection.SelectSquadOrVehicle(_squadId, ResolveSelectionMode());
	}

	private void SelectRowFromUi(SquadId _squadId, int _rowIndex)
	{
		m_System.Selection.SelectRow(_squadId, _rowIndex, ResolveSelectionMode());
	}

	private void SelectSubgroupFromUi(SubgroupId _subgroupId)
	{
		m_System.Selection.SelectSubgroup(_subgroupId, ResolveSelectionMode());
	}

	private void SelectUnitFromUi(UnitId _unitId)
	{
		m_System.Selection.SelectUnit(_unitId, ResolveSelectionMode());
	}

	private static SquadSelectionMode ResolveSelectionMode()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null)
			return SquadSelectionMode.Replace;

		if (keyboard.shiftKey.isPressed)
			return SquadSelectionMode.Add;

		if (keyboard.ctrlKey.isPressed)
			return SquadSelectionMode.Toggle;

		return SquadSelectionMode.Replace;
	}

	private void ToggleCollapse(SquadId _squadId)
	{
		bool collapsed = m_Collapsed.TryGetValue(_squadId, out bool state) && state;
		m_Collapsed[_squadId] = !collapsed;
		SyncCards(new[] { _squadId });
		UpdateCardVisuals();
		EnsureSelectionVisible();
	}

	private void HandleHotkeys()
	{
		Keyboard keyboard = Keyboard.current;
		if (keyboard == null || m_System == null)
			return;

		m_System.Commands.Context = SquadEditingContext.Battle;

		if (keyboard.ctrlKey.isPressed && keyboard.zKey.wasPressedThisFrame && !keyboard.shiftKey.isPressed)
		{
			m_System.Commands.Undo();
			return;
		}

		if (keyboard.ctrlKey.isPressed
		    && (keyboard.yKey.wasPressedThisFrame || keyboard.shiftKey.isPressed && keyboard.zKey.wasPressedThisFrame))
		{
			m_System.Commands.Redo();
			return;
		}

		if (keyboard.uKey.isPressed
		    && RtsUnitSelectionManager.Instance != null
		    && RtsUnitSelectionManager.Instance.HasSelectedVehicle)
		{
			return;
		}

		int digit = ReadDigit(keyboard);
		if (digit == 0)
			return;

		SquadDefinition squad = FindSquadByDisplayNumber(digit);
		if (squad == null)
			return;

		float now = Time.unscaledTime;
		if (m_LastDigit == digit && now - m_LastDigitTime <= 0.35f)
			FocusSquad(squad.Id);
		else
			m_System.Selection.SelectSquadOrVehicle(squad.Id, SquadSelectionMode.Replace);

		m_LastDigit = digit;
		m_LastDigitTime = now;
	}

	private SquadDefinition FindSquadByDisplayNumber(int _displayNumber)
	{
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad != null && squad.DisplayNumber == _displayNumber)
				return squad;
		}

		return null;
	}

	private void FocusSquad(SquadId _squadId)
	{
		if (!TryResolveSquadCentroid(_squadId, out Vector3 centroid))
			return;

		RtsSceneFlyCameraController camera =
			FindAnyObjectByType<RtsSceneFlyCameraController>(FindObjectsInactive.Include);
		camera?.FocusOn(centroid);
	}

	private void EnsureSelectionVisible()
	{
		if (m_Scroll == null || m_Cards.Count == 0 || !m_Scroll.vertical)
			return;

		for (int i = 0; i < m_Cards.Count; i++)
		{
			CardView card = m_Cards[i];
			SquadSelectionState state = m_System.Selection.GetSquadState(card.SquadId);
			if (state != SquadSelectionState.Full && state != SquadSelectionState.Partial)
				continue;

			EnsureVisible(card.Rect);
			return;
		}
	}

	private void EnsureVisible(RectTransform _target)
	{
		if (_target == null || m_Scroll == null || m_Scroll.viewport == null || m_Scroll.content == null)
			return;

		Canvas.ForceUpdateCanvases();
		Vector3[] targetCorners = new Vector3[4];
		Vector3[] viewCorners = new Vector3[4];
		_target.GetWorldCorners(targetCorners);
		m_Scroll.viewport.GetWorldCorners(viewCorners);

		float viewTop = viewCorners[1].y;
		float viewBottom = viewCorners[0].y;
		float targetTop = targetCorners[1].y;
		float targetBottom = targetCorners[0].y;
		float scaleY = m_Scroll.content.lossyScale.y;
		if (scaleY <= 0.0001f)
			scaleY = 1f;

		if (targetTop > viewTop)
			m_Scroll.content.anchoredPosition += new Vector2(0f, (viewTop - targetTop) / scaleY);
		else if (targetBottom < viewBottom)
			m_Scroll.content.anchoredPosition += new Vector2(0f, (viewBottom - targetBottom) / scaleY);
	}

	private void RefreshMarkers()
	{
		ClearMarkers();

		if (m_MarkerRoot == null)
			return;

		SquadRepository repository = m_System.Repository;

		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null || squad.TransportHostSquadId.HasValue)
				continue;

			if (squad.Lifecycle == SquadLifecycleState.Draft && squad.UnitCount == 0)
				continue;

			if (m_HideDestroyed && squad.Lifecycle == SquadLifecycleState.Wiped)
				continue;

			CreateSquadMarker(squad);

			for (int j = 0; j < squad.Subgroups.Count; j++)
			{
				SubgroupDefinition subgroup = squad.Subgroups[j];
				for (int k = 0; k < subgroup.UnitIds.Count; k++)
					CreateUnitMarker(squad.Id, subgroup.UnitIds[k]);
			}
		}
	}

	private void ClearMarkers()
	{
		for (int i = 0; i < m_SquadMarkers.Count; i++)
		{
			if (m_SquadMarkers[i].Button != null)
				Destroy(m_SquadMarkers[i].Button.gameObject);
		}

		m_SquadMarkers.Clear();

		for (int i = 0; i < m_UnitMarkers.Count; i++)
		{
			if (m_UnitMarkers[i].Button != null)
				Destroy(m_UnitMarkers[i].Button.gameObject);
		}

		m_UnitMarkers.Clear();
	}

	private void CreateSquadMarker(SquadDefinition _squad)
	{
		Button button = CreateMarkerButton(
			_squad.DisplayNumber.ToString(),
			c_MarkerSizeSquad,
			() => SelectSquadFromUi(_squad.Id),
			InventoryUiTheme.TitleBar);
		SquadMarkerView view = new SquadMarkerView();
		view.SquadId = _squad.Id;
		view.HasVehicle = _squad.AssignedVehicle.HasValue;
		view.Button = button;
		view.Image = button.GetComponent<Image>();
		view.BaseColor = view.Image.color;
		view.Outline = EnsureOutline(view.Image);

		SquadMarkerHover hover = button.gameObject.AddComponent<SquadMarkerHover>();
		SquadId squadId = _squad.Id;
		hover.HoverChanged = hovering =>
		{
			if (hovering)
			{
				m_HoveredSquad = squadId;
			}
			else if (m_HoveredSquad == squadId)
			{
				m_HoveredSquad = default;
			}
		};

		m_SquadMarkers.Add(view);
	}

	private void CreateUnitMarker(SquadId _squadId, UnitId _unitId)
	{
		Button button = CreateMarkerButton(
			ResolveUnitInitial(_unitId),
			c_MarkerSizeUnit,
			() => SelectUnitFromUi(_unitId),
			InventoryUiTheme.UnitCellNormal);
		UnitMarkerView view = new UnitMarkerView();
		view.SquadId = _squadId;
		view.UnitId = _unitId;
		view.Button = button;
		view.Image = button.GetComponent<Image>();
		view.BaseColor = view.Image.color;
		view.Outline = EnsureOutline(view.Image);
		m_UnitMarkers.Add(view);
	}

	private Button CreateMarkerButton(string _label, float _size, Action _onClick, Color _color)
	{
		GameObject gameObject = CreateBackground("Marker", m_MarkerRoot, _color);
		SetLayout(gameObject, _size, _size, false, false);
		RectTransform rect = gameObject.transform as RectTransform;
		rect.anchorMin = new Vector2(0.5f, 0.5f);
		rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(_size, _size);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = gameObject.GetComponent<Image>();
		ColorBlock colors = button.colors;
		colors.highlightedColor = InventoryUiTheme.CellHover;
		colors.pressedColor = InventoryUiTheme.UnitCellSelected;
		button.colors = colors;
		if (_onClick != null)
			button.onClick.AddListener(() => _onClick());

		CreateTextStretch(gameObject.transform, _label, _size > 20f ? 10f : 7f, TextAlignmentOptions.Midline, InventoryUiTheme.PrimaryText);
		gameObject.SetActive(false);
		return button;
	}

	private void UpdateMarkerPositions()
	{
		Camera camera = Camera.main;
		if (camera == null)
			camera = FindAnyObjectByType<Camera>(FindObjectsInactive.Include);

		if (camera == null)
			return;

		for (int i = 0; i < m_SquadMarkers.Count; i++)
		{
			SquadMarkerView marker = m_SquadMarkers[i];
			if (!TryResolveSquadCentroid(marker.SquadId, out Vector3 world))
			{
				marker.Button.gameObject.SetActive(false);
				continue;
			}

			PositionMarker(marker.Button, camera, world + Vector3.up * 2.4f);
		}

		for (int i = 0; i < m_UnitMarkers.Count; i++)
		{
			UnitMarkerView marker = m_UnitMarkers[i];
			if (!ShouldShowUnitMarker(marker.SquadId)
			    || !TryResolveUnitPosition(marker.UnitId, out Vector3 world))
			{
				marker.Button.gameObject.SetActive(false);
				continue;
			}

			PositionMarker(marker.Button, camera, world + Vector3.up * 1.9f);
		}
	}

	private void PositionMarker(Button _button, Camera _camera, Vector3 _world)
	{
		Vector3 screen = _camera.WorldToScreenPoint(_world);
		bool visible = screen.z > 0f
		               && screen.x >= -20f && screen.x <= Screen.width + 20f
		               && screen.y >= -20f && screen.y <= Screen.height + 20f;

		_button.gameObject.SetActive(visible);
		if (!visible)
			return;

		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    m_MarkerRoot,
			    screen,
			    null,
			    out Vector2 local))
		{
			(_button.transform as RectTransform).anchoredPosition = local;
		}
	}

	private void UpdateMarkerVisuals()
	{
		SquadSelectionService selection = m_System.Selection;
		for (int i = 0; i < m_SquadMarkers.Count; i++)
		{
			SquadMarkerView marker = m_SquadMarkers[i];
			SquadSelectionState state = selection.GetSquadState(marker.SquadId);
			marker.CachedState = state;
			if (state == SquadSelectionState.Unavailable && marker.HasVehicle)
				state = SquadSelectionState.None;

			ApplyState(
				marker.Image,
				marker.Outline,
				marker.BaseColor,
				state,
				marker.Button);
		}

		for (int i = 0; i < m_UnitMarkers.Count; i++)
		{
			UnitMarkerView marker = m_UnitMarkers[i];
			ApplyState(
				marker.Image,
				marker.Outline,
				marker.BaseColor,
				selection.GetUnitState(marker.UnitId),
				marker.Button);
		}
	}

	private bool TryResolveSquadCentroid(SquadId _squadId, out Vector3 _centroid)
	{
		_centroid = Vector3.zero;
		SquadDefinition squad = m_System.Repository.GetSquad(_squadId);
		if (squad == null)
			return false;

		int count = 0;
		for (int i = 0; i < squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				if (!TryResolveUnitPosition(subgroup.UnitIds[j], out Vector3 position))
					continue;

				_centroid += position;
				count++;
			}
		}

		if (count == 0)
			return false;

		_centroid /= count;
		return true;
	}

	private static bool TryResolveUnitPosition(UnitId _unitId, out Vector3 _position)
	{
		_position = Vector3.zero;
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
			return false;

		_position = gameObject.transform.position;
		return true;
	}

	private string ResolveVehicleShortName(VehicleId _vehicleId)
	{
		if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
			return "M";

		string name = VehicleCellDisplayBinder.ResolveVehicleName(vehicle);
		if (string.IsNullOrWhiteSpace(name))
			name = vehicle.name;
		if (string.IsNullOrWhiteSpace(name))
			return "M";

		return name.Length > 5 ? name.Substring(0, 5) : name;
	}

	private string ResolveUnitInitial(UnitId _unitId)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
			return "?";

		UnitRosterDisplayState state = gameObject.GetComponent<UnitRosterDisplayState>();
		if (state == null)
			state = gameObject.GetComponentInChildren<UnitRosterDisplayState>(true);

		string name = state != null ? state.DisplayName : string.Empty;
		if (string.IsNullOrWhiteSpace(name))
			name = gameObject.name;

		return string.IsNullOrWhiteSpace(name)
			? "?"
			: name.Substring(0, 1);
	}

	private string ResolveUnitCallsign(UnitId _unitId)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
			return "Боец";

		UnitRosterDisplayState state = gameObject.GetComponent<UnitRosterDisplayState>();
		if (state == null)
			state = gameObject.GetComponentInChildren<UnitRosterDisplayState>(true);

		return state != null && !string.IsNullOrWhiteSpace(state.DisplayName)
			? state.DisplayName
			: "Боец";
	}

	private static string BuildUnitHoverDescription(UnitId _unitId, string _callsign)
	{
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) || unitRoot == null)
			return string.Empty;

		List<string> parts = new List<string>(3);
		string fullName = UnitCellDisplayBinder.ResolveUnitName(unitRoot);
		if (!string.IsNullOrWhiteSpace(fullName)
		    && !string.Equals(fullName, _callsign, StringComparison.OrdinalIgnoreCase))
			parts.Add(fullName);

		string rank = UnitCellDisplayBinder.ResolveRankName(unitRoot);
		if (!string.IsNullOrWhiteSpace(rank))
			parts.Add(rank);

		string preset = UnitCellDisplayBinder.ResolvePresetName(unitRoot);
		if (!string.IsNullOrWhiteSpace(preset))
			parts.Add(preset);

		return string.Join(" · ", parts);
	}

	private void Subscribe()
	{
		if (m_System == null)
			return;

		SquadCommandService commands = m_System.Commands;
		SquadSelectionService selection = m_System.Selection;
		if (commands == null || selection == null)
			return;

		commands.SquadChanged += HandleSquadChanged;
		selection.SelectionChanged += HandleSelectionChanged;
		m_System.UnitAvailabilityChanged += HandleUnitAvailabilityChanged;
	}

	private void Unsubscribe()
	{
		if (m_System == null)
			return;

		SquadCommandService commands = m_System.Commands;
		SquadSelectionService selection = m_System.Selection;
		if (commands != null)
			commands.SquadChanged -= HandleSquadChanged;
		if (selection != null)
			selection.SelectionChanged -= HandleSelectionChanged;
		m_System.UnitAvailabilityChanged -= HandleUnitAvailabilityChanged;
	}

	private void HandleSquadChanged(SquadChangedEvent _event)
	{
		if (_event.Kind == SquadChangeKind.TransportChanged
		    || _event.Kind == SquadChangeKind.VehicleSeatChanged
		    || _event.Kind == SquadChangeKind.VehicleAssignmentChanged)
		{
			RefreshAll();
			return;
		}

		if (_event.AffectedSquads.Count == 0)
		{
			RefreshAll();
			return;
		}

		SyncCards(_event.AffectedSquads);
		UpdateCardVisuals();
		RefreshMarkers();
		UpdateMarkerVisuals();
		EnsureSelectionVisible();
	}

	private void HandleSelectionChanged()
	{
		UpdateCardVisuals();
		UpdateMarkerVisuals();
		EnsureSelectionVisible();
	}

	private void HandleUnitAvailabilityChanged(UnitId _unitId, bool _available)
	{
		UpdateCardVisuals();
		UpdateMarkerVisuals();
	}

	private bool ShouldShowUnitMarker(SquadId _squadId)
	{
		if (m_System == null)
			return false;

		if (m_System.Rules.ShowUnitMapMarkers == UnitMarkerVisibility.Always)
			return true;

		if (m_HoveredSquad == _squadId)
			return true;

		for (int i = 0; i < m_SquadMarkers.Count; i++)
		{
			SquadMarkerView marker = m_SquadMarkers[i];
			if (marker.SquadId != _squadId)
				continue;

			return marker.CachedState == SquadSelectionState.Full
			       || marker.CachedState == SquadSelectionState.Partial;
		}

		return false;
	}

	private static int ReadDigit(Keyboard _keyboard)
	{
		if (_keyboard.digit1Key.wasPressedThisFrame) return 1;
		if (_keyboard.digit2Key.wasPressedThisFrame) return 2;
		if (_keyboard.digit3Key.wasPressedThisFrame) return 3;
		if (_keyboard.digit4Key.wasPressedThisFrame) return 4;
		if (_keyboard.digit5Key.wasPressedThisFrame) return 5;
		if (_keyboard.digit6Key.wasPressedThisFrame) return 6;
		if (_keyboard.digit7Key.wasPressedThisFrame) return 7;
		if (_keyboard.digit8Key.wasPressedThisFrame) return 8;
		if (_keyboard.digit9Key.wasPressedThisFrame) return 9;
		return 0;
	}

	private static Outline EnsureOutline(Image _image)
	{
		if (_image == null)
			return null;

		Outline outline = _image.GetComponent<Outline>();
		if (outline == null)
			outline = _image.gameObject.AddComponent<Outline>();
		outline.effectDistance = new Vector2(1f, -1f);
		outline.effectColor = new Color(0f, 0f, 0f, 0f);
		outline.useGraphicAlpha = true;
		return outline;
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

	private static Button CreateGhostButton(
		Transform _parent,
		string _label,
		string _name,
		float _width,
		float _height,
		Action _onClick)
	{
		GameObject gameObject = new GameObject(_name, typeof(RectTransform));
		gameObject.transform.SetParent(_parent, false);
		Image image = gameObject.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.color = new Color(0f, 0f, 0f, 0f);
		image.raycastTarget = true;
		SetLayout(gameObject, _width, _height, false, false);

		Button button = gameObject.AddComponent<Button>();
		button.targetGraphic = image;
		ApplyFlatButtonTint(button);

		if (_onClick != null)
			button.onClick.AddListener(() => _onClick());

		TMP_Text text = CreateTextStretch(
			gameObject.transform,
			_label,
			10f,
			TextAlignmentOptions.Midline,
			InventoryUiTheme.PrimaryText);
		if (text != null)
		{
			Outline outline = text.gameObject.GetComponent<Outline>();
			if (outline == null)
				outline = text.gameObject.AddComponent<Outline>();
			outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
			outline.effectDistance = new Vector2(1f, -1f);
			outline.useGraphicAlpha = true;
		}

		return button;
	}

	private static void ApplyFlatButtonTint(Button _button)
	{
		if (_button == null)
			return;

		ColorBlock colors = _button.colors;
		colors.normalColor = Color.white;
		colors.highlightedColor = Color.white;
		colors.selectedColor = Color.white;
		colors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
		colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
		_button.colors = colors;
	}

	private static TMP_Text CreateTextStretch(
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
		rect.offsetMin = new Vector2(1f, 0f);
		rect.offsetMax = new Vector2(-1f, 0f);
		return text;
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

	private sealed class CardView
	{
		public SquadId SquadId;
		public bool HasVehicle;
		public RectTransform Rect;
		public GameObject Body;
		public GameObject SelectionFrame;
		public Image[] SelectionFrameImages;
		public Button SquadButton;
		public Image SquadImage;
		public Color SquadBaseColor;
		public Outline SquadOutline;
		public GameObject NewSubgroupDrop;
		public CanvasGroup NewSubgroupGroup;
		public readonly List<RowView> Rows = new List<RowView>(2);
		public readonly List<SubgroupView> Subgroups = new List<SubgroupView>(6);
		public readonly List<UnitView> Units = new List<UnitView>(24);
		public readonly List<SquadCombatOverlayDropZone> Zones = new List<SquadCombatOverlayDropZone>(8);
	}

	private sealed class RowView
	{
		public Button Button;
		public Image Image;
		public Color BaseColor;
		public Outline Outline;
	}

	private sealed class SubgroupView
	{
		public SubgroupId Id;
		public Button Button;
		public Image Image;
		public Color BaseColor;
		public Outline Outline;
	}

	private sealed class UnitView
	{
		public UnitId Id;
		public Button Button;
		public Image Image;
		public Color BaseColor;
		public Outline Outline;
	}

	private sealed class SquadMarkerView
	{
		public SquadId SquadId;
		public bool HasVehicle;
		public SquadSelectionState CachedState;
		public Button Button;
		public Image Image;
		public Color BaseColor;
		public Outline Outline;
	}

	private sealed class UnitMarkerView
	{
		public SquadId SquadId;
		public UnitId UnitId;
		public Button Button;
		public Image Image;
		public Color BaseColor;
		public Outline Outline;
	}
}
