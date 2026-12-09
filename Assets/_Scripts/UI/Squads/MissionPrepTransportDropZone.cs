using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepTransportDropZone : MonoBehaviour,
	ISquadCardDropTarget,
	IDropHandler,
	IPointerEnterHandler,
	IPointerExitHandler
{
	private Func<SquadId, bool> m_Accept;
	private Func<SquadId, bool> m_Preview;
	private MissionPrepSquadBoardDropZone m_Fallback;
	private Image m_HighlightOverlay;

	public void Configure(Func<SquadId, bool> _accept, Func<SquadId, bool> _preview = null)
	{
		m_Accept = _accept;
		m_Preview = _preview;
		m_Fallback = GetComponentInParent<MissionPrepSquadBoardDropZone>();
		m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);
	}

	public bool TryAcceptSquad(SquadId _squadId)
	{
		return m_Accept != null && m_Accept(_squadId);
	}

	public bool CanAcceptSquadPreview(SquadId _squadId)
	{
		return m_Preview != null ? m_Preview(_squadId) : m_Accept != null;
	}

	public void SetDragHighlight(bool _active, bool _valid)
	{
		if (_active && m_HighlightOverlay == null)
			m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);

		SquadDropHighlightVisual.Apply(m_HighlightOverlay, _active, _valid);
	}

	public void OnDrop(PointerEventData _eventData)
	{
		SquadCardDrag drag = SquadCardDrag.ResolveDragSource(_eventData);
		if (drag == null)
		{
			m_Fallback?.OnDrop(_eventData);
			return;
		}

		SquadDragHintController.Hide();
		if (TryAcceptSquad(drag.DraggedSquadId))
		{
			drag.NotifyDropAccepted();
			SetDragHighlight(false, true);
		}
	}

	public void OnPointerEnter(PointerEventData _eventData)
	{
		if (_eventData == null || !_eventData.dragging)
			return;

		SquadCardDrag drag = SquadCardDrag.ResolveDragSource(_eventData);
		if (drag != null)
		{
			SetDragHighlight(true, CanAcceptSquadPreview(drag.DraggedSquadId));
			return;
		}

		m_Fallback?.OnPointerEnter(_eventData);
	}

	public void OnPointerExit(PointerEventData _eventData)
	{
		SetDragHighlight(false, true);
		m_Fallback?.OnPointerExit(_eventData);
	}

	private void OnDisable()
	{
		SetDragHighlight(false, true);
	}
}
