using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Shared setup for plan-4 AI PlayMode tests. Uses the existing TestArena templates;
/// does not create a second scene or change runtime logic.
/// </summary>
public static class AIUnitPlayModeTestKit
{
	public const string ArenaPath = "Assets/Scenes/Tests/TestArena.unity";

	private static readonly List<GameObject> s_Spawned = new List<GameObject>(8);
	private static GameObject s_ArmedTemplate;
	private static GameObject s_UnitTemplate;

	public static IEnumerator LoadArena()
	{
		DestroyAll();
		SceneManager.LoadScene(ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;
		s_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		s_UnitTemplate = FindInActiveScene("UnitTemplate");
		Assert.That(s_ArmedTemplate, Is.Not.Null, "TestArena needs ArmedUnitTemplate");
		Assert.That(s_UnitTemplate, Is.Not.Null, "TestArena needs UnitTemplate");
	}

	public static GameObject SpawnArmed(Vector3 _position, Quaternion _rotation, string _name = "AITestUnit")
	{
		GameObject unit = SpawnAndConfigure(
			s_ArmedTemplate, _position, _rotation, _name, UnitTeamId.Player, true);
		// Существующий набор plan-4 проверяет автономную тактическую машину, а не
		// ограниченную роль игрока. Команду и визуальные отношения не меняем.
		unit.GetComponentInChildren<UnitAIController>(true)?.ConfigureControlMode(UnitAIControlMode.Enemy);
		return unit;
	}

	public static GameObject SpawnEnemy(Vector3 _position, Quaternion _rotation, string _name = "AITestEnemy")
	{
		return SpawnAndConfigure(s_UnitTemplate, _position, _rotation, _name, UnitTeamId.Enemy, false);
	}

	public static GameObject SpawnPlayerUnit(Vector3 _position, Quaternion _rotation, string _name)
	{
		return SpawnAndConfigure(s_UnitTemplate, _position, _rotation, _name, UnitTeamId.Player, false);
	}

	public static void DisableLocomotion(GameObject _root)
	{
		UnitNavLocomotionDriver driver = _root.GetComponentInChildren<UnitNavLocomotionDriver>(true);
		if (driver != null)
			driver.enabled = false;
		UnityEngine.AI.NavMeshAgent agent = _root.GetComponentInChildren<UnityEngine.AI.NavMeshAgent>(true);
		if (agent != null)
			agent.enabled = false;
		UnitClickToMove clickToMove = _root.GetComponentInChildren<UnitClickToMove>(true);
		if (clickToMove != null)
			clickToMove.enabled = false;
	}

	public static void DestroyAll()
	{
		for (int i = 0; i < s_Spawned.Count; i++)
			if (s_Spawned[i] != null)
				UnityEngine.Object.Destroy(s_Spawned[i]);
		s_Spawned.Clear();
	}

	public static IEnumerator WaitUntil(Func<bool> _condition, string _what, float _timeoutSeconds = 8f)
	{
		bool ok = false;
		float started = Time.time;
		while (!ok && Time.time - started < _timeoutSeconds)
		{
			ok = _condition();
			if (!ok)
				yield return null;
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}

	private static GameObject SpawnAndConfigure(
		GameObject _template,
		Vector3 _position,
		Quaternion _rotation,
		string _name,
		UnitTeamId _team,
		bool _starterLoadout)
	{
		GameObject instance = UnityEngine.Object.Instantiate(_template, _position, _rotation);
		instance.name = _name;
		s_Spawned.Add(instance);
		instance.SetActive(true);
		ConfigureLikeSpawner(
			instance,
			_team,
			_starterLoadout ? BuildStarterBasedLoadout(_template) : new UnitSpawnLoadout());
		return instance;
	}

	private static void ConfigureLikeSpawner(GameObject _root, UnitTeamId _team, UnitSpawnLoadout _loadout)
	{
		UnitFactionConfigurator configurator = _root.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on unit");
		configurator.Configure(new UnitSpawnConfig(_team, _loadout, false));
		configurator.ApplyConfiguration();
	}

	private static UnitSpawnLoadout BuildStarterBasedLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		Assert.That(starter, Is.Not.Null, "template has no starter loadout");

		Type type = starter.GetType();
		System.Reflection.BindingFlags flags =
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
		ItemDefinition weapon = type.GetField("m_WeaponItem", flags)?.GetValue(starter) as ItemDefinition;
		ItemDefinition mag = type.GetField("m_MagazineItem", flags)?.GetValue(starter) as ItemDefinition;
		AmmoDefinition ammo = type.GetField("m_AmmoForMagazines", flags)?.GetValue(starter) as AmmoDefinition;
		int spares = 2;
		object spareObj = type.GetField("m_SpareLoadedMagazinesInBag", flags)?.GetValue(starter);
		if (spareObj is int spareCount)
			spares = spareCount;

		ItemDefinition[] bagMags = new ItemDefinition[Mathf.Max(0, spares)];
		for (int i = 0; i < bagMags.Length; i++)
			bagMags[i] = mag;
		return new UnitSpawnLoadout(
			weapon, null, null, bagMags,
			Array.Empty<ItemDefinition>(), ammo, -1, true);
	}

	private static GameObject FindInActiveScene(string _name)
	{
		GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
		for (int i = 0; i < roots.Length; i++)
		{
			Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
			for (int j = 0; j < children.Length; j++)
				if (children[j].name == _name)
					return children[j].gameObject;
		}

		return null;
	}
}
