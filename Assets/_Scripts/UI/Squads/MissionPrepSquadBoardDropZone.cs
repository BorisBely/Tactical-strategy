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
	private Func<MissionPrepUnitCellView, bool> m_PreviewCell;
	private Func<UnitId, bool> m_PreviewUnit;
	private Image m_Background;
	private Color m_NormalColor = Color.white;
	private Color m_ActiveColor = new Color(0.3f, 0.55f, 0.38f, 1f);
	private Color m_InvalidColor = new Color(0.8f, 0.25f, 0.2f, 1f);
	private bool m_Highlighted;

	public void Configure(
		Func<MissionPrepUnitCellView, bool> _acceptCell,
		Func<UnitId, bool> _acceptUnit = null,
		Func<MissionPrepUnitCellView, bool> _ownsCell = null,
		Func<MissionPrepUnitCellView, bool> _previewCell = null,
		Func<UnitId, bool> _previewUnit = null)
	{
		m_AcceptCell = _acceptCell;
		m_AcceptUnit = _acceptUnit;
		m_OwnsCell = _ownsCell;
		m_PreviewCell = _previewCell;
		m_PreviewUnit = _previewUnit;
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

	public bool CanAcceptPreview(MissionPrepUnitCellView _cell)
	{
		return m_PreviewCell != null ? m_PreviewCell(_cell) : m_AcceptCell != null;
	}

	public bool CanAcceptUnitPreview(UnitId _unitId)
	{
		return m_PreviewUnit != null ? m_PreviewUnit(_unitId) : m_AcceptUnit != null;
	}

	public void SetDragHighlight(bool _active, bool _valid)
	{
		m_Highlighted = _active;
		if (m_Background == null)
			return;

		m_Background.color = _active
			? (_valid ? m_ActiveColor : m_InvalidColor)
			: m_NormalColor;
	}

	public void OnDrop(PointerEventData _eventData)
	{
		SquadBoardUnitDrag unitDrag = ResolveUnitDrag(_eventData);
		if (unitDrag != null && TryAcceptUnit(unitDrag.UnitId))
		{
			unitDrag.NotifyDropAccepted();
			SetDragHighlight(false, true);
			return;
		}

		MissionPrepUnitCellDrag cellDrag = ResolveCellDrag(_eventData);
		if (cellDrag != null && TryAccept(cellDrag.Cell))
		{
			cellDrag.NotifyDropAccepted();
			SetDragHighlight(false, true);
		}
	}

	public void OnPointerEnter(PointerEventData _eventData)
	{
		if (_eventData == null || !_eventData.dragging)
			return;

		bool valid = true;
		SquadBoardUnitDrag unitDrag = ResolveUnitDrag(_eventData);
		if (unitDrag != null)
		{
			valid = CanAcceptUnitPreview(unitDrag.UnitId);
		}
		else
		{
			MissionPrepUnitCellDrag cellDrag = ResolveCellDrag(_eventData);
			if (cellDrag != null)
				valid = CanAcceptPreview(cellDrag.Cell);
		}

		SetDragHighlight(true, valid);
	}

	public void OnPointerExit(PointerEventData _eventData)
	{
		SetDragHighlight(false, true);
	}

	private void OnDisable()
	{
		SetDragHighlight(false, true);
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
