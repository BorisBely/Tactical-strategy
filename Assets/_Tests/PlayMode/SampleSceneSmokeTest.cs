using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Stage 0.3 smoke: loads the canonical SampleScene, runs N frames, fails on
/// any Error/Exception, and writes frame-time/GC metrics to
/// &lt;ProjectRoot&gt;/Logs/Baseline (git-ignored). Rerun after every cleanup.
/// </summary>
public sealed class SampleSceneSmokeTest
{
	private const string k_ScenePath = "Assets/Scenes/SampleScene.unity";
	private const int k_WarmupFrames = 30;
	private const int k_MeasureFrames = 300;

	private readonly List<string> m_Errors = new List<string>(16);
	private readonly List<GameObject> m_TestObjects = new List<GameObject>(2);

	[SetUp]
	public void SetUp()
	{
		Time.timeScale = 1f;
		m_Errors.Clear();
		m_TestObjects.Clear();
		Application.logMessageReceived += OnLog;
	}

	[TearDown]
	public void TearDown()
	{
		Time.timeScale = 1f;
		Application.logMessageReceived -= OnLog;
		for (int i = 0; i < m_TestObjects.Count; i++)
			if (m_TestObjects[i] != null)
				UnityEngine.Object.Destroy(m_TestObjects[i]);
		m_TestObjects.Clear();
	}

