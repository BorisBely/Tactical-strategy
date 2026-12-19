using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-200)]
public sealed class SquadSystem : MonoBehaviour
{
	private static SquadSystem s_Instance;

	[SerializeField] private SquadRulesConfig m_Rules;
	[SerializeField] private bool m_CampMode;

	public static SquadSystem Instance => s_Instance;
	public bool IsCampMode => m_CampMode;

	public static string DefaultMissionPath =>
		System.IO.Path.Combine(Application.persistentDataPath, "squad_mission.json");

	public SquadRulesConfig Rules { get; private set; }
	public SquadRepository Repository { get; private set; }
	public SquadValidationService Validation { get; private set; }
	public SquadRuntimeStateRepository RuntimeStates { get; private set; }
	public MissionRosterState MissionRoster { get; private set; }
	public SquadCommandService Commands { get; private set; }
	public SquadSelectionService Selection { get; private set; }

	public event System.Action<UnitId, bool> UnitAvailabilityChanged;

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(this);
			return;
		}

		s_Instance = this;
		Rules = m_Rules != null ? m_Rules : SquadRulesConfig.Default;
		if (m_CampMode)
			Rules = SquadRulesConfig.CreateCampRules(Rules);

		Repository = new SquadRepository();
		RuntimeStates = new SquadRuntimeStateRepository();
		MissionRoster = new MissionRosterState();
		EditabilityProvider editability = new EditabilityProvider();
		Validation = new SquadValidationService(Rules, new VehicleCapacityProvider());
		Commands = new SquadCommandService(Repository, Rules, Validation, editability, MissionRoster);
		Selection = new SquadSelectionService(
			Repository,
			Rules,
			new RtsSquadSelectionAdapter(RtsUnitSelectionManager.Instance),
			new AvailabilityProvider(),
			editability);

		if (m_CampMode)
		{
			Commands.Context = SquadEditingContext.Editor;
		}
		else
		{
			Commands.Context = SquadEditingContext.Battle;
			SquadCombatOverlayController.EnsureExists();
		}

		gameObject.AddComponent<SquadAvailabilityWatcher>().Configure(this);
	}

	private void OnDestroy()
	{
		if (s_Instance != this)
			return;

		Selection?.Dispose();
		Selection = null;
		s_Instance = null;
	}

	public static SquadSystem EnsureExists()
	{
		if (s_Instance != null)
			return s_Instance;

		SquadSystem existing = FindAnyObjectByType<SquadSystem>(FindObjectsInactive.Include);
		if (existing != null)
			return existing;

		GameObject gameObject = new GameObject(nameof(SquadSystem));
		return gameObject.AddComponent<SquadSystem>();
	}

	public static SquadSystem EnsureCampExists(SquadRulesConfig _rules = null)
	{
		if (s_Instance != null)
			return s_Instance;

		SquadSystem existing = FindAnyObjectByType<SquadSystem>(FindObjectsInactive.Include);
		if (existing != null)
			return existing;

		GameObject gameObject = new GameObject(nameof(SquadSystem));
		gameObject.SetActive(false);
		SquadSystem system = gameObject.AddComponent<SquadSystem>();
		system.m_CampMode = true;
		system.m_Rules = _rules;
		gameObject.SetActive(true);
		return system;
	}

	public void SetMissionEditorOpen(bool _open)
	{
		if (Commands != null)
			Commands.Context = m_CampMode || _open
				? SquadEditingContext.Editor
				: SquadEditingContext.Battle;

		MissionRoster.SyncWithRepository(Repository);
	}

	public SquadSaveData CaptureSquads()
	{
		SquadPersistenceService persistence = new SquadPersistenceService(Rules, UnitExists, VehicleExists);
		return persistence.Capture(Repository, MissionRoster);
	}

	public bool LoadSquads(SquadSaveData _data, out string _error)
	{
		_error = string.Empty;
		SquadPersistenceService persistence = new SquadPersistenceService(Rules, UnitExists, VehicleExists);
		SquadLoadResult result = persistence.Load(_data);
		if (!result.Success)
		{
			_error = BuildPersistenceError(result);
			return false;
		}

		SquadPersistenceService.Apply(Repository, MissionRoster, result);
		RuntimeStates.Clear();
		Selection.ClearSelection();
		Commands.ClearHistory();
		Commands.NotifyStateRestored();
		if (Commands != null)
			Commands.Context = SquadEditingContext.Editor;
		return true;
	}

	private void DisembarkAssignedVehiclesForEditing()
	{
		List<RtsUnitMember> occupants = new List<RtsUnitMember>(8);
		for (int i = 0; i < Repository.Order.Count; i++)
		{
			SquadDefinition squad = Repository.GetSquad(Repository.Order[i]);
			if (squad == null || !squad.AssignedVehicle.HasValue)
				continue;

			if (!VehiclePersistentId.TryResolve(squad.AssignedVehicle.Value, out VehicleController vehicle)
			    || vehicle == null
			    || vehicle.Seats == null)
			{
				continue;
			}

			vehicle.Board?.CancelAllJobsAndCloseDoors("mission-prep-open");
			occupants.Clear();
			vehicle.Seats.CollectOccupants(occupants);
			for (int j = 0; j < occupants.Count; j++)
			{
				RtsUnitMember member = occupants[j];
				if (member == null)
					continue;

				Vector3 right = vehicle.transform.right;
				Vector3 forward = vehicle.transform.forward;
				Vector3 position = vehicle.transform.position
				                   + right * (((j % 3) - 1) * 1.5f)
				                   - forward * (2.5f + (j / 3) * 1.4f);
				vehicle.Seats.Vacate(member);
				UnitVehicleMountState.GetOrAdd(member).DismountWorldPosition(
					position,
					vehicle.transform.rotation);
			}

			if (occupants.Count > 0)
				vehicle.NotifyOccupancyChanged();
		}
	}

	private void ApplyDeploymentModes(MissionPrepSquadSpawner _spawner)
	{
		List<VehicleSeatPlacement> placements = new List<VehicleSeatPlacement>(8);
		List<RtsUnitMember> boarders = new List<RtsUnitMember>(8);
		List<VehicleSeatId> seats = new List<VehicleSeatId>(8);
		HashSet<VehicleId> boardedVehicles = new HashSet<VehicleId>();

		for (int i = 0; i < Repository.Order.Count; i++)
		{
			SquadDefinition squad = Repository.GetSquad(Repository.Order[i]);
			if (squad == null || !squad.AssignedVehicle.HasValue)
				continue;

			VehicleId vehicleId = squad.AssignedVehicle.Value;
			if (!boardedVehicles.Add(vehicleId))
				continue;

			if (!VehiclePersistentId.TryResolve(vehicleId, out VehicleController vehicle)
			    || vehicle == null)
			{
				continue;
			}

			Repository.VehicleSeats.GetVehicleSeats(vehicleId, placements);
			boarders.Clear();
			seats.Clear();
			for (int j = 0; j < placements.Count; j++)
			{
				if (!UnitPersistentId.TryResolve(placements[j].UnitId, out GameObject unitRoot)
				    || unitRoot == null)
				{
					continue;
				}

				RtsUnitMember member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
				if (member == null || UnitVehicleMountState.IsUnitMounted(member))
					continue;

				boarders.Add(member);
				seats.Add(placements[j].SeatId);
			}

			if (boarders.Count > 0)
			{
				vehicle.BoardUnitsToSeats(boarders, seats, VehicleBoardSide.Any, false);
			}
			else if (placements.Count == 0 && squad.Deployment == DeploymentMode.Embarked)
			{
				List<RtsUnitMember> legacyBoarders = new List<RtsUnitMember>(squad.UnitCount);
				for (int j = 0; j < squad.Subgroups.Count; j++)
				{
					SubgroupDefinition subgroup = squad.Subgroups[j];
					for (int k = 0; k < subgroup.UnitIds.Count; k++)
					{
						if (!UnitPersistentId.TryResolve(subgroup.UnitIds[k], out GameObject unitRoot)
						    || unitRoot == null)
						{
							continue;
						}

						RtsUnitMember member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
						if (member != null && !UnitVehicleMountState.IsUnitMounted(member))
							legacyBoarders.Add(member);
					}
				}

				if (legacyBoarders.Count > 0)
					vehicle.BoardUnits(legacyBoarders, VehicleBoardSide.Any, false);
			}

			if (squad.Deployment == DeploymentMode.NearVehicle)
				PlaceSquadNearVehicle(squad, vehicle);
		}
	}

	private static void PlaceSquadNearVehicle(SquadDefinition _squad, VehicleController _vehicle)
	{
		int index = 0;
		Vector3 right = _vehicle.transform.right;
		Vector3 forward = _vehicle.transform.forward;

		for (int i = 0; i < _squad.Subgroups.Count; i++)
		{
			SubgroupDefinition subgroup = _squad.Subgroups[i];
			for (int j = 0; j < subgroup.UnitIds.Count; j++)
			{
				if (!UnitPersistentId.TryResolve(subgroup.UnitIds[j], out GameObject unitRoot)
				    || unitRoot == null)
				{
					continue;
				}

				RtsUnitMember member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
				if (member == null || UnitVehicleMountState.IsUnitMounted(member))
					continue;

				Vector3 offset = right * ((index % 3) - 1) * 1.6f
				                 - forward * (2.2f + (index / 3) * 1.6f);
				Vector3 target = _vehicle.transform.position + offset;

				NavMeshAgent agent = member.GetComponent<NavMeshAgent>();
				if (agent != null
				    && agent.enabled
				    && NavMesh.SamplePosition(target, out NavMeshHit hit, 4f, NavMesh.AllAreas))
				{
					agent.Warp(hit.position);
				}
				else
				{
					member.transform.position = target;
				}

				index++;
			}
		}
	}

	public bool SaveMission(string _path, out string _error)
	{
		SquadPersistenceService persistence = new SquadPersistenceService(
			Rules,
			UnitExists,
			VehicleExists);
		return persistence.SaveToFile(Repository, MissionRoster, _path, out _error);
	}

	public bool LoadMission(string _path, out string _error)
	{
		SquadPersistenceService persistence = new SquadPersistenceService(
			Rules,
			UnitExists,
			VehicleExists);
		SquadLoadResult result = persistence.LoadFromFile(_path);
		if (!result.Success)
		{
			_error = BuildPersistenceError(result);
			return false;
		}

		SquadPersistenceService.Apply(Repository, MissionRoster, result);
		MissionRoster.SyncWithRepository(Repository);
		RuntimeStates.Clear();
		Selection.ClearSelection();
		Commands.NotifyStateRestored();
		SetMissionEditorOpen(MissionPrepScreenBindings.Instance != null
		                     && MissionPrepScreenBindings.Instance.IsMissionPrepOpen);
		_error = string.Empty;
		return true;
	}

	private static bool UnitExists(UnitId _unitId)
	{
		return UnitPersistentId.TryResolve(_unitId, out UnitPersistentId _);
	}

	private static bool VehicleExists(VehicleId _vehicleId)
	{
		return VehiclePersistentId.TryResolve(_vehicleId, out VehiclePersistentId _);
	}

	private static string BuildPersistenceError(SquadLoadResult _result)
	{
		if (_result.Issues.Count == 0)
			return "Загрузка отклонена.";

		return _result.Issues[0].Message;
	}
	private static bool IsDeadUnit(GameObject _unitRoot)
	{
		if (_unitRoot == null)
			return false;

		UnitHealth health = _unitRoot.GetComponentInChildren<UnitHealth>(true);
		return health != null && health.IsDead;
	}
	public UnitId EnsureUnitId(RtsUnitMember _unit)
	{
		return _unit != null
			? UnitPersistentId.EnsureFor(_unit.gameObject)
			: UnitId.Empty;
	}

	public void NotifyVehicleLinkLost(VehicleId _vehicleId)
	{
		if (!Repository.TryGetSquadForVehicle(_vehicleId, out SquadId squadId))
			return;

		SquadId? passengerId = Repository.TryGetPassengerSquad(squadId, out SquadId linkedGuest)
			? linkedGuest
			: (SquadId?)null;

		Repository.TryUnassignVehicle(squadId);

		if (passengerId.HasValue)
		{
			SquadDefinition passenger = Repository.GetSquad(passengerId.Value);
			if (passenger != null)
				passenger.Deployment = DeploymentMode.MissionDefault;
		}
	}

	public void NotifyUnitAvailabilityChanged(UnitId _unitId, bool _available)
	{
		if (!_available
		    && UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot)
		    && unitRoot != null)
		{
			RtsUnitMember member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
			if (member != null)
				RtsUnitSelectionManager.Instance?.NotifyUnitBecameNonControllable(member);
		}

		Selection?.PruneUnavailable();
		UnitAvailabilityChanged?.Invoke(_unitId, _available);
	}

	private sealed class AvailabilityProvider : ISquadUnitAvailabilityProvider
	{
		public bool IsAvailable(UnitId _unitId)
		{
			if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
				return false;

			RtsUnitMember unit = gameObject.GetComponentInChildren<RtsUnitMember>(true);
			return unit != null && UnitFallenStateUtility.IsRtsControllable(unit);
		}
	}

	private sealed class VehicleCapacityProvider : IVehicleCapacityProvider, IVehicleBoardingSeatProvider
	{
		private readonly List<VehicleSeatLayout.SeatBinding> m_Seats =
			new List<VehicleSeatLayout.SeatBinding>(8);

		public bool TryGetCapacity(VehicleId _vehicleId, out int _capacity)
		{
			_capacity = 0;
			if (!TryResolveLayout(_vehicleId, out VehicleSeatLayout layout))
				return false;

			m_Seats.Clear();
			layout.CollectConfiguredBoardingSeats(m_Seats);
			_capacity = m_Seats.Count;
			return true;
		}

		public bool TryGetBoardingSeats(VehicleId _vehicleId, List<VehicleSeatId> _seats)
		{
			if (_seats == null)
				return false;

			_seats.Clear();
			if (!TryResolveLayout(_vehicleId, out VehicleSeatLayout layout))
				return false;

			m_Seats.Clear();
			layout.CollectConfiguredBoardingSeats(m_Seats);
			for (int i = 0; i < m_Seats.Count; i++)
				_seats.Add(m_Seats[i].SeatId);
			return true;
		}

		private static bool TryResolveLayout(VehicleId _vehicleId, out VehicleSeatLayout _layout)
		{
			_layout = null;
			if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
				return false;

			_layout = vehicle.GetComponentInChildren<VehicleSeatLayout>(true);
			return _layout != null;
		}
	}

	private sealed class EditabilityProvider : ISquadUnitEditabilityProvider
	{
		public SquadUnitEditability GetEditability(UnitId _unitId)
		{
			if (!UnitPersistentId.TryResolve(_unitId, out GameObject gameObject) || gameObject == null)
				return SquadUnitEditability.Editable;

			RtsUnitMember unit = gameObject.GetComponentInChildren<RtsUnitMember>(true);
			if (unit == null)
				return SquadUnitEditability.Editable;

			if (UnitVehicleMountState.IsUnitMounted(unit))
				return SquadUnitEditability.InVehicle;

			if (UnitFallenStateUtility.IsFallenOrDead(unit))
				return SquadUnitEditability.Unavailable;

			return SquadUnitEditability.Editable;
		}
	}
}
