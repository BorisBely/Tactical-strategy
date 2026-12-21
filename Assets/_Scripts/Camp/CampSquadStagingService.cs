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

	private struct SquadMemberSeed
	{
		public UnitId UnitId;
		public UnitTarget Target;
	}

	private sealed class SquadMemberState
	{
		public UnitId UnitId;
		public GameObject UnitRoot;
		public RtsUnitMember Member;
		public NavMeshAgent Agent;
		public UnitEquipment Equipment;
		public UnitWeaponReadyHandsLayer ReadyHands;
		public UnitTarget Target;
		public float SlotYaw;
		public Vector3 SlotPosition;
		public bool IsNewcomer;
		public bool Launched;
		public bool MoveIssued;
		public float LaunchedAt;
		public Vector3 LaunchPosition;
		public bool HasMovedSinceLaunch;
		public bool Reported;
		public bool Skipped;
		public bool FacingIssued;
		public bool PriorityOverridden;
		public int OriginalAvoidancePriority;
		public bool EarlyStopOverridden;
	}

	private sealed class SquadStagingSession
	{
		public SquadId SquadId;
		public Coroutine Routine;
		public readonly List<SquadMemberState> Members = new List<SquadMemberState>(CampSquadLayoutSolver.UnitSlotsPerPad);
	}
	#endregion

	#region Private Fields
	private const float c_SquadSpaceGateTimeoutSeconds = 2.5f;
	private const float c_SquadArrivalTimeoutSeconds = 30f;
	private const float c_SquadQuietSeconds = 0.25f;
	private const float c_SquadFacingTimeoutSeconds = 2.5f;
	private const float c_SquadFacingToleranceDegrees = 2f;
	private const float c_SquadArrivalRadius = 1.2f;
	private const float c_SquadArrivalMinWaitSeconds = 0.45f;
	private const float c_SquadShortMoveMaxDistance = 1.0f;
	private const float c_SquadQuietSpeed = 0.1f;
	// Slot spacing 0.9 m is below two default 0.5 m avoidance radii; keep formation agents from pushing each other out.
	private const float c_SquadStagingAvoidanceRadius = 0.35f;
	private const int c_SettledAvoidancePriority = 10;
	private const int c_NewcomerAvoidancePriority = 80;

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
	private readonly Dictionary<UnitId, float> m_FormationRadiusOriginal = new Dictionary<UnitId, float>(32);
	private readonly Dictionary<SquadId, SquadStagingSession> m_SquadSessions = new Dictionary<SquadId, SquadStagingSession>(CampSquadLayoutSolver.PadCount);
	private readonly List<SquadMemberSeed> m_SquadSeedBuffer = new List<SquadMemberSeed>(CampSquadLayoutSolver.UnitSlotsPerPad);
	private readonly List<SquadId> m_SeenSquadBuffer = new List<SquadId>(CampSquadLayoutSolver.PadCount);
	private readonly List<SquadId> m_SessionRemoveBuffer = new List<SquadId>(CampSquadLayoutSolver.PadCount);
	private readonly List<UnitId> m_UnitRemoveBuffer = new List<UnitId>(32);
	private NavMeshPath m_ReusableNavPath;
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

	private void OnDisable()
	{
		CancelAllSquadSessions();
	}

	private void OnDestroy()
	{
		CancelAllSquadSessions();
		RestoreAllFormationRadii();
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

		if (!animate)
			CancelAllSquadSessions();
		UpdateFormationRadii(newUnitTargets);

		ApplyUnitTargets(newUnitTargets, animate);
		if (animate)
			UpdateSquadSessions(newUnitTargets);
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

			if (_animate && !target.AtHome)
				continue;

			if (_animate)
			{
				RtsUnitMember preciseMember = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
				if (preciseMember != null)
					preciseMember.SetStagingPreciseMovement(true);
				if (TryIssueRunOrder(unitRoot, target.Position, out Vector3 resolvedPosition, out bool skipped))
				{
					StartHomeFacingRoutine(unitId, unitRoot, resolvedPosition, target.Rotation.eulerAngles.y, preciseMember);
					continue;
				}

				if (preciseMember != null)
					preciseMember.SetStagingPreciseMovement(false);
				if (skipped)
					continue;
			}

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

	private void UpdateSquadSessions(Dictionary<UnitId, UnitTarget> _newTargets)
	{
		m_SeenSquadBuffer.Clear();
		SquadRepository repository = m_System.Repository;
		for (int i = 0; i < repository.Order.Count; i++)
		{
			SquadDefinition squad = repository.GetSquad(repository.Order[i]);
			if (squad == null)
				continue;

			m_SeenSquadBuffer.Add(squad.Id);
			m_SquadSeedBuffer.Clear();
			CampSquadLayoutSolver.FlattenSquadUnits(squad, m_SquadUnitBuffer);
			int unitCount = Mathf.Min(m_SquadUnitBuffer.Count, CampSquadLayoutSolver.UnitSlotsPerPad);
			for (int slot = 0; slot < unitCount; slot++)
			{
				UnitId unitId = m_SquadUnitBuffer[slot];
				if (unitId.IsEmpty)
					continue;
				if (!_newTargets.TryGetValue(unitId, out UnitTarget target) || target.AtHome)
					continue;

				m_SquadSeedBuffer.Add(new SquadMemberSeed { UnitId = unitId, Target = target });
			}

			m_SquadSessions.TryGetValue(squad.Id, out SquadStagingSession existing);
			bool targetChanged = false;
			for (int s = 0; s < m_SquadSeedBuffer.Count; s++)
			{
				SquadMemberSeed seed = m_SquadSeedBuffer[s];
				if (!m_UnitTargets.TryGetValue(seed.UnitId, out UnitTarget previous) || !previous.Matches(seed.Target))
				{
					targetChanged = true;
					break;
				}
			}

			bool dirty = existing == null
				? targetChanged
				: targetChanged || SessionNeedsRebuild(existing);
			if (!dirty)
				continue;

			if (existing != null)
				CancelSquadSession(existing);

			if (m_SquadSeedBuffer.Count == 0)
				continue;

			SquadStagingSession session = BuildSquadSession(squad.Id, existing);
			if (session == null)
				continue;

			if (!isActiveAndEnabled)
			{
				for (int m = 0; m < session.Members.Count; m++)
				{
					SquadMemberState state = session.Members[m];
					if (state.Skipped || state.Reported || !state.IsNewcomer || state.Launched)
						continue;
					state.Launched = true;
					IssueSquadMemberMove(state);
				}

				for (int m = 0; m < session.Members.Count; m++)
				{
					RestoreEarlyStopSuppression(session.Members[m]);
					RestoreAvoidancePriority(session.Members[m]);
				}
				continue;
			}

			m_SquadSessions[squad.Id] = session;
			if (HasActiveSessionMembers(session))
				session.Routine = StartCoroutine(RunSquadStagingSession(session));
		}

		m_SessionRemoveBuffer.Clear();
		foreach (KeyValuePair<SquadId, SquadStagingSession> pair in m_SquadSessions)
		{
			if (!m_SeenSquadBuffer.Contains(pair.Key))
				m_SessionRemoveBuffer.Add(pair.Key);
		}

		for (int i = 0; i < m_SessionRemoveBuffer.Count; i++)
		{
			if (m_SquadSessions.TryGetValue(m_SessionRemoveBuffer[i], out SquadStagingSession session))
				CancelSquadSession(session);
		}
	}

	private bool SessionNeedsRebuild(SquadStagingSession _session)
	{
		if (_session.Members.Count != m_SquadSeedBuffer.Count)
			return true;

		for (int i = 0; i < m_SquadSeedBuffer.Count; i++)
		{
			SquadMemberSeed seed = m_SquadSeedBuffer[i];
			SquadMemberState state = FindSessionMember(_session, seed.UnitId);
			if (state == null || !TargetMatches(state, seed.Target))
				return true;
		}

		return false;
	}

	private static SquadMemberState FindSessionMember(SquadStagingSession _session, UnitId _unitId)
	{
		for (int i = 0; i < _session.Members.Count; i++)
		{
			if (_session.Members[i].UnitId == _unitId)
				return _session.Members[i];
		}

		return null;
	}

	private static bool TargetMatches(SquadMemberState _state, in UnitTarget _target)
	{
		return _state.Target.SquadId == _target.SquadId
		       && _state.Target.PadIndex == _target.PadIndex
		       && _state.Target.SlotIndex == _target.SlotIndex
		       && _state.Target.UnitCount == _target.UnitCount
		       && _state.Target.AtHome == _target.AtHome
		       && (_state.Target.Position - _target.Position).sqrMagnitude < 0.0001f
		       && Quaternion.Angle(_state.Target.Rotation, _target.Rotation) < 0.1f;
	}

	private SquadStagingSession BuildSquadSession(SquadId _squadId, SquadStagingSession _oldSession)
	{
		var session = new SquadStagingSession { SquadId = _squadId };
		for (int i = 0; i < m_SquadSeedBuffer.Count; i++)
		{
			SquadMemberSeed seed = m_SquadSeedBuffer[i];
			UnitId unitId = seed.UnitId;
			UnitTarget target = seed.Target;
			SquadMemberState oldState = _oldSession != null ? FindSessionMember(_oldSession, unitId) : null;
			bool sameOldTarget = oldState != null && TargetMatches(oldState, target);

			var state = new SquadMemberState
			{
				UnitId = unitId,
				Target = target,
				SlotYaw = target.Rotation.eulerAngles.y,
				SlotPosition = target.Position,
				IsNewcomer = !m_UnitTargets.TryGetValue(unitId, out UnitTarget previous)
				             || previous.AtHome
				             || previous.SquadId != _squadId
			};

			if (sameOldTarget)
			{
				state.IsNewcomer = oldState.IsNewcomer;
				state.Launched = oldState.Launched;
				state.MoveIssued = oldState.MoveIssued;
				state.LaunchedAt = oldState.LaunchedAt;
				state.LaunchPosition = oldState.LaunchPosition;
				state.HasMovedSinceLaunch = oldState.HasMovedSinceLaunch;
				state.Reported = oldState.Reported;
				state.Skipped = oldState.Skipped;
				state.FacingIssued = oldState.FacingIssued;
			}

			ResolveSessionMember(state);
			if (!state.Skipped)
				ApplyStagingAvoidanceRadius(state);
			session.Members.Add(state);
		}

		for (int i = 0; i < session.Members.Count; i++)
		{
			SquadMemberState state = session.Members[i];
			if (state.Skipped || state.Reported || state.IsNewcomer || state.Launched)
				continue;

			bool targetChanged = !m_UnitTargets.TryGetValue(state.UnitId, out UnitTarget previous)
			                     || !previous.Matches(state.Target);
			if (targetChanged)
				IssueSquadMemberMove(state);
			else
				state.Launched = true;
		}

		return session;
	}

	private static void ResolveSessionMember(SquadMemberState _state)
	{
		if (!UnitPersistentId.TryResolve(_state.UnitId, out GameObject unitRoot) || unitRoot == null)
		{
			_state.Skipped = true;
			_state.Reported = true;
			return;
		}

		_state.UnitRoot = unitRoot;
		_state.Member = unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		_state.Agent = unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		if (_state.Member == null)
			return;

		_state.Equipment = _state.Member.GetComponent<UnitEquipment>();
		_state.ReadyHands = _state.Member.GetComponent<UnitWeaponReadyHandsLayer>();
		if (UnitFallenStateUtility.IsFallenOrDead(_state.Member))
		{
			_state.Skipped = true;
			_state.Reported = true;
		}
	}

	private static bool HasActiveSessionMembers(SquadStagingSession _session)
	{
		for (int i = 0; i < _session.Members.Count; i++)
		{
			if (!_session.Members[i].Skipped)
				return true;
		}

		return false;
	}

	private void IssueSquadMemberMove(SquadMemberState _state)
	{
		if (_state == null || _state.Skipped || _state.Reported)
			return;

		if (_state.UnitRoot == null)
		{
			MarkSessionMemberSkipped(_state);
			return;
		}

		if (_state.Member != null && UnitFallenStateUtility.IsFallenOrDead(_state.Member))
		{
			MarkSessionMemberSkipped(_state);
			return;
		}

		Vector3 launchPosition = _state.Member != null ? _state.Member.transform.position : _state.UnitRoot.transform.position;
		ApplyStagingAvoidanceRadius(_state);
		ApplyEarlyStopSuppression(_state);
		if (TryIssueRunOrder(_state.UnitRoot, _state.Target.Position, out Vector3 resolvedPosition, out bool skipped))
		{
			_state.SlotPosition = resolvedPosition;
			_state.Launched = true;
			_state.MoveIssued = true;
			_state.LaunchedAt = Time.realtimeSinceStartup;
			_state.LaunchPosition = launchPosition;
			_state.HasMovedSinceLaunch = false;
			_state.Reported = false;
			return;
		}

		if (skipped)
		{
			MarkSessionMemberSkipped(_state);
			return;
		}

		RestoreEarlyStopSuppression(_state);
		WarpUnit(_state.UnitRoot, _state.Target.Position, _state.Target.Rotation);
		_state.SlotPosition = _state.Target.Position;
		_state.Launched = true;
		_state.MoveIssued = false;
		_state.Reported = true;
		_state.FacingIssued = false;
		ApplySettledPriority(_state);
	}

	private void MarkSessionMemberSkipped(SquadMemberState _state)
	{
		_state.Skipped = true;
		_state.Launched = true;
		_state.MoveIssued = false;
		_state.Reported = true;
		_state.FacingIssued = false;
		RestoreEarlyStopSuppression(_state);
		RestoreAvoidanceRadius(_state);
		RestoreAvoidancePriority(_state);
	}

	private bool TryIssueRunOrder(
		GameObject _unitRoot,
		Vector3 _position,
		out Vector3 _resolvedPosition,
		out bool _skipped)
	{
		_resolvedPosition = _position;
		_skipped = false;
		if (_unitRoot == null)
			return false;

		RtsUnitMember member = _unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		NavMeshAgent agent = _unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		UnitNavLocomotionDriver driver = _unitRoot.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		if (member == null || driver == null || agent == null || !agent.enabled || !agent.isOnNavMesh)
			return false;

		if (UnitFallenStateUtility.IsFallenOrDead(member))
		{
			_skipped = true;
			return false;
		}

		if (!NavMesh.SamplePosition(_position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
			return false;

		if (m_ReusableNavPath == null)
			m_ReusableNavPath = new NavMeshPath();
		if (!NavMesh.CalculatePath(agent.transform.position, hit.position, NavMesh.AllAreas, m_ReusableNavPath)
		    || m_ReusableNavPath.status != NavMeshPathStatus.PathComplete)
		{
			return false;
		}

		_resolvedPosition = hit.position;
		UnitClickToMove.MoveTier moveTier = PlanarDistance(agent.transform.position, hit.position) <= c_SquadShortMoveMaxDistance
			? UnitClickToMove.MoveTier.Walk
			: UnitClickToMove.MoveTier.Run;
		UnitNavLocomotionDriver.MoveTier navTier = moveTier == UnitClickToMove.MoveTier.Walk
			? UnitNavLocomotionDriver.MoveTier.Walk
			: UnitNavLocomotionDriver.MoveTier.Run;
		member.ClearPendingFormationSlotArrivalYaw();
		member.SetDestinationDirect(hit.position, moveTier);
		return driver.IssueNavOrder(hit.position, navTier);
	}

	private void StartHomeFacingRoutine(
		UnitId _unitId,
		GameObject _unitRoot,
		Vector3 _slotPosition,
		float _yawDegrees,
		RtsUnitMember _preciseMember)
	{
		RtsUnitMember member = _unitRoot.GetComponentInChildren<RtsUnitMember>(true);
		NavMeshAgent agent = _unitRoot.GetComponentInChildren<NavMeshAgent>(true);
		if (member == null || agent == null)
		{
			if (_preciseMember != null)
				_preciseMember.SetStagingPreciseMovement(false);
			return;
		}

		m_FacingVersions.TryGetValue(_unitId, out int version);
		version++;
		m_FacingVersions[_unitId] = version;
		if (isActiveAndEnabled)
			StartCoroutine(FaceOnArrivalRoutine(_unitId, member, agent, _slotPosition, _yawDegrees, version, _preciseMember));
		else if (_preciseMember != null)
			_preciseMember.SetStagingPreciseMovement(false);
	}

	private IEnumerator RunSquadStagingSession(SquadStagingSession _session)
	{
		float startedAt = Time.realtimeSinceStartup;
		for (int i = 0; i < _session.Members.Count; i++)
		{
			SquadMemberState state = _session.Members[i];
			if (state.Skipped)
				continue;
			if (state.Reported)
				ApplySettledPriority(state);
			else if (state.IsNewcomer && state.Launched)
				ApplyNewcomerPriority(state);
		}

		float spaceDeadline = Time.realtimeSinceStartup + c_SquadSpaceGateTimeoutSeconds;
		while (true)
		{
			if (!IsSessionCurrent(_session))
				yield break;

			bool waitingForExisting = false;
			for (int i = 0; i < _session.Members.Count; i++)
			{
				SquadMemberState state = _session.Members[i];
				if (state.Skipped || state.Reported || state.IsNewcomer)
					continue;

				if (!state.Launched)
				{
					if (IsNearSlot(state) && IsMemberIdle(state))
						MarkSessionMemberReported(state);
					else if (IsNearSlot(state))
						waitingForExisting = true;
					else
						MarkSessionMemberSkipped(state);
					continue;
				}

				if (IsMemberArrived(state))
					MarkSessionMemberReported(state);
				else
					waitingForExisting = true;
			}

			if (!waitingForExisting || Time.realtimeSinceStartup >= spaceDeadline)
				break;

			yield return null;
		}

		if (!IsSessionCurrent(_session))
			yield break;

		for (int i = 0; i < _session.Members.Count; i++)
		{
			SquadMemberState state = _session.Members[i];
			if (state.Skipped || state.Reported || !state.IsNewcomer || state.Launched)
				continue;

			if (HasActiveOwnOrder(state))
			{
				MarkSessionMemberSkipped(state);
				continue;
			}

			ApplyNewcomerPriority(state);
			state.Launched = true;
			IssueSquadMemberMove(state);
		}

		float deadline = startedAt + c_SquadArrivalTimeoutSeconds;
		float quietSince = -1f;
		bool facingRequested = false;
		float facingDeadline = 0f;
		int recheckAttempts = 0;

		while (Time.realtimeSinceStartup < deadline)
		{
			if (!IsSessionCurrent(_session))
				yield break;

			bool allReported = true;
			bool anyMotion = false;
			for (int i = 0; i < _session.Members.Count; i++)
			{
				SquadMemberState state = _session.Members[i];
				if (state.Skipped)
					continue;

				if (!state.Reported)
				{
					if (!state.Launched)
					{
						allReported = false;
						continue;
					}

					if (IsMemberArrived(state))
						MarkSessionMemberReported(state);
					else
					{
						allReported = false;
						continue;
					}
				}

				if (HasActiveOwnOrder(state))
					continue;

				if (PlanarSpeedSqr(state.Agent) > c_SquadQuietSpeed * c_SquadQuietSpeed
				    || (state.Agent != null && state.Agent.pathPending))
				{
					anyMotion = true;
				}
			}

			if (!allReported || anyMotion)
			{
				quietSince = -1f;
				facingRequested = false;
				yield return null;
				continue;
			}

			if (quietSince < 0f)
			{
				quietSince = Time.realtimeSinceStartup;
				yield return null;
				continue;
			}

			if (!facingRequested)
			{
				if (recheckAttempts >= 3)
					break;
				if (Time.realtimeSinceStartup - quietSince < c_SquadQuietSeconds)
				{
					yield return null;
					continue;
				}

				recheckAttempts++;
				RecheckSquadFacing(_session);
				facingRequested = true;
				facingDeadline = Time.realtimeSinceStartup + c_SquadFacingTimeoutSeconds;
				yield return null;
				continue;
			}

			if (AreEligibleMembersFacingSettled(_session))
				break;

			if (Time.realtimeSinceStartup >= facingDeadline)
			{
				facingRequested = false;
				quietSince = -1f;
			}

			yield return null;
		}

		if (m_SquadSessions.TryGetValue(_session.SquadId, out SquadStagingSession current)
		    && ReferenceEquals(current, _session))
		{
			m_SquadSessions.Remove(_session.SquadId);
		}

		_session.Routine = null;
		for (int i = 0; i < _session.Members.Count; i++)
		{
			RestoreEarlyStopSuppression(_session.Members[i]);
			RestoreAvoidancePriority(_session.Members[i]);
		}
	}

	private bool IsSessionCurrent(SquadStagingSession _session)
	{
		return _session != null
		       && m_SquadSessions.TryGetValue(_session.SquadId, out SquadStagingSession current)
		       && ReferenceEquals(current, _session);
	}

	private void CancelAllSquadSessions()
	{
		if (m_SquadSessions.Count == 0)
			return;

		m_SessionRemoveBuffer.Clear();
		foreach (KeyValuePair<SquadId, SquadStagingSession> pair in m_SquadSessions)
			m_SessionRemoveBuffer.Add(pair.Key);
		for (int i = 0; i < m_SessionRemoveBuffer.Count; i++)
		{
			if (m_SquadSessions.TryGetValue(m_SessionRemoveBuffer[i], out SquadStagingSession session))
				CancelSquadSession(session);
		}

		m_SquadSessions.Clear();
		m_SessionRemoveBuffer.Clear();
	}

	private void CancelSquadSession(SquadStagingSession _session)
	{
		if (_session == null)
			return;

		if (_session.Routine != null)
			StopCoroutine(_session.Routine);
		_session.Routine = null;
		for (int i = 0; i < _session.Members.Count; i++)
		{
			RestoreEarlyStopSuppression(_session.Members[i]);
			RestoreAvoidancePriority(_session.Members[i]);
		}

		if (m_SquadSessions.TryGetValue(_session.SquadId, out SquadStagingSession current)
		    && ReferenceEquals(current, _session))
		{
			m_SquadSessions.Remove(_session.SquadId);
		}
	}

	private void MarkSessionMemberReported(SquadMemberState _state)
	{
		if (_state.Reported)
			return;

		_state.Reported = true;
		_state.FacingIssued = false;
		RestoreEarlyStopSuppression(_state);
		ApplySettledPriority(_state);
		RequestMemberFacing(_state);
	}

	private void RecheckSquadFacing(SquadStagingSession _session)
	{
		for (int i = 0; i < _session.Members.Count; i++)
			RequestMemberFacing(_session.Members[i]);
	}

	private void RequestMemberFacing(SquadMemberState _state)
	{
		if (_state == null || _state.Skipped || !_state.Reported || !IsEligibleForFacing(_state))
			return;

		RtsUnitMember member = _state.Member;
		if (member == null)
			return;
		if (member.HasWantedFacing || member.IsRotatingToRouteFacing)
			return;

		float desiredBodyYaw = ResolveDesiredBodyYaw(_state);
		float error = Mathf.Abs(Mathf.DeltaAngle(member.transform.eulerAngles.y, desiredBodyYaw));
		if (error <= c_SquadFacingToleranceDegrees)
		{
			_state.FacingIssued = false;
			return;
		}

		if (member.HasExplicitLookDirection)
			return;

		member.SetWantedFacingAngle(_state.SlotYaw);
		_state.FacingIssued = true;
	}

	private bool AreEligibleMembersFacingSettled(SquadStagingSession _session)
	{
		for (int i = 0; i < _session.Members.Count; i++)
		{
			SquadMemberState state = _session.Members[i];
			if (state.Skipped || !state.Reported || !IsEligibleForFacing(state))
				continue;

			RtsUnitMember member = state.Member;
			if (member == null)
				continue;
			if (member.HasWantedFacing || member.IsRotatingToRouteFacing)
			{
				if (state.FacingIssued)
					return false;
				continue;
			}

			float desiredBodyYaw = ResolveDesiredBodyYaw(state);
			float error = Mathf.Abs(Mathf.DeltaAngle(member.transform.eulerAngles.y, desiredBodyYaw));
			if (error <= c_SquadFacingToleranceDegrees)
			{
				state.FacingIssued = false;
				continue;
			}

			if (state.FacingIssued)
				return false;
			if (member.HasExplicitLookDirection)
				continue;

			return false;
		}

		return true;
	}

	private static float ResolveDesiredBodyYaw(SquadMemberState _state)
	{
		if (_state.Member == null)
			return _state.SlotYaw;

		return UnitHorizontalFacingUtility.ResolveHorizontalFacingBodyYaw(
			_state.Member.transform,
			_state.Equipment,
			_state.ReadyHands,
			_state.SlotYaw);
	}

	private bool IsEligibleForFacing(SquadMemberState _state)
	{
		if (_state.Member == null || _state.Agent == null)
			return false;
		if (UnitFallenStateUtility.IsFallenOrDead(_state.Member))
			return false;
		if (HasActiveOwnOrder(_state))
			return false;
		if (!_state.Agent.enabled || !_state.Agent.isOnNavMesh || _state.Agent.pathPending)
			return false;
		if (PlanarSpeedSqr(_state.Agent) > c_SquadQuietSpeed * c_SquadQuietSpeed)
			return false;
		return IsNearSlot(_state);
	}

	private static bool HasActiveOwnOrder(SquadMemberState _state)
	{
		if (_state.Member == null)
			return false;
		return _state.Member.HasActiveDestination
		       || _state.Member.HasQueuedCommands
		       || _state.Member.HasPendingRtsCommand;
	}

	private bool IsMemberArrived(SquadMemberState _state)
	{
		if (_state.Member == null || _state.Agent == null)
			return true;
		if (UnitFallenStateUtility.IsFallenOrDead(_state.Member))
		{
			MarkSessionMemberSkipped(_state);
			return true;
		}

		if (HasActiveOwnOrder(_state))
			return false;
		if (!_state.Agent.enabled || !_state.Agent.isOnNavMesh || _state.Agent.pathPending)
			return false;
		if (_state.MoveIssued)
		{
			if (Time.realtimeSinceStartup - _state.LaunchedAt < c_SquadArrivalMinWaitSeconds)
				return false;
			if (!_state.HasMovedSinceLaunch)
			{
				Vector3 current = _state.Member.transform.position;
				if (PlanarDistance(current, _state.LaunchPosition) > 0.15f)
					_state.HasMovedSinceLaunch = true;
				else if (PlanarDistance(current, _state.SlotPosition) > 0.2f)
					return false;
			}
		}

		if (PlanarSpeedSqr(_state.Agent) > c_SquadQuietSpeed * c_SquadQuietSpeed)
			return false;
		return IsNearSlot(_state);
	}

	private static bool IsMemberIdle(SquadMemberState _state)
	{
		if (_state.Member == null)
			return true;
		if (HasActiveOwnOrder(_state))
			return false;
		if (_state.Agent == null)
			return true;
		if (!_state.Agent.enabled || !_state.Agent.isOnNavMesh || _state.Agent.pathPending)
			return false;
		return PlanarSpeedSqr(_state.Agent) <= c_SquadQuietSpeed * c_SquadQuietSpeed;
	}

	private static bool IsNearSlot(SquadMemberState _state)
	{
		if (_state.Member == null)
			return false;
		return PlanarDistance(_state.Member.transform.position, _state.SlotPosition) <= c_SquadArrivalRadius;
	}

	private static float PlanarSpeedSqr(NavMeshAgent _agent)
	{
		if (_agent == null)
			return 0f;
		Vector3 velocity = _agent.velocity;
		velocity.y = 0f;
		return velocity.sqrMagnitude;
	}

	private static void ApplySettledPriority(SquadMemberState _state)
	{
		if (_state.Agent == null || !_state.Agent.enabled)
			return;
		if (!_state.PriorityOverridden)
		{
			_state.OriginalAvoidancePriority = _state.Agent.avoidancePriority;
			_state.PriorityOverridden = true;
		}

		_state.Agent.avoidancePriority = Mathf.Min(_state.OriginalAvoidancePriority, c_SettledAvoidancePriority);
	}

	private static void ApplyNewcomerPriority(SquadMemberState _state)
	{
		if (_state.Agent == null || !_state.Agent.enabled)
			return;
		if (!_state.PriorityOverridden)
		{
			_state.OriginalAvoidancePriority = _state.Agent.avoidancePriority;
			_state.PriorityOverridden = true;
		}

		_state.Agent.avoidancePriority = Mathf.Max(_state.OriginalAvoidancePriority, c_NewcomerAvoidancePriority);
	}

	private static void RestoreAvoidancePriority(SquadMemberState _state)
	{
		if (!_state.PriorityOverridden)
			return;
		if (_state.Agent != null && _state.Agent.enabled)
			_state.Agent.avoidancePriority = _state.OriginalAvoidancePriority;
		_state.PriorityOverridden = false;
	}

	private static void ApplyEarlyStopSuppression(SquadMemberState _state)
	{
		if (_state.Member == null || _state.EarlyStopOverridden)
			return;
		_state.Member.SetStagingPreciseMovement(true);
		_state.EarlyStopOverridden = true;
	}

	private static void RestoreEarlyStopSuppression(SquadMemberState _state)
	{
		if (!_state.EarlyStopOverridden)
			return;
		if (_state.Member != null)
			_state.Member.SetStagingPreciseMovement(false);
		_state.EarlyStopOverridden = false;
	}

	private void ApplyStagingAvoidanceRadius(SquadMemberState _state)
	{
		if (_state.Agent == null || !_state.Agent.enabled)
			return;
		if (!m_FormationRadiusOriginal.TryGetValue(_state.UnitId, out float originalRadius))
		{
			originalRadius = _state.Agent.radius;
			m_FormationRadiusOriginal[_state.UnitId] = originalRadius;
		}

		_state.Agent.radius = Mathf.Min(originalRadius, c_SquadStagingAvoidanceRadius);
	}

	private void RestoreAvoidanceRadius(SquadMemberState _state)
	{
		RestoreFormationRadius(_state.UnitId);
	}

	private void UpdateFormationRadii(Dictionary<UnitId, UnitTarget> _newTargets)
	{
		m_UnitRemoveBuffer.Clear();
		foreach (KeyValuePair<UnitId, float> pair in m_FormationRadiusOriginal)
		{
			if (!_newTargets.TryGetValue(pair.Key, out UnitTarget target) || target.AtHome)
				m_UnitRemoveBuffer.Add(pair.Key);
		}

		for (int i = 0; i < m_UnitRemoveBuffer.Count; i++)
			RestoreFormationRadius(m_UnitRemoveBuffer[i]);
		m_UnitRemoveBuffer.Clear();

		foreach (KeyValuePair<UnitId, UnitTarget> pair in _newTargets)
		{
			if (pair.Value.AtHome)
				continue;
			if (!UnitPersistentId.TryResolve(pair.Key, out GameObject unitRoot) || unitRoot == null)
				continue;
			NavMeshAgent agent = unitRoot.GetComponentInChildren<NavMeshAgent>(true);
			if (agent == null || !agent.enabled)
				continue;
			if (!m_FormationRadiusOriginal.TryGetValue(pair.Key, out float originalRadius))
			{
				originalRadius = agent.radius;
				m_FormationRadiusOriginal[pair.Key] = originalRadius;
			}

			agent.radius = Mathf.Min(originalRadius, c_SquadStagingAvoidanceRadius);
		}
	}

	private void RestoreFormationRadius(UnitId _unitId)
	{
		if (!m_FormationRadiusOriginal.TryGetValue(_unitId, out float originalRadius))
			return;
		if (UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) && unitRoot != null)
		{
			NavMeshAgent agent = unitRoot.GetComponentInChildren<NavMeshAgent>(true);
			if (agent != null && agent.enabled)
				agent.radius = originalRadius;
		}

		m_FormationRadiusOriginal.Remove(_unitId);
	}

	private void RestoreAllFormationRadii()
	{
		if (m_FormationRadiusOriginal.Count == 0)
			return;
		m_UnitRemoveBuffer.Clear();
		foreach (KeyValuePair<UnitId, float> pair in m_FormationRadiusOriginal)
			m_UnitRemoveBuffer.Add(pair.Key);
		for (int i = 0; i < m_UnitRemoveBuffer.Count; i++)
			RestoreFormationRadius(m_UnitRemoveBuffer[i]);
		m_UnitRemoveBuffer.Clear();
	}

	private IEnumerator FaceOnArrivalRoutine(
		UnitId _unitId,
		RtsUnitMember _member,
		NavMeshAgent _agent,
		Vector3 _slotPosition,
		float _yawDegrees,
		int _version,
		RtsUnitMember _preciseMember)
	{
		float minWaitUntil = Time.unscaledTime + 0.45f;
		float deadline = Time.realtimeSinceStartup + 60f;
		while (Time.realtimeSinceStartup < deadline)
		{
			if (_member == null || _agent == null)
			{
				if (_preciseMember != null)
					_preciseMember.SetStagingPreciseMovement(false);
				yield break;
			}

			if (!m_FacingVersions.TryGetValue(_unitId, out int currentVersion) || currentVersion != _version)
			{
				if (_preciseMember != null)
					_preciseMember.SetStagingPreciseMovement(false);
				yield break;
			}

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

		if (_preciseMember != null)
			_preciseMember.SetStagingPreciseMovement(false);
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
