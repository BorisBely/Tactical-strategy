using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampSquadPreviewBridge : MonoBehaviour
{
	#region Static Access
	private static CampSquadPreviewBridge s_Instance;

	public static CampSquadPreviewBridge Instance => s_Instance;
	#endregion

	#region Serialized Fields
	[SerializeField] private CampCameraDirector m_CameraDirector;
	[SerializeField] private CampSquadStagingService m_StagingService;
	#endregion

	#region Public Properties
	public CampCameraDirector Director => m_CameraDirector;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Debug.LogWarning($"{nameof(CampSquadPreviewBridge)}: duplicate instance ignored.", this);
			return;
		}

		s_Instance = this;
		ResolveReferences();
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Configuration
	public void Configure(CampCameraDirector _director, CampSquadStagingService _stagingService)
	{
		m_CameraDirector = _director;
		m_StagingService = _stagingService;
	}
	#endregion

	#region Public Methods
	public bool RequestSquad(SquadId _squadId)
	{
		if (!IsPreviewAllowed())
			return false;

		SquadDefinition squad = SquadSystem.Instance != null
			? SquadSystem.Instance.Repository.GetSquad(_squadId)
			: null;
		if (squad == null)
			return false;

		int padIndex = CampSquadLayoutSolver.PadIndexForSquadNumber(squad.DisplayNumber);
		return ResolveDirector() != null && ResolveDirector().FocusSquadPad(padIndex);
	}

	public bool RequestSquadVehicle(SquadId _squadId, VehicleId _vehicleId)
	{
		return RequestSquad(_squadId);
	}

	public bool RequestUnit(UnitId _unitId)
	{
		if (!IsPreviewAllowed())
			return false;
		if (!UnitPersistentId.TryResolve(_unitId, out GameObject unitRoot) || unitRoot == null)
			return false;

		CampCameraDirector director = ResolveDirector();
		return director != null && director.FocusUnit(unitRoot);
	}

	public bool RequestParkingVehicle(VehicleId _vehicleId)
	{
		if (!IsPreviewAllowed())
			return false;
		if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
			return false;

		int parkingSlot = ResolveParkingSlot(vehicle);
		if (parkingSlot < 0)
			return false;

		CampCameraDirector director = ResolveDirector();
		return director != null && director.FocusParkingSlot(parkingSlot);
	}
	#endregion

	#region Private Helpers
	private void ResolveReferences()
	{
		if (m_CameraDirector == null)
			m_CameraDirector = FindAnyObjectByType<CampCameraDirector>(FindObjectsInactive.Include);
		if (m_StagingService == null)
			m_StagingService = FindAnyObjectByType<CampSquadStagingService>(FindObjectsInactive.Include);
	}

	private bool IsPreviewAllowed()
	{
		MissionPrepScreenBindings bindings = MissionPrepScreenBindings.Instance;
		return bindings == null || bindings.IsMissionPrepOpen;
	}

	private CampCameraDirector ResolveDirector()
	{
		if (m_CameraDirector == null)
			m_CameraDirector = FindAnyObjectByType<CampCameraDirector>(FindObjectsInactive.Include);
		if (m_CameraDirector == null)
			m_CameraDirector = GetComponent<CampCameraDirector>();
		return m_CameraDirector;
	}

	private int ResolveParkingSlot(VehicleController _vehicle)
	{
		if (_vehicle == null)
			return -1;

		CampSquadStagingService staging = m_StagingService != null
			? m_StagingService
			: CampSquadStagingService.Instance;
		if (staging != null && staging.TryGetParkingSlot(_vehicle.gameObject, out int stagingSlot))
			return stagingSlot;

		CampRosterService roster = CampRosterService.Instance;
		if (roster == null)
			roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (roster != null)
		{
			IReadOnlyList<GameObject> vehicles = roster.Vehicles;
			for (int i = 0; i < vehicles.Count; i++)
			{
				if (vehicles[i] == _vehicle.gameObject)
					return CampSquadLayoutSolver.ResolveParkingIndex(i);
			}
		}

		return -1;
	}
	#endregion
}
