using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class UnitAllyFireStepPlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 12f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(8);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		UnitCombatLifecycleScheduler.ResetForTests();
		UnitWeaponCombatTickScheduler.ResetForTests();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));
		UnitPresentationHub.ResetForTests();
		UnitPerformanceLOD.ResetForTests();

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs ArmedUnitTemplate");
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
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
	public IEnumerator ProximityBlocked_AllyInFront_StepsAsideAndOpensFire()
	{
		Rig rig = SpawnFaceoff(out GameObject enemy);
		yield return null;
		yield return null;

		PrepareShooter(rig, enemy.transform);
		Assert.That(rig.Fire.IsFiringCommandActive, Is.True, "firing intent was not latched");

		Vector3 shooterStart = rig.Root.transform.position;
		rig.Agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
		Vector3 allyStart = shooterStart + new Vector3(0f, 0f, 0.35f);
		GameObject ally = SpawnBlocker(allyStart, Quaternion.identity, UnitTeamId.Player, "AllyProximityBlocker");
		yield return new WaitForSeconds(0.8f);

		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);

		yield return WaitUntil(
			() => PlanarDistance(rig.Root.transform.position, shooterStart) > 0.3f,
			"proximity sidestep move");

		Vector3 delta = rig.Root.transform.position - shooterStart;
		delta.y = 0f;
		Assert.That(delta.magnitude, Is.InRange(0.3f, 1.05f), "step must stay within 1 m");
		Assert.That(Mathf.Abs(delta.x), Is.GreaterThan(0.3f), "step must be lateral to the fire line");
		Assert.That(Mathf.Abs(delta.z), Is.LessThan(0.3f), "step must not walk forward/back");
		yield return WaitUntil(
			() => PlanarSpeed(rig.Agent) < 0.05f,
			"sidestep settle", 4f);

		Vector3 shifted = rig.Root.transform.position;
		WeaponShotAttemptResult fireResult = WeaponShotAttemptResult.NoWeapon;
		yield return WaitUntil(
			() =>
			{
				fireResult = rig.Fire.TryFireSingleShot();
				return fireResult == WeaponShotAttemptResult.Success;
			},
			"fire opens after sidestep", 5f);
		Assert.That(fireResult, Is.EqualTo(WeaponShotAttemptResult.Success));
		Assert.That(Vector3.Distance(ally.transform.position, allyStart), Is.LessThan(0.05f),
			"blocking ally must not move");

		yield return WaitUntil(
			() => !rig.Busy.HasReason(UnitBusyState.BusyReason.ProximityRelax),
			"proximity unblock after step", 3f);

		rig.Fire.StopFiring();
		rig.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		yield return new WaitForSeconds(0.8f);
		Assert.That(Vector3.Distance(rig.Root.transform.position, shifted), Is.LessThan(0.05f),
			"the stepped unit must not return to its anchor on target loss");

		AssertStepCounters(rig, 1);
		Assert.That(rig.Step.DebugAttemptCount, Is.EqualTo(1), "only one step attempt for the engagement");

		Vector3 nextOrder = new Vector3(2f, 0f, -7f);
		Assert.That(rig.Driver.IssueNavOrder(nextOrder, UnitNavLocomotionDriver.MoveTier.Walk), Is.True,
			"external move order after step was rejected");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		Assert.That(rig.Step.DebugHasAnchor, Is.False, "external move order did not clear the step anchor");
		Assert.That(rig.Step.DebugStepConsumed, Is.False, "external move order did not clear the step budget");
