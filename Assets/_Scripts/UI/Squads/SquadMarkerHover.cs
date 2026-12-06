using System;
using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public sealed class SquadMarkerHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
	public Action<bool> HoverChanged;

	public void OnPointerEnter(PointerEventData _eventData)
	{
		HoverChanged?.Invoke(true);
	}

	public void OnPointerExit(PointerEventData _eventData)
	{
		HoverChanged?.Invoke(false);
	}

	private void OnDisable()
	{
		HoverChanged?.Invoke(false);
	}
}
