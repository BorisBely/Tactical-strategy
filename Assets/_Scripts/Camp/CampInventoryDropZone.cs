using UnityEngine;
using UnityEngine.EventSystems;

public enum CampInventoryDropKind
{
	Bag = 0,
	Unplaced = 1,
	Equipment = 2,
	TransferTarget = 3
}

[DisallowMultipleComponent]
public sealed class CampInventoryDropZone : MonoBehaviour, IDropHandler
{
	#region Private Fields
	private CampInventoryPanelController m_Panel;
	private CampInventoryDropKind m_Kind;
	private EquipmentSlotType m_EquipmentSlot;
	#endregion

	#region Public Properties
	public CampInventoryDropKind Kind => m_Kind;
	public EquipmentSlotType EquipmentSlot => m_EquipmentSlot;
	#endregion

	#region Public Methods
	public void Configure(CampInventoryPanelController _panel, CampInventoryDropKind _kind, EquipmentSlotType _equipmentSlot = EquipmentSlotType.None)
	{
		m_Panel = _panel;
		m_Kind = _kind;
		m_EquipmentSlot = _equipmentSlot;
	}

	public void OnDrop(PointerEventData _eventData)
	{
		if (m_Panel != null)
			m_Panel.HandleDrop(this);
	}
	#endregion
}