#endif
		yield return WaitUntil(
			() => PlanarDistance(rig.Root.transform.position, shifted) > 0.2f,
			"external order movement after step", 5f);
	}

	[UnityTest]
	public IEnumerator LineOfFireBlocked_CloseAlly_StepsAsideAndOpensFire()
	{
		Rig rig = SpawnFaceoff(out GameObject enemy);
		yield return null;
		yield return null;

		PrepareShooter(rig, enemy.transform);
		Vector3 shooterStart = rig.Root.transform.position;
		rig.Agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
		Vector3 allyStart = shooterStart + new Vector3(0f, 0f, 1.5f);
		GameObject ally = SpawnBlocker(allyStart, Quaternion.identity, UnitTeamId.Player, "AllyLineBlocker");
		yield return new WaitForSeconds(0.8f);

		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return WaitUntil(
			() => rig.Hands.IsWeaponReadyToFire() && rig.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"shooter Aiming ready", 5f);

		WeaponShotAttemptResult blocked = WeaponShotAttemptResult.NoWeapon;
		float preBlockedElapsed = 0f;
		while (blocked != WeaponShotAttemptResult.LineOfFireBlocked && preBlockedElapsed < 3f)
		{
			blocked = rig.Fire.TryFireSingleShot();
			if (blocked != WeaponShotAttemptResult.LineOfFireBlocked)
			{
				yield return null;
				preBlockedElapsed += Time.deltaTime;
			}
		}

		Assert.That(blocked, Is.EqualTo(WeaponShotAttemptResult.LineOfFireBlocked),
			"ally in the fire ray must produce LineOfFireBlocked, got " + blocked);

		yield return WaitUntil(
			() => PlanarDistance(rig.Root.transform.position, shooterStart) > 0.3f,
			"line-of-fire sidestep move");

		Vector3 delta = rig.Root.transform.position - shooterStart;
		delta.y = 0f;
		Assert.That(delta.magnitude, Is.InRange(0.3f, 1.05f), "step must stay within 1 m");
		Assert.That(Mathf.Abs(delta.x), Is.GreaterThan(0.3f), "step must be lateral to the fire line");
		Assert.That(Mathf.Abs(delta.z), Is.LessThan(0.3f), "step must not walk forward/back");
		yield return WaitUntil(
			() => PlanarSpeed(rig.Agent) < 0.05f,
			"sidestep settle", 4f);

		yield return WaitUntil(
			() => rig.Step.DebugRevalidationCount > 0,
			"target LoF revalidation after step", 5f);

		// Diagnostics target override intentionally freezes contact selection; restore the seam target.
		rig.Selector.SetSelectedTargetForDiagnostics(enemy.transform, enemy.transform.position + Vector3.up * 1.2f);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return WaitUntil(
			() => rig.Hands.IsWeaponReadyToFire() && rig.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"post-step Aiming ready", 5f);

		WeaponShotAttemptResult fireResult = WeaponShotAttemptResult.NoWeapon;
		yield return WaitUntil(
			() =>
			{
				fireResult = rig.Fire.TryFireSingleShot();
				return fireResult == WeaponShotAttemptResult.Success;
			},
			"fire opens after LoF sidestep", 5f);
		Assert.That(fireResult, Is.EqualTo(WeaponShotAttemptResult.Success));
		Assert.That(Vector3.Distance(ally.transform.position, allyStart), Is.LessThan(0.05f),
			"blocking ally must not move");
		AssertStepCounters(rig, 1);
	}

	[UnityTest]
	public IEnumerator NoValidLateralSpot_CloseAllyBlocking_DoesNotStep()
	{
		Rig rig = SpawnFaceoff(out GameObject enemy);
		yield return null;
		yield return null;

		PrepareShooter(rig, enemy.transform);
		Vector3 shooterStart = rig.Root.transform.position;
		rig.Agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
		SpawnUnarmed(shooterStart + new Vector3(0.8f, 0f, 0f), Quaternion.identity, UnitTeamId.Player, "AllyLeftOccupied");
		SpawnUnarmed(shooterStart + new Vector3(-0.8f, 0f, 0f), Quaternion.identity, UnitTeamId.Player, "AllyRightOccupied");
		SpawnBlocker(shooterStart + new Vector3(0f, 0f, 0.35f), Quaternion.identity, UnitTeamId.Player, "AllyFrontOccupied");
		yield return new WaitForSeconds(0.8f);

		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);

		yield return WaitUntil(
			() => rig.Step.DebugAttemptCount > 0,
			"blocked step evaluation", 4f);
		yield return new WaitForSeconds(1f);

		Assert.That(rig.Step.DebugStepIssuedCount, Is.EqualTo(0), "no lateral spot must not issue a step");
		Assert.That(rig.Step.DebugAttemptCount, Is.EqualTo(1), "failed attempt must wait for the failure cooldown");
		Assert.That(PlanarDistance(rig.Root.transform.position, shooterStart), Is.LessThan(0.05f),
			"unit must stay on its spot when no lateral candidate is valid");
	}

	[UnityTest]
	public IEnumerator NoBlocker_NoStepAttempt_AndNoMovement()
	{
		Rig rig = SpawnFaceoff(out GameObject enemy);
		yield return null;
		yield return null;

		PrepareShooter(rig, enemy.transform);
		rig.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		Vector3 shooterStart = rig.Root.transform.position;

		yield return WaitUntil(() => rig.Hands.IsWeaponReadyToFire(), "shooter ready", 5f);
		Assert.That(rig.Prox, Is.Not.Null, "no UnitProximityReadyController on shooter");
		Assert.That(rig.Prox.IsProximityMonitorRegistered, Is.True,
			"ready/raised weapon must lazily register the proximity monitor");
		Assert.That(UnitCombatLifecycleScheduler.ProximityMonitorCount, Is.GreaterThanOrEqualTo(1));
		yield return new WaitForSeconds(1f);

		Assert.That(rig.Step.DebugAttemptCount, Is.EqualTo(0), "no blocker must not evaluate a step");
		Assert.That(rig.Step.DebugStepIssuedCount, Is.EqualTo(0));
		Assert.That(PlanarDistance(rig.Root.transform.position, shooterStart), Is.LessThan(0.05f));
	}

	private Rig SpawnFaceoff(out GameObject _enemy)
	{
		Vector3 shooterPos = new Vector3(0f, 0f, -5f);
		Vector3 enemyPos = new Vector3(0f, 0f, 10f);

		GameObject shooterRoot = UnityEngine.Object.Instantiate(
			m_ArmedTemplate, shooterPos, Quaternion.identity);
		shooterRoot.name = "AllyStepShooter";
		m_Spawned.Add(shooterRoot);
		shooterRoot.SetActive(true);
		ConfigureLikeSpawner(shooterRoot, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		Animator animator = shooterRoot.GetComponentInChildren<Animator>(true);
		if (animator != null)
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

		_enemy = SpawnUnarmed(enemyPos, Quaternion.LookRotation(Vector3.back), UnitTeamId.Enemy, "AllyStepEnemy");

		return new Rig
		{
			Root = shooterRoot,
			Fire = shooterRoot.GetComponentInChildren<UnitWeaponFireController>(true),
			Runtime = shooterRoot.GetComponentInChildren<UnitWeaponRuntime>(true),
			Selector = shooterRoot.GetComponentInChildren<TargetSelector>(true),
			Hands = shooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true),
			Busy = shooterRoot.GetComponentInChildren<UnitBusyState>(true),
			Agent = shooterRoot.GetComponentInChildren<NavMeshAgent>(true),
			Driver = shooterRoot.GetComponentInChildren<UnitNavLocomotionDriver>(true),
			Step = shooterRoot.GetComponentInChildren<UnitAllyFireStepController>(true),
			Prox = shooterRoot.GetComponentInChildren<UnitProximityReadyController>(true),
		};
	}

	private void PrepareShooter(Rig _rig, Transform _enemy)
	{
		Assert.That(_rig.Fire, Is.Not.Null, "no UnitWeaponFireController on shooter");
		Assert.That(_rig.Runtime, Is.Not.Null, "no UnitWeaponRuntime on shooter");
		Assert.That(_rig.Selector, Is.Not.Null, "no TargetSelector on shooter");
		Assert.That(_rig.Hands, Is.Not.Null, "no UnitWeaponReadyHandsLayer on shooter");
		Assert.That(_rig.Busy, Is.Not.Null, "no UnitBusyState on shooter");
		Assert.That(_rig.Agent, Is.Not.Null, "no NavMeshAgent on shooter");
		Assert.That(_rig.Driver, Is.Not.Null, "no UnitNavLocomotionDriver on shooter");
		Assert.That(_rig.Step, Is.Not.Null, "no UnitAllyFireStepController on shooter");

		UnitWeaponFireDisciplineController discipline =
			_rig.Root.GetComponentInChildren<UnitWeaponFireDisciplineController>(true);
		if (discipline != null)
			discipline.enabled = false;

		UnitWeaponAimProgressController aimProgress =
			_rig.Root.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (aimProgress != null)
			aimProgress.enabled = false;

		_rig.Runtime.SetSelectedFireMode(WeaponFireMode.SemiAuto);
		_rig.Runtime.SetAimProgress(0f);
		_rig.Fire.RequireBarrelAlignedToFire = false;
		_rig.Fire.RequireVisibleTarget = false;
		_rig.Selector.SetSelectedTargetForDiagnostics(_enemy, _enemy.position + Vector3.up * 1.2f);
		_rig.Fire.StartFiring();
		Assert.That(_rig.Fire.IsFiringCommandActive, Is.True, "firing intent was not latched before any blocker");
		_rig.Runtime.SetAimProgress(1f);
	}

	private GameObject SpawnUnarmed(Vector3 _position, Quaternion _rotation, UnitTeamId _team, string _name)
	{
		GameObject go = UnityEngine.Object.Instantiate(m_UnitTemplate, _position, _rotation);
		go.name = _name;
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, _team, new UnitSpawnLoadout());
		return go;
	}

	private GameObject SpawnBlocker(Vector3 _position, Quaternion _rotation, UnitTeamId _team, string _name)
	{
		GameObject go = UnityEngine.Object.Instantiate(m_ArmedTemplate, _position, _rotation);
		go.name = _name;
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, _team, new UnitSpawnLoadout());
		Animator animator = go.GetComponentInChildren<Animator>(true);
		if (animator != null)
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		DisableIfPresent<UnitAIController>(go);
		DisableIfPresent<UnitWeaponFireController>(go);
		DisableIfPresent<UnitWeaponFireDisciplineController>(go);
		DisableIfPresent<TargetSelector>(go);
		DisableIfPresent<EngagementDecisionController>(go);
		NavMeshAgent agent = go.GetComponentInChildren<NavMeshAgent>(true);
		if (agent != null)
			agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
		return go;
	}

	private static void DisableIfPresent<T>(GameObject _root) where T : Behaviour
	{
		T component = _root.GetComponentInChildren<T>(true);
		if (component != null)
			component.enabled = false;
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

	private static void AssertStepCounters(Rig _rig, int _expectedSteps)
	{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
		Assert.That(_rig.Step.DebugStepIssuedCount, Is.EqualTo(_expectedSteps), "unexpected sidestep count");
		Assert.That(_rig.Step.DebugCandidateCount, Is.GreaterThan(0), "sidestep did not validate candidates");
#endif
	}

	private static float PlanarDistance(Vector3 _a, Vector3 _b)
	{
		Vector3 delta = _b - _a;
		delta.y = 0f;
		return delta.magnitude;
	}

	private static float PlanarSpeed(NavMeshAgent _agent)
	{
		if (_agent == null)
			return 0f;
		Vector3 velocity = _agent.velocity;
		velocity.y = 0f;
		return velocity.magnitude;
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

	private static IEnumerator WaitUntil(Func<bool> _condition, string _what, float _timeout = k_TimeoutSeconds)
	{
		float elapsed = 0f;
		bool ok = false;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (ok)
				break;
			yield return null;
			elapsed += Time.deltaTime;
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}

	private struct Rig
	{
		public GameObject Root;
		public UnitWeaponFireController Fire;
		public UnitWeaponRuntime Runtime;
		public TargetSelector Selector;
		public UnitWeaponReadyHandsLayer Hands;
		public UnitBusyState Busy;
		public NavMeshAgent Agent;
		public UnitNavLocomotionDriver Driver;
		public UnitAllyFireStepController Step;
		public UnitProximityReadyController Prox;
	}
}
