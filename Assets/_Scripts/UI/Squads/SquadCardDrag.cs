using UnityEngine;
using UnityEngine.EventSystems;

public interface ISquadCardDropTarget
{
	bool TryAcceptSquad(SquadId _squadId);
	bool CanAcceptSquadPreview(SquadId _squadId);
	void SetDragHighlight(bool _active, bool _valid);
}

[DisallowMultipleComponent]
public sealed class SquadCardDrag : MonoBehaviour,
	IBeginDragHandler,
	IDragHandler,
	IEndDragHandler,
	IInitializePotentialDragHandler
{
	private SquadId m_SquadId;
	private ISquadCardDropTarget m_HighlightedZone;

	public SquadId DraggedSquadId => m_SquadId;

	public void Configure(SquadId _squadId)
	{
		m_SquadId = _squadId;
	}

	public void OnInitializePotentialDrag(PointerEventData _eventData)
	{
		if (_eventData != null)
			_eventData.useDragThreshold = true;
	}

	public void OnBeginDrag(PointerEventData _eventData)
	{
		if (_eventData == null || m_SquadId.IsEmpty)
			return;

		_eventData.pointerDrag = gameObject;
		UpdateHighlight(_eventData);
	}

	public void OnDrag(PointerEventData _eventData)
	{
		UpdateHighlight(_eventData);
	}

	public void OnEndDrag(PointerEventData _eventData)
	{
		ClearHighlight();
		if (_eventData == null || m_SquadId.IsEmpty)
			return;

		ISquadCardDropTarget zone = ResolveZone(_eventData);
		zone?.TryAcceptSquad(m_SquadId);
	}

	private void OnDisable()
	{
		ClearHighlight();
	}

	private void UpdateHighlight(PointerEventData _eventData)
	{
		ISquadCardDropTarget zone = ResolveZone(_eventData);
		if (zone == m_HighlightedZone)
			return;

		ClearHighlight();
		m_HighlightedZone = zone;
		if (m_HighlightedZone != null)
			m_HighlightedZone.SetDragHighlight(true, m_HighlightedZone.CanAcceptSquadPreview(m_SquadId));
	}

	private void ClearHighlight()
	{
		if (m_HighlightedZone == null)
			return;

		m_HighlightedZone.SetDragHighlight(false, true);
		m_HighlightedZone = null;
	}

	private static ISquadCardDropTarget ResolveZone(PointerEventData _eventData)
	{
		if (_eventData == null || EventSystem.current == null)
			return null;

		GameObject hit = _eventData.pointerCurrentRaycast.gameObject;
		if (hit == null)
			return null;

		MonoBehaviour[] behaviours = hit.GetComponentsInParent<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is ISquadCardDropTarget target)
				return target;
		}

		return null;
	}

	public static SquadCardDrag ResolveDragSource(PointerEventData _eventData)
	{
		if (_eventData == null || _eventData.pointerDrag == null)
			return null;

		return _eventData.pointerDrag.GetComponent<SquadCardDrag>();
	}
}
