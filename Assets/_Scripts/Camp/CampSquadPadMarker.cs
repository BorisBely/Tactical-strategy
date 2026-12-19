using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampSquadPadMarker : MonoBehaviour
{
	[SerializeField, Min(0)] private int m_PadIndex;
	[SerializeField] private Transform m_Front;
	[SerializeField] private Transform[] m_UnitSlots = Array.Empty<Transform>();
	[SerializeField] private Transform m_VehicleSlot;

	public int PadIndex => m_PadIndex;
	public Transform Front => m_Front;
	public Transform VehicleSlot => m_VehicleSlot;
	public int UnitSlotCount => m_UnitSlots != null ? m_UnitSlots.Length : 0;

	public void Configure(
		int _padIndex,
		Transform _front,
		Transform[] _unitSlots,
		Transform _vehicleSlot)
	{
		m_PadIndex = Mathf.Max(0, _padIndex);
		m_Front = _front;
		m_UnitSlots = _unitSlots ?? Array.Empty<Transform>();
		m_VehicleSlot = _vehicleSlot;
	}

	public bool TryGetUnitSlot(int _slotIndex, out Transform _slot)
	{
		if (m_UnitSlots == null || _slotIndex < 0 || _slotIndex >= m_UnitSlots.Length)
		{
			_slot = null;
			return false;
		}

		_slot = m_UnitSlots[_slotIndex];
		return _slot != null;
	}

	public Vector3 ResolveFrontDirection()
	{
		Vector3 direction = m_Front != null ? m_Front.forward : transform.forward;
		direction.y = 0f;
		if (direction.sqrMagnitude < 0.0001f)
			return Vector3.forward;
		return direction.normalized;
	}

#if UNITY_EDITOR
	private void OnDrawGizmos()
	{
		Gizmos.color = new Color(0.95f, 0.85f, 0.25f, 0.9f);
		if (m_UnitSlots != null)
		{
			for (int i = 0; i < m_UnitSlots.Length; i++)
			{
				if (m_UnitSlots[i] == null)
					continue;
				Vector3 slot = m_UnitSlots[i].position + Vector3.up * 0.15f;
				Gizmos.DrawWireSphere(slot, 0.38f);
				Gizmos.DrawLine(slot, slot + m_UnitSlots[i].forward * 0.7f);
			}
		}

		if (m_VehicleSlot != null)
		{
			Vector3 vehicle = m_VehicleSlot.position + Vector3.up * 0.15f;
			Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.95f);
			Gizmos.DrawWireCube(vehicle, new Vector3(2.4f, 0.05f, 4.4f));
			Gizmos.DrawLine(vehicle, vehicle + m_VehicleSlot.forward * 2.4f);
		}
	}
#endif
}
