#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// RPG-7 animation regression test: drives the real order (reload-only and aim→fire) and
/// verifies that the Aim layer owns the arms until RocketLauncherOrderFinished, that no
/// higher masked layer (WeaponHold / Magazine_Loading_Hands / AimPitchTorso) takes over,
/// and that the RPG state is not interrupted by the rifle pitch-blend exit.
/// Also verifies the held launcher contract (zero root, functional points under Visual,
/// right IK disabled) and that Muzzle.forward converges on the aim direction.
/// Set RPG_ANIM_CAPTURE=1 to also dump per-frame CSV and screenshots to %TEMP%/RpgAnimDiagnostics.
/// </summary>
[Category("RpgAnimDiagnostics")]
[Category("Long")]
public sealed class RocketLauncherAnimationDiagnosticsPlayModeTests
{
	private const string RpgItemPath = "Assets/GameData/Inventory/RocketLaunchers/Item_Weapon_Rpg7.asset";
	private const string RocketItemPath = "Assets/GameData/Inventory/RocketLaunchers/Item_Ammo_RpgRocket.asset";

	private const string AimLayerName = "Aim_Point_U90-D90";
	private const string WeaponHoldLayerName = "WeaponHold";
	private const string MagazineLayerName = "Magazine_Loading_Hands";
	private const string TorsoLayerName = "AimPitchTorso";
	private const string RpgReloadState = "RocketLauncher_Reload_RPG";
	private const string RpgFireState = "RocketLauncher_Fire_RPG";
	private const string RpgAimState = "RocketLauncher_Aim_RPG";

	private GameObject m_Shooter;
	private GameObject m_Target;
	private GameObject m_CameraGo;
	private Camera m_Camera;
	private RenderTexture m_Rt;
	private string m_OutDir;
	private int m_ShotIndex;

	private static bool CaptureEnabled => Environment.GetEnvironmentVariable("RPG_ANIM_CAPTURE") == "1";

