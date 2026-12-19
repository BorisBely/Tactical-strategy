using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CampProfileCaptureService : MonoBehaviour
{
	#region Events
	public event System.Action<bool> SaveCompleted;
	#endregion

	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField, Min(0.05f)] private float m_AutoSaveDelay = 0.75f;
	[SerializeField, Min(0.5f)] private float m_MaxAutoSaveWait = 5f;
	[SerializeField] private bool m_LogSaves = true;
	#endregion

	#region Private Fields
	private readonly HashSet<CharacterInventory> m_SubscribedInventories = new HashSet<CharacterInventory>();
	private readonly HashSet<UnitHealth> m_SubscribedUnitHealth = new HashSet<UnitHealth>();
	private readonly HashSet<UnitArmor> m_SubscribedUnitArmor = new HashSet<UnitArmor>();
	private readonly HashSet<UnitConsciousness> m_SubscribedConsciousness = new HashSet<UnitConsciousness>();
	private readonly HashSet<VehicleHealth> m_SubscribedVehicleHealth = new HashSet<VehicleHealth>();
	private readonly HashSet<VehicleInventory> m_SubscribedVehicleInventories = new HashSet<VehicleInventory>();
	private bool m_Dirty;
	private float m_NextSaveTime;
	private float m_FirstDirtyTime;
	#endregion

	#region Public Properties
	public bool IsDirty => m_Dirty;
	public bool HasPendingSave => m_Dirty;
	public float AutoSaveDelay => m_AutoSaveDelay;
	public bool AutoSaveEnabled => false;
	#endregion

	#region Unity Lifecycle
	private void OnEnable()
	{
		ResolveReferences();
		if (m_Roster != null)
		{
			m_Roster.UnitRegistered += HandleUnitRegistered;
			m_Roster.VehicleRegistered += HandleVehicleRegistered;
		}
		BindExistingUnits();
		BindExistingVehicles();
	}

	private void Start()
	{
		ResolveReferences();
		BindExistingUnits();
		BindExistingVehicles();
	}

	private void OnDisable()
	{
		if (m_Roster != null)
		{
			m_Roster.UnitRegistered -= HandleUnitRegistered;
			m_Roster.VehicleRegistered -= HandleVehicleRegistered;
		}
		UnsubscribeAll();
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		CampRosterService _roster,
		GameDataCatalog _catalog,
		float _autoSaveDelay = 0.75f)
	{
		if (m_Roster != null)
		{
			m_Roster.UnitRegistered -= HandleUnitRegistered;
			m_Roster.VehicleRegistered -= HandleVehicleRegistered;
		}
		UnsubscribeAll();

		m_ProfileService = _profileService;
		m_Roster = _roster;
		m_Catalog = _catalog;
		m_AutoSaveDelay = Mathf.Max(0.05f, _autoSaveDelay);

		if (m_Roster != null)
		{
			m_Roster.UnitRegistered += HandleUnitRegistered;
			m_Roster.VehicleRegistered += HandleVehicleRegistered;
		}
		BindExistingUnits();
		BindExistingVehicles();
	}

	public void MarkDirty()
	{
		if (ProfileRecoveryState.IsSaveBlocked)
			return;
		if (!m_Dirty)
			m_FirstDirtyTime = Time.unscaledTime;
		m_Dirty = true;
		m_NextSaveTime = 0f;
	}

	public bool SaveNow()
	{
		ResolveReferences();
		if (m_ProfileService == null || !m_ProfileService.HasActiveProfile)
			return false;
		if (ProfileRecoveryState.IsSaveBlocked)
		{
			Debug.LogWarning($"{nameof(CampProfileCaptureService)}: save blocked. {ProfileRecoveryState.BlockReason}", this);
			SaveCompleted?.Invoke(false);
			return false;
		}

		CaptureAll();
		bool saved = m_ProfileService.SaveNow();
		if (saved)
		{
			m_Dirty = false;
			m_FirstDirtyTime = 0f;
			if (m_LogSaves)
				Debug.Log($"{nameof(CampProfileCaptureService)}: profile saved.", this);
		}
		else
		{
			m_FirstDirtyTime = Time.unscaledTime;
			m_NextSaveTime = 0f;
		}

		SaveCompleted?.Invoke(saved);
		return saved;
	}

	public bool SaveNowToSlot(string _targetProfileId, string _displayName, out string _error)
	{
		_error = null;
		ResolveReferences();
		if (m_ProfileService == null || !m_ProfileService.HasActiveProfile)
		{
			_error = "No active profile.";
			SaveCompleted?.Invoke(false);
			return false;
		}
		if (ProfileRecoveryState.IsSaveBlocked)
		{
			_error = ProfileRecoveryState.BlockReason;
			Debug.LogWarning($"{nameof(CampProfileCaptureService)}: save blocked. {ProfileRecoveryState.BlockReason}", this);
			SaveCompleted?.Invoke(false);
			return false;
		}

		CaptureAll();
		bool saved = m_ProfileService.SaveActiveProfileToSlot(_targetProfileId, _displayName, out _error);
		if (saved)
		{
			m_Dirty = false;
			m_FirstDirtyTime = 0f;
			if (m_LogSaves)
				Debug.Log($"{nameof(CampProfileCaptureService)}: profile saved to slot '{(m_ProfileService.ActiveProfile != null ? m_ProfileService.ActiveProfile.profileId : string.Empty)}'.", this);
		}
		else
		{
			m_FirstDirtyTime = Time.unscaledTime;
			m_NextSaveTime = 0f;
		}

		SaveCompleted?.Invoke(saved);
		return saved;
	}
	#endregion

	#region Capture
	public void CaptureAll()
	{
		if (m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		if (m_Catalog == null)
			m_Catalog = m_ProfileService.Catalog;

		CampMissionPrepProfileBridge.Active?.CaptureTemplatesFromLegacyStore();
		CaptureUnits(profile);
		CaptureVehicles(profile);
		CaptureSquads(profile);
	}

	private static void CaptureSquads(ProfileSaveData _profile)
	{
		SquadSystem system = SquadSystem.Instance;
		if (_profile == null || system == null)
			return;

		if (_profile.squads == null)
			_profile.squads = new SquadSaveData();
		SquadPersistenceService persistence = new SquadPersistenceService(system.Rules);
		_profile.squads = persistence.Capture(system.Repository, system.MissionRoster);
	}

	private void CaptureUnits(ProfileSaveData _profile)
	{
		if (m_Roster == null)
			return;

		var mapper = new ProfileUnitMapper(m_Catalog);
		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
		{
			GameObject unit = units[i];
			if (unit == null)
				continue;

			CampUnitIdentity identity = unit.GetComponent<CampUnitIdentity>();
			if (identity == null || string.IsNullOrWhiteSpace(identity.UnitId))
				continue;

			UnitProfileData captured = mapper.Capture(unit);
			if (captured == null)
				continue;

			int index = FindUnitIndex(_profile, identity.UnitId);
			if (index >= 0)
				_profile.units[index] = captured;
			else
				_profile.units.Add(captured);
		}
	}

	private void CaptureVehicles(ProfileSaveData _profile)
	{
		if (m_Roster == null)
			return;

		var mapper = new ProfileVehicleMapper(m_Catalog);
		IReadOnlyList<GameObject> vehicles = m_Roster.Vehicles;
		for (int i = 0; i < vehicles.Count; i++)
		{
			GameObject vehicle = vehicles[i];
			if (vehicle == null)
				continue;

			CampVehicleIdentity identity = vehicle.GetComponent<CampVehicleIdentity>();
			if (identity == null || string.IsNullOrWhiteSpace(identity.VehicleId))
				continue;

			VehicleProfileData captured = mapper.Capture(vehicle);
			if (captured == null)
				continue;

			int index = FindVehicleIndex(_profile, identity.VehicleId);
			if (index >= 0)
				_profile.vehicles[index] = captured;
			else
				_profile.vehicles.Add(captured);
		}
	}

	private static int FindUnitIndex(ProfileSaveData _profile, string _unitId)
	{
		for (int i = 0; i < _profile.units.Count; i++)
		{
			if (_profile.units[i] != null && string.Equals(_profile.units[i].unitId, _unitId, System.StringComparison.Ordinal))
				return i;
		}

		return -1;
	}

	private static int FindVehicleIndex(ProfileSaveData _profile, string _vehicleId)
	{
		for (int i = 0; i < _profile.vehicles.Count; i++)
		{
			if (_profile.vehicles[i] != null && string.Equals(_profile.vehicles[i].vehicleId, _vehicleId, System.StringComparison.Ordinal))
				return i;
		}

		return -1;
	}
	#endregion

	#region Subscriptions
	private void HandleUnitRegistered(GameObject _unit)
	{
		SubscribeUnit(_unit);
	}

	private void HandleVehicleRegistered(GameObject _vehicle)
	{
		SubscribeVehicle(_vehicle);
	}

	private void HandleInventoryChanged(CharacterInventory _)
	{
		MarkDirty();
	}

	private void HandleUnitStateChanged()
	{
		MarkDirty();
	}

	private void HandleUnitConsciousnessChanged(bool _)
	{
		MarkDirty();
	}

	private void HandleVehicleDamaged(float _)
	{
		MarkDirty();
	}

	private void HandleVehicleStateChanged()
	{
		MarkDirty();
	}

	private void HandleVehicleInventoryChanged(VehicleInventory _)
	{
		MarkDirty();
	}

	private void BindExistingUnits()
	{
		if (m_Roster == null)
			return;

		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
			SubscribeUnit(units[i]);
	}

	private void BindExistingVehicles()
	{
		if (m_Roster == null)
			return;

		IReadOnlyList<GameObject> vehicles = m_Roster.Vehicles;
		for (int i = 0; i < vehicles.Count; i++)
			SubscribeVehicle(vehicles[i]);
	}

	private void SubscribeUnit(GameObject _unit)
	{
		if (_unit == null)
			return;

		CharacterInventory inventory = _unit.GetComponentInChildren<CharacterInventory>(true);
		if (inventory != null && m_SubscribedInventories.Add(inventory))
			inventory.InventoryChanged += HandleInventoryChanged;

		UnitHealth health = _unit.GetComponentInChildren<UnitHealth>(true);
		if (health != null && m_SubscribedUnitHealth.Add(health))
			health.Changed += HandleUnitStateChanged;

		UnitArmor armor = _unit.GetComponentInChildren<UnitArmor>(true);
		if (armor != null && m_SubscribedUnitArmor.Add(armor))
			armor.Changed += HandleUnitStateChanged;

		UnitConsciousness consciousness = _unit.GetComponentInChildren<UnitConsciousness>(true);
		if (consciousness != null && m_SubscribedConsciousness.Add(consciousness))
		{
			consciousness.ConsciousnessChanged += HandleUnitConsciousnessChanged;
			consciousness.CombatIncapacitationChanged += HandleUnitConsciousnessChanged;
		}
	}

	private void SubscribeVehicle(GameObject _vehicle)
	{
		if (_vehicle == null)
			return;

		VehicleHealth health = _vehicle.GetComponentInChildren<VehicleHealth>(true);
		if (health != null && m_SubscribedVehicleHealth.Add(health))
		{
			health.Damaged += HandleVehicleDamaged;
			health.Destroyed += HandleVehicleStateChanged;
		}

		VehicleInventory inventory = _vehicle.GetComponentInChildren<VehicleInventory>(true);
		if (inventory != null && m_SubscribedVehicleInventories.Add(inventory))
			inventory.InventoryChanged += HandleVehicleInventoryChanged;
	}

	private void UnsubscribeAll()
	{
		foreach (CharacterInventory inventory in m_SubscribedInventories)
		{
			if (inventory != null)
				inventory.InventoryChanged -= HandleInventoryChanged;
		}
		m_SubscribedInventories.Clear();

		foreach (UnitHealth health in m_SubscribedUnitHealth)
		{
			if (health != null)
				health.Changed -= HandleUnitStateChanged;
		}
		m_SubscribedUnitHealth.Clear();

		foreach (UnitArmor armor in m_SubscribedUnitArmor)
		{
			if (armor != null)
				armor.Changed -= HandleUnitStateChanged;
		}
		m_SubscribedUnitArmor.Clear();

		foreach (UnitConsciousness consciousness in m_SubscribedConsciousness)
		{
			if (consciousness != null)
			{
				consciousness.ConsciousnessChanged -= HandleUnitConsciousnessChanged;
				consciousness.CombatIncapacitationChanged -= HandleUnitConsciousnessChanged;
			}
		}
		m_SubscribedConsciousness.Clear();

		foreach (VehicleHealth health in m_SubscribedVehicleHealth)
		{
			if (health != null)
			{
				health.Damaged -= HandleVehicleDamaged;
				health.Destroyed -= HandleVehicleStateChanged;
			}
		}
		m_SubscribedVehicleHealth.Clear();

		foreach (VehicleInventory inventory in m_SubscribedVehicleInventories)
		{
			if (inventory != null)
				inventory.InventoryChanged -= HandleVehicleInventoryChanged;
		}
		m_SubscribedVehicleInventories.Clear();
	}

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
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
	}
	#endregion
}
