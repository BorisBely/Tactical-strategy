using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class SquadCombatOverlayDropZone : MonoBehaviour,
	ISquadDropTarget,
	ISquadSubgroupDropTarget,
	IDropHandler,
	IPointerEnterHandler,
	IPointerExitHandler
{
	private Func<IReadOnlyList<UnitId>, bool> m_Accept;
	private Func<IReadOnlyList<UnitId>, bool> m_Preview;
	private Func<SubgroupId, bool> m_AcceptSubgroup;
	private Func<SubgroupId, bool> m_PreviewSubgroup;
	private Image m_Background;
	private Color m_NormalColor = Color.white;
	private Color m_ActiveColor = new Color(0.3f, 0.55f, 0.38f, 1f);
	private Color m_InvalidColor = new Color(0.8f, 0.25f, 0.2f, 1f);
	private Image m_InsertionLine;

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
		m_Background = GetComponent<Image>();
		if (m_Background != null)
			m_NormalColor = m_Background.color;
		EnsureInsertionLine();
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
		if (m_Background != null)
		{
			m_Background.color = _active
				? (_valid ? m_ActiveColor : m_InvalidColor)
				: m_NormalColor;
		}

		if (m_InsertionLine != null)
			m_InsertionLine.gameObject.SetActive(_active && _valid);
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

	public void OnPointerEnter(PointerEventData _eventData)
	{
		if (_eventData == null || !_eventData.dragging)
			return;

		SquadSubgroupDrag subgroupDrag = SquadSubgroupDrag.ResolveDragSource(_eventData);
		if (subgroupDrag != null)
		{
			SetDragHighlight(
				true,
				CanAcceptSubgroupPreview(subgroupDrag.DraggedSubgroupId));
			return;
		}

		ISquadDragSource source = ResolveDragSource(_eventData);
		SetDragHighlight(true, source != null && CanAcceptUnitsPreview(source.DraggedUnits));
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

	private void EnsureInsertionLine()
	{
		if (m_InsertionLine != null)
			return;

		Transform existing = transform.Find("SquadOverlayInsertionLine");
		GameObject lineGo = existing != null
			? existing.gameObject
			: new GameObject("SquadOverlayInsertionLine", typeof(RectTransform), typeof(Image));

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

		InventorySlotUiUtility.EnsureImageCanRenderSolidColor(m_InsertionLine);
		m_InsertionLine.color = new Color(0.42f, 0.85f, 0.5f, 0.95f);
		m_InsertionLine.raycastTarget = false;
		lineGo.SetActive(false);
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
