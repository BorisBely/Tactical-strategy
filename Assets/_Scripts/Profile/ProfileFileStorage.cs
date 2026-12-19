using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

public sealed class ProfileLoadResult
{
	public bool Success;
	public bool UsedBackup;
	public ProfileSaveData Profile;
	public string Error;
}

public sealed class ProfileSlotInfo
{
	public string ProfileId;
	public string DisplayName;
	public string LastPlayedUtc;
	public DateTime LastPlayedUtcValue;
	public bool UsedBackup;
}

public sealed class ProfileFileStorage
{
	#region Constants
	private const string c_ProfileFileName = "profile.json";
	private const string c_BackupFileName = "profile.backup.json";
	private const string c_ActiveProfileFileName = "active_profile.txt";
	#endregion

	#region Private Fields
	private readonly string m_RootDirectory;
	#endregion

	#region Public Properties
	public string RootDirectory => m_RootDirectory;
	#endregion

	#region Public Methods
	public ProfileFileStorage(string _rootDirectory)
	{
		m_RootDirectory = string.IsNullOrWhiteSpace(_rootDirectory)
			? Path.Combine(Application.persistentDataPath, "Profiles")
			: _rootDirectory;
	}

	public string GetProfileDirectory(string _profileId)
	{
		return Path.Combine(m_RootDirectory, NormalizeProfileId(_profileId));
	}

	public string GetProfilePath(string _profileId)
	{
		return Path.Combine(GetProfileDirectory(_profileId), c_ProfileFileName);
	}

	public string GetBackupPath(string _profileId)
	{
		return Path.Combine(GetProfileDirectory(_profileId), c_BackupFileName);
	}

	public string GetActiveProfilePath()
	{
		return Path.Combine(m_RootDirectory, c_ActiveProfileFileName);
	}

	public bool HasProfile(string _profileId)
	{
		return !string.IsNullOrWhiteSpace(_profileId) &&
		       (File.Exists(GetProfilePath(_profileId)) || File.Exists(GetBackupPath(_profileId)));
	}

	public bool HasBackup(string _profileId)
	{
		return !string.IsNullOrWhiteSpace(_profileId) && File.Exists(GetBackupPath(_profileId));
	}

	public List<ProfileSlotInfo> ListSlots()
	{
		var slots = new List<ProfileSlotInfo>();
		if (!Directory.Exists(m_RootDirectory))
			return slots;

		string[] directories;
		try
		{
			directories = Directory.GetDirectories(m_RootDirectory);
		}
		catch (Exception exception)
		{
			Debug.LogWarning($"ProfileFileStorage: failed to enumerate profiles: {exception.Message}");
			return slots;
		}

		for (int i = 0; i < directories.Length; i++)
		{
			string directoryName = Path.GetFileName(directories[i]);
			if (string.IsNullOrWhiteSpace(directoryName) ||
			    !string.Equals(NormalizeProfileId(directoryName), directoryName, StringComparison.Ordinal))
			{
				continue;
			}

			ProfileLoadResult loaded = Load(directoryName);
			if (!loaded.Success || loaded.Profile == null)
				continue;

			if (!string.Equals(NormalizeProfileId(loaded.Profile.profileId), directoryName, StringComparison.OrdinalIgnoreCase))
				continue;

			ProfileMetaData meta = loaded.Profile.meta ?? new ProfileMetaData();
			slots.Add(new ProfileSlotInfo
			{
				ProfileId = directoryName,
				DisplayName = string.IsNullOrWhiteSpace(meta.displayName) ? directoryName : meta.displayName,
				LastPlayedUtc = meta.lastPlayedUtc,
				LastPlayedUtcValue = ParseUtc(meta.lastPlayedUtc),
				UsedBackup = loaded.UsedBackup
			});
		}

		slots.Sort((_left, _right) =>
		{
			int byDate = _right.LastPlayedUtcValue.CompareTo(_left.LastPlayedUtcValue);
			if (byDate != 0)
				return byDate;
			return string.Compare(_left.DisplayName, _right.DisplayName, StringComparison.OrdinalIgnoreCase);
		});
		return slots;
	}

