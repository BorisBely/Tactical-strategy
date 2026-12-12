using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode contract for the combat reaction chain: a high-quality new contact
/// must become Detected after its short recognition interval, then Selected and G6
/// without the legacy acquire queue or identity commit; losing LOS revokes aim while keeping memory.
/// </summary>
public sealed class CombatReactionTimingPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 4f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(2);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs ArmedUnitTemplate");
		Assert.That(m_UnitTemplate, Is.Not.Null, "TestArena needs UnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				UnityEngine.Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator HighQualityNearHostile_DetectedSelectedAndG6WithoutIdentityWait()
	{
		Pair pair = SpawnPair(8f);
		yield return null;
		yield return null;

		UnitVision vision = pair.Shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD lod = UnitPerformanceLOD.Ensure(pair.Shooter);
		lod.SetCombatRelevant(true);
		lod.EvaluateNow();
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		float started = Time.time;
		bool detected = false;
		bool selected = false;
		bool g6Contact = false;
		float finished = -1f;
		while (Time.time - started < k_TimeoutSeconds)
		{
			detected = pair.Detection.TryGetContact(pair.Enemy.transform, out PerceivedContact contact) &&
			           contact != null &&
			           contact.State == DetectionState.Detected;
			selected = pair.Selector.SelectedTarget == pair.Enemy.transform;
			g6Contact = pair.G6.IsFireContact;
			if (detected && selected && g6Contact)
			{
				finished = Time.time;
				break;
			}

			yield return null;
		}

		Assert.That(detected, Is.True, "high-quality target was not Detected");
		Assert.That(selected, Is.True, "Detected target was not Selected");
		Assert.That(g6Contact, Is.True, "G6 never reached Aim/Fire");
		Assert.That(finished - started, Is.LessThan(1.5f),
			"detection→selection→G6 exceeded the fast reaction budget");

		pair.Detection.TryGetContact(pair.Enemy.transform, out PerceivedContact known);
		Assert.That(known.Relationship, Is.EqualTo(PerceivedRelationship.Hostile));
		Assert.That(known.Identity, Is.EqualTo(PerceivedIdentity.Unknown),
			"combat relationship must not wait for identity commit");
		Assert.That(pair.Ai.CurrentEngageTarget, Is.EqualTo(pair.Selector.SelectedTarget),
			"AI engage target must project TargetSelector.SelectedTarget");
	}

	[UnityTest]
	public IEnumerator LostLos_RevokesAimAndStopsFireDecision()
	{
		Pair pair = SpawnPair(8f);
		yield return null;
		yield return null;

		UnitVision vision = pair.Shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD.Ensure(pair.Shooter).SetCombatRelevant(true);
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		bool ready = false;
		float started = Time.time;
		while (Time.time - started < k_TimeoutSeconds && !ready)
		{
			ready = pair.Selector.HasSelectedAimPoint && pair.G6.IsFireContact;
			if (!ready)
				yield return null;
		}

		Assert.That(ready, Is.True, "chain did not reach a live aim");

		pair.Enemy.transform.position = new Vector3(0f, 0f, 400f);
		vision.RequestImmediateScan();

		bool revoked = false;
		started = Time.time;
		while (Time.time - started < k_TimeoutSeconds && !revoked)
		{
			revoked = !pair.Selector.HasSelectedAimPoint && !pair.G6.IsFireContact;
			if (!revoked)
				yield return null;
		}

		Assert.That(revoked, Is.True, "lost LOS kept aim or fire decision");
		Assert.That(pair.Detection.TryGetContact(pair.Enemy.transform, out _), Is.True,
			"lost LOS must keep the contact for memory/reacquire");
	}

	[UnityTest]
	public IEnumerator Reappear_KnownTarget_ReacquiresWithoutFreshAcquire()
	{
		Pair pair = SpawnPair(8f);
		yield return null;
		yield return null;

		UnitVision vision = pair.Shooter.GetComponentInChildren<UnitVision>(true);
		UnitPerformanceLOD.Ensure(pair.Shooter).SetCombatRelevant(true);
		vision.SetVisionRange(150f);
		vision.RequestImmediateScan();

		bool detected = false;
		float started = Time.time;
		while (Time.time - started < k_TimeoutSeconds && !detected)
		{
			detected = pair.Detection.TryGetContact(pair.Enemy.transform, out PerceivedContact c) &&
			           c != null && c.State == DetectionState.Detected;
			if (!detected)
				yield return null;
		}

		Assert.That(detected, Is.True, "new contact did not complete recognition");

		Vector3 knownPosition = pair.Enemy.transform.position;
		pair.Enemy.transform.position = new Vector3(0f, 0f, 400f);
		vision.RequestImmediateScan();
		yield return new WaitForSeconds(0.6f);

		pair.Enemy.transform.position = knownPosition;
		vision.RequestImmediateScan();
		started = Time.time;
		bool reacquired = false;
		while (Time.time - started < k_TimeoutSeconds && !reacquired)
		{
			reacquired = pair.Detection.TryGetContact(pair.Enemy.transform, out PerceivedContact c) &&
			             c != null &&
			             c.HasDetectionHistory &&
			             c.State == DetectionState.Detected &&
			             pair.Selector.SelectedTarget == pair.Enemy.transform;
			if (!reacquired)
				yield return null;
		}

		Assert.That(reacquired, Is.True, "known target was not reacquired");
		Assert.That(Time.time - started, Is.LessThan(1.5f),
			"known target reacquire exceeded the fast budget");
	}

	private Pair SpawnPair(float _distanceMeters)
	{
		float half = _distanceMeters * 0.5f;
		Vector3 shooterPos = new Vector3(0f, 0f, -half);
		Vector3 enemyPos = new Vector3(0f, 0f, half);
		Quaternion shooterRot = Quaternion.LookRotation((enemyPos - shooterPos).normalized);
		Quaternion enemyRot = Quaternion.LookRotation((shooterPos - enemyPos).normalized);

		GameObject shooter = UnityEngine.Object.Instantiate(m_ArmedTemplate, shooterPos, shooterRot);
		shooter.name = "ReactionShooter";
		GameObject enemy = UnityEngine.Object.Instantiate(m_UnitTemplate, enemyPos, enemyRot);
		enemy.name = "ReactionEnemy";
		m_Spawned.Add(shooter);
		m_Spawned.Add(enemy);

		shooter.SetActive(true);
		enemy.SetActive(true);
		ConfigureLikeSpawner(shooter, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		ConfigureLikeSpawner(enemy, UnitTeamId.Enemy, new UnitSpawnLoadout());

		DisableLocomotion(shooter);
		DisableLocomotion(enemy);
		UnitAIController ai = shooter.GetComponentInChildren<UnitAIController>(true);
		Assert.That(ai, Is.Not.Null, "armed template has no UnitAIController");

		UnitWeaponReadyHandsLayer readyHands = shooter.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		Assert.That(readyHands, Is.Not.Null, "armed template has no ReadyHands");
		readyHands.ApplyDefaultEquippedPose();

		TargetSelector selector = shooter.GetComponentInChildren<TargetSelector>(true);
		EngagementDecisionController g6 = shooter.GetComponentInChildren<EngagementDecisionController>(true);
		DetectionProcessor detection = shooter.GetComponentInChildren<DetectionProcessor>(true);
		Assert.That(selector, Is.Not.Null, "no TargetSelector");
		Assert.That(g6, Is.Not.Null, "no EngagementDecisionController");
		Assert.That(detection, Is.Not.Null, "no DetectionProcessor");

		return new Pair
		{
			Shooter = shooter,
			Enemy = enemy,
			Selector = selector,
			G6 = g6,
			Detection = detection,
			Ai = ai
		};
	}

	private static void DisableLocomotion(GameObject _root)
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

	private struct Pair
	{
		public GameObject Shooter;
		public GameObject Enemy;
		public TargetSelector Selector;
		public EngagementDecisionController G6;
		public DetectionProcessor Detection;
		public UnitAIController Ai;
	}
}
