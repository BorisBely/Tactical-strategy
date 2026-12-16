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
	IDropHandler
{
	private Func<MissionPrepUnitCellView, bool> m_AcceptCell;
	private Func<UnitId, bool> m_AcceptUnit;
	private Func<SubgroupId, bool> m_AcceptSubgroup;
	private Func<MissionPrepUnitCellView, bool> m_OwnsCell;
	private Func<MissionPrepUnitCellView, SquadDropPreviewState> m_PreviewCell;
	private Func<UnitId, SquadDropPreviewState> m_PreviewUnit;
	private Func<SubgroupId, SquadDropPreviewState> m_PreviewSubgroup;
	private Image m_HighlightOverlay;
	private bool m_UseHighlightOverlay = true;

	public bool SupportsUnitDrop => m_AcceptUnit != null || m_PreviewUnit != null;
	public bool SupportsSubgroupDrop => m_AcceptSubgroup != null || m_PreviewSubgroup != null;
	public bool HasHighlightOverlay => m_UseHighlightOverlay;
	public SquadBoardDropTargetRole TargetRole { get; private set; }

	public void SetTargetRole(SquadBoardDropTargetRole _role)
	{
		TargetRole = _role;
	}

	public void Configure(
		Func<MissionPrepUnitCellView, bool> _acceptCell,
		Func<UnitId, bool> _acceptUnit = null,
		Func<MissionPrepUnitCellView, bool> _ownsCell = null,
		Func<MissionPrepUnitCellView, SquadDropPreviewState> _previewCell = null,
		Func<UnitId, SquadDropPreviewState> _previewUnit = null,
		Func<SubgroupId, bool> _acceptSubgroup = null,
		Func<SubgroupId, SquadDropPreviewState> _previewSubgroup = null,
		bool _useHighlightOverlay = true)
	{
		m_AcceptCell = _acceptCell;
		m_AcceptUnit = _acceptUnit;
		m_AcceptSubgroup = _acceptSubgroup;
		m_OwnsCell = _ownsCell;
		m_PreviewCell = _previewCell;
		m_PreviewUnit = _previewUnit;
		m_PreviewSubgroup = _previewSubgroup;
		m_UseHighlightOverlay = _useHighlightOverlay;
		m_HighlightOverlay = _useHighlightOverlay ? SquadDropHighlightVisual.Ensure(transform) : null;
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
		return PreviewUnitsState(_units) != SquadDropPreviewState.Invalid;
	}

	public SquadDropPreviewState PreviewUnitsState(IReadOnlyList<UnitId> _units)
	{
		if (_units == null || _units.Count != 1)
			return SquadDropPreviewState.Invalid;

		return PreviewUnitState(_units[0]);
	}

	public bool TryAcceptSubgroup(SubgroupId _subgroupId)
	{
		return m_AcceptSubgroup != null && m_AcceptSubgroup(_subgroupId);
	}

	public bool CanAcceptSubgroupPreview(SubgroupId _subgroupId)
	{
		return PreviewSubgroupState(_subgroupId) != SquadDropPreviewState.Invalid;
	}

	public SquadDropPreviewState PreviewSubgroupState(SubgroupId _subgroupId)
	{
		if (m_PreviewSubgroup != null)
			return m_PreviewSubgroup(_subgroupId);

		return m_AcceptSubgroup != null ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid;
	}

	public bool OwnsCell(MissionPrepUnitCellView _cell)
	{
		return m_OwnsCell != null && m_OwnsCell(_cell);
	}

	public bool CanAcceptPreview(MissionPrepUnitCellView _cell)
	{
		return PreviewCellState(_cell) != SquadDropPreviewState.Invalid;
	}

	public SquadDropPreviewState PreviewCellState(MissionPrepUnitCellView _cell)
	{
		if (m_PreviewCell != null)
			return m_PreviewCell(_cell);

		return m_AcceptCell != null ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid;
	}

	public bool CanAcceptUnitPreview(UnitId _unitId)
	{
		return PreviewUnitState(_unitId) != SquadDropPreviewState.Invalid;
	}

	public SquadDropPreviewState PreviewUnitState(UnitId _unitId)
	{
		if (m_PreviewUnit != null)
			return m_PreviewUnit(_unitId);

		return m_AcceptUnit != null ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid;
	}

	public void SetDragHighlight(bool _active, bool _valid)
	{
		SetDragHighlightState(_active, _valid ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid);
	}

	public void SetDragHighlightState(bool _active, SquadDropPreviewState _state)
	{
		if (!m_UseHighlightOverlay)
			return;

		if (_active && m_HighlightOverlay == null)
			m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);

		SquadDropHighlightVisual.Apply(m_HighlightOverlay, _active, _state);
	}

	public void OnDrop(PointerEventData _eventData)
	{
		if (SquadBoardDragContext.IsUnitOrVehicleCellDragActive
		    && !SquadBoardDragContext.IsTargetAllowed(this))
		{
			return;
		}

		SquadDragHintController.Hide();
		SquadDropHighlightVisual.ClearAll();

		SquadSubgroupDrag subgroupDrag = SquadSubgroupDrag.ResolveDragSource(_eventData);
		if (subgroupDrag != null)
		{
			if (TryAcceptSubgroup(subgroupDrag.DraggedSubgroupId))
				subgroupDrag.NotifyDropAccepted();
			return;
		}

		if (SquadCardDrag.ResolveDragSource(_eventData) != null)
			return;

		SquadBoardUnitDrag unitDrag = ResolveUnitDrag(_eventData);
		if (unitDrag != null && TryAcceptUnit(unitDrag.UnitId))
		{
			unitDrag.NotifyDropAccepted();
			return;
		}

		MissionPrepUnitCellDrag cellDrag = ResolveCellDrag(_eventData);
		if (cellDrag != null && TryAccept(cellDrag.Cell))
			cellDrag.NotifyDropAccepted();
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

internal static class SquadCompatibleHighlightVisual
{
	private const string c_OverlayName = "SquadCompatibleHighlightOverlay";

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
		image.color = InventoryUiTheme.CompatibleHighlight;
		image.raycastTarget = false;

		overlayGo.SetActive(false);
		return image;
	}

	internal static void Apply(Image _overlay, bool _active)
	{
		if (_overlay == null)
			return;

		if (_overlay.gameObject.activeSelf != _active)
			_overlay.gameObject.SetActive(_active);
		if (!_active)
			return;

		_overlay.color = InventoryUiTheme.CompatibleHighlight;
		_overlay.transform.SetAsFirstSibling();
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
	internal static readonly Color NeutralColor = new Color(0.78f, 0.78f, 0.78f, 0.9f);

	private static readonly List<Image> s_ActiveOverlays = new List<Image>(8);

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

	internal static void Apply(Image _overlay, bool _active, SquadDropPreviewState _state)
	{
		if (_overlay == null)
			return;

		if (!_active)
		{
			s_ActiveOverlays.Remove(_overlay);
			if (_overlay.gameObject.activeSelf)
				_overlay.gameObject.SetActive(false);
			return;
		}

		Color frameColor = _state == SquadDropPreviewState.Valid
			? ValidColor
			: _state == SquadDropPreviewState.Invalid
				? InvalidColor
				: NeutralColor;
		float fillAlpha = _state == SquadDropPreviewState.NoOp ? 0.05f : 0.12f;
		_overlay.color = new Color(frameColor.r, frameColor.g, frameColor.b, fillAlpha);

		Outline outline = _overlay.GetComponent<Outline>();
		if (outline != null)
			outline.effectColor = frameColor;

		if (!s_ActiveOverlays.Contains(_overlay))
			s_ActiveOverlays.Add(_overlay);
		_overlay.transform.SetAsLastSibling();
		if (!_overlay.gameObject.activeSelf)
			_overlay.gameObject.SetActive(true);
	}

	internal static void ClearAll()
	{
		for (int i = s_ActiveOverlays.Count - 1; i >= 0; i--)
		{
			Image overlay = s_ActiveOverlays[i];
			s_ActiveOverlays.RemoveAt(i);
			if (overlay != null)
				overlay.gameObject.SetActive(false);
		}

		s_ActiveOverlays.Clear();
	}
}
