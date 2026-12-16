using UnityEngine;
using UnityEngine.EventSystems;

public enum CampInventoryDragKind
{
	None = 0,
	Bag = 1,
	Equipment = 2,
	Unplaced = 3
}

[DisallowMultipleComponent]
public sealed class CampInventoryRowView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
	#region Private Fields
	private CampInventoryPanelController m_Panel;
	private CampInventoryDragKind m_Kind;
	private int m_BagIndex;
	private EquipmentSlotType m_EquipmentSlot;
	private string m_UnplacedItemId;
	private string m_Label;
	private string m_TooltipText;
	private bool m_CanDrag;
	private bool m_Dragging;
	private int m_SuppressClickUntilFrame = -1;
	#endregion

	#region Public Properties
	public CampInventoryDragKind Kind => m_Kind;
	public int BagIndex => m_BagIndex;
	public EquipmentSlotType EquipmentSlot => m_EquipmentSlot;
	public string UnplacedItemId => m_UnplacedItemId;
	public string Label => m_Label;
	public string TooltipText => m_TooltipText;
	#endregion

	#region Unity Lifecycle
	private void OnDisable()
	{
		if (m_Panel != null)
			m_Panel.HideTooltip();
	}
	#endregion

	#region Public Methods
	public void Configure(
		CampInventoryPanelController _panel,
		CampInventoryDragKind _kind,
		int _bagIndex,
		EquipmentSlotType _equipmentSlot,
		string _unplacedItemId,
		string _label,
		bool _canDrag,
		string _tooltipText = null)
	{
		m_Panel = _panel;
		m_Kind = _kind;
		m_BagIndex = _bagIndex;
		m_EquipmentSlot = _equipmentSlot;
		m_UnplacedItemId = _unplacedItemId;
		m_Label = _label;
		m_CanDrag = _canDrag;
		m_TooltipText = _tooltipText;
	}

	public void OnPointerClick(PointerEventData _eventData)
	{
		if (m_Dragging || Time.frameCount <= m_SuppressClickUntilFrame)
			return;
		if (m_Panel != null)
			m_Panel.HandleRowClicked(this);
	}

	public void OnPointerEnter(PointerEventData _eventData)
	{
		if (!m_Dragging && m_Panel != null)
			m_Panel.ShowTooltip(m_TooltipText, _eventData.position);
	}

	public void OnPointerExit(PointerEventData _eventData)
	{
		if (m_Panel != null)
			m_Panel.HideTooltip();
	}

	public void OnBeginDrag(PointerEventData _eventData)
	{
		if (!m_CanDrag || m_Panel == null)
			return;

		m_Dragging = true;
		m_Panel.HideTooltip();
		m_Panel.BeginRowDrag(this);
		m_Panel.UpdateDragGhost(_eventData.position);
	}

	public void OnDrag(PointerEventData _eventData)
	{
		if (m_Dragging && m_Panel != null)
			m_Panel.UpdateDragGhost(_eventData.position);
	}

	public void OnEndDrag(PointerEventData _eventData)
	{
		if (!m_Dragging)
			return;

		m_Dragging = false;
		m_SuppressClickUntilFrame = Time.frameCount + 1;
		if (m_Panel != null)
			m_Panel.OnRowDragEnded();
	}
	#endregion
}
