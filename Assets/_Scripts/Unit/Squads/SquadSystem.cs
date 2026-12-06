using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-200)]
public sealed class SquadSystem : MonoBehaviour
{
	private static SquadSystem s_Instance;

	[SerializeField] private SquadRulesConfig m_Rules;

	public static SquadSystem Instance => s_Instance;

	public SquadRulesConfig Rules { get; private set; }
	public SquadRepository Repository { get; private set; }
	public SquadValidationService Validation { get; private set; }
	public SquadRuntimeStateRepository RuntimeStates { get; private set; }
	public SquadCommandService Commands { get; private set; }
	public SquadSelectionService Selection { get; private set; }

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Destroy(this);
			return;
		}

		s_Instance = this;
		Rules = m_Rules != null ? m_Rules : SquadRulesConfig.Default;
		Repository = new SquadRepository();
		RuntimeStates = new SquadRuntimeStateRepository();
		EditabilityProvider editability = new EditabilityProvider();
		Validation = new SquadValidationService(Rules, new VehicleCapacityProvider());
		Commands = new SquadCommandService(Repository, Rules, Validation, editability);
		Selection = new SquadSelectionService(
			Repository,
			Rules,
			new RtsSquadSelectionAdapter(RtsUnitSelectionManager.Instance),
			new AvailabilityProvider(),
			editability);

		SquadCombatOverlayController.EnsureExists();
		gameObject.AddComponent<SquadCasualtyMonitor>().Configure(this);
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

	public UnitId EnsureUnitId(RtsUnitMember _unit)
	{
		return _unit != null
			? UnitPersistentId.EnsureFor(_unit.gameObject)
			: UnitId.Empty;
	}

	public void NotifyVehicleLinkLost(VehicleId _vehicleId)
	{
		if (Repository.TryGetSquadForVehicle(_vehicleId, out SquadId squadId))
			Repository.TryUnassignVehicle(squadId);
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

	private sealed class VehicleCapacityProvider : IVehicleCapacityProvider
	{
		private readonly List<VehicleSeatLayout.SeatBinding> m_Seats =
			new List<VehicleSeatLayout.SeatBinding>(8);

		public bool TryGetCapacity(VehicleId _vehicleId, out int _capacity)
		{
			_capacity = 0;
			if (!VehiclePersistentId.TryResolve(_vehicleId, out VehicleController vehicle) || vehicle == null)
				return false;

			VehicleSeatLayout layout = vehicle.GetComponentInChildren<VehicleSeatLayout>(true);
			if (layout == null)
				return false;

			m_Seats.Clear();
			layout.CollectConfiguredSeats(m_Seats);
			_capacity = m_Seats.Count;
			return true;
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
