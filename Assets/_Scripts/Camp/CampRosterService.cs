using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class CampRosterService : MonoBehaviour
{
	#region Static Access
	private static CampRosterService s_Instance;

	public static CampRosterService Instance => s_Instance;
	#endregion

	#region Events
	public event Action<GameObject> UnitRegistered;
	public event Action<GameObject> VehicleRegistered;
	#endregion

	#region Serialized Fields
	[SerializeField] private List<GameObject> m_Units = new List<GameObject>();
	[SerializeField] private List<GameObject> m_Vehicles = new List<GameObject>();
	#endregion

	#region Public Properties
	public IReadOnlyList<GameObject> Units => m_Units;
	public IReadOnlyList<GameObject> Vehicles => m_Vehicles;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Debug.LogWarning($"{nameof(CampRosterService)}: duplicate instance ignored.", this);
			Destroy(this);
			return;
		}

		s_Instance = this;
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Public Methods
	public static CampRosterService EnsureExists()
	{
		if (s_Instance != null)
			return s_Instance;

		CampRosterService existing = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (existing != null)
			return existing;

		GameObject root = new GameObject(nameof(CampRosterService));
		return root.AddComponent<CampRosterService>();
	}

	public void Clear()
	{
		m_Units.Clear();
		m_Vehicles.Clear();
	}

	public void RegisterUnit(GameObject _unit)
	{
		if (_unit == null || m_Units.Contains(_unit))
			return;

		CampUnitIdentity identity = CampUnitIdentity.GetOrCreate(_unit);
		identity.EnsureUnitId();
		m_Units.Add(_unit);
		UnitRegistered?.Invoke(_unit);
	}

	public void RegisterVehicle(GameObject _vehicle)
	{
		if (_vehicle == null || m_Vehicles.Contains(_vehicle))
			return;

		CampVehicleIdentity identity = CampVehicleIdentity.GetOrCreate(_vehicle);
		identity.EnsureVehicleId();
		m_Vehicles.Add(_vehicle);
		VehicleRegistered?.Invoke(_vehicle);
	}

	public bool TryGetUnit(string _unitId, out GameObject _unit)
	{
		for (int i = 0; i < m_Units.Count; i++)
		{
			GameObject candidate = m_Units[i];
			if (candidate == null)
				continue;

			CampUnitIdentity identity = candidate.GetComponent<CampUnitIdentity>();
			if (identity != null && string.Equals(identity.UnitId, _unitId, StringComparison.Ordinal))
			{
				_unit = candidate;
				return true;
			}
		}

		_unit = null;
		return false;
	}

	public bool TryGetVehicle(string _vehicleId, out GameObject _vehicle)
	{
		for (int i = 0; i < m_Vehicles.Count; i++)
		{
			GameObject candidate = m_Vehicles[i];
			if (candidate == null)
				continue;

			CampVehicleIdentity identity = candidate.GetComponent<CampVehicleIdentity>();
			if (identity != null && string.Equals(identity.VehicleId, _vehicleId, StringComparison.Ordinal))
			{
				_vehicle = candidate;
				return true;
			}
		}

		_vehicle = null;
		return false;
	}
	#endregion
}
