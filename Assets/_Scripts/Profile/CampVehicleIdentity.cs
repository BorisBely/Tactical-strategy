using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampVehicleIdentity : MonoBehaviour
{
	[SerializeField] private string m_VehicleId;
	[SerializeField] private string m_ArchetypeId;

	public string VehicleId => m_VehicleId;
	public string ArchetypeId => m_ArchetypeId;

	public string EnsureVehicleId()
	{
		if (string.IsNullOrWhiteSpace(m_VehicleId))
			m_VehicleId = Guid.NewGuid().ToString("N");

		return m_VehicleId;
	}

	public void SetVehicleId(string _vehicleId)
	{
		m_VehicleId = string.IsNullOrWhiteSpace(_vehicleId) ? null : _vehicleId;
	}

	public void SetArchetypeId(string _archetypeId)
	{
		m_ArchetypeId = string.IsNullOrWhiteSpace(_archetypeId) ? null : _archetypeId;
	}

	public static CampVehicleIdentity GetOrCreate(GameObject _vehicleRoot)
	{
		if (_vehicleRoot == null)
			return null;

		if (!_vehicleRoot.TryGetComponent(out CampVehicleIdentity identity))
			identity = _vehicleRoot.AddComponent<CampVehicleIdentity>();

		return identity;
	}
}
