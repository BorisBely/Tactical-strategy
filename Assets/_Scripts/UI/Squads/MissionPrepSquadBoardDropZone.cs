using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepSquadBoardDropZone : MonoBehaviour,
	IMissionPrepRosterDropTarget,
	IDropHandler,
	IPointerEnterHandler,
	IPointerExitHandler
{
	private Func<MissionPrepUnitCellView, bool> m_AcceptCell;
	private Func<UnitId, bool> m_AcceptUnit;
	private Func<MissionPrepUnitCellView, bool> m_OwnsCell;
	private Image m_Background;
	private Color m_NormalColor = Color.white;
	private Color m_ActiveColor = new Color(0.3f, 0.55f, 0.38f, 1f);
	private bool m_Highlighted;

	public void Configure(
		Func<MissionPrepUnitCellView, bool> _acceptCell,
		Func<UnitId, bool> _acceptUnit = null,
		Func<MissionPrepUnitCellView, bool> _ownsCell = null)
	{
		m_AcceptCell = _acceptCell;
		m_AcceptUnit = _acceptUnit;
		m_OwnsCell = _ownsCell;
		m_Background = GetComponent<Image>();
		if (m_Background != null)
			m_NormalColor = m_Background.color;
	}

	public bool TryAccept(MissionPrepUnitCellView _cell)
	{
		return m_AcceptCell != null && m_AcceptCell(_cell);
	}

	public bool TryAcceptUnit(UnitId _unitId)
	{
		return m_AcceptUnit != null && m_AcceptUnit(_unitId);
	}

	public bool OwnsCell(MissionPrepUnitCellView _cell)
	{
		return m_OwnsCell != null && m_OwnsCell(_cell);
	}

	public void SetDragHighlight(bool _active)
	{
		m_Highlighted = _active;
		if (m_Background == null)
			return;

		m_Background.color = _active ? m_ActiveColor : m_NormalColor;
	}

	public void OnDrop(PointerEventData _eventData)
	{
		SquadBoardUnitDrag unitDrag = ResolveUnitDrag(_eventData);
		if (unitDrag != null && TryAcceptUnit(unitDrag.UnitId))
		{
			unitDrag.NotifyDropAccepted();
			SetDragHighlight(false);
			return;
		}

		MissionPrepUnitCellDrag cellDrag = ResolveCellDrag(_eventData);
		if (cellDrag != null && TryAccept(cellDrag.Cell))
		{
			cellDrag.NotifyDropAccepted();
			SetDragHighlight(false);
		}
	}

	public void OnPointerEnter(PointerEventData _eventData)
	{
		if (_eventData == null || !_eventData.dragging)
			return;

		if (m_Background != null)
			m_Background.color = m_ActiveColor;
		m_Highlighted = true;
	}

	public void OnPointerExit(PointerEventData _eventData)
	{
		SetDragHighlight(false);
	}

	private void OnDisable()
	{
		SetDragHighlight(false);
	}

	private static SquadBoardUnitDrag ResolveUnitDrag(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		SquadBoardUnitDrag drag = _eventData.pointerDrag.GetComponent<SquadBoardUnitDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInParent<SquadBoardUnitDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInChildren<SquadBoardUnitDrag>(true);
		return drag;
	}

	private static MissionPrepUnitCellDrag ResolveCellDrag(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		MissionPrepUnitCellDrag drag = _eventData.pointerDrag.GetComponent<MissionPrepUnitCellDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInParent<MissionPrepUnitCellDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInChildren<MissionPrepUnitCellDrag>(true);
		return drag;
	}
}