	[UnitySetUp]
	public IEnumerator SetUp()
	{
		Time.timeScale = 1f;
		AudioListener.pause = true;
		AudioListener.volume = 0f;
		m_OutDir = Path.Combine(Path.GetTempPath(), "RpgAnimDiagnostics");
		if (CaptureEnabled)
			Directory.CreateDirectory(m_OutDir);

		yield return AIUnitPlayModeTestKit.LoadArena();

		m_Shooter = AIUnitPlayModeTestKit.SpawnArmed(
			new Vector3(0f, 0f, -12.5f), Quaternion.identity, "RpgDiagShooter");
		m_Target = AIUnitPlayModeTestKit.SpawnEnemy(
			new Vector3(0f, 0f, 12.5f), Quaternion.identity, "RpgDiagTarget");

		DisableAiAndLocomotion(m_Shooter);
		DisableAiAndLocomotion(m_Target);
		ForceNearPresentation(m_Shooter);

		UnitRocketLauncherOrderController orderController =
			m_Shooter.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
		if (orderController != null)
			orderController.DebugHoldBeforeFire = false;
		if (CaptureEnabled)
			SetupCamera();
		NullEngagementDecision(m_Shooter);

		yield return null;
		yield return null;

		UnitBusyState busy = m_Shooter.GetComponentInChildren<UnitBusyState>(true);
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => busy == null || !busy.IsBusy, "shooter idle", 10f);
	}

	[TearDown]
	public void TearDown()
	{
		AudioListener.pause = false;
		AudioListener.volume = 1f;
		if (m_Camera != null)
			m_Camera.targetTexture = null;
		if (m_Rt != null)
		{
			m_Rt.Release();
			UnityEngine.Object.Destroy(m_Rt);
		}

		if (m_CameraGo != null)
			UnityEngine.Object.Destroy(m_CameraGo);

		AIUnitPlayModeTestKit.DestroyAll();
	}

	[UnityTest]
	public IEnumerator ReloadOnly_EmptyRpgWithRocketInBag_LogsRightHandOwnership()
	{
		RunResult result = null;
		yield return RunOrder(
			_loadLauncher: false,
			_tag: "reload",
			_onResult: r => result = r,
			_wantFire: false);

		Debug.Log($"[RPGDIAG][reload] SUMMARY {result.Summary}");
		if (CaptureEnabled)
			File.WriteAllText(Path.Combine(m_OutDir, "reload_summary.txt"), result.Summary);
		Assert.That(result.Started, Is.True, "RPG order did not start");
		Assert.That(result.SawReloadState, Is.True, "RocketLauncher_Reload_RPG never became active");
		Assert.That(result.ReloadTailClean, Is.True,
			"RocketLauncher_Reload_RPG was interrupted before its end (rifle exit blend)");
		Assert.That(result.AimWeightStayedFull, Is.True,
			"Aim layer weight dropped below 1 during the reload");
		Assert.That(result.RpgClipOwned, Is.True,
			"Rifle clips blended into the Aim layer during the RPG reload");
		Assert.That(result.MuzzleRaised, Is.True,
			"RPG muzzle never pointed above horizontal during the reload");
	}

	[UnityTest]
	public IEnumerator Reload_AtVeryFarPresentation_StillPlaysRpgState()
	{
		SetPresentationBand(m_Shooter, PresentationLodBand.VeryFar);

		RunResult result = null;
		yield return RunOrder(
			_loadLauncher: false,
			_tag: "far_reload",
			_onResult: r => result = r,
			_wantFire: false);

		Debug.Log($"[RPGDIAG][far_reload] SUMMARY {result.Summary}");
		Assert.That(result.Started, Is.True, "RPG order did not start");
		Assert.That(result.SawReloadState, Is.True,
			"RocketLauncher_Reload_RPG never became active at VeryFar presentation");
		Assert.That(result.AimWeightStayedFull, Is.True,
			"Aim layer weight dropped below 1 at VeryFar presentation; RPG clip would be invisible");
		Assert.That(result.RpgClipOwned, Is.True,
			"Rifle clips blended into the Aim layer during the far RPG reload");
		Assert.That(result.MuzzleRaised, Is.True,
			"RPG muzzle never pointed above horizontal at VeryFar presentation");
	}

	[UnityTest]
	public IEnumerator TwoReloads_SecondOrderRestartsReloadState()
	{
		RunResult first = null;
		yield return RunOrder(
			_loadLauncher: false,
			_tag: "repeat_first",
			_onResult: r => first = r,
			_wantFire: false);
		Assert.That(first.Started, Is.True, "first RPG reload order did not start");
		Assert.That(first.SawReloadState, Is.True, "first reload state never played");

		ItemDefinition rpgDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RpgItemPath);
		ItemDefinition rocketDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RocketItemPath);
		CharacterInventory inventory = m_Shooter.GetComponentInChildren<CharacterInventory>(true);
		UnitRpg7LauncherHandler rpgHandler = m_Shooter.GetComponentInChildren<UnitRpg7LauncherHandler>(true);
		UnitRocketLauncherOrderController order =
			m_Shooter.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
		Animator animator = m_Shooter.GetComponentInChildren<Animator>(true);
		int aimLayer = animator.GetLayerIndex(AimLayerName);

		int rpgBagIndex = -1;
		for (int i = 0; i < inventory.BagCount; i++)
		{
			InventorySlotRuntimeData slot = inventory.BagItems[i];
			if (!slot.IsEmpty && slot.Definition == rpgDefinition)
			{
				rpgBagIndex = i;
				break;
			}
		}

		Assert.That(rpgBagIndex, Is.GreaterThanOrEqualTo(0), "RPG not found in bag after first reload");
		Assert.That(inventory.TryGetInventorySlot(false, rpgBagIndex, out InventorySlotRuntimeData launcherSlot),
			Is.True);
		rpgHandler.MarkUnloaded(ref launcherSlot);
		inventory.TrySetBagItemAt(rpgBagIndex, launcherSlot);
		Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(rocketDefinition), true),
			Is.True, "could not add second rocket");

		UnitBusyState busy = m_Shooter.GetComponentInChildren<UnitBusyState>(true);
		yield return AIUnitPlayModeTestKit.WaitUntil(() => !order.IsBusy && (busy == null || !busy.IsBusy),
			"idle before second reload", 5f);

		Assert.That(order.TryStartOrder(rpgBagIndex), Is.True, "second RPG reload order did not start");
		float startedAt = Time.realtimeSinceStartup;
		bool sawReload = false;
		bool capturedSecondEarly = false;
		bool capturedSecondMid = false;
		float minNormalizedTime = 2f;
		while (order.IsBusy && Time.realtimeSinceStartup - startedAt < 2f)
		{
			yield return null;
			AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(aimLayer);
			if (!info.IsName(RpgReloadState))
				continue;

			sawReload = true;
			if (CaptureEnabled && !capturedSecondEarly && info.normalizedTime < 0.2f)
			{
				capturedSecondEarly = true;
				CaptureShot("repeat_second_reload_early");
			}

			if (CaptureEnabled && !capturedSecondMid && info.normalizedTime > 0.4f)
			{
				capturedSecondMid = true;
				CaptureShot("repeat_second_reload_mid");
			}
			// Non-looping clip: at the last frame normalizedTime == 1. Mathf.Repeat(1,1) would
			// hide a stuck state, so use the raw normalized time here.
			float normalized = info.normalizedTime;
			if (normalized < minNormalizedTime)
				minNormalizedTime = normalized;
		}

		Assert.That(sawReload, Is.True, "second reload state never became active");
		Assert.That(minNormalizedTime, Is.LessThan(0.5f),
			$"second reload state did not restart (min normalized={minNormalizedTime:F2}); " +
			"the Aim layer stayed on the finished RocketLauncher_Reload_RPG");
	}

	[UnityTest]
	public IEnumerator AimAndFire_LoadedRpg_LogsRightHandOwnership()
	{
		RunResult result = null;
		yield return RunOrder(
			_loadLauncher: true,
			_tag: "fire",
			_onResult: r => result = r,
			_wantFire: true);

		Debug.Log($"[RPGDIAG][fire] SUMMARY {result.Summary}");
		if (CaptureEnabled)
			File.WriteAllText(Path.Combine(m_OutDir, "fire_summary.txt"), result.Summary);
		Assert.That(result.Started, Is.True, "RPG order did not start");
		Assert.That(result.SawAimState, Is.True, "RocketLauncher_Aim_RPG never became active");
		Assert.That(result.FireTailClean, Is.True,
			"RocketLauncher_Fire_RPG was interrupted before its end (rifle exit blend)");
		Assert.That(result.AimWeightStayedFull, Is.True,
			"Aim layer weight dropped below 1 during aim/fire");
		Assert.That(result.RpgClipOwned, Is.True,
			"Rifle clips blended into the Aim layer during the RPG aim/fire");
		Assert.That(result.MuzzleRaised, Is.True,
			"RPG muzzle never pointed above horizontal during aim/fire");
	}

	[UnityTest]
	public IEnumerator Aim_MuzzleForwardTracksTargetDirection()
	{
		CharacterInventory inventory = m_Shooter.GetComponentInChildren<CharacterInventory>(true);
		UnitRpg7LauncherHandler rpgHandler = m_Shooter.GetComponentInChildren<UnitRpg7LauncherHandler>(true);
		UnitRocketLauncherOrderController order =
			m_Shooter.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
		TargetSelector selector = m_Shooter.GetComponentInChildren<TargetSelector>(true);
		Animator animator = m_Shooter.GetComponentInChildren<Animator>(true);
		UnitWeaponFireController fire = m_Shooter.GetComponentInChildren<UnitWeaponFireController>(true);
		UnitWeaponAimProgressController earlyAim =
			m_Shooter.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		Assert.That(inventory, Is.Not.Null, "no inventory");
		Assert.That(rpgHandler, Is.Not.Null, "no RPG handler");
		Assert.That(order, Is.Not.Null, "no rocket order controller");
		Assert.That(selector, Is.Not.Null, "no target selector");
		Assert.That(animator, Is.Not.Null, "no animator");

		ItemDefinition rpgDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RpgItemPath);
		Assert.That(rpgDefinition, Is.Not.Null, "missing RPG item asset");
		Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(rpgDefinition), true), Is.True,
			"could not add RPG to bag");
		int rpgBagIndex = inventory.BagCount - 1;
		Assert.That(inventory.TryGetInventorySlot(false, rpgBagIndex, out InventorySlotRuntimeData slot), Is.True);
		rpgHandler.MarkLoaded(ref slot);
		inventory.TrySetBagItemAt(rpgBagIndex, slot);

		Vector3 aimPoint = m_Target.transform.position + Vector3.up * 1.2f;
		selector.SetSelectedTargetForDiagnostics(m_Target.transform, aimPoint);
		if (fire != null)
			fire.RequireBarrelAlignedToFire = false;
		if (earlyAim != null)
			earlyAim.enabled = false;
		order.DebugHoldBeforeFire = true;

		Assert.That(order.TryStartOrder(rpgBagIndex), Is.True, "RPG aim order did not start");
		yield return AIUnitPlayModeTestKit.WaitUntil(
			() => order.CurrentPhase == RocketLauncherOrderPhase.Aiming && order.HandLauncherRoot != null,
			"rpg aiming with spawned launcher", 5f);

		Transform launcherRoot = order.HandLauncherRoot;
		Assert.That(launcherRoot.localPosition.magnitude, Is.LessThan(1e-4f),
			"launcher prefab root must keep zero local position");
		Assert.That(Quaternion.Angle(launcherRoot.localRotation, Quaternion.identity), Is.LessThan(0.01f),
			"launcher prefab root must keep identity local rotation");

		Transform visual = FindDescendant(launcherRoot, "Visual");
		Assert.That(visual, Is.Not.Null, "launcher prefab has no Visual root");
		Transform muzzle = FindDescendant(visual, "Muzzle");
		Transform backblast = FindDescendant(visual, "Backblast");
		Transform gripRig = FindDescendant(visual, "GripRig");
		Transform leftHandIk = FindDescendant(gripRig, "LeftHandIK");
		Assert.That(muzzle, Is.Not.Null, "Muzzle must be under Visual");
		Assert.That(backblast, Is.Not.Null, "Backblast must be under Visual");
		Assert.That(gripRig, Is.Not.Null, "GripRig must be under Visual");
		Assert.That(leftHandIk, Is.Not.Null, "GripRig/LeftHandIK missing");
		Assert.That(leftHandIk.localPosition.sqrMagnitude, Is.GreaterThan(1e-6f),
			"tuned GripRig/LeftHandIK local position was zeroed");

		UnitWeaponAiming aiming = m_Shooter.GetComponentInChildren<UnitWeaponAiming>(true);
		Transform rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);
		float started = Time.realtimeSinceStartup;
		float minAngle = 180f;
		float angleSum = 0f;
		int samples = 0;
		bool logged = false;
		while (Time.realtimeSinceStartup - started < 2f)
		{
			yield return null;
			if (order.CurrentPhase != RocketLauncherOrderPhase.Aiming || muzzle == null)
				continue;

			Vector3 toAim = aimPoint - muzzle.position;
			if (toAim.sqrMagnitude < 1e-6f)
				continue;

			float angle = Vector3.Angle(muzzle.forward, toAim);
			if (angle < minAngle)
				minAngle = angle;
			angleSum += angle;
			samples++;

			if (!logged && Time.realtimeSinceStartup - started > 1f)
			{
				logged = true;
				CaptureShot("aim_angle");
				Debug.Log(
					$"[RPGDIAG][aim-angle] bodyFwd={m_Shooter.transform.forward} " +
					$"launcherFwd={launcherRoot.forward} visualFwd={visual.forward} " +
					$"muzzleFwd={muzzle.forward} toAim={toAim.normalized} " +
					$"muzzle={muzzle.position} aim={aimPoint} " +
					$"rightHandFwd={(rightHandBone != null ? rightHandBone.forward.ToString() : "n/a")} " +
					$"desiredPitch={(aiming != null ? aiming.DesiredAimPitchDegrees : float.NaN):F1} " +
					$"aimPitch={(aiming != null ? aiming.WeaponAimPitchDegrees : float.NaN):F1} " +
					$"torsoPitch={(aiming != null ? aiming.AimTorsoPitch01 : float.NaN):F2} " +
					$"layerW={(aiming != null ? aiming.AimTorsoLayerWeight : float.NaN):F2}");
			}
		}

		float avgAngle = samples > 0 ? angleSum / samples : 180f;
		float rightPosWeight = animator.GetIKPositionWeight(AvatarIKGoal.RightHand);
		float rightRotWeight = animator.GetIKRotationWeight(AvatarIKGoal.RightHand);
		Debug.Log($"[RPGDIAG][aim-angle] samples={samples} min={minAngle:F1} avg={avgAngle:F1} " +
		          $"rightIk=({rightPosWeight:F3},{rightRotWeight:F3})");

		order.DebugHoldBeforeFire = false;
		yield return AIUnitPlayModeTestKit.WaitUntil(() => !order.IsBusy, "rpg aim order finished", 5f);

		Assert.That(rightPosWeight, Is.LessThan(0.001f),
			"right-hand IK position must stay disabled for a hand-held launcher");
		Assert.That(rightRotWeight, Is.LessThan(0.001f),
			"right-hand IK rotation must stay disabled for a hand-held launcher");
		Assert.That(avgAngle, Is.LessThan(15f),
			$"Muzzle.forward missed the aim direction (avg {avgAngle:F1}°, min {minAngle:F1}°)");
		Assert.That(minAngle, Is.LessThan(15f),
			$"Muzzle.forward missed the aim direction (min {minAngle:F1}°, avg {avgAngle:F1}°)");
	}

	[UnityTest]
	public IEnumerator BackHolster_RpgUsesRootVisualPoseAndSyncsLoadedRocket()
	{
		CharacterInventory inventory = m_Shooter.GetComponentInChildren<CharacterInventory>(true);
		UnitRpg7LauncherHandler rpgHandler = m_Shooter.GetComponentInChildren<UnitRpg7LauncherHandler>(true);
		UnitBackWeaponHolsterVisuals holster =
			m_Shooter.GetComponentInChildren<UnitBackWeaponHolsterVisuals>(true);
		Assert.That(inventory, Is.Not.Null, "no inventory");
		Assert.That(rpgHandler, Is.Not.Null, "no RPG handler");
		Assert.That(holster, Is.Not.Null, "no back weapon holster visuals");

		ItemDefinition rpgDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RpgItemPath);
		Assert.That(rpgDefinition, Is.Not.Null, "missing RPG item asset");
		Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(rpgDefinition), true), Is.True,
			"could not add RPG to bag");
		int bagIndex = inventory.BagCount - 1;
		Assert.That(inventory.TryGetInventorySlot(false, bagIndex, out InventorySlotRuntimeData slot), Is.True);
		rpgHandler.MarkUnloaded(ref slot);
		inventory.TrySetBagItemAt(bagIndex, slot);

		holster.Refresh();
		yield return null;

		Transform leftCell = FindDescendant(m_Shooter.transform, UnitBackWeaponHolsterVisuals.LeftCellName);
		Assert.That(leftCell, Is.Not.Null, "no left back holster cell");
		GameObject backInstance = GetHolsterCellInstance(leftCell);
		Assert.That(backInstance, Is.Not.Null, "RPG was not spawned in the left back cell");

		Transform visual = FindDescendant(backInstance.transform, "Visual");
		Transform muzzle = FindDescendant(backInstance.transform, "Muzzle");
		Transform backblast = FindDescendant(backInstance.transform, "Backblast");
		Transform socket = FindDescendant(backInstance.transform, "RocketSocket");
		Assert.That(visual, Is.Not.Null, "back RPG has no Visual child");
		Assert.That(muzzle, Is.Not.Null, "back RPG has no Muzzle");
		Assert.That(backblast, Is.Not.Null, "back RPG has no Backblast");
		Assert.That(socket, Is.Not.Null, "back RPG has no RocketSocket");

		Assert.That(visual.localPosition.magnitude, Is.LessThan(1e-5f),
			"back holster must reset Visual.localPosition");
		Assert.That(Quaternion.Angle(visual.localRotation, Quaternion.identity), Is.LessThan(0.01f),
			"back holster must reset Visual.localRotation");
		Assert.That(Vector3.Distance(visual.localScale, Vector3.one), Is.LessThan(1e-4f),
			"back holster must reset Visual.localScale");
		Assert.That(socket.gameObject.activeSelf, Is.False,
			"unloaded RPG must hide its rocket in the back slot");

		float barrelAngle = Vector3.Angle(muzzle.position - backblast.position, leftCell.forward);
		Debug.Log($"[RPGDIAG][back-holster] barrelAngle={barrelAngle:F2}° cellFwd={leftCell.forward}");
		Assert.That(barrelAngle, Is.LessThan(5f),
			$"back RPG barrel is {barrelAngle:F1}° off the holster cell axis");

		Assert.That(inventory.TryGetInventorySlot(false, bagIndex, out slot), Is.True);
		rpgHandler.MarkLoaded(ref slot);
		inventory.TrySetBagItemAt(bagIndex, slot);
		holster.Refresh();
		yield return null;

		backInstance = GetHolsterCellInstance(leftCell);
		Assert.That(backInstance, Is.Not.Null, "RPG disappeared from the back cell after loading");
		socket = FindDescendant(backInstance.transform, "RocketSocket");
		Assert.That(socket, Is.Not.Null);
		Assert.That(socket.gameObject.activeSelf, Is.True,
			"loaded RPG must show its rocket in the back slot");

		Assert.That(inventory.TryGetInventorySlot(false, bagIndex, out slot), Is.True);
		rpgHandler.MarkUnloaded(ref slot);
		inventory.TrySetBagItemAt(bagIndex, slot);
		holster.Refresh();
		yield return null;

		backInstance = GetHolsterCellInstance(leftCell);
		Assert.That(backInstance, Is.Not.Null, "RPG disappeared from the back cell after unloading");
		socket = FindDescendant(backInstance.transform, "RocketSocket");
		Assert.That(socket, Is.Not.Null);
		Assert.That(socket.gameObject.activeSelf, Is.False,
			"unloaded RPG must hide its rocket in the back slot again");
	}

	private static GameObject GetHolsterCellInstance(Transform _cell)
	{
		if (_cell == null || _cell.childCount == 0)
			return null;

		for (int i = 0; i < _cell.childCount; i++)
		{
			GameObject child = _cell.GetChild(i).gameObject;
			if (FindDescendant(child.transform, "Muzzle") != null)
				return child;
		}

		return null;
	}

	private static Transform FindDescendant(Transform _root, string _name)
	{
		if (_root == null)
			return null;
		if (_root.name == _name)
			return _root;

		for (int i = 0; i < _root.childCount; i++)
		{
			Transform match = FindDescendant(_root.GetChild(i), _name);
			if (match != null)
				return match;
		}

		return null;
	}

	private sealed class RunResult
	{
		public bool Started;
		public bool SawReloadState;
		public bool SawAimState;
		public bool SawFireState;
		public bool ReloadTailClean;
		public bool FireTailClean;
		public bool AimWeightStayedFull;
		public bool RpgClipOwned;
		public bool MuzzleRaised;
		public string Summary = string.Empty;
	}

	private IEnumerator RunOrder(
		bool _loadLauncher,
		string _tag,
		Action<RunResult> _onResult,
		bool _wantFire)
	{
		var result = new RunResult();
		_onResult(result);

		CharacterInventory inventory = m_Shooter.GetComponentInChildren<CharacterInventory>(true);
		UnitRpg7LauncherHandler rpgHandler = m_Shooter.GetComponentInChildren<UnitRpg7LauncherHandler>(true);
		UnitRocketLauncherOrderController order =
			m_Shooter.GetComponentInChildren<UnitRocketLauncherOrderController>(true);
		UnitEquippedWeaponPose equippedPose = m_Shooter.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitEquipment equipment = m_Shooter.GetComponentInChildren<UnitEquipment>(true);
		AnimatorHandIk handIk = m_Shooter.GetComponentInChildren<AnimatorHandIk>(true);
		Animator animator = m_Shooter.GetComponentInChildren<Animator>(true);
		Assert.That(inventory, Is.Not.Null, "no inventory");
		Assert.That(rpgHandler, Is.Not.Null, "no RPG handler");
		Assert.That(order, Is.Not.Null, "no rocket order controller");
		Assert.That(animator, Is.Not.Null, "no animator");

		ItemDefinition rpgDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RpgItemPath);
		ItemDefinition rocketDefinition = AssetDatabase.LoadAssetAtPath<ItemDefinition>(RocketItemPath);
		Assert.That(rpgDefinition, Is.Not.Null, "missing RPG item asset");
		Assert.That(rocketDefinition, Is.Not.Null, "missing rocket item asset");


		Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(rpgDefinition), true), Is.True,
			"could not add RPG to bag");
		int rpgBagIndex = inventory.BagCount - 1;

		if (_loadLauncher)
		{
			Assert.That(inventory.TryGetInventorySlot(false, rpgBagIndex, out InventorySlotRuntimeData slot), Is.True);
			rpgHandler.MarkLoaded(ref slot);
			inventory.TrySetBagItemAt(rpgBagIndex, slot);
		}

		Assert.That(inventory.TryAdd(InventorySlotRuntimeData.FromDefinition(rocketDefinition), true), Is.True,
			"could not add rocket to bag");


		Transform targetRoot = m_Target.transform;
		Vector3 elevatedAimPoint = m_Target.transform.position + Vector3.up * 25f;
		TargetSelector selector = m_Shooter.GetComponentInChildren<TargetSelector>(true);
		if (selector != null)
			selector.SetSelectedTargetForDiagnostics(targetRoot, elevatedAimPoint);

		UnitWeaponFireController fire = m_Shooter.GetComponentInChildren<UnitWeaponFireController>(true);
		if (fire != null)
			fire.RequireBarrelAlignedToFire = false;

		UnitWeaponAimProgressController earlyAim =
			m_Shooter.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (earlyAim != null)
			earlyAim.enabled = false;

		CaptureShot(_tag + "_00_before");


		bool started = order.TryStartOrder(rpgBagIndex);
		result.Started = started;

		if (!started)
		{
			UnitBusyState busy = m_Shooter.GetComponentInChildren<UnitBusyState>(true);
			Debug.LogError($"[RPGDIAG][{_tag}] TryStartOrder FAILED busy={busy?.Reasons}");
			yield break;
		}

		int aimLayer = animator.GetLayerIndex(AimLayerName);
		int holdLayer = animator.GetLayerIndex(WeaponHoldLayerName);
		int magLayer = animator.GetLayerIndex(MagazineLayerName);
		int torsoLayer = animator.GetLayerIndex(TorsoLayerName);
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "no Aim layer");
		Assert.That(holdLayer, Is.GreaterThanOrEqualTo(0), "no WeaponHold layer");
		Transform rightHandBone = animator.GetBoneTransform(HumanBodyBones.RightHand);

		var csv = new StringBuilder();
		csv.AppendLine("t,frame,phase,aimState,aimNorm,aimTransition,aimW,holdW,holdState,magW,torsoW,rightIk,leftIk,mainWeapon,launcher,shouldDrivePose,rpgClipW,rifleClipW,rightHandY,muzzleElevDeg,aimClips");

		float startTime = Time.realtimeSinceStartup;
		int frame = 0;
		float holdOverlapSeconds = 0f;
		float holdOverlapMax = 0f;
		int magOverlapFrames = 0;
		int rifleStateFrames = 0;
		int samples = 0;
		float aimWeightMin = 2f;
		float orderAimWeightMin = 2f;
		float aimWeightMax = -1f;
		float holdWeightMax = 0f;
		float rpgClipWeightMin = 2f;
		float rifleClipWeightMax = 0f;
		float muzzleElevationMin = float.PositiveInfinity;
		float muzzleElevationMax = float.NegativeInfinity;
		bool rpgClipOwned = true;
		bool capturedEntry = false;
		bool capturedReloadMid = false;
		bool capturedReloadInsert = false;
		bool capturedReloadTail = false;
		bool capturedReloadEnd = false;
		bool capturedAim = false;
		bool capturedFireActive = false;
		bool capturedFireMid = false;
		bool capturedFireTail = false;
		bool capturedFireEnd = false;
		var stateLog = new StringBuilder();

		string lastAimState = null;
		string lastHoldState = null;

		while (order.IsBusy && Time.realtimeSinceStartup - startTime < 25f)
		{
			yield return null;
			frame++;
			samples++;

			if (CaptureEnabled && frame % 60 == 0)
				Debug.Log($"[RPGDIAG][{_tag}] t={Time.realtimeSinceStartup - startTime:F1}s frame={frame} phase={order.CurrentPhase} aimW={animator.GetLayerWeight(aimLayer):F2} holdW={animator.GetLayerWeight(holdLayer):F2}");

			AnimatorStateInfo aimInfo = animator.GetCurrentAnimatorStateInfo(aimLayer);
			AnimatorStateInfo holdInfo = animator.GetCurrentAnimatorStateInfo(holdLayer);
			float aimNorm = Mathf.Repeat(aimInfo.normalizedTime, 1f);
			string aimState = ExtractStateName(animator, aimLayer, aimInfo);
			string holdState = ExtractStateName(animator, holdLayer, holdInfo);

			float aimWeight = animator.GetLayerWeight(aimLayer);
			float holdWeight = animator.GetLayerWeight(holdLayer);
			float magWeight = magLayer >= 0 ? animator.GetLayerWeight(magLayer) : -1f;
			float torsoWeight = torsoLayer >= 0 ? animator.GetLayerWeight(torsoLayer) : -1f;
			bool inTransition = animator.IsInTransition(aimLayer);
			bool mainWeapon = equipment != null && equipment.IsMainWeaponVisualActive;
			bool launcher = order.HandLauncherRoot != null;
			bool drivePose = order.ShouldDriveWeaponPose;

			bool isRpgState = aimInfo.IsName(RpgReloadState) || aimInfo.IsName(RpgFireState) || aimInfo.IsName(RpgAimState);
			AnimatorClipInfo[] aimClips = animator.GetCurrentAnimatorClipInfo(aimLayer);
			float rpgClipWeight = 0f;
			float rifleClipWeight = 0f;
			var clipList = new StringBuilder();
			for (int c = 0; c < aimClips.Length; c++)
			{
				AnimationClip clip = aimClips[c].clip;
				if (clip == null)
					continue;

				if (clipList.Length > 0)
					clipList.Append(' ');
				clipList.Append(clip.name).Append(':').Append(aimClips[c].weight.ToString("F2", CultureInfo.InvariantCulture));

				if (clip.name.IndexOf("RPG", StringComparison.OrdinalIgnoreCase) >= 0)
					rpgClipWeight += aimClips[c].weight;
				else
					rifleClipWeight += aimClips[c].weight;
			}

			float muzzleElevation = float.NaN;
			if (order.TryGetAimPitchOrigin(out _, out Vector3 aimForward) && aimForward.sqrMagnitude > 1e-6f)
			{
				Vector3 normalizedForward = aimForward.normalized;
				muzzleElevation = Mathf.Asin(Mathf.Clamp(normalizedForward.y, -1f, 1f)) * Mathf.Rad2Deg;
			}

			float rightHandY = rightHandBone != null
				? rightHandBone.position.y - m_Shooter.transform.position.y
				: float.NaN;

			if (aimWeight < aimWeightMin) aimWeightMin = aimWeight;
			if (aimWeight > aimWeightMax) aimWeightMax = aimWeight;
			if (order.IsBusy && launcher && aimWeight < orderAimWeightMin) orderAimWeightMin = aimWeight;
			if (holdWeight > holdWeightMax) holdWeightMax = holdWeight;
			if (order.IsBusy && launcher)
			{
				if (rifleClipWeight > rifleClipWeightMax) rifleClipWeightMax = rifleClipWeight;
				if (!float.IsNaN(muzzleElevation))
				{
					if (muzzleElevation < muzzleElevationMin) muzzleElevationMin = muzzleElevation;
					if (muzzleElevation > muzzleElevationMax) muzzleElevationMax = muzzleElevation;
				}

				if (!inTransition && isRpgState && aimNorm > 0.15f)
				{
					if (rpgClipWeight < rpgClipWeightMin) rpgClipWeightMin = rpgClipWeight;
					if (rpgClipWeight < 0.99f) rpgClipOwned = false;
				}
			}
			if (holdWeight > 0.01f && order.IsBusy && launcher)
			{
				holdOverlapSeconds += Time.unscaledDeltaTime;
				if (holdWeight > holdOverlapMax) holdOverlapMax = holdWeight;
			}

			if (magWeight > 0.01f) magOverlapFrames++;

			if (!isRpgState && launcher && order.IsBusy)
				rifleStateFrames++;

			// Entry blend from the rifle pose (first frames after the order starts).
			if (!capturedEntry && launcher && Time.realtimeSinceStartup - startTime < 0.1f)
			{
				capturedEntry = true;
				CaptureShot(_tag + "_05_entry_blend");
			}

			// A clean RPG tail: the state reaches its last 10% without an exit transition.
			if (aimInfo.IsName(RpgReloadState) && aimNorm > 0.9f && !inTransition)
				result.ReloadTailClean = true;
			if (aimInfo.IsName(RpgFireState) && aimNorm > 0.9f && !inTransition)
				result.FireTailClean = true;

			if (aimState != lastAimState)
			{
				stateLog.AppendLine($"[{Time.realtimeSinceStartup - startTime:F3}s] AIM state {lastAimState ?? "<none>"} -> {aimState} norm={aimNorm:F3} w={aimWeight:F3} trans={inTransition}");
				lastAimState = aimState;
			}

			if (holdState != lastHoldState)
			{
				stateLog.AppendLine($"[{Time.realtimeSinceStartup - startTime:F3}s] HOLD state {lastHoldState ?? "<none>"} -> {holdState} w={holdWeight:F3}");
				lastHoldState = holdState;
			}

			csv.AppendLine(string.Join(",",
				(Time.realtimeSinceStartup - startTime).ToString("F3", CultureInfo.InvariantCulture),
				frame.ToString(),
				order.CurrentPhase.ToString(),
				aimState ?? "?",
				aimNorm.ToString("F3", CultureInfo.InvariantCulture),
				inTransition ? "1" : "0",
				aimWeight.ToString("F3", CultureInfo.InvariantCulture),
				holdWeight.ToString("F3", CultureInfo.InvariantCulture),
				holdState ?? "?",
				magWeight.ToString("F3", CultureInfo.InvariantCulture),
				torsoWeight.ToString("F3", CultureInfo.InvariantCulture),
				handIk != null ? handIk.CurrentRightIkWeight.ToString("F3", CultureInfo.InvariantCulture) : "?",
				handIk != null ? handIk.CurrentLeftIkWeight.ToString("F3", CultureInfo.InvariantCulture) : "?",
				mainWeapon ? "1" : "0",
				launcher ? "1" : "0",
				drivePose ? "1" : "0",
				rpgClipWeight.ToString("F3", CultureInfo.InvariantCulture),
				rifleClipWeight.ToString("F3", CultureInfo.InvariantCulture),
				float.IsNaN(rightHandY) ? "nan" : rightHandY.ToString("F3", CultureInfo.InvariantCulture),
				float.IsNaN(muzzleElevation) ? "nan" : muzzleElevation.ToString("F1", CultureInfo.InvariantCulture),
				clipList.ToString()));

			if (aimInfo.IsName(RpgReloadState))
			{
				result.SawReloadState = true;
				if (aimNorm > 0.2f && aimNorm < 0.35f && !capturedReloadMid)
				{
					capturedReloadMid = true;
					CaptureShot(_tag + "_20_reload_mid");
				}

				if (aimNorm > 0.6f && aimNorm < 0.75f && !capturedReloadInsert)
				{
					capturedReloadInsert = true;
					CaptureShot(_tag + "_30_reload_insert");
				}

				if (aimNorm > 0.84f && aimNorm < 0.9f && !capturedReloadTail)
				{
					capturedReloadTail = true;
					CaptureShot(_tag + "_40_reload_tail_88");
				}

				if (aimNorm > 0.94f && !capturedReloadEnd)
				{
					capturedReloadEnd = true;
					CaptureShot(_tag + "_50_reload_end");
				}
			}

			if (aimInfo.IsName(RpgAimState))
			{
				result.SawAimState = true;
				if (aimNorm > 0.3f && !capturedAim)
				{
					capturedAim = true;
					CaptureShot(_tag + "_15_aim");
				}
			}

			if (aimInfo.IsName(RpgFireState))
			{
				result.SawFireState = true;
				if (!inTransition && aimNorm > 0.3f && !capturedFireActive)
				{
					capturedFireActive = true;
					CaptureShot(_tag + "_60_fire_active");
				}

				if (aimNorm > 0.45f && aimNorm < 0.65f && !capturedFireMid)
				{
					capturedFireMid = true;
					CaptureShot(_tag + "_65_fire_mid");
				}

				if (aimNorm > 0.82f && !capturedFireTail)
				{
					capturedFireTail = true;
					CaptureShot(_tag + "_70_fire_tail");
				}

				if (aimNorm > 0.92f && !capturedFireEnd)
				{
					capturedFireEnd = true;
					CaptureShot(_tag + "_80_fire_end");
				}
			}

			if (!_wantFire && frame > 2 && order.CurrentPhase == RocketLauncherOrderPhase.None)
				break;
		}

		float orderSeconds = Time.realtimeSinceStartup - startTime;
		CaptureShot(_tag + "_90_after");

		if (CaptureEnabled)
		{
			File.WriteAllText(Path.Combine(m_OutDir, _tag + "_samples.csv"), csv.ToString());
			File.WriteAllText(Path.Combine(m_OutDir, _tag + "_states.txt"), stateLog.ToString());
		}

		result.AimWeightStayedFull = orderAimWeightMin >= 0.99f;
		result.RpgClipOwned = rpgClipOwned;
		result.MuzzleRaised = !float.IsPositiveInfinity(muzzleElevationMax) && muzzleElevationMax > 0f;
		string muzzleRange = float.IsPositiveInfinity(muzzleElevationMin)
			? "n/a"
			: $"{muzzleElevationMin:F1}..{muzzleElevationMax:F1}";
		result.Summary =
			$"started={result.Started} orderSeconds={orderSeconds:F2} samples={samples} " +
			$"sawAim={result.SawAimState} sawFire={result.SawFireState} sawReload={result.SawReloadState} " +
			$"reloadTailClean={result.ReloadTailClean} fireTailClean={result.FireTailClean} " +
			$"orderAimWeightMin={orderAimWeightMin:F2} aimWeight=[{aimWeightMin:F2}..{aimWeightMax:F2}] " +
			$"rpgClipOwned={rpgClipOwned} rpgClipWeightMin={rpgClipWeightMin:F2} rifleClipMax={rifleClipWeightMax:F2} " +
			$"muzzleElev=[{muzzleRange}] muzzleRaised={result.MuzzleRaised} weaponHoldMax={holdWeightMax:F3} " +
			$"weaponHoldOverlap={holdOverlapSeconds:F2}s(max={holdOverlapMax:F3}) " +
			$"magOverlapFrames={magOverlapFrames} nonRpgAimStateFrames={rifleStateFrames} " +
			$"outDir={m_OutDir}";
	}

	private void CaptureShot(string _label)
	{
		if (m_Camera == null || m_Rt == null)
			return;
		if (!CaptureEnabled)
			return;

		Transform body = m_Shooter != null ? m_Shooter.transform : null;
		Vector3 origin = body != null ? body.position : Vector3.zero;
		m_Camera.transform.position = origin + new Vector3(2.35f, 1.45f, 1.75f);
		m_Camera.transform.LookAt(origin + Vector3.up * 1.25f);

		RenderTexture previous = RenderTexture.active;
		m_Camera.Render();
		RenderTexture.active = m_Rt;
		var tex = new Texture2D(m_Rt.width, m_Rt.height, TextureFormat.RGB24, false);
		tex.ReadPixels(new Rect(0f, 0f, m_Rt.width, m_Rt.height), 0, 0);
		tex.Apply();
		RenderTexture.active = previous;

		string name = $"{m_ShotIndex:00}_{_label}.png";
		File.WriteAllBytes(Path.Combine(m_OutDir, name), tex.EncodeToPNG());
		m_ShotIndex++;
		UnityEngine.Object.Destroy(tex);
	}

	private void SetupCamera()
	{
		if (UnityEngine.Object.FindAnyObjectByType<Light>() == null)
		{
			var lightGo = new GameObject("RpgDiagLight");
			Light light = lightGo.AddComponent<Light>();
			light.type = LightType.Directional;
			light.intensity = 1.25f;
			lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
		}

		m_CameraGo = new GameObject("RpgDiagCamera");
		m_Camera = m_CameraGo.AddComponent<Camera>();
		m_CameraGo.AddComponent<AudioListener>();
		m_Camera.enabled = false;
		m_Camera.clearFlags = CameraClearFlags.SolidColor;
		m_Camera.backgroundColor = new Color(0.09f, 0.10f, 0.12f);
		m_Camera.fieldOfView = 32f;
		m_Camera.nearClipPlane = 0.05f;
		m_Camera.farClipPlane = 200f;

		m_Rt = new RenderTexture(640, 640, 24, RenderTextureFormat.ARGB32);
		m_Rt.Create();
		m_Camera.targetTexture = m_Rt;
	}

	private static void DisableAiAndLocomotion(GameObject _root)
	{
		AIUnitPlayModeTestKit.DisableLocomotion(_root);
		UnitAIController ai = _root.GetComponentInChildren<UnitAIController>(true);
		if (ai != null)
			ai.enabled = false;

		foreach (MonoBehaviour behaviour in _root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null)
				continue;
			if (behaviour.GetType().Name == "UnitWeaponFireDisciplineController")
				behaviour.enabled = false;
		}
	}

	private static void ForceNearPresentation(GameObject _root)
	{
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(_root);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		// No active scene camera in batch tests: CullUpdateTransforms would freeze bone
		// transforms, so muzzle direction would not reflect the aim pose.
		Animator animator = _root.GetComponentInChildren<Animator>(true);
		if (animator != null)
			animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

		AnimatorHandIk handIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		if (handIk == null)
			return;

		UnitPresentationHub ikHub = handIk.GetComponent<UnitPresentationHub>() ??
		                            UnitPresentationHub.Ensure(handIk.gameObject);
		ikHub.SetForcePresentation(true);
		ikHub.SetLodOverride(PresentationLodBand.Near, true);
		ikHub.RegisterWithScheduler();
	}

	private static void SetPresentationBand(GameObject _root, PresentationLodBand _band)
	{
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(_root);
		hub.SetLodOverride(_band, true);
		hub.RegisterWithScheduler();
	}

	private static void NullEngagementDecision(GameObject _root)
	{
		UnitWeaponFireController fire = _root.GetComponentInChildren<UnitWeaponFireController>(true);
		if (fire == null)
			return;
		FieldInfo field = typeof(UnitWeaponFireController).GetField(
			"m_EngagementDecision", BindingFlags.NonPublic | BindingFlags.Instance);
		field?.SetValue(fire, null);
	}

	private static string ExtractStateName(Animator _animator, int _layer, AnimatorStateInfo _info)
	{
		AnimatorClipInfo[] clips = _animator.GetCurrentAnimatorClipInfo(_layer);
		if (clips != null && clips.Length > 0 && clips[0].clip != null)
			return clips[0].clip.name;
		return _info.IsName(RpgReloadState) ? RpgReloadState
			: _info.IsName(RpgFireState) ? RpgFireState
			: _info.IsName(RpgAimState) ? RpgAimState
			: "hash:" + _info.shortNameHash;
	}
}
#endif