	[UnityTest]
	[Category("Long")]
	public IEnumerator SampleScene_Runs300Frames_WithoutErrors()
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;

		Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(k_ScenePath));

		for (int i = 0; i < k_WarmupFrames; i++)
			yield return null;

		var samples = new List<float>(k_MeasureFrames);
		long gcBefore = GC.GetTotalMemory(false);
		for (int i = 0; i < k_MeasureFrames; i++)
		{
			samples.Add(Time.unscaledDeltaTime);
			yield return null;
		}
		long gcAfter = GC.GetTotalMemory(false);

		WriteBaseline(samples, gcBefore, gcAfter);

		Assert.That(m_Errors, Is.Empty,
			"Errors/exceptions during smoke:\n" + string.Join("\n", m_Errors));
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator ManualBoltWeapons_CycleImmediatelyAfterEveryShot(
		[Values("Tune-Bolt762x54R", "Tune-Sniper762")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		yield return new WaitForSeconds(0.5f);

		PrepareDirectShot(rig);
		WeaponShotAttemptResult first = rig.Fire.TryFireSingleShot();
		Assert.That(first, Is.EqualTo(WeaponShotAttemptResult.Success), _displayName + " first shot");
		Assert.That(rig.Runtime.HasRoundInChamber, Is.False, _displayName + " must empty the chamber");
		Assert.That(rig.Reload.IsCyclingBolt, Is.True,
			_displayName + " must start the bolt cycle immediately, without another trigger attempt");

		yield return WaitUntil(() => !rig.Reload.IsReloadBusy, _displayName + " bolt cycle", 10f);
		Assert.That(rig.Runtime.HasRoundInChamber, Is.True, _displayName + " was not chambered by the bolt cycle");

		PrepareDirectShot(rig);
		WeaponShotAttemptResult second = rig.Fire.TryFireSingleShot();
		Assert.That(second, Is.EqualTo(WeaponShotAttemptResult.Success), _displayName + " second shot");
		Assert.That(rig.Reload.IsCyclingBolt, Is.True, _displayName + " second bolt cycle did not start");
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator ManualBoltCycle_Crouch_UsesPresentationCrossFades(
		[Values("Tune-Bolt762x54R", "Tune-Sniper762")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		UnitAnimatorStance stance = rig.Root.GetComponent<UnitAnimatorStance>();
		UnitWeaponReadyHandsLayer readyHands = rig.Root.GetComponent<UnitWeaponReadyHandsLayer>();
		Animator animator = rig.Root.GetComponentInChildren<Animator>();
		Assert.That(stance, Is.Not.Null);
		Assert.That(readyHands, Is.Not.Null);
		Assert.That(animator, Is.Not.Null);
		int layer = animator.GetLayerIndex(UnitWeaponReloadController.AimReloadLayerName);
		Assert.That(layer, Is.GreaterThanOrEqualTo(0));
		stance.RequestCrouch();
		readyHands.SetReadyWanted(true, false);
		yield return WaitUntil(() => stance.CurrentStance == LocomotionStance.Crouch,
			_displayName + " crouch stance", 3f);
		yield return new WaitForSeconds(0.35f);

		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success));
		Assert.That(rig.Reload.IsCyclingBolt, Is.True);
		Time.timeScale = 0f;
		yield return null;
		Time.timeScale = 1f;
		Assert.That(animator.IsInTransition(layer), Is.True,
			_displayName + " crouch bolt snapped into its different starting grip without a crossfade: " +
			$"inTransition={animator.IsInTransition(layer)} current={animator.GetCurrentAnimatorStateInfo(layer).shortNameHash} " +
			$"next={animator.GetNextAnimatorStateInfo(layer).shortNameHash} " +
			$"transition={animator.GetAnimatorTransitionInfo(layer).duration:F3}");

		yield return WaitUntil(() => !rig.Reload.IsReloadBusy,
			_displayName + " crouch bolt completion", 10f);
		Assert.That(rig.Runtime.HasRoundInChamber, Is.True);
		Time.timeScale = 0f;
		yield return null;
		Time.timeScale = 1f;
		Assert.That(animator.IsInTransition(layer), Is.True,
			_displayName + " crouch bolt exited without a presentation crossfade: " +
			$"inTransition={animator.IsInTransition(layer)} current={animator.GetCurrentAnimatorStateInfo(layer).shortNameHash} " +
			$"next={animator.GetNextAnimatorStateInfo(layer).shortNameHash} " +
			$"cycle={rig.Reload.IsCyclingBolt} busy={rig.Reload.IsReloadBusy} " +
			$"readyParam={animator.GetBool(UnitAnimatorWeaponMode.ParamWeaponReady)} " +
			$"effective={readyHands.EffectivePoseState} stance={stance.CurrentStance}");
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator ManualBoltCycle_ReadyVariantChange_DoesNotRestartClip(
		[Values("Tune-Bolt762x54R", "Tune-Sniper762")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		UnitWeaponReadyHandsLayer readyHands = rig.Root.GetComponent<UnitWeaponReadyHandsLayer>();
		Animator animator = rig.Root.GetComponentInChildren<Animator>();
		readyHands.SetReadyWanted(true, false);
		yield return new WaitForSeconds(0.35f);

		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success));
		int layer = animator.GetLayerIndex(UnitWeaponReloadController.AimReloadLayerName);
		yield return new WaitForSeconds(0.25f);
		float before = animator.GetCurrentAnimatorStateInfo(layer).normalizedTime;
		readyHands.SetReadyWanted(false, false);
		yield return null;
		yield return null;

		AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(layer);
		AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(layer);
		int relaxedBoltHash = Animator.StringToHash("Stand_Relaxed_BoltCycle");
		bool foundTarget = false;
		float after = 0f;
		if (current.shortNameHash == relaxedBoltHash)
		{
			foundTarget = true;
			after = current.normalizedTime;
		}
		if (next.shortNameHash == relaxedBoltHash)
		{
			foundTarget = true;
			after = next.normalizedTime;
		}
		Assert.That(rig.Reload.IsCyclingBolt, Is.True);
		Assert.That(foundTarget, Is.True, _displayName +
			$" relaxed bolt target was not entered: current={current.shortNameHash}, next={next.shortNameHash}, " +
			$"readyParam={animator.GetBool(UnitAnimatorWeaponMode.ParamWeaponReady)}, effective={readyHands.EffectivePoseState}, " +
			$"busy={rig.Reload.IsReloadBusy}, inTransition={animator.IsInTransition(layer)}");
		Assert.That(after, Is.GreaterThanOrEqualTo(before - 0.03f),
			_displayName + $" ready variant restarted the bolt clip: before={before:F3}, after={after:F3}");
		yield return WaitUntil(() => !rig.Reload.IsReloadBusy,
			_displayName + " bolt after ready variant", 10f);
		Assert.That(rig.Runtime.HasRoundInChamber, Is.True);
	}

	[UnityTest]
	public IEnumerator ManualBoltCycle_ReadyStateChange_KeepsLeftHandHoldIk(
		[Values("Tune-Bolt762x54R", "Tune-Sniper762")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		yield return new WaitForSeconds(0.5f);

		AnimatorHandIk handIk = rig.Root.GetComponentInChildren<AnimatorHandIk>(true);
		Assert.That(handIk, Is.Not.Null, _displayName + " has no AnimatorHandIk");
		UnitPresentationHub hub = handIk.GetComponent<UnitPresentationHub>() ??
		                          UnitPresentationHub.Ensure(handIk.gameObject);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();
		yield return new WaitForSeconds(0.2f);

		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success),
			_displayName + " shot did not start the bolt cycle");
		Assert.That(rig.Reload.IsCyclingBolt, Is.True, _displayName + " bolt cycle did not start");

		yield return WaitUntil(
			() => handIk.CurrentMode == HandIkMode.BoltHold && handIk.CurrentLeftIkWeight > 0.5f,
			_displayName + " left-hand bolt hold IK", 5f);

		float weightBefore = handIk.CurrentLeftIkWeight;
		handIk.OnWeaponReadyStateChanged();
		yield return null;
		yield return null;

		Assert.That(rig.Reload.IsCyclingBolt, Is.True, _displayName + " bolt cycle ended during the test");
		Assert.That(handIk.CurrentMode, Is.EqualTo(HandIkMode.BoltHold),
			_displayName + " ready-state change dropped the bolt-hold mode");
		Assert.That(handIk.CurrentLeftIkWeight, Is.GreaterThan(weightBefore - 0.05f),
			_displayName + " ready-state change released the left-hand IK during the bolt cycle");
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator SvdAndShotgun_FireRepeatedlyThroughDisciplineAndAim()
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;

		WeaponTestRig svd = PrepareWeaponTestRig("Tune-SVD");
		WeaponTestRig benelli = PrepareWeaponTestRig("Tune-Benelli");
		yield return new WaitForSeconds(0.5f);

		int svdShots = 0;
		int benelliShots = 0;
		svd.Fire.ShotFired += _ => svdShots++;
		benelli.Fire.ShotFired += _ => benelliShots++;
		EnableDisciplineFireChain(svd, "Tune-SVD");
		EnableDisciplineFireChain(benelli, "Tune-Benelli");
		AssertFireSoundConfigured(svd, "Tune-SVD");
		AssertFireSoundConfigured(benelli, "Tune-Benelli");

		float deadline = Time.time + 8f;
		while (Time.time < deadline && (svdShots < 3 || benelliShots < 3))
			yield return null;

		Assert.That(svdShots, Is.GreaterThanOrEqualTo(3),
			BuildFireChainDiagnostics("Tune-SVD", svd, svdShots));
		Assert.That(benelliShots, Is.GreaterThanOrEqualTo(3),
			BuildFireChainDiagnostics("Tune-Benelli", benelli, benelliShots));
	}

	private static void EnableDisciplineFireChain(WeaponTestRig _rig, string _displayName)
	{
		UnitWeaponAimProgressController aim = _rig.Root.GetComponent<UnitWeaponAimProgressController>();
		UnitWeaponFireDisciplineController discipline =
			_rig.Root.GetComponent<UnitWeaponFireDisciplineController>();
		Assert.That(aim, Is.Not.Null, _displayName + " has no aim progress controller");
		Assert.That(discipline, Is.Not.Null, _displayName + " has no fire discipline controller");
		aim.enabled = true;
		discipline.enabled = true;
	}

	private static void AssertFireSoundConfigured(WeaponTestRig _rig, string _displayName)
	{
		WeaponDefinition weapon = _rig.Runtime.CurrentWeaponDefinition;
		Assert.That(weapon, Is.Not.Null, _displayName + " has no weapon definition");
		Assert.That(weapon.FireSoundProfile != null && weapon.FireSoundProfile.HasAnyClips, Is.True,
			_displayName + " has no fire sound clips");
		UnitWeaponFireAudio audio = _rig.Root.GetComponent<UnitWeaponFireAudio>();
		Assert.That(audio, Is.Not.Null, _displayName + " has no UnitWeaponFireAudio");
		Assert.That(audio.enabled, Is.True, _displayName + " fire audio is disabled");
	}

	private static string BuildFireChainDiagnostics(string _displayName, WeaponTestRig _rig, int _shots)
	{
		UnitWeaponRuntime runtime = _rig.Runtime;
		UnitWeaponFireDisciplineController discipline =
			_rig.Root.GetComponent<UnitWeaponFireDisciplineController>();
		return _displayName + " fired " + _shots + " shots in 8s" +
			$"; last={_rig.Fire.LastShotAttemptResult} gate={_rig.Fire.DebugLastAimGateFail}" +
			$"; firing={_rig.Fire.IsFiringCommandActive}" +
			$"; aim={(runtime.TransientState != null ? runtime.TransientState.AimProgress01 : -1f):F2}" +
			$"; plan={discipline.HasActivePlan} planShots={discipline.PlannedSeriesShotCount}" +
			$" firedInSeries={discipline.DebugShotsFiredInSeries} pause={discipline.IsInSeriesPause}" +
			$"; busy={_rig.Reload.IsReloadBusy} reloading={_rig.Reload.IsReloadingWeapon} bolt={_rig.Reload.IsCyclingBolt}" +
			$"; mag={(runtime.CurrentMagazine != null ? runtime.CurrentMagazine.CurrentAmmoCount : -1)}" +
			$" chamber={runtime.HasRoundInChamber}";
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator MagazineAndTubeWeapons_DrainReloadAndFireAgain(
		[Values("Player-01", "Player-02", "Tune-M249", "Tune-PKM", "Tune-SVD", "Tune-Benelli")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		yield return new WaitForSeconds(0.5f);

		// This short test isolates weapon reload from the much longer manual box-loading activity.
		LoadSpareMagazinesForTest(rig.Root);
		int readyRounds = rig.Runtime.CurrentMagazine.CurrentAmmoCount + (rig.Runtime.HasRoundInChamber ? 1 : 0);
		Assert.That(readyRounds, Is.GreaterThan(1), _displayName + " test loadout has no ammo");
		for (int shot = 0; shot < readyRounds; shot++)
		{
			PrepareDirectShot(rig);
			WeaponShotAttemptResult result = rig.Fire.TryFireSingleShot();
			Assert.That(result, Is.EqualTo(WeaponShotAttemptResult.Success),
				_displayName + " shot " + (shot + 1) + "/" + readyRounds);
			if (shot + 1 < readyRounds)
				Assert.That(rig.Reload.IsReloadBusy, Is.False,
					_displayName + " reloaded before the weapon was empty");
		}

		Assert.That(rig.Runtime.HasRoundInChamber, Is.False, _displayName + " chamber must be empty");
		Assert.That(rig.Runtime.HasAmmoInMagazine, Is.False, _displayName + " magazine/tube must be empty");
		Assert.That(rig.Reload.IsReloadBusy, Is.True, _displayName + " automatic reload did not start");
		UnitMagazineLoadingController magazineLoader = rig.Root.GetComponent<UnitMagazineLoadingController>();
		float reloadDeadline = Time.time + 30f;
		while (Time.time < reloadDeadline)
		{
			if (rig.Runtime.HasRoundInChamber && rig.Runtime.HasAmmoInMagazine &&
				!rig.Reload.IsReloadBusy && (magazineLoader == null || !magazineLoader.IsLoadingMagazine))
				break;
			yield return null;
		}
		string reloadState = _displayName +
			$"; chamber={rig.Runtime.HasRoundInChamber}, hasMagazine={rig.Runtime.RuntimeState.HasMagazine}" +
			$", magazineAmmo={rig.Runtime.CurrentMagazine?.CurrentAmmoCount.ToString() ?? "none"}" +
			$", reloading={rig.Reload.IsReloadingWeapon}, cycling={rig.Reload.IsCyclingBolt}" +
			$", belt={rig.Reload.IsLoadingLmgBelt}, magazineLoading={magazineLoader != null && magazineLoader.IsLoadingMagazine}";
		Assert.That(rig.Runtime.HasRoundInChamber, Is.True, "reload did not chamber a round: " + reloadState);
		Assert.That(rig.Runtime.HasAmmoInMagazine, Is.True, "reload left the magazine/tube empty: " + reloadState);
		yield return new WaitForSeconds(0.5f);

		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success),
			_displayName + " did not fire after reload");
	}

	[UnityTest]
	public IEnumerator LmgWithoutSpareBox_LoadsCurrentBoxFromAmmoThenFires(
		[Values("Tune-M249", "Tune-PKM")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		yield return new WaitForSeconds(0.5f);

		CharacterInventory inventory = rig.Root.GetComponent<CharacterInventory>();
		UnitMagazineLoadingController magazineLoader = rig.Root.GetComponent<UnitMagazineLoadingController>();
		Assert.That(inventory, Is.Not.Null);
		Assert.That(magazineLoader, Is.Not.Null, _displayName + " has no magazine loading controller");
		Assert.That(CountLoadedMagazinesInBag(inventory), Is.GreaterThan(0),
			_displayName + " starter kit has no spare loaded box");

		RemoveMagazinesFromBag(inventory);
		Assert.That(CountLoadedMagazinesInBag(inventory), Is.Zero,
			_displayName + " spare box was not removed from the bag");

		MagazineRuntimeState currentMagazine = rig.Runtime.RuntimeState.CurrentMagazine;
		while (currentMagazine.TryConsumeRound(out _))
		{
		}
		rig.Runtime.RuntimeState.ClearChamber();
		Assert.That(currentMagazine.CurrentAmmoCount, Is.Zero, _displayName + " box was not drained");
		Assert.That(rig.Reload.TryStartReload(), Is.True, _displayName + " long reload did not start");
		Assert.That(rig.Reload.IsReloadBusy, Is.True, _displayName + " reload is not busy");

		yield return WaitUntil(() => magazineLoader.IsLoadingMagazine,
			_displayName + " loading of the current box from ammo did not start", 15f);

		int loadingEvents = 0;
		while (magazineLoader.IsLoadingMagazine && loadingEvents < 600)
		{
			magazineLoader.AnimationEvent_LoadOneRoundIntoMagazine();
			loadingEvents++;
			if (loadingEvents % 25 == 0)
				yield return null;
		}

		Assert.That(magazineLoader.IsLoadingMagazine, Is.False,
			_displayName + " manual box loading did not finish");
		Assert.That(loadingEvents, Is.GreaterThan(0), _displayName + " loaded no rounds into the box");

		yield return WaitUntil(
			() => rig.Runtime.HasRoundInChamber && rig.Runtime.HasAmmoInMagazine && !rig.Reload.IsReloadBusy,
			_displayName + " reload after manual box loading", 30f);

		yield return new WaitForSeconds(0.5f);
		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success),
			_displayName + " did not fire after loading the current box from ammo");
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator Weapons_DoNotFireAgainBeforeVisualRecoilRecovers(
		[Values("Player-01", "Player-02", "Tune-M249", "Tune-PKM", "Tune-SVD", "Tune-Benelli")] string _displayName)
	{
		SceneManager.LoadScene(k_ScenePath);
		yield return null;
		yield return null;
		WeaponTestRig rig = PrepareWeaponTestRig(_displayName);
		yield return new WaitForSeconds(0.5f);

		PrepareDirectShot(rig);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success),
			_displayName + " first shot");

		// Isolate the visual-recovery gate from the RPM timer.
		rig.Runtime.SetNextAllowedShotTime(0f);
		rig.Runtime.SetAimProgress(1f);
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.NotAimed),
			_displayName + " fired again while the visual kick was still at full amplitude");

		yield return new WaitForSeconds(0.6f);
		rig.Runtime.SetNextAllowedShotTime(0f);
		rig.Runtime.SetAimProgress(1f);
		Assert.That(rig.Recoil.VisualPunchPitchDegrees, Is.LessThanOrEqualTo(0.35f));
		Assert.That(rig.Fire.TryFireSingleShot(), Is.EqualTo(WeaponShotAttemptResult.Success),
			_displayName + " did not fire after visual recoil recovery");
	}

	private WeaponTestRig PrepareWeaponTestRig(string _displayName)
	{
		UnitRosterDisplayState[] units = UnityEngine.Object.FindObjectsByType<UnitRosterDisplayState>(
			FindObjectsInactive.Exclude, FindObjectsSortMode.None);
		GameObject root = null;
		for (int i = 0; i < units.Length; i++)
		{
			if (!string.Equals(units[i].DisplayName, _displayName, StringComparison.Ordinal))
				continue;
			root = units[i].gameObject;
			break;
		}

		Assert.That(root, Is.Not.Null, "SampleScene unit not found: " + _displayName);
		UnitAIController ai = root.GetComponent<UnitAIController>();
		if (ai != null)
			ai.enabled = false;
		UnitWeaponFireDisciplineController discipline = root.GetComponent<UnitWeaponFireDisciplineController>();
		if (discipline != null)
			discipline.enabled = false;

		var rig = new WeaponTestRig
		{
			Root = root,
			Fire = root.GetComponent<UnitWeaponFireController>(),
			Runtime = root.GetComponent<UnitWeaponRuntime>(),
			Reload = root.GetComponent<UnitWeaponReloadController>(),
			Selector = root.GetComponent<TargetSelector>(),
			Recoil = root.GetComponent<UnitWeaponRecoil>(),
		};
		Assert.That(rig.Fire, Is.Not.Null);
		Assert.That(rig.Runtime, Is.Not.Null);
		Assert.That(rig.Reload, Is.Not.Null);
		Assert.That(rig.Selector, Is.Not.Null);
		Assert.That(rig.Recoil, Is.Not.Null);

		var target = new GameObject("WeaponCycleTestTarget");
		m_TestObjects.Add(target);
		target.transform.position = root.transform.position + root.transform.forward * 3f + Vector3.up * 1.2f;
		rig.Selector.SetSelectedTargetForDiagnostics(target.transform, target.transform.position);
		rig.Selector.SetLineOfFireLayerMaskForDiagnostics(0);
		rig.Selector.enabled = false;
		rig.Fire.RequireReady = false;
		rig.Fire.RequireVisibleTarget = false;
		rig.Fire.RequireBarrelAlignedToFire = false;
		rig.Fire.SetLineOfFireLayerMaskForDiagnostics(0);
		UnitWeaponAimProgressController aimProgress = root.GetComponent<UnitWeaponAimProgressController>();
		if (aimProgress != null)
			aimProgress.enabled = false;
		rig.Recoil.IgnoreCameraDistanceCull = true;
		PrepareDirectShot(rig);
		return rig;
	}

	private static void PrepareDirectShot(WeaponTestRig _rig)
	{
		_rig.Runtime.SetNextAllowedShotTime(0f);
		_rig.Runtime.SetAimProgress(1f);
		_rig.Recoil.ResetVisualKick();
	}

	private static void LoadSpareMagazinesForTest(GameObject _root)
	{
		CharacterInventory inventory = _root.GetComponent<CharacterInventory>();
		Assert.That(inventory, Is.Not.Null);
		for (int magazineIndex = 0; magazineIndex < inventory.BagCount; magazineIndex++)
		{
			InventorySlotRuntimeData magazineItem = inventory.BagItems[magazineIndex];
			MagazineDefinition magazineDefinition = magazineItem.Definition != null
				? magazineItem.Definition.MagazineDefinition
				: null;
			MagazineRuntimeState magazineState = magazineItem.InstanceState != null
				? magazineItem.InstanceState.MagazineState
				: null;
			if (magazineDefinition == null || magazineState == null ||
				magazineState.CurrentAmmoCount >= magazineDefinition.Capacity)
				continue;

			for (int ammoIndex = 0; ammoIndex < inventory.BagCount; ammoIndex++)
			{
				AmmoContainerRuntimeState ammoState = inventory.BagItems[ammoIndex].InstanceState?.AmmoContainerState;
				AmmoDefinition ammoDefinition = ammoState?.AmmoDefinition;
				if (ammoDefinition == null ||
					(magazineDefinition.SupportedCaliber != CaliberType.None &&
						ammoDefinition.Caliber != magazineDefinition.SupportedCaliber))
					continue;

				magazineState.Configure(magazineDefinition, ammoDefinition, magazineDefinition.Capacity);
				break;
			}
		}

		UnitWeaponRuntime runtime = _root.GetComponent<UnitWeaponRuntime>();
		WeaponRuntimeState weaponState = runtime.RuntimeState;
		if (!weaponState.WeaponDefinition.UsesShellByShellReload)
		{
			bool hasLoadedSpare = false;
			for (int i = 0; i < inventory.BagCount; i++)
			{
				InventorySlotRuntimeData candidate = inventory.BagItems[i];
				if (weaponState.CanAcceptMagazineItem(candidate) &&
					candidate.InstanceState.MagazineState.CurrentAmmoCount > 0)
				{
					hasLoadedSpare = true;
					break;
				}
			}

			if (!hasLoadedSpare)
			{
				InventorySlotRuntimeData spare = InventorySlotRuntimeData.FromDefinition(weaponState.InsertedMagazineDefinition);
				MagazineDefinition definition = spare.Definition.MagazineDefinition;
				spare.InstanceState.MagazineState.Configure(definition, weaponState.CurrentAmmoDefinition, definition.Capacity);
				Assert.That(inventory.TryAdd(spare, true), Is.True, "failed to create the test spare magazine");
			}
		}

	}

	private static int CountLoadedMagazinesInBag(CharacterInventory _inventory)
	{
		int count = 0;
		for (int i = 0; i < _inventory.BagCount; i++)
		{
			InventorySlotRuntimeData item = _inventory.BagItems[i];
			MagazineDefinition definition = item.Definition != null ? item.Definition.MagazineDefinition : null;
			MagazineRuntimeState state = item.InstanceState != null ? item.InstanceState.MagazineState : null;
			if (definition != null && state != null && state.CurrentAmmoCount > 0)
				count++;
		}

		return count;
	}

	private static void RemoveMagazinesFromBag(CharacterInventory _inventory)
	{
		for (int i = _inventory.BagCount - 1; i >= 0; i--)
		{
			InventorySlotRuntimeData item = _inventory.BagItems[i];
			if (item.Definition == null || item.Definition.MagazineDefinition == null)
				continue;

			Assert.That(_inventory.TryRemoveBagAt(i, out _), Is.True, "failed to remove the spare magazine");
		}
	}

	private static IEnumerator WaitUntil(Func<bool> _condition, string _what, float _timeoutSeconds)
	{
		float deadline = Time.time + _timeoutSeconds;
		while (Time.time < deadline)
		{
			if (_condition())
				yield break;
			yield return null;
		}

		Assert.Fail("timeout waiting: " + _what);
	}

	private struct WeaponTestRig
	{
		public GameObject Root;
		public UnitWeaponFireController Fire;
		public UnitWeaponRuntime Runtime;
		public UnitWeaponReloadController Reload;
		public TargetSelector Selector;
		public UnitWeaponRecoil Recoil;
	}

	private void OnLog(string _condition, string _stackTrace, LogType _type)
	{
		if (_type == LogType.Error || _type == LogType.Exception)
			m_Errors.Add(_type + ": " + _condition);
	}

	private static void WriteBaseline(List<float> _samples, long _gcBefore, long _gcAfter)
	{
		_samples.Sort();
		float sum = 0f;
		for (int i = 0; i < _samples.Count; i++)
			sum += _samples[i];
		float avg = sum / _samples.Count;
		float p50 = _samples[_samples.Count / 2];
		float p95 = _samples[(int)(_samples.Count * 0.95)];
		float max = _samples[_samples.Count - 1];

		string root;
		try
		{
			root = Directory.GetParent(Application.dataPath)?.FullName ?? Application.persistentDataPath;
		}
		catch
		{
			root = Application.persistentDataPath;
		}

		string dir = Path.Combine(root, "Logs", "Baseline");
		Directory.CreateDirectory(dir);
		string path = Path.Combine(dir, "sampleScene.json");

		var sb = new StringBuilder(512);
		sb.AppendLine("{");
		sb.AppendLine("  \"scene\": \"" + k_ScenePath + "\",");
		sb.AppendLine("  \"date\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
		sb.AppendLine("  \"frames\": " + _samples.Count + ",");
		sb.AppendLine("  \"avgMs\": " + (avg * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"p50Ms\": " + (p50 * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"p95Ms\": " + (p95 * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"maxMs\": " + (max * 1000f).ToString("F2", CultureInfo.InvariantCulture) + ",");
		sb.AppendLine("  \"gcTotalBefore\": " + _gcBefore + ",");
		sb.AppendLine("  \"gcTotalAfter\": " + _gcAfter);
		sb.AppendLine("}");
		File.WriteAllText(path, sb.ToString());
	}
}
