using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionPrepSquadBoardDropZone : MonoBehaviour,
	IMissionPrepRosterDropTarget,
	ISquadDropTarget,
	ISquadSubgroupDropTarget,
	IDropHandler,
	IPointerEnterHandler,
	IPointerExitHandler
{
	private Func<MissionPrepUnitCellView, bool> m_AcceptCell;
	private Func<UnitId, bool> m_AcceptUnit;
	private Func<SubgroupId, bool> m_AcceptSubgroup;
	private Func<MissionPrepUnitCellView, bool> m_OwnsCell;
	private Func<MissionPrepUnitCellView, bool> m_PreviewCell;
	private Func<UnitId, bool> m_PreviewUnit;
	private Func<SubgroupId, bool> m_PreviewSubgroup;
	private Image m_Background;
	private Color m_NormalColor = Color.white;
	private Color m_ActiveColor = new Color(0.3f, 0.55f, 0.38f, 1f);
	private Color m_InvalidColor = new Color(0.8f, 0.25f, 0.2f, 1f);
	private bool m_Highlighted;
	private Image m_InsertionLine;
	private Image m_HighlightOverlay;

	private const string c_HighlightOverlayName = "SquadDropHighlightOverlay";
	private static readonly Color s_ValidOverlayColor = new Color(0.3f, 0.55f, 0.38f, 0.3f);
	private static readonly Color s_InvalidOverlayColor = new Color(0.8f, 0.25f, 0.2f, 0.26f);

	public void Configure(
		Func<MissionPrepUnitCellView, bool> _acceptCell,
		Func<UnitId, bool> _acceptUnit = null,
		Func<MissionPrepUnitCellView, bool> _ownsCell = null,
		Func<MissionPrepUnitCellView, bool> _previewCell = null,
		Func<UnitId, bool> _previewUnit = null,
		Func<SubgroupId, bool> _acceptSubgroup = null,
		Func<SubgroupId, bool> _previewSubgroup = null)
	{
		m_AcceptCell = _acceptCell;
		m_AcceptUnit = _acceptUnit;
		m_AcceptSubgroup = _acceptSubgroup;
		m_OwnsCell = _ownsCell;
		m_PreviewCell = _previewCell;
		m_PreviewUnit = _previewUnit;
		m_PreviewSubgroup = _previewSubgroup;
		EnsureInsertionLine();
		EnsureHighlightOverlay();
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

	public bool TryAcceptUnits(IReadOnlyList<UnitId> _units)
	{
		if (_units == null || _units.Count != 1)
			return false;

		return TryAcceptUnit(_units[0]);
	}

	public bool CanAcceptUnitsPreview(IReadOnlyList<UnitId> _units)
	{
		if (_units == null || _units.Count != 1)
			return false;

		return CanAcceptUnitPreview(_units[0]);
	}

	public bool TryAcceptSubgroup(SubgroupId _subgroupId)
	{
		return m_AcceptSubgroup != null && m_AcceptSubgroup(_subgroupId);
	}

	public bool CanAcceptSubgroupPreview(SubgroupId _subgroupId)
	{
		return m_PreviewSubgroup != null ? m_PreviewSubgroup(_subgroupId) : m_AcceptSubgroup != null;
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
		if (m_Background != null)
		{
			m_Background.color = _active
				? (_valid ? m_ActiveColor : m_InvalidColor)
				: m_NormalColor;
		}

		EnsureHighlightOverlay();
		if (m_HighlightOverlay != null)
		{
			if (_active)
				m_HighlightOverlay.color = _valid ? s_ValidOverlayColor : s_InvalidOverlayColor;

			if (m_HighlightOverlay.gameObject.activeSelf != _active)
				m_HighlightOverlay.gameObject.SetActive(_active);
		}

		if (m_InsertionLine != null)
		{
			m_InsertionLine.gameObject.SetActive(_active && _valid);
			m_InsertionLine.color = new Color(0.42f, 0.85f, 0.5f, 0.95f);
		}
	}

	private void EnsureHighlightOverlay()
	{
		if (m_HighlightOverlay != null)
			return;

		Transform existing = transform.Find(c_HighlightOverlayName);
		GameObject overlayGo = existing != null
			? existing.gameObject
			: new GameObject(c_HighlightOverlayName, typeof(RectTransform), typeof(Image));

		if (existing == null)
			overlayGo.transform.SetParent(transform, false);

		RectTransform rect = overlayGo.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
		rect.SetAsFirstSibling();

		LayoutElement layout = overlayGo.GetComponent<LayoutElement>();
		if (layout == null)
			layout = overlayGo.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;

		m_HighlightOverlay = overlayGo.GetComponent<Image>();
		if (m_HighlightOverlay == null)
			m_HighlightOverlay = overlayGo.AddComponent<Image>();

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(m_HighlightOverlay);
		m_HighlightOverlay.raycastTarget = false;
		m_HighlightOverlay.color = s_ValidOverlayColor;
		overlayGo.SetActive(false);
	}

	private void EnsureInsertionLine()
	{
		if (m_InsertionLine != null)
			return;

		Transform existing = transform.Find("SquadInsertionLine");
		GameObject lineGo = existing != null
			? existing.gameObject
			: new GameObject("SquadInsertionLine", typeof(RectTransform), typeof(Image));

		if (existing == null)
			lineGo.transform.SetParent(transform, false);

		RectTransform rect = lineGo.transform as RectTransform;
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = new Vector2(0f, 2f);

		m_InsertionLine = lineGo.GetComponent<Image>();
		if (m_InsertionLine == null)
			m_InsertionLine = lineGo.AddComponent<Image>();

		LayoutElement lineLayout = lineGo.GetComponent<LayoutElement>();
		if (lineLayout == null)
			lineLayout = lineGo.AddComponent<LayoutElement>();
		lineLayout.ignoreLayout = true;

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(m_InsertionLine);
		m_InsertionLine.color = new Color(0.42f, 0.85f, 0.5f, 0.95f);
		m_InsertionLine.raycastTarget = false;
		lineGo.SetActive(false);
	}

	public void OnDrop(PointerEventData _eventData)
	{
		SquadDragHintController.Hide();

		SquadSubgroupDrag subgroupDrag = SquadSubgroupDrag.ResolveDragSource(_eventData);
		if (subgroupDrag != null)
		{
			if (TryAcceptSubgroup(subgroupDrag.DraggedSubgroupId))
				subgroupDrag.NotifyDropAccepted();

			SetDragHighlight(false, true);
			return;
		}

		if (SquadCardDrag.ResolveDragSource(_eventData) != null)
		{
			SetDragHighlight(false, true);
			return;
		}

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

		SquadSubgroupDrag subgroupDrag = SquadSubgroupDrag.ResolveDragSource(_eventData);
		if (subgroupDrag != null)
		{
			SetDragHighlight(true, CanAcceptSubgroupPreview(subgroupDrag.DraggedSubgroupId));
			return;
		}

		if (SquadCardDrag.ResolveDragSource(_eventData) != null)
		{
			SetDragHighlight(false, true);
			return;
		}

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
		SquadDragHintController.Hide();
	}

	private void OnDisable()
	{
		SetDragHighlight(false, true);
		SquadDragHintController.Hide();
	}

	private static SquadBoardUnitDrag ResolveUnitDrag(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		SquadBoardUnitDrag drag = _eventData.pointerDrag.GetComponent<SquadBoardUnitDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInParent<SquadBoardUnitDrag>();
		return drag;
	}

	private static MissionPrepUnitCellDrag ResolveCellDrag(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		MissionPrepUnitCellDrag drag = _eventData.pointerDrag.GetComponent<MissionPrepUnitCellDrag>();
		if (drag == null)
			drag = _eventData.pointerDrag.GetComponentInParent<MissionPrepUnitCellDrag>();
		return drag;
	}
}
