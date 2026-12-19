using System;
using UnityEngine;

public static class ProfileSaveDataCopy
{
	public static ProfileSaveData CloneForSlot(ProfileSaveData _source, string _profileId, string _displayName)
	{
		if (_source == null || string.IsNullOrWhiteSpace(_profileId))
			return null;

		string json = JsonUtility.ToJson(_source);
		if (string.IsNullOrWhiteSpace(json))
			return null;

		ProfileSaveData clone = JsonUtility.FromJson<ProfileSaveData>(json);
		if (clone == null)
			return null;

		string now = DateTime.UtcNow.ToString("O");
		clone.profileId = _profileId.Trim();
		if (clone.meta == null)
			clone.meta = new ProfileMetaData();
		clone.meta.displayName = string.IsNullOrWhiteSpace(_displayName)
			? clone.profileId
			: _displayName.Trim();
		clone.meta.createdUtc = now;
		clone.meta.lastPlayedUtc = now;
		clone.meta.gameVersion = Application.version;
		return clone;
	}
}
