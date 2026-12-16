using UnityEngine;

[DefaultExecutionOrder(-400)]
[DisallowMultipleComponent]
public sealed class CampProfileBootstrapper : MonoBehaviour
{
	#region Serialized Fields
	[SerializeField] private GameProfileService m_ProfileService;
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private NewGameDefaults m_NewGameDefaults;
	[SerializeField] private CampRosterSpawner m_Spawner;
	[SerializeField] private bool m_SpawnOnStart = true;
	[SerializeField] private bool m_CreateNewGameIfMissing = true;
	[SerializeField] private bool m_LogBootstrap = true;
	[SerializeField] private string m_ProfileRootOverride;
	#endregion

	#region Public Properties
	public GameProfileService ProfileService => m_ProfileService;
	public ProfileSaveData ActiveProfile => m_ProfileService != null ? m_ProfileService.ActiveProfile : null;
	#endregion

	#region Unity Lifecycle
	private void Start()
	{
		if (m_SpawnOnStart)
			Bootstrap();
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameProfileService _profileService,
		GameDataCatalog _catalog,
		NewGameDefaults _newGameDefaults,
		CampRosterSpawner _spawner,
		string _profileRootOverride = null)
	{
		m_ProfileService = _profileService;
		m_Catalog = _catalog;
		m_NewGameDefaults = _newGameDefaults;
		m_Spawner = _spawner;
		m_ProfileRootOverride = _profileRootOverride;
	}

	public bool Bootstrap()
	{
		if (!ResolveService())
			return false;

		if (m_ProfileService.Catalog == null ||
		    m_ProfileService.NewGameDefaults == null ||
		    !string.IsNullOrWhiteSpace(m_ProfileRootOverride))
		{
			m_ProfileService.Configure(m_Catalog, m_NewGameDefaults, m_ProfileRootOverride);
		}

		if (!m_ProfileService.HasActiveProfile)
		{
			ProfileLoadResult loadResult = m_ProfileService.TryLoadActiveProfile();
			if (!loadResult.Success && m_CreateNewGameIfMissing)
			{
				NewGameProfileResult newGameResult = m_ProfileService.CreateNewGame();
				if (!newGameResult.Success)
				{
					Debug.LogError($"{nameof(CampProfileBootstrapper)}: failed to create new game: {newGameResult.Error}", this);
					return false;
				}

				if (m_LogBootstrap)
					Debug.Log($"{nameof(CampProfileBootstrapper)}: created new profile '{newGameResult.Profile.profileId}'.", this);
			}
		}

		if (!m_ProfileService.HasActiveProfile)
		{
			Debug.LogError($"{nameof(CampProfileBootstrapper)}: no active profile after load/create.", this);
			return false;
		}

		if (!ResolveSpawner())
			return false;

		bool spawned = m_Spawner.SpawnRoster(
			m_ProfileService.ActiveProfile,
			m_NewGameDefaults,
			m_Catalog);

		if (m_LogBootstrap)
			Debug.Log($"{nameof(CampProfileBootstrapper)}: bootstrap completed, spawned={spawned}.", this);

		return spawned;
	}
	#endregion

	#region Private Methods
	private bool ResolveService()
	{
		if (m_ProfileService == null)
			m_ProfileService = GameProfileService.Instance;
		if (m_ProfileService == null)
			m_ProfileService = FindAnyObjectByType<GameProfileService>(FindObjectsInactive.Include);
		if (m_ProfileService == null)
		{
			GameObject root = new GameObject(nameof(GameProfileService));
			m_ProfileService = root.AddComponent<GameProfileService>();
		}

		if (m_Catalog == null || m_NewGameDefaults == null)
		{
			Debug.LogError($"{nameof(CampProfileBootstrapper)}: catalog or NewGameDefaults is missing.", this);
			return false;
		}

		return true;
	}

	private bool ResolveSpawner()
	{
		if (m_Spawner == null)
			m_Spawner = FindAnyObjectByType<CampRosterSpawner>(FindObjectsInactive.Include);
		if (m_Spawner == null)
		{
			Debug.LogError($"{nameof(CampProfileBootstrapper)}: CampRosterSpawner is missing.", this);
			return false;
		}

		return true;
	}
	#endregion
}
