using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public sealed class CampRosterSpawner : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private Transform m_UnitParent;
	[SerializeField] private Transform m_UnitMarkerRoot;
	[SerializeField] private Transform m_VehicleParent;
	[SerializeField] private Transform m_VehicleMarkerRoot;
	[SerializeField] private bool m_EnableCampUnitNavigation = true;
	[SerializeField] private bool m_LogSpawn = true;
	#endregion

	#region Private Fields
	private bool m_Spawned;
	#endregion

	#region Public Properties
	public bool IsSpawned => m_Spawned;
	#endregion

	#region Public Methods
	public void Configure(
		CampRosterService _roster,
		Transform _unitParent,
		Transform _unitMarkerRoot,
		Transform _vehicleParent,
		Transform _vehicleMarkerRoot)
	{
		m_Roster = _roster;
		m_UnitParent = _unitParent;
		m_UnitMarkerRoot = _unitMarkerRoot;
		m_VehicleParent = _vehicleParent;
		m_VehicleMarkerRoot = _vehicleMarkerRoot;
	}

	public bool SpawnRoster(ProfileSaveData _profile, NewGameDefaults _defaults, GameDataCatalog _catalog)
	{
		if (_profile == null || _defaults == null || _catalog == null)
		{
			Debug.LogError($"{nameof(CampRosterSpawner)}: profile, defaults or catalog is missing.", this);
			return false;
		}

		if (m_Spawned)
		{
			Debug.LogWarning($"{nameof(CampRosterSpawner)}: roster is already spawned.", this);
			return false;
		}

		ResolveReferences();

		if (_defaults.UnitPrefab == null)
		{
			Debug.LogError($"{nameof(CampRosterSpawner)}: NewGameDefaults has no UnitPrefab.", this);
			return false;
		}

		ClearSpawned();

		List<CampUnitSpawnMarker> unitMarkers = CollectUnitMarkers();
		List<CampVehicleSpawnMarker> vehicleMarkers = CollectVehicleMarkers();
		var unitMapper = new ProfileUnitMapper(_catalog);
		var vehicleMapper = new ProfileVehicleMapper(_catalog);

		int spawnedUnits = 0;
		for (int i = 0; i < _profile.units.Count; i++)
		{
			UnitProfileData unitData = _profile.units[i];
			if (unitData == null)
				continue;

			Pose pose = ResolveUnitPose(i, unitMarkers);
			GameObject unit = Instantiate(_defaults.UnitPrefab, pose.position, pose.rotation, m_UnitParent);
			PrepareCampInstance(unit);

			if (!unitMapper.TryRestore(unitData, unit))
			{
				Debug.LogError($"{nameof(CampRosterSpawner)}: failed to restore unit '{unitData.unitId}'.", this);
				Destroy(unit);
				continue;
			}

			ActivateCampUnitControl(unit);
			UnitWeaponReadyHandsLayer.ApplyPeacefulNotReadyToHierarchy(unit);
			unit.name = BuildUnitName(unitData, i);
			m_Roster.RegisterUnit(unit);
			spawnedUnits++;
		}

		int spawnedVehicles = 0;
		for (int i = 0; i < _profile.vehicles.Count; i++)
		{
			VehicleProfileData vehicleData = _profile.vehicles[i];
			if (vehicleData == null)
				continue;

			GameObject prefab = ResolveVehiclePrefab(_defaults, vehicleData);
			if (prefab == null)
			{
				Debug.LogError($"{nameof(CampRosterSpawner)}: no vehicle prefab for archetype '{vehicleData.archetypeId}'.", this);
				continue;
			}

			Pose pose = ResolveVehiclePose(i, vehicleMarkers);
			GameObject vehicle = Instantiate(prefab, pose.position, pose.rotation, m_VehicleParent);
			PrepareCampInstance(vehicle);

			if (!vehicleMapper.TryRestore(vehicleData, vehicle))
			{
				Debug.LogError($"{nameof(CampRosterSpawner)}: failed to restore vehicle '{vehicleData.vehicleId}'.", this);
				Destroy(vehicle);
				continue;
			}

			vehicle.name = BuildVehicleName(vehicleData, i);
			m_Roster.RegisterVehicle(vehicle);
			spawnedVehicles++;
		}

		m_Spawned = true;
		if (m_LogSpawn)
			Debug.Log($"{nameof(CampRosterSpawner)}: spawned {spawnedUnits} units and {spawnedVehicles} vehicles.", this);
		return true;
	}

	public void ClearSpawned()
	{
		ResolveReferences();
		if (m_Roster != null)
			m_Roster.Clear();

		DestroyChildren(m_UnitParent);
		DestroyChildren(m_VehicleParent);
		m_Spawned = false;
	}
	#endregion

	#region Private Methods
	private void ResolveReferences()
	{
		if (m_Roster == null)
			m_Roster = GetComponent<CampRosterService>();
		if (m_Roster == null)
			m_Roster = CampRosterService.EnsureExists();
		if (m_UnitParent == null)
			m_UnitParent = transform;
		if (m_UnitMarkerRoot == null)
			m_UnitMarkerRoot = transform;
		if (m_VehicleParent == null)
			m_VehicleParent = transform;
		if (m_VehicleMarkerRoot == null)
			m_VehicleMarkerRoot = transform;
	}

	private List<CampUnitSpawnMarker> CollectUnitMarkers()
	{
		var markers = new List<CampUnitSpawnMarker>(
			m_UnitMarkerRoot.GetComponentsInChildren<CampUnitSpawnMarker>(true));
		markers.Sort((a, b) => a.Index.CompareTo(b.Index));
		return markers;
	}

	private List<CampVehicleSpawnMarker> CollectVehicleMarkers()
	{
		var markers = new List<CampVehicleSpawnMarker>(
			m_VehicleMarkerRoot.GetComponentsInChildren<CampVehicleSpawnMarker>(true));
		markers.Sort((a, b) => a.Index.CompareTo(b.Index));
		return markers;
	}

	private Pose ResolveUnitPose(int _index, List<CampUnitSpawnMarker> _markers)
	{
		if (_index < _markers.Count && _markers[_index] != null)
			return new Pose(_markers[_index].transform.position, _markers[_index].transform.rotation);

		return new Pose(GetFallbackPosition(_index), Quaternion.identity);
	}

	private Pose ResolveVehiclePose(int _index, List<CampVehicleSpawnMarker> _markers)
	{
		if (_index < _markers.Count && _markers[_index] != null)
			return new Pose(_markers[_index].transform.position, _markers[_index].transform.rotation);

		return new Pose(GetFallbackPosition(_index, 8f), Quaternion.identity);
	}

	private Vector3 GetFallbackPosition(int _index, float _zOffset = 0f)
	{
		const int columns = 6;
		const float spacingX = 2.5f;
		const float spacingZ = 3f;
		Vector3 origin = m_UnitParent != null ? m_UnitParent.position : transform.position;
		return origin + new Vector3(
			(_index % columns) * spacingX,
			0f,
			(_index / columns) * spacingZ + _zOffset);
	}

	private static GameObject ResolveVehiclePrefab(NewGameDefaults _defaults, VehicleProfileData _vehicleData)
	{
		if (_defaults.Vehicles != null)
		{
			for (int i = 0; i < _defaults.Vehicles.Count; i++)
			{
				NewGameDefaults.VehicleEntry entry = _defaults.Vehicles[i];
				if (entry == null || entry.Prefab == null)
					continue;
				if (string.Equals(entry.ArchetypeId, _vehicleData.archetypeId, StringComparison.Ordinal))
					return entry.Prefab;
			}
		}

		return _defaults.VehiclePrefab;
	}

	private static void PrepareCampInstance(GameObject _instance)
	{
		NavMeshAgent[] agents = _instance.GetComponentsInChildren<NavMeshAgent>(true);
		for (int i = 0; i < agents.Length; i++)
			agents[i].enabled = false;

		MonoBehaviour[] behaviours = _instance.GetComponentsInChildren<MonoBehaviour>(true);
		for (int i = 0; i < behaviours.Length; i++)
		{
			MonoBehaviour behaviour = behaviours[i];
			if (behaviour == null)
				continue;

			if (behaviour is CharacterInventoryStarterLoadout ||
			    behaviour is VehicleTurretTempDebugLoadout ||
			    behaviour is UnitAIController ||
			    behaviour is UnitNavLocomotionDriver ||
			    behaviour is UnitClickToMove ||
			    behaviour is EnemyPatrolAI ||
			    behaviour is UnitEnemyScenarioController)
			{
				behaviour.enabled = false;
			}
		}
	}

	private void ActivateCampUnitControl(GameObject _unit)
	{
		if (!m_EnableCampUnitNavigation || _unit == null)
			return;

		NavMeshAgent agent = _unit.GetComponentInChildren<NavMeshAgent>(true);
		if (agent == null)
			return;
		if (!NavMesh.SamplePosition(_unit.transform.position, out NavMeshHit navHit, 8f, NavMesh.AllAreas))
			return;

		agent.enabled = true;
		if (!agent.isOnNavMesh)
			agent.Warp(navHit.position);

		UnitTeam team = _unit.GetComponentInChildren<UnitTeam>(true);
		if (team != null)
			team.SetTeam(UnitTeamId.Player);

		UnitClickToMove clickToMove = _unit.GetComponentInChildren<UnitClickToMove>(true);
		if (clickToMove != null)
			clickToMove.enabled = true;

		UnitNavLocomotionDriver driver = _unit.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		if (driver != null)
			driver.enabled = true;

		RtsUnitMember member = _unit.GetComponentInChildren<RtsUnitMember>(true);
		if (member != null)
		{
			member.enabled = true;
			member.ApplyDirectInputState(false);
		}

		if (_unit.GetComponent<UnitNavMoveCommand>() == null)
			_unit.AddComponent<UnitNavMoveCommand>();

		UnitAIController ai = _unit.GetComponentInChildren<UnitAIController>(true);
		if (ai != null)
		{
			ai.ConfigureControlMode(UnitAIControlMode.Player);
			ai.enabled = true;
			ai.EnsureStarted();
			ai.SetIdle();
		}
	}

	private static string BuildUnitName(UnitProfileData _data, int _index)
	{
		string callsign = string.IsNullOrWhiteSpace(_data.callsign)
			? $"Unit-{_index + 1:00}"
			: _data.callsign;
		return $"CampUnit_{_index + 1:00}_{callsign}";
	}

	private static string BuildVehicleName(VehicleProfileData _data, int _index)
	{
		string archetype = string.IsNullOrWhiteSpace(_data.archetypeId)
			? "Vehicle"
			: _data.archetypeId;
		return $"CampVehicle_{_index + 1:00}_{archetype}";
	}

	private static void DestroyChildren(Transform _parent)
	{
		if (_parent == null)
			return;

		for (int i = _parent.childCount - 1; i >= 0; i--)
		{
			GameObject child = _parent.GetChild(i).gameObject;
			if (Application.isPlaying)
				Destroy(child);
			else
				DestroyImmediate(child);
		}
	}
	#endregion
}
