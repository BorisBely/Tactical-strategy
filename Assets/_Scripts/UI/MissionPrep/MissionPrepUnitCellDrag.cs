using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Drag юнита или машины Mission Prep: колонка ↔ колонка, юнит ↔ место машины.</summary>
[DisallowMultipleComponent]
public sealed class MissionPrepUnitCellDrag : MonoBehaviour,
	IBeginDragHandler,
	IDragHandler,
	IEndDragHandler,
	IInitializePotentialDragHandler,
	IPointerUpHandler
{
	#region Private Fields
	private const int c_DragVisualSortingOrder = 32000;

	[SerializeField] private MissionPrepUnitCellView m_Cell;
	private RectTransform m_DragVisual;
	private Canvas m_Canvas;
	private ScrollRect m_ParentScroll;
	private bool m_ScrollWasEnabled = true;
	private bool m_Dragging;
	private bool m_DropHandled;
	private bool m_SuppressNextClick;
	private bool m_ScrollDisabledForGesture;
	private Vector2 m_PotentialDragPosition;
	private Vector2 m_DragOffsetLocal;
	private GameObject m_VisualSource;
	private CanvasGroup m_SourceCanvasGroup;
	private float m_SourceAlpha = 1f;
	private bool m_SourceBlocksRaycasts = true;
	private CanvasGroup m_VisualSourceCanvasGroup;
	private float m_VisualSourceAlpha = 1f;
	private bool m_VisualSourceBlocksRaycasts = true;
	private MissionPrepVehicleSeatSlotView m_HighlightedSeat;
	private MissionPrepVehicleRosterBlock m_HighlightedVehicle;
	private IMissionPrepRosterDropTarget m_HighlightedColumn;
	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(32);
	#endregion

	#region Public Properties
	public GameObject UnitRoot => m_Cell != null ? m_Cell.BoundUnitRoot : null;
	public MissionPrepUnitCellView Cell => m_Cell;
	public bool IsDragging => m_Dragging;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (m_Cell == null)
			m_Cell = GetComponent<MissionPrepUnitCellView>() ?? GetComponentInParent<MissionPrepUnitCellView>();
	}

	private void OnDisable()
	{
		// If the seat cell is destroyed mid-drag, still restore scroll.
		if (m_Dragging)
			CleanupDrag(null);
	}
	#endregion

	#region Public Methods
	public void BindCell(MissionPrepUnitCellView _cell)
	{
		m_Cell = _cell;
		RestoreCellRaycasts();
	}

	public void BindVisualSource(GameObject _visualSource)
	{
		m_VisualSource = _visualSource;
	}

	public void NotifyDropAccepted()
	{
		m_DropHandled = true;
	}

	public bool ConsumeSuppressedClick()
	{
		bool suppress = m_SuppressNextClick;
		m_SuppressNextClick = false;
		return suppress;
	}
	#endregion

	#region Event Handlers
	public void OnInitializePotentialDrag(PointerEventData eventData)
	{
		if (eventData == null)
			return;

		// Keep the default threshold so a click can expand a vehicle without starting a drag.
		eventData.useDragThreshold = true;
		m_SuppressNextClick = false;
		m_PotentialDragPosition = eventData.position;
	}

	public void OnBeginDrag(PointerEventData eventData)
	{
		m_Dragging = false;
		m_DropHandled = false;

		if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
			return;

		if (m_Cell == null)
			m_Cell = GetComponent<MissionPrepUnitCellView>() ?? GetComponentInParent<MissionPrepUnitCellView>();

		bool canDragUnit = m_Cell != null && m_Cell.BoundUnitRoot != null && m_Cell.BoundVehicle == null;
		bool canDragVehicle = m_Cell != null && m_Cell.IsVehicleCell && !m_Cell.IsInsideSeatSlot;
		if (!canDragUnit && !canDragVehicle)
		{
			RestoreParentScroll();
			return;
		}

		m_Canvas = GetComponentInParent<Canvas>();
		if (m_Canvas != null && m_Canvas.rootCanvas != null)
			m_Canvas = m_Canvas.rootCanvas;
		if (m_Canvas == null)
		{
			RestoreParentScroll();
			return;
		}

		DisableParentScroll();
		DestroyDragVisual();
		m_DragVisual = CreateFullCellDragVisual();
		if (m_DragVisual == null)
		{
			RestoreParentScroll();
			return;
		}

		CaptureDragOffset(eventData);
		HideSourceCellPlaceholder();
		SquadDropHighlightVisual.ClearAll();
		MissionPrepVehicleSeatSlotView.ClearAllDropHighlights();
		MissionPrepVehicleRosterBlock.ClearAllDropHighlights();
		SquadDragHintController.Hide();

		m_Dragging = true;
		m_SuppressNextClick = true;
		SquadBoardDragContext.BeginCell(m_Cell);
		eventData.pointerDrag = gameObject;
		UpdateDragVisual(eventData);
	}

	public void OnDrag(PointerEventData eventData)
	{
		if (!m_Dragging)
			return;
		UpdateDragVisual(eventData);
	}

	public void OnEndDrag(PointerEventData eventData)
	{
		CleanupDrag(eventData);
	}

	public void OnPointerUp(PointerEventData eventData)
	{
		if (m_Dragging)
			return;

		RestoreParentScroll();
	}
	#endregion

	#region Private Methods
	private void CleanupDrag(PointerEventData eventData)
	{
		if (m_Dragging && !m_DropHandled && eventData != null)
			TryResolveDropByRaycast(eventData);

		ClearSeatDropHighlight();
		ClearVehicleDropHighlight();
		ClearColumnDropHighlight();
		SquadDropHighlightVisual.ClearAll();
		MissionPrepVehicleSeatSlotView.ClearAllDropHighlights();
		MissionPrepVehicleRosterBlock.ClearAllDropHighlights();
		MissionPrepRosterColumnDropZone.ClearAllHighlights();
		MissionPrepUnitUnassignDropZone.ClearAllHighlights();
		SquadDragHintController.Hide();
		RestoreSourceCellPlaceholder();
		DestroyDragVisual();
		RestoreParentScroll();
		SquadBoardDragContext.EndCell(m_Cell);
		m_Dragging = false;
		m_DropHandled = false;

		if (m_SuppressNextClick && eventData != null &&
		    (eventData.position - m_PotentialDragPosition).sqrMagnitude < 100f)
			m_SuppressNextClick = false;
	}

	private void HideSourceCellPlaceholder()
	{
		if (m_Cell == null)
			return;

		GameObject placeholder = m_VisualSource != null ? m_VisualSource : m_Cell.gameObject;
		m_VisualSourceCanvasGroup = GetOrAddCanvasGroup(placeholder);
		m_SourceCanvasGroup = GetOrAddCanvasGroup(m_Cell.gameObject);

		m_VisualSourceAlpha = m_VisualSourceCanvasGroup.alpha;
		m_VisualSourceBlocksRaycasts = m_VisualSourceCanvasGroup.blocksRaycasts;
		m_SourceAlpha = m_SourceCanvasGroup.alpha;
		m_SourceBlocksRaycasts = m_SourceCanvasGroup.blocksRaycasts;

		m_VisualSourceCanvasGroup.blocksRaycasts = false;
		m_SourceCanvasGroup.blocksRaycasts = false;
		m_SourceCanvasGroup.alpha = 1f;

		Button[] buttons = m_Cell.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] == null)
				continue;
			buttons[i].transition = Selectable.Transition.None;
			buttons[i].interactable = false;
		}

		m_Cell.SetHovered(false);
		m_Cell.SetDragSourcePlaceholder(true);
		if (placeholder != m_Cell.gameObject)
			m_VisualSourceCanvasGroup.alpha = 0.45f;
	}

	private void RestoreSourceCellPlaceholder()
	{
		if (m_VisualSourceCanvasGroup != null)
		{
			m_VisualSourceCanvasGroup.alpha = m_VisualSourceAlpha;
			m_VisualSourceCanvasGroup.blocksRaycasts = m_VisualSourceBlocksRaycasts;
			m_VisualSourceCanvasGroup = null;
		}

		if (m_SourceCanvasGroup != null)
		{
			m_SourceCanvasGroup.alpha = m_SourceAlpha;
			m_SourceCanvasGroup.blocksRaycasts = m_SourceBlocksRaycasts;
			m_SourceCanvasGroup = null;
		}

		RestoreCellRaycasts();

		if (m_Cell == null)
			return;

		m_Cell.SetDragSourcePlaceholder(false);

		Button[] buttons = m_Cell.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] == null)
				continue;
			buttons[i].transition = Selectable.Transition.None;
			buttons[i].interactable = m_Cell.InteractionEnabled;
		}
	}

	private void RestoreCellRaycasts()
	{
		if (m_Cell == null)
			return;

		CanvasGroup cellGroup = m_Cell.GetComponent<CanvasGroup>();
		if (cellGroup != null)
			cellGroup.blocksRaycasts = true;

		if (m_VisualSource == null || m_VisualSource == m_Cell.gameObject)
			return;

		CanvasGroup visualGroup = m_VisualSource.GetComponent<CanvasGroup>();
		if (visualGroup != null)
			visualGroup.blocksRaycasts = true;
	}

	private static CanvasGroup GetOrAddCanvasGroup(GameObject _host)
	{
		CanvasGroup group = _host.GetComponent<CanvasGroup>();
		if (group == null)
			group = _host.AddComponent<CanvasGroup>();
		return group;
	}

	private void UpdateDropHighlights(PointerEventData eventData)
	{
		if (eventData == null || EventSystem.current == null)
		{
			ClearSeatDropHighlight();
			ClearVehicleDropHighlight();
			ClearColumnDropHighlight();
			return;
		}

		// One raycast per drag frame; seat/vehicle/column are resolved from the same hits.
		s_RaycastBuffer.Clear();
		EventSystem.current.RaycastAll(eventData, s_RaycastBuffer);

		bool isUnitCell = m_Cell != null && m_Cell.BoundUnitRoot != null && !m_Cell.IsVehicleCell;
		MissionPrepVehicleSeatSlotView seat = isUnitCell ? ResolveSeatFromHits() : null;
		MissionPrepVehicleRosterBlock vehicle = isUnitCell && seat == null
			? ResolveVehicleFromHits()
			: null;
		if (vehicle != null && !vehicle.HasEmptySeat())
			vehicle = null;

		ApplySeatDropHighlight(seat);
		ApplyVehicleDropHighlight(vehicle);
		IMissionPrepRosterDropTarget column = ResolveColumnFromHits(seat, vehicle);
		ApplyColumnDropHighlight(column);
		if (seat != null || vehicle != null || column == null)
			SquadDragHintController.Hide();
	}

	private void ApplySeatDropHighlight(MissionPrepVehicleSeatSlotView _seat)
	{
		if (_seat == m_HighlightedSeat)
			return;

		if (m_HighlightedSeat != null)
			m_HighlightedSeat.SetDragHighlight(false, true);

		m_HighlightedSeat = _seat;
		if (m_HighlightedSeat != null)
		{
			GameObject unitRoot = UnitRoot;
			bool valid = unitRoot != null && m_HighlightedSeat.CanAcceptUnitPreview(unitRoot);
			m_HighlightedSeat.SetDragHighlight(true, valid);
		}
	}

	private void ApplyVehicleDropHighlight(MissionPrepVehicleRosterBlock _vehicle)
	{
		if (_vehicle == m_HighlightedVehicle)
			return;

		if (m_HighlightedVehicle != null)
			m_HighlightedVehicle.SetDropHighlight(false);

		m_HighlightedVehicle = _vehicle;
		if (m_HighlightedVehicle != null)
		{
			GameObject unitRoot = UnitRoot;
			bool valid = unitRoot != null && m_HighlightedVehicle.CanAcceptUnitPreview(unitRoot);
			m_HighlightedVehicle.SetDropHighlight(valid);
		}
	}

	private void ApplyColumnDropHighlight(IMissionPrepRosterDropTarget _column)
	{
		if (_column == m_HighlightedColumn)
			return;

		m_HighlightedColumn?.SetDragHighlight(false, true);
		m_HighlightedColumn = _column;
		if (m_HighlightedColumn == null)
			return;

		if (m_HighlightedColumn is MissionPrepSquadBoardDropZone boardZone)
		{
			SquadDragHintController.Hide();
			SquadDropPreviewState state = boardZone.PreviewCellState(m_Cell);
			boardZone.SetDragHighlightState(true, state);
			return;
		}

		m_HighlightedColumn.SetDragHighlight(true, m_HighlightedColumn.CanAcceptPreview(m_Cell));
	}

	private void ClearSeatDropHighlight()
	{
		if (m_HighlightedSeat != null)
		{
			m_HighlightedSeat.SetDragHighlight(false, true);
			m_HighlightedSeat = null;
		}
	}

	private void ClearVehicleDropHighlight()
	{
		if (m_HighlightedVehicle != null)
		{
			m_HighlightedVehicle.SetDropHighlight(false);
			m_HighlightedVehicle = null;
		}
	}

	private void ClearColumnDropHighlight()
	{
		if (m_HighlightedColumn != null)
		{
			m_HighlightedColumn.SetDragHighlight(false, true);
			m_HighlightedColumn = null;
		}
	}

	private MissionPrepVehicleSeatSlotView ResolveSeatFromHits()
	{
		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (!IsValidDragHit(hit))
				continue;

			MissionPrepVehicleSeatSlotView seat = hit.GetComponentInParent<MissionPrepVehicleSeatSlotView>();
			if (seat != null && seat.OccupiedCell != m_Cell)
				return seat;
		}

		return null;
	}

	private MissionPrepVehicleRosterBlock ResolveVehicleFromHits()
	{
		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (!IsValidDragHit(hit))
				continue;

			if (hit.GetComponentInParent<MissionPrepVehicleSeatSlotView>() != null)
				continue;

			MissionPrepVehicleRosterBlock vehicle = hit.GetComponentInParent<MissionPrepVehicleRosterBlock>();
			if (vehicle != null)
				return vehicle;
		}

		return null;
	}

	private IMissionPrepRosterDropTarget ResolveColumnFromHits(
		MissionPrepVehicleSeatSlotView _seat,
		MissionPrepVehicleRosterBlock _vehicle)
	{
		if (m_Cell == null)
			return null;

		if (m_Cell.BoundUnitRoot != null)
		{
			if (_seat != null)
				return null;

			if (!m_Cell.IsVehicleCell && _vehicle != null && _vehicle.HasEmptySeat())
				return null;
		}

		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (!IsValidDragHit(hit))
				continue;

			MissionPrepSquadBoardDropZone boardZone = ResolveBoardZone(hit, out bool blocked);
			if (blocked)
				return null;
			if (boardZone != null)
				return boardZone;
		}

		return null;
	}

	private MissionPrepSquadBoardDropZone ResolveBoardZone(GameObject _hit, out bool _blocked)
	{
		_blocked = false;
		if (_hit == null)
			return null;

		Transform current = _hit.transform;
		while (current != null)
		{
			if (current.GetComponent<MissionPrepTransportDropZone>() != null)
			{
				_blocked = true;
				return null;
			}

			MissionPrepSquadBoardDropZone boardZone = current.GetComponent<MissionPrepSquadBoardDropZone>();
			if (boardZone != null)
			{
				if (boardZone.OwnsCell(m_Cell))
				{
					_blocked = true;
					return null;
				}

				return boardZone;
			}

			current = current.parent;
		}

		return null;
	}

	private bool IsValidDragHit(GameObject _hit)
	{
		if (_hit == null)
			return false;

		if (m_DragVisual != null && _hit.transform.IsChildOf(m_DragVisual))
			return false;

		if (m_Cell != null && _hit.transform.IsChildOf(m_Cell.transform))
			return false;

		return true;
	}

	private void TryResolveDropByRaycast(PointerEventData eventData)
	{
		if (m_Cell == null || EventSystem.current == null)
			return;

		s_RaycastBuffer.Clear();
		EventSystem.current.RaycastAll(eventData, s_RaycastBuffer);

		bool isOccupiedSeatCopy = m_Cell.IsInsideSeatSlot;
		GameObject unitRoot = UnitRoot;
		bool staticBoardDrag = SquadBoardDragContext.IsUnitOrVehicleCellDragActive;

		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (hit == null)
				continue;

			if (m_DragVisual != null && hit.transform.IsChildOf(m_DragVisual))
				continue;

			if (!staticBoardDrag && !isOccupiedSeatCopy && unitRoot != null && !m_Cell.IsVehicleCell)
			{
				MissionPrepVehicleSeatSlotView seat = hit.GetComponentInParent<MissionPrepVehicleSeatSlotView>();
				if (seat != null && seat.OccupiedCell != m_Cell)
				{
					if (seat.TryAcceptUnit(unitRoot))
						m_DropHandled = true;
					return;
				}

				MissionPrepVehicleRosterBlock vehicle = hit.GetComponentInParent<MissionPrepVehicleRosterBlock>();
				if (vehicle != null)
				{
					if (vehicle.TryAcceptUnit(unitRoot))
						m_DropHandled = true;
					return;
				}
			}

			if (!staticBoardDrag && isOccupiedSeatCopy && unitRoot != null)
			{
				MissionPrepVehicleSeatSlotView seat = hit.GetComponentInParent<MissionPrepVehicleSeatSlotView>();
				if (seat != null && seat.OccupiedCell != m_Cell)
				{
					if (seat.TryAcceptUnit(unitRoot))
						m_DropHandled = true;
					return;
				}

				MissionPrepVehicleRosterBlock vehicle = hit.GetComponentInParent<MissionPrepVehicleRosterBlock>();
				if (vehicle != null)
				{
					if (vehicle.TryAcceptUnit(unitRoot))
						m_DropHandled = true;
					return;
				}
			}

			MissionPrepSquadBoardDropZone boardZone = ResolveBoardZone(hit, out bool blocked);
			if (blocked)
				return;
			if (boardZone == null)
				continue;
			if (staticBoardDrag && !SquadBoardDragContext.IsTargetAllowed(boardZone))
				return;

			if (boardZone.TryAccept(m_Cell))
				m_DropHandled = true;

			return;
		}
	}

	private RectTransform CreateFullCellDragVisual()
	{
		RectTransform sourceRt = m_Cell.transform as RectTransform;
		if (sourceRt == null)
			return null;

		GameObject cloneGo = Instantiate(m_Cell.gameObject, m_Canvas.transform, false);
		cloneGo.name = "UnitCellDragVisual";
		cloneGo.SetActive(true);
		StripCloneBehaviours(cloneGo);

		CanvasGroup group = cloneGo.GetComponent<CanvasGroup>();
		if (group == null)
			group = cloneGo.AddComponent<CanvasGroup>();
		group.blocksRaycasts = false;
		group.interactable = false;
		group.alpha = 0.92f;

		if (!cloneGo.TryGetComponent(out Canvas overlay))
			overlay = cloneGo.AddComponent<Canvas>();
		overlay.renderMode = m_Canvas.renderMode;
		overlay.worldCamera = m_Canvas.worldCamera;
		overlay.overrideSorting = true;
		overlay.sortingOrder = c_DragVisualSortingOrder;
		if (cloneGo.TryGetComponent(out GraphicRaycaster raycaster))
			Destroy(raycaster);

		RectTransform visualRt = cloneGo.transform as RectTransform;
		visualRt.SetAsLastSibling();
		visualRt.anchorMin = new Vector2(0.5f, 0.5f);
		visualRt.anchorMax = new Vector2(0.5f, 0.5f);
		visualRt.pivot = new Vector2(0.5f, 0.5f);
		visualRt.sizeDelta = sourceRt.rect.size;
		if (visualRt.sizeDelta.x < 8f || visualRt.sizeDelta.y < 8f)
			visualRt.sizeDelta = new Vector2(InventoryUiTheme.UnitCellWidth, InventoryUiTheme.UnitCellHeight);
		visualRt.localScale = Vector3.one;
		visualRt.localRotation = Quaternion.identity;

		LayoutElement layout = cloneGo.GetComponent<LayoutElement>();
		if (layout == null)
			layout = cloneGo.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;

		LayoutRebuilder.ForceRebuildLayoutImmediate(visualRt);
		return visualRt;
	}

	private void AddDragCountLabel(GameObject _visual)
	{
		if (_visual == null || m_Cell == null || m_Cell.BoundUnitRoot == null)
			return;

		IMissionPrepUnitDragPayload payload = m_Cell.GetComponent<IMissionPrepUnitDragPayload>();
		if (payload == null)
			return;

		UnitId cellUnitId = UnitPersistentId.EnsureFor(m_Cell.BoundUnitRoot);
		int count = payload.ResolveCount(cellUnitId);
		if (count <= 1)
			return;

		GameObject labelGo = new GameObject("DragCount", typeof(RectTransform));
		labelGo.transform.SetParent(_visual.transform, false);
		RectTransform rect = labelGo.transform as RectTransform;
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 0f);
		rect.anchoredPosition = new Vector2(-4f, 4f);
		rect.sizeDelta = new Vector2(28f, 20f);

		TextMeshProUGUI text = labelGo.AddComponent<TextMeshProUGUI>();
		text.text = count.ToString();
		text.fontSize = 14f;
		text.alignment = TextAlignmentOptions.Midline;
		text.color = Color.white;
		text.raycastTarget = false;
	}
	private static void StripCloneBehaviours(GameObject _clone)
	{
		MissionPrepVehicleRosterBlock[] blocks = _clone.GetComponentsInChildren<MissionPrepVehicleRosterBlock>(true);
		for (int i = 0; i < blocks.Length; i++)
		{
			if (blocks[i] == null)
				continue;
			blocks[i].enabled = false;
			Destroy(blocks[i]);
		}

		MissionPrepUnitCellDrag[] drags = _clone.GetComponentsInChildren<MissionPrepUnitCellDrag>(true);
		for (int i = 0; i < drags.Length; i++)
		{
			if (drags[i] == null)
				continue;
			drags[i].enabled = false;
			Destroy(drags[i]);
		}

		Button[] buttons = _clone.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] == null)
				continue;
			buttons[i].enabled = false;
			buttons[i].interactable = false;
		}

		Graphic[] graphics = _clone.GetComponentsInChildren<Graphic>(true);
		for (int i = 0; i < graphics.Length; i++)
		{
			if (graphics[i] != null)
				graphics[i].raycastTarget = false;
		}
	}

	private void DestroyDragVisual()
	{
		if (m_DragVisual == null)
			return;

		Destroy(m_DragVisual.gameObject);
		m_DragVisual = null;
	}

	private void DisableParentScroll()
	{
		if (m_ScrollDisabledForGesture)
			return;

		if (m_ParentScroll == null)
			m_ParentScroll = GetComponentInParent<ScrollRect>();

		if (m_ParentScroll == null)
			return;

		m_ScrollWasEnabled = m_ParentScroll.enabled;
		m_ParentScroll.enabled = false;
		m_ScrollDisabledForGesture = true;
	}

	private void RestoreParentScroll()
	{
		if (m_ParentScroll != null)
		{
			m_ParentScroll.enabled = m_ScrollWasEnabled;
			m_ParentScroll = null;
		}

		m_ScrollDisabledForGesture = false;
	}

	private Camera GetDragCamera(PointerEventData eventData)
	{
		if (m_Canvas == null || m_Canvas.renderMode == RenderMode.ScreenSpaceOverlay)
			return null;

		return eventData != null && eventData.pressEventCamera != null
			? eventData.pressEventCamera
			: m_Canvas.worldCamera;
	}

	/// <summary>
	/// Запоминает точку захвата относительно ячейки: визуал ставится в позицию
	/// исходной ячейки, затем считается смещение от курсора до этой позиции.
	/// </summary>
	private void CaptureDragOffset(PointerEventData eventData)
	{
		if (m_DragVisual == null || m_Canvas == null || eventData == null)
		{
			m_DragOffsetLocal = Vector2.zero;
			return;
		}

		RectTransform sourceRect = m_Cell != null ? m_Cell.transform as RectTransform : null;
		if (sourceRect != null)
			m_DragVisual.position = sourceRect.position;

		RectTransform canvasRect = m_Canvas.transform as RectTransform;
		if (canvasRect != null &&
		    RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    canvasRect,
			    eventData.pressPosition,
			    GetDragCamera(eventData),
			    out Vector2 pressLocal))
		{
			m_DragOffsetLocal = (Vector2)m_DragVisual.localPosition - pressLocal;
			return;
		}

		m_DragOffsetLocal = Vector2.zero;
	}

	private void UpdateDragVisual(PointerEventData eventData)
	{
		if (m_DragVisual == null || eventData == null || m_Canvas == null)
			return;

		m_DragVisual.SetAsLastSibling();

		RectTransform canvasRect = m_Canvas.transform as RectTransform;
		if (canvasRect != null &&
		    RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    canvasRect,
			    eventData.position,
			    GetDragCamera(eventData),
			    out Vector2 pointerLocal))
		{
			m_DragVisual.localPosition = new Vector3(
				pointerLocal.x + m_DragOffsetLocal.x,
				pointerLocal.y + m_DragOffsetLocal.y,
				m_DragVisual.localPosition.z);
		}
	}
	#endregion
}
