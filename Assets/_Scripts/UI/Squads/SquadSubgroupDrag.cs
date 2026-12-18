using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadSubgroupDrag : MonoBehaviour,
	IBeginDragHandler,
	IDragHandler,
	IEndDragHandler,
	IInitializePotentialDragHandler,
	ISquadSubgroupDragSource
{
	private const int c_DragSortingOrder = 32000;

	private SubgroupId m_SubgroupId;
	private RectTransform m_SourceRect;
	private RectTransform m_VisualSource;
	private Canvas m_Canvas;
	private RectTransform m_DragVisual;
	private bool m_Dragging;
	private bool m_DropHandled;
	private bool m_SuppressClick;
	private ISquadSubgroupDropTarget m_HighlightedZone;

	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(24);

	public SubgroupId DraggedSubgroupId => m_SubgroupId;
	public Action<bool> DragActiveChanged { get; set; }

	public void Configure(SquadId _sourceSquadId, SubgroupId _subgroupId)
	{
		Configure(_sourceSquadId, _subgroupId, null);
	}

	public void Configure(SquadId _sourceSquadId, SubgroupId _subgroupId, RectTransform _visualSource)
	{
		m_SubgroupId = _subgroupId;
		m_SourceRect = transform as RectTransform;
		m_VisualSource = _visualSource;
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
		if (_eventData == null || m_SubgroupId.IsEmpty)
			return;
		if (_eventData.button != PointerEventData.InputButton.Left)
			return;

		m_Canvas = GetComponentInParent<Canvas>();
		if (m_Canvas != null && m_Canvas.rootCanvas != null)
			m_Canvas = m_Canvas.rootCanvas;
		if (m_Canvas == null)
			return;

		m_Dragging = true;
		m_DropHandled = false;
		m_SuppressClick = true;
		NotifyDragActiveChanged(true);
		SquadDropHighlightVisual.ClearAll();
		SquadDragHintController.Hide();
		CreateDragVisual();
		_eventData.pointerDrag = gameObject;
		UpdateDragVisual(_eventData);
		UpdateHighlight(_eventData);
		EscapeInputRouter.Push(this, HandleEscapeBack);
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
			ISquadSubgroupDropTarget zone = ResolveZone(_eventData);
			if (zone != null && zone.TryAcceptSubgroup(m_SubgroupId))
				m_DropHandled = true;
		}

		ClearHighlight();
		DestroyDragVisual();
		if (m_Dragging)
			NotifyDragActiveChanged(false);
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
	}

	private void OnDisable()
	{
		ClearHighlight();
		DestroyDragVisual();
		if (m_Dragging)
			NotifyDragActiveChanged(false);
		m_Dragging = false;
		EscapeInputRouter.Remove(this);
	}

	private bool HandleEscapeBack()
	{
		if (!m_Dragging)
			return false;

		ClearHighlight();
		DestroyDragVisual();
		NotifyDragActiveChanged(false);
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
		return true;
	}

	private void NotifyDragActiveChanged(bool _active)
	{
		Action<bool> handler = DragActiveChanged;
		if (handler != null)
			handler(_active);
	}

	private void CreateDragVisual()
	{
		RectTransform visualSource = m_VisualSource != null ? m_VisualSource : m_SourceRect;
		if (visualSource == null)
			return;

		GameObject template = m_VisualSource != null ? m_VisualSource.gameObject : gameObject;
		GameObject clone = Instantiate(template, m_Canvas.transform, false);
		clone.name = "SquadSubgroupDragVisual";
		clone.SetActive(true);

		SquadSubgroupDrag cloneDrag = clone.GetComponent<SquadSubgroupDrag>();
		if (cloneDrag != null)
			Destroy(cloneDrag);

		SquadBoardUnitDrag[] unitDrags = clone.GetComponentsInChildren<SquadBoardUnitDrag>(true);
		for (int i = 0; i < unitDrags.Length; i++)
		{
			if (unitDrags[i] != null)
				Destroy(unitDrags[i]);
		}

		SquadContextMenuTrigger[] triggers = clone.GetComponentsInChildren<SquadContextMenuTrigger>(true);
		for (int i = 0; i < triggers.Length; i++)
		{
			if (triggers[i] != null)
				Destroy(triggers[i]);
		}

		Button[] buttons = clone.GetComponentsInChildren<Button>(true);
		for (int i = 0; i < buttons.Length; i++)
		{
			if (buttons[i] != null)
				Destroy(buttons[i]);
		}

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

		m_DragVisual = clone.transform as RectTransform;
		if (m_DragVisual == null)
			return;

		m_DragVisual.SetAsLastSibling();
		m_DragVisual.anchorMin = new Vector2(0.5f, 0.5f);
		m_DragVisual.anchorMax = new Vector2(0.5f, 0.5f);
		m_DragVisual.pivot = new Vector2(0.5f, 0.5f);
		m_DragVisual.sizeDelta = visualSource.rect.size;
		m_DragVisual.localScale = Vector3.one;
		m_DragVisual.localRotation = Quaternion.identity;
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
		ISquadSubgroupDropTarget zone = ResolveZone(_eventData);
		if (zone == m_HighlightedZone)
			return;

		ClearCurrentZoneHighlight();
		m_HighlightedZone = zone;
		if (m_HighlightedZone == null)
		{
			SquadDragHintController.Hide();
			return;
		}

		if (m_HighlightedZone is MissionPrepSquadBoardDropZone boardZone)
		{
			SquadDragHintController.Hide();
			SquadDropPreviewState state = boardZone.PreviewSubgroupState(m_SubgroupId);
			boardZone.SetDragHighlightState(true, state);
			return;
		}

		SquadDragHintController.Hide();
		m_HighlightedZone.SetDragHighlight(
			true,
			m_HighlightedZone.CanAcceptSubgroupPreview(m_SubgroupId));
	}

	private void ClearCurrentZoneHighlight()
	{
		if (m_HighlightedZone == null)
			return;

		m_HighlightedZone.SetDragHighlight(false, true);
		m_HighlightedZone = null;
	}

	private void ClearHighlight()
	{
		ClearCurrentZoneHighlight();
		SquadDropHighlightVisual.ClearAll();
		SquadDragHintController.Hide();
	}

	private ISquadSubgroupDropTarget ResolveZone(PointerEventData _eventData)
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
			if (m_SourceRect != null && hit.transform.IsChildOf(m_SourceRect))
				continue;

			ISquadSubgroupDropTarget zone = ResolveDropTarget(hit);
			if (zone != null)
				return zone;
		}

		return null;
	}

	private static ISquadSubgroupDropTarget ResolveDropTarget(GameObject _hit)
	{
		MonoBehaviour[] behaviours = _hit.GetComponentsInParent<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is ISquadSubgroupDropTarget target)
			{
				if (target is MissionPrepSquadBoardDropZone boardZone && !boardZone.SupportsSubgroupDrop)
					continue;
				if (target is SquadCombatOverlayDropZone overlayZone && !overlayZone.SupportsSubgroupDrop)
					continue;
				return target;
			}
		}

		return null;
	}

	private void DestroyDragVisual()
	{
		if (m_DragVisual != null)
			Destroy(m_DragVisual.gameObject);
		m_DragVisual = null;
	}

	public static SquadSubgroupDrag ResolveDragSource(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		return _eventData.pointerDrag.GetComponent<SquadSubgroupDrag>();
	}
}
