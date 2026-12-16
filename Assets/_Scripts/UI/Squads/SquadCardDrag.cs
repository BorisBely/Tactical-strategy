using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public interface ISquadCardDropTarget
{
	bool TryAcceptSquad(SquadId _squadId);
	bool CanAcceptSquadPreview(SquadId _squadId);
	void SetDragHighlight(bool _active, bool _valid);
}

[DisallowMultipleComponent]
public sealed class SquadCardDrag : MonoBehaviour,
	IBeginDragHandler,
	IDragHandler,
	IEndDragHandler,
	IInitializePotentialDragHandler
{
	private const int c_DragSortingOrder = 32000;

	private SquadId m_SquadId;
	private RectTransform m_SourceRect;
	private RectTransform m_VisualSource;
	private Canvas m_Canvas;
	private RectTransform m_DragVisual;
	private Vector2 m_DragOffsetLocal;
	private bool m_Dragging;
	private bool m_DropHandled;
	private bool m_SuppressClick;
	private ISquadCardDropTarget m_HighlightedZone;
	private CanvasGroup m_SourceGroup;
	private float m_SourceAlpha = 1f;
	private bool m_SourceBlocksRaycasts = true;
	private bool m_SourceInteractable = true;

	private static readonly List<RaycastResult> s_RaycastBuffer = new List<RaycastResult>(32);

	public SquadId DraggedSquadId => m_SquadId;

	public void Configure(SquadId _squadId, RectTransform _visualSource = null)
	{
		m_SquadId = _squadId;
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
		if (_eventData == null || m_SquadId.IsEmpty)
			return;
		if (_eventData.button != PointerEventData.InputButton.Left)
			return;

		m_Canvas = GetComponentInParent<Canvas>();
		if (m_Canvas != null && m_Canvas.rootCanvas != null)
			m_Canvas = m_Canvas.rootCanvas;
		if (m_Canvas == null)
			return;

		m_DropHandled = false;
		CreateDragVisual();
		if (m_DragVisual == null)
			return;

		m_Dragging = true;
		m_SuppressClick = true;
		SquadDropHighlightVisual.ClearAll();
		MissionPrepVehicleSeatSlotView.ClearAllDropHighlights();
		MissionPrepVehicleRosterBlock.ClearAllDropHighlights();
		SquadDragHintController.Hide();
		_eventData.pointerDrag = gameObject;
		CaptureDragOffset(_eventData);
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
			ISquadCardDropTarget zone = ResolveZone(_eventData);
			zone?.TryAcceptSquad(m_SquadId);
		}

		CleanupDrag();
	}

	private void OnDisable()
	{
		CancelDrag();
	}

	private void CancelDrag()
	{
		CleanupDrag();
		m_DropHandled = false;
	}

	private bool HandleEscapeBack()
	{
		if (!m_Dragging)
			return false;

		CancelDrag();
		return true;
	}

	private void CleanupDrag()
	{
		ClearHighlight();
		DestroyDragVisual();
		RestoreSource();
		m_Dragging = false;
		m_DropHandled = false;
		EscapeInputRouter.Remove(this);
	}

	private void CreateDragVisual()
	{
		RectTransform visualSource = m_VisualSource != null ? m_VisualSource : m_SourceRect;
		if (visualSource == null)
			return;

		Vector2 sourceSize = visualSource.rect.size;
		if (sourceSize.x < 8f || sourceSize.y < 8f)
			return;

		GameObject clone = Instantiate(visualSource.gameObject, m_Canvas.transform, false);
		clone.name = "SquadCardDragVisual";
		clone.SetActive(true);
		StripDragVisualBehaviours(clone);

		CanvasGroup group = clone.GetComponent<CanvasGroup>();
		if (group == null)
			group = clone.AddComponent<CanvasGroup>();
		group.blocksRaycasts = false;
		group.interactable = false;
		group.alpha = 0.94f;

		Canvas canvas = clone.GetComponent<Canvas>();
		if (canvas == null)
			canvas = clone.AddComponent<Canvas>();
		canvas.overrideSorting = true;
		canvas.sortingOrder = c_DragSortingOrder;

		GraphicRaycaster raycaster = clone.GetComponent<GraphicRaycaster>();
		if (raycaster != null)
			Destroy(raycaster);

		// The clone is positioned manually. A root ContentSizeFitter combined with
		// zero LayoutElement preferences collapses only its background while children
		// keep overflowing, so the ghost must retain the measured source rectangle.
		ContentSizeFitter fitter = clone.GetComponent<ContentSizeFitter>();
		if (fitter != null)
			fitter.enabled = false;

		LayoutElement layout = clone.GetComponent<LayoutElement>();
		if (layout == null)
			layout = clone.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;
		layout.minWidth = -1f;
		layout.minHeight = -1f;
		layout.preferredWidth = -1f;
		layout.preferredHeight = -1f;
		layout.flexibleWidth = 0f;
		layout.flexibleHeight = 0f;

		m_DragVisual = clone.transform as RectTransform;
		if (m_DragVisual == null)
		{
			Destroy(clone);
			return;
		}

		m_DragVisual.SetAsLastSibling();
		m_DragVisual.anchorMin = new Vector2(0.5f, 0.5f);
		m_DragVisual.anchorMax = new Vector2(0.5f, 0.5f);
		m_DragVisual.pivot = new Vector2(0.5f, 0.5f);
		m_DragVisual.sizeDelta = sourceSize;
		m_DragVisual.localScale = Vector3.one;
		m_DragVisual.localRotation = Quaternion.identity;

		Canvas.ForceUpdateCanvases();
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_DragVisual);
		m_DragVisual.sizeDelta = sourceSize;
		DimSource(visualSource);
	}

	private void DimSource(RectTransform _visualSource)
	{
		m_SourceGroup = _visualSource.GetComponent<CanvasGroup>();
		if (m_SourceGroup == null)
			m_SourceGroup = _visualSource.gameObject.AddComponent<CanvasGroup>();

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

		SquadCardDrag[] cardDrags = _clone.GetComponentsInChildren<SquadCardDrag>(true);
		for (int i = 0; i < cardDrags.Length; i++)
		{
			if (cardDrags[i] != null)
				Destroy(cardDrags[i]);
		}

		SquadBoardUnitDrag[] unitDrags = _clone.GetComponentsInChildren<SquadBoardUnitDrag>(true);
		for (int i = 0; i < unitDrags.Length; i++)
		{
			if (unitDrags[i] != null)
				Destroy(unitDrags[i]);
		}

		SquadSubgroupDrag[] subgroupDrags = _clone.GetComponentsInChildren<SquadSubgroupDrag>(true);
		for (int i = 0; i < subgroupDrags.Length; i++)
		{
			if (subgroupDrags[i] != null)
				Destroy(subgroupDrags[i]);
		}

		MissionPrepUnitCellDrag[] cellDrags = _clone.GetComponentsInChildren<MissionPrepUnitCellDrag>(true);
		for (int i = 0; i < cellDrags.Length; i++)
		{
			if (cellDrags[i] != null)
				Destroy(cellDrags[i]);
		}

		MissionPrepSquadBoardDropZone[] boardZones =
			_clone.GetComponentsInChildren<MissionPrepSquadBoardDropZone>(true);
		for (int i = 0; i < boardZones.Length; i++)
		{
			if (boardZones[i] != null)
				Destroy(boardZones[i]);
		}

		MissionPrepTransportDropZone[] transportZones =
			_clone.GetComponentsInChildren<MissionPrepTransportDropZone>(true);
		for (int i = 0; i < transportZones.Length; i++)
		{
			if (transportZones[i] != null)
				Destroy(transportZones[i]);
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

	private Camera GetDragCamera(PointerEventData _eventData)
	{
		if (m_Canvas == null || m_Canvas.renderMode == RenderMode.ScreenSpaceOverlay)
			return null;

		return _eventData != null && _eventData.pressEventCamera != null
			? _eventData.pressEventCamera
			: m_Canvas.worldCamera;
	}

	private void CaptureDragOffset(PointerEventData _eventData)
	{
		if (m_DragVisual == null || m_Canvas == null || _eventData == null)
		{
			m_DragOffsetLocal = Vector2.zero;
			return;
		}

		RectTransform sourceRect = m_VisualSource != null ? m_VisualSource : m_SourceRect;
		if (sourceRect != null)
			m_DragVisual.position = sourceRect.position;

		RectTransform canvasRect = m_Canvas.transform as RectTransform;
		if (canvasRect != null
		    && RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    canvasRect,
			    _eventData.pressPosition,
			    GetDragCamera(_eventData),
			    out Vector2 pressLocal))
		{
			m_DragOffsetLocal = (Vector2)m_DragVisual.localPosition - pressLocal;
			return;
		}

		m_DragOffsetLocal = Vector2.zero;
	}

	private void UpdateDragVisual(PointerEventData _eventData)
	{
		if (m_DragVisual == null || m_Canvas == null || _eventData == null)
			return;

		m_DragVisual.SetAsLastSibling();

		RectTransform canvasRect = m_Canvas.transform as RectTransform;
		if (canvasRect != null
		    && RectTransformUtility.ScreenPointToLocalPointInRectangle(
			    canvasRect,
			    _eventData.position,
			    GetDragCamera(_eventData),
			    out Vector2 pointerLocal))
		{
			m_DragVisual.localPosition = new Vector3(
				pointerLocal.x + m_DragOffsetLocal.x,
				pointerLocal.y + m_DragOffsetLocal.y,
				m_DragVisual.localPosition.z);
		}
	}

	private void DestroyDragVisual()
	{
		if (m_DragVisual != null)
			Destroy(m_DragVisual.gameObject);

		m_DragVisual = null;
	}

	private void UpdateHighlight(PointerEventData _eventData)
	{
		ISquadCardDropTarget zone = ResolveZone(_eventData);
		if (zone == m_HighlightedZone)
			return;

		ClearHighlight();
		m_HighlightedZone = zone;
		if (m_HighlightedZone != null)
			m_HighlightedZone.SetDragHighlight(true, m_HighlightedZone.CanAcceptSquadPreview(m_SquadId));
		else
			SquadDragHintController.Hide();
	}

	private void ClearHighlight()
	{
		if (m_HighlightedZone != null)
		{
			m_HighlightedZone.SetDragHighlight(false, true);
			m_HighlightedZone = null;
		}

		SquadDropHighlightVisual.ClearAll();
		SquadDragHintController.Hide();
	}

	private ISquadCardDropTarget ResolveZone(PointerEventData _eventData)
	{
		if (_eventData == null || EventSystem.current == null)
			return null;

		s_RaycastBuffer.Clear();
		EventSystem.current.RaycastAll(_eventData, s_RaycastBuffer);
		for (int i = 0; i < s_RaycastBuffer.Count; i++)
		{
			GameObject hit = s_RaycastBuffer[i].gameObject;
			if (hit == null || IsDragHit(hit.transform))
				continue;

			MonoBehaviour[] behaviours = hit.GetComponentsInParent<MonoBehaviour>(true);
			for (int j = 0; j < behaviours.Length; j++)
			{
				if (behaviours[j] is ISquadCardDropTarget target)
					return target;
			}
		}

		return null;
	}

	private bool IsDragHit(Transform _hit)
	{
		if (_hit == null)
			return true;
		if (m_DragVisual != null && _hit.IsChildOf(m_DragVisual))
			return true;
		if (m_SourceRect != null && _hit.IsChildOf(m_SourceRect))
			return true;
		return m_VisualSource != null && _hit.IsChildOf(m_VisualSource);
	}

	public static SquadCardDrag ResolveDragSource(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		// OnBeginDrag replaces pointerDrag with the card root. Do not search parents:
		// unit and subgroup drags live below this root and must not be mistaken for it.
		return _eventData.pointerDrag.GetComponent<SquadCardDrag>();
	}
}
