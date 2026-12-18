using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadCombatOverlayDropZone : MonoBehaviour,
	ISquadDropTarget,
	ISquadSubgroupDropTarget,
	IDropHandler
{
	private Func<IReadOnlyList<UnitId>, bool> m_Accept;
	private Func<IReadOnlyList<UnitId>, bool> m_Preview;
	private Func<SubgroupId, bool> m_AcceptSubgroup;
	private Func<SubgroupId, bool> m_PreviewSubgroup;
	private Image m_HighlightOverlay;

	public bool SupportsSubgroupDrop => m_AcceptSubgroup != null || m_PreviewSubgroup != null;

	public void Configure(
		Func<IReadOnlyList<UnitId>, bool> _accept,
		Func<IReadOnlyList<UnitId>, bool> _preview,
		Func<SubgroupId, bool> _acceptSubgroup = null,
		Func<SubgroupId, bool> _previewSubgroup = null)
	{
		m_Accept = _accept;
		m_Preview = _preview;
		m_AcceptSubgroup = _acceptSubgroup;
		m_PreviewSubgroup = _previewSubgroup;
	}

	public void SetRaycastEnabled(bool _enabled)
	{
		Image host = GetComponent<Image>();
		if (host != null)
			host.raycastTarget = _enabled;
	}

	public bool TryAcceptUnits(IReadOnlyList<UnitId> _units)
	{
		return m_Accept != null && m_Accept(_units);
	}

	public bool CanAcceptUnitsPreview(IReadOnlyList<UnitId> _units)
	{
		return m_Preview != null ? m_Preview(_units) : m_Accept != null;
	}

	public bool TryAcceptSubgroup(SubgroupId _subgroupId)
	{
		return m_AcceptSubgroup != null && m_AcceptSubgroup(_subgroupId);
	}

	public bool CanAcceptSubgroupPreview(SubgroupId _subgroupId)
	{
		return m_PreviewSubgroup != null ? m_PreviewSubgroup(_subgroupId) : m_AcceptSubgroup != null;
	}

	public void SetDragHighlight(bool _active, bool _valid)
	{
		SetDragHighlightState(_active, _valid ? SquadDropPreviewState.Valid : SquadDropPreviewState.Invalid);
	}

	public void SetDragHighlightState(bool _active, SquadDropPreviewState _state)
	{
		if (_active)
		{
			if (m_HighlightOverlay == null)
				m_HighlightOverlay = SquadDropHighlightVisual.Ensure(transform);
			SquadDropHighlightVisual.Apply(m_HighlightOverlay, true, _state);
			return;
		}

		if (m_HighlightOverlay != null)
			SquadDropHighlightVisual.Apply(m_HighlightOverlay, false, _state);
	}

	public void OnDrop(PointerEventData _eventData)
	{
		SquadDragHintController.Hide();
		SquadSubgroupDrag subgroupDrag = SquadSubgroupDrag.ResolveDragSource(_eventData);
		if (subgroupDrag != null && TryAcceptSubgroup(subgroupDrag.DraggedSubgroupId))
		{
			subgroupDrag.NotifyDropAccepted();
			SetDragHighlight(false, true);
			return;
		}

		ISquadDragSource source = ResolveDragSource(_eventData);
		if (source == null || !TryAcceptUnits(source.DraggedUnits))
			return;

		source.NotifyDropAccepted();
		SetDragHighlight(false, true);
	}

	private void OnDisable()
	{
		SetDragHighlight(false, true);
		Image host = GetComponent<Image>();
		if (host != null)
			host.raycastTarget = false;
	}

	private static ISquadDragSource ResolveDragSource(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		MonoBehaviour[] behaviours = _eventData.pointerDrag.GetComponentsInParent<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is ISquadDragSource source)
				return source;
		}

		return null;
	}
}
