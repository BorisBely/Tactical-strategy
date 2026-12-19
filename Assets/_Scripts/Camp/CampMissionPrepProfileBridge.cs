using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-400)]
[DisallowMultipleComponent]
public sealed class CampMissionPrepProfileBridge : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private NewGameDefaults m_NewGameDefaults;
	[SerializeField] private CampRosterService m_Roster;
	[SerializeField] private CampProfileCaptureService m_CaptureService;
	[SerializeField] private CampUnitLoadoutService m_LoadoutService;
	[SerializeField] private MissionPrepSquadSpawner m_SquadSpawner;
	[SerializeField] private MissionPrepScreenController m_ScreenController;
	[SerializeField] private MissionPrepLoadoutCoordinator m_LoadoutCoordinator;
	[SerializeField] private bool m_CreateNewGameIfMissing = true;
	[SerializeField] private bool m_LogBootstrap = true;
	[SerializeField] private string m_ProfileRootOverride;
	#endregion

	#region Static Access
	private static CampMissionPrepProfileBridge s_Active;

	public static CampMissionPrepProfileBridge Active => s_Active;
	public static string ProfileRootOverrideForTests { get; set; }
	#endregion

	#region Private Fields
	private readonly List<EquipmentTemplateDefinition> m_Templates = new List<EquipmentTemplateDefinition>();
	private readonly List<GameObject> m_UnitBuffer = new List<GameObject>();
	private MissionPrepSharedPresetStore m_SharedPresetStore;
	private MissionPrepRuntimePresetRegistry m_Registry;
	private ProfileTemplateMapper m_TemplateMapper;
	private ProfileItemStateSerializer m_ItemSerializer;
	private ProfileUnitMapper m_UnitMapper;
	private ProfileVehicleMapper m_VehicleMapper;
	private bool m_Initialized;
	#endregion

	#region Public Properties
	public bool IsInitialized => m_Initialized;
	public IReadOnlyList<EquipmentTemplateDefinition> Templates => m_Templates;
	public MissionPrepSharedPresetStore SharedPresetStore => m_SharedPresetStore;
	public MissionPrepRuntimePresetRegistry PresetRegistry => m_Registry;
	#endregion

	#region Unity Lifecycle
	private void Awake()
	{
		if (s_Active != null && s_Active != this)
		{
			Debug.LogWarning($"{nameof(CampMissionPrepProfileBridge)}: duplicate instance ignored.", this);
			return;
		}

		s_Active = this;
	}

	private void Start()
	{
		Initialize();
	}

	private void LateUpdate()
	{
		if (!m_Initialized)
			return;

		SyncUnitTemplateAssignments();
	}

	private void OnDestroy()
	{
		if (m_Registry != null)
		{
			m_Registry.UserPresetCreated -= HandleUserPresetCreated;
			m_Registry.UserPresetRenamed -= HandleUserPresetRenamed;
			m_Registry.UserPresetDeleted -= HandleUserPresetDeleted;
		}

		if (s_Active == this)
			s_Active = null;
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		GameDataCatalog _catalog,
		NewGameDefaults _newGameDefaults,
		CampRosterService _roster,
		CampProfileCaptureService _captureService,
		CampUnitLoadoutService _loadoutService,
		MissionPrepSquadSpawner _squadSpawner,
		MissionPrepScreenController _screenController,
		MissionPrepLoadoutCoordinator _loadoutCoordinator,
		string _profileRootOverride = null)
	{
		m_ProfileService = _profileService;
		m_Catalog = _catalog;
		m_NewGameDefaults = _newGameDefaults;
		m_Roster = _roster;
		m_CaptureService = _captureService;
		m_LoadoutService = _loadoutService;
		m_SquadSpawner = _squadSpawner;
		m_ScreenController = _screenController;
		m_LoadoutCoordinator = _loadoutCoordinator;
		if (!string.IsNullOrWhiteSpace(_profileRootOverride))
			m_ProfileRootOverride = _profileRootOverride;
	}

	public bool Initialize()
	{
		if (m_Initialized)
			return true;

		if (!ResolveReferences())
			return false;

		string overrideRoot = !string.IsNullOrWhiteSpace(m_ProfileRootOverride)
			? m_ProfileRootOverride
			: ProfileRootOverrideForTests;
		if (m_ProfileService.Catalog == null ||
		    m_ProfileService.NewGameDefaults == null ||
		    !string.IsNullOrWhiteSpace(overrideRoot))
		{
			m_ProfileService.Configure(m_Catalog, m_NewGameDefaults, overrideRoot);
		}

		ProfileSaveData profile = EnsureActiveProfile();
		if (profile == null)
			return false;

		m_TemplateMapper = new ProfileTemplateMapper(m_Catalog);
		m_ItemSerializer = new ProfileItemStateSerializer(m_Catalog);
		m_UnitMapper = new ProfileUnitMapper(m_Catalog);
		m_VehicleMapper = new ProfileVehicleMapper(m_Catalog);

		LoadTemplatesFromProfile(profile);
		if (m_Templates.Count == 0)
		{
			Debug.LogError($"{nameof(CampMissionPrepProfileBridge)}: profile has no equipment templates.", this);
			return false;
		}

		SeedLegacyPresetStores(profile);
		SpawnLegacySquad(profile);
		RegisterSpawnedUnits(profile);
		RegisterSpawnedVehicles(profile);
		SubscribeRegistry();

		m_Initialized = true;
		SyncUnitTemplateAssignments();

		if (m_LogBootstrap)
			Debug.Log($"{nameof(CampMissionPrepProfileBridge)}: initialized profile '{profile.profileId}' with {m_Templates.Count} templates, {m_Roster.Units.Count} units and {m_Roster.Vehicles.Count} vehicles.", this);

		return true;
	}

	public EquipmentTemplateDefinition GetTemplateByIndex(int _index)
	{
		if (_index < 0 || _index >= m_Templates.Count)
			return null;

		return m_Templates[_index];
	}

	public int FindTemplateIndex(string _templateId)
	{
		if (string.IsNullOrWhiteSpace(_templateId))
			return -1;

		for (int i = 0; i < m_Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_Templates[i];
			if (template != null && string.Equals(template.TemplateId, _templateId, StringComparison.Ordinal))
				return i;
		}

		return -1;
	}

	public void CaptureTemplatesFromLegacyStore()
	{
		if (!m_Initialized || m_SharedPresetStore == null || m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		int count = Mathf.Min(m_SharedPresetStore.SnapshotCount, Mathf.Max(m_Templates.Count, profile.templates.Count));
		if (count <= 0)
			return;

		EnsureProfileTemplateSlots(profile, count);
		EnsureRuntimeTemplateSlots(count);

		for (int i = 0; i < count; i++)
		{
			MissionPrepPresetSnapshot snapshot = m_SharedPresetStore.GetSnapshot(i);
			ProfileTemplateData updated = BuildProfileTemplateData(profile, i, snapshot);
			profile.templates[i] = updated;
			RebuildRuntimeTemplate(i, updated);
		}
	}

	public bool HandleLegacyPresetPropagation(int _presetIndex, bool _refreshBoundUnitRuntime, bool _saveSnapshotFromRuntime)
	{
		if (!m_Initialized || m_SharedPresetStore == null)
			return false;

		if (_presetIndex < 0 || _presetIndex >= m_SharedPresetStore.SnapshotCount || _presetIndex >= m_Templates.Count)
			return false;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return false;

		MissionPrepPresetSnapshot snapshot = m_SharedPresetStore.GetSnapshot(_presetIndex);
		EnsureProfileTemplateSlots(profile, _presetIndex + 1);
		ProfileTemplateData updated = BuildProfileTemplateData(profile, _presetIndex, snapshot);
		profile.templates[_presetIndex] = updated;
		RebuildRuntimeTemplate(_presetIndex, updated);

		EquipmentTemplateDefinition template = m_Templates[_presetIndex];
		if (template == null)
			return false;

		IReadOnlyList<GameObject> units = m_Roster != null ? m_Roster.Units : null;
		if (units != null)
		{
			for (int i = 0; i < units.Count; i++)
			{
				GameObject unit = units[i];
				if (unit == null)
					continue;

				MissionPrepUnitPresetState presetState = unit.GetComponent<MissionPrepUnitPresetState>();
				if (presetState == null || presetState.PresetCatalogIndex != _presetIndex)
					continue;

				if (!_refreshBoundUnitRuntime &&
				    m_LoadoutCoordinator != null &&
				    m_LoadoutCoordinator.BoundPresetState == presetState)
					continue;

				if (m_LoadoutService != null)
					m_LoadoutService.ResyncWithTemplate(unit, template);

				UpdateProfileUnitTemplateId(unit, template.TemplateId, profile);
			}
		}

		m_CaptureService?.MarkDirty();
		if (m_LoadoutCoordinator != null && m_LoadoutCoordinator.isActiveAndEnabled)
			m_LoadoutCoordinator.RepaintInventoryPanel();
		return true;
	}
	public void UpdatePresetVisualsOnly(int _presetIndex, int _armorIndex, int _camouflageIndex)
	{
		if (!m_Initialized || m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		EnsureProfileTemplateSlots(profile, _presetIndex + 1);
		EnsureRuntimeTemplateSlots(_presetIndex + 1);
		MissionPrepPresetSnapshot snapshot = m_SharedPresetStore != null
			? m_SharedPresetStore.GetSnapshot(_presetIndex)
			: null;
		ProfileTemplateData updated = BuildProfileTemplateData(profile, _presetIndex, snapshot);
		updated.armorVisualIndex = _armorIndex;
		updated.camouflageIndex = _camouflageIndex;
		profile.templates[_presetIndex] = updated;
		RebuildRuntimeTemplate(_presetIndex, updated);
		m_CaptureService?.MarkDirty();
	}

	public void AssignTemplateToUnit(GameObject _unit, int _presetIndex)
	{
		if (!m_Initialized || _unit == null || m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null || _presetIndex < 0 || _presetIndex >= m_Templates.Count)
			return;

		EquipmentTemplateDefinition template = m_Templates[_presetIndex];
		if (template == null || string.IsNullOrWhiteSpace(template.TemplateId))
			return;

		CampUnitTemplateState state = CampUnitTemplateState.GetOrCreate(_unit);
		state.SetTemplateId(template.TemplateId);
		state.SetHasManualOverrides(false);
		UpdateProfileUnitTemplateId(_unit, template.TemplateId, profile);
		m_CaptureService?.MarkDirty();
	}

	public void UpdateUserPresetFromSnapshot(int _presetIndex, MissionPrepPresetSnapshot _snapshot)
	{
		if (!m_Initialized || m_ProfileService == null || _snapshot == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null || _presetIndex < 0)
			return;

		EnsureProfileTemplateSlots(profile, _presetIndex + 1);
		EnsureRuntimeTemplateSlots(_presetIndex + 1);
		ProfileTemplateData updated = BuildProfileTemplateData(profile, _presetIndex, _snapshot);
		profile.templates[_presetIndex] = updated;
		RebuildRuntimeTemplate(_presetIndex, updated);
		m_CaptureService?.MarkDirty();
	}
	#endregion

	#region Initialization
	private bool ResolveReferences()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_Roster == null)
			m_Roster = CampRosterService.Instance;
		if (m_Roster == null)
			m_Roster = FindAnyObjectByType<CampRosterService>(FindObjectsInactive.Include);
		if (m_CaptureService == null)
			m_CaptureService = FindAnyObjectByType<CampProfileCaptureService>(FindObjectsInactive.Include);
		if (m_LoadoutService == null)
			m_LoadoutService = FindAnyObjectByType<CampUnitLoadoutService>(FindObjectsInactive.Include);
		if (m_SquadSpawner == null)
			m_SquadSpawner = FindAnyObjectByType<MissionPrepSquadSpawner>(FindObjectsInactive.Include);
		if (m_ScreenController == null)
			m_ScreenController = FindAnyObjectByType<MissionPrepScreenController>(FindObjectsInactive.Include);
		if (m_LoadoutCoordinator == null)
			m_LoadoutCoordinator = FindAnyObjectByType<MissionPrepLoadoutCoordinator>(FindObjectsInactive.Include);
		if (m_Catalog == null && m_ProfileService != null)
			m_Catalog = m_ProfileService.Catalog;
		if (m_NewGameDefaults == null && m_ProfileService != null)
			m_NewGameDefaults = m_ProfileService.NewGameDefaults;

		if (m_ProfileService == null)
		{
			GameObject serviceObject = new GameObject(nameof(GameProfileService));
			m_ProfileService = serviceObject.AddComponent<GameProfileService>();
		}

		if (m_Catalog == null || m_NewGameDefaults == null)
		{
			Debug.LogError($"{nameof(CampMissionPrepProfileBridge)}: catalog or NewGameDefaults is missing.", this);
			return false;
		}

		if (m_Roster == null)
		{
			GameObject rosterObject = new GameObject(nameof(CampRosterService));
			m_Roster = rosterObject.AddComponent<CampRosterService>();
		}

		if (m_CaptureService == null)
		{
			GameObject captureObject = new GameObject(nameof(CampProfileCaptureService));
			m_CaptureService = captureObject.AddComponent<CampProfileCaptureService>();
			m_CaptureService.Configure(m_ProfileService, m_Roster, m_Catalog);
		}

		if (m_LoadoutService == null)
		{
			GameObject loadoutObject = new GameObject(nameof(CampUnitLoadoutService));
			m_LoadoutService = loadoutObject.AddComponent<CampUnitLoadoutService>();
		}

		if (m_SquadSpawner == null)
		{
			Debug.LogError($"{nameof(CampMissionPrepProfileBridge)}: MissionPrepSquadSpawner is missing.", this);
			return false;
		}

		return true;
	}

	private ProfileSaveData EnsureActiveProfile()
	{
		if (!m_ProfileService.HasActiveProfile)
		{
			ProfileLoadResult loadResult = m_ProfileService.TryLoadActiveProfile();
			if (!loadResult.Success && m_CreateNewGameIfMissing)
			{
				NewGameProfileResult newGame = m_ProfileService.CreateNewGame();
				if (!newGame.Success)
				{
					Debug.LogError($"{nameof(CampMissionPrepProfileBridge)}: failed to create new game: {newGame.Error}", this);
					return null;
				}

				if (m_LogBootstrap)
					Debug.Log($"{nameof(CampMissionPrepProfileBridge)}: created new profile '{newGame.Profile.profileId}'.", this);
			}
		}

		if (!m_ProfileService.HasActiveProfile)
		{
			Debug.LogError($"{nameof(CampMissionPrepProfileBridge)}: no active profile after load/create.", this);
			return null;
		}

		return m_ProfileService.ActiveProfile;
	}

	private void LoadTemplatesFromProfile(ProfileSaveData _profile)
	{
		m_Templates.Clear();
		if (_profile.templates != null)
		{
			for (int i = 0; i < _profile.templates.Count; i++)
			{
				if (m_TemplateMapper.TryRestoreTemplate(_profile.templates[i], out EquipmentTemplateDefinition template))
					m_Templates.Add(template);
			}
		}

		if (m_Templates.Count == 0 && m_NewGameDefaults.TemplateLibrary != null)
		{
			IReadOnlyList<EquipmentTemplateDefinition> fallback = m_NewGameDefaults.TemplateLibrary.Templates;
			for (int i = 0; i < fallback.Count; i++)
			{
				if (fallback[i] != null)
					m_Templates.Add(fallback[i]);
			}

			_profile.templates = m_TemplateMapper.CaptureTemplates(m_Templates);
			m_ProfileService.MarkDirty();
		}
	}

	private void SeedLegacyPresetStores(ProfileSaveData _profile)
	{
		m_SharedPresetStore = MissionPrepSharedPresetStore.GetOrCreate(this);
		m_Registry = MissionPrepRuntimePresetRegistry.GetOrCreate(this);

		var snapshots = new List<MissionPrepPresetSnapshot>(m_Templates.Count);
		var names = new List<string>(m_Templates.Count);
		for (int i = 0; i < m_Templates.Count; i++)
		{
			EquipmentTemplateDefinition template = m_Templates[i];
			snapshots.Add(template != null ? template.CreateSnapshot() : new MissionPrepPresetSnapshot());
			string name = template != null && !string.IsNullOrWhiteSpace(template.DisplayName)
				? template.DisplayName
				: $"Template {i + 1}";
			names.Add(name);
		}

		m_SharedPresetStore.SetExternalSnapshots(snapshots);
		m_Registry.ConfigureExternalPresetSource(names);
	}

	private void SpawnLegacySquad(ProfileSaveData _profile)
	{
		bool hasLiveSquad = m_SquadSpawner.SpawnedUnits.Count > 0;
		if (!hasLiveSquad)
			m_SquadSpawner.SpawnAndBind();
	}

	private void RegisterSpawnedUnits(ProfileSaveData _profile)
	{
		m_UnitBuffer.Clear();
		IReadOnlyList<GameObject> spawnedUnits = m_SquadSpawner.SpawnedUnits;
		for (int i = 0; i < spawnedUnits.Count; i++)
		{
			GameObject unit = spawnedUnits[i];
			if (unit != null)
				m_UnitBuffer.Add(unit);

			UnitProfileData data = ResolveUnitProfileData(_profile, i, unit);
			if (unit == null || data == null)
				continue;

			m_UnitMapper.TryRestore(data, unit);

			string templateId = data.templateId;
			int templateIndex = FindTemplateIndex(templateId);
			if (templateIndex < 0)
			{
				templateIndex = Mathf.Clamp(i, 0, m_Templates.Count - 1);
				templateId = m_Templates[templateIndex] != null ? m_Templates[templateIndex].TemplateId : null;
				data.templateId = templateId;
			}

			MissionPrepUnitPresetState presetState = MissionPrepUnitPresetState.GetOrCreate(unit, templateIndex);
			presetState.SetPresetCatalogIndex(templateIndex);

			CampUnitTemplateState templateState = CampUnitTemplateState.GetOrCreate(unit);
			templateState.SetTemplateId(templateId);

			CampRosterIdentitySetup(unit, data);
			BindPersistentUnitId(unit, data.unitId);
			m_Roster.RegisterUnit(unit);

			MissionPrepUnitCellView cell = i < m_SquadSpawner.UnitCells.Count ? m_SquadSpawner.UnitCells[i] : null;
			if (cell != null)
			{
				UnitCellDisplayBinder.Apply(cell, unit);
				cell.SetInteractionEnabled(true);
			}
		}
	}

	private static void CampRosterIdentitySetup(GameObject _unit, UnitProfileData _data)
	{
		CampUnitIdentity identity = CampUnitIdentity.GetOrCreate(_unit);
		identity.SetUnitId(_data.unitId);
		if (string.IsNullOrWhiteSpace(_unit.name) || _unit.name.EndsWith("(Clone)", StringComparison.Ordinal))
		{
			string callsign = string.IsNullOrWhiteSpace(_data.callsign) ? "Unit" : _data.callsign;
			_unit.name = $"CampUnit_{callsign}";
		}
	}

	private static void BindPersistentUnitId(GameObject _unit, string _profileUnitId)
	{
		if (_unit == null || !Guid.TryParse(_profileUnitId, out Guid guid) || guid == Guid.Empty)
			return;

		UnitPersistentId identity = _unit.GetComponent<UnitPersistentId>();
		if (identity == null)
			identity = _unit.AddComponent<UnitPersistentId>();
		identity.TryAssignId(UnitId.FromGuid(guid));
	}

	private static void BindPersistentVehicleId(GameObject _vehicle, string _profileVehicleId)
	{
		if (_vehicle == null || !Guid.TryParse(_profileVehicleId, out Guid guid) || guid == Guid.Empty)
			return;

		VehiclePersistentId identity = _vehicle.GetComponent<VehiclePersistentId>();
		if (identity == null)
			identity = _vehicle.AddComponent<VehiclePersistentId>();
		identity.TryAssignId(VehicleId.FromGuid(guid));
	}

	private UnitProfileData ResolveUnitProfileData(ProfileSaveData _profile, int _index, GameObject _unit)
	{
		UnitProfileData data = _index < _profile.units.Count ? _profile.units[_index] : null;
		if (data != null)
			return data;

		if (m_Templates.Count == 0)
			return null;

		data = new UnitProfileData
		{
			unitId = Guid.NewGuid().ToString("N"),
			callsign = _unit != null ? _unit.name : $"Unit {_index + 1}",
			templateId = m_Templates[0].TemplateId,
			appearance = new UnitAppearanceData
			{
				armorVisualIndex = m_Templates[0].ArmorVisualIndex,
				camouflageIndex = m_Templates[0].CamouflageIndex
			},
			loadout = new LoadoutData(),
			condition = new UnitConditionData
			{
				isConscious = true,
				armorType = m_Templates[0].ArmorVisualIndex == MissionPrepUnitArmorVisualController.HeavyArmorIndex
					? (int)UnitArmorType.Heavy
					: (int)UnitArmorType.Light,
				armorDurability = UnitArmorCombatDesign.MaxDurability,
				armorMaxDurability = UnitArmorCombatDesign.MaxDurability
			}
		};
		_profile.units.Add(data);
		return data;
	}

	private void RegisterSpawnedVehicles(ProfileSaveData _profile)
	{
		IReadOnlyList<VehicleController> vehicles = m_SquadSpawner.SpawnedVehicles;
		for (int i = 0; i < vehicles.Count; i++)
		{
			VehicleController vehicle = vehicles[i];
			if (vehicle == null)
				continue;

			VehicleProfileData data = i < _profile.vehicles.Count ? _profile.vehicles[i] : null;
			if (data == null)
			{
				data = new VehicleProfileData
				{
					vehicleId = Guid.NewGuid().ToString("N"),
					archetypeId = "light_armored_car",
					inventory = new LoadoutData(),
					condition = new VehicleConditionData
					{
						currentHealth = 500f,
						maxHealth = 500f
					}
				};
				_profile.vehicles.Add(data);
			}

			m_VehicleMapper.TryRestore(data, vehicle.gameObject);
			vehicle.gameObject.name = $"CampVehicle_{i + 1:00}_{data.archetypeId}";
			BindPersistentVehicleId(vehicle.gameObject, data.vehicleId);
			m_Roster.RegisterVehicle(vehicle.gameObject);

			if (i < m_SquadSpawner.VehicleCells.Count)
			{
				MissionPrepUnitCellView cell = m_SquadSpawner.VehicleCells[i];
				if (cell != null)
				{
					VehicleCellDisplayBinder.Apply(cell, vehicle);
					cell.SetInteractionEnabled(true);
				}
			}
		}
	}
	#endregion

	#region Template And Assignment Sync
	private void SubscribeRegistry()
	{
		if (m_Registry == null)
			return;

		m_Registry.UserPresetCreated -= HandleUserPresetCreated;
		m_Registry.UserPresetRenamed -= HandleUserPresetRenamed;
		m_Registry.UserPresetDeleted -= HandleUserPresetDeleted;
		m_Registry.UserPresetCreated += HandleUserPresetCreated;
		m_Registry.UserPresetRenamed += HandleUserPresetRenamed;
		m_Registry.UserPresetDeleted += HandleUserPresetDeleted;
	}

	private void HandleUserPresetCreated(int _presetIndex)
	{
		if (!m_Initialized)
			return;

		ProfileSaveData profile = m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
		if (profile == null)
			return;

		string name = m_Registry != null ? m_Registry.GetPresetDisplayName(_presetIndex, null) : string.Empty;
		var data = new ProfileTemplateData
		{
			templateId = Guid.NewGuid().ToString("N"),
			displayName = string.IsNullOrWhiteSpace(name) ? $"Template {_presetIndex + 1}" : name,
			builtIn = false
		};
		m_TemplateMapper.TryRestoreTemplate(data, out EquipmentTemplateDefinition definition);

		int index = Mathf.Clamp(_presetIndex, 0, profile.templates.Count);
		profile.templates.Insert(index, data);
		m_Templates.Insert(index, definition);
		m_CaptureService?.MarkDirty();
	}

	private void HandleUserPresetRenamed(int _presetIndex, string _displayName)
	{
		if (!m_Initialized)
			return;

		ProfileSaveData profile = m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
		if (profile == null || _presetIndex < 0 || _presetIndex >= profile.templates.Count)
			return;

		ProfileTemplateData data = profile.templates[_presetIndex];
		if (data != null)
			data.displayName = _displayName;
		if (_presetIndex < m_Templates.Count && m_Templates[_presetIndex] != null)
		{
			EquipmentTemplateDefinition old = m_Templates[_presetIndex];
			var updated = new EquipmentTemplateDefinition(
				old.TemplateId,
				_displayName,
				old.BuiltInOriginName,
				old.BuiltIn,
				old.ArmorVisualIndex,
				old.CamouflageIndex,
				old.MainHand,
				old.Head,
				old.Back,
				new List<EquipmentTemplateItemEntry>(old.BagItems));
			m_Templates[_presetIndex] = updated;
		}

		m_CaptureService?.MarkDirty();
	}

	private void HandleUserPresetDeleted(int _presetIndex)
	{
		if (!m_Initialized)
			return;

		ProfileSaveData profile = m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
		if (profile == null || _presetIndex < 0 || _presetIndex >= profile.templates.Count)
			return;

		profile.templates.RemoveAt(_presetIndex);
		if (_presetIndex < m_Templates.Count)
			m_Templates.RemoveAt(_presetIndex);
		m_CaptureService?.MarkDirty();
	}

	private void SyncUnitTemplateAssignments()
	{
		if (m_Roster == null || m_Templates.Count == 0 || m_ProfileService == null)
			return;

		ProfileSaveData profile = m_ProfileService.ActiveProfile;
		if (profile == null)
			return;

		IReadOnlyList<GameObject> units = m_Roster.Units;
		for (int i = 0; i < units.Count; i++)
		{
			GameObject unit = units[i];
			if (unit == null)
				continue;

			MissionPrepUnitPresetState presetState = unit.GetComponent<MissionPrepUnitPresetState>();
			if (presetState == null)
				continue;

			int index = Mathf.Clamp(presetState.PresetCatalogIndex, 0, m_Templates.Count - 1);
			EquipmentTemplateDefinition template = m_Templates[index];
			if (template == null || string.IsNullOrWhiteSpace(template.TemplateId))
				continue;

			CampUnitTemplateState templateState = CampUnitTemplateState.GetOrCreate(unit);
			if (string.Equals(templateState.TemplateId, template.TemplateId, StringComparison.Ordinal))
				continue;

			templateState.SetTemplateId(template.TemplateId);
			UpdateProfileUnitTemplateId(unit, template.TemplateId, profile);
			m_CaptureService?.MarkDirty();
		}
	}

	private void UpdateProfileUnitTemplateId(GameObject _unit, string _templateId, ProfileSaveData _profile)
	{
		if (_unit == null || _profile == null || string.IsNullOrWhiteSpace(_templateId))
			return;

		CampUnitIdentity identity = _unit.GetComponent<CampUnitIdentity>();
		if (identity == null || string.IsNullOrWhiteSpace(identity.UnitId))
			return;

		for (int i = 0; i < _profile.units.Count; i++)
		{
			UnitProfileData data = _profile.units[i];
			if (data != null && string.Equals(data.unitId, identity.UnitId, StringComparison.Ordinal))
			{
				data.templateId = _templateId;
				return;
			}
		}
	}

	private ProfileTemplateData BuildProfileTemplateData(ProfileSaveData _profile, int _index, MissionPrepPresetSnapshot _snapshot)
	{
		EnsureProfileTemplateSlots(_profile, _index + 1);
		EnsureRuntimeTemplateSlots(_index + 1);

		ProfileTemplateData existing = _profile.templates[_index];
		EquipmentTemplateDefinition runtimeExisting = m_Templates[_index];
		string templateId = existing != null && !string.IsNullOrWhiteSpace(existing.templateId)
			? existing.templateId
			: runtimeExisting != null && !string.IsNullOrWhiteSpace(runtimeExisting.TemplateId)
				? runtimeExisting.TemplateId
				: Guid.NewGuid().ToString("N");
		string displayName = existing != null && !string.IsNullOrWhiteSpace(existing.displayName)
			? existing.displayName
			: runtimeExisting != null && !string.IsNullOrWhiteSpace(runtimeExisting.DisplayName)
				? runtimeExisting.DisplayName
				: $"Template {_index + 1}";

		var data = new ProfileTemplateData
		{
			templateId = templateId,
			displayName = displayName,
			builtInOriginName = existing != null ? existing.builtInOriginName : runtimeExisting != null ? runtimeExisting.BuiltInOriginName : null,
			builtIn = existing != null ? existing.builtIn : runtimeExisting != null && runtimeExisting.BuiltIn,
			armorVisualIndex = _snapshot != null ? _snapshot.ArmorVisualIndex : MissionPrepUnitArmorVisualController.LightArmorIndex,
			camouflageIndex = _snapshot != null ? _snapshot.CamouflageIndex : 0
		};

		HashSet<string> usedEntryIds = new HashSet<string>(StringComparer.Ordinal);
		if (_snapshot != null)
		{
			data.mainHand = BuildTemplateItem(_snapshot.MainHandEquipment, existing != null ? existing.mainHand : null, templateId, "main", 0, usedEntryIds);
			data.head = BuildTemplateItem(_snapshot.HeadEquipment, existing != null ? existing.head : null, templateId, "head", 0, usedEntryIds);
			data.back = BuildTemplateItem(_snapshot.BackEquipment, existing != null ? existing.back : null, templateId, "back", 0, usedEntryIds);
			IReadOnlyList<InventorySlotRuntimeData> bag = _snapshot.BagItems;
			for (int i = 0; i < bag.Count; i++)
			{
				InventorySlotRuntimeData slot = bag[i];
				if (slot.IsEmpty || slot.Definition == null)
					continue;

				ProfileTemplateItemData oldBag = existing != null && i < existing.bagItems.Count ? existing.bagItems[i] : null;
				data.bagItems.Add(BuildTemplateItem(slot, oldBag, templateId, "bag", i, usedEntryIds));
			}
		}

		return data;
	}

	private ProfileTemplateItemData BuildTemplateItem(
		InventorySlotRuntimeData _slot,
		ProfileTemplateItemData _existing,
		string _templateId,
		string _slotKey,
		int _slotIndex,
		HashSet<string> _usedEntryIds)
	{
		if (_slot.IsEmpty || _slot.Definition == null)
			return new ProfileTemplateItemData();

		ItemInstanceData item = m_ItemSerializer.CaptureSlot(_slot);
		string entryId = _slot.OriginTemplateEntryId;
		if (string.IsNullOrWhiteSpace(entryId) &&
		    _existing != null &&
		    !string.IsNullOrWhiteSpace(_existing.templateEntryId) &&
		    string.Equals(_existing.definitionId, item.definitionId, StringComparison.Ordinal))
		{
			entryId = _existing.templateEntryId;
		}

		if (string.IsNullOrWhiteSpace(entryId) || _usedEntryIds.Contains(entryId))
		{
			string baseId = $"{_templateId}.{_slotKey}.{_slotIndex}.{item.definitionId}";
			entryId = baseId;
			int suffix = 2;
			while (!_usedEntryIds.Add(entryId))
			{
				entryId = $"{baseId}.{suffix}";
				suffix++;
			}
		}
		else
		{
			_usedEntryIds.Add(entryId);
		}

		return new ProfileTemplateItemData
		{
			templateEntryId = entryId,
			definitionId = item.definitionId,
			state = item.state
		};
	}

	private void RebuildRuntimeTemplate(int _index, ProfileTemplateData _data)
	{
		EnsureRuntimeTemplateSlots(_index + 1);
		if (m_TemplateMapper.TryRestoreTemplate(_data, out EquipmentTemplateDefinition template))
			m_Templates[_index] = template;
	}

	private static void EnsureProfileTemplateSlots(ProfileSaveData _profile, int _count)
	{
		if (_profile.templates == null)
			_profile.templates = new List<ProfileTemplateData>();
		while (_profile.templates.Count < _count)
			_profile.templates.Add(new ProfileTemplateData());
	}

	private void EnsureRuntimeTemplateSlots(int _count)
	{
		while (m_Templates.Count < _count)
			m_Templates.Add(null);
	}
	#endregion
}
