using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class VisionPlayModeTestKit
{
	public const string ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	public static IEnumerator LoadArena()
	{
		SceneManager.LoadScene(ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;
	}

	public static GameObject FindUnitTemplate()
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
			{
				if (children[j].name == "UnitTemplate")
					return children[j].gameObject;
			}
		}

		return null;
	}

	public static GameObject SpawnUnarmed(
		GameObject _template,
		Vector3 _position,
		Quaternion _rotation,
		UnitTeamId _team,
		string _name)
	{
		Assert.That(_template, Is.Not.Null, "UnitTemplate missing");
		GameObject instance = Object.Instantiate(_template, _position, _rotation);
		instance.name = _name;

		UnitTeam team = instance.GetComponent<UnitTeam>();
		if (team != null)
			team.SetTeam(_team);

		DisableLocomotion(instance);

		UnitAIController ai = instance.GetComponent<UnitAIController>();
		if (ai != null)
			ai.enabled = false;
		TargetSelector selector = instance.GetComponent<TargetSelector>();
		if (selector != null)
			selector.enabled = false;

		instance.SetActive(true);
		return instance;
	}

	public static void DisableLocomotion(GameObject _instance)
	{
		UnitNavLocomotionDriver driver = _instance.GetComponent<UnitNavLocomotionDriver>();
		if (driver != null)
			driver.enabled = false;
		UnityEngine.AI.NavMeshAgent agent = _instance.GetComponent<UnityEngine.AI.NavMeshAgent>();
		if (agent != null)
			agent.enabled = false;
		UnitClickToMove clickToMove = _instance.GetComponent<UnitClickToMove>();
		if (clickToMove != null)
			clickToMove.enabled = false;
	}

	public static void DisableShootingRangeTargets()
	{
		ShootingRangeTarget[] targets = Object.FindObjectsByType<ShootingRangeTarget>(
			FindObjectsInactive.Include,
			FindObjectsSortMode.None);
		for (int i = 0; i < targets.Length; i++)
		{
			if (targets[i] != null)
				targets[i].gameObject.SetActive(false);
		}
	}

	public static void DestroyAll(GameObject[] _objects)
	{
		for (int i = 0; i < _objects.Length; i++)
		{
			if (_objects[i] != null)
				Object.Destroy(_objects[i]);
		}
	}
}
