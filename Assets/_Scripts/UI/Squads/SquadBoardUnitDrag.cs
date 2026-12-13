using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadBoardUnitDrag : MonoBehaviour,
	IBeginDragHandler,
	IDragHandler,
	IEndDragHandler,
	IInitializePotentialDragHandler,
	ISquadDragSource
{
	private const int c_DragSortingOrder = 32000;

	private UnitId m_SourceUnitId;
	private Func<UnitId, IReadOnlyList<UnitId>> m_ResolveUnits;
	private Func<UnitId, GameObject> m_ResolveVisualSource;
	private readonly List<UnitId> m_Units = new List<UnitId>(4);
	private RectTransform m_SourceRect;
	private Canvas m_Canvas;
	private RectTransform m_DragVisual;
	private bool m_Dragging;
	private bool m_DropHandled;
	private bool m_SuppressClick;
	private ISquadDropTarget m_HighlightedZone;

	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(24);

	public UnitId UnitId => m_SourceUnitId;
	public IReadOnlyList<UnitId> DraggedUnits => m_Units;

	public void Configure(MissionPrepSquadBoardController _board, UnitId _unitId)
	{
		Configure(_unitId);
		m_ResolveVisualSource = _board != null ? _board.ResolveDragVisualSource : null;
	}

	public void Configure(UnitId _unitId)
	{
		m_SourceUnitId = _unitId;
		m_ResolveUnits = null;
		m_ResolveVisualSource = null;
		m_SourceRect = transform as RectTransform;
	}

	public void Configure(UnitId _unitId, Func<UnitId, IReadOnlyList<UnitId>> _resolveUnits)
	{
		m_SourceUnitId = _unitId;
		m_ResolveUnits = _resolveUnits;
		m_ResolveVisualSource = null;
		m_SourceRect = transform as RectTransform;
	}

	public void NotifyDropAccepted()
	{
		m_DropHandled = true;
	}

	public bool ConsumeSuppressedClick()
	{
		bool suppressed = m_SuppressClick;
		m_SuppressClick = false;
		return suppressed;
	}

	public void OnInitializePotentialDrag(PointerEventData _eventData)
	{
		if (_eventData != null)
			_eventData.useDragThreshold = true;
	}

	public void OnBeginDrag(PointerEventData _eventData)
	{
		if (_eventData == null || m_SourceUnitId.IsEmpty)
			return;

		ResolveDraggedUnits();
		if (m_Units.Count == 0)
			return;

		m_Canvas = GetComponentInParent<Canvas>();
		if (m_Canvas != null && m_Canvas.rootCanvas != null)
			m_Canvas = m_Canvas.rootCanvas;

		if (m_Canvas == null)
			return;

		m_Dragging = true;
		m_DropHandled = false;
		m_SuppressClick = true;
		CreateDragVisual();
		_eventData.pointerDrag = gameObject;
		UpdateDragVisual(_eventData);
		UpdateHighlight(_eventData);
		EscapeInputRouter.Push(this, HandleEscapeBack);
	}

	private void ResolveDraggedUnits()
	{
		m_Units.Clear();
		if (m_ResolveUnits == null)
		{
			if (!m_SourceUnitId.IsEmpty)
				m_Units.Add(m_SourceUnitId);
			return;
		}

		IReadOnlyList<UnitId> resolved = m_ResolveUnits(m_SourceUnitId);
		if (resolved == null)
			return;

		for (int i = 0; i < resolved.Count; i++)
		{
			UnitId unitId = resolved[i];
			if (!unitId.IsEmpty && !m_Units.Contains(unitId))
				m_Units.Add(unitId);
		}
	}

	public void OnDrag(PointerEventData _eventData)
	{
		if (!m_Dragging)
			return;

		UpdateDragVisual(_eventData);
		UpdateHighlight(_eventData);
	}

	public void OnEndDrag(PointerEventData _eventData)
	{
		if (m_Dragging && !m_DropHandled && _eventData != null)
		{
			ISquadDropTarget zone = ResolveZone(_eventData);
			if (zone != null && zone.TryAcceptUnits(m_Units))
				m_DropHandled = true;
		}

		ClearHighlight();
		SquadDragHintController.Hide();
		DestroyDragVisual();
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
	}

	private void OnDisable()
	{
		ClearHighlight();
		SquadDragHintController.Hide();
		DestroyDragVisual();
		m_Dragging = false;
		EscapeInputRouter.Remove(this);
	}

	private bool HandleEscapeBack()
	{
		if (!m_Dragging)
			return false;

		ClearHighlight();
		SquadDragHintController.Hide();
		DestroyDragVisual();
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
		return true;
	}

	private void CreateDragVisual()
	{
		if (m_SourceRect == null)
			return;

		GameObject visualSource = null;
		if (m_ResolveVisualSource != null)
			visualSource = m_ResolveVisualSource(m_SourceUnitId);

		GameObject template = visualSource != null ? visualSource : gameObject;
		bool fullCell = visualSource != null;
		GameObject clone = Instantiate(template, m_Canvas.transform, false);
		clone.name = fullCell ? "SquadBoardUnitCellDragVisual" : "SquadBoardUnitDragVisual";
		clone.SetActive(true);

		StripDragVisualBehaviours(clone);

		CanvasGroup group = clone.GetComponent<CanvasGroup>();
		if (group == null)
			group = clone.AddComponent<CanvasGroup>();
		group.blocksRaycasts = false;
		group.interactable = false;
		group.alpha = 0.9f;

		Canvas canvas = clone.GetComponent<Canvas>();
		if (canvas == null)
			canvas = clone.AddComponent<Canvas>();
		canvas.overrideSorting = true;
		canvas.sortingOrder = c_DragSortingOrder;

		GraphicRaycaster raycaster = clone.GetComponent<GraphicRaycaster>();
		if (raycaster != null)
			Destroy(raycaster);

		LayoutElement layout = clone.GetComponent<LayoutElement>();
		if (layout == null)
			layout = clone.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;
		if (fullCell)
		{
			layout.minWidth = 0f;
			layout.minHeight = 0f;
			layout.preferredWidth = 0f;
			layout.preferredHeight = 0f;
		}

		m_DragVisual = clone.transform as RectTransform;
		if (m_DragVisual == null)
			return;

		m_DragVisual.SetAsLastSibling();
		m_DragVisual.anchorMin = new Vector2(0.5f, 0.5f);
		m_DragVisual.anchorMax = new Vector2(0.5f, 0.5f);
		m_DragVisual.pivot = new Vector2(0.5f, 0.5f);
		m_DragVisual.sizeDelta = fullCell
			? ResolveFullCellVisualSize(template)
			: m_SourceRect.rect.size;
		m_DragVisual.localScale = Vector3.one;
		m_DragVisual.localRotation = Quaternion.identity;
		AddDragCountLabel(m_DragVisual.gameObject);
	}

	private static Vector2 ResolveFullCellVisualSize(GameObject _template)
	{
		RectTransform rect = _template != null ? _template.transform as RectTransform : null;
		if (rect != null && rect.rect.width >= 8f && rect.rect.height >= 8f)
			return rect.rect.size;

		return new Vector2(InventoryUiTheme.UnitCellWidth, InventoryUiTheme.UnitCellHeight);
	}

	private static void StripDragVisualBehaviours(GameObject _clone)
	{
		if (_clone == null)
			return;

		SquadBoardUnitDrag[] boardDrags = _clone.GetComponentsInChildren<SquadBoardUnitDrag>(true);
		for (int i = 0; i < boardDrags.Length; i++)
		{
			if (boardDrags[i] != null)
				Destroy(boardDrags[i]);
		}

		MissionPrepUnitCellDrag[] cellDrags = _clone.GetComponentsInChildren<MissionPrepUnitCellDrag>(true);
		for (int i = 0; i < cellDrags.Length; i++)
		{
			if (cellDrags[i] != null)
				Destroy(cellDrags[i]);
		}

		SquadContextMenuTrigger[] menuTriggers = _clone.GetComponentsInChildren<SquadContextMenuTrigger>(true);
		for (int i = 0; i < menuTriggers.Length; i++)
		{
			if (menuTriggers[i] != null)
				Destroy(menuTriggers[i]);
		}

		Button[] buttons = _clone.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] == null)
				continue;

			buttons[i].interactable = false;
			buttons[i].transition = Selectable.Transition.None;
		}

		Graphic[] graphics = _clone.GetComponentsInChildren<Graphic>(true);
		for (int i = 0; i < graphics.Length; i++)
		{
			if (graphics[i] != null)
				graphics[i].raycastTarget = false;
		}
	}

	private void AddDragCountLabel(GameObject _visual)
	{
		if (_visual == null || m_Units.Count <= 1)
			return;

		GameObject labelGo = new GameObject("DragCount", typeof(RectTransform));
		labelGo.transform.SetParent(_visual.transform, false);
		RectTransform rect = labelGo.transform as RectTransform;
		rect.anchorMin = new Vector2(1f, 0f);
		rect.anchorMax = new Vector2(1f, 0f);
		rect.pivot = new Vector2(1f, 0f);
		rect.anchoredPosition = new Vector2(-3f, 3f);
		rect.sizeDelta = new Vector2(24f, 18f);

		TextMeshProUGUI text = labelGo.AddComponent<TextMeshProUGUI>();
		text.text = m_Units.Count.ToString();
		text.fontSize = 12f;
		text.alignment = TextAlignmentOptions.Midline;
		text.color = Color.white;
		text.raycastTarget = false;
	}

	private void UpdateDragVisual(PointerEventData _eventData)
	{
		if (m_DragVisual == null || _eventData == null)
			return;

		RectTransform canvasRect = m_Canvas.transform as RectTransform;
		if (canvasRect == null)
			return;

		if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    canvasRect,
			    _eventData.position,
			    _eventData.pressEventCamera,
			    out Vector2 localPoint))
		{
			m_DragVisual.anchoredPosition = localPoint;
		}
	}

	private void UpdateHighlight(PointerEventData _eventData)
	{
		ISquadDropTarget zone = ResolveZone(_eventData);
		if (zone == m_HighlightedZone)
			return;

		m_HighlightedZone?.SetDragHighlight(false, true);
		m_HighlightedZone = zone;
		if (m_HighlightedZone != null)
		{
			m_HighlightedZone.SetDragHighlight(true, m_HighlightedZone.CanAcceptUnitsPreview(m_Units));
		}
		else
		{
			SquadDragHintController.Hide();
		}
	}

	private void ClearHighlight()
	{
		if (m_HighlightedZone != null)
		{
			m_HighlightedZone.SetDragHighlight(false, true);
			m_HighlightedZone = null;
		}

		SquadDragHintController.Hide();
	}

	private ISquadDropTarget ResolveZone(PointerEventData _eventData)
	{
		if (_eventData == null || EventSystem.current == null)
			return null;

		s_RaycastBuffer.Clear();
		EventSystem.current.RaycastAll(_eventData, s_RaycastBuffer);

		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (hit == null)
				continue;
			if (m_DragVisual != null && hit.transform.IsChildOf(m_DragVisual))
				continue;

			ISquadDropTarget zone = ResolveDropTarget(hit);
			if (zone != null)
				return zone;
		}

		return null;
	}

	private static ISquadDropTarget ResolveDropTarget(GameObject _hit)
	{
		if (_hit == null)
			return null;

		MonoBehaviour[] behaviours = _hit.GetComponentsInParent<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is ISquadDropTarget target)
				return target;
		}

		return null;
	}

	private void DestroyDragVisual()
	{
		if (m_DragVisual != null)
			Destroy(m_DragVisual.gameObject);

		m_DragVisual = null;
	}
}
