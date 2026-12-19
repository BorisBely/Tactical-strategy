using System;
using System.IO;
using UnityEngine;

[DefaultExecutionOrder(-500)]
[DisallowMultipleComponent]
public sealed class GameProfileService : MonoBehaviour
{
	#region Static Access
	private static GameProfileService s_Instance;

	public static GameProfileService Instance => s_Instance;
	#endregion

	#region Events
	public event Action<ProfileSaveData> ProfileLoaded;
	public event Action<ProfileSaveData> ProfileSaved;
	public event Action<string> ProfileSaveFailed;
	#endregion

	#region Serialized Fields
	[SerializeField] private GameDataCatalog m_Catalog;
	[SerializeField] private NewGameDefaults m_NewGameDefaults;
	[SerializeField] private string m_ProfilesFolderName = "Profiles";
	#endregion

	#region Private Fields
	private ProfileFileStorage m_Storage;
	private ProfileSaveData m_ActiveProfile;
	private bool m_Dirty;
	#endregion

	#region Public Properties
	public GameDataCatalog Catalog => m_Catalog;
	public NewGameDefaults NewGameDefaults => m_NewGameDefaults;
	public ProfileSaveData ActiveProfile => m_ActiveProfile;
	public bool HasActiveProfile => m_ActiveProfile != null;
	public bool IsDirty => m_Dirty;
	public bool IsSaveBlocked => ProfileRecoveryState.IsSaveBlocked;
	public ProfileFileStorage Storage
	{
		get
		{
			EnsureStorage();
			return m_Storage;
		}
	}
	#endregion

	#region Unity Lifecycle
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStatics()
	{
		s_Instance = null;
	}

	private void Awake()
	{
		if (s_Instance != null && s_Instance != this)
		{
			Debug.LogWarning($"{nameof(GameProfileService)}: duplicate instance ignored.", this);
			Destroy(this);
			return;
		}

		s_Instance = this;
		DontDestroyOnLoad(gameObject);
		EnsureStorage();
	}

	private void OnDestroy()
	{
		if (s_Instance == this)
			s_Instance = null;
	}
	#endregion

	#region Public Methods
	public void Configure(
		GameDataCatalog _catalog,
		NewGameDefaults _newGameDefaults,
		string _profilesRootOverride = null)
	{
		m_Catalog = _catalog;
		m_NewGameDefaults = _newGameDefaults;
		m_Storage = new ProfileFileStorage(
			string.IsNullOrWhiteSpace(_profilesRootOverride)
				? Path.Combine(Application.persistentDataPath, m_ProfilesFolderName)
				: _profilesRootOverride);
	}

	public NewGameProfileResult CreateNewGame()
	{
		return CreateNewGame(null, null);
	}

	public NewGameProfileResult CreateNewGame(string _profileId, string _displayName)
	{
		NewGameProfileResult result = NewGameProfileFactory.Create(m_NewGameDefaults, m_Catalog, _profileId, _displayName);
		if (!result.Success)
			return result;

		EnsureStorage();
		if (!m_Storage.Save(result.Profile))
		{
			result.Success = false;
			result.Error = "Failed to write new profile to disk.";
			return result;
		}

		if (!m_Storage.SaveActiveProfileId(result.Profile.profileId))
		{
			result.Success = false;
			result.Error = "Failed to persist active profile id.";
			return result;
		}

		m_ActiveProfile = result.Profile;
		m_Dirty = false;
		ProfileRecoveryState.Reset();
		ProfileRecoveryState.ValidateProfile(m_ActiveProfile, m_Catalog);
		ProfileLoaded?.Invoke(m_ActiveProfile);
		return result;
	}

	public ProfileLoadResult TryLoadActiveProfile()
	{
		EnsureStorage();
		string profileId = m_Storage.LoadActiveProfileId();
		if (string.IsNullOrWhiteSpace(profileId))
			return new ProfileLoadResult { Error = "No active profile." };

		return LoadProfile(profileId);
	}

	public ProfileLoadResult LoadProfile(string _profileId)
	{
		EnsureStorage();
		ProfileLoadResult result = m_Storage.Load(_profileId);
		if (!result.Success)
			return result;

		if (!m_Storage.SaveActiveProfileId(result.Profile.profileId))
		{
			result.Success = false;
			result.Error = "Failed to persist active profile id.";
			return result;
		}

		m_ActiveProfile = result.Profile;
		m_Dirty = false;
		m_ActiveProfile.meta.lastPlayedUtc = DateTime.UtcNow.ToString("O");
		ProfileRecoveryState.Reset();
		ProfileRecoveryState.SetLoadInfo(result.UsedBackup, result.Error);
		ProfileRecoveryState.ValidateProfile(m_ActiveProfile, m_Catalog);
		if (result.UsedBackup)
			Debug.LogWarning($"GameProfileService: main profile file was invalid; loaded backup for '{_profileId}'.");
		else if (ProfileRecoveryState.HasUnresolved)
			Debug.LogWarning($"GameProfileService: profile '{_profileId}' has {ProfileRecoveryState.UnresolvedCount} unresolved reference(s); autosave blocked.");
		ProfileLoaded?.Invoke(m_ActiveProfile);
		return result;
	}