	public string LoadActiveProfileId()
	{
		string path = GetActiveProfilePath();
		if (!File.Exists(path))
			return null;

		try
		{
			string id = File.ReadAllText(path, Encoding.UTF8).Trim();
			return string.IsNullOrWhiteSpace(id) ? null : id;
		}
		catch (Exception exception)
		{
			Debug.LogWarning($"ProfileFileStorage: failed to read active profile id: {exception.Message}");
			return null;
		}
	}

	public bool SaveActiveProfileId(string _profileId)
	{
		if (string.IsNullOrWhiteSpace(_profileId))
			return false;

		try
		{
			Directory.CreateDirectory(m_RootDirectory);
			File.WriteAllText(GetActiveProfilePath(), _profileId.Trim(), new UTF8Encoding(false));
			return true;
		}
		catch (Exception exception)
		{
			Debug.LogError($"ProfileFileStorage: failed to write active profile id: {exception.Message}");
			return false;
		}
	}

	public bool Save(ProfileSaveData _profile)
	{
		if (_profile == null || string.IsNullOrWhiteSpace(_profile.profileId))
		{
			Debug.LogError("ProfileFileStorage: profile or profileId is empty.");
			return false;
		}

		string directory = GetProfileDirectory(_profile.profileId);
		string targetPath = GetProfilePath(_profile.profileId);
		string backupPath = GetBackupPath(_profile.profileId);
		string temporaryPath = targetPath + ".tmp";

		try
		{
			Directory.CreateDirectory(directory);
			string json = JsonUtility.ToJson(_profile, true);
			File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));

			if (File.Exists(targetPath))
				ReplaceFile(temporaryPath, targetPath, backupPath);
			else
				File.Move(temporaryPath, targetPath);

