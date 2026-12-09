using UnityEngine;

public static class SquadUiPrefabs
{
	public const string MissionPrepCard = "Squads/MissionPrepSquadCard";
	public const string MissionPrepSubgroup = "Squads/MissionPrepSubgroup";
	public const string MissionPrepUnit = "Squads/MissionPrepUnit";

	public static GameObject Instantiate(string _resourcePath, Transform _parent)
	{
		GameObject prefab = Resources.Load<GameObject>(_resourcePath);
		if (prefab == null)
			return null;

		GameObject instance = Object.Instantiate(prefab, _parent, false);
		instance.name = prefab.name;
		return instance;
	}
}
