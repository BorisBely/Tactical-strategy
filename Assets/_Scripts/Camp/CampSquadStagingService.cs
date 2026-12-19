using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DefaultExecutionOrder(-390)]
[DisallowMultipleComponent]
public sealed class CampSquadStagingService : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private MissionPrepSquadSpawner m_SquadSpawner;
	[SerializeField] private CampMissionPrepProfileBridge m_ProfileBridge;
	[SerializeField] private CampProfileCaptureService m_CaptureService;
	[SerializeField] private SquadRulesConfig m_CampRules;
	[SerializeField] private int m_HomeSeed;
	[SerializeField] private bool m_LogStaging;
	#endregion

	#region Static Access
	private static CampSquadStagingService s_Instance;

	public static CampSquadStagingService Instance => s_Instance;
	#endregion

	#region Private Types
	private struct UnitTarget
	{
		public SquadId SquadId;
		public int PadIndex;
		public int SlotIndex;
		public int UnitCount;
		public bool AtHome;
		public Vector3 Position;
		public Quaternion Rotation;

		public bool Matches(in UnitTarget _other)
		{
			return SquadId == _other.SquadId
			       && PadIndex == _other.PadIndex
			       && SlotIndex == _other.SlotIndex
			       && UnitCount == _other.UnitCount
			       && AtHome == _other.AtHome
			       && (Position - _other.Position).sqrMagnitude < 0.0001f
			       && Quaternion.Angle(Rotation, _other.Rotation) < 0.1f;
		}
	}

	private struct VehicleTarget
	{
		public bool HasSquad;
		public SquadId SquadId;
		public int PadIndex;
		public int ParkingSlot;
		public Vector3 Position;
		public Quaternion Rotation;

		public bool Matches(in VehicleTarget _other)
		{
			return HasSquad == _other.HasSquad
			       && SquadId == _other.SquadId
			       && PadIndex == _other.PadIndex
			       && ParkingSlot == _other.ParkingSlot
			       && (Position - _other.Position).sqrMagnitude < 0.0001f
			       && Quaternion.Angle(Rotation, _other.Rotation) < 0.1f;
		}
	}
	#endregion

	#region Private Fields
	private SquadSystem m_System;
	private bool m_Initialized;
	private int m_HomeSeedUsed;
	private readonly List<CampHomeAssignment> m_HomeAssignments = new List<CampHomeAssignment>(32);
	private readonly Dictionary<UnitId, CampHomeAssignment> m_HomeById = new Dictionary<UnitId, CampHomeAssignment>(32);
	private readonly List<Vector3> m_HomePositions = new List<Vector3>(64);
	private readonly Dictionary<int, CampSquadPadMarker> m_PadMarkers = new Dictionary<int, CampSquadPadMarker>(CampSquadLayoutSolver.PadCount);
	private readonly Dictionary<int, Transform> m_ParkingMarkers = new Dictionary<int, Transform>(CampSquadLayoutSolver.MaxParkingSlots);
	private readonly List<UnitId> m_AllUnitIds = new List<UnitId>(32);
	private readonly List<UnitId> m_FreeUnitIds = new List<UnitId>(32);
	private readonly List<UnitId> m_SquadUnitBuffer = new List<UnitId>(16);
	private readonly List<GameObject> m_UnitBuffer = new List<GameObject>(32);
	private Dictionary<UnitId, UnitTarget> m_UnitTargets = new Dictionary<UnitId, UnitTarget>(32);
	private Dictionary<VehicleId, VehicleTarget> m_VehicleTargets = new Dictionary<VehicleId, VehicleTarget>(8);
	private readonly Dictionary<UnitId, int> m_FacingVersions = new Dictionary<UnitId, int>(32);
	#endregion

	#region Public Properties
	public bool IsInitialized => m_Initialized;
	public SquadSystem System => m_System;
	public int HomeSeedUsed => m_HomeSeedUsed;
	public IReadOnlyList<CampHomeAssignment> HomeAssignments => m_HomeAssignments;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Debug.LogWarning($"{nameof(CampSquadStagingService)}: duplicate instance ignored.", this);
			return;
		}

		s_Instance = this;
	}

	private void Start()
	{
		Initialize();
	}

	private void OnDestroy()
	{
		if (m_System != null && m_System.Commands != null)
			m_System.Commands.SquadChanged -= HandleSquadChanged;
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Configuration
	public void Configure(
		GameProfileService _profileService,
		CampRosterService _roster,
		MissionPrepSquadSpawner _spawner,
		CampMissionPrepProfileBridge _profileBridge,
		CampProfileCaptureService _captureService,
		SquadRulesConfig _campRules = null,
		int _homeSeed = 0)
	{
		m_ProfileService = _profileService;
		m_Roster = _roster;
		m_SquadSpawner = _spawner;
		m_ProfileBridge = _profileBridge;
		m_CaptureService = _captureService;
		m_CampRules = _campRules;
		m_HomeSeed = _homeSeed;
	}

	public bool Initialize()
	{
		if (m_Initialized)
			return true;

		ResolveReferences();
		if (m_Roster == null)
			return false;

		m_System = SquadSystem.EnsureCampExists(m_CampRules);
		if (m_System == null)
			return false;

		ProfileSaveData profile = m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
		if (profile != null && profile.squads != null)
		{
			if (!m_System.LoadSquads(profile.squads, out string loadError) && m_LogStaging)
				Debug.LogWarning($"{nameof(CampSquadStagingService)}: squad load failed: {loadError}", this);
		}

		CollectSceneMarkers();
		AssignHomes();
		ApplyStaging(animate: false);

		m_System.Commands.SquadChanged += HandleSquadChanged;
		m_Initialized = true;
		return true;
	}
	#endregion

	#region Public Methods
	public bool TryGetHomeAssignment(UnitId _unitId, out CampHomeAssignment _assignment)
	{
		if (m_HomeById.TryGetValue(_unitId, out _assignment))
			return true;

		_assignment = null;
		return false;
	}

	public bool TryGetParkingSlot(GameObject _vehicleRoot, out int _parkingSlot)
	{
		_parkingSlot = -1;
		if (_vehicleRoot == null || m_Roster == null)
			return false;

		IReadOnlyList<GameObject> vehicles = m_Roster.Vehicles;
		for (int i = 0; i < vehicles.Count; i++)
		{
			if (vehicles[i] == _vehicleRoot)
			{
				_parkingSlot = CampSquadLayoutSolver.ResolveParkingIndex(i);
				return true;
			}
		}

		return false;
	}

	public bool TryGetParkingSlot(VehicleId _vehicleId, out int _parkingSlot)
	{
		_parkingSlot = -1;
		if (_vehicleId.IsEmpty || !VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
			return false;

		return TryGetParkingSlot(vehicle.gameObject, out _parkingSlot);
	}

	public static void TeleportVehicle(GameObject _vehicleRoot, Vector3 _position, Quaternion _rotation)
	{
		if (_vehicleRoot == null)
			return;

		Rigidbody[] bodies = _vehicleRoot.GetComponentsInChildren<Rigidbody>(true);
		var previousKinematic = new bool[bodies.Length];
		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody body = bodies[i];
			if (body == null)
				continue;

			previousKinematic[i] = body.isKinematic;
			if (!body.isKinematic)
			{
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
				body.isKinematic = true;
			}
		}

		NavMeshAgent[] agents = _vehicleRoot.GetComponentsInChildren<NavMeshAgent>(true);
		for (int i = 0; i < agents.Length; i++)
		{
			NavMeshAgent agent = agents[i];
			if (agent != null && agent.enabled && agent.isOnNavMesh)
				agent.ResetPath();
		}

		_vehicleRoot.transform.SetPositionAndRotation(_position, _rotation);
		Physics.SyncTransforms();

		for (int i = 0; i < bodies.Length; i++)
		{
			Rigidbody body = bodies[i];
			if (body == null)
				continue;

			if (!previousKinematic[i])
			{
				body.isKinematic = false;
				body.linearVelocity = Vector3.zero;
				body.angularVelocity = Vector3.zero;
			}
		}
	}
	#endregion

	#region Initialization Helpers
	private void ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Roster == null)
			m_Roster = CampRosterService.Instance;
		if (m_Roster == null)
			m_Roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (m_SquadSpawner == null)
			m_SquadSpawner = FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		if (m_ProfileBridge == null)
			m_ProfileBridge = CampMissionPrepProfileBridge.Active;
		if (m_CaptureService == null)
			m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
	}

	private void CollectSceneMarkers()
	{
		m_PadMarkers.Clear();
		CampSquadPadMarker[] pads = FindObjectsByType<CampSquadPadMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < pads.Length; i++)
		{
			CampSquadPadMarker pad = pads[i];
			if (pad != null)
				m_PadMarkers[pad.PadIndex] = pad;
		}

		m_ParkingMarkers.Clear();
		CampVehicleSpawnMarker[] vehicles = FindObjectsByType<CampVehicleSpawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < vehicles.Length; i++)
		{
			CampVehicleSpawnMarker marker = vehicles[i];
			if (marker != null)
				m_ParkingMarkers[marker.Index] = marker.transform;
		}
	}

	private void AssignHomes()
	{
		m_AllUnitIds.Clear();
		m_FreeUnitIds.Clear();
		m_UnitBuffer.Clear();
		if (m_Roster != null)
		{
			IReadOnlyList<GameObject> units = m_Roster.Units;
			for (int i = 0; i < units.Count; i++)
			{
				GameObject unit = units[i];
				if (unit == null)
					continue;

				m_UnitBuffer.Add(unit);
				UnitId unitId = UnitPersistentId.EnsureFor(unit);
				if (unitId.IsEmpty)
					continue;

				m_AllUnitIds.Add(unitId);
				if (m_System == null
				    || !m_System.Repository.TryGetMembership(unitId, out SquadMembership _))
					m_FreeUnitIds.Add(unitId);
			}
		}

		List<CampHomeMarker> markers = new List<CampHomeMarker>(CampHomeDistributor.MarkerCount);
		CampHomeMarker[] found = FindObjectsByType<CampHomeMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
		for (int i = 0; i < found.Length; i++)
		{
			if (found[i] != null)
				markers.Add(found[i]);
		}

		int[] capacities;
		m_HomePositions.Clear();
		if (markers.Count > 0)
		{
			markers.Sort((a, b) =>
			{
				int groupCompare = a.GroupIndex.CompareTo(b.GroupIndex);
				return groupCompare != 0 ? groupCompare : a.Index.CompareTo(b.Index);
			});

			int groupCount = 0;
			for (int i = 0; i < markers.Count; i++)
				groupCount = Mathf.Max(groupCount, markers[i].GroupIndex + 1);

			capacities = new int[groupCount];
			for (int i = 0; i < markers.Count; i++)
				capacities[markers[i].GroupIndex]++;

			for (int i = 0; i < markers.Count; i++)
				m_HomePositions.Add(markers[i].transform.position);
		}
		else
		{
			capacities = CampHomeDistributor.CreateDefaultCapacities();
			for (int group = 0; group < capacities.Length; group++)
			{
				for (int slot = 0; slot < capacities[group]; slot++)
					m_HomePositions.Add(CampHomeDistributor.DefaultMarkerPosition(group, slot));
			}
		}

		if (m_HomePositions.Count == 0)
			m_HomePositions.Add(Vector3.zero);

		m_HomeSeedUsed = m_HomeSeed != 0
			? m_HomeSeed
			: unchecked((int)(DateTime.UtcNow.Ticks & 0x7fffffff));
		CampHomeDistributor.Assign(capacities, m_AllUnitIds, m_FreeUnitIds, m_HomeSeedUsed, m_HomeAssignments);
		m_HomeById.Clear();
		for (int i = 0; i < m_HomeAssignments.Count; i++)
		{
			CampHomeAssignment assignment = m_HomeAssignments[i];
			if (assignment != null && !assignment.UnitId.IsEmpty)
				m_HomeById[assignment.UnitId] = assignment;
		}
	}
	#endregion

	#region Staging
	private void HandleSquadChanged(SquadChangedEvent _event)
	{
		if (!m_Initialized)
			return;

		m_CaptureService?.MarkDirty();
		ApplyStaging(animate: true);
	}

	private void ApplyStaging(bool animate)
	{
		if (m_System == null || m_Roster == null)
			return;

		var newUnitTargets = new Dictionary<UnitId, UnitTarget>(32);
		var newVehicleTargets = new Dictionary<VehicleId, VehicleTarget>(8);

		BuildSquadTargets(newUnitTargets, newVehicleTargets);
		BuildHomeTargets(newUnitTargets);
		BuildParkingTargets(newVehicleTargets);

		ApplyUnitTargets(newUnitTargets, animate);
		ApplyVehicleTargets(newVehicleTargets);

		m_UnitTargets = newUnitTargets;
		m_VehicleTargets = newVehicleTargets;
	}

	private void BuildSquadTargets(
		Dictionary<UnitId, UnitTarget> _unitTargets,
		Dictionary<VehicleId, VehicleTarget> _vehicleTargets)
	{
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null)
				continue;

			int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(squad.DisplayNumber);
			CampSquadLayoutSolver.FlattenSquadUnits(squad, m_SquadUnitBuffer);
			int unitCount = Mathf.Min(m_SquadUnitBuffer.Count, CampSquadLayoutSolver.UnitSlotsPerPad);
			for (int slot = 0; slot < unitCount; slot++)
			{
				UnitId unitId = m_SquadUnitBuffer[slot];
				if (unitId.IsEmpty)
					continue;

				ResolveUnitSlotTarget(padIndex, slot, unitCount, out Vector3 position, out Quaternion rotation);
				_unitTargets[unitId] = new UnitTarget
				{
					SquadId = squad.Id,
					PadIndex = padIndex,
					SlotIndex = slot,
					UnitCount = unitCount,
					AtHome = false,
					Position = position,
					Rotation = rotation
				};
			}

			if (squad.AssignedVehicle.HasValue && !squad.TransportHostSquadId.HasValue)
			{
				VehicleId vehicleId = squad.AssignedVehicle.Value;
				ResolveVehicleSlotTarget(padIndex, out Vector3 position, out Quaternion rotation);
				_vehicleTargets[vehicleId] = new VehicleTarget
				{
					HasSquad = true,
					SquadId = squad.Id,
					PadIndex = padIndex,
					ParkingSlot = -1,
					Position = position,
					Rotation = rotation
				};
			}
		}
	}

	private void BuildHomeTargets(Dictionary<UnitId, UnitTarget> _unitTargets)
	{
		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
		{
			GameObject unit = units[i];
			if (unit == null)
				continue;

			UnitId unitId = UnitPersistentId.EnsureFor(unit);
			if (unitId.IsEmpty || _unitTargets.ContainsKey(unitId))
				continue;

			Vector3 homePosition = Vector3.zero;
			if (m_HomeById.TryGetValue(unitId, out CampHomeAssignment assignment) && assignment != null)
			{
				int index = assignment.HomeIndex;
				if (index >= 0 && index < m_HomePositions.Count)
					homePosition = m_HomePositions[index];
				else if (m_HomePositions.Count > 0)
					homePosition = m_HomePositions[0];
			}

			_unitTargets[unitId] = new UnitTarget
			{
				SquadId = default,
				PadIndex = -1,
				SlotIndex = -1,
				UnitCount = 0,
				AtHome = true,
				Position = homePosition,
				Rotation = Quaternion.identity
			};
		}
	}

	private void BuildParkingTargets(Dictionary<VehicleId, VehicleTarget> _vehicleTargets)
	{
		IReadOnlyList<GameObject> vehicles = m_Roster.Vehicles;
		for (int i = 0; i < vehicles.Count; i++)
		{
			GameObject vehicleRoot = vehicles[i];
			if (vehicleRoot == null)
				continue;

			VehicleId vehicleId = VehiclePersistentId.EnsureFor(vehicleRoot);
			if (vehicleId.IsEmpty || _vehicleTargets.ContainsKey(vehicleId))
				continue;

			int parkingSlot = CampSquadLayoutSolver.ResolveParkingIndex(i);
			ResolveParkingTarget(parkingSlot, out Vector3 position, out Quaternion rotation);
			_vehicleTargets[vehicleId] = new VehicleTarget
			{
				HasSquad = false,
				SquadId = default,
				PadIndex = -1,
				ParkingSlot = parkingSlot,
				Position = position,
				Rotation = rotation
			};
		}
	}

	private void ApplyUnitTargets(Dictionary<UnitId, UnitTarget> _newTargets, bool _animate)
	{
		foreach (KeyValuePair<UnitId, UnitTarget> pair in _newTargets)
		{
			UnitId unitId = pair.Key;
			UnitTarget target = pair.Value;
			if (m_UnitTargets.TryGetValue(unitId, out UnitTarget previous) && previous.Matches(target))
				continue;

			if (!UnitPersistentId.TryResolve(unitId, out GameObject unitRoot) || unitRoot == null)
				continue;

			if (_animate && ApplyRunOrder(unitId, unitRoot, target.Position, target.Rotation))
				continue;

			WarpUnit(unitRoot, target.Position, target.Rotation);
		}
	}

	private void ApplyVehicleTargets(Dictionary<VehicleId, VehicleTarget> _newTargets)
	{
		foreach (KeyValuePair<VehicleId, VehicleTarget> pair in _newTargets)
		{
			VehicleId vehicleId = pair.Key;
			VehicleTarget target = pair.Value;
			if (m_VehicleTargets.TryGetValue(vehicleId, out VehicleTarget previous) && previous.Matches(target))
				continue;

			if (!VehiclePersistentId.TryResolve(vehicleId, out VehicleController vehicle) || vehicle == null)
				continue;

			TeleportVehicle(vehicle.gameObject, target.Position, target.Rotation);
		}
	}

	private bool ApplyRunOrder(UnitId _unitId, GameObject _unitRoot, Vector3 _position, Quaternion _rotation)
	{
		RtsUnitMember member = _unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		NavMeshAgent agent = _unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		if (member == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
			return false;

		if (UnitFallenStateUtility.IsFallenOrDead(member))
			return true;

		if (!NavMesh.SamplePosition(_position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
			return false;

		var path = new NavMeshPath();
		if (!NavMesh.CalculatePath(agent.transform.position, hit.position, NavMesh.AllAreas, path)
		    || path.status != NavMeshPathStatus.PathComplete)
		{
			return false;
		}

		float yaw = _rotation.eulerAngles.y;
		member.ClearPendingFormationSlotArrivalYaw();
		member.SetDestinationDirect(hit.position, UnitClickToMove.MoveTier.Run);
		member.IssueMoveOrder(hit.position, UnitClickToMove.MoveTier.Run);

		m_FacingVersions.TryGetValue(_unitId, out int version);
		version++;
		m_FacingVersions[_unitId] = version;
		if (isActiveAndEnabled)
			StartCoroutine(FaceOnArrivalRoutine(_unitId, member, agent, hit.position, yaw, version));
		return true;
	}

	private IEnumerator FaceOnArrivalRoutine(
		UnitId _unitId,
		RtsUnitMember _member,
		NavMeshAgent _agent,
		Vector3 _slotPosition,
		float _yawDegrees,
		int _version)
	{
		float minWaitUntil = Time.unscaledTime + 0.45f;
		float deadline = Time.realtimeSinceStartup + 60f;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (_member == null || _agent == null)
				yield break;
			if (!m_FacingVersions.TryGetValue(_unitId, out int currentVersion) || currentVersion != _version)
				yield break;

			if (Time.unscaledTime >= minWaitUntil
			    && !_member.HasActiveDestination
			    && !_agent.pathPending
			    && _agent.velocity.sqrMagnitude < 0.05f
			    && PlanarDistance(_member.transform.position, _slotPosition) < 1.2f)
			{
				break;
			}

			yield return null;
		}

		if (_member == null)
			yield break;
		if (!m_FacingVersions.TryGetValue(_unitId, out int finalVersion) || finalVersion != _version)
			yield break;
		if (UnitFallenStateUtility.IsFallenOrDead(_member))
			yield break;

		_member.SetWantedFacingAngle(_yawDegrees);
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		_a.y = 0f;
		_b.y = 0f;
		return Vector3.Distance(_a, _b);
	}

	private static void WarpUnit(GameObject _unitRoot, Vector3 _position, Quaternion _rotation)
	{
		RtsUnitMember member = _unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		member?.HardStop();

		NavMeshAgent agent = _unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		Vector3 targetPosition = _position;
		if (NavMesh.SamplePosition(_position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
			targetPosition = hit.position;

		if (agent != null && agent.enabled)
		{
			if (agent.isOnNavMesh)
			{
				agent.ResetPath();
				agent.Warp(targetPosition);
			}
			else
			{
				_unitRoot.transform.position = targetPosition;
			}
		}
		else
		{
			_unitRoot.transform.position = targetPosition;
		}

		Transform rotationRoot = agent != null ? agent.transform : _unitRoot.transform;
		rotationRoot.rotation = _rotation;
	}
	#endregion

	#region Target Resolution
	private void ResolveUnitSlotTarget(
		int _padIndex,
		int _slotIndex,
		int _unitCount,
		out Vector3 _position,
		out Quaternion _rotation)
	{
		if (m_PadMarkers.TryGetValue(_padIndex, out CampSquadPadMarker pad) && pad != null)
		{
			Vector3 front = pad.ResolveFrontDirection();
			Vector3 right = Vector3.Cross(Vector3.up, front).normalized;
			int count = Mathf.Clamp(_unitCount, 1, CampSquadLayoutSolver.UnitSlotsPerPad);
			int slot = Mathf.Clamp(_slotIndex, 0, count - 1);
			float offset = (slot - (count - 1) * 0.5f) * CampSquadLayoutSolver.SlotSpacing;
			_position = pad.transform.position
			            + front * CampSquadLayoutSolver.UnitRowForwardOffset
			            + right * offset;
			_rotation = Quaternion.LookRotation(front, Vector3.up);
			return;
		}

		_position = CampSquadLayoutSolver.ResolveUnitSlotPosition(_padIndex, _slotIndex, _unitCount);
		_rotation = CampSquadLayoutSolver.ResolveUnitFacingRotation();
	}

	private void ResolveVehicleSlotTarget(int _padIndex, out Vector3 _position, out Quaternion _rotation)
	{
		if (m_PadMarkers.TryGetValue(_padIndex, out CampSquadPadMarker pad)
		    && pad != null
		    && pad.VehicleSlot != null)
		{
			_position = pad.VehicleSlot.position;
			_rotation = pad.VehicleSlot.rotation;
			return;
		}

		_position = CampSquadLayoutSolver.ResolveVehicleSlotPosition(_padIndex);
		_rotation = CampSquadLayoutSolver.ResolveVehicleSlotRotation(_padIndex);
	}

	private void ResolveParkingTarget(int _parkingSlot, out Vector3 _position, out Quaternion _rotation)
	{
		if (m_ParkingMarkers.TryGetValue(_parkingSlot, out Transform marker) && marker != null)
		{
			_position = marker.position;
			_rotation = marker.rotation;
			return;
		}

		_position = CampSquadLayoutSolver.ResolveParkingPosition(_parkingSlot);
		_rotation = CampSquadLayoutSolver.ResolveParkingRotation(_parkingSlot);
	}
	#endregion
}