			return true;
		}
		catch (Exception exception)
		{
			TryDelete(temporaryPath);
			Debug.LogError($"ProfileFileStorage: failed to save profile '{_profile.profileId}': {exception.Message}");
			return false;
		}
	}

	public ProfileLoadResult Load(string _profileId)
	{
		var result = new ProfileLoadResult();
		if (string.IsNullOrWhiteSpace(_profileId))
		{
			result.Error = "Profile id is empty.";
			return result;
		}

		string targetPath = GetProfilePath(_profileId);
		if (TryReadProfile(targetPath, out ProfileSaveData profile, out string mainError))
		{
			result.Success = true;
			result.Profile = profile;
			return result;
		}

		string backupPath = GetBackupPath(_profileId);
		if (TryReadProfile(backupPath, out profile, out string backupError))
		{
			result.Success = true;
			result.UsedBackup = true;
			result.Profile = profile;
			return result;
		}

		result.Error = string.IsNullOrWhiteSpace(mainError)
			? backupError
			: mainError + " " + backupError;
		return result;
	}

	public ProfileLoadResult LoadBackup(string _profileId)
	{
		var result = new ProfileLoadResult();
		if (string.IsNullOrWhiteSpace(_profileId))
		{
			result.Error = "Profile id is empty.";
			return result;
		}

		string backupPath = GetBackupPath(_profileId);
		if (TryReadProfile(backupPath, out ProfileSaveData profile, out string backupError))
		{
			result.Success = true;
			result.UsedBackup = true;
			result.Profile = profile;
			return result;
		}

		result.Error = backupError;
		return result;
	}

	public bool RestoreBackupAsMain(string _profileId)
	{
		if (string.IsNullOrWhiteSpace(_profileId))
			return false;

		string backupPath = GetBackupPath(_profileId);
		string targetPath = GetProfilePath(_profileId);
		string temporaryPath = targetPath + ".restore.tmp";
		try
		{
			if (!File.Exists(backupPath))
				return false;

			Directory.CreateDirectory(GetProfileDirectory(_profileId));
			File.Copy(backupPath, temporaryPath, true);
			if (File.Exists(targetPath))
				File.Delete(targetPath);
			File.Move(temporaryPath, targetPath);
			return true;
		}
		catch (Exception exception)
		{
			TryDelete(temporaryPath);
			Debug.LogError($"ProfileFileStorage: failed to restore backup as main for '{_profileId}': {exception.Message}");
			return false;
		}
	}

	public bool DeleteProfile(string _profileId)
	{
		if (string.IsNullOrWhiteSpace(_profileId))
			return false;

		string directory = GetProfileDirectory(_profileId);
		try
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);

			if (string.Equals(LoadActiveProfileId(), _profileId, StringComparison.Ordinal))
				TryDelete(GetActiveProfilePath());

			return true;
		}
		catch (Exception exception)
		{
			Debug.LogError($"ProfileFileStorage: failed to delete profile '{_profileId}': {exception.Message}");
			return false;
		}
	}
	#endregion

	#region Private Methods
	private static DateTime ParseUtc(string _text)
	{
		if (string.IsNullOrWhiteSpace(_text))
			return DateTime.MinValue;

		return DateTime.TryParse(_text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime value)
			? value
			: DateTime.MinValue;
	}

	private static bool TryReadProfile(string _path, out ProfileSaveData _profile, out string _error)
	{
		_profile = null;
		_error = null;

		if (!File.Exists(_path))
		{
			_error = $"Missing profile file '{_path}'.";
			return false;
		}

		try
		{
			string json = File.ReadAllText(_path, Encoding.UTF8);
			_profile = JsonUtility.FromJson<ProfileSaveData>(json);
			if (_profile == null)
			{
				_error = $"Profile file '{_path}' is not valid JSON.";
				return false;
			}

			if (_profile.schemaVersion <= 0 || _profile.schemaVersion > ProfileSchema.CurrentVersion)
			{
				_error = $"Unsupported profile schema {_profile.schemaVersion} in '{_path}'.";
				_profile = null;
				return false;
			}

			ProfileSchema.Migrate(_profile);
			return true;
		}
		catch (Exception exception)
		{
			_error = $"Failed to read profile '{_path}': {exception.Message}";
			_profile = null;
			return false;
		}
	}

	private static void ReplaceFile(string _temporaryPath, string _targetPath, string _backupPath)
	{
		try
		{
			File.Replace(_temporaryPath, _targetPath, _backupPath, true);
		}
		catch (PlatformNotSupportedException)
		{
			File.Copy(_targetPath, _backupPath, true);
			File.Copy(_temporaryPath, _targetPath, true);
			TryDelete(_temporaryPath);
		}
		catch (IOException)
		{
			File.Copy(_targetPath, _backupPath, true);
			File.Copy(_temporaryPath, _targetPath, true);
			TryDelete(_temporaryPath);
		}
	}

	private static string NormalizeProfileId(string _profileId)
	{
		if (string.IsNullOrWhiteSpace(_profileId))
			return "default";

		string trimmed = _profileId.Trim();
		char[] invalid = Path.GetInvalidFileNameChars();
		var builder = new StringBuilder(trimmed.Length);
		for (int i = 0; i < trimmed.Length; i++)
		{
			char character = trimmed[i];
			bool isInvalid = false;
			for (int j = 0; j < invalid.Length; j++)
			{
				if (invalid[j] == character)
				{
					isInvalid = true;
					break;
				}
			}

			builder.Append(isInvalid ? '_' : character);
		}

		string result = builder.ToString().Trim();
		return string.IsNullOrEmpty(result) ? "default" : result;
	}

	private static void TryDelete(string _path)
	{
		try
		{
			if (File.Exists(_path))
				File.Delete(_path);
		}
		catch
		{
		}
	}
	#endregion
}
