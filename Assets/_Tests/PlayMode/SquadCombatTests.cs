using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Stage 3.6: live fire on Tests/TestArena. Armed shooter (M4, Player team) vs
/// unarmed enemy unit (Enemy team) at 25 m. The enemy is a full unit so vision
/// genuinely perceives it; selection is forced via the diagnostics seam.
/// </summary>
public sealed class SquadCombatTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 30f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ArenaPath));

		m_ArmedTemplate = FindInActiveScene("ArmedUnitTemplate");
		Assert.That(m_ArmedTemplate, Is.Not.Null, "TestArena needs inactive ArmedUnitTemplate");
		m_UnitTemplate = FindInActiveScene("UnitTemplate");
		Assert.That(m_UnitTemplate, Is.Not.Null, "TestArena needs inactive UnitTemplate");
	}

	[TearDown]
	public void TearDown()
	{
		for (int i = 0; i < m_Spawned.Count; i++)
			if (m_Spawned[i] != null)
				Object.Destroy(m_Spawned[i]);
		m_Spawned.Clear();
	}

	[UnityTest]
	public IEnumerator SingleShot_WoundsEnemy_ConsumesAmmo()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;
		ConfigureFaceoff(pair, new Vector3(0f, 0f, 15f));
		yield return null;

		int ammoBefore = MagazineAmmo(pair.Shooter.Runtime);
		Assert.That(ammoBefore, Is.GreaterThan(0), "shooter spawned without ammo");

		WeaponShotAttemptResult last = WeaponShotAttemptResult.NoWeapon;
		float loggedAt = -10f;
		int polls = 0;
		yield return WaitUntil(() =>
		{
			polls++;
			last = pair.Shooter.Fire.TryFireSingleShot();
			float now = Time.time;
			if (now - loggedAt > 2f)
			{
				loggedAt = now;
				Debug.Log($"[FIRE] t={now:F0}s polls={polls} scale={Time.timeScale} gate={last} enemyInjuries={EnemyInjuries(pair.Enemy)}");
			}
			return last == WeaponShotAttemptResult.Success;
		}, "first successful shot");

		Assert.That(EnemyInjuries(pair.Enemy), Is.GreaterThan(0), "enemy took no injury, last=" + last);
		Assert.That(MagazineAmmo(pair.Shooter.Runtime), Is.LessThan(ammoBefore), "ammo not consumed");
	}

	[UnityTest]
	public IEnumerator TacticalReload_RefillsMagazine()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;
		ConfigureFaceoff(pair, new Vector3(0f, 0f, 15f));
		yield return null;

		yield return WaitUntil(() =>
			pair.Shooter.Fire.TryFireSingleShot() == WeaponShotAttemptResult.Success, "warm-up shot");

		int ammoAfterShots = MagazineAmmo(pair.Shooter.Runtime);
		Assert.That(ammoAfterShots, Is.GreaterThan(0), "mag unexpectedly empty after warm-up");

		Assert.That(pair.Shooter.Reload.TryStartReload(), Is.True, "tactical reload did not start");

		yield return WaitUntil(() => !pair.Shooter.Reload.IsReloadingWeapon, "reload finish", 15f);

		Assert.That(MagazineAmmo(pair.Shooter.Runtime), Is.GreaterThan(ammoAfterShots), "mag not refilled by reload");
	}

	private EnemyPair SpawnFaceoff()
	{
		Vector3 shooterPos = new Vector3(0f, 0f, -10f);
		Vector3 enemyPos = new Vector3(0f, 0f, 15f);

		GameObject shooterGo = Object.Instantiate(
			m_ArmedTemplate, shooterPos,
			Quaternion.LookRotation((enemyPos - shooterPos).normalized));
		shooterGo.name = "TestShooter";
		m_Spawned.Add(shooterGo);

		GameObject enemyGo = Object.Instantiate(
			m_UnitTemplate, enemyPos,
			Quaternion.LookRotation((shooterPos - enemyPos).normalized));
		enemyGo.name = "TestEnemy";
		m_Spawned.Add(enemyGo);

		// Like the game spawners, but split in two phases: activation first
		// (Awakes must run), configuration after the first frames.
		shooterGo.SetActive(true);
		enemyGo.SetActive(true);

		var pair = new EnemyPair
		{
			Shooter = new Shooter
			{
				Member = shooterGo.GetComponentInChildren<RtsUnitMember>(),
				Fire = shooterGo.GetComponentInChildren<UnitWeaponFireController>(),
				Selector = shooterGo.GetComponentInChildren<TargetSelector>(),
				Reload = shooterGo.GetComponentInChildren<UnitWeaponReloadController>(),
				Runtime = shooterGo.GetComponentInChildren<UnitWeaponRuntime>()
			},
			Enemy = enemyGo.GetComponentInChildren<RtsUnitMember>(),
			EnemyHealth = enemyGo.GetComponentInChildren<UnitHealth>()
		};
		Assert.That(pair.Shooter.Member, Is.Not.Null, "no RtsUnitMember");
		Assert.That(pair.Shooter.Fire, Is.Not.Null, "no FireController");
		Assert.That(pair.Shooter.Selector, Is.Not.Null, "no TargetSelector");
		Assert.That(pair.Shooter.Reload, Is.Not.Null, "no ReloadController");
		Assert.That(pair.Shooter.Runtime, Is.Not.Null, "no WeaponRuntime");
		Assert.That(pair.Enemy, Is.Not.Null, "no enemy member");
		Assert.That(pair.EnemyHealth, Is.Not.Null, "no enemy health");
		pair.ShooterRoot = shooterGo;
		pair.EnemyRoot = enemyGo;
		return pair;
	}

	/// <summary>
	/// Second phase (call after at least one frame): full faction configuration
	/// like UnitSceneSpawner (team, identity evidence, loadout, roles, pose).
	/// Must run on active objects — configurator touches Awake-initialized state.
	/// </summary>
	private void ConfigureFaceoff(EnemyPair _pair, Vector3 _enemyPos)
	{
		ConfigureLikeSpawner(_pair.ShooterRoot, UnitTeamId.Player,
			BuildStarterBasedLoadout(m_ArmedTemplate));
		ConfigureLikeSpawner(_pair.EnemyRoot, UnitTeamId.Enemy, new UnitSpawnLoadout());

		// Armed units default to the Aiming pose on equip; do NOT call
		// SetReadyWanted(true) here — it downgrades to HighReady, which cannot fire.
		UnitWeaponReadyHandsLayer readyHands =
			_pair.Shooter.Member.GetComponentInChildren<UnitWeaponReadyHandsLayer>();
		Assert.That(readyHands, Is.Not.Null, "no ReadyHands");
		readyHands.ApplyDefaultEquippedPose();
		_pair.Shooter.Selector.SetSelectedTargetForDiagnostics(
			_pair.Enemy.transform, _enemyPos + Vector3.up * 1.2f);
	}

	private static void ConfigureLikeSpawner(GameObject _root, UnitTeamId _team, UnitSpawnLoadout _loadout)
	{
		UnitFactionConfigurator configurator = _root.GetComponentInChildren<UnitFactionConfigurator>();
		Assert.That(configurator, Is.Not.Null, "no UnitFactionConfigurator on unit");
		configurator.Configure(new UnitSpawnConfig(_team, _loadout, false));
		configurator.ApplyConfiguration();
	}

	/// <summary>
	/// Reads the scene template's starter-loadout asset refs (no AssetDatabase,
	/// stays player-safe) to rebuild an equivalent spawn loadout.
	/// </summary>
	private static UnitSpawnLoadout BuildStarterBasedLoadout(GameObject _template)
	{
		CharacterInventoryStarterLoadout starter =
			_template.GetComponentInChildren<CharacterInventoryStarterLoadout>(true);
		Assert.That(starter, Is.Not.Null, "template has no starter loadout");

		System.Type type = starter.GetType();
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
			System.Array.Empty<ItemDefinition>(), ammo, -1, true);
	}

	private static int MagazineAmmo(UnitWeaponRuntime _runtime)
	{
		if (_runtime == null || _runtime.CurrentMagazine == null)
			return -1;
		return _runtime.CurrentMagazine.CurrentAmmoCount;
	}

	private static int EnemyInjuries(RtsUnitMember _enemy)
	{
		if (_enemy == null)
			return -1;
		UnitHealth health = _enemy.GetComponent<UnitHealth>();
		if (health == null)
			health = _enemy.GetComponentInChildren<UnitHealth>();
		if (health == null)
			return -1;
		return health.GetSortedInjuryEntries().Count;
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

	private static IEnumerator WaitUntil(System.Func<bool> _condition, string _what, float _timeout = k_TimeoutSeconds)
	{
		// NOTE: never re-invoke _condition in the assert — firing conditions have
		// side effects (each call shoots). Record the outcome instead.
		bool ok = false;
		float elapsed = 0f;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (!ok)
			{
				yield return new WaitForSeconds(0.25f);
				elapsed += 0.25f;
			}
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}

	private struct Shooter
	{
		public RtsUnitMember Member;
		public UnitWeaponFireController Fire;
		public TargetSelector Selector;
		public UnitWeaponReloadController Reload;
		public UnitWeaponRuntime Runtime;
	}

	private struct EnemyPair
	{
		public Shooter Shooter;
		public RtsUnitMember Enemy;
		public UnitHealth EnemyHealth;
		public GameObject ShooterRoot;
		public GameObject EnemyRoot;
	}
}
