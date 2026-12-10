using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode integration for the engagement pose chain: equip default, close/far targets,
/// distance fire gate, LOS loss and manual observation.
/// </summary>
public sealed class WeaponEngagementPosePlayModeTests
{
	private const string k_ArenaPath = "Assets/Scenes/Tests/TestArena.unity";
	private const float k_TimeoutSeconds = 20f;

	private readonly List<GameObject> m_Spawned = new List<GameObject>(4);
	private GameObject m_ArmedTemplate;
	private GameObject m_UnitTemplate;
	private InputTestFixture m_Input;
	private Keyboard m_Keyboard;

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		m_Spawned.Clear();
		m_Input = new InputTestFixture();
		m_Input.Setup();
		m_Keyboard = InputSystem.AddDevice<Keyboard>();
		SceneManager.LoadScene(k_ArenaPath, LoadSceneMode.Single);
		yield return null;
		yield return null;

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
		m_Input?.TearDown();
		m_Input = null;
	}

	[UnityTest]
	public IEnumerator EquipWithoutTarget_DefaultsToHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(unit.Hands.IsObservationActive, Is.False);
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
	}

	[UnityTest]
	public IEnumerator ManualAimWithoutTarget_StaysHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.Aiming, false);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(unit.Hands.WantedMode, Is.EqualTo(WeaponPoseMode.HipFire));
		Assert.That(unit.Hands.IsObservationActive, Is.False);
	}

	[UnityTest]
	public IEnumerator Peaceful_CloseEngageableTarget_EntersHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 2f));
		yield return null;
		yield return null;

		unit.Hands.TogglePeacefulNotReady();
		yield return null;
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.NotReady));

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(unit.Hands.IsPeacefulNotReady, Is.False);
	}

	[UnityTest]
	public IEnumerator CloseTarget_AllowsHipFireShot()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 2f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;
		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire &&
			      unit.Hands.IsCurrentFirePoseRangeValid,
			"close HipFire range valid");

		int ammoBefore = MagazineAmmo(unit.Runtime);
		PrepareSyntheticShot(unit);
		WeaponShotAttemptResult result = unit.Fire.TryFireSingleShot();

		Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.Success), "close HipFire shot failed");
		Assert.That(MagazineAmmo(unit.Runtime), Is.LessThan(ammoBefore), "ammo was not consumed");
	}

	[UnityTest]
	public IEnumerator FarTarget_AcquiresThenAims()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 25f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;
		yield return null;

		Assert.That(unit.Hands.CurrentEngagementPhase, Is.EqualTo(WeaponEngagementPhase.HipFireAcquire),
			"far target must start with the HipFire acquire phase");
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.False,
			"HipFire fire right must be revoked during far acquire");

		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.Aiming &&
			      unit.Hands.IsCurrentFirePoseRangeValid,
			"far target Aiming");
		Assert.That(unit.Hands.CurrentPoseDecisionReason, Is.EqualTo(WeaponPoseDecisionReason.FarAiming));
	}

	[UnityTest]
	public IEnumerator FarTarget_ReloadLowersToHipFire_AndStopsAimTracking()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 25f));
		UnitPresentationHub hub = UnitPresentationHub.Ensure(unit.Root);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 10f);
		unit.Selector.enabled = false;
		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.Aiming &&
			      unit.Hands.IsCurrentFirePoseRangeValid,
			"far Aiming before reload");

		yield return new WaitForSeconds(0.35f);
		UnitWeaponAiming aiming = unit.Root.GetComponentInChildren<UnitWeaponAiming>(true);
		Assert.That(aiming, Is.Not.Null, "unit has no UnitWeaponAiming");
		float aimPitchBefore = aiming.DesiredAimPitchDegrees;
		Assert.That(Mathf.Abs(aimPitchBefore), Is.GreaterThan(0.5f),
			"test setup needs a non-neutral aim pitch");

		Assert.That(unit.Reload.TryStartReload(), Is.True, "reload did not start");
		yield return WaitUntil(() => unit.Reload.IsReloadBusy, "reload busy");
		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.HipFire,
			"reload lowers Aiming to HipFire",
			2f);

		WeaponShotAttemptResult shot = unit.Fire.TryFireSingleShot();
		Assert.That(shot, Is.Not.EqualTo(WeaponShotAttemptResult.Success),
			"reload allowed a shot");

		yield return new WaitForSeconds(0.5f);
		Assert.That(unit.Reload.IsReloadBusy, Is.True, "reload finished too early for the aim assertion");
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire),
			"pose returned to Aiming before reload finished");
		Assert.That(Mathf.Abs(aiming.DesiredAimPitchDegrees), Is.LessThan(0.5f),
			"aim pitch kept tracking the target during reload");
		Assert.That(Mathf.Abs(aiming.AimTorsoPitch01), Is.LessThan(0.05f),
			"torso aim pitch kept tracking the target during reload");

		int torsoLayer = unit.Animator.GetLayerIndex("AimPitchTorso");
		if (torsoLayer >= 0)
		{
			Assert.That(unit.Animator.GetLayerWeight(torsoLayer), Is.LessThan(0.05f),
				"torso aim layer stayed active during reload");
		}

		yield return WaitUntil(() => !unit.Reload.IsReloadBusy, "reload finish", 20f);
		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"Aiming restored after reload",
			5f);
	}

	[UnityTest]
	public IEnumerator FarTarget_DirectHipFireAttempt_IsDeniedWithoutAmmoLoss()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 25f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;
		yield return null;

		int ammoBefore = MagazineAmmo(unit.Runtime);
		PrepareSyntheticShot(unit);
		WeaponShotAttemptResult result = unit.Fire.TryFireSingleShot();

		Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.NotReady),
			"far HipFire shot must be rejected by the distance gate");
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore), "far HipFire consumed ammo");

		yield return WaitUntil(
			() => unit.Hands.CurrentEngagementPhase == WeaponEngagementPhase.Aiming,
			"acquire completes");
		WeaponShotAttemptResult aimed = unit.Fire.TryFireSingleShot();
		Assert.That(aimed, Is.EqualTo(WeaponShotAttemptResult.Success),
			"Aiming shot after acquire failed: " + aimed);
	}

	[UnityTest]
	public IEnumerator LostLos_ReturnsHipFireAndDeniesFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 25f));
		yield return null;
		yield return null;

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		unit.Selector.enabled = false;
		yield return WaitUntil(
			() => unit.Hands.EffectivePoseState == WeaponPoseState.Aiming,
			"far Aiming");

		unit.Selector.SuppressCurrentTargetForLineOfFire(5f);
		yield return null;

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(unit.Hands.CurrentPoseDecisionReason, Is.EqualTo(WeaponPoseDecisionReason.LostLos));
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.False);
	}

	[UnityTest]
	public IEnumerator ManualHighReady_WithoutTarget_IsPreserved()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;

		unit.Hands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HighReady));
		Assert.That(unit.Hands.CurrentPoseDecisionReason, Is.EqualTo(WeaponPoseDecisionReason.ManualHold));
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.False);
	}

	[UnityTest]
	public IEnumerator Observation_NoTarget_UsesAimingAndDeniesFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.SetObservationWanted(true), Is.True, "observation was rejected");
		yield return null;

		Assert.That(unit.Hands.IsObservationActive, Is.True);
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming));
		Assert.That(unit.Hands.CurrentPoseDecisionReason, Is.EqualTo(WeaponPoseDecisionReason.ManualObservation));
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.False);

		int ammoBefore = MagazineAmmo(unit.Runtime);
		PrepareSyntheticShot(unit);
		WeaponShotAttemptResult result = unit.Fire.TryFireSingleShot();
		Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.NotReady), "observation allowed a shot");
		Assert.That(MagazineAmmo(unit.Runtime), Is.EqualTo(ammoBefore), "observation consumed ammo");
		Assert.That(unit.Fire.TryGetCannotEngageReason(out string reason), Is.True);
		Assert.That(reason, Is.EqualTo("observationOnly"));
	}

	[UnityTest]
	public IEnumerator ObservationHotkey_TogglesSelectedUnit()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		RtsUnitSelectionManager manager = Object.FindAnyObjectByType<RtsUnitSelectionManager>();
		Assert.That(manager, Is.Not.Null, "TestArena needs a selection manager");
		RtsUnitMember member = unit.Root.GetComponentInChildren<RtsUnitMember>();
		Assert.That(member, Is.Not.Null, "armed unit has no RtsUnitMember");
		manager.SetSelection(new List<RtsUnitMember> { member });
		yield return null;

		m_Input.Press(m_Keyboard.oKey);
		yield return null;
		m_Input.Release(m_Keyboard.oKey);
		yield return null;

		Assert.That(unit.Hands.IsObservationActive, Is.True, "O did not enable observation");

		m_Input.Press(m_Keyboard.oKey);
		yield return null;
		m_Input.Release(m_Keyboard.oKey);
		yield return null;

		Assert.That(unit.Hands.IsObservationActive, Is.False, "O did not disable observation");
	}

	[UnityTest]
	public IEnumerator Observation_CloseEngageableTarget_ExitsToHipFire()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 2f));
		yield return null;
		yield return null;

		Assert.That(unit.Hands.SetObservationWanted(true), Is.True);
		yield return null;
		Assert.That(unit.Hands.IsObservationActive, Is.True);

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.IsObservationActive, Is.False);
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.HipFire));
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.True);
	}

	[UnityTest]
	public IEnumerator Observation_FarEngageableTarget_ExitsDirectlyToAiming()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		GameObject enemy = SpawnEnemy(new Vector3(0f, 0f, 25f));
		yield return null;
		yield return null;

		Assert.That(unit.Hands.SetObservationWanted(true), Is.True);
		yield return null;
		Assert.That(unit.Hands.IsObservationActive, Is.True);

		unit.Selector.SetSelectedTargetForDiagnostics(
			enemy.transform,
			enemy.transform.position + Vector3.up * 1.2f);
		yield return null;

		Assert.That(unit.Hands.IsObservationActive, Is.False);
		Assert.That(unit.Hands.EffectivePoseState, Is.EqualTo(WeaponPoseState.Aiming),
			"far target from observation must not pass through HipFire down/up");
		Assert.That(unit.Hands.CurrentEngagementPhase, Is.EqualTo(WeaponEngagementPhase.Aiming));
		Assert.That(unit.Hands.CurrentAcquireRemainingSeconds, Is.EqualTo(0f));
		Assert.That(unit.Hands.IsCurrentFirePoseRangeValid, Is.True);
	}

	[UnityTest]
	public IEnumerator Observation_BlockedByFastMove_ClearsAndDoesNotRestore()
	{
		TestUnit unit = SpawnArmedShooter(Vector3.zero);
		yield return null;
		yield return null;

		Assert.That(unit.Hands.SetObservationWanted(true), Is.True);
		yield return null;
		Assert.That(unit.Hands.IsObservationActive, Is.True);

		unit.Locomotion.IssueNavOrder(
			new Vector3(0f, 0f, 12f),
			UnitNavLocomotionDriver.MoveTier.Sprint);
		yield return WaitUntil(() => !unit.Hands.IsObservationActive, "observation cancelled by sprint");
		unit.Locomotion.HardStop();
		yield return new WaitForSeconds(1f);

		Assert.That(unit.Hands.IsObservationActive, Is.False, "observation restored itself after sprint");
		Assert.That(unit.Hands.EffectivePoseState, Is.Not.EqualTo(WeaponPoseState.Aiming));
	}

	private TestUnit SpawnArmedShooter(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_ArmedTemplate, _position, Quaternion.identity);
		go.name = "EngagementPoseShooter";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));

		return new TestUnit
		{
			Root = go,
			Hands = go.GetComponentInChildren<UnitWeaponReadyHandsLayer>(),
			Fire = go.GetComponentInChildren<UnitWeaponFireController>(),
			Selector = go.GetComponentInChildren<TargetSelector>(),
			Runtime = go.GetComponentInChildren<UnitWeaponRuntime>(),
			Reload = go.GetComponentInChildren<UnitWeaponReloadController>(true),
			Locomotion = go.GetComponentInChildren<UnitNavLocomotionDriver>(),
			Animator = go.GetComponentInChildren<Animator>(),
		};
	}

	private GameObject SpawnEnemy(Vector3 _position)
	{
		GameObject go = Object.Instantiate(m_UnitTemplate, _position, Quaternion.identity);
		go.name = "EngagementPoseEnemy";
		m_Spawned.Add(go);
		go.SetActive(true);
		ConfigureLikeSpawner(go, UnitTeamId.Enemy, new UnitSpawnLoadout());
		return go;
	}

	private static void PrepareSyntheticShot(TestUnit _unit)
	{
		UnitWeaponAimProgressController aimProgress =
			_unit.Root.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (aimProgress != null)
			aimProgress.enabled = false;
		_unit.Runtime.SetAimProgress(1f);
		_unit.Fire.RequireBarrelAlignedToFire = false;
		_unit.Fire.RequireVisibleTarget = false;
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
		bool ok = false;
		float elapsed = 0f;
		while (!ok && elapsed < _timeout)
		{
			ok = _condition();
			if (!ok)
			{
				yield return new WaitForSeconds(0.05f);
				elapsed += 0.05f;
			}
		}

		Assert.That(ok, Is.True, "timeout waiting: " + _what);
	}

	private struct TestUnit
	{
		public GameObject Root;
		public UnitWeaponReadyHandsLayer Hands;
		public UnitWeaponFireController Fire;
		public TargetSelector Selector;
		public UnitWeaponRuntime Runtime;
		public UnitWeaponReloadController Reload;
		public UnitNavLocomotionDriver Locomotion;
		public Animator Animator;
	}
}
