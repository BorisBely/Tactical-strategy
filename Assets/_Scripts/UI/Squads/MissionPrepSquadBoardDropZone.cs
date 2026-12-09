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
	private Image m_InsertionLine;
	private Image m_HighlightOverlay;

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
		m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);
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
		if (_active && m_HighlightOverlay == null)
			m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);

		if (m_InsertionLine != null)
		{
			m_InsertionLine.gameObject.SetActive(_active && _valid);
			m_InsertionLine.color = SquadDropHighlightVisual.ValidColor;
			if (_active && _valid)
				m_InsertionLine.transform.SetAsLastSibling();
		}

		SquadDropHighlightVisual.Apply(m_HighlightOverlay, _active, _valid);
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
		m_InsertionLine.color = SquadDropHighlightVisual.ValidColor;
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

		SquadBoardUnitDrag unitDrag = ResolveUnitDrag(_eventData);
		if (unitDrag != null)
		{
			SetDragHighlight(true, CanAcceptUnitPreview(unitDrag.UnitId));
			return;
		}

		MissionPrepUnitCellDrag cellDrag = ResolveCellDrag(_eventData);
		if (cellDrag != null)
			SetDragHighlight(true, CanAcceptPreview(cellDrag.Cell));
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

/// <summary>
/// Единый неконфликтующий слой drop-подсветки: не меняет цвет фона или Button,
/// а рисует приглушённую заливку и чёткую рамку поверх всего содержимого цели.
/// </summary>
internal static class SquadDropHighlightVisual
{
	private const string c_OverlayName = "SquadDropHighlightOverlay";

	internal static readonly Color ValidColor = new Color(0.42f, 0.85f, 0.5f, 0.95f);
	internal static readonly Color InvalidColor = new Color(0.95f, 0.35f, 0.3f, 0.95f);

	internal static Image Ensure(Transform _host)
	{
		if (_host == null)
			return null;

		Transform existing = _host.Find(c_OverlayName);
		GameObject overlayGo = existing != null
			? existing.gameObject
			: new GameObject(c_OverlayName, typeof(RectTransform), typeof(Image));

		if (existing == null)
			overlayGo.transform.SetParent(_host, false);

		RectTransform rect = overlayGo.transform as RectTransform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;

		LayoutElement layout = overlayGo.GetComponent<LayoutElement>();
		if (layout == null)
			layout = overlayGo.AddComponent<LayoutElement>();
		layout.ignoreLayout = true;

		Image image = overlayGo.GetComponent<Image>();
		if (image == null)
			image = overlayGo.AddComponent<Image>();
		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(image);
		image.raycastTarget = false;

		Outline outline = overlayGo.GetComponent<Outline>();
		if (outline == null)
			outline = overlayGo.AddComponent<Outline>();
		outline.effectDistance = new Vector2(1.5f, -1.5f);
		outline.useGraphicAlpha = false;

		overlayGo.SetActive(false);
		return image;
	}

	internal static void Apply(Image _overlay, bool _active, bool _valid)
	{
		if (_overlay == null)
			return;

		Color frameColor = _valid ? ValidColor : InvalidColor;
		_overlay.color = new Color(frameColor.r, frameColor.g, frameColor.b, 0.12f);

		Outline outline = _overlay.GetComponent<Outline>();
		if (outline != null)
			outline.effectColor = frameColor;

		if (_active)
			_overlay.transform.SetAsLastSibling();
		if (_overlay.gameObject.activeSelf != _active)
			_overlay.gameObject.SetActive(_active);
	}
}
