using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepTransportDropZone : MonoBehaviour,
	ISquadCardDropTarget,
	IDropHandler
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

		SquadDropHighlightVisual.Apply(
			m_HighlightOverlay,
			_active,
			_valid ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid);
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
		SquadDropHighlightVisual.ClearAll();
		if (TryAcceptSquad(drag.DraggedSquadId))
			drag.NotifyDropAccepted();
	}

	private void OnDisable()
	{
		SetDragHighlight(false, true);
	}
}