	public ProfileLoadResult LoadBackup(string _profileId)
	{
		EnsureStorage();
		ProfileLoadResult result = m_Storage.LoadBackup(_profileId);
		if (!result.Success)
			return result;

		m_ActiveProfile = result.Profile;
		m_Dirty = false;
		m_ActiveProfile.meta.lastPlayedUtc = DateTime.UtcNow.ToString("O");
		m_Storage.SaveActiveProfileId(_profileId);
		bool repairedMain = m_Storage.RestoreBackupAsMain(_profileId);
		ProfileRecoveryState.Reset();
		ProfileRecoveryState.SetLoadInfo(!repairedMain, repairedMain ? null : result.Error);
		ProfileRecoveryState.ValidateProfile(m_ActiveProfile, m_Catalog);
		ProfileLoaded?.Invoke(m_ActiveProfile);
		return result;
	}

	public bool SaveNow()
	{
		return SaveNow(false);
	}

	public bool SaveNow(bool _allowRecoverySave)
	{
		if (m_ActiveProfile == null)
			return false;

		if (ProfileRecoveryState.IsSaveBlocked && !_allowRecoverySave)
		{
			ProfileSaveFailed?.Invoke(ProfileRecoveryState.BlockReason ?? "Сохранение профиля заблокировано.");
			return false;
		}

		EnsureStorage();
		m_ActiveProfile.meta.lastPlayedUtc = DateTime.UtcNow.ToString("O");
		if (!m_Storage.Save(m_ActiveProfile))
		{
			ProfileSaveFailed?.Invoke("Failed to save active profile.");
			return false;
		}

		m_Dirty = false;
		ProfileSaved?.Invoke(m_ActiveProfile);
		return true;
	}

	public bool SaveProfile(ProfileSaveData _profile)
	{
		if (_profile == null)
			return false;
		if (_profile == m_ActiveProfile && ProfileRecoveryState.IsSaveBlocked)
		{
			ProfileSaveFailed?.Invoke(ProfileRecoveryState.BlockReason ?? "Сохранение профиля заблокировано.");
			return false;
		}

		EnsureStorage();
		if (!m_Storage.Save(_profile))
		{
			ProfileSaveFailed?.Invoke("Failed to save profile.");
			return false;
		}

		ProfileSaved?.Invoke(_profile);
		return true;
	}

	public bool SaveActiveProfileToSlot(string _targetProfileId, string _displayName, out string _error)
	{
		_error = null;
		if (m_ActiveProfile == null)
		{
			_error = "No active profile.";
			return false;
		}

		if (ProfileRecoveryState.IsSaveBlocked)
		{
			_error = ProfileRecoveryState.BlockReason ?? "Сохранение профиля заблокировано.";
			ProfileSaveFailed?.Invoke(_error);
			return false;
		}

		EnsureStorage();
		string targetId = string.IsNullOrWhiteSpace(_targetProfileId)
			? CreateUniqueProfileId()
			: _targetProfileId.Trim();
		string displayName = string.IsNullOrWhiteSpace(_displayName)
			? CreateFallbackDisplayName(targetId)
			: _displayName.Trim();

		ProfileSaveData copy = ProfileSaveDataCopy.CloneForSlot(m_ActiveProfile, targetId, displayName);
		if (copy == null)
		{
			_error = "Failed to copy the active profile.";
			ProfileSaveFailed?.Invoke(_error);
			return false;
		}

		if (!m_Storage.Save(copy))
		{
			_error = "Failed to write profile to disk.";
			ProfileSaveFailed?.Invoke(_error);
			return false;
		}

		if (!m_Storage.SaveActiveProfileId(targetId))
		{
			_error = "Failed to persist active profile id.";
			ProfileSaveFailed?.Invoke(_error);
			return false;
		}

		m_ActiveProfile = copy;
		m_Dirty = false;
		ProfileRecoveryState.Reset();
		ProfileRecoveryState.ValidateProfile(m_ActiveProfile, m_Catalog);
		ProfileSaved?.Invoke(m_ActiveProfile);
		return true;
	}

	public void MarkDirty()
	{
		if (ProfileRecoveryState.IsSaveBlocked)
			return;
		m_Dirty = true;
	}

	public bool SaveIfDirty()
	{
		return m_Dirty && SaveNow();
	}
	#endregion

	#region Private Methods
	private void EnsureStorage()
	{
		if (m_Storage != null)
			return;

		m_Storage = new ProfileFileStorage(
			Path.Combine(Application.persistentDataPath, m_ProfilesFolderName));
	}

	private string CreateUniqueProfileId()
	{
		for (int attempt = 0; attempt < 64; attempt++)
		{
			string candidate = Guid.NewGuid().ToString("N");
			if (!m_Storage.HasProfile(candidate))
				return candidate;
		}

		return Guid.NewGuid().ToString("N");
	}

	private static string CreateFallbackDisplayName(string _profileId)
	{
		return string.IsNullOrWhiteSpace(_profileId) ? "Saved game" : _profileId;
	}
	#endregion
}
