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
	private readonly List<UnitId> m_Units = new List<UnitId>(4);
	private RectTransform m_SourceRect;
	private Canvas m_Canvas;
	private RectTransform m_DragVisual;
	private bool m_Dragging;
	private bool m_DropHandled;
	private bool m_SuppressClick;
	private bool m_IsMissionPrepBoardDrag;
	private ISquadDropTarget m_HighlightedZone;
	private ScrollRect m_ParentScroll;
	private bool m_ScrollWasEnabled = true;
	private CanvasGroup m_SourceGroup;
	private float m_SourceAlpha = 1f;
	private bool m_SourceBlocksRaycasts = true;
	private bool m_SourceInteractable = true;

	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(24);

	public UnitId UnitId => m_SourceUnitId;
	public IReadOnlyList<UnitId> DraggedUnits => m_Units;
	public Action<bool> DragActiveChanged { get; set; }

	public void Configure(MissionPrepSquadBoardController _board, UnitId _unitId)
	{
		Configure(_unitId);
		m_IsMissionPrepBoardDrag = _board != null;
	}

	public void Configure(UnitId _unitId)
	{
		m_SourceUnitId = _unitId;
		m_ResolveUnits = null;
		m_IsMissionPrepBoardDrag = false;
		m_SourceRect = transform as RectTransform;
	}

	public void Configure(UnitId _unitId, Func<UnitId, IReadOnlyList<UnitId>> _resolveUnits)
	{
		m_SourceUnitId = _unitId;
		m_ResolveUnits = _resolveUnits;
		m_IsMissionPrepBoardDrag = false;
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
		if (_eventData.button != PointerEventData.InputButton.Left)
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
		NotifyDragActiveChanged(true);
		SquadDropHighlightVisual.ClearAll();
		MissionPrepVehicleSeatSlotView.ClearAllDropHighlights();
		MissionPrepVehicleRosterBlock.ClearAllDropHighlights();
		SquadDragHintController.Hide();
		DisableParentScroll();
		CreateDragVisual();
		DimSource();
		if (m_IsMissionPrepBoardDrag)
			SquadBoardDragContext.BeginUnit(m_SourceUnitId);
		_eventData.pointerDrag = gameObject;
		UpdateDragVisual(_eventData);
		if (!m_IsMissionPrepBoardDrag)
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
		if (!m_IsMissionPrepBoardDrag)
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
		RestoreSource();
		RestoreParentScroll();
		if (m_IsMissionPrepBoardDrag)
			SquadBoardDragContext.EndUnit(m_SourceUnitId);
		if (m_Dragging)
			NotifyDragActiveChanged(false);
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
	}

	private void OnDisable()
	{
		ClearHighlight();
		SquadDragHintController.Hide();
		DestroyDragVisual();
		RestoreSource();
		RestoreParentScroll();
		if (m_IsMissionPrepBoardDrag)
			SquadBoardDragContext.EndUnit(m_SourceUnitId);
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
		SquadDragHintController.Hide();
		DestroyDragVisual();
		RestoreSource();
		RestoreParentScroll();
		if (m_IsMissionPrepBoardDrag)
			SquadBoardDragContext.EndUnit(m_SourceUnitId);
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
		if (m_SourceRect == null)
			return;

		GameObject clone = Instantiate(gameObject, m_Canvas.transform, false);
		clone.name = "SquadBoardUnitDragVisual";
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

		m_DragVisual = clone.transform as RectTransform;
		if (m_DragVisual == null)
			return;

		m_DragVisual.SetAsLastSibling();
		m_DragVisual.anchorMin = new Vector2(0.5f, 0.5f);
		m_DragVisual.anchorMax = new Vector2(0.5f, 0.5f);
		m_DragVisual.pivot = new Vector2(0.5f, 0.5f);
		Vector2 visualSize = m_SourceRect.rect.size;
		if (visualSize.x < 8f || visualSize.y < 8f)
			visualSize = new Vector2(44f, 44f);
		m_DragVisual.sizeDelta = visualSize;
		m_DragVisual.localScale = Vector3.one;
		m_DragVisual.localRotation = Quaternion.identity;
		AddDragCountLabel(m_DragVisual.gameObject);
	}

	private void DisableParentScroll()
	{
		if (m_ParentScroll != null)
			return;

		m_ParentScroll = GetComponentInParent<ScrollRect>();
		if (m_ParentScroll == null)
			return;

		m_ScrollWasEnabled = m_ParentScroll.enabled;
		m_ParentScroll.enabled = false;
	}

	private void RestoreParentScroll()
	{
		if (m_ParentScroll != null)
		{
			m_ParentScroll.enabled = m_ScrollWasEnabled;
			m_ParentScroll = null;
		}
	}

	private void DimSource()
	{
		m_SourceGroup = gameObject.GetComponent<CanvasGroup>();
		if (m_SourceGroup == null)
			m_SourceGroup = gameObject.AddComponent<CanvasGroup>();

		m_SourceAlpha = m_SourceGroup.alpha;
		m_SourceBlocksRaycasts = m_SourceGroup.blocksRaycasts;
		m_SourceInteractable = m_SourceGroup.interactable;
		m_SourceGroup.alpha = m_SourceAlpha * 0.35f;
		m_SourceGroup.blocksRaycasts = false;
		m_SourceGroup.interactable = false;
	}

	private void RestoreSource()
	{
		if (m_SourceGroup == null)
			return;

		m_SourceGroup.alpha = m_SourceAlpha;
		m_SourceGroup.blocksRaycasts = m_SourceBlocksRaycasts;
		m_SourceGroup.interactable = m_SourceInteractable;
		m_SourceGroup = null;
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

		MissionPrepSquadBoardDropZone[] boardZones =
			_clone.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < boardZones.Length; i++)
		{
			if (boardZones[i] == null)
				continue;
			boardZones[i].enabled = false;
			Destroy(boardZones[i]);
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
			SquadDropPreviewState state = boardZone.PreviewUnitsState(m_Units);
			boardZone.SetDragHighlightState(true, state);
			return;
		}

		SquadDragHintController.Hide();
		m_HighlightedZone.SetDragHighlight(true, m_HighlightedZone.CanAcceptUnitsPreview(m_Units));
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
		MissionPrepVehicleSeatSlotView.ClearAllDropHighlights();
		MissionPrepVehicleRosterBlock.ClearAllDropHighlights();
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
			if (m_SourceRect != null && hit.transform.IsChildOf(m_SourceRect))
				continue;

			ISquadDropTarget zone = ResolveDropTarget(hit, out bool blocked);
			if (blocked)
				return null;
			if (zone == null)
				continue;
			if (SquadBoardDragContext.IsUnitOrVehicleCellDragActive
			    && (!(zone is UnityEngine.Object targetObject)
			        || !SquadBoardDragContext.IsTargetAllowed(targetObject)))
				return null;
			return zone;
		}

		return null;
	}

	private static ISquadDropTarget ResolveDropTarget(GameObject _hit, out bool _blocked)
	{
		_blocked = false;
		if (_hit == null)
			return null;

		MonoBehaviour[] behaviours = _hit.GetComponentsInParent<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is MissionPrepTransportDropZone)
			{
				_blocked = true;
				return null;
			}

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
