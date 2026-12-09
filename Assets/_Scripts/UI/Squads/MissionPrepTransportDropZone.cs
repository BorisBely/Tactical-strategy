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
	private Image m_Background;
	private Color m_NormalColor = Color.white;
	private static readonly Color s_ValidColor = new Color(0.3f, 0.55f, 0.38f, 1f);
	private static readonly Color s_InvalidColor = new Color(0.8f, 0.25f, 0.2f, 1f);

	public void Configure(Func<SquadId, bool> _accept, Func<SquadId, bool> _preview = null)
	{
		m_Accept = _accept;
		m_Preview = _preview;
		m_Fallback = GetComponentInParent<MissionPrepSquadBoardDropZone>();
		m_Background = GetComponent<Image>();
		if (m_Background != null)
			m_NormalColor = m_Background.color;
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
		if (m_Background == null)
			return;

		m_Background.color = _active
			? (_valid ? s_ValidColor : s_InvalidColor)
			: m_NormalColor;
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
}
