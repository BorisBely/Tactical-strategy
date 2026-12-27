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

		UnitPresentationHub.ResetForTests();
		UnitPerformanceLOD.ResetForTests();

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
			return last == WeaponShotAttemptResult.Success && EnemyInjuries(pair.Enemy) > 0;
		}, "first successful wounding shot");

		Assert.That(EnemyInjuries(pair.Enemy), Is.GreaterThan(0), "enemy took no injury, last=" + last);
		Assert.That(MagazineAmmo(pair.Shooter.Runtime), Is.LessThan(ammoBefore), "ammo not consumed");
	}

	[UnityTest]
	[Category("CombatFireRegression")]
	public IEnumerator LeftHandIk_HoldsGrip_AndFollowsMovedTarget()
	{
		EnemyPair pair = SpawnFaceoff();
		Animator animator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		AnimatorHandIk handIk = pair.ShooterRoot.GetComponentInChildren<AnimatorHandIk>(true);
		UnitEquipment equipment = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true);
		Assert.That(animator, Is.Not.Null, "no Animator");
		Assert.That(handIk, Is.Not.Null, "no AnimatorHandIk");
		Assert.That(equipment, Is.Not.Null, "no UnitEquipment");

		UnitPresentationHub hub = handIk.GetComponent<UnitPresentationHub>() ??
		                          UnitPresentationHub.Ensure(handIk.gameObject);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		yield return WaitUntil(
			() => handIk.CurrentLeftIkWeight > 0.85f,
			"left IK weight settle", 5f);

		Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
		Transform target = equipment.GripLeftHandTarget;
		Assert.That(leftHand, Is.Not.Null, "no LeftHand bone");
		Assert.That(target, Is.Not.Null, "no left grip target");
		Debug.Log($"[LeftIk] target={target.name} parent={target.parent?.name} " +
		          $"local={target.localPosition} weight={handIk.CurrentLeftIkWeight:F2} " +
		          $"usesGripRig={equipment.UsesWeaponGripRig} gripName={equipment.GripLeftHandTarget?.name}");
		Assert.That(handIk.CurrentLeftIkWeight, Is.GreaterThan(0.8f),
			$"left IK weight={handIk.CurrentLeftIkWeight:F2}");
		Assert.That(Vector3.Distance(leftHand.position, target.position), Is.LessThan(0.08f),
			"left hand did not settle on the grip target");

		Vector3 before = leftHand.position;
		target.localPosition += new Vector3(0.05f, 0f, 0f);
		yield return WaitUntil(
			() => Vector3.Distance(leftHand.position, target.position) < 0.08f,
			"left hand follow", 2f);

		Assert.That(Vector3.Distance(leftHand.position, target.position), Is.LessThan(0.08f),
			"left hand did not follow the moved grip target");
		Assert.That(Vector3.Distance(leftHand.position, before), Is.GreaterThan(0.01f),
			"left hand position did not change after moving the target");
	}

	[UnityTest]
	public IEnumerator AimSplitTorso_BarrelConverges_OnElevatedTarget()
	{
		EnemyPair pair = SpawnFaceoff();
		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquipment equipment = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true);
		Assert.That(aiming, Is.Not.Null, "no UnitWeaponAiming");
		Assert.That(equipment, Is.Not.Null, "no UnitEquipment");

		UnitPresentationHub hub = pair.ShooterRoot.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(pair.ShooterRoot);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();
		AnimatorHandIk handIk = pair.ShooterRoot.GetComponentInChildren<AnimatorHandIk>(true);
		UnitPresentationHub ikHub = handIk != null
			? (handIk.GetComponent<UnitPresentationHub>() ?? UnitPresentationHub.Ensure(handIk.gameObject))
			: null;
		if (ikHub != null)
		{
			ikHub.SetForcePresentation(true);
			ikHub.SetLodOverride(PresentationLodBand.Near, true);
			ikHub.RegisterWithScheduler();
		}

		Vector3 aimPoint = pair.EnemyRoot.transform.position + Vector3.up * 25f;
		Animator aimAnimator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		if (aimAnimator != null)
			aimAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		UnitWeaponReadyHandsLayer aimReady =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose aimPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		if (aimReady != null)
			aimReady.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return WaitUntil(
			() => aimReady != null &&
			      aimReady.EffectivePoseState == WeaponPoseState.Aiming &&
			      aimPose != null &&
			      aimPose.TargetPose == WeaponPoseState.Aiming &&
			      !aimPose.IsPoseBlendAnimating,
			"aiming pose settle", 5f);
		UnitWeaponAimProgressController earlyAimProgress =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (earlyAimProgress != null)
			earlyAimProgress.enabled = false;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, aimPoint);
		pair.Shooter.Selector.enabled = false;

		yield return new WaitForSeconds(0.35f);
		for (int i = 0; i < 10; i++)
			yield return null;

		aiming.ApplyWeaponVisualAimCorrection(true);

		EquippedWeapon equipped = equipment.EquippedWeapon;
		Assert.That(equipped, Is.Not.Null, "no equipped weapon");
		Transform fireOrigin = equipped.FireOriginTransform;
		Assert.That(fireOrigin, Is.Not.Null, "no fire origin");
		Vector3 aimForward = equipped.AimForward;
		Vector3 aimOrigin = fireOrigin.position;
		Vector3 toTarget = aimPoint - aimOrigin;
		float barrelAngle = Vector3.Angle(aimForward, toTarget);

		Animator animator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		Transform chest = animator != null ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
		Transform hand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
		Transform upperChest = animator != null ? animator.GetBoneTransform(HumanBodyBones.UpperChest) : null;
		Transform spineBone = animator != null ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
		Transform weaponRoot = equipped.transform;
		Transform visual = equipped.AimForwardTransform;

		static string Direction(Vector3 _f)
		{
			float pitch = Mathf.Atan2(_f.y, Mathf.Sqrt(_f.x * _f.x + _f.z * _f.z)) * Mathf.Rad2Deg;
			float yaw = Mathf.Atan2(_f.x, _f.z) * Mathf.Rad2Deg;
			return $"{pitch:F1}/{yaw:F1}";
		}

		UnitSpineHorizontalAim spine = pair.ShooterRoot.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Debug.Log(
			$"[AimSplit] desired={aiming.DesiredAimPitchDegrees:F1} weapon={aiming.WeaponAimPitchDegrees:F1} " +
			$"spine={aiming.SpineAimTargetDegrees:F1} torso={aiming.AimTorsoPitch01:F2}/{aiming.AimTorsoLayerWeight:F2} " +
			$"trim={aiming.AimTrimPitchDegrees:F1}/{aiming.AimTrimYawDegrees:F1} " +
			$"residual={aiming.ResidualPitchDegrees:F1}/{aiming.ResidualYawDegrees:F1} " +
			$"quality={aiming.AimQuality01:F2} barrelAngle={barrelAngle:F1} " +
			$"targetDir={Direction(toTarget)} chest={Direction(chest != null ? chest.forward : Vector3.forward)} " +
			$"hand={Direction(hand != null ? hand.forward : Vector3.forward)} " +
			$"visual={Direction(visual != null ? visual.forward : Vector3.forward)} " +
			$"aimFwd={Direction(aimForward)} " +
			$"spineEnabled={(spine != null && spine.isActiveAndEnabled)} " +
			$"spineActive={(spine != null && spine.CombatAimPitchActive)} " +
			$"spineTarget={(spine != null ? spine.CombatAimPitchTargetDegrees : 0f):F1} " +
			$"spineCurrent={(spine != null ? spine.CurrentAbsorbedPitchDegrees : 0f):F1} " +
			$"rootEuler={pair.ShooterRoot.transform.eulerAngles} " +
			$"spineEuler={(spineBone != null ? spineBone.eulerAngles : Vector3.zero)} " +
			$"chestEuler={(chest != null ? chest.eulerAngles : Vector3.zero)} " +
			$"upperChestEuler={(upperChest != null ? upperChest.eulerAngles : Vector3.zero)} " +
			$"handEuler={(hand != null ? hand.eulerAngles : Vector3.zero)} " +
			$"weaponEuler={(weaponRoot != null ? weaponRoot.eulerAngles : Vector3.zero)}");

		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f),
			"Aiming/HipFire vertical aim must be procedural spine, not AimPitchTorso animation");
		Assert.That(Mathf.Abs(aiming.ResidualPitchDegrees), Is.LessThan(5f), "pitch residual");
		Assert.That(Mathf.Abs(aiming.ResidualYawDegrees), Is.LessThan(5f), "yaw residual");
		Assert.That(Mathf.Abs(aiming.NaturalResidualPitchDegrees), Is.LessThan(5f),
			"natural pitch residual must converge by spine/chest without wrist twist");
		Assert.That(barrelAngle, Is.LessThan(5f), "barrel did not converge to the aim point");

		Vector3 highAimPoint = pair.EnemyRoot.transform.position + Vector3.up * 40f;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, highAimPoint);
		for (int i = 0; i < 120; i++)
			yield return null;

		Vector3 highToTarget = highAimPoint - equipped.FireOriginTransform.position;
		float highBarrelAngle = Vector3.Angle(equipped.AimForward, highToTarget);
		Debug.Log(
			$"[AimSplitHigh] torso={aiming.AimTorsoPitch01:F2}/{aiming.AimTorsoLayerWeight:F2} " +
			$"spine={aiming.SpineAimTargetDegrees:F1} residual={aiming.ResidualPitchDegrees:F1}/{aiming.ResidualYawDegrees:F1} " +
			$"quality={aiming.AimQuality01:F2} barrelAngle={highBarrelAngle:F1} " +
			$"targetDir={Direction(highToTarget)} aimFwd={Direction(equipped.AimForward)}");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f),
			"high pitch must be procedural spine/chest, not AimPitchTorso animation");
		Assert.That(Mathf.Abs(aiming.NaturalResidualPitchDegrees), Is.LessThan(5f),
			"high natural pitch residual did not converge by spine/chest");
		Assert.That(Mathf.Abs(aiming.ResidualPitchDegrees), Is.LessThan(5f), "high pitch residual");
		Assert.That(highBarrelAngle, Is.LessThan(5f), "high barrel did not converge");

		DetectionProcessor detector = pair.ShooterRoot.GetComponentInChildren<DetectionProcessor>(true);
		string contact = "none";
		if (detector != null &&
		    detector.TryGetContact(pair.Enemy.transform, out PerceivedContact perceived))
			contact = $"obs={perceived.ObservationState} det={perceived.State} vis={perceived.HasVisualEvidence}";
		string cannotReason = "none";
		if (pair.Shooter.Fire.TryGetCannotEngageReason(out string reason))
			cannotReason = reason;
		EngagementDecisionController engagement =
			pair.ShooterRoot.GetComponentInChildren<EngagementDecisionController>(true);
		UnitVision vision = pair.ShooterRoot.GetComponentInChildren<UnitVision>(true);
		TargetSelectionResult selection = pair.Shooter.Selector.LastSelectionResult;
		Debug.Log(
			$"[AimSplitGate] contact={contact} cannot={cannotReason} " +
			$"g6={(engagement != null ? engagement.CurrentDecision.ToString() : "n/a")} " +
			$"fireContact={(engagement != null && engagement.IsFireContact)} " +
			$"selected={(pair.Shooter.Selector.SelectedTarget != null)} " +
			$"engageable={(pair.Shooter.Selector.GetEngageableSelectedTarget() != null)} " +
			$"aimPoint={pair.Shooter.Selector.HasSelectedAimPoint} " +
			$"aimAge={(pair.Shooter.Selector.HasSelectedAimPoint ? Time.time - pair.Shooter.Selector.LastAimPointUpdateTime : -1f):F2} " +
			$"sel={selection.Decision}/{selection.ClearReason} " +
			$"range={(vision != null ? vision.ResolvedMaxRange : -1f):F0} " +
			$"los={(vision != null ? vision.DebugLastLosBlocker : "n/a")} " +
			$"visibleGate={pair.Shooter.Fire.RequireVisibleTarget} " +
			$"aimProg={pair.Shooter.Fire.CurrentAimProgress01:F2} " +
			$"aimReady={pair.Shooter.Fire.EvaluateAimReadyToFire()} " +
			$"barrel={pair.Shooter.Fire.DebugLastBarrelAimErrorDegrees:F1}/" +
			$"{pair.Shooter.Fire.DebugLastMaxBarrelAimErrorDegrees:F1} " +
			$"gateFail={pair.Shooter.Fire.DebugLastAimGateFail}");

		// The synthetic 40 m point is not a real contact: when the torso pitches
		// above the enemy, vision can legitimately lose it. Visibility is covered
		// by SingleShot_WoundsEnemy_ConsumesAmmo; this test isolates the high-pitch
		// barrel path and asserts convergence directly above.
		UnitWeaponAimProgressController aimProgress =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		bool previousProgressEnabled = aimProgress != null && aimProgress.enabled;
		if (aimProgress != null)
			aimProgress.enabled = false;
		pair.Shooter.Runtime.SetAimProgress(1f);

		bool previousBarrelGate = pair.Shooter.Fire.RequireBarrelAlignedToFire;
		bool previousVisibleGate = pair.Shooter.Fire.RequireVisibleTarget;
		pair.Shooter.Fire.RequireBarrelAlignedToFire = true;
		pair.Shooter.Fire.RequireVisibleTarget = false;
		WeaponShotAttemptResult fireResult = pair.Shooter.Fire.TryFireSingleShot();
		pair.Shooter.Fire.RequireBarrelAlignedToFire = previousBarrelGate;
		pair.Shooter.Fire.RequireVisibleTarget = previousVisibleGate;
		if (aimProgress != null)
			aimProgress.enabled = previousProgressEnabled;
		Assert.That(fireResult, Is.EqualTo(WeaponShotAttemptResult.Success),
			"fire gate blocked synthetic high aim: " + fireResult);
	}

	[UnityTest]
	public IEnumerator HipFire_VisualAimAlignsBarrel_ToTarget()
	{
		EnemyPair pair = SpawnFaceoff(4f);
		yield return null;
		yield return null;

		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquipment equipment = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true);
		UnitWeaponReadyHandsLayer readyHands =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose equippedPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		Assert.That(aiming, Is.Not.Null, "no UnitWeaponAiming");
		Assert.That(equipment, Is.Not.Null, "no UnitEquipment");
		Assert.That(readyHands, Is.Not.Null, "no UnitWeaponReadyHandsLayer");
		Assert.That(equippedPose, Is.Not.Null, "no UnitEquippedWeaponPose");

		UnitPresentationHub hub = pair.ShooterRoot.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(pair.ShooterRoot);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();
		AnimatorHandIk handIk = pair.ShooterRoot.GetComponentInChildren<AnimatorHandIk>(true);
		UnitPresentationHub ikHub = handIk != null
			? (handIk.GetComponent<UnitPresentationHub>() ?? UnitPresentationHub.Ensure(handIk.gameObject))
			: null;
		if (ikHub != null)
		{
			ikHub.SetForcePresentation(true);
			ikHub.SetLodOverride(PresentationLodBand.Near, true);
			ikHub.RegisterWithScheduler();
		}

		readyHands.SetPoseModeWanted(WeaponPoseMode.HipFire);
		yield return WaitUntil(
			() => readyHands.EffectivePoseState == WeaponPoseState.HipFire &&
			      equippedPose.TargetPose == WeaponPoseState.HipFire &&
			      !equippedPose.IsPoseBlendAnimating,
			"hip fire pose settle", 5f);

		Vector3 aimPoint = pair.EnemyRoot.transform.position + Vector3.up * 1.2f;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, aimPoint);
		pair.Shooter.Selector.enabled = false;

		for (int i = 0; i < 120; i++)
			yield return null;

		aiming.ApplyWeaponVisualAimCorrection(true);

		EquippedWeapon equipped = equipment.EquippedWeapon;
		Assert.That(equipped, Is.Not.Null, "no equipped weapon");
		Transform fireOrigin = equipped.FireOriginTransform;
		Assert.That(fireOrigin, Is.Not.Null, "no fire origin");
		int stableFrames = 0;
		yield return WaitUntil(
			() =>
			{
				aiming.ApplyWeaponVisualAimCorrection(true);
				Vector3 current = aimPoint - fireOrigin.position;
				stableFrames = Vector3.Angle(equipped.AimForward, current) < 3f
					? stableFrames + 1
					: 0;
				return stableFrames >= 3;
			},
			"HipFire barrel converge", 5f);
		aiming.ApplyWeaponVisualAimCorrection(true);
		Vector3 toTarget = aimPoint - fireOrigin.position;
		float barrelAngle = Vector3.Angle(equipped.AimForward, toTarget);
		Debug.Log(
			$"[HipFireVisualAim] active={aiming.DebugWeaponVisualAimActive} " +
			$"correction={aiming.DebugWeaponVisualAimAngleDegrees:F2}° barrelAngle={barrelAngle:F2}° " +
			$"aimFwd={equipped.AimForward} toTarget={toTarget.normalized}");

		Assert.That(aiming.DebugWeaponVisualAimActive, Is.True, "HipFire visual aim is not active");
		Assert.That(barrelAngle, Is.LessThan(3f), "HipFire barrel did not align to the aim point");

		UnitWeaponAimProgressController aimProgress =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		bool previousProgressEnabled = aimProgress != null && aimProgress.enabled;
		if (aimProgress != null)
			aimProgress.enabled = false;
		pair.Shooter.Runtime.SetAimProgress(1f);

		bool previousBarrelGate = pair.Shooter.Fire.RequireBarrelAlignedToFire;
		bool previousVisibleGate = pair.Shooter.Fire.RequireVisibleTarget;
		pair.Shooter.Fire.RequireBarrelAlignedToFire = true;
		pair.Shooter.Fire.RequireVisibleTarget = false;
		pair.Shooter.Runtime.SetNextAllowedShotTime(0f);
		WeaponShotAttemptResult fireResult = pair.Shooter.Fire.TryFireSingleShot();
		pair.Shooter.Fire.RequireBarrelAlignedToFire = previousBarrelGate;
		pair.Shooter.Fire.RequireVisibleTarget = previousVisibleGate;
		if (aimProgress != null)
			aimProgress.enabled = previousProgressEnabled;
		Assert.That(fireResult, Is.EqualTo(WeaponShotAttemptResult.Success),
			"HipFire barrel gate blocked the aligned shot: " + fireResult);

		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		yield return null;
		readyHands.SetPoseModeWanted(WeaponPoseMode.LowReady);
		yield return WaitUntil(
			() => equippedPose.TargetPose == WeaponPoseState.LowReady &&
			      !equippedPose.IsPoseBlendAnimating,
			"low ready pose settle", 5f);
		aiming.ApplyWeaponVisualAimCorrection(true);
		Assert.That(aiming.DebugWeaponVisualAimActive, Is.False, "LowReady must not apply visual aim");

		readyHands.SetPeacefulCarryPose(WeaponPoseState.NotReady);
		yield return WaitUntil(
			() => equippedPose.TargetPose == WeaponPoseState.NotReady &&
			      !equippedPose.IsPoseBlendAnimating,
			"not ready pose settle", 5f);
		aiming.ApplyWeaponVisualAimCorrection(true);
		Assert.That(aiming.DebugWeaponVisualAimActive, Is.False, "NotReady must not apply visual aim");
	}

	[UnityTest]
	public IEnumerator HighReady_Idle_DoesNotUseAimLayer()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer readyHands =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose equippedPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitSpineHorizontalAim spine =
			pair.ShooterRoot.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Animator animator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		Assert.That(readyHands, Is.Not.Null, "no UnitWeaponReadyHandsLayer");
		Assert.That(equippedPose, Is.Not.Null, "no UnitEquippedWeaponPose");
		Assert.That(aiming, Is.Not.Null, "no UnitWeaponAiming");
		Assert.That(animator, Is.Not.Null, "no Animator");

		ForceNearPresentation(pair.ShooterRoot);

		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		pair.Shooter.Selector.enabled = false;

		readyHands.SetPoseModeWanted(WeaponPoseMode.HighReady, false);
		yield return WaitUntil(
			() => readyHands.EffectivePoseState == WeaponPoseState.HighReady &&
			      equippedPose.TargetPose == WeaponPoseState.HighReady &&
			      !equippedPose.IsPoseBlendAnimating,
			"high ready pose settle", 5f);
		yield return new WaitForSeconds(1f);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		Debug.Log(
			$"[HighReadyAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={aiming.AimTorsoPitch01:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"fireReady={readyHands.IsWeaponReadyToFire()}");

		Assert.That(aimWeight, Is.LessThan(0.1f), "HighReady idle must not hold the aim upper-body layer");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "HighReady must not drive AimPitch");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f), "HighReady must not drive the torso pitch layer");
		Assert.That(spine == null || !spine.CombatAimPitchActive, "HighReady must not drive spine aim pitch");
		Assert.That(readyHands.IsWeaponReadyToFire(), Is.False, "HighReady must stay unable to fire");
	}

	[UnityTest]
	public IEnumerator LowReady_Idle_NoTarget_DoesNotUseAimLayer()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer readyHands =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose equippedPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitSpineHorizontalAim spine =
			pair.ShooterRoot.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		Animator animator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		Assert.That(readyHands, Is.Not.Null, "no UnitWeaponReadyHandsLayer");
		Assert.That(equippedPose, Is.Not.Null, "no UnitEquippedWeaponPose");
		Assert.That(aiming, Is.Not.Null, "no UnitWeaponAiming");
		Assert.That(animator, Is.Not.Null, "no Animator");

		ForceNearPresentation(pair.ShooterRoot);

		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(null, Vector3.zero);
		pair.Shooter.Selector.enabled = false;

		readyHands.SetPoseModeWanted(WeaponPoseMode.LowReady, false);
		yield return WaitUntil(
			() => readyHands.EffectivePoseState == WeaponPoseState.LowReady &&
			      equippedPose.TargetPose == WeaponPoseState.LowReady &&
			      !equippedPose.IsPoseBlendAnimating,
			"low ready pose settle", 5f);
		yield return new WaitForSeconds(1f);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		Debug.Log(
			$"[LowReadyAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={aiming.AimTorsoPitch01:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"fireReady={readyHands.IsWeaponReadyToFire()}");

		Assert.That(aimWeight, Is.LessThan(0.1f), "LowReady idle must not hold the aim upper-body layer");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "LowReady must not drive AimPitch");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f), "LowReady must not drive the torso pitch layer");
		Assert.That(spine == null || !spine.CombatAimPitchActive, "LowReady must not drive spine aim pitch");
		Assert.That(readyHands.IsWeaponReadyToFire(), Is.False, "LowReady must stay unable to fire");
	}

	[UnityTest]
	public IEnumerator HipFire_UsesAimingSplitTorsoPitch()
	{
		EnemyPair pair = SpawnFaceoff(2f);
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer readyHands =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose equippedPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitSpineHorizontalAim spine =
			pair.ShooterRoot.GetComponentInChildren<UnitSpineHorizontalAim>(true);
		UnitEquipment equipment = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true);
		Animator animator = pair.ShooterRoot.GetComponentInChildren<Animator>(true);
		Assert.That(readyHands, Is.Not.Null, "no UnitWeaponReadyHandsLayer");
		Assert.That(equippedPose, Is.Not.Null, "no UnitEquippedWeaponPose");
		Assert.That(aiming, Is.Not.Null, "no UnitWeaponAiming");
		Assert.That(equipment, Is.Not.Null, "no UnitEquipment");
		Assert.That(animator, Is.Not.Null, "no Animator");

		ForceNearPresentation(pair.ShooterRoot);

		readyHands.SetPoseModeWanted(WeaponPoseMode.HipFire, false);
		yield return WaitUntil(
			() => readyHands.EffectivePoseState == WeaponPoseState.HipFire &&
			      equippedPose.TargetPose == WeaponPoseState.HipFire &&
			      !equippedPose.IsPoseBlendAnimating,
			"hip fire pose settle", 5f);

		Vector3 highAimPoint = pair.EnemyRoot.transform.position + Vector3.up * 25f;
		UnitWeaponAimProgressController earlyHipAimProgress =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (earlyHipAimProgress != null)
			earlyHipAimProgress.enabled = false;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, highAimPoint);
		pair.Shooter.Selector.enabled = false;
		for (int i = 0; i < 120; i++)
			yield return null;

		EquippedWeapon equipped = equipment.EquippedWeapon;
		Assert.That(equipped, Is.Not.Null, "no equipped weapon");
		Transform fireOrigin = equipped.FireOriginTransform;
		Assert.That(fireOrigin, Is.Not.Null, "no fire origin");
		yield return WaitUntil(
			() =>
			{
				aiming.ApplyWeaponVisualAimCorrection(true);
				float currentBarrel = Vector3.Angle(equipped.AimForward, highAimPoint - fireOrigin.position);
				return currentBarrel < 5f && Mathf.Abs(aiming.ResidualPitchDegrees) < 5f;
			},
			"HipFire split torso pitch settle", 5f);
		aiming.ApplyWeaponVisualAimCorrection(true);

		int aimLayer = animator.GetLayerIndex("Aim_Point_U90-D90");
		Assert.That(aimLayer, Is.GreaterThanOrEqualTo(0), "aim point layer not found");
		float aimWeight = animator.GetLayerWeight(aimLayer);
		float aimPitch = animator.GetFloat("AimPitch");
		float torsoPitch = animator.GetFloat("AimTorsoPitch");
		Vector3 toTarget = highAimPoint - fireOrigin.position;
		float barrelAngle = Vector3.Angle(equipped.AimForward, toTarget);
		Debug.Log(
			$"[HipFireAimLayer] aimW={aimWeight:F2} aimPitch={aimPitch:F3} " +
			$"torsoW={aiming.AimTorsoLayerWeight:F2} torsoPitch={torsoPitch:F2} " +
			$"spinePitch={(spine != null && spine.CombatAimPitchActive)} " +
			$"spineTarget={aiming.SpineAimTargetDegrees:F1} " +
			$"barrelAngle={barrelAngle:F1} residualPitch={aiming.ResidualPitchDegrees:F1}");

		Assert.That(aimWeight, Is.GreaterThan(0.9f), "HipFire must hold the aim upper-body layer");
		Assert.That(aiming.AimTorsoLayerWeight, Is.LessThan(0.01f),
			"HipFire must not drive AimPitchTorso animation; vertical aim is procedural spine");
		Assert.That(spine != null && spine.CombatAimPitchActive, "HipFire must drive spine aim pitch");
		Assert.That(aiming.SpineAimTargetDegrees, Is.GreaterThan(0f), "HipFire spine pitch target is not positive");
		Assert.That(Mathf.Abs(aimPitch), Is.LessThan(0.02f), "HipFire split torso must keep AimPitch neutral");
		Assert.That(Mathf.Abs(torsoPitch), Is.LessThan(0.05f), "HipFire must keep AimTorsoPitch neutral");
		Assert.That(barrelAngle, Is.LessThan(5f), "HipFire barrel did not converge to the elevated aim point");
		Assert.That(Mathf.Abs(aiming.ResidualPitchDegrees), Is.LessThan(5f), "HipFire pitch residual");
	}

	[UnityTest]
	public IEnumerator Aim_WeaponLocalInvariant_WithLean_AndBoundedWristResidual()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;

		UnitWeaponReadyHandsLayer readyHands =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponReadyHandsLayer>(true);
		UnitEquippedWeaponPose equippedPose =
			pair.ShooterRoot.GetComponentInChildren<UnitEquippedWeaponPose>(true);
		UnitWeaponAiming aiming = pair.ShooterRoot.GetComponentInChildren<UnitWeaponAiming>(true);
		UnitEquipment equipment = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true);
		UnitSpineLean lean = pair.ShooterRoot.GetComponentInChildren<UnitSpineLean>(true);
		Assert.That(readyHands, Is.Not.Null);
		Assert.That(equippedPose, Is.Not.Null);
		Assert.That(aiming, Is.Not.Null);
		Assert.That(equipment, Is.Not.Null);

		ForceNearPresentation(pair.ShooterRoot);
		UnitWeaponAimProgressController earlyProgress =
			pair.ShooterRoot.GetComponentInChildren<UnitWeaponAimProgressController>(true);
		if (earlyProgress != null)
			earlyProgress.enabled = false;

		readyHands.SetPoseModeWanted(WeaponPoseMode.Aiming, true);
		yield return WaitUntil(
			() => readyHands.EffectivePoseState == WeaponPoseState.Aiming &&
			      equippedPose.TargetPose == WeaponPoseState.Aiming &&
			      !equippedPose.IsPoseBlendAnimating,
			"aiming pose settle", 5f);

		EquippedWeapon equipped = equipment.EquippedWeapon;
		Assert.That(equipped, Is.Not.Null, "no equipped weapon");
		Transform weaponRoot = equipment.MainWeaponRoot;
		Assert.That(weaponRoot, Is.Not.Null, "no weapon root");
		Quaternion authoredLocal = weaponRoot.localRotation;

		Vector3 highAimPoint = pair.EnemyRoot.transform.position + Vector3.up * 25f;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, highAimPoint);
		pair.Shooter.Selector.enabled = false;
		if (lean != null)
			lean.SetLeanLevel(3, 1);

		for (int i = 0; i < 120; i++)
			yield return null;

		Assert.That(Quaternion.Angle(authoredLocal, weaponRoot.localRotation), Is.LessThan(0.01f),
			"weapon must stay rigidly authored inside the hand (no weapon-root aim twist)");
		Assert.That(aiming.DebugWeaponVisualAimActive, Is.True, "measured aim must be active while Aiming");
		Assert.That(aiming.DebugWeaponVisualAimAngleDegrees, Is.LessThanOrEqualTo(10.01f),
			"wrist residual correction exceeded its strict 10° limit");
		Assert.That(Mathf.Abs(aiming.NaturalResidualPitchDegrees), Is.LessThan(5f),
			"natural pitch residual should be handled by spine/chest, not wrist");

		float barrelAngle = Vector3.Angle(equipped.AimForward, highAimPoint - equipped.FireOriginTransform.position);
		Assert.That(barrelAngle, Is.LessThan(5f),
			$"barrel did not converge with lean + elevated target (angle={barrelAngle:F1})");

		if (lean != null)
			lean.SetLeanLevel(0, 0);
	}

	[UnityTest]
	public IEnumerator TacticalReload_RefillsMagazine()
	{
		EnemyPair pair = SpawnFaceoff();
		yield return null;
		yield return null;

		yield return WaitUntil(() =>
			pair.Shooter.Fire.TryFireSingleShot() == WeaponShotAttemptResult.Success, "warm-up shot");

		int ammoAfterShots = MagazineAmmo(pair.Shooter.Runtime);
		Assert.That(ammoAfterShots, Is.GreaterThan(0), "mag unexpectedly empty after warm-up");

		Assert.That(pair.Shooter.Reload.TryStartReload(), Is.True, "tactical reload did not start");

		yield return WaitUntil(() => !pair.Shooter.Reload.IsReloadingWeapon, "reload finish", 15f);

		Assert.That(MagazineAmmo(pair.Shooter.Runtime), Is.GreaterThan(ammoAfterShots), "mag not refilled by reload");
	}

	[UnityTest]
	public IEnumerator StationarySideTarget_TorsoTracksWithoutForcedPresentation()
	{
		EnemyPair pair = SpawnFaceoff();
		pair.ShooterRoot.transform.position = Vector3.zero;
		pair.ShooterRoot.transform.rotation = Quaternion.identity;
		pair.EnemyRoot.transform.position = Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 10f;
		Vector3 aimPoint = pair.EnemyRoot.transform.position + Vector3.up * 1.2f;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(pair.Enemy.transform, aimPoint);
		pair.Shooter.Selector.enabled = false;
		UnitWeaponFireDisciplineController discipline =
			pair.ShooterRoot.GetComponent<UnitWeaponFireDisciplineController>();
		if (discipline != null)
			discipline.enabled = false;

		UnitPresentationHub hub = pair.ShooterRoot.GetComponent<UnitPresentationHub>() ??
		                          UnitPresentationHub.Ensure(pair.ShooterRoot);
		hub.SetForcePresentation(false);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();
		UnitSpineHorizontalAim spine = pair.ShooterRoot.GetComponent<UnitSpineHorizontalAim>();
		Assert.That(spine, Is.Not.Null);

		yield return new WaitForSeconds(1.5f);

		EquippedWeapon sideWeapon = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true).EquippedWeapon;
		Assert.That(sideWeapon, Is.Not.Null, "no equipped weapon");
		Vector3 sideToTarget = aimPoint - sideWeapon.BarrelTransform.position;
		sideToTarget.y = 0f;
		float targetYaw = Mathf.Atan2(sideToTarget.x, sideToTarget.z) * Mathf.Rad2Deg;
		Assert.That(Mathf.Abs(Mathf.DeltaAngle(pair.ShooterRoot.transform.eulerAngles.y, 0f)), Is.LessThan(1f),
			"root must stay facing forward while torso absorbs the side target");
		Assert.That(Mathf.Abs(Mathf.DeltaAngle(GetBarrelYaw(sideWeapon), targetYaw)), Is.LessThan(3f),
			"stationary torso stopped tracking a side target; barrelYaw=" + GetBarrelYaw(sideWeapon) +
			" targetYaw=" + targetYaw + " spineYaw=" + spine.CurrentAbsorbedYawDegrees);
	}

	[UnityTest]
	public IEnumerator StationaryNormalLod_TorsoSmoothingDoesNotSkipFrames()
	{
		EnemyPair pair = SpawnFaceoff();
		pair.ShooterRoot.transform.position = Vector3.zero;
		pair.ShooterRoot.transform.rotation = Quaternion.identity;
		pair.EnemyRoot.transform.position = Quaternion.Euler(0f, 20f, 0f) * Vector3.forward * 10f;
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(
			pair.Enemy.transform, pair.EnemyRoot.transform.position + Vector3.up * 1.2f);
		pair.Shooter.Selector.enabled = false;
		UnitWeaponFireDisciplineController discipline =
			pair.ShooterRoot.GetComponent<UnitWeaponFireDisciplineController>();
		if (discipline != null)
			discipline.enabled = false;

		UnitPresentationHub hub = pair.ShooterRoot.GetComponent<UnitPresentationHub>() ??
		                          UnitPresentationHub.Ensure(pair.ShooterRoot);
		hub.SetForcePresentation(false);
		hub.SetLodOverride(PresentationLodBand.Normal, true);
		hub.RegisterWithScheduler();
		UnitSpineHorizontalAim spine = pair.ShooterRoot.GetComponent<UnitSpineHorizontalAim>();
		Assert.That(spine, Is.Not.Null);

		// Exclude initial animation/pose acquisition; verify persistent per-frame aim at Normal LOD.
		yield return new WaitForSeconds(0.5f);
		EquippedWeapon sideWeapon = pair.ShooterRoot.GetComponentInChildren<UnitEquipment>(true).EquippedWeapon;
		Vector3 toTarget = pair.EnemyRoot.transform.position + Vector3.up * 1.2f -
		                   sideWeapon.BarrelTransform.position;
		toTarget.y = 0f;
		float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
		int skippedFrames = 0;
		for (int frame = 0; frame < 20; frame++)
		{
			yield return null;
			float barrelYaw = GetBarrelYaw(sideWeapon);
			if (Mathf.Abs(Mathf.DeltaAngle(barrelYaw, targetYaw)) > 3f)
				skippedFrames++;
		}

		Assert.That(skippedFrames, Is.Zero,
			"measured torso aim skipped frames at Normal LOD; skipped=" + skippedFrames);
	}

	/// <summary>
	/// Spawns shooter/enemy on the Z axis. Default 25 m is a far target and therefore
	/// exercises the automatic HipFire → Aiming chain; pass a close distance for HipFire tests.
	/// </summary>
	private EnemyPair SpawnFaceoff(float _distanceMeters = 25f)
	{
		float half = _distanceMeters * 0.5f;
		Vector3 shooterPos = new Vector3(0f, 0f, -half);
		Vector3 enemyPos = new Vector3(0f, 0f, half);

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

		// Exactly like UnitSceneSpawner: activate (Awake runs synchronously),
		// then configure immediately вЂ” no raw frames in between.
		shooterGo.SetActive(true);
		enemyGo.SetActive(true);
		Animator shooterAnimator = shooterGo.GetComponentInChildren<Animator>(true);
		if (shooterAnimator != null)
			shooterAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
		ConfigureLikeSpawner(shooterGo, UnitTeamId.Player, BuildStarterBasedLoadout(m_ArmedTemplate));
		ConfigureLikeSpawner(enemyGo, UnitTeamId.Enemy, new UnitSpawnLoadout());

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

		// Armed units default to calm HipFire; the chain raises Aiming for far targets. Do NOT call
		// SetReadyWanted(true) here вЂ” it downgrades to HighReady, which cannot fire.
		UnitWeaponReadyHandsLayer readyHands =
			pair.Shooter.Member.GetComponentInChildren<UnitWeaponReadyHandsLayer>();
		Assert.That(readyHands, Is.Not.Null, "no ReadyHands");
		readyHands.ApplyDefaultEquippedPose();
		pair.Shooter.Selector.SetSelectedTargetForDiagnostics(
			pair.Enemy.transform, enemyPos + Vector3.up * 1.2f);
		// This harness tests ammo/reload, not visual barrel convergence.
		pair.Shooter.Fire.RequireBarrelAlignedToFire = false;
		return pair;
	}

	private static void ForceNearPresentation(GameObject _root)
	{
		UnitPresentationHub hub = _root.GetComponentInChildren<UnitPresentationHub>(true) ??
		                          UnitPresentationHub.Ensure(_root);
		hub.SetForcePresentation(true);
		hub.SetLodOverride(PresentationLodBand.Near, true);
		hub.RegisterWithScheduler();

		AnimatorHandIk handIk = _root.GetComponentInChildren<AnimatorHandIk>(true);
		if (handIk == null)
			return;

		UnitPresentationHub ikHub = handIk.GetComponent<UnitPresentationHub>() ??
		                            UnitPresentationHub.Ensure(handIk.gameObject);
		ikHub.SetForcePresentation(true);
		ikHub.SetLodOverride(PresentationLodBand.Near, true);
		ikHub.RegisterWithScheduler();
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

	private static float GetBarrelYaw(EquippedWeapon _weapon)
	{
		Transform barrel = _weapon != null ? _weapon.BarrelTransform : null;
		Vector3 forward = barrel != null ? barrel.forward : Vector3.forward;
		return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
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
		// NOTE: never re-invoke _condition in the assert вЂ” firing conditions have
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
